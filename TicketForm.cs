using System.Data;

namespace SeatIn;

public class TicketForm : Form
{
    private readonly DataTable? data;

    public TicketForm(string ticketNo)
    {
        Text = "SeatIn - Digital Ticket";
        ClientSize = new Size(460, 670);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.White;
        Font = Theme.Ui();

        Controls.Add(Theme.HeaderBand("Your Digital Ticket", 64));

        try { data = ReportService.Ticket(ticketNo); }
        catch (Exception) { data = null; }

        int y = 84;
        if (data == null)
        {
            Controls.Add(new Label
            {
                Text = "The ticket could not be loaded.",
                AutoSize = true,
                Location = new Point(30, y)
            });
        }
        else
        {
            foreach (DataRow row in data.Rows)
            {
                Controls.Add(new Label
                {
                    Text = Convert.ToString(row[0]),
                    ForeColor = Theme.Muted,
                    AutoSize = true,
                    Location = new Point(30, y)
                });
                bool isTotal = Convert.ToString(row[0]) == "Total Paid";
                Controls.Add(new Label
                {
                    Text = Convert.ToString(row[1]),
                    Font = Theme.Ui(isTotal ? 12 : 10, true),
                    ForeColor = isTotal ? Theme.Primary : Theme.Text,
                    AutoSize = false,
                    Bounds = new Rectangle(170, y - (isTotal ? 3 : 0), 262, 28),
                    AutoEllipsis = true
                });
                y += 33;
            }
        }

        var print = Theme.MakeButton("Print / Save PDF", (_, _) => PrintTicket(), true, 190, 40);
        print.Location = new Point(30, 610);
        var close = Theme.MakeButton("Close", (_, _) => Close(), false, 190, 40);
        close.Location = new Point(240, 610);
        print.Enabled = data != null;
        Controls.Add(print);
        Controls.Add(close);
    }

    private void PrintTicket()
    {
        if (data == null) return;
        Safe.Run(() => ReportService.Preview(this, ReportService.TicketDoc(data)));
    }
}
