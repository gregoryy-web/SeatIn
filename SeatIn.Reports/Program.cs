using System;
using System.Windows.Forms;

namespace SeatIn.Reports
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            ReportRequest request = ReportRequest.Parse(args);
            if (request == null)
            {
                MessageBox.Show(
                    "This program is started by SeatIn.\n\nUsage: SeatIn.Reports.exe <manifest|sales|passengers> [trip=ID] [from=yyyy-MM-dd] [to=yyyy-MM-dd] [user=NAME]",
                    "SeatIn Reports", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 1;
            }

            Application.Run(new ViewerForm(request));
            return 0;
        }
    }
}
