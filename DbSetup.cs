using MySqlConnector;

namespace SeatIn;

/// <summary>Creates the database, tables and starter data the first time the app runs.</summary>
public static class DbSetup
{
    private static readonly string[] Schema =
    {
        @"CREATE TABLE IF NOT EXISTS users (
            user_id INT AUTO_INCREMENT PRIMARY KEY,
            username VARCHAR(50) NOT NULL UNIQUE,
            password_hash VARCHAR(100) NOT NULL,
            role VARCHAR(20) NOT NULL DEFAULT 'Passenger'
          ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",

        @"CREATE TABLE IF NOT EXISTS passenger (
            passenger_id INT AUTO_INCREMENT PRIMARY KEY,
            user_id INT NULL,
            first_name VARCHAR(100) NOT NULL,
            middle_name VARCHAR(100) NULL,
            last_name VARCHAR(100) NOT NULL,
            contact_no VARCHAR(20) NOT NULL,
            discount_type VARCHAR(20) NOT NULL DEFAULT 'Regular',
            CONSTRAINT fk_passenger_user FOREIGN KEY (user_id) REFERENCES users(user_id)
          ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",

        @"CREATE TABLE IF NOT EXISTS route (
            route_id INT AUTO_INCREMENT PRIMARY KEY,
            origin VARCHAR(60) NOT NULL,
            destination VARCHAR(60) NOT NULL,
            base_fare DECIMAL(10,2) NOT NULL
          ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",

        @"CREATE TABLE IF NOT EXISTS vehicle (
            vehicle_id INT AUTO_INCREMENT PRIMARY KEY,
            plate_no VARCHAR(20) NOT NULL UNIQUE,
            type VARCHAR(20) NOT NULL,
            capacity INT NOT NULL
          ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",

        @"CREATE TABLE IF NOT EXISTS trip (
            trip_id INT AUTO_INCREMENT PRIMARY KEY,
            route_id INT NOT NULL,
            vehicle_id INT NOT NULL,
            departure DATETIME NOT NULL,
            status VARCHAR(20) NOT NULL DEFAULT 'Scheduled',
            is_archived TINYINT(1) NOT NULL DEFAULT 0,
            CONSTRAINT fk_trip_route FOREIGN KEY (route_id) REFERENCES route(route_id),
            CONSTRAINT fk_trip_vehicle FOREIGN KEY (vehicle_id) REFERENCES vehicle(vehicle_id)
          ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",

        @"CREATE TABLE IF NOT EXISTS reservation (
            reservation_id INT AUTO_INCREMENT PRIMARY KEY,
            trip_id INT NOT NULL,
            passenger_id INT NOT NULL,
            user_id INT NULL,
            reference_no VARCHAR(20) NOT NULL UNIQUE,
            booking_type VARCHAR(10) NOT NULL DEFAULT 'Online',
            total_fare DECIMAL(10,2) NOT NULL,
            status VARCHAR(15) NOT NULL DEFAULT 'Pending',
            is_archived TINYINT(1) NOT NULL DEFAULT 0,
            created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
            CONSTRAINT fk_res_trip FOREIGN KEY (trip_id) REFERENCES trip(trip_id),
            CONSTRAINT fk_res_passenger FOREIGN KEY (passenger_id) REFERENCES passenger(passenger_id),
            CONSTRAINT fk_res_user FOREIGN KEY (user_id) REFERENCES users(user_id)
          ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",

        @"CREATE TABLE IF NOT EXISTS seat (
            seat_id INT AUTO_INCREMENT PRIMARY KEY,
            trip_id INT NOT NULL,
            reservation_id INT NULL,
            seat_no INT NOT NULL,
            status VARCHAR(15) NOT NULL DEFAULT 'Available',
            lock_expiry DATETIME NULL,
            UNIQUE KEY uq_seat_trip (trip_id, seat_no),
            CONSTRAINT fk_seat_trip FOREIGN KEY (trip_id) REFERENCES trip(trip_id),
            CONSTRAINT fk_seat_res FOREIGN KEY (reservation_id) REFERENCES reservation(reservation_id)
          ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",

        @"CREATE TABLE IF NOT EXISTS payment (
            payment_id INT AUTO_INCREMENT PRIMARY KEY,
            reservation_id INT NOT NULL,
            amount DECIMAL(10,2) NOT NULL,
            method VARCHAR(30) NOT NULL,
            status VARCHAR(15) NOT NULL DEFAULT 'Pending',
            paid_at DATETIME NULL,
            gateway_ref VARCHAR(100) NULL,
            checkout_url VARCHAR(600) NULL,
            UNIQUE KEY uq_payment_reservation (reservation_id),
            CONSTRAINT fk_pay_res FOREIGN KEY (reservation_id) REFERENCES reservation(reservation_id)
          ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",

        @"CREATE TABLE IF NOT EXISTS ticket (
            ticket_no VARCHAR(30) NOT NULL PRIMARY KEY,
            payment_id INT NOT NULL,
            issued_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
            CONSTRAINT fk_ticket_pay FOREIGN KEY (payment_id) REFERENCES payment(payment_id)
          ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",

        // SeatInPay (simulated gateway): wallets and the transaction ledger. No foreign keys on purpose,
        // so a database restore can never be blocked by them.
        @"CREATE TABLE IF NOT EXISTS gw_wallet (
            wallet_id INT AUTO_INCREMENT PRIMARY KEY,
            provider VARCHAR(20) NOT NULL,
            mobile_no VARCHAR(20) NOT NULL,
            owner_name VARCHAR(100) NOT NULL,
            pin_hash VARCHAR(100) NOT NULL,
            balance DECIMAL(12,2) NOT NULL DEFAULT 0,
            UNIQUE KEY uq_gw_wallet (provider, mobile_no)
          ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",

        @"CREATE TABLE IF NOT EXISTS gw_transaction (
            txn_id INT AUTO_INCREMENT PRIMARY KEY,
            txn_ref VARCHAR(40) NOT NULL UNIQUE,
            reservation_id INT NOT NULL,
            provider VARCHAR(20) NOT NULL,
            wallet_id INT NULL,
            amount DECIMAL(10,2) NOT NULL,
            status VARCHAR(20) NOT NULL DEFAULT 'Created',
            otp_hash VARCHAR(100) NULL,
            otp_expires DATETIME NULL,
            otp_sent_at DATETIME NULL,
            otp_attempts INT NOT NULL DEFAULT 0,
            pin_attempts INT NOT NULL DEFAULT 0,
            failure_reason VARCHAR(120) NULL,
            created_at DATETIME NOT NULL,
            expires_at DATETIME NOT NULL,
            completed_at DATETIME NULL,
            KEY ix_gw_txn_res (reservation_id)
          ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",

        @"CREATE TABLE IF NOT EXISTS audit_log (
            log_id INT AUTO_INCREMENT PRIMARY KEY,
            user_id INT NULL,
            action VARCHAR(255) NOT NULL,
            logged_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
            CONSTRAINT fk_audit_user FOREIGN KEY (user_id) REFERENCES users(user_id)
          ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4"
    };

    /// <summary>Returns null when everything is ready, otherwise a friendly message.</summary>
    public static string? Initialize()
    {
        try
        {
            using (var server = new MySqlConnection(Db.ServerConnectionString))
            {
                server.Open();
                using var create = new MySqlCommand(
                    "CREATE DATABASE IF NOT EXISTS `" + Db.DatabaseName + "` CHARACTER SET utf8mb4", server);
                create.ExecuteNonQuery();
            }

            using var conn = Db.Open();
            foreach (string sql in Schema)
            {
                using var cmd = new MySqlCommand(sql, conn);
                cmd.ExecuteNonQuery();
            }

            MigratePassengerName(conn);
            MigrateContactNumbers(conn);
            MakePassengerUserNullable(conn);
            MigratePayment(conn);
            SeedAdmin(conn);
            SeedWallets(conn);
            SeedSampleData(conn);
            return null;
        }
        catch (Exception)
        {
            return "SeatIn could not set up its database.\n\n" +
                   "1. Open XAMPP and start MySQL.\n" +
                   "2. Check the connection settings in Db.cs.\n" +
                   "3. If you created tables by hand earlier with a different structure, " +
                   "drop the 'seatin' database in phpMyAdmin and start the app again.";
        }
    }

    private static string? ColumnInfo(MySqlConnection conn, string table, string column, string field)
    {
        using var c = Data.Cmd(conn, null,
            "SELECT " + field + " FROM information_schema.COLUMNS " +
            "WHERE TABLE_SCHEMA = @d AND TABLE_NAME = @t AND COLUMN_NAME = @c",
            ("d", Db.DatabaseName), ("t", table), ("c", column));
        return Convert.ToString(c.ExecuteScalar());
    }

    /// <summary>
    /// Brings an existing payment table up to date for real online payments (safe to run every start):
    /// gateway columns, paid_at may be empty while pending, and MariBank allowed as a method.
    /// </summary>
    private static void MigratePayment(MySqlConnection conn)
    {
        if (ColumnInfo(conn, "payment", "gateway_ref", "COLUMN_NAME") == null)
            Exec(conn, "ALTER TABLE payment ADD COLUMN gateway_ref VARCHAR(100) NULL");
        if (ColumnInfo(conn, "payment", "checkout_url", "COLUMN_NAME") == null)
            Exec(conn, "ALTER TABLE payment ADD COLUMN checkout_url VARCHAR(600) NULL");

        if (ColumnInfo(conn, "payment", "paid_at", "IS_NULLABLE") == "NO")
            Exec(conn, "ALTER TABLE payment MODIFY paid_at DATETIME NULL");

        string? type = ColumnInfo(conn, "payment", "method", "COLUMN_TYPE");
        if (type != null && type.StartsWith("enum(", StringComparison.OrdinalIgnoreCase) && !type.Contains("'MariBank'"))
        {
            var values = System.Text.RegularExpressions.Regex.Matches(type, "'([^']*)'")
                .Select(m => m.Groups[1].Value).ToList();
            values.Add("MariBank");
            string list = string.Join(",", values.Select(v => "'" + v.Replace("'", "''") + "'"));
            Exec(conn, "ALTER TABLE payment MODIFY COLUMN method ENUM(" + list + ") NOT NULL");
        }
    }

    /// <summary>
    /// Passengers store first/middle/last name. full_name stays available as a read-only
    /// generated column so existing queries keep working (safe to run every start).
    /// </summary>
    private static void MigratePassengerName(MySqlConnection conn)
    {
        bool hasFirst = ColumnInfo(conn, "passenger", "first_name", "COLUMN_NAME") != null;
        bool hasFull = ColumnInfo(conn, "passenger", "full_name", "COLUMN_NAME") != null;
        string extra = ColumnInfo(conn, "passenger", "full_name", "EXTRA") ?? "";

        if (!hasFirst)
        {
            Exec(conn, "ALTER TABLE passenger ADD COLUMN first_name VARCHAR(100) NOT NULL DEFAULT '' AFTER user_id");
            Exec(conn, "ALTER TABLE passenger ADD COLUMN middle_name VARCHAR(100) NULL AFTER first_name");
            Exec(conn, "ALTER TABLE passenger ADD COLUMN last_name VARCHAR(100) NOT NULL DEFAULT '' AFTER middle_name");
            if (hasFull && !extra.Contains("GENERATED", StringComparison.OrdinalIgnoreCase))
                Exec(conn, @"UPDATE passenger SET
                    first_name = TRIM(SUBSTRING_INDEX(full_name, ' ', 1)),
                    last_name = TRIM(SUBSTRING(full_name, CHAR_LENGTH(SUBSTRING_INDEX(full_name, ' ', 1)) + 1))");
        }

        if (hasFull && !extra.Contains("GENERATED", StringComparison.OrdinalIgnoreCase))
        {
            Exec(conn, "ALTER TABLE passenger DROP COLUMN full_name");
            hasFull = false;
        }

        if (!hasFull)
            Exec(conn, "ALTER TABLE passenger ADD COLUMN full_name VARCHAR(310) " +
                       "AS (TRIM(CONCAT_WS(' ', first_name, middle_name, last_name))) VIRTUAL");
    }

    /// <summary>
    /// Makes every saved mobile number use the same format, +639 followed by 9 digits.
    /// Old rows saved as 09171234567 or 639171234567 are converted (safe to run every start).
    /// </summary>
    private static void MigrateContactNumbers(MySqlConnection conn)
    {
        Exec(conn, "UPDATE passenger SET contact_no = CONCAT('+63', SUBSTRING(contact_no, 2)) WHERE contact_no REGEXP '^09[0-9]{9}$'");
        Exec(conn, "UPDATE passenger SET contact_no = CONCAT('+', contact_no) WHERE contact_no REGEXP '^639[0-9]{9}$'");
    }

    private static void Exec(MySqlConnection conn, string sql)
    {
        using var c = new MySqlCommand(sql, conn);
        c.ExecuteNonQuery();
    }

    // Walk-in passengers have no user account, so passenger.user_id must allow NULL.
    private static void MakePassengerUserNullable(MySqlConnection conn)
    {
        try
        {
            using var chk = Data.Cmd(conn, null,
                @"SELECT IS_NULLABLE FROM information_schema.COLUMNS
                  WHERE TABLE_SCHEMA = @d AND TABLE_NAME = 'passenger' AND COLUMN_NAME = 'user_id'",
                ("d", Db.DatabaseName));
            string? nullable = chk.ExecuteScalar() as string;
            if (nullable == "NO")
            {
                using var alter = new MySqlCommand("ALTER TABLE passenger MODIFY user_id INT NULL", conn);
                alter.ExecuteNonQuery();
            }
        }
        catch (Exception) { }
    }

    /// <summary>Demo wallets for SeatInPay (only when the wallet table is empty).</summary>
    private static void SeedWallets(MySqlConnection conn)
    {
        using (var chk = new MySqlCommand("SELECT COUNT(*) FROM gw_wallet", conn))
            if (Convert.ToInt32(chk.ExecuteScalar()) > 0) return;

        var wallets = new (string Provider, string Mobile, string Owner, string Pin, decimal Balance)[]
        {
            ("GCash",    "09171234567", "Juan Dela Cruz", "1234",   10000m),
            ("GCash",    "09181112222", "Maria Santos",   "4321",   150m),
            ("MariBank", "09191234567", "Juan Dela Cruz", "123456", 10000m),
            ("MariBank", "09201112222", "Maria Santos",   "654321", 100m)
        };
        foreach (var w in wallets)
        {
            using var ins = Data.Cmd(conn, null,
                "INSERT IGNORE INTO gw_wallet (provider, mobile_no, owner_name, pin_hash, balance) VALUES (@p, @m, @o, @h, @b)",
                ("p", w.Provider), ("m", w.Mobile), ("o", w.Owner),
                ("h", BCrypt.Net.BCrypt.HashPassword(w.Pin)), ("b", w.Balance));
            ins.ExecuteNonQuery();
        }
    }

    private static void SeedAdmin(MySqlConnection conn)
    {
        using var chk = Data.Cmd(conn, null, "SELECT COUNT(*) FROM users WHERE role = 'Admin'");
        if (Convert.ToInt32(chk.ExecuteScalar()) > 0) return;

        using var ins = Data.Cmd(conn, null,
            "INSERT IGNORE INTO users (username, password_hash, role) VALUES (@u, @h, 'Admin')",
            ("u", "admin"), ("h", BCrypt.Net.BCrypt.HashPassword("Admin@123")));
        ins.ExecuteNonQuery();
    }

    private static void SeedSampleData(MySqlConnection conn)
    {
        foreach (string table in new[] { "route", "vehicle", "trip" })
        {
            using var c = new MySqlCommand("SELECT COUNT(*) FROM " + table, conn);
            if (Convert.ToInt32(c.ExecuteScalar()) > 0) return;
        }

        var routes = new (string From, string To, decimal Fare)[]
        {
            ("Sto. Tomas", "Manila", 150m),
            ("Manila", "Sto. Tomas", 150m),
            ("Sto. Tomas", "Batangas City", 90m),
            ("Batangas City", "Manila", 220m),
            ("Manila", "Baguio", 480m),
            ("Manila", "Lucena", 230m)
        };
        var routeIds = new List<int>();
        foreach (var r in routes)
        {
            using var c = Data.Cmd(conn, null,
                "INSERT INTO route (origin, destination, base_fare) VALUES (@o, @d, @f)",
                ("o", r.From), ("d", r.To), ("f", r.Fare));
            c.ExecuteNonQuery();
            routeIds.Add((int)c.LastInsertedId);
        }

        var vehicles = new (string Plate, string Type, int Cap)[]
        {
            ("ABC 1234", "Bus", 40),
            ("XYZ 5678", "Van", 15),
            ("DEF 4321", "Bus", 40),
            ("GHI 8765", "Van", 15)
        };
        var vehicleIds = new List<int>();
        foreach (var v in vehicles)
        {
            using var c = Data.Cmd(conn, null,
                "INSERT INTO vehicle (plate_no, type, capacity) VALUES (@p, @t, @c)",
                ("p", v.Plate), ("t", v.Type), ("c", v.Cap));
            c.ExecuteNonQuery();
            vehicleIds.Add((int)c.LastInsertedId);
        }

        for (int i = 0; i < 12; i++)
        {
            int vIndex = i % vehicles.Length;
            DateTime departure = DateTime.Today.AddDays(1 + i / 4).AddHours(6 + (i % 4) * 4);
            using var c = Data.Cmd(conn, null,
                "INSERT INTO trip (route_id, vehicle_id, departure, status, is_archived) VALUES (@r, @v, @d, 'Scheduled', 0)",
                ("r", routeIds[i % routeIds.Count]), ("v", vehicleIds[vIndex]), ("d", departure));
            c.ExecuteNonQuery();
            Data.CreateSeats(conn, null, (int)c.LastInsertedId, vehicles[vIndex].Cap);
        }
    }
}