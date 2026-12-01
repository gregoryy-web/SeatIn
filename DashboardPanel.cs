namespace SeatIn;

/// <summary>Admin: quick numbers for today.</summary>
public class DashboardPanel : UserControl, IRefreshable
{
    private readonly FlowLayoutPanel cards = new()
    {
        Dock = DockStyle.Fill,
        Padding = new Padding(24),
        AutoScroll = true
    };

    public DashboardPanel()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        Font = Theme.Ui();

        var welcome = new Label
        {
            Text = "Welcome, " + Session.Username + ". Here is today at the terminal.",
            Font = Theme.Ui(13, true),
            ForeColor = Theme.PrimaryDark,
            Dock = DockStyle.Top,
            Height = 52,
            Padding = new Padding(24, 18, 0, 0)
        };
        Controls.Add(cards);
        Controls.Add(welcome);
    }

    private static Panel Card(string title, string value)
    {
        var p = new Panel { Size = new Size(230, 120), Margin = new Padding(0, 0, 20, 20), BackColor = Theme.Tint };
        p.Paint += (_, e) =>
        {
            using var b = new SolidBrush(Theme.Primary);
            e.Graphics.FillRectangle(b, 0, 0, p.Width, 5);
        };
        p.Controls.Add(new Label
        {
            Text = value,
            Font = Theme.Ui(24, true),
            ForeColor = Theme.PrimaryDark,
            AutoSize = true,
            Location = new Point(16, 22)
        });
        p.Controls.Add(new Label
        {
            Text = title,
            ForeColor = Theme.Muted,
            AutoSize = true,
            Location = new Point(18, 82)
        });
        return p;
    }

    private static string Scalar(MySqlConnector.MySqlConnection conn, string sql)
    {
        using var c = new MySqlConnector.MySqlCommand(sql, conn);
        return Convert.ToString(c.ExecuteScalar()) ?? "0";
    }

    private static string SalesToday(MySqlConnector.MySqlConnection conn)
    {
        using var c = new MySqlConnector.MySqlCommand(
            "SELECT COALESCE(SUM(amount), 0) FROM payment WHERE status = 'Approved' AND DATE(paid_at) = CURDATE()", conn);
        return Convert.ToDecimal(c.ExecuteScalar()).ToString("N2");
    }

    public void RefreshData()
    {
        Safe.Run(() =>
        {
            Session.RequireAdmin();
            using var conn = Db.Open();
            Data.ReleaseExpired(conn);
            cards.Controls.Clear();
            cards.Controls.Add(Card("Upcoming scheduled trips",
                Scalar(conn, "SELECT COUNT(*) FROM trip WHERE is_archived = 0 AND status = 'Scheduled' AND departure >= NOW()")));
            cards.Controls.Add(Card("Online tickets sold today",
                Scalar(conn, "SELECT COUNT(*) FROM reservation WHERE booking_type = 'Online' AND status = 'Paid' AND DATE(created_at) = CURDATE()")));
            cards.Controls.Add(Card("Walk-in tickets sold today",
                Scalar(conn, "SELECT COUNT(*) FROM reservation WHERE booking_type = 'Walk-in' AND status = 'Paid' AND DATE(created_at) = CURDATE()")));
            cards.Controls.Add(Card("Sales today (PHP)",
                SalesToday(conn)));
            cards.Controls.Add(Card("Seats on hold (unpaid)",
                Scalar(conn, "SELECT COUNT(*) FROM seat WHERE status = 'Locked'")));
            cards.Controls.Add(Card("Registered passengers",
                Scalar(conn, "SELECT COUNT(*) FROM users WHERE role = 'Passenger'")));
        });
    }
}
