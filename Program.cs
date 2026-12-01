namespace SeatIn;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();

        // Creates the database, tables and starter data on first run.
        string? problem = DbSetup.Initialize();
        if (problem != null)
            MessageBox.Show(problem, "SeatIn", MessageBoxButtons.OK, MessageBoxIcon.Warning);

        Application.Run(new LandingForm());
    }
}
