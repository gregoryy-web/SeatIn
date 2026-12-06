using System.Data;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;

namespace SeatIn;

/// <summary>
/// A printable, paginated report: red header band, title, details, a formatted table with
/// totals and page numbers. Used for Print Preview and Print / Save as PDF.
/// </summary>
public class ReportDocument : PrintDocument
{
    public string Title { get; set; } = "";
    public List<string> HeaderLines { get; } = new();
    public List<string> FooterLines { get; } = new();
    public DataTable Table { get; set; } = new();

    /// <summary>Boxed computation printed under the table (label, value). The last line is the grand total.</summary>
    public List<(string Label, string Value)> Summary { get; } = new();
    public string SummaryTitle { get; set; } = "Fare Computation";

    private int nextRow;
    private int pageNo;
    private float[]? colWidths;

    private static readonly Font FBand = new("Segoe UI", 18, FontStyle.Bold);
    private static readonly Font FTag = new("Segoe UI", 9, FontStyle.Bold);
    private static readonly Font FTitle = new("Segoe UI", 18, FontStyle.Bold);
    private static readonly Font FBody = new("Segoe UI", 9.5f);
    private static readonly Font FBold = new("Segoe UI", 9.5f, FontStyle.Bold);
    private static readonly Font FSmall = new("Segoe UI", 8);

    public ReportDocument(bool landscape)
    {
        DocumentName = "SeatIn Report";
        try
        {
            DefaultPageSettings.Landscape = landscape;
            DefaultPageSettings.Margins = new Margins(50, 50, 50, 50);
        }
        catch (Exception)
        {
            // No printer installed: the defaults are used.
        }
    }

    protected override void OnBeginPrint(PrintEventArgs e)
    {
        base.OnBeginPrint(e);
        nextRow = 0;
        pageNo = 0;
        colWidths = null;
    }

    private static string Fmt(object? v) => v switch
    {
        null => "",
        DBNull => "",
        DateTime d => d.ToString("MMM dd, yyyy hh:mm tt"),
        decimal m => m.ToString("N2"),
        _ => v.ToString() ?? ""
    };

    protected override void OnPrintPage(PrintPageEventArgs e)
    {
        base.OnPrintPage(e);
        Graphics g = e.Graphics!;
        Rectangle m = e.MarginBounds;
        pageNo++;
        float y = m.Top;

        // Navy header band with the red to orange line (same look as the landing page)
        using (var band = new SolidBrush(Theme.Navy))
            g.FillRectangle(band, m.Left, y, m.Width, 46);
        var accent = new Rectangle(m.Left, (int)y + 46, m.Width, 4);
        using (var gb = new LinearGradientBrush(accent, Theme.Red, Theme.Orange, LinearGradientMode.Horizontal))
            g.FillRectangle(gb, accent);
        g.DrawString("SeatIn", FBand, Brushes.White, m.Left + 12, y + 5);
        float brandW = g.MeasureString("SeatIn", FBand).Width;
        using (var orange = new SolidBrush(Theme.Orange))
            g.DrawString("Inter-City Bus and Van Terminal", FTag, orange, m.Left + 16 + brandW, y + 17);
        using (var sfNow = new StringFormat { Alignment = StringAlignment.Far })
        using (var soft = new SolidBrush(Theme.OnDarkMuted))
            g.DrawString(DateTime.Now.ToString("MMM dd, yyyy"), FTag, soft, new RectangleF(m.Left, y + 16, m.Width - 12, 20), sfNow);
        y += 66;

        using var textBrush = new SolidBrush(Theme.Text);
        using var mutedBrush = new SolidBrush(Theme.Muted);

        if (pageNo == 1)
        {
            using (var navyBrush = new SolidBrush(Theme.Navy))
                g.DrawString(Title, FTitle, navyBrush, m.Left, y);
            y += FTitle.GetHeight(g) + 4;
            foreach (string line in HeaderLines)
            {
                g.DrawString(line, FBody, textBrush, m.Left, y);
                y += FBody.GetHeight(g) + 2;
            }
            y += 10;
        }
        else
        {
            g.DrawString(Title + " (continued)", FBold, textBrush, m.Left, y);
            y += FBold.GetHeight(g) + 10;
        }

        int cols = Table.Columns.Count;
        if (cols > 0)
        {
            if (colWidths == null)
            {
                var w = new float[cols];
                for (int c = 0; c < cols; c++)
                {
                    w[c] = g.MeasureString(Table.Columns[c].ColumnName, FBold).Width + 16;
                    int limit = Math.Min(Table.Rows.Count, 200);
                    for (int r = 0; r < limit; r++)
                        w[c] = Math.Max(w[c], g.MeasureString(Fmt(Table.Rows[r][c]), FBody).Width + 16);
                }
                float total = w.Sum();
                float scale = total > 0 ? m.Width / total : 1f;
                for (int c = 0; c < cols; c++) w[c] *= scale;
                colWidths = w;
            }

            float rowH = FBody.GetHeight(g) + 10;
            float sumLineH = FBody.GetHeight(g) + 9;
            float summaryH = Summary.Count > 0 ? (Summary.Count + 1) * sumLineH + 6 : 0;
            float footerReserve = Math.Max(FooterLines.Count * (FBody.GetHeight(g) + 4), summaryH) + 24;
            float bottomLimit = m.Bottom - 28 - footerReserve;

            using var sfLeft = new StringFormat
            {
                Trimming = StringTrimming.EllipsisCharacter,
                FormatFlags = StringFormatFlags.NoWrap,
                LineAlignment = StringAlignment.Center,
                Alignment = StringAlignment.Near
            };
            using var sfRight = new StringFormat(sfLeft) { Alignment = StringAlignment.Far };

            // Table header row
            using (var head = new SolidBrush(Theme.Navy))
                g.FillRectangle(head, m.Left, y, m.Width, rowH);
            float x = m.Left;
            for (int c = 0; c < cols; c++)
            {
                var sf = Table.Columns[c].DataType == typeof(decimal) ? sfRight : sfLeft;
                g.DrawString(Table.Columns[c].ColumnName, FBold, Brushes.White,
                    new RectangleF(x + 6, y, colWidths[c] - 12, rowH), sf);
                x += colWidths[c];
            }
            y += rowH;

            using var tint = new SolidBrush(Color.FromArgb(251, 248, 245));
            using var linePen = new Pen(Color.FromArgb(228, 222, 215));
            bool drewAny = false;

            while (nextRow < Table.Rows.Count && (!drewAny || y + rowH <= bottomLimit))
            {
                if (nextRow % 2 == 1) g.FillRectangle(tint, m.Left, y, m.Width, rowH);
                x = m.Left;
                for (int c = 0; c < cols; c++)
                {
                    var sf = Table.Columns[c].DataType == typeof(decimal) ? sfRight : sfLeft;
                    g.DrawString(Fmt(Table.Rows[nextRow][c]), FBody, textBrush,
                        new RectangleF(x + 6, y, colWidths[c] - 12, rowH), sf);
                    x += colWidths[c];
                }
                g.DrawLine(linePen, m.Left, y + rowH, m.Left + m.Width, y + rowH);
                y += rowH;
                nextRow++;
                drewAny = true;
            }

            if (Table.Rows.Count == 0)
            {
                g.DrawString("No records found for this report.", FBody, mutedBrush, m.Left + 6, y + 8);
                y += rowH + 8;
            }

            bool done = nextRow >= Table.Rows.Count;
            if (done)
            {
                y += 14;
                using var pen = new Pen(Theme.Primary, 2);
                g.DrawLine(pen, m.Left, y, m.Left + m.Width, y);
                y += 8;
                float footerTop = y;
                foreach (string line in FooterLines)
                {
                    g.DrawString(line, FBold, textBrush, m.Left, y);
                    y += FBody.GetHeight(g) + 4;
                }

                if (Summary.Count > 0)
                {
                    float boxW = 430;
                    float bx = m.Right - boxW;
                    float by = footerTop;
                    using var navyBrush = new SolidBrush(Theme.Navy);
                    g.FillRectangle(navyBrush, bx, by, boxW, sumLineH);
                    g.DrawString(SummaryTitle, FBold, Brushes.White, new RectangleF(bx + 10, by, boxW - 20, sumLineH), sfLeft);
                    by += sumLineH;
                    for (int i = 0; i < Summary.Count; i++)
                    {
                        bool last = i == Summary.Count - 1;
                        var rowRect = new RectangleF(bx, by, boxW, sumLineH);
                        if (last)
                        {
                            using var red = new SolidBrush(Theme.Primary);
                            g.FillRectangle(red, rowRect);
                        }
                        else if (i % 2 == 1)
                            g.FillRectangle(tint, rowRect);
                        Brush fg = last ? Brushes.White : textBrush;
                        Font f = last ? FBold : FBody;
                        g.DrawString(Summary[i].Label, f, fg, new RectangleF(bx + 10, by, boxW - 170, sumLineH), sfLeft);
                        g.DrawString(Summary[i].Value, FBold, fg, new RectangleF(bx + boxW - 160, by, 150, sumLineH), sfRight);
                        by += sumLineH;
                    }
                    using var boxPen = new Pen(Color.FromArgb(228, 222, 215));
                    g.DrawRectangle(boxPen, bx, footerTop, boxW, by - footerTop);
                }
            }
            e.HasMorePages = !done;
        }
        else
        {
            e.HasMorePages = false;
        }

        // Page footer
        g.DrawString("Printed " + DateTime.Now.ToString("MMM dd, yyyy hh:mm tt") +
                     (Session.IsLoggedIn ? " by " + Session.Username : ""),
            FSmall, mutedBrush, m.Left, m.Bottom - 14);
        using var sfPage = new StringFormat { Alignment = StringAlignment.Far };
        g.DrawString("Page " + pageNo, FSmall, mutedBrush,
            new RectangleF(m.Left, m.Bottom - 14, m.Width, 16), sfPage);
    }
}
