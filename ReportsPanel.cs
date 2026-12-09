namespace SeatIn;

/// <summary>Admin: pick a report, preview it and print it (or save it as PDF).</summary>
public class ReportsPanel : UserControl, IRefreshable
{
    private readonly ComboBox cboReport = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox cboTrip = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly DateTimePicker dtpFrom = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "MMM dd, yyyy" };
    private readonly DateTimePicker dtpTo = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "MMM dd, yyyy" };
    private readonly Label lblTrip = new() { Text = "Trip", AutoSize = true };
    private readonly Label lblFrom = new() { Text = "From date", AutoSize = true };
    private readonly Label lblTo = new() { Text = "To date", AutoSize = true };
    private readonly Label lblHelp = new() { AutoSize = false, ForeColor = Theme.Muted };

    public ReportsPanel()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        Font = Theme.Ui();

        Controls.Add(new Label
        {
            Text = "Reports",
            Font = Theme.Ui(16, true),
            ForeColor = Theme.Navy,
            AutoSize = true,
            Location = new Point(30, 24)
        });

        Controls.Add(new Label { Text = "Report", AutoSize = true, Location = new Point(30, 80) });
        cboReport.SetBounds(30, 104, 320, 28);
        cboReport.Items.AddRange(new object[] { "Trip Manifest", "Sales Report", "Passenger List" });
        cboReport.SelectedIndex = 0;
        cboReport.SelectedIndexChanged += (_, _) => ToggleInputs();
        Controls.Add(cboReport);

        lblTrip.Location = new Point(30, 150);
        cboTrip.SetBounds(30, 174, 520, 28);
        lblFrom.Location = new Point(30, 150);
        dtpFrom.SetBounds(30, 174, 150, 28);
        lblTo.Location = new Point(210, 150);
        dtpTo.SetBounds(210, 174, 150, 28);
        dtpFrom.Value = DateTime.Today.AddDays(-7);
        dtpTo.Value = DateTime.Today.AddDays(7);
        Controls.AddRange(new Control[] { lblTrip, cboTrip, lblFrom, dtpFrom, lblTo, dtpTo });

        lblHelp.SetBounds(30, 222, 620, 50);
        Controls.Add(lblHelp);

        var btn = Theme.MakeButton("Preview / Print Report", (_, _) => Generate(), true, 220, 42);
        btn.Location = new Point(30, 284);
        Controls.Add(btn);

        Controls.Add(new Label
        {
            Text = "In the report window use the Export button (PDF, Word, Excel) or the Print button.",
            ForeColor = Theme.Muted,
            AutoSize = true,
            Location = new Point(30, 340)
        });
        ToggleInputs();
    }

    private void ToggleInputs()
    {
        bool manifest = cboReport.SelectedIndex == 0;
        lblTrip.Visible = cboTrip.Visible = manifest;
        lblFrom.Visible = dtpFrom.Visible = lblTo.Visible = dtpTo.Visible = !manifest;
        lblHelp.Text = cboReport.SelectedIndex switch
        {
            0 => "Lists every paid passenger on the chosen trip with seat, ticket number and fare. Give this to the driver or dispatcher.",
            1 => "Lists all approved payments in the date range with online and walk-in subtotals.",
            _ => "Lists paid passengers for trips departing within the date range."
        };
    }

    public void RefreshData()
    {
        Safe.Run(() =>
        {
            Session.RequireAdmin();
            using var conn = Db.Open();
            cboTrip.Items.Clear();
            // List every trip (including departed ones) with how many paid passengers it has,
            // so you can see which trips will actually produce a manifest.
            cboTrip.Items.AddRange(Data.Options(conn,
                @"SELECT t.trip_id,
                         CONCAT(r.origin, ' to ', r.destination, '  -  ', DATE_FORMAT(t.departure, '%b %d, %Y %h:%i %p'),
                                '  (', COUNT(DISTINCT tk.ticket_no), ' paid)')
                  FROM trip t JOIN route r ON r.route_id = t.route_id
                  LEFT JOIN reservation rv ON rv.trip_id = t.trip_id AND rv.status = 'Paid'
                  LEFT JOIN payment py ON py.reservation_id = rv.reservation_id AND py.status = 'Approved'
                  LEFT JOIN ticket tk ON tk.payment_id = py.payment_id
                  GROUP BY t.trip_id, r.origin, r.destination, t.departure
                  ORDER BY t.departure DESC LIMIT 200"));
            // Start on the newest trip that has passengers.
            int first = -1;
            for (int i = 0; i < cboTrip.Items.Count; i++)
                if (!cboTrip.Items[i]!.ToString()!.EndsWith("(0 paid)")) { first = i; break; }
            if (cboTrip.Items.Count > 0) cboTrip.SelectedIndex = first >= 0 ? first : 0;
        });
    }

    private void Generate() => Safe.Run(() =>
    {
        Session.RequireAdmin();
        string kind;
        int tripId = 0;
        if (cboReport.SelectedIndex == 0)
        {
            if (cboTrip.SelectedIndex < 0) throw new UserException("Please select a trip.");
            if (cboTrip.Text.EndsWith("(0 paid)"))
                throw new UserException("This trip has no paid passengers yet, so there is nothing to list on the manifest. Choose a trip that shows 1 or more paid.");
            tripId = Data.IdOf(cboTrip.Text);
            kind = "manifest";
        }
        else
        {
            if (dtpFrom.Value.Date > dtpTo.Value.Date)
                throw new UserException("The start date must not be after the end date.");
            kind = cboReport.SelectedIndex == 1 ? "sales" : "passengers";
        }

        // Preferred: the Crystal Report viewer (SeatIn.Reports).
        if (CrystalLauncher.Open(kind, tripId, dtpFrom.Value.Date, dtpTo.Value.Date, Session.Username))
        {
            Audit.Log("Generated Crystal report: " + kind);
            return;
        }

        // Fallback while the viewer is not built: the built-in print preview.
        ReportDocument doc = kind == "manifest" ? ReportService.Manifest(tripId)
            : kind == "sales" ? ReportService.Sales(dtpFrom.Value, dtpTo.Value)
            : ReportService.Passengers(dtpFrom.Value, dtpTo.Value);
        Audit.Log("Generated report: " + doc.Title);
        ReportService.Preview(FindForm(), doc);
    }, "The report could not be generated. Please try again.");
}