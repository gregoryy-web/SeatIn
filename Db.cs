using MySqlConnector;

namespace SeatIn;

public static class Db
{
    public const string DatabaseName = "seatin";

    // XAMPP defaults: user "root" with an empty password. Change if you set a password.
    public const string ServerConnectionString =
        "Server=localhost;Port=3306;User ID=root;Password=;";

    public const string ConnectionString =
        ServerConnectionString + "Database=" + DatabaseName + ";";

    public static MySqlConnection Open()
    {
        var conn = new MySqlConnection(ConnectionString);
        conn.Open();
        return conn;
    }
}
