using System.Drawing.Drawing2D;
using MySqlConnector;

namespace SeatIn;

/// <summary>Bus-shaped seat map (2 + 2 seats per row with an aisle), like the design mockup.</summary>
public class SeatPicker : Panel
{
    private const int Pitch = 58;
    private const int RowH = 50;
    private const int Pad = 26;
    private const int Aisle = 40;

    private readonly Panel body = new() { BackColor = Color.White };
    private readonly Dictionary<Button, (int Id, int No, string Status, bool Own)> map = new();
    private Button? selected;

    public int? SelectedSeatId { get; private set; }
    public int SelectedSeatNo { get; private set; }
    public event EventHandler? SelectionChanged;

    public SeatPicker()
    {
        AutoScroll = true;
        BackColor = Color.White;
        body.Paint += PaintBody;
        Controls.Add(body);
        Resize += (_, _) => CenterBody();
    }

    private void CenterBody()
    {
        body.Top = 8;
        body.Left = Math.Max(8, (ClientSize.Width - body.Width) / 2);
    }

    public static Control Legend(bool showOwn = false)
    {
        var f = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Color.Transparent };
        var items = new List<(string, Color)>
        {
            ("Available", Theme.SeatFree), ("Selected", Theme.Primary),
            ("On hold", Theme.SeatHold), ("Booked", Theme.SeatBusy)
        };
        if (showOwn) items.Add(("Your seat", Theme.PrimaryDark));
        foreach (var (text, color) in items)
        {
            f.Controls.Add(new Panel { Size = new Size(14, 14), BackColor = color, Margin = new Padding(0, 5, 5, 0) });
            f.Controls.Add(new Label { Text = text, AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 2, 14, 0) });
        }
        return f;
    }

    private static GraphicsPath RoundRect(Rectangle r, int radius)
    {
        int d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    private void PaintBody(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = RoundRect(new Rectangle(1, 1, body.Width - 3, body.Height - 3), 26);
        using var pen = new Pen(Color.FromArgb(200, 210, 228), 2);
        using var fill = new SolidBrush(Color.FromArgb(247, 249, 253));
        g.FillPath(fill, path);
        g.DrawPath(pen, path);

        using var chip = new SolidBrush(Color.FromArgb(226, 232, 245));
        g.FillRectangle(chip, Pad, 16, 84, 30);
        using var f = Theme.Ui(8.5f, true);
        using var tb = new SolidBrush(Theme.Muted);
        g.DrawString("Driver", f, tb, Pad + 20, 22);
    }

    public void Clear()
    {
        body.Controls.Clear();
        map.Clear();
        selected = null;
        SelectedSeatId = null;
        SelectedSeatNo = 0;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Loads the seats of a trip. ownSeatId marks the passenger's current seat (used when changing seats).</summary>
    public void LoadSeats(MySqlConnection conn, int tripId, int? ownSeatId = null)
    {
        Data.ReleaseExpired(conn);
        Clear();

        var seats = new List<(int Id, int No, string Status)>();
        using (var cmd = Data.Cmd(conn, null,
            "SELECT seat_id, seat_no, status FROM seat WHERE trip_id = @t ORDER BY CAST(seat_no AS UNSIGNED)", ("t", tripId)))
        using (var rd = cmd.ExecuteReader())
        {
            while (rd.Read())
                seats.Add((Convert.ToInt32(rd.GetValue(0)), Convert.ToInt32(rd.GetValue(1)), rd.GetString(2)));
        }

        body.SuspendLayout();
        for (int i = 0; i < seats.Count; i++)
        {
            int row = i / 4, col = i % 4;
            int x = Pad + col * Pitch + (col >= 2 ? Aisle : 0);
            int y = 64 + row * RowH;
            var s = seats[i];
            bool own = ownSeatId == s.Id;

            var b = new Button
            {
                Text = Data.SeatLabel(s.No),
                Size = new Size(Pitch - 6, 40),
                Location = new Point(x, y),
                FlatStyle = FlatStyle.Flat,
                Font = Theme.Ui(9, true),
                UseVisualStyleBackColor = false,
                TabStop = false
            };
            b.FlatAppearance.BorderSize = 0;
            map[b] = (s.Id, s.No, s.Status, own);
            ApplyStyle(b);
            b.Click += (_, _) => Pick(b);
            body.Controls.Add(b);
        }

        int rows = (seats.Count + 3) / 4;
        body.Size = new Size(Pad * 2 + 4 * Pitch + Aisle - 6, 64 + rows * RowH + 16);
        body.ResumeLayout();
        AutoScrollMinSize = new Size(0, body.Height + 20);
        CenterBody();
    }

    private void ApplyStyle(Button b)
    {
        var info = map[b];
        bool free = info.Status == "Available" && !info.Own;
        if (info.Own)
        {
            b.BackColor = Theme.PrimaryDark; b.ForeColor = Color.White;
        }
        else if (info.Status == "Available")
        {
            b.BackColor = Theme.SeatFree; b.ForeColor = Color.White;
        }
        else if (info.Status == "Locked")
        {
            b.BackColor = Theme.SeatHold; b.ForeColor = Color.FromArgb(90, 60, 0);
        }
        else
        {
            b.BackColor = Theme.SeatBusy; b.ForeColor = Color.White;
        }
        b.Cursor = free ? Cursors.Hand : Cursors.No;
        b.FlatAppearance.MouseOverBackColor = free ? Theme.Primary : b.BackColor;
    }

    private void Pick(Button b)
    {
        var info = map[b];
        if (info.Status != "Available" || info.Own) return;

        if (selected != null) ApplyStyle(selected);
        selected = b;
        SelectedSeatId = info.Id;
        SelectedSeatNo = info.No;
        b.BackColor = Theme.Primary;
        b.ForeColor = Color.White;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }
}
