using System.Data;
using System.Drawing.Printing;
using MySqlConnector;

namespace SeatIn;

/// <summary>Builds the printable reports (trip manifest, sales, passenger list, ticket).</summary>
public static class ReportService
{
    public static void Preview(IWin32Window? owner, ReportDocument doc)
    {
        try
        {
            using var dlg = new PrintPreviewDialog
            {
                Document = doc,
                UseAntiAlias = true,
                Width = 1050,
                Height = 780,
                StartPosition = FormStartPosition.CenterParent,
                ShowIcon = false,
                Text = "SeatIn - " + doc.Title
            };
            dlg.ShowDialog(owner);
        }
        catch (InvalidPrinterException)
        {
            throw new UserException("No printer was found. Install a printer such as \"Microsoft Print to PDF\" and try again.");
        }
    }

    /// <summary>
    /// Adds the fare computation to a payment table: Base Fare, Discount and VAT columns are worked out
    /// per row from the amount that was paid, which stays as the last column ("Total Paid").
    /// Returns the totals used for the summary box.
    /// </summary>
    private static FareTotals AddFareColumns(DataTable table, string amountColumn, string fareTypeColumn)
    {
        var totals = new FareTotals();
        DataColumn gross = table.Columns.Add("Base Fare", typeof(decimal));
        DataColumn disc = table.Columns.Add("Discount", typeof(decimal));
        DataColumn vat = table.Columns.Add("VAT 12%", typeof(decimal));
        DataColumn amount = table.Columns[amountColumn]!;

        foreach (DataRow r in table.Rows)
        {
            string type = Convert.ToString(r[fareTypeColumn]) ?? "Regular";
            FareParts p = Fare.Compute(Convert.ToDecimal(r[amount]), type);
            r[gross] = p.Gross;
            r[disc] = p.Discount;
            r[vat] = p.Vat;
            totals.Add(p, string.IsNullOrWhiteSpace(type) ? "Regular" : type);
        }

        // order: ..., Base Fare, Discount, VAT 12%, Total Paid
        gross.SetOrdinal(amount.Ordinal);
        disc.SetOrdinal(amount.Ordinal);
        vat.SetOrdinal(amount.Ordinal);
        amount.ColumnName = "Total Paid";
        return totals;
    }

    // ---------------------------------------------------------------- Trip manifest
    public static ReportDocument Manifest(int tripId)
    {
        Session.RequireAdmin();
        using var conn = Db.Open();

        string route = "", vehicle = "";
        DateTime departure = DateTime.Now;
        using (var c = Data.Cmd(conn, null,
            @"SELECT r.origin, r.destination, t.departure, v.plate_no, v.type
              FROM trip t JOIN route r ON r.route_id = t.route_id
              JOIN vehicle v ON v.vehicle_id = t.vehicle_id WHERE t.trip_id = @t", ("t", tripId)))
        using (var rd = c.ExecuteReader())
        {
            if (!rd.Read()) throw new UserException("Trip not found.");
            route = rd.GetString(0) + " to " + rd.GetString(1);
            departure = rd.GetDateTime(2);
            vehicle = rd.GetString(4) + " " + rd.GetString(3);
        }

        DataTable table = Data.Table(conn,
            @"SELECT " + Data.SeatSql + @" AS `Seat`,
                     p.full_name AS `Passenger`,
                     p.contact_no AS `Contact`,
                     p.discount_type AS `Fare Type`,
                     tk.ticket_no AS `Ticket No`,
                     rv.total_fare AS `Fare (PHP)`
              FROM reservation rv
              JOIN seat s ON s.reservation_id = rv.reservation_id
              JOIN passenger p ON p.passenger_id = rv.passenger_id
              JOIN payment py ON py.reservation_id = rv.reservation_id AND py.status = 'Approved'
              JOIN ticket tk ON tk.payment_id = py.payment_id
              WHERE rv.trip_id = @t AND rv.status = 'Paid'
              ORDER BY CAST(s.seat_no AS UNSIGNED)", ("t", tripId));

        FareTotals totals = AddFareColumns(table, "Fare (PHP)", "Fare Type");

        var doc = new ReportDocument(true) { Title = "Trip Manifest", Table = table, SummaryTitle = "Fare Computation (this trip)" };
        doc.HeaderLines.Add("Route: " + route);
        doc.HeaderLines.Add("Departure: " + departure.ToString("MMM dd, yyyy hh:mm tt"));
        doc.HeaderLines.Add("Vehicle: " + vehicle);
        doc.FooterLines.Add("Total passengers: " + table.Rows.Count);
        foreach (string line in Fare.TypeLines(totals)) doc.FooterLines.Add(line);
        doc.Summary.AddRange(Fare.Summary(totals, "TOTAL FARE COLLECTED"));
        return doc;
    }

    // ---------------------------------------------------------------- Sales
    public static ReportDocument Sales(DateTime from, DateTime to)
    {
        Session.RequireAdmin();
        using var conn = Db.Open();
        DataTable table = Data.Table(conn,
            @"SELECT py.paid_at AS `Paid At`,
                     rv.reference_no AS `Reference`,
                     CONCAT(r.origin, ' to ', r.destination) AS `Route`,
                     rv.booking_type AS `Type`,
                     py.method AS `Method`,
                     p.discount_type AS `Fare Type`,
                     py.amount AS `Amount (PHP)`
              FROM payment py
              JOIN reservation rv ON rv.reservation_id = py.reservation_id
              JOIN passenger p ON p.passenger_id = rv.passenger_id
              JOIN trip t ON t.trip_id = rv.trip_id
              JOIN route r ON r.route_id = t.route_id
              WHERE py.status = 'Approved' AND py.paid_at >= @f AND py.paid_at < @t
              ORDER BY py.paid_at",
            ("f", from.Date), ("t", to.Date.AddDays(1)));

        decimal online = 0m, walkIn = 0m;
        foreach (DataRow r in table.Rows)
        {
            decimal amt = Convert.ToDecimal(r["Amount (PHP)"]);
            if (Convert.ToString(r["Type"]) == "Walk-in") walkIn += amt; else online += amt;
        }

        FareTotals totals = AddFareColumns(table, "Amount (PHP)", "Fare Type");

        var doc = new ReportDocument(true) { Title = "Sales Report", Table = table, SummaryTitle = "Sales Computation" };
        doc.HeaderLines.Add("Period: " + from.ToString("MMM dd, yyyy") + " to " + to.ToString("MMM dd, yyyy"));
        doc.FooterLines.Add("Online sales: PHP " + online.ToString("N2"));
        doc.FooterLines.Add("Walk-in (counter) sales: PHP " + walkIn.ToString("N2"));
        doc.FooterLines.Add("Tickets sold: " + table.Rows.Count);
        foreach (string line in Fare.TypeLines(totals)) doc.FooterLines.Add(line);
        doc.Summary.AddRange(Fare.Summary(totals, "TOTAL SALES"));
        return doc;
    }

    // ---------------------------------------------------------------- Passenger list
    public static ReportDocument Passengers(DateTime from, DateTime to)
    {
        Session.RequireAdmin();
        using var conn = Db.Open();
        DataTable table = Data.Table(conn,
            @"SELECT p.full_name AS `Passenger`,
                     p.contact_no AS `Contact`,
                     p.discount_type AS `Fare Type`,
                     CONCAT(r.origin, ' to ', r.destination) AS `Route`,
                     t.departure AS `Departure`,
                     " + Data.SeatSql + @" AS `Seat`,
                     rv.booking_type AS `Type`,
                     rv.total_fare AS `Fare (PHP)`
              FROM reservation rv
              JOIN passenger p ON p.passenger_id = rv.passenger_id
              JOIN trip t ON t.trip_id = rv.trip_id
              JOIN route r ON r.route_id = t.route_id
              LEFT JOIN seat s ON s.reservation_id = rv.reservation_id
              WHERE rv.status = 'Paid' AND t.departure >= @f AND t.departure < @t
              ORDER BY t.departure, p.full_name",
            ("f", from.Date), ("t", to.Date.AddDays(1)));

        FareTotals totals = AddFareColumns(table, "Fare (PHP)", "Fare Type");

        var doc = new ReportDocument(true) { Title = "Passenger List", Table = table, SummaryTitle = "Fare Computation" };
        doc.HeaderLines.Add("Trips departing: " + from.ToString("MMM dd, yyyy") + " to " + to.ToString("MMM dd, yyyy"));
        doc.FooterLines.Add("Total passengers: " + table.Rows.Count);
        foreach (string line in Fare.TypeLines(totals)) doc.FooterLines.Add(line);
        doc.Summary.AddRange(Fare.Summary(totals, "TOTAL FARE"));
        return doc;
    }

    // ---------------------------------------------------------------- Ticket
    public static DataTable? Ticket(string ticketNo)
    {
        Session.RequireLogin();
        using var conn = Db.Open();
        using var cmd = Data.Cmd(conn, null,
            @"SELECT tk.ticket_no, tk.issued_at, rv.reference_no, p.full_name, p.discount_type,
                     r.origin, r.destination, t.departure, v.plate_no, v.type, s.seat_no, py.amount, py.method
              FROM ticket tk
              JOIN payment py ON py.payment_id = tk.payment_id
              JOIN reservation rv ON rv.reservation_id = py.reservation_id
              JOIN passenger p ON p.passenger_id = rv.passenger_id
              JOIN trip t ON t.trip_id = rv.trip_id
              JOIN route r ON r.route_id = t.route_id
              JOIN vehicle v ON v.vehicle_id = t.vehicle_id
              LEFT JOIN seat s ON s.reservation_id = rv.reservation_id
              WHERE tk.ticket_no = @n AND (@admin = 1 OR rv.user_id = @uid)",
            ("n", ticketNo), ("admin", Session.IsAdmin ? 1 : 0), ("uid", Session.UserId));
        using var rd = cmd.ExecuteReader();
        if (!rd.Read()) return null;

        var t = new DataTable();
        t.Columns.Add("Field");
        t.Columns.Add("Value");
        void Add(string field, string value) => t.Rows.Add(field, value);

        Add("Ticket No", rd.GetString(0));
        Add("Issued", rd.GetDateTime(1).ToString("MMM dd, yyyy hh:mm tt"));
        Add("Reference", rd.GetString(2));
        Add("Passenger", rd.GetString(3));
        Add("Fare Type", rd.GetString(4));
        Add("Route", rd.GetString(5) + " to " + rd.GetString(6));
        Add("Departure", rd.GetDateTime(7).ToString("MMM dd, yyyy hh:mm tt"));
        Add("Vehicle", rd.GetString(9) + " " + rd.GetString(8));
        Add("Seat", rd.IsDBNull(10) ? "-" : Data.SeatLabel(Convert.ToInt32(rd.GetValue(10))));
        FareParts fp = Fare.Compute(rd.GetDecimal(11), rd.GetString(4));
        Add("Base Fare", Fare.Money(fp.Gross));
        if (fp.Discount > 0m)
            Add("Discount (" + rd.GetString(4) + " " + (fp.DiscountRate * 100m).ToString("0") + "%)", "-" + Fare.Money(fp.Discount));
        if (Fare.IsVatExempt(rd.GetString(4)))
            Add("VAT", "Exempt (" + rd.GetString(4) + ")");
        else
            Add("VAT 12% (included)", Fare.Money(fp.Vat));
        Add("Total Paid", Fare.Money(fp.Total));
        // kept so the printed ticket can show the full computation box
        t.ExtendedProperties["fare"] = fp;
        t.ExtendedProperties["type"] = rd.GetString(4);
        Add("Payment Method", rd.GetString(12));
        return t;
    }

    public static ReportDocument TicketDoc(DataTable ticket)
    {
        var doc = new ReportDocument(false) { Title = "Digital Ticket", Table = ticket };
        if (ticket.ExtendedProperties["fare"] is FareParts fp)
        {
            string type = ticket.ExtendedProperties["type"] as string ?? "Regular";

            // The computation box below the table covers the fare, so those rows are left out of the table.
            DataTable details = ticket.Clone();
            foreach (DataRow r in ticket.Rows)
            {
                string field = Convert.ToString(r[0]) ?? "";
                if (field == "Base Fare" || field == "Total Paid" || field.StartsWith("Discount") || field.StartsWith("VAT"))
                    continue;
                details.ImportRow(r);
            }
            doc.Table = details;
            doc.SummaryTitle = "Fare Computation";
            doc.Summary.AddRange(Fare.TicketSummary(fp, type));
        }
        doc.HeaderLines.Add("Please present this ticket (or your reference number) at boarding.");
        doc.FooterLines.Add("Thank you for riding with SeatIn.");
        return doc;
    }
}
