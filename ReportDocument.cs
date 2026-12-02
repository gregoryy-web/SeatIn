using System.Data;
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

    private int nextRow;
    private int pageNo;
    private float[]? colWidths;

    private static readonly Font FBand = new("Segoe UI", 12, FontStyle.Bold);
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

        // Red header band
        using (var band = new SolidBrush(Theme.Primary))
            g.FillRectangle(band, m.Left, y, m.Width, 38);
        g.DrawString("SeatIn  |  Inter-City Bus and Van Terminal", FBand, Brushes.White, m.Left + 10, y + 8);
        y += 52;

        using var textBrush = new SolidBrush(Theme.Text);
        using var mutedBrush = new SolidBrush(Theme.Muted);

        if (pageNo == 1)
        {
            g.DrawString(Title, FTitle, textBrush, m.Left, y);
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
            float footerReserve = FooterLines.Count * (FBody.GetHeight(g) + 4) + 24;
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
            using (var head = new SolidBrush(Theme.PrimaryDark))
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

            using var tint = new SolidBrush(Color.FromArgb(243, 247, 254));
            using var linePen = new Pen(Color.FromArgb(218, 226, 240));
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
                foreach (string line in FooterLines)
                {
                    g.DrawString(line, FBold, textBrush, m.Left, y);
                    y += FBody.GetHeight(g) + 4;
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
