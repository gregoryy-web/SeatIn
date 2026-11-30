using MySqlConnector;

namespace SeatIn;

public static class Db
{
    // XAMPP defaults: user "root" with an empty password. Change if you set a password.
    public const string ConnectionString =
        "Server=localhost;Port=3306;Database=seatin;User ID=root;Password=;";

    public static MySqlConnection Open()
    {
        var conn = new MySqlConnection(ConnectionString);
        conn.Open();
        return conn;
    }
}