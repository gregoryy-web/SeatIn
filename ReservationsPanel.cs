using System.Data;
using System.Text;

namespace SeatIn;

/// <summary>
/// Admin: all bookings (online and walk-in) with search, filter and sort,
/// walk-in ticketing, update, cancel and archive.
/// </summary>
public class ReservationsPanel : UserControl, IRefreshable
{
    private readonly TextBox txtSearch = new() { Width = 190 };
    private readonly ComboBox cboType = new() { Width = 110, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox cboStatus = new() { Width = 110, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckBox chkDates = new() { Text = "Booked between", AutoSize = true, Margin = new Padding(8, 6, 4, 0) };
    private readonly DateTimePicker dtpFrom = new() { Format = DateTimePickerFormat.Short, Width = 110, Enabled = false };
    private readonly DateTimePicker dtpTo = new() { Format = DateTimePickerFormat.Short, Width = 110, Enabled = false };
    private readonly CheckBox chkArchived = new() { Text = "Show archived", AutoSize = true, Margin = new Padding(8, 6, 8, 0) };
    private readonly DataGridView grid = new() { Dock = DockStyle.Fill };
    private readonly Label lblCount = new() { AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(12, 8, 0, 0) };

    public ReservationsPanel()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        Font = Theme.Ui();
        cboType.Items.AddRange(new object[] { "All", "Online", "Walk-in" });
        cboType.SelectedIndex = 0;
        cboStatus.Items.AddRange(new object[] { "All", "Pending", "Paid", "Cancelled", "Expired" });
        cboStatus.SelectedIndex = 0;
        dtpFrom.Value = DateTime.Today.AddDays(-30);
        dtpTo.Value = DateTime.Today;
        chkDates.CheckedChanged += (_, _) => dtpFrom.Enabled = dtpTo.Enabled = chkDates.Checked;
        Theme.StyleGrid(grid);

        var filters = Theme.Bar();
        filters.Controls.Add(Theme.Lbl("Search"));
        filters.Controls.Add(txtSearch);
        filters.Controls.Add(Theme.Lbl("Type"));
        filters.Controls.Add(cboType);
        filters.Controls.Add(Theme.Lbl("Status"));
        filters.Controls.Add(cboStatus);
        filters.Controls.Add(chkDates);
        filters.Controls.Add(dtpFrom);
        filters.Controls.Add(Theme.Lbl("and"));
        filters.Controls.Add(dtpTo);
        filters.Controls.Add(chkArchived);
        filters.Controls.Add(Theme.MakeButton("Reset", (_, _) => ResetFilters(), false, 90));
        filters.Controls.Add(lblCount);
        txtSearch.TextChanged += (_, _) => RefreshData();  // filter live as the user types
        // every other filter also applies the moment it is changed (Show archived, type, status, dates)
        chkArchived.CheckedChanged += (_, _) => RefreshData();
        cboType.SelectedIndexChanged += (_, _) => RefreshData();
        cboStatus.SelectedIndexChanged += (_, _) => RefreshData();
        chkDates.CheckedChanged += (_, _) => RefreshData();
        dtpFrom.ValueChanged += (_, _) => { if (chkDates.Checked) RefreshData(); };
        dtpTo.ValueChanged += (_, _) => { if (chkDates.Checked) RefreshData(); };

        var actions = Theme.Bar();
        actions.Controls.Add(Theme.MakeButton("Issue Walk-in Ticket", (_, _) => IssueWalkIn(), true, 190));
        actions.Controls.Add(Theme.MakeButton("Accept Cash", (_, _) => AcceptCash(), false, 130));
        actions.Controls.Add(Theme.MakeButton("Update Booking", (_, _) => UpdateBooking(), false, 150));
        actions.Controls.Add(Theme.MakeButton("Cancel Booking", (_, _) => CancelBooking(), false, 150));
        actions.Controls.Add(Theme.MakeButton("View Ticket", (_, _) => ViewTicket(), false, 120));
        actions.Controls.Add(Theme.MakeButton("Archive", (_, _) => SetArchived(true), false, 100));
        actions.Controls.Add(Theme.MakeButton("Restore", (_, _) => SetArchived(false), false, 100));

        Controls.Add(grid);
        Controls.Add(actions);
        Controls.Add(filters);
    }

    private void ResetFilters()
    {
        txtSearch.Clear();
        cboType.SelectedIndex = 0;
        cboStatus.SelectedIndex = 0;
        chkDates.Checked = false;
        chkArchived.Checked = false;
        RefreshData();
    }

    public void RefreshData()
    {
        Safe.Run(() =>
        {
            Session.RequireAdmin();
            var sql = new StringBuilder(@"
                SELECT rv.reservation_id,
                       rv.reference_no AS `Reference`,
                       p.full_name AS `Passenger`,
                       p.contact_no AS `Contact`,
                       rv.booking_type AS `Type`,
                       CONCAT(r.origin, ' to ', r.destination) AS `Route`,
                       t.departure AS `Departure`,
                       " + Data.SeatSql + @" AS `Seat`,
                       rv.total_fare AS `Fare (PHP)`,
                       rv.status AS `Status`,
                       " + Data.PaymentStateSql + @" AS `Payment`,
                       py.gateway_ref AS `Payment Ref`,
                       rv.created_at AS `Booked On`
                FROM reservation rv
                JOIN passenger p ON p.passenger_id = rv.passenger_id
                JOIN trip t ON t.trip_id = rv.trip_id
                JOIN route r ON r.route_id = t.route_id
                LEFT JOIN seat s ON s.reservation_id = rv.reservation_id
                LEFT JOIN payment py ON py.reservation_id = rv.reservation_id
                WHERE rv.is_archived = @arch");
            var ps = new List<(string, object?)> { ("arch", chkArchived.Checked ? 1 : 0) };

            if (cboType.SelectedIndex > 0)
            {
                sql.Append(" AND rv.booking_type = @bt");
                ps.Add(("bt", cboType.Text));
            }
            if (cboStatus.SelectedIndex > 0)
            {
                sql.Append(" AND rv.status = @st");
                ps.Add(("st", cboStatus.Text));
            }
            if (chkDates.Checked)
            {
                sql.Append(" AND rv.created_at >= @from AND rv.created_at < @to");
                ps.Add(("from", dtpFrom.Value.Date));
                ps.Add(("to", dtpTo.Value.Date.AddDays(1)));
            }
            if (txtSearch.Text.Trim().Length > 0)
            {
                sql.Append(" AND (rv.reference_no LIKE @q OR p.full_name LIKE @q OR p.contact_no LIKE @q)");
                ps.Add(("q", "%" + txtSearch.Text.Trim() + "%"));
            }
            sql.Append(" ORDER BY rv.created_at DESC");

            using var conn = Db.Open();
            Data.ReleaseExpired(conn);
            DataTable table = Data.Table(conn, sql.ToString(), ps.ToArray());
            grid.DataSource = table;
            Theme.FinishGrid(grid, "reservation_id");
            lblCount.Text = table.Rows.Count + " booking(s)";
        });
    }

    private void IssueWalkIn() => Safe.Run(() =>
    {
        Session.RequireAdmin();
        string[] trips;
        using (var conn = Db.Open())
        {
            trips = Data.Options(conn,
                @"SELECT t.trip_id, CONCAT(r.origin, ' to ', r.destination, '  -  ', DATE_FORMAT(t.departure, '%b %d, %h:%i %p'))
                  FROM trip t JOIN route r ON r.route_id = t.route_id
                  WHERE t.is_archived = 0 AND t.status = 'Scheduled' AND t.departure > NOW()
                  ORDER BY t.departure LIMIT 100");
        }
        if (trips.Length == 0) throw new UserException("There are no upcoming scheduled trips.");

        var v = FieldDialog.Ask(this, "Issue Walk-in Ticket",
            new[] { new Field("trip", "Select trip", FieldKind.Combo, "", trips) }, null, "Continue");
        if (v == null) return;

        using var f = new WalkInForm(Data.IdOf(v["trip"]));
        f.ShowDialog(FindForm());
        RefreshData();
    });

    private void AcceptCash() => Safe.Run(() =>
    {
        Session.RequireAdmin();
        int? id = Theme.GridId(grid, "reservation_id");
        if (id == null) { Msg.Info("Please select a booking first."); return; }
        if (Theme.GridText(grid, "Status") != "Pending")
            throw new UserException("Only pending bookings can be paid. This one is " + Theme.GridText(grid, "Status") + ".");
        if (!Msg.Confirm("Collect PHP " + Theme.GridText(grid, "Fare (PHP)") + " in cash for " +
                         Theme.GridText(grid, "Passenger") + " and issue the ticket?")) return;

        using var conn = Db.Open();
        string ticketNo = Data.PayCash(conn, id.Value);
        Audit.Log("Cash accepted at counter, ticket " + ticketNo);
        using (var t = new TicketForm(ticketNo)) t.ShowDialog(FindForm());
        RefreshData();
    });

    private void UpdateBooking() => Safe.Run(() =>
    {
        Session.RequireAdmin();
        int? id = Theme.GridId(grid, "reservation_id");
        if (id == null) { Msg.Info("Please select a booking first."); return; }

        int passengerId;
        string name, contact;
        using var conn = Db.Open();
        using (var c = Data.Cmd(conn, null,
            @"SELECT p.passenger_id, p.full_name, p.contact_no FROM reservation rv
              JOIN passenger p ON p.passenger_id = rv.passenger_id WHERE rv.reservation_id = @r", ("r", id)))
        using (var rd = c.ExecuteReader())
        {
            if (!rd.Read()) throw new UserException("Booking not found.");
            passengerId = Convert.ToInt32(rd.GetValue(0));
            name = rd.GetString(1);
            contact = rd.GetString(2);
        }

        var v = FieldDialog.Ask(this, "Update Booking", new[]
        {
            new Field("name", "Passenger name", FieldKind.Text, name),
            new Field("contact", "Mobile number", FieldKind.Text, contact)
        }, vals => Rules.FullName(vals["name"]) ?? Rules.Contact(vals["contact"]));
        if (v == null) return;

        using var up = Data.Cmd(conn, null,
            "UPDATE passenger SET first_name = @fn, middle_name = NULL, last_name = @ln, contact_no = @c WHERE passenger_id = @p",
            ("fn", Data.SplitName(v["name"]).First), ("ln", Data.SplitName(v["name"]).Last), ("c", Rules.NormalizeContact(v["contact"])), ("p", passengerId));
        up.ExecuteNonQuery();
        Audit.Log("Updated passenger details on booking " + Theme.GridText(grid, "Reference"));
        RefreshData();
    });

    private void CancelBooking() => Safe.Run(() =>
    {
        Session.RequireAdmin();
        int? id = Theme.GridId(grid, "reservation_id");
        if (id == null) { Msg.Info("Please select a booking first."); return; }
        if (!Msg.Confirm("Cancel this booking? A paid ticket is refunded and the seat is released.")) return;

        using var conn = Db.Open();
        Data.Cancel(conn, id.Value);
        Audit.Log("Cancelled booking " + Theme.GridText(grid, "Reference"));
        RefreshData();
    });

    private void ViewTicket() => Safe.Run(() =>
    {
        int? id = Theme.GridId(grid, "reservation_id");
        if (id == null) { Msg.Info("Please select a booking first."); return; }
        using var conn = Db.Open();
        string? ticketNo = Data.TicketNoFor(conn, id.Value);
        if (ticketNo == null)
        {
            Msg.Info("No ticket has been issued for this booking (it is not paid).");
            return;
        }
        using var t = new TicketForm(ticketNo);
        t.ShowDialog(this);
    });

    private void SetArchived(bool archive) => Safe.Run(() =>
    {
        Session.RequireAdmin();
        int? id = Theme.GridId(grid, "reservation_id");
        if (id == null) { Msg.Info("Please select a booking first."); return; }
        if (archive)
        {
            if (Theme.GridText(grid, "Status") == "Pending")
                throw new UserException("Cancel the pending booking before archiving it.");
            if (!Msg.Confirm("Archive this booking? It is hidden from active lists but kept in the database.")) return;
        }

        using var conn = Db.Open();
        using var up = Data.Cmd(conn, null,
            "UPDATE reservation SET is_archived = @a WHERE reservation_id = @r", ("a", archive ? 1 : 0), ("r", id));
        up.ExecuteNonQuery();
        Audit.Log((archive ? "Archived" : "Restored") + " booking " + Theme.GridText(grid, "Reference"));
        RefreshData();
    });
}