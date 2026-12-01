using System.Data;
using System.Text;

namespace SeatIn;

/// <summary>Passenger area: see own reservations, pay held seats, cancel, view and print tickets.</summary>
public class MyBookingsForm : Form
{
    private readonly DataGridView grid = new() { Dock = DockStyle.Fill };
    private readonly TextBox txtSearch = new() { Width = 220 };
    private readonly ComboBox cboStatus = new() { Width = 130, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Label lblCount = new() { AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(12, 8, 0, 0) };

    public MyBookingsForm()
    {
        Session.RequireLogin();
        Text = "SeatIn - My Bookings";
        ClientSize = new Size(1000, 600);
        MinimumSize = new Size(860, 480);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.White;
        Font = Theme.Ui();

        cboStatus.Items.AddRange(new object[] { "All", "Pending", "Paid", "Cancelled", "Expired" });
        cboStatus.SelectedIndex = 0;
        Theme.StyleGrid(grid);

        var filters = Theme.Bar();
        filters.Controls.Add(Theme.Lbl("Search"));
        filters.Controls.Add(txtSearch);
        filters.Controls.Add(Theme.Lbl("Status"));
        filters.Controls.Add(cboStatus);
        filters.Controls.Add(Theme.MakeButton("Search", (_, _) => LoadData(), true, 100));
        filters.Controls.Add(Theme.MakeButton("Reset", (_, _) =>
        {
            txtSearch.Clear();
            cboStatus.SelectedIndex = 0;
            LoadData();
        }, false, 90));
        filters.Controls.Add(lblCount);
        txtSearch.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { LoadData(); e.SuppressKeyPress = true; }
        };

        var actions = Theme.Bar();
        actions.Controls.Add(Theme.MakeButton("Pay Now", (_, _) => PayNow()));
        actions.Controls.Add(Theme.MakeButton("View Ticket", (_, _) => ViewTicket(), false));
        actions.Controls.Add(Theme.MakeButton("Cancel Reservation", (_, _) => CancelSelected(), false, 170));
        actions.Controls.Add(Theme.MakeButton("Close", (_, _) => Close(), false, 100));

        Controls.Add(grid);
        Controls.Add(actions);
        Controls.Add(filters);
        Controls.Add(Theme.HeaderBand("My Bookings  -  " + Session.FullName, 56));

        Shown += (_, _) => LoadData();
    }

    private void LoadData()
    {
        Safe.Run(() =>
        {
            var sql = new StringBuilder(@"
                SELECT rv.reservation_id,
                       rv.reference_no AS `Reference`,
                       CONCAT(r.origin, ' to ', r.destination) AS `Route`,
                       t.departure AS `Departure`,
                       s.seat_no AS `Seat`,
                       rv.total_fare AS `Fare (PHP)`,
                       rv.status AS `Status`,
                       rv.created_at AS `Booked On`
                FROM reservation rv
                JOIN trip t ON t.trip_id = rv.trip_id
                JOIN route r ON r.route_id = t.route_id
                LEFT JOIN seat s ON s.reservation_id = rv.reservation_id
                WHERE rv.user_id = @uid AND rv.is_archived = 0");

            var ps = new List<(string, object?)> { ("uid", Session.UserId) };
            if (cboStatus.SelectedIndex > 0)
            {
                sql.Append(" AND rv.status = @st");
                ps.Add(("st", cboStatus.Text));
            }
            if (txtSearch.Text.Trim().Length > 0)
            {
                sql.Append(" AND (rv.reference_no LIKE @q OR r.origin LIKE @q OR r.destination LIKE @q)");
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

    private void PayNow() => Safe.Run(() =>
    {
        int? id = Theme.GridId(grid, "reservation_id");
        if (id == null) { Msg.Info("Please select a reservation first."); return; }
        if (Theme.GridText(grid, "Status") != "Pending")
            throw new UserException("Only reservations with status Pending can be paid.");

        var v = FieldDialog.Ask(this, "Pay Reservation",
            new[] { new Field("m", "Payment method", FieldKind.Combo, "", Data.OnlineMethods) }, null, "Pay Now");
        if (v == null) return;

        using var conn = Db.Open();
        string ticketNo = Data.Pay(conn, id.Value, v["m"]);
        Audit.Log("Payment approved, ticket " + ticketNo + " issued (online)");
        using (var t = new TicketForm(ticketNo)) t.ShowDialog(this);
        LoadData();
    });

    private void ViewTicket() => Safe.Run(() =>
    {
        int? id = Theme.GridId(grid, "reservation_id");
        if (id == null) { Msg.Info("Please select a reservation first."); return; }
        using var conn = Db.Open();
        string? ticketNo = Data.TicketNoFor(conn, id.Value);
        if (ticketNo == null)
        {
            Msg.Info("No ticket has been issued for this booking. Tickets are issued once payment is approved.");
            return;
        }
        using var t = new TicketForm(ticketNo);
        t.ShowDialog(this);
    });

    private void CancelSelected() => Safe.Run(() =>
    {
        int? id = Theme.GridId(grid, "reservation_id");
        if (id == null) { Msg.Info("Please select a reservation first."); return; }
        if (!Msg.Confirm("Cancel this reservation? The seat will be released.")) return;

        using var conn = Db.Open();
        Data.Cancel(conn, id.Value);
        Audit.Log("Reservation " + Theme.GridText(grid, "Reference") + " cancelled by passenger");
        LoadData();
    });
}
