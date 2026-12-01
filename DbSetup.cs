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
            full_name VARCHAR(100) NOT NULL,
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
            status VARCHAR(15) NOT NULL DEFAULT 'Approved',
            paid_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
            CONSTRAINT fk_pay_res FOREIGN KEY (reservation_id) REFERENCES reservation(reservation_id)
          ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",

        @"CREATE TABLE IF NOT EXISTS ticket (
            ticket_no VARCHAR(30) NOT NULL PRIMARY KEY,
            payment_id INT NOT NULL,
            issued_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
            CONSTRAINT fk_ticket_pay FOREIGN KEY (payment_id) REFERENCES payment(payment_id)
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

            MakePassengerUserNullable(conn);
            SeedAdmin(conn);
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
