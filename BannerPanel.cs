using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace SeatIn;

/// <summary>
/// Draws the landing banner picture. The whole picture is always visible (never cropped); if the window is
/// wider than the picture, its edge pixels are stretched sideways so it blends into the page. The round
/// "BOOK NOW" badge in the picture is clickable and gets a soft ring when the mouse is over it.
///
/// Performance: the picture is scaled ONCE (high quality) and the result is cached, so normal repaints are a
/// plain 1:1 copy. While the window is being resized a fast scale is used, then the sharp version is rebuilt
/// a moment after the resizing stops.
/// </summary>
public class BannerPanel : Control
{
    // Position of the BOOK NOW badge inside the 1552 x 688 banner picture (as fractions of the picture)
    private static readonly RectangleF Badge = new(480f / 1552f, 60f / 688f, 112f / 1552f, 112f / 688f);

    private Image? picture;
    private Bitmap? cache;                 // picture scaled to the size it is drawn at
    private Size cacheSize;
    private long lastResizeTick;
    private bool hoverBadge;
    private readonly System.Windows.Forms.Timer settle = new() { Interval = 140 };

    public event EventHandler? BookNowClicked;

    public Image? Picture
    {
        get => picture;
        set
        {
            picture = value;
            DropCache();
            Invalidate();
        }
    }

    public BannerPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Color.White;

        settle.Tick += (_, _) =>
        {
            settle.Stop();
            BuildCache();
            Invalidate();
        };
    }

    private bool TryGetPictureRect(out Rectangle dest)
    {
        dest = Rectangle.Empty;
        if (picture == null || Width <= 0 || Height <= 0) return false;
        float scale = Math.Min((float)Width / picture.Width, (float)Height / picture.Height);
        int w = Math.Max(1, (int)Math.Round(picture.Width * scale));
        int h = Math.Max(1, (int)Math.Round(picture.Height * scale));
        dest = new Rectangle((Width - w) / 2, (Height - h) / 2, w, h);
        return true;
    }

    private RectangleF BadgeRect(Rectangle d) =>
        new(d.X + Badge.X * d.Width, d.Y + Badge.Y * d.Height, Badge.Width * d.Width, Badge.Height * d.Height);

    // ------------------------------------------------------------ cache
    private void DropCache()
    {
        cache?.Dispose();
        cache = null;
        cacheSize = Size.Empty;
    }

    private void BuildCache()
    {
        if (picture == null || !TryGetPictureRect(out Rectangle d)) return;
        try
        {
            var bmp = new Bitmap(d.Width, d.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            using (var attrs = new ImageAttributes())
            {
                attrs.SetWrapMode(WrapMode.TileFlipXY);   // no light lines at the picture's border
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(picture, new Rectangle(0, 0, d.Width, d.Height),
                            0, 0, picture.Width, picture.Height, GraphicsUnit.Pixel, attrs);
            }
            cache?.Dispose();
            cache = bmp;
            cacheSize = d.Size;
        }
        catch (Exception)
        {
            DropCache();   // fall back to drawing the picture directly
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        lastResizeTick = Environment.TickCount64;
    }

    // ------------------------------------------------------------ painting
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (!TryGetPictureRect(out Rectangle d))
        {
            PaintFallback(g);
            return;
        }

        bool cacheOk = cache != null && cacheSize == d.Size;
        if (!cacheOk)
        {
            bool resizing = Environment.TickCount64 - lastResizeTick < 120;
            if (resizing)
            {
                // Window is moving: draw quickly now, make it sharp when it settles.
                settle.Stop();
                settle.Start();
            }
            else
            {
                BuildCache();
                cacheOk = cache != null && cacheSize == d.Size;
            }
        }

        using var attrs = new ImageAttributes();
        attrs.SetWrapMode(WrapMode.TileFlipXY);
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.InterpolationMode = InterpolationMode.Bilinear;   // only the 1px edge strips (and the fast path) use this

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

        if (cacheOk)
        {
            // Exact 1:1 copy of the cached bitmap (no resampling, no DPI scaling, no blur).
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(cache!, d, 0, 0, d.Width, d.Height, GraphicsUnit.Pixel);
        }
        else
            g.DrawImage(picture, d, 0, 0, iw, ih, GraphicsUnit.Pixel, attrs);

        if (hoverBadge)
        {
            RectangleF b = BadgeRect(d);
            b.Inflate(5, 5);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var ring = new Pen(Color.FromArgb(235, Theme.Red), 3f);
            g.DrawEllipse(ring, b);
        }
    }

    /// <summary>Shown only if the picture file is missing, so the page never looks broken.</summary>
    private void PaintFallback(Graphics g)
    {
        if (Width <= 0 || Height <= 0) return;
        using var bg = new LinearGradientBrush(ClientRectangle, Theme.Navy, Theme.Red,
            LinearGradientMode.Horizontal);
        g.FillRectangle(bg, ClientRectangle);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var f1 = new Font("Segoe UI", 28, FontStyle.Bold);
        using var f2 = new Font("Segoe UI", 13);
        g.DrawString("Laging mabilis at madalang biyahe", f1, Brushes.White, 40, Height / 2f - 40);
        using var orange = new SolidBrush(Theme.Orange);
        g.DrawString("Online reservation  |  Secure payment", f2, orange, 44, Height / 2f + 14);
    }

    // ------------------------------------------------------------ mouse
    private bool OverBadge(Point p)
    {
        return TryGetPictureRect(out Rectangle d) && BadgeRect(d).Contains(p);
    }

    private void InvalidateBadge()
    {
        if (TryGetPictureRect(out Rectangle d))
        {
            Rectangle r = Rectangle.Round(BadgeRect(d));
            r.Inflate(14, 14);
            Invalidate(r);          // repaint just the badge area, not the whole banner
        }
        else Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool over = OverBadge(e.Location);
        Cursor = over ? Cursors.Hand : Cursors.Default;
        if (over != hoverBadge)
        {
            hoverBadge = over;
            InvalidateBadge();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        Cursor = Cursors.Default;
        if (hoverBadge)
        {
            hoverBadge = false;
            InvalidateBadge();
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left && OverBadge(e.Location))
            BookNowClicked?.Invoke(this, EventArgs.Empty);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            settle.Dispose();
            cache?.Dispose();
            picture?.Dispose();
        }
        base.Dispose(disposing);
    }
}