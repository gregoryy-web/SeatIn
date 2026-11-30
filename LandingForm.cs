using System.Data;
using System.Text;
using MySqlConnector;

namespace SeatIn;

public class LandingForm : Form
{
    private const int ContentW = 1000;
    private static readonly Color LightGray = Color.FromArgb(245, 245, 245);

    private readonly ComboBox cboOrigin = new();
    private readonly ComboBox cboDestination = new();
    private readonly DateTimePicker dtpDate = new();
    private readonly CheckBox chkAnyDate = new();
    private readonly Button btnSearch = new();
    private readonly Button btnLogin = new();
    private readonly Button btnReserve = new();
    private readonly DataGridView grid = new();
    private readonly Label lblUser = new();
    private readonly Label lblStatus = new();
    private readonly FlowLayoutPanel routeCards = new();
    private readonly Panel pnlScroll = new();
    private readonly Dictionary<string, int> sectionTops = new();

    private string? currentUser;
    private string? currentRole;

    public LandingForm()
    {
        Text = "SeatIn - Inter-City Bus and Van Terminal";
        ClientSize = new Size(1180, 760);
        MinimumSize = new Size(1060, 600);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.White;
        Font = new Font("Segoe UI", 10);

        BuildLayout();
        Load += (_, _) =>
        {
            LoadRoutes();
            LoadRouteCards();
            SearchTrips();
        };
    }

    // =================================================================
    // PAGE LAYOUT (top bar, navigation, then scrolling sections)
    // =================================================================
    private void BuildLayout()
    {
        var topBar = BuildTopBar();
        var nav = BuildNav();

        var sections = new List<(string Key, Panel Pnl)>
        {
            ("home", BuildHero()),
            ("book", BuildBooking()),
            ("about", BuildAbout()),
            ("why", BuildWhy()),
            ("routes", BuildRoutes()),
            ("contact", BuildContact()),
            ("footer", BuildFooter())
        };

        int y = 0;
        foreach (var s in sections)
        {
            sectionTops[s.Key] = y;
            y += s.Pnl.Height;
        }

        pnlScroll.Dock = DockStyle.Fill;
        pnlScroll.AutoScroll = true;
        pnlScroll.AutoScrollMinSize = new Size(0, y);
        pnlScroll.BackColor = Color.White;
        pnlScroll.MouseEnter += (_, _) => pnlScroll.Focus();

        // Top-docked panels stack so that the LAST one added sits at the top.
        for (int i = sections.Count - 1; i >= 0; i--)
            pnlScroll.Controls.Add(sections[i].Pnl);

        Controls.Add(pnlScroll);
        Controls.Add(nav);
        Controls.Add(topBar);
        UpdateUserLabel();
    }

    private void ScrollTo(string key)
    {
        if (sectionTops.TryGetValue(key, out int y))
            pnlScroll.AutoScrollPosition = new Point(0, y);
    }

    private static void CenterInner(Control section, Control inner)
    {
        void Place() => inner.Left = Math.Max(0, (section.ClientSize.Width - inner.Width) / 2);
        section.SizeChanged += (_, _) => Place();
        Place();
    }

    private static Label MakeLabel(string text, float size, bool bold, Color color, int x, int y, int maxWidth = 0)
    {
        var lb = new Label
        {
            Text = text,
            AutoSize = true,
            ForeColor = color,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
            Location = new Point(x, y)
        };
        if (maxWidth > 0) lb.MaximumSize = new Size(maxWidth, 0);
        return lb;
    }

    private static void StyleButton(Button b, bool dark)
    {
        b.FlatStyle = FlatStyle.Flat;
        b.Cursor = Cursors.Hand;
        b.Font = new Font("Segoe UI", 10, FontStyle.Bold);
        b.BackColor = dark ? Color.Black : Color.White;
        b.ForeColor = dark ? Color.White : Color.Black;
        b.FlatAppearance.BorderColor = dark ? Color.Black : Color.White;
    }

    private static Image? LoadImage(string fileName)
    {
        try
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Images", fileName);
            if (!File.Exists(path)) return null;
            using var ms = new MemoryStream(File.ReadAllBytes(path));
            return Image.FromStream(ms);
        }
        catch (Exception)
        {
            return null;
        }
    }

    // =================================================================
    // TOP BAR + NAVIGATION (stay visible while scrolling)
    // =================================================================
    private Panel BuildTopBar()
    {
        var bar = new Panel { Dock = DockStyle.Top, Height = 34, BackColor = Color.Black };
        var left = new Label
        {
            Text = "SeatIn Central Terminal  |  Inter-City Bus and Van Terminal",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9),
            Dock = DockStyle.Left,
            AutoSize = true,
            Padding = new Padding(24, 8, 0, 0)
        };
        var right = new Label
        {
            Text = "info@seatin.com   |   24/7 Hotline: +63 900 000 0000",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9),
            Dock = DockStyle.Right,
            AutoSize = true,
            Padding = new Padding(0, 8, 24, 0)
        };
        bar.Controls.Add(left);
        bar.Controls.Add(right);
        return bar;
    }

    private Panel BuildNav()
    {
        var nav = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = Color.White };
        var logo = MakeLabel("SeatIn", 20, true, Color.Black, 24, 14);
        nav.Controls.Add(logo);

        var items = new (string Text, string Key)[]
        {
            ("Home", "home"), ("Book a Trip", "book"), ("About", "about"),
            ("Why SeatIn", "why"), ("Routes", "routes"), ("Contact", "contact")
        };
        int x = 200;
        foreach (var it in items)
        {
            var lb = MakeLabel(it.Text, 10, true, Color.Black, x, 22);
            lb.Cursor = Cursors.Hand;
            string key = it.Key;
            lb.Click += (_, _) => ScrollTo(key);
            lb.MouseEnter += (_, _) => lb.ForeColor = Color.DimGray;
            lb.MouseLeave += (_, _) => lb.ForeColor = Color.Black;
            nav.Controls.Add(lb);
            x += 115;
        }

        var right = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(0, 13, 24, 0)
        };
        lblUser.AutoSize = true;
        lblUser.Margin = new Padding(0, 9, 12, 0);
        btnLogin.Text = "Login";
        btnLogin.Size = new Size(100, 38);
        StyleButton(btnLogin, true);
        btnLogin.Click += (_, _) => OnLoginClick();
        right.Controls.Add(lblUser);
        right.Controls.Add(btnLogin);
        nav.Controls.Add(right);

        nav.Paint += (_, e) => e.Graphics.DrawLine(Pens.Black, 0, nav.Height - 1, nav.Width, nav.Height - 1);
        return nav;
    }

    // =================================================================
    // SECTION 1: HERO (picture + headline + Book Now)
    // =================================================================
    private Panel BuildHero()
    {
        var hero = new ImagePanel
        {
            Dock = DockStyle.Top,
            Height = 460,
            Picture = LoadImage("hero.jpg"),
            OverlayAlpha = 70
        };
        var inner = new Panel { Size = new Size(ContentW, 460), BackColor = Color.Transparent };

        inner.Controls.Add(MakeLabel("Reserve Your Seat,\nRide With Ease.", 38, true, Color.White, 0, 105));
        inner.Controls.Add(MakeLabel(
            "Check live trip schedules, choose your seat and get your digital ticket from the SeatIn inter-city bus and van terminal.",
            13, false, Color.White, 3, 270, 520));

        var btnBook = new Button { Text = "Book Now", Size = new Size(170, 48), Location = new Point(0, 365) };
        StyleButton(btnBook, false);
        btnBook.Click += (_, _) => ScrollTo("book");

        var btnRoutes = new Button { Text = "View Routes", Size = new Size(170, 48), Location = new Point(186, 365) };
        StyleButton(btnRoutes, true);
        btnRoutes.FlatAppearance.BorderColor = Color.White;
        btnRoutes.FlatAppearance.BorderSize = 2;
        btnRoutes.Click += (_, _) => ScrollTo("routes");

        inner.Controls.Add(btnBook);
        inner.Controls.Add(btnRoutes);
        hero.Controls.Add(inner);
        CenterInner(hero, inner);
        return hero;
    }

    // =================================================================
    // SECTION 2: BOOK A TRIP (search + results)
    // =================================================================
    private Panel BuildBooking()
    {
        var sec = new Panel { Dock = DockStyle.Top, Height = 540, BackColor = LightGray };
        var inner = new Panel { Size = new Size(ContentW, 540), BackColor = Color.Transparent };

        inner.Controls.Add(MakeLabel("Book Your Trip", 24, true, Color.Black, 0, 28));
        inner.Controls.Add(MakeLabel("Search live schedules, see the seats left, then reserve.", 11, false, Color.DimGray, 2, 74));

        inner.Controls.Add(MakeLabel("From", 10, false, Color.Black, 0, 112));
        cboOrigin.SetBounds(0, 134, 230, 28);
        inner.Controls.Add(MakeLabel("To", 10, false, Color.Black, 250, 112));
        cboDestination.SetBounds(250, 134, 230, 28);
        inner.Controls.Add(MakeLabel("Date", 10, false, Color.Black, 500, 112));
        dtpDate.SetBounds(500, 134, 170, 28);

        foreach (var c in new[] { cboOrigin, cboDestination })
            c.DropDownStyle = ComboBoxStyle.DropDownList;

        dtpDate.Format = DateTimePickerFormat.Short;
        dtpDate.MinDate = DateTime.Today;
        dtpDate.Enabled = false;
        chkAnyDate.Text = "Any date";
        chkAnyDate.Checked = true;
        chkAnyDate.AutoSize = true;
        chkAnyDate.Location = new Point(685, 138);
        chkAnyDate.CheckedChanged += (_, _) => dtpDate.Enabled = !chkAnyDate.Checked;

        btnSearch.Text = "Search Trips";
        btnSearch.SetBounds(850, 129, 150, 38);
        StyleButton(btnSearch, true);
        btnSearch.Click += (_, _) => SearchTrips();

        grid.Location = new Point(0, 184);
        grid.Size = new Size(ContentW, 270);
        StyleGrid();

        lblStatus.AutoSize = true;
        lblStatus.ForeColor = Color.DimGray;
        lblStatus.Location = new Point(0, 472);

        btnReserve.Text = "Reserve Selected Trip";
        btnReserve.SetBounds(800, 464, 200, 40);
        StyleButton(btnReserve, true);
        btnReserve.Click += (_, _) => OnReserveClick();

        inner.Controls.AddRange(new Control[]
        {
            cboOrigin, cboDestination, dtpDate, chkAnyDate, btnSearch, grid, lblStatus, btnReserve
        });
        sec.Controls.Add(inner);
        CenterInner(sec, inner);
        return sec;
    }

    private void StyleGrid()
    {
        grid.ReadOnly = true;
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.MultiSelect = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.RowHeadersVisible = false;
        grid.BackgroundColor = Color.White;
        grid.BorderStyle = BorderStyle.FixedSingle;
        grid.EnableHeadersVisualStyles = false;
        grid.ColumnHeadersDefaultCellStyle.BackColor = Color.Black;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
        grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 10, FontStyle.Bold);
        grid.ColumnHeadersHeight = 34;
        grid.RowTemplate.Height = 30;
        grid.DefaultCellStyle.SelectionBackColor = Color.Black;
        grid.DefaultCellStyle.SelectionForeColor = Color.White;
    }

    private Panel BuildAbout()
    {
        var sec = new Panel { Dock = DockStyle.Top, Height = 430, BackColor = Color.White };
        var inner = new Panel { Size = new Size(ContentW, 430), BackColor = Color.Transparent };

        var pic = new ImagePanel { Picture = LoadImage("about.jpg"), Bounds = new Rectangle(0, 55, 470, 320) };
        inner.Controls.Add(pic);

        inner.Controls.Add(MakeLabel("ABOUT SEATIN", 9, true, Color.DimGray, 520, 62));
        inner.Controls.Add(MakeLabel("Reserve With Confidence", 24, true, Color.Black, 518, 86, 480));
        inner.Controls.Add(MakeLabel(
            "SeatIn is a real-time reservation and ticketing system for an inter-city bus and van terminal. " +
            "Passengers can check live trip schedules and reserve their seats online, while terminal staff " +
            "issue counter tickets for walk-in passengers.\n\n" +
            "Every seat is locked while you pay, so no two passengers can ever book the same seat. " +
            "Unpaid reservations are released automatically so seats go back to the people who need them.",
            11, false, Color.DimGray, 520, 150, 470));

        sec.Controls.Add(inner);
        CenterInner(sec, inner);
        return sec;
    }

    // =================================================================
    // SECTION 4: WHY RIDE WITH SEATIN (3 cards)
    // =================================================================
    private Panel BuildWhy()
    {
        var sec = new Panel { Dock = DockStyle.Top, Height = 360, BackColor = LightGray };
        var inner = new Panel { Size = new Size(ContentW, 360), BackColor = Color.Transparent };

        inner.Controls.Add(new Label
        {
            Text = "Why ride with SeatIn?",
            AutoSize = false,
            Font = new Font("Segoe UI", 24, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter,
            Bounds = new Rectangle(0, 30, ContentW, 50)
        });

        inner.Controls.Add(Card("Live Seat Availability",
            "See which seats are open in real time. A seat is held while you complete payment, so double bookings never happen.",
            new Rectangle(0, 110, 310, 200)));
        inner.Controls.Add(Card("Discounts For Everyone",
            "Student, Senior Citizen and PWD passengers get their discount applied automatically when the fare is computed.",
            new Rectangle(345, 110, 310, 200)));
        inner.Controls.Add(Card("Digital Tickets",
            "Pay and receive your ticket with a reference number right away. Walk-in passengers are served at the counter too.",
            new Rectangle(690, 110, 310, 200)));

        sec.Controls.Add(inner);
        CenterInner(sec, inner);
        return sec;
    }

    private static Panel Card(string title, string text, Rectangle bounds)
    {
        var p = new Panel { Bounds = bounds, BackColor = Color.White };
        p.Paint += (_, e) => e.Graphics.DrawRectangle(Pens.Black, 0, 0, p.Width - 1, p.Height - 1);
        p.Controls.Add(new Label
        {
            Text = title,
            Font = new Font("Segoe UI", 13, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(20, 22)
        });
        p.Controls.Add(new Label
        {
            Text = text,
            AutoSize = false,
            Font = new Font("Segoe UI", 10),
            ForeColor = Color.DimGray,
            Location = new Point(20, 62),
            Size = new Size(bounds.Width - 40, bounds.Height - 80)
        });
        return p;
    }

    // =================================================================
    // SECTION 5: POPULAR ROUTES (loaded from the route table)
    // =================================================================
    private Panel BuildRoutes()
    {
        var sec = new Panel { Dock = DockStyle.Top, Height = 420, BackColor = Color.White };
        var inner = new Panel { Size = new Size(ContentW, 420), BackColor = Color.Transparent };

        inner.Controls.Add(MakeLabel("Popular Routes", 24, true, Color.Black, 0, 30));
        inner.Controls.Add(MakeLabel("Pick a route to see its upcoming trips.", 11, false, Color.DimGray, 2, 76));

        routeCards.Location = new Point(0, 120);
        routeCards.Size = new Size(ContentW, 270);
        routeCards.FlowDirection = FlowDirection.LeftToRight;
        routeCards.WrapContents = true;
        inner.Controls.Add(routeCards);

        sec.Controls.Add(inner);
        CenterInner(sec, inner);
        return sec;
    }

    private void LoadRouteCards()
    {
        routeCards.Controls.Clear();
        try
        {
            using var conn = Db.Open();
            using var cmd = new MySqlCommand(
                "SELECT origin, destination, base_fare FROM route ORDER BY origin, destination LIMIT 8", conn);
            using var rd = cmd.ExecuteReader();
            while (rd.Read())
                routeCards.Controls.Add(RouteCard(rd.GetString(0), rd.GetString(1), rd.GetDecimal(2)));
        }
        catch (Exception)
        {
            // Friendly message only, no database details
        }

        if (routeCards.Controls.Count == 0)
        {
            routeCards.Controls.Add(new Label
            {
                Text = "Routes will appear here once the database is connected.",
                AutoSize = true,
                ForeColor = Color.DimGray
            });
        }
    }

    private Panel RouteCard(string origin, string destination, decimal fare)
    {
        var p = new Panel { Size = new Size(230, 110), Margin = new Padding(0, 0, 20, 20), BackColor = Color.White };
        p.Paint += (_, e) => e.Graphics.DrawRectangle(Pens.Black, 0, 0, p.Width - 1, p.Height - 1);
        p.Controls.Add(new Label
        {
            Text = origin + " \u2192 " + destination,
            Font = new Font("Segoe UI", 11, FontStyle.Bold),
            AutoSize = false,
            AutoEllipsis = true,
            Bounds = new Rectangle(16, 14, 200, 26)
        });
        p.Controls.Add(new Label
        {
            Text = "From PHP " + fare.ToString("N2"),
            ForeColor = Color.DimGray,
            AutoSize = true,
            Location = new Point(16, 44)
        });
        var btn = new Button { Text = "Book", Size = new Size(90, 28), Location = new Point(16, 72) };
        StyleButton(btn, true);
        btn.Click += (_, _) =>
        {
            int o = cboOrigin.FindStringExact(origin);
            int d = cboDestination.FindStringExact(destination);
            cboOrigin.SelectedIndex = o < 0 ? 0 : o;
            cboDestination.SelectedIndex = d < 0 ? 0 : d;
            SearchTrips();
            ScrollTo("book");
        };
        p.Controls.Add(btn);
        return p;
    }

    // =================================================================
    // SECTION 6: CONTACT + SECTION 7: FOOTER
    // =================================================================
    private Panel BuildContact()
    {
        var sec = new Panel { Dock = DockStyle.Top, Height = 320, BackColor = Color.FromArgb(24, 24, 24) };
        var inner = new Panel { Size = new Size(ContentW, 320), BackColor = Color.Transparent };

        inner.Controls.Add(MakeLabel("Get in touch with us anytime", 26, true, Color.White, 0, 50));
        inner.Controls.Add(MakeLabel("We always strive to give you a safe and comfortable ride. Book now!", 12, false, Color.Silver, 2, 102));
        inner.Controls.Add(MakeLabel("For more inquiries and concerns:", 10, false, Color.Silver, 2, 160));
        inner.Controls.Add(MakeLabel("0900 000 0000", 14, true, Color.White, 0, 184));
        inner.Controls.Add(MakeLabel("info@seatin.com", 12, false, Color.White, 2, 216));
        inner.Controls.Add(MakeLabel("SeatIn Central Terminal, Inter-City Bus and Van Terminal", 10, false, Color.Silver, 2, 246));

        var btn = new Button { Text = "Book Now", Size = new Size(180, 50), Location = new Point(780, 175) };
        StyleButton(btn, false);
        btn.Click += (_, _) => ScrollTo("book");
        inner.Controls.Add(btn);

        sec.Controls.Add(inner);
        CenterInner(sec, inner);
        return sec;
    }

    private Panel BuildFooter()
    {
        var sec = new Panel { Dock = DockStyle.Top, Height = 100, BackColor = Color.Black };
        var inner = new Panel { Size = new Size(ContentW, 100), BackColor = Color.Transparent };

        inner.Controls.Add(MakeLabel("\u00A9 2026 SeatIn. All rights reserved.  |  Group 6", 9, false, Color.Silver, 0, 38));

        var discounts = MakeLabel("Discounts", 9, true, Color.White, 800, 38);
        discounts.Cursor = Cursors.Hand;
        discounts.Click += (_, _) => MessageBox.Show(
            "Student, Senior Citizen and PWD passengers receive a fare discount.\n" +
            "The discount is applied automatically when you choose your passenger type while booking.",
            "Discounts", MessageBoxButtons.OK, MessageBoxIcon.Information);

        var terms = MakeLabel("Terms and Conditions", 9, true, Color.White, 870, 38);
        terms.Cursor = Cursors.Hand;
        terms.Click += (_, _) => MessageBox.Show(
            "1. A seat is held for 10 minutes while you complete payment.\n" +
            "2. Unpaid reservations expire automatically and the seat is released.\n" +
            "3. A ticket is issued once your payment is approved.\n" +
            "4. Records are archived, never deleted.",
            "Terms and Conditions", MessageBoxButtons.OK, MessageBoxIcon.Information);

        inner.Controls.Add(discounts);
        inner.Controls.Add(terms);
        sec.Controls.Add(inner);
        CenterInner(sec, inner);
        return sec;
    }

    // =================================================================
    // DATA (all queries are parameterized)
    // =================================================================
    private void LoadRoutes()
    {
        try
        {
            using var conn = Db.Open();
            FillCombo(conn, cboOrigin, "SELECT DISTINCT origin FROM route ORDER BY origin");
            FillCombo(conn, cboDestination, "SELECT DISTINCT destination FROM route ORDER BY destination");
        }
        catch (Exception)
        {
            lblStatus.Text = "Cannot connect to the database. Start MySQL in XAMPP and check Db.cs.";
            if (cboOrigin.Items.Count == 0) { cboOrigin.Items.Add("Any"); cboOrigin.SelectedIndex = 0; }
            if (cboDestination.Items.Count == 0) { cboDestination.Items.Add("Any"); cboDestination.SelectedIndex = 0; }
        }
    }

    private static void FillCombo(MySqlConnection conn, ComboBox cbo, string sql)
    {
        cbo.Items.Clear();
        cbo.Items.Add("Any");
        using var cmd = new MySqlCommand(sql, conn);
        using var rd = cmd.ExecuteReader();
        while (rd.Read())
            cbo.Items.Add(rd.GetString(0));
        cbo.SelectedIndex = 0;
    }

    private void SearchTrips()
    {
        var sql = new StringBuilder(@"
            SELECT t.trip_id,
                   r.origin      AS `Origin`,
                   r.destination AS `Destination`,
                   t.departure   AS `Departure`,
                   v.type        AS `Vehicle`,
                   r.base_fare   AS `Fare (PHP)`,
                   (SELECT COUNT(*) FROM seat s
                     WHERE s.trip_id = t.trip_id AND s.status = 'Available') AS `Seats Left`
            FROM trip t
            JOIN route r   ON r.route_id   = t.route_id
            JOIN vehicle v ON v.vehicle_id = t.vehicle_id
            WHERE t.is_archived = 0
              AND t.status = 'Scheduled'
              AND t.departure >= @dateFrom");

        try
        {
            using var conn = Db.Open();
            using var cmd = new MySqlCommand();
            cmd.Connection = conn;

            // Only fixed SQL fragments are appended; user values always go through parameters.
            DateTime start = chkAnyDate.Checked ? DateTime.Now : dtpDate.Value.Date;
            cmd.Parameters.AddWithValue("dateFrom", start);

            if (!chkAnyDate.Checked)
            {
                sql.Append(" AND t.departure < @dateTo");
                cmd.Parameters.AddWithValue("dateTo", dtpDate.Value.Date.AddDays(1));
            }
            if (cboOrigin.SelectedIndex > 0)
            {
                sql.Append(" AND r.origin = @origin");
                cmd.Parameters.AddWithValue("origin", cboOrigin.Text);
            }
            if (cboDestination.SelectedIndex > 0)
            {
                sql.Append(" AND r.destination = @destination");
                cmd.Parameters.AddWithValue("destination", cboDestination.Text);
            }
            sql.Append(" ORDER BY t.departure");
            cmd.CommandText = sql.ToString();

            var table = new DataTable();
            new MySqlDataAdapter(cmd).Fill(table);
            grid.DataSource = table;

            if (grid.Columns.Contains("trip_id"))
                grid.Columns["trip_id"]!.Visible = false;
            if (grid.Columns.Contains("Departure"))
                grid.Columns["Departure"]!.DefaultCellStyle.Format = "MMM dd, yyyy  hh:mm tt";
            if (grid.Columns.Contains("Fare (PHP)"))
                grid.Columns["Fare (PHP)"]!.DefaultCellStyle.Format = "N2";

            lblStatus.Text = table.Rows.Count == 0
                ? "No trips found for your search."
                : $"{table.Rows.Count} trip(s) found.";
        }
        catch (Exception)
        {
            lblStatus.Text = "Something went wrong while loading trips. Please try again.";
        }
    }

    // =================================================================
    // ACTIONS
    // =================================================================
    private void OnLoginClick()
    {
        if (currentUser == null)
        {
            using var f = new LoginForm();
            if (f.ShowDialog(this) == DialogResult.OK)
            {
                currentUser = f.Username;
                currentRole = f.Role;
            }
        }
        else
        {
            currentUser = null;
            currentRole = null;
        }
        UpdateUserLabel();
    }

    private void OnReserveClick()
    {
        if (grid.CurrentRow == null)
        {
            MessageBox.Show("Please select a trip first.", "SeatIn",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (currentUser == null)
        {
            MessageBox.Show("Please login to reserve a seat.", "SeatIn",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            OnLoginClick();
            return;
        }

        int tripId = Convert.ToInt32(grid.CurrentRow.Cells["trip_id"].Value);
        // TODO: open your Seat Selection / Booking form here and pass tripId.
        MessageBox.Show($"Trip #{tripId} selected. Open the seat selection form here.", "SeatIn",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void UpdateUserLabel()
    {
        lblUser.Text = currentUser == null ? "" : $"{currentUser} ({currentRole})";
        btnLogin.Text = currentUser == null ? "Login" : "Logout";
    }
}