namespace SeatIn;

/// <summary>Small seat-picker pop-up that only offers seats that are still free on the same trip.</summary>
public class ChangeSeatDialog : Form
{
    private readonly SeatPicker picker = new() { Dock = DockStyle.Fill };
    private readonly Button btnOk;
    private readonly Label lblPick = new();

    public int? NewSeatId => picker.SelectedSeatId;
    public int NewSeatNo => picker.SelectedSeatNo;

    public ChangeSeatDialog(int tripId, int currentSeatId, string currentLabel)
    {
        Text = "Change Seat";
        ClientSize = new Size(420, 640);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.White;
        Font = Theme.Ui();

        var top = new Panel { Dock = DockStyle.Top, Height = 92, Padding = new Padding(20, 10, 20, 0) };
        var legend = SeatPicker.Legend(true);
        legend.Location = new Point(20, 58);
        top.Controls.Add(new Label
        {
            Text = "Your current seat: " + currentLabel,
            Font = Theme.Ui(11, true),
            AutoSize = true,
            Location = new Point(20, 14)
        });
        top.Controls.Add(new Label
        {
            Text = "Pick one of the available seats below.",
            ForeColor = Theme.Muted,
            AutoSize = true,
            Location = new Point(20, 36)
        });
        top.Controls.Add(legend);

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 70, Padding = new Padding(20, 12, 20, 12) };
        btnOk = Theme.MakeButton("Confirm New Seat", (_, _) => DialogResult = DialogResult.OK, true, 190, 44);
        btnOk.Dock = DockStyle.Fill;
        btnOk.Enabled = false;
        var cancel = Theme.MakeButton("Cancel", (_, _) => DialogResult = DialogResult.Cancel, false, 110, 44);
        cancel.Dock = DockStyle.Right;
        bottom.Controls.Add(btnOk);
        bottom.Controls.Add(cancel);

        Controls.Add(picker);
        Controls.Add(bottom);
        Controls.Add(top);
        CancelButton = cancel;

        picker.SelectionChanged += (_, _) =>
        {
            btnOk.Enabled = picker.SelectedSeatId != null;
            btnOk.Text = picker.SelectedSeatId == null ? "Confirm New Seat" : "Move me to seat " + Data.SeatLabel(picker.SelectedSeatNo);
        };

        Shown += (_, _) => Safe.Run(() =>
        {
            using var conn = Db.Open();
            picker.LoadSeats(conn, tripId, currentSeatId);
        });
    }
}
