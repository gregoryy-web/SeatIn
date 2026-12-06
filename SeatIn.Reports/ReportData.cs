using System;
using System.Data;
using System.IO;
using MySqlConnector;

namespace SeatIn.Reports
{
    /// <summary>
    /// Reads the data for each report with parameterized queries and returns a DataSet that has exactly
    /// the layout of the matching .xsd in Reports\Schemas (the same file the .rpt was designed from).
    /// </summary>
    public static class ReportData
    {
        // Keep in sync with Db.cs in the main SeatIn project.
        private const string ConnectionString =
            "Server=localhost;Port=3306;User ID=root;Password=;Database=seatin;";

        private const string SeatSql =
            "CONCAT(((s.seat_no - 1) DIV 4) + 1, ELT(((s.seat_no - 1) MOD 4) + 1, 'A', 'B', 'C', 'D'))";

        public static DataSet Build(ReportRequest req)
        {
            string schema = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Reports", "Schemas",
                req.Kind == "manifest" ? "Manifest.xsd" : req.Kind == "sales" ? "Sales.xsd" : "Passengers.xsd");
            if (!File.Exists(schema)) throw new FileNotFoundException("Report schema not found: " + schema);

            var ds = new DataSet();
            ds.ReadXmlSchema(schema);
            DataTable table = ds.Tables[0];

            using (var conn = new MySqlConnection(ConnectionString))
            {
                conn.Open();
                using (MySqlCommand cmd = Command(conn, req))
                using (MySqlDataReader rd = cmd.ExecuteReader())
                {
                    while (rd.Read())
                    {
                        DataRow row = table.NewRow();
                        for (int i = 0; i < rd.FieldCount; i++)
                        {
                            string name = rd.GetName(i);
                            if (!table.Columns.Contains(name)) continue;
                            row[name] = rd.IsDBNull(i)
                                ? (object)DBNull.Value
                                : Convert.ChangeType(rd.GetValue(i), table.Columns[name].DataType);
                        }
                        if (table.Columns.Contains("PreparedBy")) row["PreparedBy"] = req.PreparedBy;
                        if (table.Columns.Contains("Period")) row["Period"] = req.Period;
                        AddFareParts(row, table);
                        table.Rows.Add(row);
                    }
                }
            }
            return ds;
        }

        /// <summary>
        /// Fills GrossFare, DiscountPct, Discount, VatableSales, VatExemptSales and Vat from the amount that was paid
        /// (Fare on the manifest and passenger list, Amount on the sales report).
        /// </summary>
        private static void AddFareParts(DataRow row, DataTable table)
        {
            string amountCol = table.Columns.Contains("Fare") ? "Fare" : table.Columns.Contains("Amount") ? "Amount" : null;
            if (amountCol == null || row[amountCol] == DBNull.Value) return;

            string type = table.Columns.Contains("FareType") && row["FareType"] != DBNull.Value
                ? Convert.ToString(row["FareType"]) : "Regular";
            FareParts p = FareMath.Compute(Convert.ToDecimal(row[amountCol]), type);

            if (table.Columns.Contains("GrossFare")) row["GrossFare"] = p.Gross;
            if (table.Columns.Contains("DiscountPct")) row["DiscountPct"] = p.DiscountRate * 100m;
            if (table.Columns.Contains("Discount")) row["Discount"] = p.Discount;
            if (table.Columns.Contains("VatableSales")) row["VatableSales"] = p.Vatable;
            if (table.Columns.Contains("VatExemptSales")) row["VatExemptSales"] = p.VatExempt;
            if (table.Columns.Contains("Vat")) row["Vat"] = p.Vat;
        }

        private static MySqlCommand Command(MySqlConnection conn, ReportRequest req)
        {
            MySqlCommand cmd;
            switch (req.Kind)
            {
                case "manifest":
                    cmd = new MySqlCommand(@"
                        SELECT t.trip_id AS TripId,
                               CONCAT(r.origin, ' to ', r.destination) AS Route,
                               t.departure AS Departure,
                               CONCAT(v.type, ' ', v.plate_no) AS Vehicle,
                               " + SeatSql + @" AS Seat,
                               p.full_name AS Passenger,
                               p.contact_no AS Contact,
                               p.discount_type AS FareType,
                               tk.ticket_no AS TicketNo,
                               rv.total_fare AS Fare
                        FROM reservation rv
                        JOIN seat s ON s.reservation_id = rv.reservation_id
                        JOIN passenger p ON p.passenger_id = rv.passenger_id
                        JOIN payment py ON py.reservation_id = rv.reservation_id AND py.status = 'Approved'
                        JOIN ticket tk ON tk.payment_id = py.payment_id
                        JOIN trip t ON t.trip_id = rv.trip_id
                        JOIN route r ON r.route_id = t.route_id
                        JOIN vehicle v ON v.vehicle_id = t.vehicle_id
                        WHERE rv.trip_id = @t AND rv.status = 'Paid'
                        ORDER BY CAST(s.seat_no AS UNSIGNED)", conn);
                    cmd.Parameters.AddWithValue("t", req.TripId);
                    break;

                case "sales":
                    cmd = new MySqlCommand(@"
                        SELECT py.paid_at AS PaidAt,
                               tk.ticket_no AS TicketNo,
                               rv.reference_no AS Reference,
                               p.full_name AS Passenger,
                               p.discount_type AS FareType,
                               CONCAT(r.origin, ' to ', r.destination) AS Route,
                               rv.booking_type AS BookingType,
                               py.method AS Method,
                               py.amount AS Amount
                        FROM payment py
                        JOIN reservation rv ON rv.reservation_id = py.reservation_id
                        JOIN passenger p ON p.passenger_id = rv.passenger_id
                        JOIN trip t ON t.trip_id = rv.trip_id
                        JOIN route r ON r.route_id = t.route_id
                        LEFT JOIN ticket tk ON tk.payment_id = py.payment_id
                        WHERE py.status = 'Approved' AND py.paid_at >= @f AND py.paid_at < @t
                        ORDER BY py.paid_at", conn);
                    cmd.Parameters.AddWithValue("f", req.From.Date);
                    cmd.Parameters.AddWithValue("t", req.To.Date.AddDays(1));
                    break;

                default:
                    cmd = new MySqlCommand(@"
                        SELECT CONCAT(r.origin, ' to ', r.destination) AS Route,
                               t.departure AS Departure,
                               " + SeatSql + @" AS Seat,
                               p.full_name AS Passenger,
                               p.contact_no AS Contact,
                               p.discount_type AS FareType,
                               rv.booking_type AS BookingType,
                               rv.total_fare AS Fare
                        FROM reservation rv
                        JOIN passenger p ON p.passenger_id = rv.passenger_id
                        JOIN trip t ON t.trip_id = rv.trip_id
                        JOIN route r ON r.route_id = t.route_id
                        LEFT JOIN seat s ON s.reservation_id = rv.reservation_id
                        WHERE rv.status = 'Paid' AND t.departure >= @f AND t.departure < @t
                        ORDER BY t.departure, p.full_name", conn);
                    cmd.Parameters.AddWithValue("f", req.From.Date);
                    cmd.Parameters.AddWithValue("t", req.To.Date.AddDays(1));
                    break;
            }
            return cmd;
        }
    }
}
