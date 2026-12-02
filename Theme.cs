using MySqlConnector;

namespace SeatIn;

/// <summary>A message that is safe to show to the user as-is.</summary>
public class UserException : Exception
{
    public UserException(string message) : base(message) { }
}

public interface IRefreshable
{
    void RefreshData();
}

public static class Msg
{
    public static void Info(string text) =>
        MessageBox.Show(text, "SeatIn", MessageBoxButtons.OK, MessageBoxIcon.Information);

    public static void Warn(string text) =>
        MessageBox.Show(text, "SeatIn", MessageBoxButtons.OK, MessageBoxIcon.Warning);

    public static void Error(string text) =>
        MessageBox.Show(text, "SeatIn", MessageBoxButtons.OK, MessageBoxIcon.Error);

    public static bool Confirm(string text) =>
        MessageBox.Show(text, "SeatIn", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
}

/// <summary>
/// Central error handling. Users only ever see friendly messages,
/// never SQL text, stack traces or connection details.
/// </summary>
public static class Safe
{
    public static void Run(Action action, string failMessage = "Something went wrong. Please try again.")
    {
        try { action(); }
        catch (UserException ex) { Msg.Warn(ex.Message); }
        catch (UnauthorizedAccessException) { Msg.Error("You do not have permission to do that."); }
        catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
        {
            Msg.Warn("That record already exists.");
        }
        catch (MySqlException)
        {
            Msg.Error("Cannot reach the database right now. Make sure MySQL is running in XAMPP, then try again.");
        }
        catch (Exception) { Msg.Error(failMessage); }
    }
}

public static class Theme
{
    // Calm navy + blue palette (matches the design mockup)
    public static readonly Color Primary = Color.FromArgb(37, 99, 235);
    public static readonly Color PrimaryDark = Color.FromArgb(29, 78, 216);
    public static readonly Color Deep = Color.FromArgb(16, 24, 48);
    public static readonly Color Tint = Color.FromArgb(232, 240, 254);
    public static readonly Color Surface = Color.FromArgb(243, 246, 251);
    public static readonly Color Text = Color.FromArgb(30, 41, 59);
    public static readonly Color Muted = Color.FromArgb(100, 116, 139);
    public static readonly Color Border = Color.FromArgb(222, 229, 240);
    public static readonly Color Danger = Color.FromArgb(200, 40, 50);   // error messages only

    // Text and hover colours used on the dark navy sidebar / banners
    public static readonly Color OnDark = Color.FromArgb(214, 225, 248);
    public static readonly Color OnDarkMuted = Color.FromArgb(150, 166, 206);
    public static readonly Color SidebarHover = Color.FromArgb(36, 48, 88);

    // Seat map colours (same meaning as the design mockup: free / selected / busy)
    public static readonly Color SeatFree = Color.FromArgb(26, 168, 120);
    public static readonly Color SeatHold = Color.FromArgb(255, 205, 110);
    public static readonly Color SeatBusy = Color.FromArgb(160, 168, 184);

    public static Font Ui(float size = 10, bool bold = false) =>
        new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular);

    public static void StyleButton(Button b, bool filled = true)
    {
        b.UseVisualStyleBackColor = false;
        b.FlatStyle = FlatStyle.Flat;
        b.Font = Ui(10, true);
        b.FlatAppearance.BorderSize = 1;

        void Apply()
        {
            if (b.Enabled)
            {
                b.Cursor = Cursors.Hand;
                b.BackColor = filled ? Primary : Color.White;
                b.ForeColor = filled ? Color.White : Primary;
                b.FlatAppearance.BorderColor = Primary;
                b.FlatAppearance.MouseOverBackColor = filled ? PrimaryDark : Tint;
            }
            else
            {
                // Clearly grey so nobody mistakes a disabled button for an active one.
                b.Cursor = Cursors.No;
                b.BackColor = Color.FromArgb(233, 237, 244);
                b.ForeColor = Color.FromArgb(148, 160, 180);
                b.FlatAppearance.BorderColor = Color.FromArgb(214, 221, 234);
                b.FlatAppearance.MouseOverBackColor = Color.FromArgb(233, 237, 244);
            }
        }
        b.EnabledChanged += (_, _) => Apply();
        Apply();
    }

    public static Button MakeButton(string text, EventHandler onClick, bool filled = true, int width = 140, int height = 36)
    {
        var b = new Button { Text = text, Size = new Size(width, height), Margin = new Padding(0, 0, 8, 4) };
        StyleButton(b, filled);
        b.Click += onClick;
        return b;
    }

    public static Label Lbl(string text) => new Label
    {
        Text = text,
        AutoSize = true,
        Margin = new Padding(0, 8, 6, 0),
        ForeColor = Text
    };

    /// <summary>Docked-top wrapping toolbar for filters and action buttons.</summary>
    public static FlowLayoutPanel Bar() => new FlowLayoutPanel
    {
        Dock = DockStyle.Top,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        WrapContents = true,
        Padding = new Padding(10, 8, 10, 4),
        BackColor = Color.White
    };

    public static Panel HeaderBand(string title, int height = 60)
    {
        var p = new Panel { Dock = DockStyle.Top, Height = height, BackColor = Primary };
        p.Controls.Add(new Label
        {
            Text = title,
            ForeColor = Color.White,
            Font = Ui(16, true),
            AutoSize = true,
            Location = new Point(20, Math.Max(4, (height - 32) / 2))
        });
        return p;
    }

    public static void StyleGrid(DataGridView g)
    {
        g.ReadOnly = true;
        g.AllowUserToAddRows = false;
        g.AllowUserToDeleteRows = false;
        g.AllowUserToResizeRows = false;
        g.MultiSelect = false;
        g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        g.RowHeadersVisible = false;
        g.BackgroundColor = Color.White;
        g.BorderStyle = BorderStyle.FixedSingle;
        g.GridColor = Color.FromArgb(226, 232, 242);
        g.EnableHeadersVisualStyles = false;
        g.ColumnHeadersDefaultCellStyle.BackColor = Primary;
        g.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
        g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Primary;
        g.ColumnHeadersDefaultCellStyle.Font = Ui(10, true);
        g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        g.ColumnHeadersHeight = 34;
        g.RowTemplate.Height = 30;
        g.DefaultCellStyle.SelectionBackColor = PrimaryDark;
        g.DefaultCellStyle.SelectionForeColor = Color.White;
        g.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(246, 249, 254);
    }

    /// <summary>Hides id columns and applies date and money formats after binding.</summary>
    public static void FinishGrid(DataGridView g, params string[] hide)
    {
        foreach (DataGridViewColumn c in g.Columns)
        {
            if (hide.Contains(c.Name)) c.Visible = false;
            if (c.ValueType == typeof(DateTime))
                c.DefaultCellStyle.Format = "MMM dd, yyyy  hh:mm tt";
            else if (c.ValueType == typeof(decimal))
            {
                c.DefaultCellStyle.Format = "N2";
                c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            }
        }
    }

    public static int? GridId(DataGridView g, string column)
    {
        if (g.CurrentRow == null || !g.Columns.Contains(column)) return null;
        object? v = g.CurrentRow.Cells[column].Value;
        if (v == null || v == DBNull.Value) return null;
        return Convert.ToInt32(v);
    }

    public static string GridText(DataGridView g, string column)
    {
        if (g.CurrentRow == null || !g.Columns.Contains(column)) return "";
        return Convert.ToString(g.CurrentRow.Cells[column].Value) ?? "";
    }
}
