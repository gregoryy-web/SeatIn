using System.Data;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Text;
using MySqlConnector;

namespace SeatIn;

/// <summary>
/// Public page for guests, built as one scrolling product page (hero, highlights, live trips, feature sections,
/// how it works, FAQ, call to action, footer). All data access and behaviour is unchanged: search, filters,
/// Login, Sign Up, seat-release timer and the portal handoff work exactly as before.
/// Static sections are drawn by lightweight custom controls (few controls = smooth scrolling).
/// </summary>
public class LandingForm : Form, IMessageFilter
{
    private const int MaxContentWidth = 1280;   // page content is centred and never wider than this
    private const int MaxGridRows = 8;          // the trips table grows to this many rows, then scrolls inside
    private const int GridHeaderHeight = 42;
    private const int GridRowHeight = 40;
    private const int HeadHeight = 80;

    private static readonly Font BtnFont = Theme.Ui(10, true);
    private static readonly Font FieldLabelFont = Theme.Ui(8.5f, true);
    private static readonly Font InputFont = Theme.Ui(10.5f);
    private static readonly Font SeatsFont = Theme.Ui(10.5f, true);
    private static readonly Color RowHover = Color.FromArgb(252, 248, 245);
    private static readonly Color SeatsLow = Color.FromArgb(205, 112, 8);

    // ---- page structure
    private readonly Panel host = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Surface };
    private readonly HeroSection hero;
    private readonly Panel trips = new() { Dock = DockStyle.Top, BackColor = Theme.Surface, Height = 400 };
    private readonly WhySection why;
    private readonly RoutesSection routesSection;
    private readonly TopBar topBar = new();
    private readonly FeatureRow[] rows;
    private readonly StepsSection steps;
    private readonly FaqSection faq;
    private readonly CtaBand cta;
    private readonly FooterSection footer;
    private readonly Control[] sections;      // top to bottom
    private readonly Image? logoImage;
    private FlowLayoutPanel? navLinks;
    private bool navLinksShown = true;

    // ---- search + trips table
    private readonly ComboBox cboOrigin = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Font = InputFont,
        Anchor = AnchorStyles.Left | AnchorStyles.Right,
        Margin = new Padding(0, 0, 16, 0)
    };
    private readonly ComboBox cboDestination = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Font = InputFont,
        Anchor = AnchorStyles.Left | AnchorStyles.Right,
        Margin = new Padding(0, 0, 16, 0)
    };
    private readonly CheckBox chkAnyDate = new() { Text = "Any date", Checked = true, AutoSize = true, Margin = new Padding(0, 5, 12, 0) };
    private readonly DateTimePicker dtpDate = new() { Format = DateTimePickerFormat.Short, Width = 120, Font = InputFont, Enabled = false, Margin = new Padding(0) };
    private readonly DataGridView grid = new() { Dock = DockStyle.Fill };
    private readonly CardPanel gridCard = new() { Dock = DockStyle.Top, Padding = new Padding(1), Height = 170 };
    private readonly Label emptyLabel = new()
    {
        Dock = DockStyle.Fill,
        BackColor = Color.White,
        ForeColor = Theme.Muted,
        Font = Theme.Ui(11),
        TextAlign = ContentAlignment.MiddleCenter,
        Text = "Loading trips..."
    };
    private readonly Label lblStatus = new()
    {
        Dock = DockStyle.Top,
        Height = 22,
        ForeColor = Theme.Muted,
        Font = Theme.Ui(9.5f),
        TextAlign = ContentAlignment.MiddleLeft
    };

    private readonly System.Windows.Forms.Timer releaseTimer = new() { Interval = 60000 };
    private readonly System.Windows.Forms.Timer scrollTimer = new() { Interval = 15 };
    private bool loadingFilters;   // true while the From/To lists are being filled, so no search fires
    private int hoverRow = -1;     // row under the mouse in the trips table
    private int gridRows = 3;      // rows the trips card is currently sized for
    private int scrollFrom, scrollTo, scrollStep;

    public LandingForm()
    {
        Text = "SeatIn - Laging mabilis at madaling biyahe";
        MinimumSize = new Size(980, 640);
        ClientSize = new Size(1180, 760);
        WindowState = FormWindowState.Maximized;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Surface;
        Font = Theme.Ui();
        dtpDate.MinDate = DateTime.Today;

        string lockMin = Data.LockMinutes.ToString();
        logoImage = LoadImage("seatin_logo.png");

        hero = new HeroSection(LoadImage("hero_bg.jpg"), BuildSearchCard(),
            () => { ScrollToY(0); cboOrigin.Focus(); }, OnLoginClick);

        why = new WhySection(new (string, string, int)[]
        {
            ("Live seat availability", "See how many seats are left on every trip before you book.", 0),
            ("Seats held " + lockMin + " minutes", "Your seat is kept for you while you complete the payment.", 1),
            ("20% off selected fares", "Student, Senior and PWD passengers save on every trip.", 2)
        });
        routesSection = new RoutesSection(PickRoute);

        rows = new[]
        {
            new FeatureRow(LoadImage("feature_reserve.jpg"), true, Color.White,
                "ONLINE RESERVATION", "Find your trip and reserve in minutes",
                "Search by route and date, see how many seats are left on every trip, then reserve straight from your account. No queues and no guesswork.",
                new[] { "Live seats left on every trip", "Filter by origin, destination and date", "Seat held for " + lockMin + " minutes while you pay" },
                "Login to reserve a seat", OnReserveClick),
            new FeatureRow(LoadImage("feature_seats.jpg"), false, Fx.Soft,
                "CHOOSE YOUR SEAT", "Pick the exact seat you want",
                "Open the seat map, see which seats are available, held or booked, and choose the one you like. Changed your mind? You can change your seat from My Bookings.",
                new[] { "Clear seat map with live status", "Unpaid seats are released automatically", "Change your seat from My Bookings" },
                "Create an account", OnSignUpClick),
            new FeatureRow(LoadImage("feature_ticket.jpg"), true, Color.White,
                "PAY SECURELY", "Pay online and get your digital ticket",
                "Pay with GCash or MariBank and your digital ticket is ready. Print it or save it as a PDF. Student, Senior and PWD passengers get 20% off.",
                new[] { "GCash and MariBank accepted", "Digital ticket: print or save as PDF", "20% off for Student, Senior and PWD" },
                "Login", OnLoginClick)
        };

        steps = new StepsSection();
        faq = new FaqSection(lockMin);
        cta = new CtaBand(OnLoginClick, OnSignUpClick);

        Bitmap? footerLogo = null;
        if (logoImage != null) footerLogo = ScaleToFit(logoImage, 120, 60);
        footer = new FooterSection(footerLogo, lockMin)
        {
            GoTrips = GoTrips,
            GoWhy = GoWhy,
            GoSteps = GoSteps,
            GoFaq = GoFaq,
            DoLogin = OnLoginClick,
            DoSignUp = OnSignUpClick,
            DoReserve = OnReserveClick
        };

        sections = new Control[] { hero, BuildTrips(), why, routesSection, rows[0], rows[1], rows[2], steps, faq, cta, footer };

        SuspendLayout();
        // docking order: the control added LAST is placed first (top). So add bottom-to-top.
        for (int i = sections.Length - 1; i >= 0; i--) host.Controls.Add(sections[i]);
        Controls.Add(host);
        Controls.Add(BuildNav());
        Controls.Add(topBar);     // added last, so it sits at the very top
        ResumeLayout(true);

        // double buffering removes flicker while the page scrolls
        typeof(Panel).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(host, true);
        host.VerticalScroll.SmallChange = 60;

        host.SizeChanged += (_, _) => ApplyLayout();
        faq.HeightChanged += (_, _) => UpdateScrollSize();
        routesSection.HeightChanged += (_, _) => UpdateScrollSize();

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

        scrollTimer.Tick += (_, _) => ScrollTick();

        Load += (_, _) =>
        {
            Application.AddMessageFilter(this);
            ApplyLayout();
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
        FormClosed += (_, _) =>
        {
            releaseTimer.Stop();
            scrollTimer.Stop();
            Application.RemoveMessageFilter(this);
        };
    }

    // ------------------------------------------------------------ images
    /// <summary>
    /// Reads a picture from the Images folder. The picture is copied into a Bitmap so it does not depend on
    /// the file or on a stream that has to stay open.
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

    /// <summary>Scales a picture once, with high quality, to the size it is shown at.</summary>
    private static Bitmap ScaleToFit(Image src, int maxW, int maxH)
    {
        float s = Math.Min((float)maxW / src.Width, (float)maxH / src.Height);
        int w = Math.Max(1, (int)Math.Round(src.Width * s));
        int h = Math.Max(1, (int)Math.Round(src.Height * s));
        var bmp = new Bitmap(w, h);
        using var g = Graphics.FromImage(bmp);
        using var attrs = new ImageAttributes();
        attrs.SetWrapMode(WrapMode.TileFlipXY);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, attrs);
        return bmp;
    }

    // ------------------------------------------------------------ page layout + scrolling
    /// <summary>Hero height, section heights and side margins follow the window size.</summary>
    private void ApplyLayout()
    {
        int vw = Math.Max(300, host.ClientSize.Width);
        int vh = host.ClientSize.Height;
        if (vh <= 0) return;

        hero.SetImageHeight(Math.Clamp((int)(vh * 0.62), 400, 640));

        int side = Math.Max(32, (vw - MaxContentWidth) / 2);
        if (trips.Padding.Left != side) trips.Padding = new Padding(side, 8, side, 48);

        int rh = FeatureRow.HeightFor(vw);
        foreach (var r in rows) if (r.Height != rh) r.Height = rh;
        faq.UpdateHeight(vw);
        routesSection.UpdateHeight(vw);

        SetGridHeight(gridRows);
        UpdateScrollSize();

        // nav links need room: on narrow windows they are hidden (the footer has the same links)
        bool showLinks = ClientSize.Width >= 1240;
        if (navLinks != null && showLinks != navLinksShown)
        {
            navLinksShown = showLinks;
            navLinks.Visible = showLinks;
        }
    }

    private void UpdateScrollSize()
    {
        int total = 0;
        foreach (var s in sections) total += s.Height;
        host.AutoScrollMinSize = new Size(0, total);
    }

    private int SectionTop(Control c)
    {
        int y = 0;
        foreach (var s in sections)
        {
            if (s == c) return y;
            y += s.Height;
        }
        return 0;
    }

    private void GoTrips() => ScrollToY(SectionTop(trips) - 8);
    private void GoWhy() => ScrollToY(SectionTop(why));
    private void GoRoutes() => ScrollToY(SectionTop(routesSection));
    private void GoSteps() => ScrollToY(SectionTop(steps));
    private void GoFaq() => ScrollToY(SectionTop(faq));

    private int CurrentScrollY => -host.AutoScrollPosition.Y;

    /// <summary>Smooth, short scroll animation (about a fifth of a second).</summary>
    private void ScrollToY(int y)
    {
        int max = Math.Max(0, host.DisplayRectangle.Height - host.ClientSize.Height);
        scrollFrom = CurrentScrollY;
        scrollTo = Math.Clamp(y, 0, max);
        scrollStep = 0;
        if (scrollFrom == scrollTo) return;
        scrollTimer.Start();
    }

    private void ScrollTick()
    {
        const int frames = 14;
        scrollStep++;
        double t = Math.Min(1.0, scrollStep / (double)frames);
        double eased = 1 - Math.Pow(1 - t, 3);
        host.AutoScrollPosition = new Point(0, (int)Math.Round(scrollFrom + (scrollTo - scrollFrom) * eased));
        if (scrollStep >= frames) scrollTimer.Stop();
    }

    /// <summary>
    /// Mouse wheel scrolls the page wherever the pointer is over it, even when a drop-down or the date picker has
    /// the keyboard focus (otherwise the wheel would change the selected route by accident).
    /// </summary>
    bool IMessageFilter.PreFilterMessage(ref Message m)
    {
        const int WM_MOUSEWHEEL = 0x020A;
        if (m.Msg != WM_MOUSEWHEEL || IsDisposed || !Visible || ActiveForm != this) return false;
        if (cboOrigin.DroppedDown || cboDestination.DroppedDown) return false;

        Point p = Cursor.Position;
        if (!host.RectangleToScreen(host.ClientRectangle).Contains(p)) return false;

        int delta = unchecked((short)(m.WParam.ToInt64() >> 16));
        if (delta == 0) return false;

        // a long trips list scrolls inside its own table
        if (grid.RowCount > MaxGridRows && grid.RectangleToScreen(grid.ClientRectangle).Contains(p))
        {
            int first = Math.Max(0, grid.FirstDisplayedScrollingRowIndex);
            int next = Math.Clamp(first - Math.Sign(delta) * 3, 0, grid.RowCount - 1);
            if (next != first) grid.FirstDisplayedScrollingRowIndex = next;
            return true;
        }

        scrollTimer.Stop();
        host.AutoScrollPosition = new Point(0, Math.Max(0, CurrentScrollY - delta * 90 / 120));
        return true;
    }

    // ------------------------------------------------------------ navigation bar
    private static Button BrandButton(string text, Color color, bool filled, int width, int height, EventHandler click)
    {
        var b = new Button
        {
            Text = text,
            Size = new Size(width, height),
            Margin = new Padding(0, 0, 10, 0),
            FlatStyle = FlatStyle.Flat,
            Font = BtnFont,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
            BackColor = filled ? color : Color.White,
            ForeColor = filled ? Color.White : color
        };
        b.FlatAppearance.BorderColor = color;
        b.FlatAppearance.BorderSize = 1;
        b.FlatAppearance.MouseOverBackColor = filled ? ControlPaint.Dark(color, 0.08f) : Theme.Tint;
        b.FlatAppearance.MouseDownBackColor = filled ? ControlPaint.Dark(color, 0.18f) : Color.FromArgb(252, 226, 220);
        b.Click += click;
        return b;
    }

    private static Label NavLink(string text, Action click)
    {
        var l = new Label
        {
            Text = text,
            AutoSize = true,
            Font = Theme.Ui(10.5f, true),
            ForeColor = Theme.Text,
            Cursor = Cursors.Hand,
            Margin = new Padding(14, 0, 14, 0)
        };
        l.MouseEnter += (_, _) => l.ForeColor = Theme.Red;
        l.MouseLeave += (_, _) => l.ForeColor = Theme.Text;
        l.Click += (_, _) => click();
        return l;
    }

    private Control BuildNav()
    {
        const int navHeight = 76;
        var nav = new Panel { Dock = DockStyle.Top, Height = navHeight, BackColor = Color.White };

        int textX = 24;
        if (logoImage != null)
        {
            Bitmap logo = ScaleToFit(logoImage, 84, 62);
            nav.Controls.Add(new PictureBox
            {
                Image = logo,
                SizeMode = PictureBoxSizeMode.Normal,
                Bounds = new Rectangle(24, (navHeight - logo.Height) / 2, logo.Width, logo.Height),
                BackColor = Color.White
            });
            textX = 24 + logo.Width + 14;
        }
        else
        {
            nav.Controls.Add(new Label
            {
                Text = "SeatIn",
                Font = Theme.Ui(20, true),
                ForeColor = Theme.Navy,
                AutoSize = true,
                Location = new Point(24, 18)
            });
            textX = 24 + 100;
        }

        int dividerX = textX;
        nav.Controls.Add(new Label
        {
            Text = "Travel Easy",
            Font = Theme.Ui(11, true),
            ForeColor = Theme.Orange,
            AutoSize = true,
            Location = new Point(dividerX + 14, 18)
        });
        nav.Controls.Add(new Label
        {
            Text = "Online seat reservation",
            Font = Theme.Ui(9),
            ForeColor = Theme.Muted,
            AutoSize = true,
            Location = new Point(dividerX + 15, 41)
        });

        // menu links scroll the page to the matching section (like the product page this design follows)
        navLinks = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            WrapContents = false,
            Padding = new Padding(0, 26, 12, 0)
        };
        navLinks.Controls.Add(NavLink("Trips", GoTrips));
        navLinks.Controls.Add(NavLink("Why SeatIn", GoWhy));
        navLinks.Controls.Add(NavLink("Routes", GoRoutes));
        navLinks.Controls.Add(NavLink("How it works", GoSteps));
        navLinks.Controls.Add(NavLink("FAQ", GoFaq));

        var right = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            WrapContents = false,
            Padding = new Padding(0, 18, 24, 0)
        };
        right.Controls.Add(BrandButton("Sign Up", Theme.Navy, false, 112, 40, (_, _) => OnSignUpClick()));
        right.Controls.Add(BrandButton("Login", Theme.Red, true, 112, 40, (_, _) => OnLoginClick()));

        nav.Controls.Add(navLinks);
        nav.Controls.Add(right);     // added last, so it sits at the far right

        nav.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, dividerX, 20, dividerX, navHeight - 20);
            e.Graphics.DrawLine(pen, 0, nav.Height - 1, nav.Width, nav.Height - 1);
        };
        return nav;
    }

    // ------------------------------------------------------------ search card (sits on the hero)
    private static Label FieldLabel(string text) => new()
    {
        Text = text,
        Font = FieldLabelFont,
        ForeColor = Theme.Muted,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(0, 0, 0, 6)
    };

    private Control BuildSearchCard()
    {
        var card = new CardPanel { Height = HeroSection.CardHeight, Accent = true, Padding = new Padding(1, 4, 1, 1) };

        var t = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 2,
            Padding = new Padding(20, 10, 20, 12),
            BackColor = Color.White
        };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        t.Controls.Add(FieldLabel("FROM"), 0, 0);
        t.Controls.Add(FieldLabel("TO"), 1, 0);
        t.Controls.Add(FieldLabel("DEPARTURE DATE"), 2, 0);

        t.Controls.Add(cboOrigin, 0, 1);
        t.Controls.Add(cboDestination, 1, 1);

        var dateBox = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 18, 0),
            BackColor = Color.White
        };
        dateBox.Controls.Add(chkAnyDate);
        dateBox.Controls.Add(dtpDate);
        t.Controls.Add(dateBox, 2, 1);

        var search = BrandButton("Search Trips", Theme.Navy, true, 140, 40, (_, _) =>
        {
            SearchTrips();
            ScrollToY(SectionTop(trips) - 8);   // bring the results into view
        });
        var reserve = BrandButton("Login to Reserve a Seat", Theme.Red, true, 230, 40, (_, _) => OnReserveClick());
        reserve.Margin = new Padding(0);
        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0),
            BackColor = Color.White
        };
        buttons.Controls.Add(search);
        buttons.Controls.Add(reserve);
        t.Controls.Add(buttons, 3, 1);

        card.Controls.Add(t);
        return card;
    }

    // ------------------------------------------------------------ trips section
    private Control BuildTrips()
    {
        StyleTripGrid();
        gridCard.Controls.Add(grid);
        gridCard.Controls.Add(emptyLabel);
        emptyLabel.BringToFront();   // covers the table only while there is nothing to show

        var head = new Panel { Dock = DockStyle.Top, Height = HeadHeight, Padding = new Padding(0, 14, 0, 0), BackColor = Theme.Surface };
        head.Controls.Add(lblStatus);
        head.Controls.Add(new Label
        {
            Text = "Available trips",
            Dock = DockStyle.Top,
            Height = 40,
            Font = Theme.Ui(17, true),
            ForeColor = Theme.Navy,
            TextAlign = ContentAlignment.MiddleLeft
        });

        trips.Padding = new Padding(32, 8, 32, 48);
        // first added = lowest; the heading (added last) docks first, at the top
        trips.Controls.Add(gridCard);
        trips.Controls.Add(head);
        return trips;
    }

    /// <summary>The trips card is as tall as its rows (3 to 8); longer lists scroll inside the table.</summary>
    private void SetGridHeight(int rowCount)
    {
        gridRows = Math.Clamp(rowCount, 3, MaxGridRows);
        int cardH = GridHeaderHeight + gridRows * GridRowHeight + 6;
        if (gridCard.Height != cardH) gridCard.Height = cardH;
        int total = trips.Padding.Top + HeadHeight + cardH + trips.Padding.Bottom;
        if (trips.Height != total)
        {
            trips.Height = total;
            UpdateScrollSize();
        }
    }

    private void StyleTripGrid()
    {
        Theme.StyleGrid(grid);

        // double buffering removes the flicker and lag when scrolling or resizing a DataGridView
        typeof(DataGridView)
            .GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.SetValue(grid, true);

        grid.BorderStyle = BorderStyle.None;
        grid.BackgroundColor = Color.White;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        grid.GridColor = Color.FromArgb(238, 234, 229);
        grid.ColumnHeadersHeight = GridHeaderHeight;
        grid.RowTemplate.Height = GridRowHeight;

        var head = grid.ColumnHeadersDefaultCellStyle;
        head.BackColor = Color.FromArgb(250, 248, 245);
        head.ForeColor = Theme.Muted;
        head.SelectionBackColor = head.BackColor;
        head.SelectionForeColor = head.ForeColor;
        head.Font = FieldLabelFont;
        head.Padding = new Padding(14, 0, 14, 0);

        var cell = grid.DefaultCellStyle;
        cell.Font = InputFont;
        cell.ForeColor = Color.FromArgb(30, 30, 30);
        cell.BackColor = Color.White;
        cell.SelectionBackColor = Color.White;
        cell.SelectionForeColor = Color.FromArgb(30, 30, 30);
        cell.Padding = new Padding(14, 0, 14, 0);
        grid.AlternatingRowsDefaultCellStyle.BackColor = Color.White;

        grid.CellFormatting += Grid_CellFormatting;
        grid.CellMouseEnter += (_, e) => SetHoverRow(e.RowIndex);
        grid.MouseLeave += (_, _) => SetHoverRow(-1);
    }

    /// <summary>Per-column polish after the table is bound: header text, widths, alignment.</summary>
    private void PolishColumns()
    {
        foreach (DataGridViewColumn c in grid.Columns)
        {
            c.HeaderText = c.HeaderText.ToUpperInvariant();   // sorting uses the column name, not this text
            switch (c.Name)
            {
                case "Departure": c.FillWeight = 130; break;
                case "Vehicle": c.FillWeight = 90; break;
                case "Fare (PHP)": c.FillWeight = 80; break;
                case "Seats Left":
                    c.FillWeight = 70;
                    c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                default: c.FillWeight = 100; break;
            }
            c.HeaderCell.Style.Alignment = c.DefaultCellStyle.Alignment;
        }
    }

    private void SetHoverRow(int row)
    {
        if (row == hoverRow) return;
        int old = hoverRow;
        hoverRow = row;
        if (old >= 0 && old < grid.RowCount) grid.InvalidateRow(old);
        if (row >= 0 && row < grid.RowCount) grid.InvalidateRow(row);
    }

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0) return;
        if (e.RowIndex == hoverRow) e.CellStyle.BackColor = RowHover;

        // Seats Left: green when plenty, orange when running low, red "Full" when none
        if (e.ColumnIndex >= 0 && e.Value != null && e.Value != DBNull.Value &&
            grid.Columns[e.ColumnIndex].Name == "Seats Left" &&
            long.TryParse(Convert.ToString(e.Value), out long seats))
        {
            e.CellStyle.Font = SeatsFont;
            if (seats <= 0)
            {
                e.Value = "Full";
                e.FormattingApplied = true;
                e.CellStyle.ForeColor = Theme.Danger;
            }
            else if (seats <= 5) e.CellStyle.ForeColor = SeatsLow;
            else e.CellStyle.ForeColor = Theme.SeatFree;
        }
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

            // route cards ("Popular routes" section)
            var cards = new List<(string Origin, string Dest, decimal Fare)>();
            using (var cmd = new MySqlCommand("SELECT origin, destination, base_fare FROM route ORDER BY route_id LIMIT 6", conn))
            using (var rd = cmd.ExecuteReader())
                while (rd.Read()) cards.Add((rd.GetString(0), rd.GetString(1), rd.GetDecimal(2)));
            routesSection.SetRoutes(cards);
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

            hoverRow = -1;
            grid.SuspendLayout();
            try
            {
                grid.DataSource = table;
                Theme.FinishGrid(grid, "trip_id");
                PolishColumns();
                grid.ClearSelection();
                grid.CurrentCell = null;
            }
            finally { grid.ResumeLayout(); }

            bool none = table.Rows.Count == 0;
            emptyLabel.Text = "No trips match your search.\nTry another route or date.";
            emptyLabel.Visible = none;
            lblStatus.Text = none
                ? "No trips found for your search."
                : table.Rows.Count + " trip(s) found. Click a column header to sort, or log in to reserve a seat.";
            SetGridHeight(table.Rows.Count);
        }
        catch (Exception)
        {
            emptyLabel.Text = "Trips could not be loaded right now.\nPlease try again.";
            emptyLabel.Visible = true;
            lblStatus.Text = "Something went wrong while loading trips. Please try again.";
        }
    }

    /// <summary>Clicking a route card fills From and To, runs the search and scrolls to the results.</summary>
    private void PickRoute(string origin, string dest)
    {
        int i = cboOrigin.Items.IndexOf(origin);
        if (i < 0) return;
        loadingFilters = true;
        cboOrigin.SelectedIndex = i;
        loadingFilters = false;
        LoadDestinations();                       // only destinations that have a route from this origin
        int j = cboDestination.Items.IndexOf(dest);
        if (j >= 0)
        {
            loadingFilters = true;
            cboDestination.SelectedIndex = j;
            loadingFilters = false;
        }
        SearchTrips();
        ScrollToY(SectionTop(trips) - 8);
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

// =====================================================================================================
//  Page building blocks. Each one paints itself in a single pass, so the page stays light and smooth.
// =====================================================================================================

/// <summary>Shared fonts, colours and text helpers (created once, never per paint).</summary>
internal static class Fx
{
    public static readonly Font Hero = new("Segoe UI Semibold", 38f, FontStyle.Regular, GraphicsUnit.Point);
    public static readonly Font H2 = new("Segoe UI Semibold", 22f, FontStyle.Regular, GraphicsUnit.Point);
    public static readonly Font H3 = new("Segoe UI Semibold", 12.5f, FontStyle.Regular, GraphicsUnit.Point);
    public static readonly Font BodyLg = new("Segoe UI", 12f, FontStyle.Regular, GraphicsUnit.Point);
    public static readonly Font Body = new("Segoe UI", 10.5f, FontStyle.Regular, GraphicsUnit.Point);
    public static readonly Font Eyebrow = new("Segoe UI", 9f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font Btn = new("Segoe UI", 10.5f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font Num = new("Segoe UI", 18f, FontStyle.Bold, GraphicsUnit.Point);

    public static readonly Color Soft = Color.FromArgb(244, 241, 237);
    public static readonly Color FooterBg = Color.FromArgb(13, 20, 54);

    public const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.Left | TextFormatFlags.Top;
    public const TextFormatFlags Center = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter | TextFormatFlags.Top;
    public const TextFormatFlags Line = TextFormatFlags.NoPadding | TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
    public const TextFormatFlags LineCenter = TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
    public const TextFormatFlags LineRight = TextFormatFlags.NoPadding | TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;

    public static int Measure(Graphics g, string s, Font f, int width, TextFormatFlags flags) =>
        TextRenderer.MeasureText(g, s, f, new Size(Math.Max(20, width), 10000), flags).Height;

    public static int MeasureWidth(Graphics g, string s, Font f, TextFormatFlags flags) =>
        TextRenderer.MeasureText(g, s, f, new Size(10000, 10000), flags).Width;

    public static void Draw(Graphics g, string s, Font f, Color c, Rectangle r, TextFormatFlags flags) =>
        TextRenderer.DrawText(g, s, f, r, c, flags);
}

/// <summary>Scales a picture once to "cover" an area (like CSS background-size: cover) and draws it 1:1.</summary>
internal static class Cover
{
    /// <param name="ax">0 = keep the left of the picture, 1 = keep the right</param>
    /// <param name="ay">0 = keep the top, 1 = keep the bottom</param>
    public static Bitmap Build(Image src, int w, int h, float ax, float ay)
    {
        float s = Math.Max((float)w / src.Width, (float)h / src.Height);
        float sw = src.Width * s, sh = src.Height * s;
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        using var attrs = new ImageAttributes();
        attrs.SetWrapMode(WrapMode.TileFlipXY);
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        var dest = new Rectangle((int)Math.Round((w - sw) * ax), (int)Math.Round((h - sh) * ay),
                                 (int)Math.Ceiling(sw), (int)Math.Ceiling(sh));
        g.DrawImage(src, dest, 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, attrs);
        return bmp;
    }

    /// <summary>Exact 1:1 copy (no resampling, no DPI scaling, no blur).</summary>
    public static void Draw(Graphics g, Bitmap bmp, Rectangle dest)
    {
        var mode = g.InterpolationMode;
        var offset = g.PixelOffsetMode;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(bmp, dest, 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel);
        g.InterpolationMode = mode;
        g.PixelOffsetMode = offset;
    }
}

/// <summary>
/// Base for the page sections: double-buffered, and it keeps a list of clickable areas that is rebuilt on every
/// paint (buttons and links), with a hand cursor and a hover state.
/// </summary>
internal abstract class PaintedSection : Control
{
    protected readonly List<(Rectangle Rect, Action Click)> Hits = new();
    private Rectangle? hotRect;

    protected PaintedSection()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Top;
    }

    protected static int ContentWidth(int width) => Math.Max(300, Math.Min(width - 64, 1280));

    protected bool IsHot(Rectangle r) => hotRect.HasValue && hotRect.Value == r;

    protected void DrawButton(Graphics g, Rectangle r, string text, Color fill, Color fg, Color border, Color hotFill, Action click)
    {
        using (var b = new SolidBrush(IsHot(r) ? hotFill : fill)) g.FillRectangle(b, r);
        using (var p = new Pen(border)) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
        TextRenderer.DrawText(g, text, Fx.Btn, r, fg, Fx.LineCenter);
        Hits.Add((r, click));
    }

    protected void DrawLink(Graphics g, string text, Font f, Color color, Color hotColor, Rectangle r, TextFormatFlags flags, Action click)
    {
        TextRenderer.DrawText(g, text, f, r, IsHot(r) ? hotColor : color, flags);
        Hits.Add((r, click));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Rectangle? now = null;
        foreach (var h in Hits)
            if (h.Rect.Contains(e.Location)) { now = h.Rect; break; }
        Cursor = now.HasValue ? Cursors.Hand : Cursors.Default;
        if (now != hotRect)
        {
            Rectangle? old = hotRect;
            hotRect = now;
            if (old.HasValue) Invalidate(Rectangle.Inflate(old.Value, 2, 2));
            if (now.HasValue) Invalidate(Rectangle.Inflate(now.Value, 2, 2));
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        Cursor = Cursors.Default;
        if (hotRect.HasValue)
        {
            Rectangle old = hotRect.Value;
            hotRect = null;
            Invalidate(Rectangle.Inflate(old, 2, 2));
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left) return;
        foreach (var h in Hits.ToArray())
        {
            if (h.Rect.Contains(e.Location)) { h.Click(); break; }
        }
    }
}

/// <summary>White card with a hairline border and an optional red-to-orange accent line on top.</summary>
internal sealed class CardPanel : Panel
{
    public bool Accent { get; set; }

    public CardPanel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Color.White;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Width <= 1 || Height <= 1) return;
        using (var pen = new Pen(Theme.Border))
            e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        if (Accent)
        {
            var r = new Rectangle(0, 0, Width, 3);
            using var br = new LinearGradientBrush(r, Theme.Red, Theme.Orange, LinearGradientMode.Horizontal);
            e.Graphics.FillRectangle(br, r);
        }
    }
}

/// <summary>
/// Full-width hero: a wide picture with the headline on it and the search card floating over its bottom edge.
/// </summary>
internal sealed class HeroSection : PaintedSection
{
    public const int CardHeight = 108;
    private const int Tail = 28;   // space under the card

    private readonly Image? bg;
    private readonly Control card;
    private readonly Action onFind, onLogin;
    private Bitmap? cover;
    private Size coverSize;

    public int ImageHeight { get; private set; } = 420;

    public HeroSection(Image? bg, Control card, Action onFind, Action onLogin)
    {
        this.bg = bg;
        this.card = card;
        this.onFind = onFind;
        this.onLogin = onLogin;
        Controls.Add(card);
        Height = ImageHeight + CardHeight / 2 + Tail;
    }

    public void SetImageHeight(int h)
    {
        if (h == ImageHeight) return;
        ImageHeight = h;
        Height = h + CardHeight / 2 + Tail;
        PlaceCard();
        Invalidate();
    }

    private void PlaceCard()
    {
        if (Width <= 0) return;
        int cw = ContentWidth(Width);
        card.SetBounds((Width - cw) / 2, ImageHeight - CardHeight / 2, cw, CardHeight);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        PlaceCard();
    }

    private Bitmap? GetCover(Size size)
    {
        if (bg == null || size.Width <= 0 || size.Height <= 0) return null;
        if (cover == null || coverSize != size)
        {
            cover?.Dispose();
            cover = Cover.Build(bg, size.Width, size.Height, 1f, 0.8f);   // keep the bus (right side) in view
            coverSize = size;
        }
        return cover;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Hits.Clear();
        g.Clear(Theme.Surface);
        var img = new Rectangle(0, 0, Width, Math.Min(ImageHeight, Height));
        if (img.Width <= 0 || img.Height <= 0) return;

        Bitmap? c = GetCover(img.Size);
        if (c != null) Cover.Draw(g, c, img);
        else
        {
            using var br = new LinearGradientBrush(img, Theme.Navy, Color.FromArgb(120, 52, 70), LinearGradientMode.Horizontal);
            g.FillRectangle(br, img);
        }

        // soft shadow under the floating search card
        Rectangle cb = card.Bounds;
        using (var sh = new SolidBrush(Color.FromArgb(9, 10, 15, 40)))
            for (int i = 1; i <= 8; i++)
                g.FillRectangle(sh, cb.X - i, cb.Y - i + 6, cb.Width + 2 * i, cb.Height + 2 * i);

        // headline block (left side, vertically centred above the card)
        int cw = ContentWidth(Width);
        int left = (Width - cw) / 2;
        int textW = Math.Min(640, (int)(cw * 0.56));
        const string eyebrow = "SEATIN   |   TRAVEL EASY";
        const string headline = "Laging mabilis at madaling biyahe";
        const string sub = "Reserve your bus seat online, pay securely with GCash or MariBank, and travel with a digital ticket.";

        int hH = Fx.Measure(g, headline, Fx.Hero, textW, Fx.Wrap);
        int sH = Fx.Measure(g, sub, Fx.BodyLg, textW, Fx.Wrap);
        int total = 22 + 14 + hH + 14 + sH + 28 + 48;
        int avail = ImageHeight - CardHeight / 2 - 8;
        int y = Math.Max(24, (avail - total) / 2);

        using (var bar = new SolidBrush(Theme.Orange)) g.FillRectangle(bar, left, y, 44, 4);
        Fx.Draw(g, eyebrow, Fx.Eyebrow, Theme.Orange, new Rectangle(left, y + 10, textW, 20), Fx.Line);
        y += 22 + 14;
        Fx.Draw(g, headline, Fx.Hero, Color.White, new Rectangle(left, y, textW, hH), Fx.Wrap);
        y += hH + 14;
        Fx.Draw(g, sub, Fx.BodyLg, Theme.OnDark, new Rectangle(left, y, textW, sH), Fx.Wrap);
        y += sH + 28;

        DrawButton(g, new Rectangle(left, y, 168, 48), "Find a trip", Theme.Red, Color.White, Theme.Red,
            ControlPaint.Dark(Theme.Red, 0.1f), onFind);
        DrawButton(g, new Rectangle(left + 182, y, 130, 48), "Login", Color.Transparent, Color.White,
            Color.FromArgb(190, 255, 255, 255), Color.FromArgb(40, 255, 255, 255), onLogin);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            cover?.Dispose();
            bg?.Dispose();
        }
        base.Dispose(disposing);
    }
}

/// <summary>Thin dark bar above the navigation with the key facts about booking.</summary>
internal sealed class TopBar : Control
{
    private static readonly Font Plain = new("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
    private static readonly Font Bold = new("Segoe UI", 9f, FontStyle.Bold, GraphicsUnit.Point);

    public TopBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Top;
        Height = 34;
        BackColor = Fx.FooterBg;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        if (Width < 300) return;
        Fx.Draw(g, "Online seat reservation   |   Secure payment   |   Pay with GCash or MariBank", Plain, Theme.OnDark,
            new Rectangle(24, 0, Math.Max(100, Width - 48), Height), Fx.Line);
        if (Width >= 1100)
            Fx.Draw(g, "Student, Senior and PWD passengers get 20% off", Bold, Theme.Orange,
                new Rectangle(Width - 24 - 420, 0, 420, Height), Fx.LineRight);
    }
}

/// <summary>"Why ride with SeatIn?": three cards with an icon, a title and a line of text.</summary>
internal sealed class WhySection : PaintedSection
{
    private readonly (string Title, string Text, int Kind)[] items;
    private static readonly Font IconPercent = new("Segoe UI", 17f, FontStyle.Bold, GraphicsUnit.Point);

    public WhySection((string Title, string Text, int Kind)[] items)
    {
        this.items = items;
        Height = 470;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Hits.Clear();
        g.Clear(Color.White);
        if (Width <= 0) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        Fx.Draw(g, "WHY RIDE WITH SEATIN", Fx.Eyebrow, Theme.Orange, new Rectangle(0, 70, Width, 20), Fx.LineCenter);
        Fx.Draw(g, "Travel easy, from booking to boarding", Fx.H2, Theme.Navy, new Rectangle(0, 96, Width, 44), Fx.LineCenter);

        int cw = ContentWidth(Width);
        int left = (Width - cw) / 2;
        int gap = 24;
        int n = Math.Max(1, items.Length);
        int cardW = (cw - gap * (n - 1)) / n;
        const int top = 180, cardH = 210;

        for (int i = 0; i < items.Length; i++)
        {
            var r = new Rectangle(left + i * (cardW + gap), top, cardW, cardH);
            using (var b = new SolidBrush(Fx.Soft)) g.FillRectangle(b, r);
            using (var p = new Pen(Theme.Border)) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
            var accent = new Rectangle(r.X, r.Y, r.Width, 4);
            Color ac = items[i].Kind == 0 ? Theme.SeatFree : items[i].Kind == 1 ? Theme.Navy : Theme.Orange;
            using (var b = new SolidBrush(ac)) g.FillRectangle(b, accent);

            DrawIcon(g, new Rectangle(r.X + 28, r.Y + 30, 56, 56), items[i].Kind);
            Fx.Draw(g, items[i].Title, Fx.H3, Theme.Navy, new Rectangle(r.X + 28, r.Y + 104, r.Width - 56, 28), Fx.Line);
            int tw = r.Width - 56;
            int th = Fx.Measure(g, items[i].Text, Fx.Body, tw, Fx.Wrap);
            Fx.Draw(g, items[i].Text, Fx.Body, Theme.Muted, new Rectangle(r.X + 28, r.Y + 138, tw, th), Fx.Wrap);
        }
    }

    private static void DrawIcon(Graphics g, Rectangle r, int kind)
    {
        Color bg, fg;
        switch (kind)
        {
            case 0: bg = Color.FromArgb(226, 245, 237); fg = Theme.SeatFree; break;
            case 1: bg = Color.FromArgb(230, 234, 248); fg = Theme.Navy; break;
            default: bg = Color.FromArgb(254, 239, 222); fg = Theme.Orange; break;
        }
        using (var b = new SolidBrush(bg)) g.FillEllipse(b, r);
        float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
        switch (kind)
        {
            case 0:
                using (var ring = new Pen(Color.FromArgb(110, fg), 2.4f)) g.DrawEllipse(ring, cx - 13, cy - 13, 26, 26);
                using (var dot = new SolidBrush(fg)) g.FillEllipse(dot, cx - 6, cy - 6, 12, 12);
                break;
            case 1:
                using (var pen = new Pen(fg, 2.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawEllipse(pen, cx - 12, cy - 12, 24, 24);
                    g.DrawLine(pen, cx, cy, cx, cy - 7);
                    g.DrawLine(pen, cx, cy, cx + 6, cy + 4);
                }
                break;
            default:
                TextRenderer.DrawText(g, "%", IconPercent, r, fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                break;
        }
    }
}

/// <summary>
/// "Popular routes": one card per route from the database. Clicking a card fills From and To and searches.
/// </summary>
internal sealed class RoutesSection : PaintedSection
{
    private const int CardH = 190, GapY = 24, HeaderH = 190, BottomH = 80;

    private static readonly (Color A, Color B)[] Palettes =
    {
        (Color.FromArgb(22, 34, 84),  Color.FromArgb(58, 78, 168)),
        (Color.FromArgb(160, 26, 34), Color.FromArgb(242, 110, 40)),
        (Color.FromArgb(14, 110, 88), Color.FromArgb(40, 178, 130)),
        (Color.FromArgb(120, 52, 90), Color.FromArgb(230, 120, 90)),
        (Color.FromArgb(30, 64, 120), Color.FromArgb(30, 160, 190)),
        (Color.FromArgb(180, 90, 14), Color.FromArgb(250, 190, 70))
    };

    private readonly Action<string, string> onPick;
    private List<(string Origin, string Dest, decimal Fare)> routes = new();

    public event EventHandler? HeightChanged;

    public RoutesSection(Action<string, string> onPick)
    {
        this.onPick = onPick;
        Height = 0;                      // hidden until the routes are loaded
    }

    public void SetRoutes(List<(string Origin, string Dest, decimal Fare)> list)
    {
        routes = list;
        UpdateHeight(Width > 0 ? Width : 1280);
        Invalidate();
    }

    private static int Cols(int width) => width >= 1100 ? 3 : width >= 760 ? 2 : 1;

    private int ComputeHeight(int width)
    {
        if (routes.Count == 0) return 0;
        int cols = Cols(width);
        int rowCount = (routes.Count + cols - 1) / cols;
        return HeaderH + rowCount * CardH + (rowCount - 1) * GapY + BottomH;
    }

    public void UpdateHeight(int width)
    {
        int h = ComputeHeight(width);
        if (Height != h)
        {
            Height = h;
            HeightChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Hits.Clear();
        g.Clear(Theme.Surface);
        if (Width <= 0 || routes.Count == 0) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        Fx.Draw(g, "POPULAR ROUTES", Fx.Eyebrow, Theme.Orange, new Rectangle(0, 70, Width, 20), Fx.LineCenter);
        Fx.Draw(g, "Where do you want to go?", Fx.H2, Theme.Navy, new Rectangle(0, 96, Width, 44), Fx.LineCenter);
        Fx.Draw(g, "Choose a route to see its trips and seats left.", Fx.Body, Theme.Muted, new Rectangle(0, 140, Width, 26), Fx.LineCenter);

        int cw = ContentWidth(Width);
        int left = (Width - cw) / 2;
        int cols = Cols(Width);
        int gap = 24;
        int cardW = (cw - gap * (cols - 1)) / cols;
        var soft = Color.FromArgb(236, 241, 255);

        for (int i = 0; i < routes.Count; i++)
        {
            var route = routes[i];
            int row = i / cols, col = i % cols;
            var r = new Rectangle(left + col * (cardW + gap), HeaderH + row * (CardH + GapY), cardW, CardH);
            var pal = Palettes[i % Palettes.Length];

            using (var br = new LinearGradientBrush(r, pal.A, pal.B, LinearGradientMode.ForwardDiagonal))
                g.FillRectangle(br, r);

            // soft decorative circles, clipped to the card
            g.SetClip(r);
            using (var c1 = new SolidBrush(Color.FromArgb(30, 255, 255, 255))) g.FillEllipse(c1, r.Right - 190, r.Y - 70, 280, 280);
            using (var c2 = new SolidBrush(Color.FromArgb(20, 255, 255, 255))) g.FillEllipse(c2, r.Right - 110, r.Y + 90, 220, 220);
            g.ResetClip();

            // origin -> destination
            Fx.Draw(g, "FROM  " + route.Origin.ToUpperInvariant(), Fx.Eyebrow, soft, new Rectangle(r.X + 26, r.Y + 24, r.Width - 52, 20), Fx.Line);
            using (var pen = new Pen(Color.FromArgb(150, 255, 255, 255), 2f) { DashStyle = DashStyle.Dot })
                g.DrawLine(pen, r.X + 32, r.Y + 52, r.X + 32, r.Y + 74);
            Fx.Draw(g, route.Dest, Fx.H2, Color.White, new Rectangle(r.X + 26, r.Y + 74, r.Width - 52, 44), Fx.Line);

            Fx.Draw(g, "from PHP " + route.Fare.ToString("N2"), Fx.Body, soft, new Rectangle(r.X + 26, r.Bottom - 50, r.Width - 190, 28), Fx.Line);
            Fx.Draw(g, "Find trips  \u2192", Fx.Btn, Color.White, new Rectangle(r.Right - 170, r.Bottom - 50, 144, 28), Fx.LineRight);

            if (IsHot(r))
                using (var pen = new Pen(Color.FromArgb(230, 255, 255, 255), 3f))
                    g.DrawRectangle(pen, r.X + 1, r.Y + 1, r.Width - 3, r.Height - 3);

            string o = route.Origin, d = route.Dest;
            Hits.Add((r, () => onPick(o, d)));
        }
    }
}

/// <summary>
/// One alternating section: a half-width picture on one side, text with a short list and a link on the other.
/// </summary>
internal sealed class FeatureRow : PaintedSection
{
    private readonly Image? img;
    private readonly bool imageRight;
    private readonly Color bg;
    private readonly string eyebrow, title, body, ctaText;
    private readonly string[] bullets;
    private readonly Action ctaAction;
    private Bitmap? cover;
    private Size coverSize;

    /// <summary>Row height follows the picture's proportions (about 3:2) so nothing important is cropped.</summary>
    public static int HeightFor(int width) => Math.Clamp((int)(width * 0.52 / 1.5), 440, 620);

    public FeatureRow(Image? img, bool imageRight, Color bg, string eyebrow, string title, string body,
                      string[] bullets, string ctaText, Action ctaAction)
    {
        this.img = img;
        this.imageRight = imageRight;
        this.bg = bg;
        this.eyebrow = eyebrow;
        this.title = title;
        this.body = body;
        this.bullets = bullets;
        this.ctaText = ctaText;
        this.ctaAction = ctaAction;
        Height = 480;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Hits.Clear();
        g.Clear(bg);
        if (Width <= 0 || Height <= 0) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        int split = imageRight ? (int)(Width * 0.48) : (int)(Width * 0.52);
        var ir = imageRight ? new Rectangle(split, 0, Width - split, Height) : new Rectangle(0, 0, split, Height);

        if (img != null && ir.Width > 0 && ir.Height > 0)
        {
            if (cover == null || coverSize != ir.Size)
            {
                cover?.Dispose();
                cover = Cover.Build(img, ir.Width, ir.Height, 0.5f, 0.5f);
                coverSize = ir.Size;
            }
            Cover.Draw(g, cover, ir);
        }
        else
        {
            using var br = new LinearGradientBrush(ir, Theme.Navy, Color.FromArgb(120, 52, 70), LinearGradientMode.ForwardDiagonal);
            g.FillRectangle(br, ir);
        }

        int cw = ContentWidth(Width);
        int left = (Width - cw) / 2;
        int tx, tw;
        if (imageRight) { tx = left; tw = split - left - 56; }
        else { tx = split + 56; tw = Width - left - tx; }
        tw = Math.Max(300, tw);

        int hT = Fx.Measure(g, title, Fx.H2, tw, Fx.Wrap);
        int hB = Fx.Measure(g, body, Fx.Body, tw, Fx.Wrap);
        int total = 4 + 16 + 20 + 12 + hT + 14 + hB + 20 + bullets.Length * 32 + 14 + 30;
        int y = Math.Max(20, (Height - total) / 2);

        using (var bar = new SolidBrush(Theme.Red)) g.FillRectangle(bar, tx, y, 44, 4);
        y += 4 + 16;
        Fx.Draw(g, eyebrow, Fx.Eyebrow, Theme.Orange, new Rectangle(tx, y, tw, 20), Fx.Line);
        y += 20 + 12;
        Fx.Draw(g, title, Fx.H2, Theme.Navy, new Rectangle(tx, y, tw, hT), Fx.Wrap);
        y += hT + 14;
        Fx.Draw(g, body, Fx.Body, Theme.Muted, new Rectangle(tx, y, tw, hB), Fx.Wrap);
        y += hB + 20;

        foreach (string b in bullets)
        {
            DrawCheck(g, new Rectangle(tx, y + 4, 20, 20));
            Fx.Draw(g, b, Fx.Body, Theme.Text, new Rectangle(tx + 32, y, tw - 32, 28), Fx.Line);
            y += 32;
        }
        y += 14;

        string label = ctaText + "   \u2192";
        int lw = Fx.MeasureWidth(g, label, Fx.Btn, Fx.LineCenter) + 6;
        DrawLink(g, label, Fx.Btn, Theme.Red, Theme.PrimaryDark, new Rectangle(tx, y, lw, 30), Fx.Line, ctaAction);
    }

    private static void DrawCheck(Graphics g, Rectangle r)
    {
        using (var b = new SolidBrush(Color.FromArgb(226, 245, 237))) g.FillEllipse(b, r);
        using var pen = new Pen(Theme.SeatFree, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLines(pen, new[]
        {
            new PointF(r.X + 5.5f, r.Y + 10.5f),
            new PointF(r.X + 8.8f, r.Y + 13.8f),
            new PointF(r.X + 14.5f, r.Y + 6.8f)
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            cover?.Dispose();
            img?.Dispose();
        }
        base.Dispose(disposing);
    }
}

/// <summary>"How it works": four numbered steps in a row.</summary>
internal sealed class StepsSection : PaintedSection
{
    private static readonly (string Title, string Text)[] Items =
    {
        ("Search a trip", "Choose your route and date and see how many seats are left on each trip."),
        ("Choose your seat", "Pick a seat on the seat map. It is held for you while you pay."),
        ("Pay securely", "Pay online with GCash or MariBank to confirm your booking."),
        ("Show your ticket", "Get a digital ticket you can print or save as a PDF.")
    };

    public StepsSection()
    {
        Height = 400;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Hits.Clear();
        g.Clear(Theme.Surface);
        if (Width <= 0) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        Fx.Draw(g, "HOW IT WORKS", Fx.Eyebrow, Theme.Orange, new Rectangle(0, 64, Width, 20), Fx.LineCenter);
        Fx.Draw(g, "From search to seat in four steps", Fx.H2, Theme.Navy, new Rectangle(0, 90, Width, 44), Fx.LineCenter);

        int cw = ContentWidth(Width);
        int left = (Width - cw) / 2;
        int col = cw / Items.Length;
        const int d = 60;
        int cy = 205;

        using var line = new Pen(Color.FromArgb(214, 208, 200), 2f) { DashStyle = DashStyle.Dash };
        for (int i = 0; i < Items.Length - 1; i++)
        {
            int x1 = left + col * i + col / 2 + d / 2 + 14;
            int x2 = left + col * (i + 1) + col / 2 - d / 2 - 14;
            g.DrawLine(line, x1, cy, x2, cy);
        }

        for (int i = 0; i < Items.Length; i++)
        {
            int cx = left + col * i + col / 2;
            var circle = new Rectangle(cx - d / 2, cy - d / 2, d, d);
            using (var b = new SolidBrush(i == Items.Length - 1 ? Theme.Orange : Theme.Navy)) g.FillEllipse(b, circle);
            Fx.Draw(g, (i + 1).ToString(), Fx.Num, Color.White, circle, Fx.LineCenter);

            Fx.Draw(g, Items[i].Title, Fx.H3, Theme.Navy, new Rectangle(cx - col / 2 + 10, cy + 48, col - 20, 28), Fx.LineCenter);
            int tw = col - 56;
            int th = Fx.Measure(g, Items[i].Text, Fx.Body, tw, Fx.Center);
            Fx.Draw(g, Items[i].Text, Fx.Body, Theme.Muted, new Rectangle(cx - tw / 2, cy + 84, tw, th), Fx.Center);
        }
    }
}

/// <summary>Frequently asked questions: click a question to open or close its answer (one open at a time).</summary>
internal sealed class FaqSection : PaintedSection
{
    private const int HeaderArea = 168;
    private const int RowHeight = 68;

    private readonly (string Q, string A)[] items;
    private int open = 0;

    public event EventHandler? HeightChanged;

    public FaqSection(string lockMinutes)
    {
        items = new[]
        {
            ("Do I need an account to reserve a seat?",
             "You can browse trips without an account. To reserve a seat, sign up and log in first."),
            ("How long is my seat held?",
             "A reserved seat is held for " + lockMinutes + " minutes while you pay. If the payment is not completed in time, the seat is released automatically for other passengers."),
            ("How can I pay?",
             "Pay online with GCash or MariBank."),
            ("Who gets a discount?",
             "Student, Senior and PWD passengers get 20% off the fare."),
            ("Can I change my seat or cancel a booking?",
             "Yes. From My Bookings you can change your seat or cancel an active upcoming booking. If you already paid, the payment is marked as refunded and the seat is released."),
            ("Where do I find my ticket?",
             "After you pay, open your booking to see your digital ticket. You can print it or save it as a PDF.")
        };
        Height = ComputeHeight(1280);
    }

    private static int PanelWidth(int width) => Math.Max(300, Math.Min(width - 64, 880));

    private int ComputeHeight(int width)
    {
        int w = PanelWidth(width) - 64;
        int h = HeaderArea;
        for (int i = 0; i < items.Length; i++)
        {
            h += RowHeight;
            if (i == open)
                h += TextRenderer.MeasureText(items[i].A, Fx.Body, new Size(w, 10000), Fx.Wrap).Height + 28;
        }
        return h + 72;
    }

    public void UpdateHeight(int width)
    {
        int h = ComputeHeight(width);
        if (Height != h)
        {
            Height = h;
            HeightChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Hits.Clear();
        g.Clear(Color.White);
        if (Width <= 0) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        Fx.Draw(g, "FAQ", Fx.Eyebrow, Theme.Orange, new Rectangle(0, 64, Width, 20), Fx.LineCenter);
        Fx.Draw(g, "Frequently asked questions", Fx.H2, Theme.Navy, new Rectangle(0, 90, Width, 44), Fx.LineCenter);

        int pw = PanelWidth(Width);
        int left = (Width - pw) / 2;
        int y = HeaderArea;
        using var line = new Pen(Theme.Border);
        using var accent = new Pen(Theme.Red, 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(line, left, y, left + pw, y);

        for (int i = 0; i < items.Length; i++)
        {
            int index = i;
            var head = new Rectangle(left, y, pw, RowHeight);
            bool hot = IsHot(head);
            Fx.Draw(g, items[i].Q, Fx.H3, i == open || hot ? Theme.Red : Theme.Navy,
                new Rectangle(left + 8, y, pw - 72, RowHeight), Fx.Line);

            // plus / minus icon
            int ix = left + pw - 28, iy = y + RowHeight / 2;
            g.DrawLine(accent, ix - 7, iy, ix + 7, iy);
            if (i != open) g.DrawLine(accent, ix, iy - 7, ix, iy + 7);
            Hits.Add((head, () =>
            {
                open = open == index ? -1 : index;
                UpdateHeight(Width);
                Invalidate();
            }));
            y += RowHeight;

            if (i == open)
            {
                int aw = pw - 64;
                int ah = Fx.Measure(g, items[i].A, Fx.Body, aw, Fx.Wrap);
                Fx.Draw(g, items[i].A, Fx.Body, Theme.Muted, new Rectangle(left + 8, y - 6, aw, ah), Fx.Wrap);
                y += ah + 28 - 6;
            }
            g.DrawLine(line, left, y, left + pw, y);
        }
    }
}

/// <summary>Dark call-to-action band before the footer.</summary>
internal sealed class CtaBand : PaintedSection
{
    private readonly Action login, signUp;

    public CtaBand(Action login, Action signUp)
    {
        this.login = login;
        this.signUp = signUp;
        Height = 230;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Hits.Clear();
        if (Width <= 0 || Height <= 0) return;

        using (var br = new LinearGradientBrush(ClientRectangle, Theme.Navy, Color.FromArgb(58, 30, 84), LinearGradientMode.Horizontal))
            g.FillRectangle(br, ClientRectangle);
        using (var glow = new SolidBrush(Color.FromArgb(40, Theme.Red)))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.FillEllipse(glow, Width - 420, -140, 620, 420);
        }

        int cw = ContentWidth(Width);
        int left = (Width - cw) / 2;
        int tw = Math.Max(260, cw - 330);

        Fx.Draw(g, "Ready to travel with SeatIn?", Fx.H2, Color.White, new Rectangle(left, Height / 2 - 48, tw, 44), Fx.Line);
        Fx.Draw(g, "Log in to reserve your seat, or create an account in a minute.", Fx.BodyLg, Theme.OnDarkMuted,
            new Rectangle(left, Height / 2 + 2, tw, 30), Fx.Line);

        int by = (Height - 48) / 2;
        int bx = left + cw - 272;
        DrawButton(g, new Rectangle(bx, by, 130, 48), "Login", Theme.Red, Color.White, Theme.Red,
            ControlPaint.Dark(Theme.Red, 0.1f), login);
        DrawButton(g, new Rectangle(bx + 142, by, 130, 48), "Sign Up", Color.Transparent, Color.White,
            Color.FromArgb(190, 255, 255, 255), Color.FromArgb(40, 255, 255, 255), signUp);
    }
}

/// <summary>Dark footer with the logo, quick links, account links and key facts.</summary>
internal sealed class FooterSection : PaintedSection
{
    private readonly Bitmap? logo;
    private readonly string lockMinutes;

    public Action? GoTrips { get; set; }
    public Action? GoWhy { get; set; }
    public Action? GoSteps { get; set; }
    public Action? GoFaq { get; set; }
    public Action? DoLogin { get; set; }
    public Action? DoSignUp { get; set; }
    public Action? DoReserve { get; set; }

    public FooterSection(Bitmap? logo, string lockMinutes)
    {
        this.logo = logo;
        this.lockMinutes = lockMinutes;
        Height = 340;
    }

    private void Link(Graphics g, string text, int x, int y, int w, Action? click)
    {
        var r = new Rectangle(x, y, w, 26);
        DrawLink(g, text, Fx.Body, Theme.OnDark, Theme.Orange, r, Fx.Line, () => click?.Invoke());
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Hits.Clear();
        if (Width <= 0 || Height <= 0) return;
        g.Clear(Fx.FooterBg);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var top = new Rectangle(0, 0, Width, 3);
        using (var br = new LinearGradientBrush(top, Theme.Red, Theme.Orange, LinearGradientMode.Horizontal))
            g.FillRectangle(br, top);

        int cw = ContentWidth(Width);
        int left = (Width - cw) / 2;
        int brandW = (int)(cw * 0.34);
        int colW = (cw - brandW) / 3;
        int y0 = 56;

        // brand column
        int logoBottom = y0;
        if (logo != null)
        {
            var pill = new Rectangle(left, y0, logo.Width + 28, logo.Height + 20);
            using (var b = new SolidBrush(Color.White)) g.FillRectangle(b, pill);
            g.DrawImage(logo, pill.X + 14, pill.Y + 10, logo.Width, logo.Height);
            logoBottom = pill.Bottom;
        }
        int bw = brandW - 40;
        const string blurb = "Reserve your bus seat online, pay securely and travel with a digital ticket. Laging mabilis at madaling biyahe.";
        int bh = Fx.Measure(g, blurb, Fx.Body, bw, Fx.Wrap);
        Fx.Draw(g, blurb, Fx.Body, Theme.OnDarkMuted, new Rectangle(left, logoBottom + 18, bw, bh), Fx.Wrap);

        // link columns
        int x = left + brandW;
        Fx.Draw(g, "EXPLORE", Fx.Eyebrow, Theme.Orange, new Rectangle(x, y0, colW, 20), Fx.Line);
        Link(g, "Trips", x, y0 + 34, colW - 20, GoTrips);
        Link(g, "Why SeatIn", x, y0 + 66, colW - 20, GoWhy);
        Link(g, "How it works", x, y0 + 98, colW - 20, GoSteps);
        Link(g, "FAQ", x, y0 + 130, colW - 20, GoFaq);

        x += colW;
        Fx.Draw(g, "ACCOUNT", Fx.Eyebrow, Theme.Orange, new Rectangle(x, y0, colW, 20), Fx.Line);
        Link(g, "Login", x, y0 + 34, colW - 20, DoLogin);
        Link(g, "Sign Up", x, y0 + 66, colW - 20, DoSignUp);
        Link(g, "Reserve a seat", x, y0 + 98, colW - 20, DoReserve);

        x += colW;
        Fx.Draw(g, "GOOD TO KNOW", Fx.Eyebrow, Theme.Orange, new Rectangle(x, y0, colW, 20), Fx.Line);
        int fw = colW - 20;
        string[] facts =
        {
            "A seat is held " + lockMinutes + " minutes while you pay",
            "Student, Senior and PWD fares get 20% off",
            "Pay with GCash or MariBank"
        };
        int fy = y0 + 34;
        foreach (string f in facts)
        {
            int fh = Fx.Measure(g, f, Fx.Body, fw, Fx.Wrap);
            Fx.Draw(g, f, Fx.Body, Theme.OnDarkMuted, new Rectangle(x, fy, fw, fh), Fx.Wrap);
            fy += fh + 10;
        }

        // bottom bar
        int by = Height - 64;
        using (var pen = new Pen(Color.FromArgb(48, 60, 110))) g.DrawLine(pen, left, by, left + cw, by);
        Fx.Draw(g, "POWERED BY", Fx.Eyebrow, Theme.OnDarkMuted, new Rectangle(left, by + 1, 90, 62), Fx.Line);
        Fx.Draw(g, "SeatIn Systems", Fx.H3, Theme.Orange, new Rectangle(left + 94, by + 1, 200, 62), Fx.Line);
        Fx.Draw(g, "Travel Easy   |   \u00A9 " + DateTime.Now.Year + " SeatIn Systems", Fx.Body, Theme.OnDarkMuted,
            new Rectangle(left + cw - 420, by + 1, 420, 62), Fx.LineRight);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) logo?.Dispose();
        base.Dispose(disposing);
    }
}
