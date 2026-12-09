namespace SeatIn;

/// <summary>Admin counter ticketing: pick a seat, enter the passenger, take payment, print the ticket.</summary>
public class WalkInForm : Form
{
    private readonly int tripId;
    private readonly SeatPicker picker = new();
    private readonly Label lblTrip = new();
    private readonly Label lblInfo = new();
    private readonly Label lblSeat = new();
    private readonly Label lblFare = new();
    private readonly Label lblError = new();
    private readonly TextBox txtFirst = new();
    private readonly TextBox txtMiddle = new();
    private readonly TextBox txtLast = new();
    private readonly TextBox txtPrefix = new();
    private readonly TextBox txtContact = new();
    private readonly ComboBox cboType = new();
    private readonly ComboBox cboMethod = new();
    private readonly Button btnPay;
    private decimal baseFare;

    public WalkInForm(int tripId)
    {
        Session.RequireAdmin();
        this.tripId = tripId;

        Text = "SeatIn - Walk-in Ticket";
        ClientSize = new Size(900, 660);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.White;
        Font = Theme.Ui();

        Controls.Add(Theme.HeaderBand("Counter Ticketing  -  Select Trip and Seat", 60));

        lblTrip.Font = Theme.Ui(14, true);
        lblTrip.AutoSize = true;
        lblTrip.Location = new Point(24, 76);
        lblInfo.ForeColor = Theme.Muted;
        lblInfo.AutoSize = true;
        lblInfo.Location = new Point(26, 108);

        var legend = SeatPicker.Legend();
        legend.Location = new Point(26, 138);
        picker.Bounds = new Rectangle(24, 172, 420, 470);
        picker.BorderStyle = BorderStyle.FixedSingle;
        picker.SelectionChanged += (_, _) => UpdateFare();

        Controls.AddRange(new Control[] { lblTrip, lblInfo, legend, picker });

        int x = 490, y = 76;
        Controls.Add(new Label { Text = "Passenger", Font = Theme.Ui(12, true), AutoSize = true, Location = new Point(x, y) });
        y += 38;
        int gap = 8;
        int colW = (380 - gap * 2) / 3;
        int x2 = x + colW + gap;
        int x3 = x2 + colW + gap;
        Controls.Add(new Label { Text = "First name", AutoSize = true, Location = new Point(x, y) });
        Controls.Add(new Label { Text = "Middle name (opt.)", AutoSize = true, Location = new Point(x2, y) });
        Controls.Add(new Label { Text = "Last name", AutoSize = true, Location = new Point(x3, y) });
        txtFirst.SetBounds(x, y + 22, colW, 28);
        txtMiddle.SetBounds(x2, y + 22, colW, 28);
        txtLast.SetBounds(x3, y + 22, colW, 28);
        txtFirst.MaxLength = txtMiddle.MaxLength = txtLast.MaxLength = 100;
        y += 60;
        Controls.Add(new Label { Text = "Mobile number (e.g. 171234567)", AutoSize = true, Location = new Point(x, y) });
        txtPrefix.Text = "+639";
        txtPrefix.ReadOnly = true;
        txtPrefix.TabStop = false;
        txtPrefix.TextAlign = HorizontalAlignment.Center;
        txtPrefix.BackColor = Color.FromArgb(246, 244, 242);
        txtPrefix.SetBounds(x, y + 22, 52, 28);
        txtContact.SetBounds(x + 58, y + 22, 380 - 58, 28);
        txtContact.MaxLength = 13; // room for a pasted 09... / 639... number; it is trimmed to 9 digits below
        txtContact.KeyPress += (_, e) =>
        {
            if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true;
        };
        txtContact.TextChanged += (_, _) =>
        {
            string clean = Rules.NormalizeMobileDigits(txtContact.Text);
            if (clean != txtContact.Text)
            {
                txtContact.Text = clean;
                txtContact.SelectionStart = clean.Length;
            }
        };
        y += 60;
        Controls.Add(new Label { Text = "Passenger type", AutoSize = true, Location = new Point(x, y) });
        cboType.SetBounds(x, y + 22, 380, 28);
        cboType.DropDownStyle = ComboBoxStyle.DropDownList;
        cboType.Items.AddRange(Data.PassengerTypes);
        cboType.SelectedIndex = 0;
        cboType.SelectedIndexChanged += (_, _) => UpdateFare();
        y += 60;
        Controls.Add(new Label { Text = "Payment method", AutoSize = true, Location = new Point(x, y) });
        cboMethod.SetBounds(x, y + 22, 380, 28);
        cboMethod.DropDownStyle = ComboBoxStyle.DropDownList;
        cboMethod.Items.AddRange(Data.CounterMethods);
        cboMethod.SelectedIndex = 0;
        y += 66;
        Controls.AddRange(new Control[] { txtFirst, txtMiddle, txtLast, txtPrefix, txtContact, cboType, cboMethod });

        lblSeat.Font = Theme.Ui(11, true);
        lblSeat.AutoSize = true;
        lblSeat.Location = new Point(x, y);
        lblFare.Font = Theme.Ui(16, true);
        lblFare.ForeColor = Theme.Primary;
        lblFare.AutoSize = true;
        lblFare.Location = new Point(x, y + 28);
        y += 76;
        lblError.ForeColor = Theme.Danger;
        lblError.AutoSize = false;
        lblError.Bounds = new Rectangle(x, y, 380, 40);
        y += 44;
        btnPay = Theme.MakeButton("Pay and Issue Ticket", (_, _) => Submit(), true, 380, 46);
        btnPay.Location = new Point(x, y);
        Controls.AddRange(new Control[] { lblSeat, lblFare, lblError, btnPay });

        Shown += (_, _) => InitData();
        UpdateFare();
    }

    private void InitData()
    {
        bool ok = false;
        Safe.Run(() =>
        {
            using var conn = Db.Open();
            using (var c = Data.Cmd(conn, null,
                @"SELECT r.origin, r.destination, t.departure, v.type, v.plate_no, r.base_fare
                  FROM trip t JOIN route r ON r.route_id = t.route_id
                  JOIN vehicle v ON v.vehicle_id = t.vehicle_id
                  WHERE t.trip_id = @t AND t.is_archived = 0 AND t.status = 'Scheduled' AND t.departure > NOW()",
                ("t", tripId)))
            using (var rd = c.ExecuteReader())
            {
                if (!rd.Read()) throw new UserException("This trip is no longer open for booking.");
                lblTrip.Text = rd.GetString(0) + "  to  " + rd.GetString(1);
                lblInfo.Text = rd.GetString(3) + " " + rd.GetString(4) + "   |   Departs " +
                               rd.GetDateTime(2).ToString("MMM dd, yyyy  hh:mm tt");
                baseFare = rd.GetDecimal(5);
            }
            picker.LoadSeats(conn, tripId);
            ok = true;
        });
        UpdateFare();
        if (!ok) BeginInvoke(new Action(Close));
    }

    private void UpdateFare()
    {
        string type = cboType.Text.Length == 0 ? "Regular" : cboType.Text;
        decimal fare = Data.ComputeFare(baseFare, type);
        decimal rate = Data.DiscountRate(type);
        lblSeat.Text = "Selected seat: " + (picker.SelectedSeatId == null ? "none" : Data.SeatLabel(picker.SelectedSeatNo));
        lblFare.Text = "Total: PHP " + fare.ToString("N2") + (rate > 0 ? "   (" + (int)(rate * 100) + "% discount)" : "");
        if (btnPay != null) btnPay.Enabled = picker.SelectedSeatId != null;
    }

    private void Submit()
    {
        lblError.Text = "";
        if (picker.SelectedSeatId == null)
        {
            lblError.Text = "Please pick an available seat first.";
            return;
        }
        string first = txtFirst.Text.Trim();
        string middle = txtMiddle.Text.Trim();
        string last = txtLast.Text.Trim();
        string digits = Rules.NormalizeMobileDigits(txtContact.Text);
        string? err = Rules.NamePart(first, "First name", true)
                      ?? Rules.NamePart(middle, "Middle name", false)
                      ?? Rules.NamePart(last, "Last name", true)
                      ?? Rules.MobileDigits(digits);
        if (err != null)
        {
            lblError.Text = err;
            return;
        }

        try
        {
            string method = cboMethod.Text;
            int seatNo = picker.SelectedSeatNo;
            string seatLabel = Data.SeatLabel(seatNo);
            (int ReservationId, string Reference, decimal Fare) res;
            using (var conn = Db.Open())
            {
                res = Data.Reserve(conn, tripId, picker.SelectedSeatId.Value, null,
                    (first + " " + last).Trim(), "+639" + digits, "Walk-in", cboType.Text,
                    walkInFirst: first, walkInMiddle: middle.Length == 0 ? null : middle, walkInLast: last);
            }

            string? ticketNo;
            if (method == "Cash")
            {
                using var conn = Db.Open();
                ticketNo = Data.PayCash(conn, res.ReservationId);
            }
            else
            {
                ticketNo = CheckoutForm.Run(this, res.ReservationId, method);
            }

            if (ticketNo == null)
            {
                Msg.Info("The payment was not completed. The seat is on hold: open the Bookings tab to finish it or cancel it.");
                DialogResult = DialogResult.Cancel;
                Close();
                return;
            }

            Audit.Log("Walk-in ticket " + ticketNo + " issued (" + method + "), seat " + seatLabel + " on trip " + tripId);
            using (var t = new TicketForm(ticketNo)) t.ShowDialog(this);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (UserException ex)
        {
            lblError.Text = ex.Message;
            Safe.Run(() => { using var c = Db.Open(); picker.LoadSeats(c, tripId); });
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