using System.Diagnostics;

namespace SeatIn;

/// <summary>
/// Opens a Crystal Report in the separate SeatIn.Reports viewer (Crystal Reports needs classic .NET Framework).
/// Returns false when the viewer is not built yet, so the caller can fall back to the built-in preview.
/// </summary>
public static class CrystalLauncher
{
    public static string ExePath =>
        Path.Combine(AppContext.BaseDirectory, "CrystalReports", "SeatIn.Reports.exe");

    public static bool Open(string kind, int tripId, DateTime from, DateTime to, string user)
    {
        if (!File.Exists(ExePath)) return false;

        // Only use Crystal when that report's design (.rpt) exists; otherwise the built-in preview is used.
        string rpt = kind == "manifest" ? "TripManifest.rpt" : kind == "sales" ? "SalesReport.rpt" : "PassengerList.rpt";
        if (!File.Exists(Path.Combine(Path.GetDirectoryName(ExePath)!, "Reports", rpt))) return false;

        var psi = new ProcessStartInfo(ExePath)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(ExePath)!
        };
        psi.ArgumentList.Add(kind);
        if (kind == "manifest") psi.ArgumentList.Add("trip=" + tripId);
        psi.ArgumentList.Add("from=" + from.ToString("yyyy-MM-dd"));
        psi.ArgumentList.Add("to=" + to.ToString("yyyy-MM-dd"));
        psi.ArgumentList.Add("user=" + user);
        Process.Start(psi);
        return true;
    }
}
