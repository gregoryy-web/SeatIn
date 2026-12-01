using System.Text.RegularExpressions;
using MySqlConnector;

namespace SeatIn;

/// <summary>Who is logged in right now (role-based access control).</summary>
public static class Session
{
    public static int UserId { get; set; }
    public static string Username { get; set; } = "";
    public static string Role { get; set; } = "";
    public static int? PassengerId { get; set; }
    public static string FullName { get; set; } = "";
    public static string DiscountType { get; set; } = "Regular";

    public static bool IsLoggedIn => UserId > 0;
    public static bool IsAdmin => IsLoggedIn && Role == "Admin";

    public static void Clear()
    {
        UserId = 0;
        Username = "";
        Role = "";
        PassengerId = null;
        FullName = "";
        DiscountType = "Regular";
    }

    /// <summary>Server-side style check used by every admin-only operation.</summary>
    public static void RequireAdmin()
    {
        if (!IsAdmin) throw new UnauthorizedAccessException();
    }

    public static void RequireLogin()
    {
        if (!IsLoggedIn) throw new UnauthorizedAccessException();
    }
}

/// <summary>Writes security-relevant actions to the audit_log table.</summary>
public static class Audit
{
    public static void Log(string action) => Write(action, Session.IsLoggedIn ? Session.UserId : (int?)null);

    public static void LogAnonymous(string action) => Write(action, null);

    private static void Write(string action, int? userId)
    {
        try
        {
            if (action.Length > 250) action = action.Substring(0, 250);
            using var conn = Db.Open();
            using var cmd = Data.Cmd(conn, null,
                "INSERT INTO audit_log (user_id, action, logged_at) VALUES (@u, @a, NOW())",
                ("u", userId), ("a", action));
            cmd.ExecuteNonQuery();
        }
        catch (Exception)
        {
            // Auditing must never break the app.
        }
    }
}

/// <summary>Input validation rules shared by all forms. Each returns an error message or null.</summary>
public static class Rules
{
    private static readonly Regex NameRx = new(@"^[\p{L}][\p{L} .'\-]*$");
    private static readonly Regex UserRx = new(@"^[A-Za-z0-9_]{4,20}$");
    private static readonly Regex PhoneRx = new(@"^(09\d{9}|\+639\d{9})$");

    public static string? FullName(string s)
    {
        s = s.Trim();
        if (s.Length == 0) return "Please enter the full name.";
        if (s.Length < 3 || s.Length > 100) return "Full name must be 3 to 100 characters.";
        if (!NameRx.IsMatch(s)) return "Full name may only contain letters, spaces, periods, apostrophes and hyphens.";
        return null;
    }

    public static string? Contact(string s)
    {
        s = s.Trim();
        if (s.Length == 0) return "Please enter a contact number.";
        if (!PhoneRx.IsMatch(s)) return "Enter a valid mobile number, for example 09171234567.";
        return null;
    }

    public static string? Username(string s)
    {
        if (!UserRx.IsMatch(s.Trim()))
            return "Username must be 4 to 20 characters: letters, numbers or underscore only.";
        return null;
    }

    public static string? Password(string p, string username)
    {
        if (p.Length < 8 || p.Length > 64) return "Password must be 8 to 64 characters.";
        if (!p.Any(char.IsLetter) || !p.Any(char.IsDigit)) return "Password must contain at least one letter and one number.";
        if (p.Equals(username, StringComparison.OrdinalIgnoreCase)) return "Password must not be the same as the username.";
        return null;
    }
}
