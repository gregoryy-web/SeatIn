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
    // Must match the values allowed by payment.method (DbSetup adds MariBank to the enum).
    public static readonly string[] OnlineMethods = { "GCash", "MariBank", "Cash" };
    public static readonly string[] CounterMethods = { "Cash", "GCash", "MariBank" };

    public const int CashHoldMinutes = 30;      // passenger chose "pay cash at the counter"
    public const int GatewayHoldMinutes = 12;    // seat stays held while a SeatInPay checkout is open

    public static bool IsGateway(string method) => method == "GCash" || method == "MariBank";

    /// <summary>Payment column for grids (the payment table must be aliased as py).</summary>
    public const string PaymentStateSql =
        "CASE WHEN py.payment_id IS NULL THEN '-' " +
        "WHEN py.status = 'Approved' THEN CONCAT(py.method, ' - paid') " +
        "WHEN py.status = 'Refunded' THEN CONCAT(py.method, ' - refunded') " +
        "ELSE py.status END";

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
        string? walkInName, string? walkInContact, string bookingType, string passengerType,
        int holdMinutes = LockMinutes, string? walkInFirst = null, string? walkInMiddle = null, string? walkInLast = null)
    {
        if (holdMinutes < 1 || holdMinutes > 120) holdMinutes = LockMinutes;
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
                    "INSERT INTO passenger (user_id, first_name, middle_name, last_name, contact_no, discount_type) VALUES (NULL, @fn, @mn, @ln, @c, @d)",
                    ("fn", walkInFirst ?? SplitName(walkInName).First),
                    ("mn", string.IsNullOrWhiteSpace(walkInMiddle) ? (object)DBNull.Value : walkInMiddle.Trim()),
                    ("ln", walkInLast ?? SplitName(walkInName).Last),
                    ("c", Rules.NormalizeContact(walkInContact)), ("d", passengerType));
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
                "UPDATE seat SET status = 'Locked', lock_expiry = DATE_ADD(NOW(), INTERVAL " + holdMinutes +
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

    // ================================================================ payments
    private static (decimal Fare, string Status, int? Owner, string Reference) ReadReservation(
        MySqlConnection conn, MySqlTransaction? tx, int reservationId, bool forUpdate)
    {
        using var q = Cmd(conn, tx,
            "SELECT total_fare, status, user_id, reference_no FROM reservation WHERE reservation_id = @r" +
            (forUpdate ? " FOR UPDATE" : ""), ("r", reservationId));
        using var rd = q.ExecuteReader();
        if (!rd.Read()) throw new UserException("Reservation not found.");
        int? owner = rd.IsDBNull(2) ? null : Convert.ToInt32(rd.GetValue(2));
        if (!Session.IsAdmin && owner != Session.UserId) throw new UnauthorizedAccessException();
        return (rd.GetDecimal(0), rd.GetString(1), owner, rd.GetString(3));
    }

    /// <summary>Fare, reference and status of a booking the current user is allowed to see.</summary>
    public static (decimal Fare, string Reference, string Status) ReservationPayInfo(MySqlConnection conn, int reservationId)
    {
        Session.RequireLogin();
        var r = ReadReservation(conn, null, reservationId, false);
        return (r.Fare, r.Reference, r.Status);
    }

    /// <summary>One payment row per reservation (the table has a unique key on reservation_id).</summary>
    private static int UpsertPayment(MySqlConnection conn, MySqlTransaction tx, int reservationId, decimal amount,
        string method, string status, string? gatewayRef, string? checkoutUrl, bool paidNow)
    {
        int? existing = null;
        string existingStatus = "";
        using (var f = Cmd(conn, tx, "SELECT payment_id, status FROM payment WHERE reservation_id = @r FOR UPDATE",
                   ("r", reservationId)))
        using (var rd = f.ExecuteReader())
        {
            if (rd.Read())
            {
                existing = Convert.ToInt32(rd.GetValue(0));
                existingStatus = rd.GetString(1);
            }
        }
        if (existing != null && existingStatus == "Approved")
            throw new UserException("This booking is already paid.");

        string paidAt = paidNow ? "NOW()" : "NULL";
        if (existing == null)
        {
            using var ins = Cmd(conn, tx,
                "INSERT INTO payment (reservation_id, amount, method, status, paid_at, gateway_ref, checkout_url) " +
                "VALUES (@r, @a, @m, @s, " + paidAt + ", @g, @u)",
                ("r", reservationId), ("a", amount), ("m", method), ("s", status), ("g", gatewayRef), ("u", checkoutUrl));
            ins.ExecuteNonQuery();
            return (int)ins.LastInsertedId;
        }

        using var up = Cmd(conn, tx,
            "UPDATE payment SET amount = @a, method = @m, status = @s, paid_at = " + paidAt + ", " +
            "gateway_ref = COALESCE(@g, gateway_ref), checkout_url = COALESCE(@u, checkout_url) WHERE payment_id = @p",
            ("a", amount), ("m", method), ("s", status), ("g", gatewayRef), ("u", checkoutUrl), ("p", existing));
        up.ExecuteNonQuery();
        return existing.Value;
    }

    /// <summary>Admin takes cash at the counter: approves the payment and issues the ticket.</summary>
    public static string PayCash(MySqlConnection conn, int reservationId)
    {
        Session.RequireAdmin();
        return Finalize(conn, reservationId, "Cash", null, true);
    }
    
    /// <summary>
    /// Pays a booking the right way for its method: GCash/MariBank open the SeatInPay checkout,
    /// Cash is taken by an admin at the counter. Returns the ticket number.
    /// </summary>
    public static string Pay(MySqlConnection conn, int reservationId, string method, IWin32Window? owner = null)
    {
        Session.RequireLogin();

        if (IsGateway(method))
        {
            string? ticket = CheckoutForm.Run(owner, reservationId, method);
            if (ticket == null)
                throw new UserException("The payment was not completed.");
            return ticket;
        }

        if (method == "Cash")
        {
            if (!Session.IsAdmin)
                throw new UserException("Cash is paid at the counter. Your seat is held for " + CashHoldMinutes + " minutes.");
            return PayCash(conn, reservationId);
        }

        throw new UserException("Unsupported payment method.");
    }

    private static string Finalize(MySqlConnection conn, int reservationId, string method, string? gatewayRef,
        bool requireFreshHold)
    {
        using var tx = conn.BeginTransaction();
        try
        {
            string ticketNo = FinalizeIn(conn, tx, reservationId, method, gatewayRef, requireFreshHold);
            tx.Commit();
            return ticketNo;
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    /// <summary>Marks the booking Paid and issues the ticket inside a transaction the caller controls.</summary>
    public static string FinalizeIn(MySqlConnection conn, MySqlTransaction tx, int reservationId, string method,
        string? gatewayRef, bool requireFreshHold)
    {
        var res = ReadReservation(conn, tx, reservationId, true);
        if (res.Status != "Pending")
            throw new UserException("This reservation can no longer be paid (" + res.Status + ").");

        string holdRule = requireFreshHold ? " AND lock_expiry >= NOW()" : "";
        using (var seat = Cmd(conn, tx,
            "UPDATE seat SET status = 'Booked', lock_expiry = NULL " +
            "WHERE reservation_id = @r AND status = 'Locked'" + holdRule, ("r", reservationId)))
        {
            if (seat.ExecuteNonQuery() != 1)
                throw new UserException(requireFreshHold
                    ? "The seat hold has expired. Please book again."
                    : "The seat hold ended before the payment finished. Please book again.");
        }

        int paymentId = UpsertPayment(conn, tx, reservationId, res.Fare, method, "Approved", gatewayRef, null, true);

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
        return ticketNo;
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
            DateTime departure = DateTime.MinValue;
            using (var q = Cmd(conn, tx,
                @"SELECT rv.status, rv.user_id, t.departure FROM reservation rv
                  JOIN trip t ON t.trip_id = rv.trip_id
                  WHERE rv.reservation_id = @r FOR UPDATE",
                ("r", reservationId)))
            using (var rd = q.ExecuteReader())
            {
                if (!rd.Read()) throw new UserException("Reservation not found.");
                status = rd.GetString(0);
                owner = rd.IsDBNull(1) ? null : Convert.ToInt32(rd.GetValue(1));
                departure = rd.GetDateTime(2);
            }

            if (!Session.IsAdmin && owner != Session.UserId)
                throw new UnauthorizedAccessException();
            if (status != "Pending" && status != "Paid")
                throw new UserException("Only pending or paid bookings can be cancelled.");
            if (!Session.IsAdmin && departure <= DateTime.Now)
                throw new UserException("This trip has already departed, so the booking can no longer be cancelled.");

            foreach (string sql in new[]
            {
                // SeatInPay: money goes back to the wallet, unfinished checkouts are closed
                @"UPDATE gw_wallet w SET w.balance = w.balance + COALESCE((SELECT SUM(t.amount) FROM gw_transaction t
                    WHERE t.wallet_id = w.wallet_id AND t.reservation_id = @r AND t.status = 'Succeeded'), 0)
                  WHERE w.wallet_id IN (SELECT t2.wallet_id FROM gw_transaction t2
                    WHERE t2.reservation_id = @r AND t2.status = 'Succeeded')",
                "UPDATE gw_transaction SET status = 'Refunded' WHERE reservation_id = @r AND status = 'Succeeded'",
                @"UPDATE gw_transaction SET status = 'Cancelled', failure_reason = 'Booking cancelled', completed_at = NOW()
                  WHERE reservation_id = @r AND status IN ('Created', 'OtpSent', 'OtpVerified')",
                "UPDATE reservation SET status = 'Cancelled' WHERE reservation_id = @r",
                "UPDATE payment SET status = 'Refunded' WHERE reservation_id = @r AND status = 'Approved'",
                "UPDATE payment SET status = 'Failed' WHERE reservation_id = @r AND status = 'Pending'",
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

    /// <summary>Row letters like the bus mockup: seat 1 = 1A, seat 6 = 2B (four seats per row).</summary>
    public static string SeatLabel(int seatNo) =>
        (((seatNo - 1) / 4) + 1) + "ABCD"[(seatNo - 1) % 4].ToString();

    /// <summary>The same label as SQL, for grids and reports (the seat table must be aliased as s).</summary>
    /// <summary>Splits a typed full name into first name (first word) and last name (the rest).</summary>
    public static (string First, string Last) SplitName(string full)
    {
        full = (full ?? "").Trim();
        int i = full.IndexOf(' ');
        return i < 0 ? (full, "") : (full.Substring(0, i), full.Substring(i + 1).Trim());
    }

    public const string SeatSql =
        "CONCAT(((s.seat_no - 1) DIV 4) + 1, ELT(((s.seat_no - 1) MOD 4) + 1, 'A', 'B', 'C', 'D'))";

    /// <summary>Moves a Pending or Paid booking to another free seat on the same trip.</summary>
    public static void ChangeSeat(MySqlConnection conn, int reservationId, int newSeatId)
    {
        Session.RequireLogin();
        ReleaseExpired(conn);
        using var tx = conn.BeginTransaction();
        try
        {
            string status = "";
            int? owner = null;
            int tripId = 0;
            DateTime departure = DateTime.MinValue;
            string tripStatus = "";
            using (var q = Cmd(conn, tx,
                @"SELECT rv.status, rv.user_id, rv.trip_id, t.departure, t.status
                  FROM reservation rv JOIN trip t ON t.trip_id = rv.trip_id
                  WHERE rv.reservation_id = @r FOR UPDATE", ("r", reservationId)))
            using (var rd = q.ExecuteReader())
            {
                if (!rd.Read()) throw new UserException("Booking not found.");
                status = rd.GetString(0);
                owner = rd.IsDBNull(1) ? null : Convert.ToInt32(rd.GetValue(1));
                tripId = Convert.ToInt32(rd.GetValue(2));
                departure = rd.GetDateTime(3);
                tripStatus = rd.GetString(4);
            }

            if (!Session.IsAdmin && owner != Session.UserId) throw new UnauthorizedAccessException();
            if (status != "Pending" && status != "Paid")
                throw new UserException("Only pending or paid bookings can change seats.");
            if (tripStatus != "Scheduled" || departure <= DateTime.Now)
                throw new UserException("This trip has already departed, so the seat can no longer be changed.");

            int oldSeatId = 0;
            string oldStatus = "";
            DateTime? oldExpiry = null;
            using (var cur = Cmd(conn, tx,
                "SELECT seat_id, status, lock_expiry FROM seat WHERE reservation_id = @r FOR UPDATE",
                ("r", reservationId)))
            using (var rd = cur.ExecuteReader())
            {
                if (!rd.Read()) throw new UserException("This booking has no seat to change.");
                oldSeatId = Convert.ToInt32(rd.GetValue(0));
                oldStatus = rd.GetString(1);
                oldExpiry = rd.IsDBNull(2) ? null : rd.GetDateTime(2);
            }
            if (oldSeatId == newSeatId) throw new UserException("That is already your seat.");

            using (var claim = Cmd(conn, tx,
                @"UPDATE seat SET status = @s, reservation_id = @r, lock_expiry = @e
                  WHERE seat_id = @n AND trip_id = @t AND status = 'Available'",
                ("s", oldStatus), ("r", reservationId), ("e", oldExpiry), ("n", newSeatId), ("t", tripId)))
            {
                if (claim.ExecuteNonQuery() != 1)
                    throw new UserException("Sorry, that seat was just taken. Please pick another one.");
            }

            using (var free = Cmd(conn, tx,
                "UPDATE seat SET status = 'Available', reservation_id = NULL, lock_expiry = NULL WHERE seat_id = @o",
                ("o", oldSeatId)))
            {
                free.ExecuteNonQuery();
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