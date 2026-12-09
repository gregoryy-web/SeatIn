using System.Data;
using System.Globalization;
using System.Text;

namespace SeatIn;

/// <summary>Admin: retrieve, search/filter/sort, add, update, dispatch and archive trips.</summary>
public class TripsPanel : UserControl, IRefreshable
{
    private readonly TextBox txtSearch = new() { Width = 200 };
    private readonly ComboBox cboStatus = new() { Width = 120, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckBox chkArchived = new() { Text = "Show archived", AutoSize = true, Margin = new Padding(8, 6, 8, 0) };
    private readonly DataGridView grid = new() { Dock = DockStyle.Fill };
    private readonly Label lblCount = new() { AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(12, 8, 0, 0) };

    public TripsPanel()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        Font = Theme.Ui();
        cboStatus.Items.AddRange(new object[] { "All", "Scheduled", "Departed", "Cancelled" });
        cboStatus.SelectedIndex = 0;
        Theme.StyleGrid(grid);

        var filters = Theme.Bar();
        filters.Controls.Add(Theme.Lbl("Search"));
        filters.Controls.Add(txtSearch);
        filters.Controls.Add(Theme.Lbl("Status"));
        filters.Controls.Add(cboStatus);
        filters.Controls.Add(chkArchived);
        filters.Controls.Add(Theme.MakeButton("Reset", (_, _) =>
        {
            txtSearch.Clear();
            cboStatus.SelectedIndex = 0;
            chkArchived.Checked = false;
            RefreshData();
        }, false, 90));
        filters.Controls.Add(lblCount);
        txtSearch.TextChanged += (_, _) => RefreshData();  // filter live as the user types
        // Show archived and Status also apply the moment they are changed
        chkArchived.CheckedChanged += (_, _) => RefreshData();
        cboStatus.SelectedIndexChanged += (_, _) => RefreshData();

        var actions = Theme.Bar();
        actions.Controls.Add(Theme.MakeButton("Add Trip", (_, _) => AddTrip()));
        actions.Controls.Add(Theme.MakeButton("Update Trip", (_, _) => EditTrip(), false));
        actions.Controls.Add(Theme.MakeButton("Dispatch Trip", (_, _) => Dispatch(), false));
        actions.Controls.Add(Theme.MakeButton("Archive", (_, _) => SetArchived(true), false, 110));
        actions.Controls.Add(Theme.MakeButton("Restore", (_, _) => SetArchived(false), false, 110));

        Controls.Add(grid);
        Controls.Add(actions);
        Controls.Add(filters);
    }

    public void RefreshData()
    {
        Safe.Run(() =>
        {
            Session.RequireAdmin();
            var sql = new StringBuilder(@"
                SELECT t.trip_id,
                       r.origin AS `Origin`,
                       r.destination AS `Destination`,
                       t.departure AS `Departure`,
                       CONCAT(v.plate_no, ' (', v.type, ')') AS `Vehicle`,
                       t.status AS `Status`,
                       (SELECT COUNT(*) FROM seat s WHERE s.trip_id = t.trip_id AND s.status = 'Available') AS `Seats Left`
                FROM trip t
                JOIN route r ON r.route_id = t.route_id
                JOIN vehicle v ON v.vehicle_id = t.vehicle_id
                WHERE t.is_archived = @arch");
            var ps = new List<(string, object?)> { ("arch", chkArchived.Checked ? 1 : 0) };

            if (cboStatus.SelectedIndex > 0)
            {
                sql.Append(" AND t.status = @st");
                ps.Add(("st", cboStatus.Text));
            }
            if (txtSearch.Text.Trim().Length > 0)
            {
                sql.Append(" AND (r.origin LIKE @q OR r.destination LIKE @q OR v.plate_no LIKE @q)");
                ps.Add(("q", "%" + txtSearch.Text.Trim() + "%"));
            }
            sql.Append(" ORDER BY t.departure");

            using var conn = Db.Open();
            Data.ReleaseExpired(conn);
            DataTable table = Data.Table(conn, sql.ToString(), ps.ToArray());
            grid.DataSource = table;
            Theme.FinishGrid(grid, "trip_id");
            lblCount.Text = table.Rows.Count + " trip(s)";
        });
    }

    private void AddTrip() => Safe.Run(() =>
    {
        Session.RequireAdmin();
        string[] routes, vehicles;
        using (var conn = Db.Open())
        {
            routes = Data.Options(conn, "SELECT route_id, CONCAT(origin, ' to ', destination) FROM route ORDER BY origin, destination");
            vehicles = Data.Options(conn, "SELECT vehicle_id, CONCAT(plate_no, ' - ', type, ' (', capacity, ' seats)') FROM vehicle ORDER BY plate_no");
        }
        if (routes.Length == 0 || vehicles.Length == 0)
            throw new UserException("Add at least one route and one vehicle first (Routes & Vehicles tab).");

        var v = FieldDialog.Ask(this, "Add Trip", new[]
        {
            new Field("route", "Route", FieldKind.Combo, "", routes),
            new Field("vehicle", "Vehicle", FieldKind.Combo, "", vehicles),
            new Field("dep", "Departure", FieldKind.Date, DateTime.Now.AddDays(1).ToString("yyyy-MM-dd HH:mm:ss"))
        }, vals =>
            DateTime.Parse(vals["dep"], CultureInfo.InvariantCulture) <= DateTime.Now
                ? "The departure must be in the future."
                : null);
        if (v == null) return;

        int routeId = Data.IdOf(v["route"]);
        int vehicleId = Data.IdOf(v["vehicle"]);
        DateTime dep = DateTime.Parse(v["dep"], CultureInfo.InvariantCulture);

        using var db = Db.Open();
        using var tx = db.BeginTransaction();
        try
        {
            int capacity;
            using (var cap = Data.Cmd(db, tx, "SELECT capacity FROM vehicle WHERE vehicle_id = @v", ("v", vehicleId)))
                capacity = Convert.ToInt32(cap.ExecuteScalar());

            int tripId;
            using (var ins = Data.Cmd(db, tx,
                "INSERT INTO trip (route_id, vehicle_id, departure, status, is_archived) VALUES (@r, @v, @d, 'Scheduled', 0)",
                ("r", routeId), ("v", vehicleId), ("d", dep)))
            {
                ins.ExecuteNonQuery();
                tripId = (int)ins.LastInsertedId;
            }
            Data.CreateSeats(db, tx, tripId, capacity);
            tx.Commit();
            Audit.Log("Added trip " + tripId);
        }
        catch
        {
            tx.Rollback();
            throw;
        }
        Msg.Info("Trip added. Seats were created automatically.");
        RefreshData();
    });

    private void EditTrip() => Safe.Run(() =>
    {
        Session.RequireAdmin();
        int? id = Theme.GridId(grid, "trip_id");
        if (id == null) { Msg.Info("Please select a trip first."); return; }
        if (chkArchived.Checked) throw new UserException("Restore the trip before updating it.");

        DateTime dep = DateTime.Now;
        string status = "Scheduled";
        using var conn = Db.Open();
        using (var c = Data.Cmd(conn, null, "SELECT departure, status FROM trip WHERE trip_id = @t", ("t", id)))
        using (var rd = c.ExecuteReader())
        {
            if (!rd.Read()) throw new UserException("Trip not found.");
            dep = rd.GetDateTime(0);
            status = rd.GetString(1);
        }

        var v = FieldDialog.Ask(this, "Update Trip", new[]
        {
            new Field("dep", "Departure", FieldKind.Date, dep.ToString("yyyy-MM-dd HH:mm:ss")),
            new Field("status", "Status", FieldKind.Combo, status, new[] { "Scheduled", "Departed", "Cancelled" })
        });
        if (v == null) return;

        DateTime newDep = DateTime.Parse(v["dep"], CultureInfo.InvariantCulture);
        string newStatus = v["status"];
        bool cancelling = newStatus == "Cancelled" && status != "Cancelled";
        if (cancelling && !Msg.Confirm("Cancelling this trip also cancels every reservation on it and refunds paid tickets. Continue?"))
            return;

        using var tx = conn.BeginTransaction();
        try
        {
            using (var up = Data.Cmd(conn, tx,
                "UPDATE trip SET departure = @d, status = @s WHERE trip_id = @t",
                ("d", newDep), ("s", newStatus), ("t", id)))
                up.ExecuteNonQuery();

            if (cancelling)
            {
                foreach (string sql in new[]
                {
                    @"UPDATE gw_wallet w SET w.balance = w.balance + COALESCE((SELECT SUM(t.amount) FROM gw_transaction t
                        JOIN reservation r1 ON r1.reservation_id = t.reservation_id
                        WHERE t.wallet_id = w.wallet_id AND r1.trip_id = @t AND t.status = 'Succeeded'), 0)
                      WHERE w.wallet_id IN (SELECT t2.wallet_id FROM gw_transaction t2
                        JOIN reservation r2 ON r2.reservation_id = t2.reservation_id
                        WHERE r2.trip_id = @t AND t2.status = 'Succeeded')",
                    @"UPDATE gw_transaction t3 JOIN reservation r3 ON r3.reservation_id = t3.reservation_id
                      SET t3.status = 'Refunded' WHERE r3.trip_id = @t AND t3.status = 'Succeeded'",
                    @"UPDATE payment p JOIN reservation rv ON rv.reservation_id = p.reservation_id
                      SET p.status = 'Refunded' WHERE rv.trip_id = @t AND rv.status = 'Paid' AND p.status = 'Approved'",
                    "UPDATE reservation SET status = 'Cancelled' WHERE trip_id = @t AND status IN ('Pending','Paid')"
                })
                {
                    using var c2 = Data.Cmd(conn, tx, sql, ("t", id));
                    c2.ExecuteNonQuery();
                }
            }
            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }
        Audit.Log("Updated trip " + id + " (status " + newStatus + ")");
        RefreshData();
    });

    private void Dispatch() => Safe.Run(() =>
    {
        Session.RequireAdmin();
        int? id = Theme.GridId(grid, "trip_id");
        if (id == null) { Msg.Info("Please select a trip first."); return; }
        if (!Msg.Confirm("Dispatch this trip? It will be marked Departed and closed for booking.")) return;

        using var conn = Db.Open();
        using var up = Data.Cmd(conn, null,
            "UPDATE trip SET status = 'Departed' WHERE trip_id = @t AND status = 'Scheduled' AND is_archived = 0", ("t", id));
        if (up.ExecuteNonQuery() == 0)
            throw new UserException("Only scheduled trips can be dispatched.");
        Audit.Log("Dispatched trip " + id);
        RefreshData();
    });

    private void SetArchived(bool archive) => Safe.Run(() =>
    {
        Session.RequireAdmin();
        int? id = Theme.GridId(grid, "trip_id");
        if (id == null) { Msg.Info("Please select a trip first."); return; }
        if (archive && !Msg.Confirm("Archive this trip? It is hidden from active lists but kept in the database."))
            return;

        using var conn = Db.Open();
        if (archive)
        {
            using var chk = Data.Cmd(conn, null,
                @"SELECT COUNT(*) FROM reservation rv JOIN trip t ON t.trip_id = rv.trip_id
                  WHERE rv.trip_id = @t AND t.status = 'Scheduled' AND rv.status IN ('Pending','Paid')", ("t", id));
            if (Convert.ToInt32(chk.ExecuteScalar()) > 0)
                throw new UserException("This trip still has active reservations. Dispatch or cancel the trip first.");
        }
        using var up = Data.Cmd(conn, null,
            "UPDATE trip SET is_archived = @a WHERE trip_id = @t", ("a", archive ? 1 : 0), ("t", id));
        up.ExecuteNonQuery();
        Audit.Log((archive ? "Archived" : "Restored") + " trip " + id);
        RefreshData();
    });
}