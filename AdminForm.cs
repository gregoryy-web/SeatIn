namespace SeatIn;

/// <summary>Admin panel: one tab per back-office function.</summary>
public class AdminForm : Form
{
    private readonly TabControl tabs = new() { Dock = DockStyle.Fill };

    public AdminForm()
    {
        Session.RequireAdmin();

        Text = "SeatIn - Admin Panel";
        ClientSize = new Size(1200, 740);
        MinimumSize = new Size(1000, 600);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.White;
        Font = Theme.Ui();

        var band = Theme.HeaderBand("SeatIn Admin Panel", 56);
        band.Controls.Add(new Label
        {
            Text = "Signed in as " + Session.Username + " (Admin)",
            ForeColor = Color.White,
            AutoSize = true,
            Dock = DockStyle.Right,
            Padding = new Padding(0, 18, 20, 0)
        });

        tabs.Font = Theme.Ui(10, true);
        tabs.Padding = new Point(16, 6);
        AddTab("Dashboard", new DashboardPanel());
        AddTab("Trips", new TripsPanel());
        AddTab("Bookings", new ReservationsPanel());
        AddTab("Routes && Vehicles", new MasterPanel());
        AddTab("Reports", new ReportsPanel());
        AddTab("Backup && Restore", new BackupPanel());
        AddTab("Audit Log", new AuditPanel());

        tabs.SelectedIndexChanged += (_, _) => RefreshSelected();
        Shown += (_, _) => RefreshSelected();

        Controls.Add(tabs);
        Controls.Add(band);
    }

    private void AddTab(string title, Control content)
    {
        var page = new TabPage(title) { BackColor = Color.White };
        content.Dock = DockStyle.Fill;
        page.Controls.Add(content);
        tabs.TabPages.Add(page);
    }

    private void RefreshSelected()
    {
        if (!Session.IsAdmin) return;
        var page = tabs.SelectedTab;
        if (page != null && page.Controls.Count > 0 && page.Controls[0] is IRefreshable r)
            r.RefreshData();
    }
}
