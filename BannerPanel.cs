using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace SeatIn;

/// <summary>
/// Draws the landing banner picture. The whole picture is always visible (never cropped); if the window is
/// wider than the picture, its edge pixels are stretched sideways so it blends into the page. The round
/// "BOOK NOW" badge in the picture is clickable.
/// </summary>
public class BannerPanel : Control
{
    // Position of the BOOK NOW badge inside the 1552 x 688 banner picture (as fractions of the picture)
    private static readonly RectangleF Badge = new(480f / 1552f, 60f / 688f, 112f / 1552f, 112f / 688f);

    private Image? picture;

    public event EventHandler? BookNowClicked;

    public Image? Picture
    {
        get => picture;
        set
        {
            picture = value;
            Invalidate();
        }
    }

    public BannerPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Color.White;
    }

    private bool TryGetPictureRect(out Rectangle dest)
    {
        dest = Rectangle.Empty;
        if (picture == null || Width <= 0 || Height <= 0) return false;
        float scale = Math.Min((float)Width / picture.Width, (float)Height / picture.Height);
        int w = (int)Math.Round(picture.Width * scale);
        int h = (int)Math.Round(picture.Height * scale);
        dest = new Rectangle((Width - w) / 2, (Height - h) / 2, w, h);
        return true;
    }

    private RectangleF BadgeRect(Rectangle d) =>
        new(d.X + Badge.X * d.Width, d.Y + Badge.Y * d.Height, Badge.Width * d.Width, Badge.Height * d.Height);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (!TryGetPictureRect(out Rectangle d))
        {
            PaintFallback(g);
            return;
        }

        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        using var attrs = new ImageAttributes();
        attrs.SetWrapMode(WrapMode.TileFlipXY);   // no light lines at the picture's border

        int iw = picture!.Width, ih = picture.Height;
        if (d.X > 0)
        {
            g.DrawImage(picture, new Rectangle(0, d.Y, d.X, d.Height), 0, 0, 1, ih, GraphicsUnit.Pixel, attrs);
            g.DrawImage(picture, new Rectangle(d.Right, d.Y, Width - d.Right, d.Height), iw - 1, 0, 1, ih, GraphicsUnit.Pixel, attrs);
        }
        if (d.Y > 0)
        {
            g.DrawImage(picture, new Rectangle(d.X, 0, d.Width, d.Y), 0, 0, iw, 1, GraphicsUnit.Pixel, attrs);
            g.DrawImage(picture, new Rectangle(d.X, d.Bottom, d.Width, Height - d.Bottom), 0, ih - 1, iw, 1, GraphicsUnit.Pixel, attrs);
        }
        g.DrawImage(picture, d, 0, 0, iw, ih, GraphicsUnit.Pixel, attrs);
    }

    /// <summary>Shown only if the picture file is missing, so the page never looks broken.</summary>
    private void PaintFallback(Graphics g)
    {
        if (Width <= 0 || Height <= 0) return;
        using var bg = new LinearGradientBrush(ClientRectangle, Color.FromArgb(22, 34, 84), Color.FromArgb(60, 80, 150),
            LinearGradientMode.Horizontal);
        g.FillRectangle(bg, ClientRectangle);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var f1 = new Font("Segoe UI", 28, FontStyle.Bold);
        using var f2 = new Font("Segoe UI", 13);
        g.DrawString("Laging mabilis at madalang biyahe", f1, Brushes.White, 40, Height / 2f - 40);
        using var orange = new SolidBrush(Color.FromArgb(242, 140, 22));
        g.DrawString("Online reservation  |  Secure payment", f2, orange, 44, Height / 2f + 14);
    }

    private bool OverBadge(Point p)
    {
        return TryGetPictureRect(out Rectangle d) && BadgeRect(d).Contains(p);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Cursor = OverBadge(e.Location) ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left && OverBadge(e.Location))
            BookNowClicked?.Invoke(this, EventArgs.Empty);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) picture?.Dispose();
        base.Dispose(disposing);
    }
}
