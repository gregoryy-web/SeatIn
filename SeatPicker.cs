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
    private const int MaxFitSeats = 10;   // up to this many seats: fit without scrolling; more: scroll

    private readonly Panel body = new() { BackColor = Color.White };
    private readonly List<Button> seatButtons = new();
    private Font? seatFont;
    private bool compact;
    private int topArea = 64, rowH = RowH, btnH = 40;
    private readonly Dictionary<Button, (int Id, int No, string Status, bool Own)> map = new();
    private Button? selected;

    public int? SelectedSeatId { get; private set; }
    public int SelectedSeatNo { get; private set; }
    public event EventHandler? SelectionChanged;

    public SeatPicker()
    {
        AutoScroll = false;   // turned on only for buses with more than MaxFitSeats seats
        BackColor = Color.White;
        body.Paint += PaintBody;
        Controls.Add(body);
        Resize += (_, _) => Relayout();
    }

    private void CenterBody()
    {
        body.Top = 8;
        body.Left = Math.Max(8, (ClientSize.Width - body.Width) / 2);
    }

    /// <summary>
    /// Buses with up to 10 seats are fitted into the space with no scrollbar (the rows are tightened a little
    /// if needed). Bigger buses keep full-size seats and the map scrolls instead.
    /// </summary>
    private void Relayout()
    {
        int count = seatButtons.Count;
        if (count == 0) return;

        int rows = (count + 3) / 4;
        bool scrollMode = count > MaxFitSeats;
        int availH = Math.Max(60, ClientSize.Height - 16);
        int fullH = 64 + rows * RowH + 16;

        compact = !scrollMode && fullH > availH;
        if (compact)
        {
            topArea = 46;
            rowH = Math.Clamp((availH - topArea - 12) / rows, 22, RowH);
            btnH = Math.Clamp(rowH - 6, 16, 40);
        }
        else
        {
            topArea = 64; rowH = RowH; btnH = 40;
        }

        float fs = btnH >= 34 ? 9f : btnH >= 26 ? 8f : 7.5f;
        var newFont = Theme.Ui(fs, true);
        for (int i = 0; i < count; i++)
        {
            int row = i / 4, col = i % 4;
            var b = seatButtons[i];
            b.Location = new Point(Pad + col * Pitch + (col >= 2 ? Aisle : 0), topArea + row * rowH);
            b.Size = new Size(Pitch - 6, btnH);
            b.Font = newFont;
        }
        seatFont?.Dispose();
        seatFont = newFont;

        body.Size = new Size(Pad * 2 + 4 * Pitch + Aisle - 6, topArea + rows * rowH + (compact ? 12 : 16));
        AutoScroll = scrollMode;
        AutoScrollMinSize = scrollMode ? new Size(0, body.Height + 20) : Size.Empty;
        CenterBody();
        body.Invalidate();
    }

    public static Control Legend(bool showOwn = false)
    {
        var f = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Color.Transparent };
        var items = new List<(string, Color)>
        {
            ("Available", Theme.SeatFree), ("Selected", Theme.Accent),
            ("On hold", Theme.SeatHold), ("Booked", Theme.SeatBusy)
        };
        if (showOwn) items.Add(("Your seat", Theme.Navy));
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
        using var pen = new Pen(Color.FromArgb(218, 210, 202), 2);
        using var fill = new SolidBrush(Color.FromArgb(250, 248, 245));
        g.FillPath(fill, path);
        g.DrawPath(pen, path);

        using var chip = new SolidBrush(Color.FromArgb(237, 232, 226));
        var chipRect = compact ? new RectangleF(Pad, 10, 84, 24) : new RectangleF(Pad, 16, 84, 30);
        g.FillRectangle(chip, chipRect);
        using var f = Theme.Ui(compact ? 7.5f : 8.5f, true);
        using var tb = new SolidBrush(Theme.Muted);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString("Driver", f, tb, chipRect, sf);
    }

    public void Clear()
    {
        body.Controls.Clear();
        seatButtons.Clear();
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
            seatButtons.Add(b);
        }

        body.ResumeLayout();
        Relayout();
    }

    private void ApplyStyle(Button b)
    {
        var info = map[b];
        bool free = info.Status == "Available" && !info.Own;
        if (info.Own)
        {
            b.BackColor = Theme.Navy; b.ForeColor = Color.White;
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
        b.FlatAppearance.MouseOverBackColor = free ? Theme.Accent : b.BackColor;
    }

    private void Pick(Button b)
    {
        var info = map[b];
        if (info.Status != "Available" || info.Own) return;

        if (selected != null) ApplyStyle(selected);
        selected = b;
        SelectedSeatId = info.Id;
        SelectedSeatNo = info.No;
        b.BackColor = Theme.Accent;
        b.ForeColor = Color.White;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }
}