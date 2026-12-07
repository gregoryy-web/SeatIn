using System.Data;

namespace SeatIn;

/// <summary>Admin: read-only view of the audit log (logins, changes, backups, reports).</summary>
public class AuditPanel : UserControl, IRefreshable
{
    private readonly TextBox txtSearch = new() { Width = 260 };
    private readonly DataGridView grid = new() { Dock = DockStyle.Fill };
    private readonly Label lblCount = new() { AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(12, 8, 0, 0) };

    public AuditPanel()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        Font = Theme.Ui();
        Theme.StyleGrid(grid);

        var bar = Theme.Bar();
        bar.Controls.Add(Theme.Lbl("Search"));
        bar.Controls.Add(txtSearch);
        bar.Controls.Add(Theme.MakeButton("Reset", (_, _) => { txtSearch.Clear(); RefreshData(); }, false, 90));
        bar.Controls.Add(lblCount);
        txtSearch.TextChanged += (_, _) => RefreshData();  // filter live as the user types

        Controls.Add(grid);
        Controls.Add(bar);
    }

    public void RefreshData()
    {
        Safe.Run(() =>
        {
            Session.RequireAdmin();
            using var conn = Db.Open();
            DataTable t = Data.Table(conn,
                @"SELECT l.log_id AS `No`,
                         COALESCE(u.username, '(system / guest)') AS `User`,
                         l.action AS `Action`,
                         l.logged_at AS `Time`
                  FROM audit_log l LEFT JOIN users u ON u.user_id = l.user_id
                  WHERE l.action LIKE @q OR u.username LIKE @q
                  ORDER BY l.log_id DESC LIMIT 500",
                ("q", "%" + txtSearch.Text.Trim() + "%"));
            grid.DataSource = t;
            Theme.FinishGrid(grid);
            lblCount.Text = "Showing the latest " + t.Rows.Count + " entries";
        });
    }
}
