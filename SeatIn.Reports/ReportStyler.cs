using System;
using System.Drawing;
using CrystalDecisions.CrystalReports.Engine;
using CrystalDecisions.Shared;

namespace SeatIn.Reports
{
    /// <summary>
    /// Gives every report the same clean SeatIn look at run time (navy header row, soft group bands,
    /// Segoe UI fonts, no underlines). Any failure is ignored so a report is never blocked by styling.
    /// </summary>
    public static class ReportStyler
    {
        private static readonly Color Navy = Color.FromArgb(22, 34, 84);
        private static readonly Color Ink = Color.FromArgb(33, 37, 52);
        private static readonly Color Soft = Color.FromArgb(253, 240, 236);
        private static readonly Color Grey = Color.FromArgb(108, 114, 128);
        private const string FontName = "Segoe UI";

        public static void Apply(ReportDocument report)
        {
            foreach (Section section in report.ReportDefinition.Sections)
            {
                try { StyleSection(section); } catch (Exception) { }
            }
        }

        private static void StyleSection(Section s)
        {
            switch (s.Kind)
            {
                case AreaSectionKind.PageHeader:
                    s.SectionFormat.BackgroundColor = Navy;
                    StyleObjects(s, Color.White, FontStyle.Bold, 10f);
                    break;
                case AreaSectionKind.GroupHeader:
                    s.SectionFormat.BackgroundColor = Soft;
                    StyleObjects(s, Navy, FontStyle.Bold, 10.5f);
                    break;
                case AreaSectionKind.Detail:
                    StyleObjects(s, Ink, FontStyle.Regular, 9.5f);
                    break;
                case AreaSectionKind.GroupFooter:
                    s.SectionFormat.BackgroundColor = Soft;
                    StyleObjects(s, Navy, FontStyle.Bold, 10.5f);
                    break;
                case AreaSectionKind.ReportFooter:
                    s.SectionFormat.BackgroundColor = Soft;
                    StyleObjects(s, Navy, FontStyle.Bold, 11f);
                    break;
                case AreaSectionKind.PageFooter:
                    StyleObjects(s, Grey, FontStyle.Regular, 8.5f);
                    break;
            }
        }

        private static void StyleObjects(Section s, Color color, FontStyle style, float size)
        {
            foreach (ReportObject o in s.ReportObjects)
            {
                try
                {
                    Font font = new Font(FontName, size, style);
                    TextObject t = o as TextObject;
                    FieldObject f = o as FieldObject;
                    if (t != null) { t.Color = color; t.ApplyFont(font); }
                    else if (f != null) { f.Color = color; f.ApplyFont(font); }
                    else continue;

                    o.Border.TopLineStyle = LineStyle.NoLine;
                    o.Border.BottomLineStyle = LineStyle.NoLine;
                    o.Border.LeftLineStyle = LineStyle.NoLine;
                    o.Border.RightLineStyle = LineStyle.NoLine;
                }
                catch (Exception) { }
            }
        }
    }
}
