namespace SeatIn;

/// <summary>
/// Dedicated app window shown after login: dark sidebar on the left, page title and a white card on the right.
/// Closing it (or pressing Logout) signs the user out and returns to the public landing page.
/// </summary>
public abstract class ShellForm : Form
{
    private sealed class Page
    {
        public Button Button = null!;
        public string Title = "";
        public string Subtitle = "";
        public Func<Control> Make = null!;
        public Control? View;
    }

    private static readonly Color Hover = Theme.SidebarHover;

    private readonly Panel sidebar = new() { Dock = DockStyle.Left, Width = 240, BackColor = Theme.Deep };
    private readonly FlowLayoutPanel nav = new()
    {
        Dock = DockStyle.Fill,
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        Padding = new Padding(12, 8, 12, 8),
        BackColor = Theme.Deep
    };
    private readonly Panel host = new() { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(28, 20, 28, 28) };
    private readonly Panel cardInner = new() { Dock = DockStyle.Fill, BackColor = Color.White };
    private readonly Label lblTitle = new();
    private readonly Label lblSub = new();
    private readonly List<Page> pages = new();

    protected ShellForm(string portalName)
    {
        Text = "SeatIn - " + portalName;
        ClientSize = new Size(1280, 780);
        MinimumSize = new Size(1100, 660);
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
        BackColor = Theme.Surface;
        Font = Theme.Ui();

        BuildSidebar(portalName);
        BuildHost();
        Controls.Add(host);
        Controls.Add(sidebar);

        Shown += (_, _) =>
        {
            if (pages.Count > 0) Navigate(pages[0]);
        };
        FormClosed += (_, _) =>
        {
            if (Session.IsLoggedIn) Audit.Log("Logout");
            Session.Clear();
        };
    }

    private void BuildSidebar(string portalName)
    {
        var brand = new Panel { Dock = DockStyle.Top, Height = 90, BackColor = Theme.Deep };
        brand.Controls.Add(new Label
        {
            Text = "SeatIn",
            Font = Theme.Ui(22, true),
            ForeColor = Color.White,
            AutoSize = true,
            Location = new Point(20, 16)
        });
        brand.Controls.Add(new Label
        {
            Text = portalName,
            Font = Theme.Ui(9, true),
            ForeColor = Theme.Orange,
            AutoSize = true,
            Location = new Point(23, 58)
        });
        brand.Paint += (_, e) =>
        {
            var r = new Rectangle(0, brand.Height - 4, brand.Width, 4);
            using var br = new System.Drawing.Drawing2D.LinearGradientBrush(r, Theme.Red, Theme.Orange,
                System.Drawing.Drawing2D.LinearGradientMode.Horizontal);
            e.Graphics.FillRectangle(br, r);
        };

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 132, BackColor = Theme.Deep };
        bottom.Controls.Add(new Label
        {
            Text = Session.FullName.Length > 0 ? Session.FullName : Session.Username,
            Font = Theme.Ui(10, true),
            ForeColor = Color.White,
            AutoSize = false,
            AutoEllipsis = true,
            Bounds = new Rectangle(20, 14, 200, 22)
        });
        bottom.Controls.Add(new Label
        {
            Text = Session.Role,
            ForeColor = Theme.OnDarkMuted,
            AutoSize = true,
            Location = new Point(20, 38)
        });
        var logout = Theme.MakeButton("Logout", (_, _) => Close(), true, 208, 42);
        logout.Location = new Point(16, 72);
        bottom.Controls.Add(logout);

        sidebar.Controls.Add(nav);
        sidebar.Controls.Add(bottom);
        sidebar.Controls.Add(brand);
    }

    private void BuildHost()
    {
        var header = new Panel { Dock = DockStyle.Top, Height = 88, BackColor = Theme.Surface };
        lblTitle.Font = Theme.Ui(20, true);
        lblTitle.ForeColor = Theme.Navy;
        lblTitle.AutoSize = true;
        lblTitle.Location = new Point(0, 0);
        lblSub.ForeColor = Theme.Muted;
        lblSub.AutoSize = true;
        lblSub.Location = new Point(2, 46);
        header.Controls.Add(lblTitle);
        header.Controls.Add(lblSub);
        header.Paint += (_, e) =>
        {
            var r = new Rectangle(2, 76, 56, 4);
            using var br = new System.Drawing.Drawing2D.LinearGradientBrush(r, Theme.Red, Theme.Orange,
                System.Drawing.Drawing2D.LinearGradientMode.Horizontal);
            e.Graphics.FillRectangle(br, r);
        };

        var border = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Border, Padding = new Padding(1) };
        border.Controls.Add(cardInner);

        host.Controls.Add(border);
        host.Controls.Add(header);
    }

    protected void AddPage(string text, string subtitle, Func<Control> make)
    {
        var page = new Page { Title = text, Subtitle = subtitle, Make = make };
        var b = new Button
        {
            Text = "   " + text,
            Size = new Size(216, 46),
            Margin = new Padding(0, 0, 0, 4),
            FlatStyle = FlatStyle.Flat,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Theme.OnDark,
            BackColor = Theme.Deep,
            Font = Theme.Ui(10.5f, true),
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false
        };
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = Hover;
        b.Click += (_, _) => Navigate(page);
        page.Button = b;
        pages.Add(page);
        nav.Controls.Add(b);
    }

    private void Navigate(Page page)
    {
        Safe.Run(() =>
        {
            foreach (var p in pages)
            {
                bool on = ReferenceEquals(p, page);
                p.Button.BackColor = on ? Theme.Primary : Theme.Deep;
                p.Button.FlatAppearance.MouseOverBackColor = on ? Theme.Primary : Hover;
                if (p.View != null) p.View.Visible = false;
            }

            if (page.View == null)
            {
                page.View = page.Make();
                page.View.Dock = DockStyle.Fill;
                cardInner.Controls.Add(page.View);
            }
            page.View.Visible = true;
            page.View.BringToFront();
            lblTitle.Text = page.Title;
            lblSub.Text = page.Subtitle;
            if (page.View is IRefreshable r) r.RefreshData();
        });
    }
}
