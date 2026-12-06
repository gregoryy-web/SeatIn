using System;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using CrystalDecisions.CrystalReports.Engine;
using CrystalDecisions.Shared;
using CrystalDecisions.Windows.Forms;

namespace SeatIn.Reports
{
    /// <summary>
    /// Shows a Crystal Report in a branded window with a summary line and
    /// Download buttons (PDF, Excel, Word) plus Print.
    /// </summary>
    public class ViewerForm : Form
    {
        private static readonly Color Navy = Color.FromArgb(22, 34, 84);
        private static readonly Color Blue = Color.FromArgb(37, 99, 235);

        private readonly ReportRequest request;
        private readonly CrystalReportViewer viewer = new CrystalReportViewer();
        private readonly Panel bar = new Panel();
        private readonly Label lblTitle = new Label();
        private readonly Label lblInfo = new Label();
        private readonly FlowLayoutPanel buttons = new FlowLayoutPanel();
        private ReportDocument report;

        public ViewerForm(ReportRequest request)
        {
            this.request = request;
            Text = "SeatIn - " + request.Title;
            WindowState = FormWindowState.Maximized;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);

            // Crystal's own toolbar keeps navigation, zoom and search; export and print are ours.
            viewer.Dock = DockStyle.Fill;
            viewer.ToolPanelView = ToolPanelViewType.None;
            viewer.ShowExportButton = false;
            viewer.ShowPrintButton = false;
            viewer.ShowRefreshButton = false;
            viewer.ShowCopyButton = false;
            viewer.ShowCloseButton = false;
            viewer.ShowGroupTreeButton = false;
            viewer.ShowLogo = false;

            bar.Dock = DockStyle.Top;
            bar.Height = 78;
            bar.BackColor = Navy;

            lblTitle.Text = "SeatIn  |  " + request.Title;
            lblTitle.ForeColor = Color.White;
            lblTitle.Font = new Font("Segoe UI", 15f, FontStyle.Bold);
            lblTitle.AutoSize = true;
            lblTitle.Location = new Point(18, 10);

            lblInfo.Text = "Loading...";
            lblInfo.ForeColor = Color.FromArgb(203, 213, 225);
            lblInfo.Font = new Font("Segoe UI", 9.5f);
            lblInfo.AutoSize = true;
            lblInfo.Location = new Point(20, 46);

            buttons.Dock = DockStyle.Right;
            buttons.AutoSize = true;
            buttons.WrapContents = false;
            buttons.Padding = new Padding(0, 20, 16, 0);
            buttons.Controls.Add(MakeButton("Download PDF", delegate { Export(ExportFormatType.PortableDocFormat, ".pdf", "PDF file (*.pdf)|*.pdf"); }));
            buttons.Controls.Add(MakeButton("Download Excel", delegate { Export(ExportFormatType.ExcelWorkbook, ".xls", "Excel file (*.xls)|*.xls"); }));
            buttons.Controls.Add(MakeButton("Download Word", delegate { Export(ExportFormatType.WordForWindows, ".doc", "Word file (*.doc)|*.doc"); }));
            buttons.Controls.Add(MakeButton("Print", delegate { viewer.PrintReport(); }));

            bar.Controls.Add(lblTitle);
            bar.Controls.Add(lblInfo);
            bar.Controls.Add(buttons);

            // The first control added docks last (Fill), the bar docks first (Top).
            Controls.Add(viewer);
            Controls.Add(bar);

            Shown += delegate { LoadReport(); };
            FormClosed += delegate
            {
                try { if (report != null) { report.Close(); report.Dispose(); } } catch (Exception) { }
            };
        }

        private static Button MakeButton(string text, EventHandler onClick)
        {
            var b = new Button();
            b.Text = text;
            b.AutoSize = true;
            b.Height = 34;
            b.Padding = new Padding(10, 0, 10, 0);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = Blue;
            b.ForeColor = Color.White;
            b.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            b.Cursor = Cursors.Hand;
            b.Click += onClick;
            return b;
        }

        private void LoadReport()
        {
            try
            {
                string rpt = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Reports", request.RptFile);
                if (!File.Exists(rpt))
                {
                    MessageBox.Show("The report design \"" + request.RptFile + "\" was not found in the Reports folder.",
                                    "SeatIn Reports", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    Close();
                    return;
                }

                DataSet data = ReportData.Build(request);
                DataTable table = data.Tables[0];
                if (table.Rows.Count == 0)
                {
                    MessageBox.Show("There are no records for this report.", "SeatIn Reports",
                                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                    Close();
                    return;
                }

                lblInfo.Text = BuildSummary(table);

                report = new ReportDocument();
                report.Load(rpt);
                report.SetDataSource(data);
                ReportStyler.Apply(report);
                viewer.ReportSource = report;
                viewer.Zoom(1);
            }
            catch (Exception ex)
            {
                MessageBox.Show("The report could not be shown.\n\n" + ex.Message, "SeatIn Reports",
                                MessageBoxButtons.OK, MessageBoxIcon.Error);
                Close();
            }
        }

        /// <summary>One line above the report: the trip or period, the row count and the money total.</summary>
        private string BuildSummary(DataTable t)
        {
            DataRow first = t.Rows[0];
            string head;
            if (request.Kind == "manifest")
                head = Convert.ToString(first["Route"]) + "   |   " +
                       Convert.ToDateTime(first["Departure"]).ToString("MMM dd, yyyy  hh:mm tt") + "   |   " +
                       Convert.ToString(first["Vehicle"]);
            else
                head = request.Period;

            string text = head + "   |   " + t.Rows.Count + (request.Kind == "sales" ? " payment(s)" : " passenger(s)");

            string col = t.Columns.Contains("Fare") ? "Fare" : t.Columns.Contains("Amount") ? "Amount" : null;
            if (col != null)
            {
                object sum = t.Compute("SUM(" + col + ")", "");
                if (sum != null && sum != DBNull.Value)
                    text += "   |   Total PHP " + Convert.ToDecimal(sum).ToString("N2");
            }
            return text;
        }

        private void Export(ExportFormatType format, string extension, string filter)
        {
            if (report == null) return;
            try
            {
                using (var dlg = new SaveFileDialog())
                {
                    dlg.Title = "Download " + request.Title;
                    dlg.Filter = filter;
                    dlg.DefaultExt = extension.TrimStart('.');
                    dlg.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                    dlg.FileName = request.Title.Replace(" ", "") + "_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + extension;
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;

                    report.ExportToDisk(format, dlg.FileName);

                    MessageBox.Show("Saved:\n" + dlg.FileName, "SeatIn Reports",
                                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                    Process.Start("explorer.exe", "/select,\"" + dlg.FileName + "\"");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("The file could not be saved.\n\n" + ex.Message, "SeatIn Reports",
                                MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
