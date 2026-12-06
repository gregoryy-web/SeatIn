using System.Data;
using System.Drawing.Drawing2D;
using System.Text;
using MySqlConnector;

namespace SeatIn;

/// <summary>
/// Public page for guests: the SeatIn banner, live trips, Login and Sign Up.
/// Once someone logs in, this window hides and their own portal opens.
/// The colours come from the banner picture (navy, red, orange); the portals keep their own theme.
/// </summary>
public class LandingForm : Form
{
    private static readonly Color Navy = Color.FromArgb(22, 34, 84);
    private static readonly Color Red = Color.FromArgb(214, 40, 44);
    private static readonly Color Orange = Color.FromArgb(242, 140, 22);

    private readonly BannerPanel banner = new() { Dock = DockStyle.Top, Height = 280 };
    private readonly ComboBox cboOrigin = new() { Width = 190, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox cboDestination = new() { Width = 190, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckBox chkAnyDate = new() { Text = "Any date", Checked = true, AutoSize = true, Margin = new Padding(8, 7, 4, 0) };
    private readonly DateTimePicker dtpDate = new() { Format = DateTimePickerFormat.Short, Width = 110, Enabled = false, Margin = new Padding(0, 3, 14, 0) };
    private readonly DataGridView grid = new() { Dock = DockStyle.Fill };
    private readonly Label lblStatus = new() { Dock = DockStyle.Bottom, Height = 28, ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleLeft };
    private readonly System.Windows.Forms.Timer releaseTimer = new() { Interval = 60000 };
    private bool loadingFilters;   // true while the From/To lists are being filled, so no search fires

    public LandingForm()
    {
        Text = "SeatIn - Laging mabilis at madalang biyahe";
        MinimumSize = new Size(980, 640);
        ClientSize = new Size(1180, 760);
        WindowState = FormWindowState.Maximized;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Surface;
        Font = Theme.Ui();
        dtpDate.MinDate = DateTime.Today;

        banner.Picture = LoadImage("landing_banner.jpg");
        banner.BookNowClicked += (_, _) => OnLoginClick();

        Controls.Add(BuildMain());
        Controls.Add(BuildFooter());
        Controls.Add(banner);
        Controls.Add(BuildNav());

        chkAnyDate.CheckedChanged += (_, _) =>
        {
            dtpDate.Enabled = !chkAnyDate.Checked;
            if (!loadingFilters) SearchTrips();
        };
        dtpDate.ValueChanged += (_, _) => { if (!loadingFilters && !chkAnyDate.Checked) SearchTrips(); };
        cboOrigin.SelectedIndexChanged += (_, _) =>
        {
            if (loadingFilters) return;
            LoadDestinations();      // only show destinations that really have a route from this origin
            SearchTrips();
        };
        cboDestination.SelectedIndexChanged += (_, _) => { if (!loadingFilters) SearchTrips(); };
        Resize += (_, _) => FitBanner();

        Load += (_, _) =>
        {
            FitBanner();
            Data.ReleaseExpiredQuiet();
            LoadRoutes();
            SearchTrips();
            releaseTimer.Start();
        };
        // Scheduled job: frees seats whose payment window has run out.
        releaseTimer.Tick += (_, _) =>
        {
            if (Data.ReleaseExpiredQuiet() > 0 && Visible) SearchTrips();
        };
        FormClosed += (_, _) => releaseTimer.Stop();
    }

    /// <summary>
    /// Reads a picture from the Images folder. The picture is copied into a Bitmap so it does not depend on
    /// the file or on a stream that has to stay open (a closed stream is what makes pictures glitch).
    /// </summary>
    private static Image? LoadImage(string fileName)
    {
        try
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Images", fileName);
            if (!File.Exists(path)) return null;
            using var ms = new MemoryStream(File.ReadAllBytes(path));
            using var temp = Image.FromStream(ms);
            return new Bitmap(temp);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>The banner takes up to 40% of the window height and keeps the picture's proportions.</summary>
    private void FitBanner()
    {
        float aspect = banner.Picture == null ? 0.30f : (float)banner.Picture.Height / banner.Picture.Width;
        int byWidth = (int)(ClientSize.Width * aspect);
        int byHeight = (int)(ClientSize.Height * 0.40);
        int target = Math.Max(150, Math.Min(byWidth, byHeight));
        if (banner.Height != target) banner.Height = target;
    }

    // ------------------------------------------------------------ pieces
    private static Button BrandButton(string text, Color color, bool filled, int width, int height, EventHandler click)
    {
        var b = new Button
        {
            Text = text,
            Size = new Size(width, height),
            Margin = new Padding(0, 0, 10, 0),
            FlatStyle = FlatStyle.Flat,
            Font = Theme.Ui(10, true),
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
            BackColor = filled ? color : Color.White,
            ForeColor = filled ? Color.White : color
        };
        b.FlatAppearance.BorderColor = color;
        b.FlatAppearance.BorderSize = 1;
        b.FlatAppearance.MouseOverBackColor = filled ? ControlPaint.Dark(color, 0.08f) : Color.FromArgb(238, 242, 250);
        b.Click += click;
        return b;
    }

    private Control BuildNav()
    {
        var nav = new Panel { Dock = DockStyle.Top, Height = 74, BackColor = Color.White };

        var logo = LoadImage("seatin_logo.png");
        if (logo != null)
        {
            nav.Controls.Add(new PictureBox
            {
                Image = logo,
                SizeMode = PictureBoxSizeMode.Zoom,
                Bounds = new Rectangle(24, 8, 64, 56),
                BackColor = Color.White
            });
        }
        else
        {
            nav.Controls.Add(new Label
            {
                Text = "SeatIn",
                Font = Theme.Ui(20, true),
                ForeColor = Red,
                AutoSize = true,
                Location = new Point(24, 18)
            });
        }

        nav.Controls.Add(new Label
        {
            Text = "SeatIn",
            Font = Theme.Ui(20, true),
            ForeColor = Navy,
            AutoSize = true,
            Location = new Point(96, 12)
        });
        nav.Controls.Add(new Label
        {
            Text = "Travel Easy",
            Font = Theme.Ui(9.5f, true),
            ForeColor = Orange,
            AutoSize = true,
            Location = new Point(99, 44)
        });

        var right = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            WrapContents = false,
            Padding = new Padding(0, 15, 24, 0)
        };
        right.Controls.Add(BrandButton("Sign Up", Navy, false, 112, 40, (_, _) => OnSignUpClick()));
        right.Controls.Add(BrandButton("Login", Red, true, 112, 40, (_, _) => OnLoginClick()));
        nav.Controls.Add(right);

        // red to orange line under the bar, like the banner artwork
        nav.Paint += (_, e) =>
        {
            if (nav.Width <= 0) return;
            var r = new Rectangle(0, nav.Height - 4, nav.Width, 4);
            using var br = new LinearGradientBrush(r, Red, Orange, LinearGradientMode.Horizontal);
            e.Graphics.FillRectangle(br, r);
        };
        return nav;
    }

    private Control BuildFooter()
    {
        var f = new Panel { Dock = DockStyle.Bottom, Height = 40, BackColor = Navy };
        var left = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            WrapContents = false,
            Padding = new Padding(28, 10, 0, 0),
            BackColor = Color.Transparent
        };
        left.Controls.Add(new Label
        {
            Text = "POWERED BY",
            ForeColor = Theme.OnDarkMuted,
            Font = Theme.Ui(8.5f, true),
            AutoSize = true,
            Margin = new Padding(0, 3, 6, 0)
        });
        left.Controls.Add(new Label
        {
            Text = "SeatIn Systems",
            ForeColor = Orange,
            Font = Theme.Ui(11, true),
            AutoSize = true,
            Margin = new Padding(0)
        });
        var right = new Label
        {
            Text = "A seat is held " + Data.LockMinutes + " minutes while you pay   |   Student, Senior and PWD fares get 20% off",
            ForeColor = Theme.OnDark,
            Font = Theme.Ui(9),
            AutoSize = true,
            Dock = DockStyle.Right,
            Padding = new Padding(0, 12, 28, 0)
        };
        f.Controls.Add(left);
        f.Controls.Add(right);
        return f;
    }

    private Control BuildMain()
    {
        var main = new Panel { Dock = DockStyle.Fill, Padding = new Padding(32, 12, 32, 8), BackColor = Theme.Surface };

        var bar = Theme.Bar();
        bar.BackColor = Theme.Surface;
        bar.Padding = new Padding(0, 0, 0, 8);
        bar.Controls.Add(new Label
        {
            Text = "Find your trip",
            Font = Theme.Ui(13, true),
            ForeColor = Navy,
            AutoSize = true,
            Margin = new Padding(0, 4, 26, 0)
        });
        bar.Controls.Add(Theme.Lbl("From"));
        bar.Controls.Add(cboOrigin);
        bar.Controls.Add(Theme.Lbl("To"));
        bar.Controls.Add(cboDestination);
        bar.Controls.Add(chkAnyDate);
        bar.Controls.Add(dtpDate);
        bar.Controls.Add(BrandButton("Search Trips", Navy, true, 130, 32, (_, _) => SearchTrips()));
        bar.Controls.Add(BrandButton("Login to Reserve a Seat", Red, true, 220, 32, (_, _) => OnReserveClick()));

        Theme.StyleGrid(grid);
        grid.ColumnHeadersDefaultCellStyle.BackColor = Navy;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Navy;
        grid.DefaultCellStyle.SelectionBackColor = Color.White;
        grid.DefaultCellStyle.SelectionForeColor = Color.FromArgb(30, 30, 30);

        main.Controls.Add(grid);
        main.Controls.Add(lblStatus);
        main.Controls.Add(bar);
        return main;
    }

    // ------------------------------------------------------------ data (parameterized)
    private void LoadRoutes()
    {
        try
        {
            loadingFilters = true;
            using var conn = Db.Open();
            FillCombo(conn, cboOrigin, "SELECT DISTINCT origin FROM route ORDER BY origin");
            FillCombo(conn, cboDestination, "SELECT DISTINCT destination FROM route ORDER BY destination");
            loadingFilters = false;
        }
        catch (Exception)
        {
            loadingFilters = false;
            lblStatus.Text = "Cannot connect to the database. Start MySQL in XAMPP and check Db.cs.";
            foreach (var c in new[] { cboOrigin, cboDestination })
            {
                if (c.Items.Count == 0) { c.Items.Add("Any"); c.SelectedIndex = 0; }
            }
        }
    }

    /// <summary>Refills "To" with the destinations that have a route from the chosen origin.</summary>
    private void LoadDestinations()
    {
        string previous = cboDestination.Text;
        try
        {
            loadingFilters = true;
            using var conn = Db.Open();
            cboDestination.Items.Clear();
            cboDestination.Items.Add("Any");
            using var cmd = cboOrigin.SelectedIndex > 0
                ? Data.Cmd(conn, null, "SELECT DISTINCT destination FROM route WHERE origin = @o ORDER BY destination", ("o", cboOrigin.Text))
                : Data.Cmd(conn, null, "SELECT DISTINCT destination FROM route ORDER BY destination");
            using (var rd = cmd.ExecuteReader())
                while (rd.Read()) cboDestination.Items.Add(rd.GetString(0));
            int i = cboDestination.Items.IndexOf(previous);
            cboDestination.SelectedIndex = i > 0 ? i : 0;
        }
        catch (Exception) { if (cboDestination.Items.Count == 0) cboDestination.Items.Add("Any"); cboDestination.SelectedIndex = 0; }
        finally { loadingFilters = false; }
    }

    private static void FillCombo(MySqlConnection conn, ComboBox cbo, string sql)
    {
        cbo.Items.Clear();
        cbo.Items.Add("Any");
        using var cmd = new MySqlCommand(sql, conn);
        using var rd = cmd.ExecuteReader();
        while (rd.Read()) cbo.Items.Add(rd.GetString(0));
        cbo.SelectedIndex = 0;
    }

    private void SearchTrips()
    {
        var sql = new StringBuilder(@"
            SELECT t.trip_id,
                   r.origin AS `Origin`,
                   r.destination AS `Destination`,
                   t.departure AS `Departure`,
                   v.type AS `Vehicle`,
                   r.base_fare AS `Fare (PHP)`,
                   (SELECT COUNT(*) FROM seat s WHERE s.trip_id = t.trip_id AND s.status = 'Available') AS `Seats Left`
            FROM trip t
            JOIN route r ON r.route_id = t.route_id
            JOIN vehicle v ON v.vehicle_id = t.vehicle_id
            WHERE t.is_archived = 0 AND t.status = 'Scheduled' AND t.departure >= @dateFrom");
        try
        {
            using var conn = Db.Open();
            var ps = new List<(string, object?)>
            {
                ("dateFrom", chkAnyDate.Checked || dtpDate.Value.Date <= DateTime.Today ? DateTime.Now : dtpDate.Value.Date)
            };
            if (!chkAnyDate.Checked)
            {
                sql.Append(" AND t.departure < @dateTo");
                ps.Add(("dateTo", dtpDate.Value.Date.AddDays(1)));
            }
            if (cboOrigin.SelectedIndex > 0)
            {
                sql.Append(" AND r.origin = @origin");
                ps.Add(("origin", cboOrigin.Text));
            }
            if (cboDestination.SelectedIndex > 0)
            {
                sql.Append(" AND r.destination = @destination");
                ps.Add(("destination", cboDestination.Text));
            }
            sql.Append(" ORDER BY t.departure");

            DataTable table = Data.Table(conn, sql.ToString(), ps.ToArray());
            grid.DataSource = table;
            Theme.FinishGrid(grid, "trip_id");
            grid.ClearSelection();
            grid.CurrentCell = null;
            lblStatus.Text = table.Rows.Count == 0
                ? "No trips found for your search."
                : table.Rows.Count + " trip(s) found. Click a column header to sort, or tap BOOK NOW in the banner to log in.";
        }
        catch (Exception)
        {
            lblStatus.Text = "Something went wrong while loading trips. Please try again.";
        }
    }

    // ------------------------------------------------------------ actions
    private void OnLoginClick()
    {
        using var f = new LoginForm();
        if (f.ShowDialog(this) == DialogResult.OK) OpenPortal();
    }

    private void OnSignUpClick()
    {
        using var f = new SignUpForm();
        if (f.ShowDialog(this) == DialogResult.OK)
        {
            Msg.Info("Your account \"" + f.CreatedUsername + "\" is ready. Please log in.");
            OnLoginClick();
        }
    }

    private void OnReserveClick()
    {
        Msg.Info("Please log in (or sign up) to reserve a seat.");
        OnLoginClick();
    }

    /// <summary>Hides the landing page and opens the user's own portal. Closing the portal logs out.</summary>
    private void OpenPortal()
    {
        Hide();
        Safe.Run(() =>
        {
            using Form portal = Session.IsAdmin ? new AdminForm() : new PassengerForm();
            portal.ShowDialog();
        });
        Session.Clear();
        Show();
        Activate();
        SearchTrips();
    }
}