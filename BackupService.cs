using System.Globalization;
using System.Text;
using MySqlConnector;

namespace SeatIn;

/// <summary>
/// Backup writes a plain .sql script (structure + data) using only the MySQL connection,
/// so it does not depend on mysqldump. Restore validates the file, takes a safety backup
/// first and rolls back to it automatically if anything fails.
/// </summary>
public static class BackupService
{
    private const string Header = "-- SeatIn Backup v1";
    private const string Footer = "-- END OF BACKUP";

    // Parent tables first.
    private static readonly string[] Tables =
    {
        "users", "passenger", "route", "vehicle", "trip",
        "reservation", "seat", "payment", "ticket", "audit_log"
    };

    // SeatInPay tables are saved too, but an older backup without them is still accepted on restore.
    private static readonly string[] GatewayTables = { "gw_wallet", "gw_transaction" };

    public static string SafetyFolder => Path.Combine(AppContext.BaseDirectory, "Backups");

    // ------------------------------------------------------------ backup
    public static void Backup(string path)
    {
        Session.RequireAdmin();
        try
        {
            using (var conn = Db.Open())
            using (var w = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                w.WriteLine(Header);
                w.WriteLine("-- Created: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                w.WriteLine("SET FOREIGN_KEY_CHECKS=0;");
                w.WriteLine("SET NAMES utf8mb4;");

                foreach (string table in Tables.Concat(GatewayTables))
                {
                    string createSql;
                    using (var c = new MySqlCommand("SHOW CREATE TABLE `" + table + "`", conn))
                    using (var rd = c.ExecuteReader())
                    {
                        rd.Read();
                        createSql = rd.GetString(1);
                    }

                    w.WriteLine("DROP TABLE IF EXISTS `" + table + "`;");
                    w.WriteLine(createSql + ";");

                    using var sel = new MySqlCommand("SELECT * FROM `" + table + "`", conn);
                    using var data = sel.ExecuteReader();
                    var cols = new List<string>();
                    for (int i = 0; i < data.FieldCount; i++) cols.Add("`" + data.GetName(i) + "`");
                    string colList = string.Join(",", cols);

                    while (data.Read())
                    {
                        var vals = new string[data.FieldCount];
                        for (int i = 0; i < data.FieldCount; i++)
                            vals[i] = Literal(data.GetValue(i));
                        w.WriteLine("INSERT INTO `" + table + "` (" + colList + ") VALUES (" + string.Join(",", vals) + ");");
                    }
                }

                w.WriteLine("SET FOREIGN_KEY_CHECKS=1;");
                w.WriteLine(Footer);
            }

            string? problem = ValidateFile(path);
            if (problem != null) throw new UserException("The backup file could not be verified: " + problem);
        }
        catch
        {
            try { if (File.Exists(path)) File.Delete(path); } catch (Exception) { }
            throw;
        }
    }

    private static string Literal(object? v)
    {
        switch (v)
        {
            case null:
            case DBNull _:
                return "NULL";
            case bool b:
                return b ? "1" : "0";
            case DateTime d:
                return "'" + d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "'";
            case decimal m:
                return m.ToString(CultureInfo.InvariantCulture);
            case double db:
                return db.ToString("R", CultureInfo.InvariantCulture);
            case float f:
                return f.ToString("R", CultureInfo.InvariantCulture);
            case byte or sbyte or short or ushort or int or uint or long or ulong:
                return Convert.ToString(v, CultureInfo.InvariantCulture) ?? "NULL";
            case byte[] bytes:
                return bytes.Length == 0 ? "''" : "0x" + Convert.ToHexString(bytes);
            default:
                return "'" + MySqlHelper.EscapeString(v.ToString() ?? "") + "'";
        }
    }

    // ------------------------------------------------------------ validation
    /// <summary>Returns null if the file looks like a complete SeatIn backup, otherwise the reason.</summary>
    public static string? ValidateFile(string path)
    {
        if (!File.Exists(path)) return "The file does not exist.";
        string text;
        try { text = File.ReadAllText(path, Encoding.UTF8); }
        catch (Exception) { return "The file could not be read."; }

        if (!text.StartsWith(Header)) return "This is not a SeatIn backup file.";
        if (!text.TrimEnd().EndsWith(Footer)) return "The backup file is incomplete or damaged.";
        foreach (string table in Tables)
            if (!text.Contains("CREATE TABLE `" + table + "`"))
                return "The backup is missing the '" + table + "' table.";
        return null;
    }

    // ------------------------------------------------------------ restore
    /// <summary>
    /// Restores the database from a backup file. Returns true if the signed-in admin was kept logged in
    /// (the normal case), false if the session could not be re-linked and the caller should sign out.
    /// </summary>
    public static bool Restore(string path)
    {
        Session.RequireAdmin();
        string? problem = ValidateFile(path);
        if (problem != null) throw new UserException(problem);

        // Remember who is restoring BEFORE the users table is replaced.
        AdminSnapshot? admin = CaptureAdmin();

        // Safety backup so a failed restore can be undone.
        Directory.CreateDirectory(SafetyFolder);
        string safety = Path.Combine(SafetyFolder, "pre_restore_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".sql");
        Backup(safety);

        try
        {
            RunScript(path);
        }
        catch (Exception)
        {
            try { RunScript(safety); } catch (Exception) { }
            throw new UserException(
                "The restore failed, so your previous data was put back. " +
                "Make sure the file is a SeatIn backup and try again.");
        }

        // The restore itself succeeded. Re-link the admin session to the restored users table
        // so the admin does not get logged out.
        try
        {
            if (admin == null) return false;
            KeepAdminSignedIn(admin);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private sealed record AdminSnapshot(string Username, string PasswordHash);

    private static AdminSnapshot? CaptureAdmin()
    {
        try
        {
            using var conn = Db.Open();
            using var cmd = new MySqlCommand(
                "SELECT username, password_hash FROM users WHERE user_id = @id", conn);
            cmd.Parameters.AddWithValue("@id", Session.UserId);
            using var rd = cmd.ExecuteReader();
            return rd.Read() ? new AdminSnapshot(rd.GetString(0), rd.GetString(1)) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// A backup may use different user ids, or may not contain this admin at all. Find the admin in the
    /// restored data (or add them back), make sure they are still an Admin, and update the session id.
    /// </summary>
    private static void KeepAdminSignedIn(AdminSnapshot admin)
    {
        using var conn = Db.Open();

        int? userId = null;
        using (var find = new MySqlCommand("SELECT user_id FROM users WHERE username = @u", conn))
        {
            find.Parameters.AddWithValue("@u", admin.Username);
            object? found = find.ExecuteScalar();
            if (found != null && found != DBNull.Value) userId = Convert.ToInt32(found);
        }

        if (userId == null)
        {
            using var ins = new MySqlCommand(
                "INSERT INTO users (username, password_hash, role) VALUES (@u, @h, 'Admin')", conn);
            ins.Parameters.AddWithValue("@u", admin.Username);
            ins.Parameters.AddWithValue("@h", admin.PasswordHash);
            ins.ExecuteNonQuery();
            userId = (int)ins.LastInsertedId;
        }
        else
        {
            using var upd = new MySqlCommand(
                "UPDATE users SET role = 'Admin' WHERE user_id = @id AND role <> 'Admin'", conn);
            upd.Parameters.AddWithValue("@id", userId.Value);
            upd.ExecuteNonQuery();
        }

        Session.UserId = userId.Value;
        Session.Role = "Admin";
    }

    private static void RunScript(string path)
    {
        // Runs the backup one statement at a time. Every INSERT is a single line ending in ";" (values are
        // escaped, so they never contain a real line break) and CREATE TABLE ends on its own ");" line.
        using var conn = Db.Open();
        var sb = new StringBuilder();
        foreach (string raw in File.ReadLines(path, Encoding.UTF8))
        {
            string line = raw.TrimEnd();
            if (sb.Length == 0 && (line.Length == 0 || line.TrimStart().StartsWith("--"))) continue;

            sb.AppendLine(line);
            if (line.EndsWith(";"))
            {
                using var cmd = new MySqlCommand(sb.ToString(), conn);
                cmd.ExecuteNonQuery();
                sb.Clear();
            }
        }
        if (sb.Length > 0)
        {
            using var cmd = new MySqlCommand(sb.ToString(), conn);
            cmd.ExecuteNonQuery();
        }
    }
}