using System;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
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
        private static readonly Color Red = Color.FromArgb(214, 40, 44);
        private static readonly Color Orange = Color.FromArgb(242, 140, 22);
        private static readonly Color Ink = Color.FromArgb(33, 37, 52);
        private static readonly Color Muted = Color.FromArgb(108, 114, 128);

        private readonly ReportRequest request;
        private readonly CrystalReportViewer viewer = new CrystalReportViewer();
        private readonly Panel bar = new Panel();
        private readonly Label lblTitle = new Label();
        private readonly Label lblInfo = new Label();
        private readonly FlowLayoutPanel buttons = new FlowLayoutPanel();
        private readonly Panel farePanel = new Panel();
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
            bar.Height = 82;
            bar.BackColor = Navy;
            // the same red to orange line as the SeatIn landing page
            bar.Paint += delegate(object s, PaintEventArgs e)
            {
                if (bar.Width <= 0) return;
                Rectangle r = new Rectangle(0, bar.Height - 4, bar.Width, 4);
                using (var br = new LinearGradientBrush(r, Red, Orange, LinearGradientMode.Horizontal))
                    e.Graphics.FillRectangle(br, r);
            };

            lblTitle.Text = "SeatIn  |  " + request.Title;
            lblTitle.ForeColor = Color.White;
            lblTitle.Font = new Font("Segoe UI", 15f, FontStyle.Bold);
            lblTitle.AutoSize = true;
            lblTitle.Location = new Point(18, 10);

            lblInfo.Text = "Loading...";
            lblInfo.ForeColor = Color.FromArgb(226, 229, 242);
            lblInfo.Font = new Font("Segoe UI", 9.5f);
            lblInfo.AutoSize = true;
            lblInfo.Location = new Point(20, 48);

            buttons.Dock = DockStyle.Right;
            buttons.AutoSize = true;
            buttons.WrapContents = false;
            buttons.Padding = new Padding(0, 20, 16, 0);
            buttons.Controls.Add(MakeButton("Download PDF", true, delegate { Export(ExportFormatType.PortableDocFormat, ".pdf", "PDF file (*.pdf)|*.pdf"); }));
            buttons.Controls.Add(MakeButton("Download Excel", true, delegate { Export(ExportFormatType.ExcelWorkbook, ".xls", "Excel file (*.xls)|*.xls"); }));
            buttons.Controls.Add(MakeButton("Download Word", true, delegate { Export(ExportFormatType.WordForWindows, ".doc", "Word file (*.doc)|*.doc"); }));
            buttons.Controls.Add(MakeButton("Print", false, delegate { viewer.PrintReport(); }));

            farePanel.Dock = DockStyle.Bottom;
            farePanel.Height = 128;
            farePanel.BackColor = Color.FromArgb(247, 245, 242);
            farePanel.Visible = false;
            farePanel.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var pen = new Pen(Color.FromArgb(229, 224, 218)))
                    e.Graphics.DrawLine(pen, 0, 0, farePanel.Width, 0);
            };

            bar.Controls.Add(lblTitle);
            bar.Controls.Add(lblInfo);
            bar.Controls.Add(buttons);

            // The first control added docks last (Fill), the bar docks first (Top).
            Controls.Add(viewer);
            Controls.Add(farePanel);
            Controls.Add(bar);

            Shown += delegate { LoadReport(); };
            FormClosed += delegate
            {
                try { if (report != null) { report.Close(); report.Dispose(); } } catch (Exception) { }
            };
        }

        private static Button MakeButton(string text, bool filled, EventHandler onClick)
        {
            var b = new Button();
            b.Text = text;
            b.AutoSize = true;
            b.Height = 34;
            b.Margin = new Padding(0, 0, 8, 0);
            b.Padding = new Padding(10, 0, 10, 0);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = filled ? Red : Color.White;
            b.FlatAppearance.MouseOverBackColor = filled ? Color.FromArgb(168, 28, 34) : Color.FromArgb(253, 240, 236);
            b.UseVisualStyleBackColor = false;
            b.BackColor = filled ? Red : Color.White;
            b.ForeColor = filled ? Color.White : Navy;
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
                BuildFarePanel(table);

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

        /// <summary>
        /// The computation under the report: gross fare, 20% discount (Student / Senior / PWD),
        /// VATable sales, 12% VAT and the total. Worked out from every row of the report.
        /// </summary>
        private void BuildFarePanel(DataTable t)
        {
            string amountCol = t.Columns.Contains("Fare") ? "Fare" : t.Columns.Contains("Amount") ? "Amount" : null;
            if (amountCol == null) return;

            var totals = new FareTotals();
            foreach (DataRow r in t.Rows)
            {
                if (r[amountCol] == DBNull.Value) continue;
                string type = FareMath.Normalize(t.Columns.Contains("FareType") && r["FareType"] != DBNull.Value
                    ? Convert.ToString(r["FareType"]) : "Regular");
                totals.Add(FareMath.Compute(Convert.ToDecimal(r[amountCol]), type), type);
            }

            farePanel.Controls.Clear();

            var cards = new TableLayoutPanel();
            cards.Dock = DockStyle.Top;
            cards.Height = 78;
            cards.Padding = new Padding(16, 12, 16, 0);
            cards.ColumnCount = 6;
            for (int i = 0; i < 6; i++) cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 6f));
            cards.RowCount = 1;
            cards.Controls.Add(Card("GROSS FARE", Money(totals.Gross), false), 0, 0);
            cards.Controls.Add(Card("LESS 20% DISCOUNT", "-" + Money(totals.Discount), false), 1, 0);
            cards.Controls.Add(Card("VATABLE SALES", Money(totals.Vatable), false), 2, 0);
            cards.Controls.Add(Card("VAT-EXEMPT (SENIOR/PWD)", Money(totals.VatExempt), false), 3, 0);
            cards.Controls.Add(Card("VAT 12% (INCLUDED)", Money(totals.Vat), false), 4, 0);
            cards.Controls.Add(Card(request.Kind == "sales" ? "TOTAL SALES" : "TOTAL FARE", Money(totals.Total), true), 5, 0);

            var types = new Label();
            types.Dock = DockStyle.Fill;
            types.ForeColor = Muted;
            types.Font = new Font("Segoe UI", 9f);
            types.Padding = new Padding(18, 8, 0, 0);
            var parts = new System.Collections.Generic.List<string>();
            foreach (var kv in totals.CountByType)
            {
                decimal d = totals.DiscountByType[kv.Key];
                parts.Add(kv.Key + ": " + kv.Value + (d > 0m ? " (discount " + Money(d) + ")" : ""));
            }
            types.Text = "Fare types   |   " + string.Join("     ", parts.ToArray()) +
                         "      |      Student, Senior Citizen and PWD fares get 20% off. Senior Citizen and PWD fares are VAT-exempt.";

            farePanel.Controls.Add(types);
            farePanel.Controls.Add(cards);
            farePanel.Visible = true;
        }

        private static string Money(decimal v)
        {
            return "PHP " + v.ToString("N2");
        }

        private static Control Card(string caption, string value, bool highlight)
        {
            var p = new Panel();
            p.Dock = DockStyle.Fill;
            p.Margin = new Padding(0, 0, 10, 0);
            p.BackColor = highlight ? Red : Color.White;
            p.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var pen = new Pen(highlight ? Red : Color.FromArgb(229, 224, 218)))
                    e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
                if (!highlight)
                    using (var br = new SolidBrush(Orange))
                        e.Graphics.FillRectangle(br, 0, 0, 4, p.Height);
            };

            var lblCap = new Label();
            lblCap.Text = caption;
            lblCap.AutoSize = true;
            lblCap.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
            lblCap.ForeColor = highlight ? Color.FromArgb(255, 226, 220) : Muted;
            lblCap.BackColor = Color.Transparent;
            lblCap.Location = new Point(14, 9);

            var lblVal = new Label();
            lblVal.Text = value;
            lblVal.AutoSize = true;
            lblVal.Font = new Font("Segoe UI", 14f, FontStyle.Bold);
            lblVal.ForeColor = highlight ? Color.White : Navy;
            lblVal.BackColor = Color.Transparent;
            lblVal.Location = new Point(13, 30);

            p.Controls.Add(lblCap);
            p.Controls.Add(lblVal);
            return p;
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
