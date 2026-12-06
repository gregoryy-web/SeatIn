using System;
using System.Globalization;

namespace SeatIn.Reports
{
    /// <summary>What the main app asks for: which report, and its filters.</summary>
    public class ReportRequest
    {
        public string Kind = "";          // manifest | sales | passengers
        public int TripId;
        public DateTime From = DateTime.Today;
        public DateTime To = DateTime.Today;
        public string PreparedBy = "";

        public string Title
        {
            get
            {
                switch (Kind)
                {
                    case "manifest": return "Trip Manifest";
                    case "sales": return "Sales Report";
                    default: return "Passenger List";
                }
            }
        }

        public string RptFile
        {
            get
            {
                switch (Kind)
                {
                    case "manifest": return "TripManifest.rpt";
                    case "sales": return "SalesReport.rpt";
                    default: return "PassengerList.rpt";
                }
            }
        }

        public string Period
        {
            get { return From.ToString("MMM dd, yyyy", CultureInfo.InvariantCulture) + " to " + To.ToString("MMM dd, yyyy", CultureInfo.InvariantCulture); }
        }

        public static ReportRequest Parse(string[] args)
        {
            if (args == null || args.Length == 0) return null;
            string kind = args[0].Trim().ToLowerInvariant();
            if (kind != "manifest" && kind != "sales" && kind != "passengers") return null;

            var r = new ReportRequest { Kind = kind };
            for (int i = 1; i < args.Length; i++)
            {
                int eq = args[i].IndexOf('=');
                if (eq < 1) continue;
                string key = args[i].Substring(0, eq).Trim().ToLowerInvariant();
                string val = args[i].Substring(eq + 1).Trim();
                switch (key)
                {
                    case "trip": int.TryParse(val, out r.TripId); break;
                    case "from": DateTime.TryParseExact(val, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out r.From); break;
                    case "to": DateTime.TryParseExact(val, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out r.To); break;
                    case "user": r.PreparedBy = val; break;
                }
            }
            if (kind == "manifest" && r.TripId <= 0) return null;
            return r;
        }
    }
}
