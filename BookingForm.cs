namespace SeatIn;

/// <summary>
/// Seat map + payment. Used by passengers (online) and by the admin for walk-in counter tickets.
/// </summary>
public class BookingForm : Form
{
    private readonly int tripId;
    private readonly bool walkIn;

    private readonly Label lblTrip = new();
    private readonly Label lblInfo = new();
    private readonly FlowLayoutPanel seatPanel = new();
    private readonly Label lblSelected = new();
    private readonly Label lblFare = new();
    private readonly Label lblError = new();
    private readonly TextBox txtName = new();
    private readonly TextBox txtContact = new();
    private readonly ComboBox cboType = new();
    private readonly ComboBox cboMethod = new();

    private Button? selectedButton;
    private int? selectedSeatId;
    private int selectedSeatNo;
    private decimal baseFare;

    public BookingForm(int tripId, bool walkIn)
    {
        this.tripId = tripId;
        this.walkIn = walkIn;

        Text = walkIn ? "SeatIn - Walk-in Ticket" : "SeatIn - Reserve a Seat";
        ClientSize = new Size(880, 640);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.White;
        Font = Theme.Ui();

        Controls.Add(Theme.HeaderBand(walkIn ? "Walk-in Ticket (Counter)" : "Choose Your Seat", 60));
        BuildLeft();
        BuildRight();

        Shown += (_, _) => InitData();
    }

    private void BuildLeft()
    {
        lblTrip.Font = Theme.Ui(14, true);
        lblTrip.AutoSize = true;
        lblTrip.Location = new Point(24, 76);

        lblInfo.ForeColor = Theme.Muted;
        lblInfo.AutoSize = true;
        lblInfo.Location = new Point(26, 108);

        int lx = 26;
        foreach (var (text, color) in new[]
        {
            ("Available", Color.White), ("Selected", Theme.Accent),
            ("On hold", Color.FromArgb(255, 213, 128)), ("Booked", Color.FromArgb(190, 190, 190))
        })
        {
            var swatch = new Panel
            {
                BackColor = color,
                Size = new Size(18, 18),
                Location = new Point(lx, 144),
                BorderStyle = BorderStyle.FixedSingle
            };
            var lb = new Label { Text = text, AutoSize = true, Location = new Point(lx + 24, 142), ForeColor = Theme.Muted };
            Controls.Add(swatch);
            Controls.Add(lb);
            lx += 110;
        }

        seatPanel.Location = new Point(24, 176);
        seatPanel.Size = new Size(528, 380);
        seatPanel.AutoScroll = true;
        seatPanel.BackColor = Theme.Surface;
        seatPanel.Padding = new Padding(8);
        Controls.Add(seatPanel);

        lblSelected.Text = "Selected seat: none";
        lblSelected.Font = Theme.Ui(11, true);
        lblSelected.ForeColor = Theme.Primary;
        lblSelected.AutoSize = true;
        lblSelected.Location = new Point(26, 570);

        Controls.Add(lblTrip);
        Controls.Add(lblInfo);
        Controls.Add(lblSelected);
    }

    private void BuildRight()
    {
        int x = 590;
        int y = 76;

        Controls.Add(new Label { Text = "Passenger", Font = Theme.Ui(12, true), AutoSize = true, Location = new Point(x, y) });
        y += 36;

        if (walkIn)
        {
            Controls.Add(new Label { Text = "Full name", AutoSize = true, Location = new Point(x, y) });
            txtName.SetBounds(x, y + 22, 270, 28);
            txtName.MaxLength = 100;
            Controls.Add(txtName);
            y += 60;

            Controls.Add(new Label { Text = "Mobile number", AutoSize = true, Location = new Point(x, y) });
            txtContact.SetBounds(x, y + 22, 270, 28);
            txtContact.MaxLength = 13;
            Controls.Add(txtContact);
            y += 60;

            Controls.Add(new Label { Text = "Passenger type", AutoSize = true, Location = new Point(x, y) });
            cboType.SetBounds(x, y + 22, 270, 28);
            cboType.DropDownStyle = ComboBoxStyle.DropDownList;
            cboType.Items.AddRange(Data.PassengerTypes);
            cboType.SelectedIndex = 0;
            cboType.SelectedIndexChanged += (_, _) => UpdateFare();
            Controls.Add(cboType);
            y += 60;
        }
        else
        {
            Controls.Add(new Label
            {
                Text = Session.FullName + "\n" + Session.DiscountType + " passenger",
                AutoSize = true,
                Location = new Point(x, y),
                ForeColor = Theme.Muted
            });
            y += 60;
        }

        lblFare.Font = Theme.Ui(12, true);
        lblFare.AutoSize = false;
        lblFare.Bounds = new Rectangle(x, y, 280, 52);
        Controls.Add(lblFare);
        y += 60;

        Controls.Add(new Label { Text = "Payment method", AutoSize = true, Location = new Point(x, y) });
        cboMethod.SetBounds(x, y + 22, 270, 28);
        cboMethod.DropDownStyle = ComboBoxStyle.DropDownList;
        cboMethod.Items.AddRange(walkIn ? Data.CounterMethods : Data.OnlineMethods);
        cboMethod.SelectedIndex = 0;
        Controls.Add(cboMethod);
        y += 66;

        lblError.ForeColor = Theme.Primary;
        lblError.AutoSize = false;
        lblError.Bounds = new Rectangle(x, y, 270, 44);
        Controls.Add(lblError);
        y += 48;

        var pay = Theme.MakeButton(walkIn ? "Pay and Issue Ticket" : "Pay Now and Get Ticket",
            (_, _) => Submit(true), true, 270, 42);
        pay.Location = new Point(x, y);
        Controls.Add(pay);
        y += 50;

        if (!walkIn)
        {
            var hold = Theme.MakeButton("Hold Seat for " + Data.LockMinutes + " Minutes",
                (_, _) => Submit(false), false, 270, 42);
            hold.Location = new Point(x, y);
            Controls.Add(hold);
        }
    }

    // ------------------------------------------------------------------ data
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
            LoadSeats(conn);
            UpdateFare();
            ok = true;
        });
        if (!ok) BeginInvoke(new Action(Close));
    }

    private void LoadSeats(MySqlConnector.MySqlConnection conn)
    {
        Data.ReleaseExpired(conn);
        seatPanel.Controls.Clear();
        selectedButton = null;
        selectedSeatId = null;
        lblSelected.Text = "Selected seat: none";

        using var cmd = Data.Cmd(conn, null,
            "SELECT seat_id, seat_no, status FROM seat WHERE trip_id = @t ORDER BY seat_no", ("t", tripId));
        using var rd = cmd.ExecuteReader();
        while (rd.Read())
        {
            int seatId = Convert.ToInt32(rd.GetValue(0));
            int seatNo = Convert.ToInt32(rd.GetValue(1));
            string status = rd.GetString(2);

            var b = new Button
            {
                Text = seatNo.ToString(),
                Size = new Size(52, 42),
                Margin = new Padding(4),
                FlatStyle = FlatStyle.Flat,
                Cursor = status == "Available" ? Cursors.Hand : Cursors.No,
                UseVisualStyleBackColor = false
            };
            StyleSeat(b, status);
            Button captured = b;
            b.Click += (_, _) => SeatClicked(captured, seatId, seatNo, status);
            seatPanel.Controls.Add(b);
        }
    }

    private static void StyleSeat(Button b, string status)
    {
        b.FlatAppearance.BorderSize = 1;
        switch (status)
        {
            case "Available":
                b.BackColor = Color.White; b.ForeColor = Theme.SeatFree;
                b.FlatAppearance.BorderColor = Theme.SeatFree;
                break;
            case "Locked":
                b.BackColor = Color.FromArgb(255, 213, 128); b.ForeColor = Color.FromArgb(90, 60, 0);
                b.FlatAppearance.BorderColor = Color.FromArgb(230, 170, 60);
                break;
            default:
                b.BackColor = Color.FromArgb(190, 190, 190); b.ForeColor = Color.FromArgb(90, 90, 90);
                b.FlatAppearance.BorderColor = Color.FromArgb(160, 160, 160);
                break;
        }
    }

    private void SeatClicked(Button b, int seatId, int seatNo, string status)
    {
        if (status != "Available")
        {
            lblError.Text = "Seat " + seatNo + " is " + (status == "Locked" ? "on hold by another passenger." : "already booked.");
            return;
        }
        lblError.Text = "";
        if (selectedButton != null) StyleSeat(selectedButton, "Available");
        selectedButton = b;
        selectedSeatId = seatId;
        selectedSeatNo = seatNo;
        b.BackColor = Theme.Accent;
        b.ForeColor = Color.White;
        lblSelected.Text = "Selected seat: " + seatNo;
    }

    private void UpdateFare()
    {
        string type = walkIn ? cboType.Text : Session.DiscountType;
        if (type.Length == 0) type = "Regular";
        decimal fare = Data.ComputeFare(baseFare, type);
        decimal rate = Data.DiscountRate(type);
        lblFare.Text = "Fare: PHP " + fare.ToString("N2") +
                       (rate > 0 ? "\n" + (int)(rate * 100) + "% " + type + " discount applied" : "");
    }

    // ------------------------------------------------------------------ submit
    private void Submit(bool payNow)
    {
        lblError.Text = "";
        if (selectedSeatId == null)
        {
            lblError.Text = "Please pick an available seat first.";
            return;
        }

        string? name = null, contact = null;
        string type;
        int? passengerId = null;
        if (walkIn)
        {
            string? err = Rules.FullName(txtName.Text) ?? Rules.Contact(txtContact.Text);
            if (err != null) { lblError.Text = err; return; }
            name = txtName.Text.Trim();
            contact = txtContact.Text.Trim();
            type = cboType.Text;
        }
        else
        {
            if (Session.PassengerId == null)
            {
                lblError.Text = "Your account has no passenger profile. Please sign up again.";
                return;
            }
            passengerId = Session.PassengerId;
            type = Session.DiscountType;
        }

        try
        {
            using var conn = Db.Open();
            var res = Data.Reserve(conn, tripId, selectedSeatId.Value, passengerId, name, contact,
                walkIn ? "Walk-in" : "Online", type);
            Audit.Log("Reserved seat " + selectedSeatNo + " on trip " + tripId + " (ref " + res.Reference + ")");

            if (!payNow)
            {
                Msg.Info("Seat " + selectedSeatNo + " is held for " + Data.LockMinutes + " minutes.\n" +
                         "Reference: " + res.Reference + "\n\n" +
                         "Open My Bookings and pay before the hold runs out, or the seat is released automatically.");
                DialogResult = DialogResult.OK;
                Close();
                return;
            }

            string ticketNo = Data.Pay(conn, res.ReservationId, cboMethod.Text);
            Audit.Log("Payment approved, ticket " + ticketNo + " issued (" + (walkIn ? "walk-in" : "online") + ")");

            using (var t = new TicketForm(ticketNo)) t.ShowDialog(this);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (UserException ex)
        {
            lblError.Text = ex.Message;
            Safe.Run(() => { using var c = Db.Open(); LoadSeats(c); });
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
