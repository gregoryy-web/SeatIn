using System.Data;
using System.Globalization;

namespace SeatIn;

/// <summary>Admin: maintain routes (with base fares) and vehicles.</summary>
public class MasterPanel : UserControl, IRefreshable
{
    private readonly DataGridView routeGrid = new() { Dock = DockStyle.Fill };
    private readonly DataGridView vehicleGrid = new() { Dock = DockStyle.Fill };

    public MasterPanel()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        Font = Theme.Ui();
        Theme.StyleGrid(routeGrid);
        Theme.StyleGrid(vehicleGrid);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        layout.Controls.Add(Section("Routes", routeGrid,
            Theme.MakeButton("Add Route", (_, _) => AddRoute(), true, 120),
            Theme.MakeButton("Edit Route", (_, _) => EditRoute(), false, 120)), 0, 0);
        layout.Controls.Add(Section("Vehicles", vehicleGrid,
            Theme.MakeButton("Add Vehicle", (_, _) => AddVehicle(), true, 130),
            Theme.MakeButton("Edit Vehicle", (_, _) => EditVehicle(), false, 130)), 1, 0);
        Controls.Add(layout);
    }

    private static Panel Section(string title, DataGridView grid, Button b1, Button b2)
    {
        var p = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10) };
        var bar = Theme.Bar();
        bar.Controls.Add(new Label
        {
            Text = title,
            Font = Theme.Ui(13, true),
            ForeColor = Theme.Navy,
            AutoSize = true,
            Margin = new Padding(0, 4, 20, 0)
        });
        bar.Controls.Add(b1);
        bar.Controls.Add(b2);
        p.Controls.Add(grid);
        p.Controls.Add(bar);
        return p;
    }

    public void RefreshData()
    {
        Safe.Run(() =>
        {
            Session.RequireAdmin();
            using var conn = Db.Open();
            routeGrid.DataSource = Data.Table(conn,
                "SELECT route_id, origin AS `Origin`, destination AS `Destination`, base_fare AS `Base Fare (PHP)` FROM route ORDER BY origin, destination");
            Theme.FinishGrid(routeGrid, "route_id");
            vehicleGrid.DataSource = Data.Table(conn,
                "SELECT vehicle_id, plate_no AS `Plate No`, type AS `Type`, capacity AS `Seats` FROM vehicle ORDER BY plate_no");
            Theme.FinishGrid(vehicleGrid, "vehicle_id");
        });
    }

    private const decimal MinBaseFare = 18.00m;

    private static string? ValidateRoute(Dictionary<string, string> v)
    {
        if (v["from"].Length == 0 || v["to"].Length == 0) return "Please enter the origin and the destination.";
        if (v["from"].Equals(v["to"], StringComparison.OrdinalIgnoreCase)) return "Origin and destination must be different.";
        if (decimal.Parse(v["fare"], CultureInfo.InvariantCulture) < MinBaseFare) return "The base fare must be at least PHP 18.00.";
        return null;
    }

    private void AddRoute() => Safe.Run(() =>
    {
        Session.RequireAdmin();
        var v = FieldDialog.Ask(this, "Add Route", new[]
        {
            new Field("from", "Origin", FieldKind.Text),
            new Field("to", "Destination", FieldKind.Text),
            new Field("fare", "Base fare (PHP)", FieldKind.Money, "18.00")
        }, ValidateRoute);
        if (v == null) return;

        using var conn = Db.Open();
        using var ins = Data.Cmd(conn, null,
            "INSERT INTO route (origin, destination, base_fare) VALUES (@o, @d, @f)",
            ("o", v["from"]), ("d", v["to"]), ("f", decimal.Parse(v["fare"], CultureInfo.InvariantCulture)));
        ins.ExecuteNonQuery();
        Audit.Log("Added route " + v["from"] + " to " + v["to"]);
        RefreshData();
    });

    private void EditRoute() => Safe.Run(() =>
    {
        Session.RequireAdmin();
        int? id = Theme.GridId(routeGrid, "route_id");
        if (id == null) { Msg.Info("Please select a route first."); return; }

        var v = FieldDialog.Ask(this, "Edit Route", new[]
        {
            new Field("from", "Origin", FieldKind.Text, Theme.GridText(routeGrid, "Origin")),
            new Field("to", "Destination", FieldKind.Text, Theme.GridText(routeGrid, "Destination")),
            new Field("fare", "Base fare (PHP)", FieldKind.Money,
                Convert.ToDecimal(routeGrid.CurrentRow!.Cells["Base Fare (PHP)"].Value).ToString(CultureInfo.InvariantCulture))
        }, ValidateRoute);
        if (v == null) return;

        using var conn = Db.Open();
        using var up = Data.Cmd(conn, null,
            "UPDATE route SET origin = @o, destination = @d, base_fare = @f WHERE route_id = @r",
            ("o", v["from"]), ("d", v["to"]), ("f", decimal.Parse(v["fare"], CultureInfo.InvariantCulture)), ("r", id));
        up.ExecuteNonQuery();
        Audit.Log("Updated route " + id);
        RefreshData();
    });

    private static string? ValidatePlate(string plate) =>
        plate.Length < 3 || plate.Length > 15 ? "The plate number must be 3 to 15 characters." : null;

    private void AddVehicle() => Safe.Run(() =>
    {
        Session.RequireAdmin();
        var v = FieldDialog.Ask(this, "Add Vehicle", new[]
        {
            new Field("plate", "Plate number", FieldKind.Text),
            new Field("type", "Type", FieldKind.Combo, "Bus", new[] { "Bus", "Van" }),
            new Field("cap", "Number of seats", FieldKind.Number, "15")
        }, vals =>
        {
            int cap = (int)decimal.Parse(vals["cap"], CultureInfo.InvariantCulture);
            return ValidatePlate(vals["plate"]) ?? (cap < 1 || cap > 60 ? "Seats must be between 1 and 60." : null);
        });
        if (v == null) return;

        using var conn = Db.Open();
        using var ins = Data.Cmd(conn, null,
            "INSERT INTO vehicle (plate_no, type, capacity) VALUES (@p, @t, @c)",
            ("p", v["plate"].ToUpperInvariant()), ("t", v["type"]), ("c", (int)decimal.Parse(v["cap"], CultureInfo.InvariantCulture)));
        ins.ExecuteNonQuery();
        Audit.Log("Added vehicle " + v["plate"]);
        RefreshData();
    });

    private void EditVehicle() => Safe.Run(() =>
    {
        Session.RequireAdmin();
        int? id = Theme.GridId(vehicleGrid, "vehicle_id");
        if (id == null) { Msg.Info("Please select a vehicle first."); return; }

        var v = FieldDialog.Ask(this, "Edit Vehicle", new[]
        {
            new Field("plate", "Plate number", FieldKind.Text, Theme.GridText(vehicleGrid, "Plate No")),
            new Field("type", "Type", FieldKind.Combo, Theme.GridText(vehicleGrid, "Type"), new[] { "Bus", "Van" })
        }, vals => ValidatePlate(vals["plate"]));
        if (v == null) return;

        using var conn = Db.Open();
        using var up = Data.Cmd(conn, null,
            "UPDATE vehicle SET plate_no = @p, type = @t WHERE vehicle_id = @v",
            ("p", v["plate"].ToUpperInvariant()), ("t", v["type"]), ("v", id));
        up.ExecuteNonQuery();
        Audit.Log("Updated vehicle " + id);
        RefreshData();
    });
}