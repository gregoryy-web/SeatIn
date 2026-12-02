using System.Data;
using System.Text;

namespace SeatIn;

/// <summary>Passenger page: search/filter own bookings, pay, view ticket, change seat, cancel.</summary>
public class MyBookingsPanel : UserControl, IRefreshable
{
    private readonly DataGridView grid = new() { Dock = DockStyle.Fill };
    private readonly TextBox txtSearch = new() { Width = 230 };
    private readonly ComboBox cboStatus = new() { Width = 130, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Label lblCount = new() { AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(12, 8, 0, 0) };
    private readonly Button btnPay;
    private readonly Button btnTicket;
    private readonly Button btnChange;
    private readonly Button btnCancel;

    public MyBookingsPanel()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        Font = Theme.Ui();
        cboStatus.Items.AddRange(new object[] { "All", "Pending", "Paid", "Cancelled", "Expired" });
        cboStatus.SelectedIndex = 0;
        Theme.StyleGrid(grid);

        var filters = Theme.Bar();
        filters.Controls.Add(Theme.Lbl("Route / reference"));
        filters.Controls.Add(txtSearch);
        filters.Controls.Add(Theme.Lbl("Status"));
        filters.Controls.Add(cboStatus);
        filters.Controls.Add(Theme.MakeButton("Search", (_, _) => RefreshData(), true, 100));
        filters.Controls.Add(Theme.MakeButton("Reset", (_, _) =>
        {
            txtSearch.Clear();
            cboStatus.SelectedIndex = 0;
            RefreshData();
        }, false, 90));
        filters.Controls.Add(lblCount);
        txtSearch.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { RefreshData(); e.SuppressKeyPress = true; }
        };

        btnPay = Theme.MakeButton("Pay Now", (_, _) => PayNow(), true, 120);
        btnTicket = Theme.MakeButton("View / Print Ticket", (_, _) => ViewTicket(), false, 180);
        btnChange = Theme.MakeButton("Change Seat", (_, _) => ChangeSeat(), false, 140);
        btnCancel = Theme.MakeButton("Cancel Booking", (_, _) => CancelSelected(), false, 150);
        var actions = Theme.Bar();
        actions.Controls.AddRange(new Control[] { btnPay, btnTicket, btnChange, btnCancel });

        Controls.Add(grid);
        Controls.Add(actions);
        Controls.Add(filters);
        grid.SelectionChanged += (_, _) => UpdateButtons();
        UpdateButtons();
    }

    /// <summary>Buttons are only enabled when the action makes sense for the selected booking.</summary>
    private void UpdateButtons()
    {
        string status = Theme.GridText(grid, "Status");
        bool future = false;
        if (grid.CurrentRow != null && grid.Columns.Contains("Departure"))
        {
            object? d = grid.CurrentRow.Cells["Departure"].Value;
            future = d is DateTime dt && dt > DateTime.Now;
        }
        bool active = status == "Pending" || status == "Paid";
        btnPay.Enabled = status == "Pending";
        btnTicket.Enabled = status == "Paid";
        btnChange.Enabled = active && future;
        btnCancel.Enabled = active && future;
    }

    public void RefreshData()
    {
        Safe.Run(() =>
        {
            var sql = new StringBuilder(@"
                SELECT rv.reservation_id,
                       rv.trip_id,
                       rv.reference_no AS `Reference`,
                       CONCAT(r.origin, ' to ', r.destination) AS `Route`,
                       t.departure AS `Departure`,
                       " + Data.SeatSql + @" AS `Seat`,
                       rv.total_fare AS `Fare (PHP)`,
                       rv.status AS `Status`,
                       " + Data.PaymentStateSql + @" AS `Payment`,
                       rv.created_at AS `Booked On`
                FROM reservation rv
                JOIN trip t ON t.trip_id = rv.trip_id
                JOIN route r ON r.route_id = t.route_id
                LEFT JOIN seat s ON s.reservation_id = rv.reservation_id
                LEFT JOIN payment py ON py.reservation_id = rv.reservation_id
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
            Theme.FinishGrid(grid, "reservation_id", "trip_id");
            lblCount.Text = table.Rows.Count + " booking(s)";
            UpdateButtons();
        });
    }

    private void PayNow() => Safe.Run(() =>
    {
        int? id = Theme.GridId(grid, "reservation_id");
        if (id == null) { Msg.Info("Please select a booking first."); return; }

        var v = FieldDialog.Ask(FindForm(), "Pay Booking",
            new[] { new Field("m", "Payment method", FieldKind.Combo, "", Data.OnlineMethods) }, null, "Continue");
        if (v == null) return;
        string method = v["m"];

        if (method == "Cash")
        {
            Msg.Info("Pay in cash at the terminal counter and show this reference:\n" +
                     Theme.GridText(grid, "Reference") +
                     "\n\nThe seat is released automatically if the hold runs out first.");
            return;
        }

        string? ticketNo = CheckoutForm.Run(FindForm(), id.Value, method);
        if (ticketNo != null)
        {
            using var t = new TicketForm(ticketNo);
            t.ShowDialog(FindForm());
        }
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
            Msg.Info("No ticket has been issued for this booking yet. Tickets are issued once payment is approved.");
            return;
        }
        using var t = new TicketForm(ticketNo);
        t.ShowDialog(FindForm());
    });

    private void ChangeSeat() => Safe.Run(() =>
    {
        int? id = Theme.GridId(grid, "reservation_id");
        int? tripId = Theme.GridId(grid, "trip_id");
        if (id == null || tripId == null) { Msg.Info("Please select a booking first."); return; }

        using var conn = Db.Open();
        int currentSeatId;
        using (var c = Data.Cmd(conn, null, "SELECT seat_id FROM seat WHERE reservation_id = @r", ("r", id)))
        {
            object? o = c.ExecuteScalar();
            if (o == null) throw new UserException("This booking has no seat to change.");
            currentSeatId = Convert.ToInt32(o);
        }

        using var dlg = new ChangeSeatDialog(tripId.Value, currentSeatId, Theme.GridText(grid, "Seat"));
        if (dlg.ShowDialog(FindForm()) != DialogResult.OK || dlg.NewSeatId == null) return;

        Data.ChangeSeat(conn, id.Value, dlg.NewSeatId.Value);
        Audit.Log("Changed seat on booking " + Theme.GridText(grid, "Reference") + " to " + Data.SeatLabel(dlg.NewSeatNo));
        Msg.Info("Done. You are now in seat " + Data.SeatLabel(dlg.NewSeatNo) + ".");
        RefreshData();
    });

    private void CancelSelected() => Safe.Run(() =>
    {
        int? id = Theme.GridId(grid, "reservation_id");
        if (id == null) { Msg.Info("Please select a booking first."); return; }
        bool paid = Theme.GridText(grid, "Status") == "Paid";
        string warn = paid
            ? "Cancel this booking? Your payment will be marked as refunded and the seat is released."
            : "Cancel this booking? The seat will be released.";
        if (!Msg.Confirm(warn)) return;

        using var conn = Db.Open();
        Data.Cancel(conn, id.Value);
        Audit.Log("Booking " + Theme.GridText(grid, "Reference") + " cancelled by passenger");
        RefreshData();
    });
}
