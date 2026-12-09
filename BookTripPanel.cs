using System.Data;
using System.Text;

namespace SeatIn;

/// <summary>Passenger page: trips on the left, seat map and payment on the right.</summary>
public class BookTripPanel : UserControl, IRefreshable
{
    private readonly DataGridView grid = new() { Dock = DockStyle.Fill };
    private readonly TextBox txtSearch = new() { Width = 210 };
    private readonly CheckBox chkAny = new() { Text = "Any date", Checked = true, AutoSize = true, Margin = new Padding(8, 6, 4, 0) };
    private readonly DateTimePicker dtp = new() { Format = DateTimePickerFormat.Short, Width = 110, Enabled = false };
    private readonly Label lblSeatTitle = new();
    private readonly SeatPicker picker = new() { Dock = DockStyle.Fill };
    private readonly Label lblSeat = new();
    private readonly Label lblFareCaption = new();
    private readonly Label lblFare = new();
    private readonly Label lblTotal = new();
    private readonly Label lblError = new();
    private readonly ComboBox cboMethod = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190 };
    private readonly Button btnPay;
    private readonly Button btnHold;

    private bool loading;
    private int? tripId;
    private decimal baseFare;

    public BookTripPanel()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        Font = Theme.Ui();
        Theme.StyleGrid(grid);
        cboMethod.Items.AddRange(Data.OnlineMethods);
        cboMethod.SelectedIndex = 0;
        dtp.MinDate = DateTime.Today;

        btnPay = Theme.MakeButton("Pay and Get Ticket", (_, _) => Submit(true), true, 200, 44);
        btnPay.Dock = DockStyle.Fill;
        btnPay.Margin = new Padding(0);
        btnHold = Theme.MakeButton("Hold 10 min", (_, _) => Submit(false), false, 130, 44);
        btnHold.Dock = DockStyle.Right;
        btnHold.Margin = new Padding(0);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        layout.Controls.Add(BuildLeft(), 0, 0);
        layout.Controls.Add(BuildRight(), 1, 0);
        Controls.Add(layout);

        grid.SelectionChanged += (_, _) => OnTripChanged();
        picker.SelectionChanged += (_, _) => UpdateSummary();
        chkAny.CheckedChanged += (_, _) => dtp.Enabled = !chkAny.Checked;
        cboMethod.SelectedIndexChanged += (_, _) => UpdatePayText();
        UpdatePayText();
        txtSearch.TextChanged += (_, _) => LoadTrips(null);  // filter live as the user types
        UpdateSummary();
    }

    // ------------------------------------------------------------ layout
    private Control BuildLeft()
    {
        var p = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20, 18, 10, 18) };
        var bar = Theme.Bar();
        bar.Padding = new Padding(0, 6, 0, 6);
        bar.Controls.Add(txtSearch);
        bar.Controls.Add(chkAny);
        bar.Controls.Add(dtp);

        var title = new Label
        {
            Text = "Available Trips",
            Font = Theme.Ui(13, true),
            Dock = DockStyle.Top,
            Height = 34
        };
        p.Controls.Add(grid);
        p.Controls.Add(bar);
        p.Controls.Add(title);
        return p;
    }

    private Control BuildRight()
    {
        var p = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 18, 20, 18) };

        lblSeatTitle.Text = "Select a trip to see its seats";
        lblSeatTitle.Font = Theme.Ui(13, true);
        lblSeatTitle.Dock = DockStyle.Top;
        lblSeatTitle.Height = 34;

        var legend = SeatPicker.Legend();
        var legendHost = new Panel { Dock = DockStyle.Top, Height = 30 };
        legendHost.Controls.Add(legend);

        var summary = new Panel { Dock = DockStyle.Bottom, Height = 232, Padding = new Padding(0, 8, 0, 0) };
        var rows = new List<Control>
        {
            Row("Selected seat", lblSeat, 26),
            Row("Fare", lblFare, 26, lblFareCaption),
            Row("Total", lblTotal, 38),
            MethodRow(),
            lblError,
            ButtonRow()
        };
        for (int i = rows.Count - 1; i >= 0; i--) summary.Controls.Add(rows[i]);

        lblSeat.Font = Theme.Ui(10, true);
        lblFare.Font = Theme.Ui(10, true);
        lblTotal.Font = Theme.Ui(18, true);
        lblTotal.ForeColor = Theme.Primary;
        lblError.ForeColor = Theme.Danger;
        lblError.Dock = DockStyle.Top;
        lblError.Height = 28;

        p.Controls.Add(picker);
        p.Controls.Add(summary);
        p.Controls.Add(legendHost);
        p.Controls.Add(lblSeatTitle);
        return p;
    }

    private static Panel Row(string caption, Label value, int height, Label? captionLabel = null)
    {
        var row = new Panel { Dock = DockStyle.Top, Height = height };
        value.AutoSize = true;
        value.Dock = DockStyle.Right;
        value.TextAlign = ContentAlignment.MiddleRight;
        var cap = captionLabel ?? new Label();
        cap.Text = caption;
        cap.ForeColor = Theme.Muted;
        cap.Dock = DockStyle.Fill;
        cap.TextAlign = ContentAlignment.MiddleLeft;
        row.Controls.Add(cap);
        row.Controls.Add(value);
        return row;
    }

    private Panel MethodRow()
    {
        var row = new Panel { Dock = DockStyle.Top, Height = 38 };
        row.Controls.Add(new Label
        {
            Text = "Payment method",
            ForeColor = Theme.Muted,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        });
        cboMethod.Dock = DockStyle.Right;
        row.Controls.Add(cboMethod);
        return row;
    }

    private Panel ButtonRow()
    {
        var row = new Panel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(0, 4, 0, 0) };
        row.Controls.Add(btnPay);
        row.Controls.Add(btnHold);
        return row;
    }

    // ------------------------------------------------------------ data
    public void RefreshData() => LoadTrips(tripId);

    private void LoadTrips(int? keepTrip)
    {
        Safe.Run(() =>
        {
            var sql = new StringBuilder(@"
                SELECT t.trip_id,
                       CONCAT(r.origin, ' to ', r.destination) AS `Route`,
                       t.departure AS `Departure`,
                       CONCAT(v.type, ' ', v.plate_no) AS `Vehicle`,
                       r.base_fare AS `Fare (PHP)`,
                       (SELECT COUNT(*) FROM seat s WHERE s.trip_id = t.trip_id AND s.status = 'Available') AS `Seats Left`
                FROM trip t
                JOIN route r ON r.route_id = t.route_id
                JOIN vehicle v ON v.vehicle_id = t.vehicle_id
                WHERE t.is_archived = 0 AND t.status = 'Scheduled' AND t.departure >= @from");
            var ps = new List<(string, object?)>
            {
                ("from", chkAny.Checked ? DateTime.Now : dtp.Value.Date)
            };
            if (!chkAny.Checked)
            {
                sql.Append(" AND t.departure < @to");
                ps.Add(("to", dtp.Value.Date.AddDays(1)));
            }
            if (txtSearch.Text.Trim().Length > 0)
            {
                sql.Append(" AND (r.origin LIKE @q OR r.destination LIKE @q OR v.plate_no LIKE @q)");
                ps.Add(("q", "%" + txtSearch.Text.Trim() + "%"));
            }
            sql.Append(" ORDER BY t.departure");

            using var conn = Db.Open();
            Data.ReleaseExpired(conn);
            DataTable table = Data.Table(conn, sql.ToString(), ps.ToArray());

            loading = true;
            try
            {
                grid.DataSource = table;
                Theme.FinishGrid(grid, "trip_id");
                // Fit the columns to the panel so the trips list never scrolls sideways.
                grid.ScrollBars = ScrollBars.Vertical;
                foreach (DataGridViewColumn col in grid.Columns)
                    if (col.Visible) col.MinimumWidth = 40;
                if (keepTrip != null)
                {
                    foreach (DataGridViewRow row in grid.Rows)
                    {
                        if (Convert.ToInt32(row.Cells["trip_id"].Value) == keepTrip)
                        {
                            grid.CurrentCell = row.Cells["Route"];
                            break;
                        }
                    }
                }
            }
            finally
            {
                loading = false;
            }
            OnTripChanged();
        });
    }

    private void OnTripChanged()
    {
        if (loading) return;
        lblError.Text = "";
        int? id = Theme.GridId(grid, "trip_id");
        tripId = id;
        if (id == null)
        {
            lblSeatTitle.Text = "Select a trip to see its seats";
            picker.Clear();
            return;
        }

        baseFare = Convert.ToDecimal(grid.CurrentRow!.Cells["Fare (PHP)"].Value);
        lblSeatTitle.Text = "Select Seat  -  " + Theme.GridText(grid, "Vehicle");
        ReloadSeats();
    }

    private void ReloadSeats()
    {
        if (tripId == null) return;
        Safe.Run(() =>
        {
            using var conn = Db.Open();
            picker.LoadSeats(conn, tripId.Value);
        });
        UpdateSummary();
    }

    private void UpdateSummary()
    {
        string type = Session.DiscountType;
        decimal fare = Data.ComputeFare(baseFare, type);
        decimal rate = Data.DiscountRate(type);
        bool has = picker.SelectedSeatId != null;

        lblSeat.Text = has ? Data.SeatLabel(picker.SelectedSeatNo) : "tap a green seat";
        lblFareCaption.Text = rate > 0 ? "Fare (" + type + ", " + (int)(rate * 100) + "% off)" : "Fare (" + type + ")";
        lblFare.Text = tripId == null ? "-" : "PHP " + fare.ToString("N2");
        lblTotal.Text = has ? "PHP " + fare.ToString("N2") : "PHP 0.00";
        btnPay.Enabled = has;
        btnHold.Enabled = has;
    }

    // ------------------------------------------------------------ actions
    private void UpdatePayText()
    {
        btnPay.Text = cboMethod.Text == "Cash" ? "Reserve - Pay Cash at Counter" : "Pay with " + cboMethod.Text;
    }

    private void Submit(bool payNow)
    {
        lblError.Text = "";
        try
        {
            if (tripId == null || picker.SelectedSeatId == null)
                throw new UserException("Please select a trip and an available seat.");
            if (Session.PassengerId == null)
                throw new UserException("Your account has no passenger profile. Please sign up again.");

            string method = cboMethod.Text;
            bool cash = method == "Cash";
            int seatNo = picker.SelectedSeatNo;
            string seatLabel = Data.SeatLabel(seatNo);

            (int ReservationId, string Reference, decimal Fare) res;
            using (var conn = Db.Open())
            {
                res = Data.Reserve(conn, tripId.Value, picker.SelectedSeatId.Value, Session.PassengerId,
                    null, null, "Online", Session.DiscountType,
                    payNow && cash ? Data.CashHoldMinutes : Data.LockMinutes);
            }
            Audit.Log("Reserved seat " + seatLabel + " on trip " + tripId + " (ref " + res.Reference + ")");

            if (!payNow)
            {
                Msg.Info("Seat " + seatLabel + " is held for " + Data.LockMinutes + " minutes.\n" +
                         "Reference: " + res.Reference + "\n\n" +
                         "Open My Bookings to pay before the hold runs out, or the seat is released automatically.");
            }
            else if (cash)
            {
                Msg.Info("Seat " + seatLabel + " is held for " + Data.CashHoldMinutes + " minutes.\n\n" +
                         "Pay PHP " + res.Fare.ToString("N2") + " in cash at the terminal counter and show this reference:\n" +
                         res.Reference);
            }
            else
            {
                string? ticketNo = CheckoutForm.Run(FindForm(), res.ReservationId, method);
                if (ticketNo != null)
                {
                    using var t = new TicketForm(ticketNo);
                    t.ShowDialog(FindForm());
                }
                else
                {
                    Msg.Info("The payment was not completed. Your seat stays held for a few minutes, " +
                             "and you can finish paying from My Bookings.");
                }
            }
            LoadTrips(tripId);
        }
        catch (UserException ex)
        {
            lblError.Text = ex.Message;
            ReloadSeats();
        }
        catch (UnauthorizedAccessException)
        {
            lblError.Text = "You do not have permission to do that.";
        }
        catch (Exception)
        {
            lblError.Text = "Something went wrong. Please try again.";
        }
    }
}