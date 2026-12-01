using System.Drawing.Drawing2D;

namespace SeatIn;

/// <summary>Panel that draws a picture "cover" style (fills the panel, keeps the aspect ratio).</summary>
public class ImagePanel : Panel
{
    public Image? Picture { get; set; }
    public int OverlayAlpha { get; set; }
    public Color OverlayColor { get; set; } = Color.Black;

    public ImagePanel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Theme.PrimaryDark; // shown when no picture file exists
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Picture != null && Width > 0 && Height > 0)
        {
            float scale = Math.Max((float)Width / Picture.Width, (float)Height / Picture.Height);
            float w = Picture.Width * scale;
            float h = Picture.Height * scale;
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            e.Graphics.DrawImage(Picture, (Width - w) / 2f, (Height - h) / 2f, w, h);
        }
        if (OverlayAlpha > 0)
        {
            using var brush = new SolidBrush(Color.FromArgb(OverlayAlpha, OverlayColor));
            e.Graphics.FillRectangle(brush, ClientRectangle);
        }
    }
}
