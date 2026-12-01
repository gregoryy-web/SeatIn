using System.Data;
using MySqlConnector;

namespace SeatIn;

/// <summary>
/// Business rules and database helpers. Every query uses parameters (no string-built SQL
/// with user input) and every multi-step change runs inside a transaction.
/// </summary>
public static class Data
{
    public const int LockMinutes = 10;

    public static readonly string[] PassengerTypes = { "Regular", "Student", "Senior Citizen", "PWD" };
    public static readonly string[] OnlineMethods = { "GCash", "Maya", "Credit/Debit Card" };
    public static readonly string[] CounterMethods = { "Cash", "GCash", "Credit/Debit Card" };

    // ---------------------------------------------------------------- helpers
    public static MySqlCommand Cmd(MySqlConnection conn, MySqlTransaction? tx, string sql,
        params (string Name, object? Value)[] ps)
    {
        var c = new MySqlCommand(sql, conn, tx);
        foreach (var p in ps)
            c.Parameters.AddWithValue(p.Name, p.Value ?? DBNull.Value);
        return c;
    }

    public static DataTable Table(MySqlConnection conn, string sql, params (string Name, object? Value)[] ps)
    {
        using var cmd = Cmd(conn, null, sql, ps);
        var table = new DataTable();
        new MySqlDataAdapter(cmd).Fill(table);
        return table;
    }

    /// <summary>Runs a query returning (id, label) and gives back "id | label" strings for combo boxes.</summary>
    public static string[] Options(MySqlConnection conn, string sql)
    {
        var list = new List<string>();
        using var cmd = new MySqlCommand(sql, conn);
        using var rd = cmd.ExecuteReader();
        while (rd.Read())
            list.Add(Convert.ToInt32(rd.GetValue(0)) + " | " + rd.GetString(1));
        return list.ToArray();
    }

    public static int IdOf(string option) => int.Parse(option.Split('|')[0].Trim());

    // ---------------------------------------------------------------- fares
    public static decimal DiscountRate(string passengerType) =>
        passengerType is "Student" or "Senior Citizen" or "PWD" ? 0.20m : 0m;

    public static decimal ComputeFare(decimal baseFare, string passengerType) =>
        Math.Round(baseFare * (1m - DiscountRate(passengerType)), 2);

    // ---------------------------------------------------------------- seats
    public static void CreateSeats(MySqlConnection conn, MySqlTransaction? tx, int tripId, int capacity)
    {
        using var cmd = new MySqlCommand(
            "INSERT INTO seat (trip_id, seat_no, status) VALUES (@t, @n, 'Available')", conn, tx);
        cmd.Parameters.Add("t", MySqlDbType.Int32).Value = tripId;
        var n = cmd.Parameters.Add("n", MySqlDbType.Int32);
        for (int i = 1; i <= capacity; i++)
        {
            n.Value = i;
            cmd.ExecuteNonQuery();
        }
    }

    /// <summary>
    /// Frees seats whose hold has run out and marks their unpaid reservations Expired.
    /// Returns how many seats were released.
    /// </summary>
    public static int ReleaseExpired(MySqlConnection conn)
    {
        using (var c1 = new MySqlCommand(
            @"UPDATE reservation SET status = 'Expired'
              WHERE status = 'Pending' AND reservation_id IN
                (SELECT reservation_id FROM
                   (SELECT reservation_id FROM seat
                     WHERE status = 'Locked' AND lock_expiry < NOW() AND reservation_id IS NOT NULL) x)", conn))
        {
            c1.ExecuteNonQuery();
        }

        using var c2 = new MySqlCommand(
            @"UPDATE seat SET status = 'Available', reservation_id = NULL, lock_expiry = NULL
              WHERE status = 'Locked' AND lock_expiry < NOW()", conn);
        return c2.ExecuteNonQuery();
    }

    /// <summary>Scheduled job entry point (called by a timer). Never throws.</summary>
    public static int ReleaseExpiredQuiet()
    {
        try
        {
            using var conn = Db.Open();
            int n = ReleaseExpired(conn);
            if (n > 0) Audit.LogAnonymous("Auto-released " + n + " expired seat hold(s)");
            return n;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    // ---------------------------------------------------------------- reserve / pay / cancel
    /// <summary>
    /// Locks the seat and creates a Pending reservation in one transaction.
    /// The UPDATE ... WHERE status = 'Available' makes sure two people can never lock the same seat.
    /// For walk-ins, pass passengerId = null together with the name and contact.
    /// </summary>
    public static (int ReservationId, string Reference, decimal Fare) Reserve(
        MySqlConnection conn, int tripId, int seatId, int? passengerId,
        string? walkInName, string? walkInContact, string bookingType, string passengerType)
    {
        Session.RequireLogin();
        if (bookingType == "Walk-in")
            Session.RequireAdmin();
        else if (bookingType != "Online" || passengerId == null || passengerId != Session.PassengerId)
            throw new UnauthorizedAccessException();

        if (!PassengerTypes.Contains(passengerType))
            throw new UserException("Invalid passenger type.");

        ReleaseExpired(conn);

        using var tx = conn.BeginTransaction();
        try
        {
            decimal baseFare;
            using (var q = Cmd(conn, tx,
                @"SELECT r.base_fare FROM trip t JOIN route r ON r.route_id = t.route_id
                  WHERE t.trip_id = @t AND t.status = 'Scheduled' AND t.is_archived = 0 AND t.departure > NOW()",
                ("t", tripId)))
            {
                object? o = q.ExecuteScalar();
                if (o == null) throw new UserException("This trip is no longer open for booking.");
                baseFare = Convert.ToDecimal(o);
            }

            if (passengerId == null)
            {
                using var ip = Cmd(conn, tx,
                    "INSERT INTO passenger (user_id, full_name, contact_no, discount_type) VALUES (NULL, @n, @c, @d)",
                    ("n", walkInName), ("c", walkInContact), ("d", passengerType));
                ip.ExecuteNonQuery();
                passengerId = (int)ip.LastInsertedId;
            }
            else
            {
                // Never trust the screen for the discount: read it from the passenger record.
                using var pt = Cmd(conn, tx,
                    "SELECT discount_type FROM passenger WHERE passenger_id = @p", ("p", passengerId));
                passengerType = Convert.ToString(pt.ExecuteScalar()) ?? "Regular";
            }

            using (var lk = Cmd(conn, tx,
                "UPDATE seat SET status = 'Locked', lock_expiry = DATE_ADD(NOW(), INTERVAL " + LockMinutes +
                " MINUTE) WHERE seat_id = @s AND trip_id = @t AND status = 'Available'",
                ("s", seatId), ("t", tripId)))
            {
                if (lk.ExecuteNonQuery() != 1)
                    throw new UserException("Sorry, that seat was just taken. Please pick another seat.");
            }

            decimal fare = ComputeFare(baseFare, passengerType);
            string reference = "SI-" + Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant();
            int reservationId;
            using (var ins = Cmd(conn, tx,
                @"INSERT INTO reservation (trip_id, passenger_id, user_id, reference_no, booking_type, total_fare, status, is_archived, created_at)
                  VALUES (@t, @p, @u, @ref, @bt, @fare, 'Pending', 0, NOW())",
                ("t", tripId), ("p", passengerId), ("u", Session.UserId), ("ref", reference),
                ("bt", bookingType), ("fare", fare)))
            {
                ins.ExecuteNonQuery();
                reservationId = (int)ins.LastInsertedId;
            }

            using (var link = Cmd(conn, tx,
                "UPDATE seat SET reservation_id = @r WHERE seat_id = @s", ("r", reservationId), ("s", seatId)))
            {
                link.ExecuteNonQuery();
            }

            tx.Commit();
            return (reservationId, reference, fare);
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    /// <summary>Approves the payment, books the seat and issues the digital ticket. Returns the ticket number.</summary>
    public static string Pay(MySqlConnection conn, int reservationId, string method)
    {
        Session.RequireLogin();
        if (!CounterMethods.Contains(method) && !OnlineMethods.Contains(method))
            throw new UserException("Please choose a valid payment method.");

        using var tx = conn.BeginTransaction();
        try
        {
            decimal fare = 0m;
            string status = "";
            int? owner = null;
            using (var q = Cmd(conn, tx,
                "SELECT total_fare, status, user_id FROM reservation WHERE reservation_id = @r FOR UPDATE",
                ("r", reservationId)))
            using (var rd = q.ExecuteReader())
            {
                if (!rd.Read()) throw new UserException("Reservation not found.");
                fare = rd.GetDecimal(0);
                status = rd.GetString(1);
                owner = rd.IsDBNull(2) ? null : Convert.ToInt32(rd.GetValue(2));
            }

            if (!Session.IsAdmin && owner != Session.UserId)
                throw new UnauthorizedAccessException();
            if (status != "Pending")
                throw new UserException("This reservation can no longer be paid (" + status + ").");

            using (var seat = Cmd(conn, tx,
                @"UPDATE seat SET status = 'Booked', lock_expiry = NULL
                  WHERE reservation_id = @r AND status = 'Locked' AND lock_expiry >= NOW()",
                ("r", reservationId)))
            {
                if (seat.ExecuteNonQuery() != 1)
                    throw new UserException("Your seat hold has expired. Please book again.");
            }

            int paymentId;
            using (var pay = Cmd(conn, tx,
                @"INSERT INTO payment (reservation_id, amount, method, status, paid_at)
                  VALUES (@r, @a, @m, 'Approved', NOW())",
                ("r", reservationId), ("a", fare), ("m", method)))
            {
                pay.ExecuteNonQuery();
                paymentId = (int)pay.LastInsertedId;
            }

            using (var up = Cmd(conn, tx,
                "UPDATE reservation SET status = 'Paid' WHERE reservation_id = @r", ("r", reservationId)))
            {
                up.ExecuteNonQuery();
            }

            string ticketNo = "TKT-" + DateTime.Now.ToString("yyMMdd") + "-" + paymentId.ToString("D6");
            using (var tk = Cmd(conn, tx,
                "INSERT INTO ticket (ticket_no, payment_id, issued_at) VALUES (@n, @p, NOW())",
                ("n", ticketNo), ("p", paymentId)))
            {
                tk.ExecuteNonQuery();
            }

            tx.Commit();
            return ticketNo;
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    /// <summary>Cancels a reservation, refunds an approved payment and frees the seat.</summary>
    public static void Cancel(MySqlConnection conn, int reservationId)
    {
        Session.RequireLogin();
        using var tx = conn.BeginTransaction();
        try
        {
            string status = "";
            int? owner = null;
            using (var q = Cmd(conn, tx,
                "SELECT status, user_id FROM reservation WHERE reservation_id = @r FOR UPDATE",
                ("r", reservationId)))
            using (var rd = q.ExecuteReader())
            {
                if (!rd.Read()) throw new UserException("Reservation not found.");
                status = rd.GetString(0);
                owner = rd.IsDBNull(1) ? null : Convert.ToInt32(rd.GetValue(1));
            }

            if (!Session.IsAdmin && owner != Session.UserId)
                throw new UnauthorizedAccessException();
            if (status != "Pending" && status != "Paid")
                throw new UserException("Only pending or paid reservations can be cancelled.");
            if (!Session.IsAdmin && status != "Pending")
                throw new UserException("Paid tickets can only be cancelled and refunded at the terminal counter.");

            foreach (string sql in new[]
            {
                "UPDATE reservation SET status = 'Cancelled' WHERE reservation_id = @r",
                "UPDATE payment SET status = 'Refunded' WHERE reservation_id = @r AND status = 'Approved'",
                "UPDATE seat SET status = 'Available', reservation_id = NULL, lock_expiry = NULL WHERE reservation_id = @r"
            })
            {
                using var c = Cmd(conn, tx, sql, ("r", reservationId));
                c.ExecuteNonQuery();
            }

            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    public static string? TicketNoFor(MySqlConnection conn, int reservationId)
    {
        using var c = Cmd(conn, null,
            @"SELECT tk.ticket_no FROM ticket tk JOIN payment py ON py.payment_id = tk.payment_id
              JOIN reservation rv ON rv.reservation_id = py.reservation_id
              WHERE py.reservation_id = @r AND (@admin = 1 OR rv.user_id = @uid) LIMIT 1",
            ("r", reservationId), ("admin", Session.IsAdmin ? 1 : 0), ("uid", Session.UserId));
        return c.ExecuteScalar() as string;
    }
}
