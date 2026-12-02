namespace SeatIn;

/// <summary>Admin console: one sidebar entry per back-office function.</summary>
public class AdminForm : ShellForm
{
    public AdminForm() : base("Admin Console")
    {
        Session.RequireAdmin();
        AddPage("Dashboard", "Today at the terminal.", () => new DashboardPanel());
        AddPage("Trips", "Add, update, dispatch and archive trips.", () => new TripsPanel());
        AddPage("Bookings", "Online and walk-in bookings, counter ticketing.", () => new ReservationsPanel());
        AddPage("Routes and Vehicles", "Maintain routes, fares and the vehicle list.", () => new MasterPanel());
        AddPage("Payments", "SeatInPay transactions and demo wallets.", () => new GatewayPanel());
        AddPage("Reports", "Manifests, sales and passenger lists. Preview, print or save as PDF.", () => new ReportsPanel());
        AddPage("Backup and Restore", "Protect your data or recover it from a backup file.", () => new BackupPanel());
        AddPage("Audit Log", "Who did what, and when.", () => new AuditPanel());
    }
}
