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

    /// <summary>One part of a name (first, middle or last). The middle name is optional.</summary>
    public static string? NamePart(string value, string label, bool required)
    {
        value = value.Trim();
        if (value.Length == 0) return required ? label + " is required." : null;
        if (value.Length < 2) return label + " must be at least 2 characters.";
        if (value.Length > 100) return label + " must be 100 characters or less.";
        if (!NameRx.IsMatch(value)) return label + " may only contain letters, spaces, periods, apostrophes and hyphens.";
        return null;
    }

    /// <summary>
    /// Turns whatever was typed or pasted into the 9 digits that follow the fixed +639 prefix.
    /// Accepts 171234567, 9171234567, 09171234567, 639171234567 and +639171234567.
    /// </summary>
    public static string NormalizeMobileDigits(string raw)
    {
        string d = new string((raw ?? "").Where(char.IsDigit).ToArray());
        if (d.Length > 9 && d.StartsWith("639")) d = d.Substring(3);
        else if (d.Length > 9 && d.StartsWith("09")) d = d.Substring(2);
        else if (d.Length == 10 && d[0] == '9') d = d.Substring(1);
        return d.Length > 9 ? d.Substring(0, 9) : d;
    }

    /// <summary>The one stored format for a mobile number: +639 followed by 9 digits (e.g. +639171234567).</summary>
    public static string NormalizeContact(string? raw)
    {
        string digits = NormalizeMobileDigits(raw ?? "");
        return digits.Length == 9 ? "+639" + digits : (raw ?? "").Trim();
    }

    /// <summary>The digits typed after the fixed +639 prefix (9 digits, e.g. 171234567).</summary>
    public static string? MobileDigits(string digits)
    {
        if (digits.Length == 0) return "Mobile number is required.";
        if (digits.Length != 9) return "Enter the 9 digits after +639 (e.g. 171234567).";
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