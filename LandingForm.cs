using System.Data;
using System.Text;
using MySqlConnector;

namespace SeatIn;

/// <summary>
/// Public page for guests: browse live trips, log in or sign up.
/// Once someone logs in, this window hides and their own portal opens.
/// </summary>
public class LandingForm : Form
{
    private readonly ComboBox cboOrigin = new() { Width = 190, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox cboDestination = new() { Width = 190, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckBox chkAnyDate = new() { Text = "Any date", Checked = true, AutoSize = true, Margin = new Padding(8, 6, 4, 0) };
    private readonly DateTimePicker dtpDate = new() { Format = DateTimePickerFormat.Short, Width = 110, Enabled = false };
    private readonly DataGridView grid = new() { Dock = DockStyle.Fill };
    private readonly Label lblStatus = new() { AutoSize = true, ForeColor = Theme.Muted };
    private readonly System.Windows.Forms.Timer releaseTimer = new() { Interval = 60000 };

    public LandingForm()
    {
        Text = "SeatIn - Inter-City Bus and Van Terminal";
        ClientSize = new Size(1100, 720);
        MinimumSize = new Size(940, 600);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Surface;
        Font = Theme.Ui();
        dtpDate.MinDate = DateTime.Today;

        Controls.Add(BuildMain());
        Controls.Add(BuildFooter());
        Controls.Add(BuildHero());
        Controls.Add(BuildNav());

        chkAnyDate.CheckedChanged += (_, _) => dtpDate.Enabled = !chkAnyDate.Checked;

        Load += (_, _) =>
        {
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

    private Control BuildNav()
    {
        var nav = new Panel { Dock = DockStyle.Top, Height = 68, BackColor = Color.White };
        nav.Controls.Add(new Label
        {
            Text = "SeatIn",
            Font = Theme.Ui(20, true),
            ForeColor = Theme.Primary,
            AutoSize = true,
            Location = new Point(28, 14)
        });

        var right = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            WrapContents = false,
            Padding = new Padding(0, 14, 24, 0)
        };
        right.Controls.Add(Theme.MakeButton("Sign Up", (_, _) => OnSignUpClick(), false, 110, 40));
        right.Controls.Add(Theme.MakeButton("Login", (_, _) => OnLoginClick(), true, 110, 40));
        nav.Controls.Add(right);
        nav.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Primary, 2);
            e.Graphics.DrawLine(pen, 0, nav.Height - 1, nav.Width, nav.Height - 1);
        };
        return nav;
    }

    private Control BuildHero()
    {
        var hero = new Panel { Dock = DockStyle.Top, Height = 128, BackColor = Theme.PrimaryDark };
        hero.Controls.Add(new Label
        {
            Text = "Reserve your seat. Ride with ease.",
            Font = Theme.Ui(26, true),
            ForeColor = Color.White,
            AutoSize = true,
            Location = new Point(32, 24)
        });
        hero.Controls.Add(new Label
        {
            Text = "Check live schedules below. Log in to pick your seat and get your digital ticket.",
            Font = Theme.Ui(11),
            ForeColor = Color.FromArgb(250, 220, 224),
            AutoSize = true,
            Location = new Point(35, 76)
        });
        return hero;
    }

    private Control BuildFooter()
    {
        var f = new Panel { Dock = DockStyle.Bottom, Height = 38, BackColor = Theme.Deep };
        f.Controls.Add(new Label
        {
            Text = "\u00A9 2026 SeatIn  |  Group 6  |  A seat is held " + Data.LockMinutes +
                   " minutes while you pay. Student, Senior and PWD fares get 20% off.",
            ForeColor = Color.FromArgb(240, 200, 205),
            Font = Theme.Ui(9),
            AutoSize = true,
            Location = new Point(32, 11)
        });
        return f;
    }

    private Control BuildMain()
    {
        var main = new Panel { Dock = DockStyle.Fill, Padding = new Padding(32, 18, 32, 14), BackColor = Theme.Surface };

        var bar = Theme.Bar();
        bar.BackColor = Theme.Surface;
        bar.Padding = new Padding(0, 0, 0, 8);
        bar.Controls.Add(Theme.Lbl("From"));
        bar.Controls.Add(cboOrigin);
        bar.Controls.Add(Theme.Lbl("To"));
        bar.Controls.Add(cboDestination);
        bar.Controls.Add(chkAnyDate);
        bar.Controls.Add(dtpDate);
        bar.Controls.Add(Theme.MakeButton("Search Trips", (_, _) => SearchTrips(), true, 130, 30));

        Theme.StyleGrid(grid);

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(0, 10, 0, 0) };
        var reserve = Theme.MakeButton("Login to Reserve a Seat", (_, _) => OnReserveClick(), true, 240, 40);
        reserve.Dock = DockStyle.Right;
        lblStatus.Location = new Point(0, 20);
        bottom.Controls.Add(reserve);
        bottom.Controls.Add(lblStatus);

        main.Controls.Add(grid);
        main.Controls.Add(bottom);
        main.Controls.Add(bar);
        return main;
    }

    // ------------------------------------------------------------ data (parameterized)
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
            foreach (var c in new[] { cboOrigin, cboDestination })
            {
                if (c.Items.Count == 0) { c.Items.Add("Any"); c.SelectedIndex = 0; }
            }
        }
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
                ("dateFrom", chkAnyDate.Checked ? DateTime.Now : dtpDate.Value.Date)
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
            lblStatus.Text = table.Rows.Count == 0 ? "No trips found for your search." : table.Rows.Count + " trip(s) found. Click a column header to sort.";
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
