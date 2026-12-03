using System.Drawing.Drawing2D;
using System.Drawing.Text;
using EDBrowser.Services;

namespace EDBrowser.UI;

public enum VectorIcon
{
    None,
    Back,
    Forward,
    Reload,
    Stop,
    Home,
    Plus,
    Close,
    Lock,
    Warning,
    Globe,
    Shield,
    Star,
    StarFilled,
    Bolt,
    Key,
    Download,
    Bookmark,
    History,
    Camera,
    Incognito,
    Import,
    Code,
    Fullscreen,
    Settings,
    MoreDots,
    Folder,
    Search,
    Sleep,
    ZoomIn,
    ZoomOut,
    Sliders,
    Info,
    ArrowRight,
    NewWindow,
    Undo,
    Pin,
    VolumeOn,
    VolumeOff,
    Printer,
    Save,
    FilePdf,
    Trash,
    Sun,
    Moon,
    RefreshUpdate,
    DockRight,
    DockBottom,
    ExternalWindow,
    InspectCursor,
    DeviceMobile,
    Terminal,
    Network,
    Database,
    Exit,
    ChevronRight,
    Minus,
    Puzzle,
    Sidebar,
    Book,
    SplitView,
    Users,
    Activity,
    MediaPlay,
    VerticalTabs,
    Translate,
    Cast
}

public static class GraphicsExt
{
    public static GraphicsPath CreateRoundedRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        if (radius <= 0.5f)
        {
            path.AddRectangle(r);
            return path;
        }
        float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
        if (d <= 0.5f)
        {
            path.AddRectangle(r);
            return path;
        }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static float DpiScale(Control c) => (c.DeviceDpi > 0 ? c.DeviceDpi : 96f) / 96f;
    public static int Scale(Control c, int px) => (int)Math.Round(px * DpiScale(c));
}

public static class IconPainter
{
    public static void Draw(Graphics g, VectorIcon icon, RectangleF bounds, Color color, float strokeWidth = 1.65f)
    {
        if (icon == VectorIcon.None || bounds.Width < 4 || bounds.Height < 4)
            return;

        g.SmoothingMode = SmoothingMode.AntiAlias;
        float cx = bounds.X + bounds.Width / 2f;
        float cy = bounds.Y + bounds.Height / 2f;
        float s = Math.Min(bounds.Width, bounds.Height);
        float u = s / 16f;

        using var pen = new Pen(color, strokeWidth)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        using var brush = new SolidBrush(color);

        switch (icon)
        {
            case VectorIcon.Back:
                g.DrawLines(pen, new[]
                {
                    new PointF(cx + 1.5f * u, cy - 4.5f * u),
                    new PointF(cx - 3.5f * u, cy),
                    new PointF(cx + 1.5f * u, cy + 4.5f * u)
                });
                g.DrawLine(pen, cx - 3.2f * u, cy, cx + 4.5f * u, cy);
                break;

            case VectorIcon.Forward:
                g.DrawLines(pen, new[]
                {
                    new PointF(cx - 1.5f * u, cy - 4.5f * u),
                    new PointF(cx + 3.5f * u, cy),
                    new PointF(cx - 1.5f * u, cy + 4.5f * u)
                });
                g.DrawLine(pen, cx - 4.5f * u, cy, cx + 3.2f * u, cy);
                break;

            case VectorIcon.ArrowRight:
                g.DrawLine(pen, cx - 4f * u, cy, cx + 4f * u, cy);
                g.DrawLines(pen, new[]
                {
                    new PointF(cx + 0.5f * u, cy - 3.5f * u),
                    new PointF(cx + 4f * u, cy),
                    new PointF(cx + 0.5f * u, cy + 3.5f * u)
                });
                break;

            case VectorIcon.Reload:
                var arcRect = new RectangleF(cx - 4.8f * u, cy - 4.8f * u, 9.6f * u, 9.6f * u);
                g.DrawArc(pen, arcRect, -45, 290);
                g.DrawLines(pen, new[]
                {
                    new PointF(cx + 1.5f * u, cy - 5.2f * u),
                    new PointF(cx + 4.5f * u, cy - 4.4f * u),
                    new PointF(cx + 3.6f * u, cy - 1.4f * u)
                });
                break;

            case VectorIcon.Stop:
            case VectorIcon.Close:
                float d = 3.8f * u;
                g.DrawLine(pen, cx - d, cy - d, cx + d, cy + d);
                g.DrawLine(pen, cx + d, cy - d, cx - d, cy + d);
                break;

            case VectorIcon.Plus:
                float p = 4.5f * u;
                g.DrawLine(pen, cx - p, cy, cx + p, cy);
                g.DrawLine(pen, cx, cy - p, cx, cy + p);
                break;

            case VectorIcon.Home:
                g.DrawLines(pen, new[]
                {
                    new PointF(cx - 5.2f * u, cy - 0.5f * u),
                    new PointF(cx, cy - 5.2f * u),
                    new PointF(cx + 5.2f * u, cy - 0.5f * u)
                });
                g.DrawLines(pen, new[]
                {
                    new PointF(cx - 3.8f * u, cy - 0.5f * u),
                    new PointF(cx - 3.8f * u, cy + 4.8f * u),
                    new PointF(cx - 1.2f * u, cy + 4.8f * u),
                    new PointF(cx - 1.2f * u, cy + 1.5f * u),
                    new PointF(cx + 1.2f * u, cy + 1.5f * u),
                    new PointF(cx + 1.2f * u, cy + 4.8f * u),
                    new PointF(cx + 3.8f * u, cy + 4.8f * u),
                    new PointF(cx + 3.8f * u, cy - 0.5f * u)
                });
                break;

            case VectorIcon.Lock:
                var body = new RectangleF(cx - 4f * u, cy - 0.8f * u, 8f * u, 6f * u);
                using (var gp = GraphicsExt.CreateRoundedRect(body, 1.5f * u))
                    g.DrawPath(pen, gp);
                g.DrawArc(pen, cx - 2.6f * u, cy - 5.2f * u, 5.2f * u, 5.2f * u, 180, 180);
                g.DrawLine(pen, cx - 2.6f * u, cy - 2.6f * u, cx - 2.6f * u, cy - 0.8f * u);
                g.DrawLine(pen, cx + 2.6f * u, cy - 2.6f * u, cx + 2.6f * u, cy - 0.8f * u);
                break;

            case VectorIcon.Warning:
                g.DrawPolygon(pen, new[]
                {
                    new PointF(cx, cy - 5.2f * u),
                    new PointF(cx + 5.2f * u, cy + 4.4f * u),
                    new PointF(cx - 5.2f * u, cy + 4.4f * u)
                });
                g.DrawLine(pen, cx, cy - 1.8f * u, cx, cy + 1.4f * u);
                g.FillEllipse(brush, cx - 0.8f * u, cy + 2.3f * u, 1.6f * u, 1.6f * u);
                break;

            case VectorIcon.Globe:
                g.DrawEllipse(pen, cx - 5.2f * u, cy - 5.2f * u, 10.4f * u, 10.4f * u);
                g.DrawEllipse(pen, cx - 2.4f * u, cy - 5.2f * u, 4.8f * u, 10.4f * u);
                g.DrawLine(pen, cx - 5.1f * u, cy, cx + 5.1f * u, cy);
                break;

            case VectorIcon.Shield:
                using (var gp = new GraphicsPath())
                {
                    gp.AddLines(new[]
                    {
                        new PointF(cx, cy - 5.5f * u),
                        new PointF(cx + 4.8f * u, cy - 3.6f * u),
                        new PointF(cx + 4.4f * u, cy + 1.2f * u),
                        new PointF(cx, cy + 5.5f * u),
                        new PointF(cx - 4.4f * u, cy + 1.2f * u),
                        new PointF(cx - 4.8f * u, cy - 3.6f * u)
                    });
                    gp.CloseFigure();
                    g.DrawPath(pen, gp);
                }
                g.DrawLines(pen, new[]
                {
                    new PointF(cx - 2f * u, cy),
                    new PointF(cx - 0.4f * u, cy + 1.8f * u),
                    new PointF(cx + 2.5f * u, cy - 1.8f * u)
                });
                break;

            case VectorIcon.Star:
            case VectorIcon.StarFilled:
                var pts = new PointF[10];
                for (int i = 0; i < 10; i++)
                {
                    double ang = -Math.PI / 2 + i * Math.PI / 5.0;
                    float r = (i % 2 == 0) ? 5.4f * u : 2.3f * u;
                    pts[i] = new PointF(cx + (float)(Math.Cos(ang) * r), cy + (float)(Math.Sin(ang) * r));
                }
                if (icon == VectorIcon.StarFilled)
                    g.FillPolygon(brush, pts);
                g.DrawPolygon(pen, pts);
                break;

            case VectorIcon.Bolt:
                var boltPts = new[]
                {
                    new PointF(cx + 1.2f * u, cy - 5.5f * u),
                    new PointF(cx - 3.8f * u, cy + 0.5f * u),
                    new PointF(cx - 0.3f * u, cy + 0.5f * u),
                    new PointF(cx - 1.4f * u, cy + 5.5f * u),
                    new PointF(cx + 3.8f * u, cy - 0.5f * u),
                    new PointF(cx + 0.3f * u, cy - 0.5f * u)
                };
                g.DrawPolygon(pen, boltPts);
                break;

            case VectorIcon.Key:
                g.DrawEllipse(pen, cx - 5.2f * u, cy - 2.6f * u, 5.2f * u, 5.2f * u);
                g.DrawLine(pen, cx, cy, cx + 5.4f * u, cy);
                g.DrawLine(pen, cx + 3.4f * u, cy, cx + 3.4f * u, cy + 2.3f * u);
                g.DrawLine(pen, cx + 5.4f * u, cy, cx + 5.4f * u, cy + 2.3f * u);
                break;

            case VectorIcon.Download:
                g.DrawLine(pen, cx, cy - 5f * u, cx, cy + 2.5f * u);
                g.DrawLines(pen, new[]
                {
                    new PointF(cx - 2.8f * u, cy - 0.2f * u),
                    new PointF(cx, cy + 2.7f * u),
                    new PointF(cx + 2.8f * u, cy - 0.2f * u)
                });
                g.DrawLines(pen, new[]
                {
                    new PointF(cx - 4.8f * u, cy + 2.8f * u),
                    new PointF(cx - 4.8f * u, cy + 5f * u),
                    new PointF(cx + 4.8f * u, cy + 5f * u),
                    new PointF(cx + 4.8f * u, cy + 2.8f * u)
                });
                break;

            case VectorIcon.Bookmark:
                g.DrawPolygon(pen, new[]
                {
                    new PointF(cx - 3.6f * u, cy - 5f * u),
                    new PointF(cx + 3.6f * u, cy - 5f * u),
                    new PointF(cx + 3.6f * u, cy + 5.2f * u),
                    new PointF(cx, cy + 2.4f * u),
                    new PointF(cx - 3.6f * u, cy + 5.2f * u)
                });
                break;

            case VectorIcon.History:
                g.DrawEllipse(pen, cx - 5f * u, cy - 5f * u, 10f * u, 10f * u);
                g.DrawLines(pen, new[]
                {
                    new PointF(cx, cy - 2.8f * u),
                    new PointF(cx, cy + 0.4f * u),
                    new PointF(cx + 2.4f * u, cy + 1.8f * u)
                });
                break;

            case VectorIcon.Camera:
                using (var gp = GraphicsExt.CreateRoundedRect(new RectangleF(cx - 5.2f * u, cy - 3.2f * u, 10.4f * u, 7.6f * u), 1.5f * u))
                    g.DrawPath(pen, gp);
                g.DrawLines(pen, new[]
                {
                    new PointF(cx - 2.5f * u, cy - 3.2f * u),
                    new PointF(cx - 1.5f * u, cy - 5f * u),
                    new PointF(cx + 1.5f * u, cy - 5f * u),
                    new PointF(cx + 2.5f * u, cy - 3.2f * u)
                });
                g.DrawEllipse(pen, cx - 2.2f * u, cy - 1.5f * u, 4.4f * u, 4.4f * u);
                break;

            case VectorIcon.Incognito:
                g.DrawLine(pen, cx - 5.8f * u, cy + 0.2f * u, cx + 5.8f * u, cy + 0.2f * u);
                g.DrawLines(pen, new[]
                {
                    new PointF(cx - 3.6f * u, cy + 0.2f * u),
                    new PointF(cx - 2.4f * u, cy - 4.6f * u),
                    new PointF(cx, cy - 3.8f * u),
                    new PointF(cx + 2.4f * u, cy - 4.6f * u),
                    new PointF(cx + 3.6f * u, cy + 0.2f * u)
                });
                g.DrawEllipse(pen, cx - 4.2f * u, cy + 1.5f * u, 3.3f * u, 3.3f * u);
                g.DrawEllipse(pen, cx + 0.9f * u, cy + 1.5f * u, 3.3f * u, 3.3f * u);
                g.DrawLine(pen, cx - 0.9f * u, cy + 3.1f * u, cx + 0.9f * u, cy + 3.1f * u);
                break;

            case VectorIcon.Import:
                using (var gp = GraphicsExt.CreateRoundedRect(new RectangleF(cx - 4.8f * u, cy - 4.8f * u, 9.6f * u, 9.6f * u), 1.6f * u))
                    g.DrawPath(pen, gp);
                g.DrawLine(pen, cx, cy - 2.6f * u, cx, cy + 2.6f * u);
                g.DrawLines(pen, new[]
                {
                    new PointF(cx - 2.3f * u, cy + 0.4f * u),
                    new PointF(cx, cy + 2.7f * u),
                    new PointF(cx + 2.3f * u, cy + 0.4f * u)
                });
                break;

            case VectorIcon.Code:
                g.DrawLines(pen, new[]
                {
                    new PointF(cx - 2.4f * u, cy - 3f * u),
                    new PointF(cx - 5.4f * u, cy),
                    new PointF(cx - 2.4f * u, cy + 3f * u)
                });
                g.DrawLines(pen, new[]
                {
                    new PointF(cx + 2.4f * u, cy - 3f * u),
                    new PointF(cx + 5.4f * u, cy),
                    new PointF(cx + 2.4f * u, cy + 3f * u)
                });
                g.DrawLine(pen, cx + 1f * u, cy - 4f * u, cx - 1f * u, cy + 4f * u);
                break;

            case VectorIcon.Fullscreen:
                float f = 4.8f * u;
                float leg = 2.6f * u;
                g.DrawLines(pen, new[] { new PointF(cx - f, cy - f + leg), new PointF(cx - f, cy - f), new PointF(cx - f + leg, cy - f) });
                g.DrawLines(pen, new[] { new PointF(cx + f - leg, cy - f), new PointF(cx + f, cy - f), new PointF(cx + f, cy - f + leg) });
                g.DrawLines(pen, new[] { new PointF(cx - f, cy + f - leg), new PointF(cx - f, cy + f), new PointF(cx - f + leg, cy + f) });
                g.DrawLines(pen, new[] { new PointF(cx + f - leg, cy + f), new PointF(cx + f, cy + f), new PointF(cx + f, cy + f - leg) });
                break;

            case VectorIcon.Settings:
                g.DrawEllipse(pen, cx - 2.2f * u, cy - 2.2f * u, 4.4f * u, 4.4f * u);
                for (int i = 0; i < 8; i++)
                {
                    double ang = i * Math.PI / 4.0;
                    g.DrawLine(pen,
                        cx + (float)(Math.Cos(ang) * 3.8f * u),
                        cy + (float)(Math.Sin(ang) * 3.8f * u),
                        cx + (float)(Math.Cos(ang) * 5.4f * u),
                        cy + (float)(Math.Sin(ang) * 5.4f * u));
                }
                break;

            case VectorIcon.MoreDots:
                float dotR = 1.15f * u;
                g.FillEllipse(brush, cx - dotR, cy - 4.2f * u - dotR, dotR * 2, dotR * 2);
                g.FillEllipse(brush, cx - dotR, cy - dotR, dotR * 2, dotR * 2);
                g.FillEllipse(brush, cx - dotR, cy + 4.2f * u - dotR, dotR * 2, dotR * 2);
                break;

            case VectorIcon.Folder:
                g.DrawPolygon(pen, new[]
                {
                    new PointF(cx - 5.2f * u, cy - 3.6f * u),
                    new PointF(cx - 1.2f * u, cy - 3.6f * u),
                    new PointF(cx + 0.3f * u, cy - 2f * u),
                    new PointF(cx + 5.2f * u, cy - 2f * u),
                    new PointF(cx + 5.2f * u, cy + 4f * u),
                    new PointF(cx - 5.2f * u, cy + 4f * u)
                });
                break;

            case VectorIcon.Search:
                g.DrawEllipse(pen, cx - 4.6f * u, cy - 4.6f * u, 7.2f * u, 7.2f * u);
                g.DrawLine(pen, cx + 1.6f * u, cy + 1.6f * u, cx + 5f * u, cy + 5f * u);
                break;

            case VectorIcon.Sleep:
                g.DrawLines(pen, new[]
                {
                    new PointF(cx - 3.5f * u, cy - 3.5f * u),
                    new PointF(cx + 0.5f * u, cy - 3.5f * u),
                    new PointF(cx - 3.5f * u, cy + 1f * u),
                    new PointF(cx + 0.8f * u, cy + 1f * u)
                });
                g.DrawLines(pen, new[]
                {
                    new PointF(cx + 1.5f * u, cy + 0.5f * u),
                    new PointF(cx + 4.5f * u, cy + 0.5f * u),
                    new PointF(cx + 1.5f * u, cy + 4f * u),
                    new PointF(cx + 4.8f * u, cy + 4f * u)
                });
                break;

            case VectorIcon.ZoomIn:
                g.DrawEllipse(pen, cx - 4.6f * u, cy - 4.6f * u, 7.2f * u, 7.2f * u);
                g.DrawLine(pen, cx + 1.6f * u, cy + 1.6f * u, cx + 5f * u, cy + 5f * u);
                g.DrawLine(pen, cx - 2.6f * u, cy - 1f * u, cx + 0.6f * u, cy - 1f * u);
                g.DrawLine(pen, cx - 1f * u, cy - 2.6f * u, cx - 1f * u, cy + 0.6f * u);
                break;

            case VectorIcon.ZoomOut:
                g.DrawEllipse(pen, cx - 4.6f * u, cy - 4.6f * u, 7.2f * u, 7.2f * u);
                g.DrawLine(pen, cx + 1.6f * u, cy + 1.6f * u, cx + 5f * u, cy + 5f * u);
                g.DrawLine(pen, cx - 2.6f * u, cy - 1f * u, cx + 0.6f * u, cy - 1f * u);
                break;

            case VectorIcon.Sliders:
                g.DrawLine(pen, cx - 5f * u, cy - 3.2f * u, cx + 5f * u, cy - 3.2f * u);
                g.DrawLine(pen, cx - 5f * u, cy, cx + 5f * u, cy);
                g.DrawLine(pen, cx - 5f * u, cy + 3.2f * u, cx + 5f * u, cy + 3.2f * u);
                g.FillEllipse(brush, cx - 2.8f * u, cy - 4.6f * u, 2.8f * u, 2.8f * u);
                g.FillEllipse(brush, cx + 0.8f * u, cy - 1.4f * u, 2.8f * u, 2.8f * u);
                g.FillEllipse(brush, cx - 1.6f * u, cy + 1.8f * u, 2.8f * u, 2.8f * u);
                break;

            case VectorIcon.Info:
                g.DrawEllipse(pen, cx - 5f * u, cy - 5f * u, 10f * u, 10f * u);
                g.FillEllipse(brush, cx - 0.9f * u, cy - 3.4f * u, 1.8f * u, 1.8f * u);
                g.DrawLine(pen, cx, cy - 0.5f * u, cx, cy + 3.2f * u);
                break;

            case VectorIcon.Minus:
                g.DrawLine(pen, cx - 4.2f * u, cy, cx + 4.2f * u, cy);
                break;

            case VectorIcon.ChevronRight:
                g.DrawLines(pen, new[]
                {
                    new PointF(cx - 2f * u, cy - 4f * u),
                    new PointF(cx + 2.5f * u, cy),
                    new PointF(cx - 2f * u, cy + 4f * u)
                });
                break;

            case VectorIcon.NewWindow:
                using (var gp = GraphicsExt.CreateRoundedRect(new RectangleF(cx - 5f * u, cy - 4.5f * u, 10f * u, 9f * u), 1.5f * u))
                    g.DrawPath(pen, gp);
                g.DrawLine(pen, cx - 5f * u, cy - 1.8f * u, cx + 5f * u, cy - 1.8f * u);
                g.DrawLine(pen, cx, cy - 0.2f * u, cx, cy + 3.2f * u);
                g.DrawLine(pen, cx - 1.7f * u, cy + 1.5f * u, cx + 1.7f * u, cy + 1.5f * u);
                break;

            case VectorIcon.Undo:
                g.DrawArc(pen, cx - 4.5f * u, cy - 3.2f * u, 9f * u, 8f * u, -170, 220);
                g.DrawLines(pen, new[]
                {
                    new PointF(cx - 5.2f * u, cy - 3.8f * u),
                    new PointF(cx - 4.6f * u, cy - 0.5f * u),
                    new PointF(cx - 1.5f * u, cy - 1.2f * u)
                });
                break;

            case VectorIcon.Pin:
                g.DrawLine(pen, cx - 3f * u, cy - 4.8f * u, cx + 3f * u, cy - 4.8f * u);
                g.DrawLine(pen, cx - 2.2f * u, cy - 4.8f * u, cx - 2.8f * u, cy + 0.5f * u);
                g.DrawLine(pen, cx + 2.2f * u, cy - 4.8f * u, cx + 2.8f * u, cy + 0.5f * u);
                g.DrawLine(pen, cx - 4.5f * u, cy + 0.5f * u, cx + 4.5f * u, cy + 0.5f * u);
                g.DrawLine(pen, cx, cy + 0.5f * u, cx, cy + 5.2f * u);
                break;

            case VectorIcon.VolumeOn:
                g.DrawPolygon(pen, new[]
                {
                    new PointF(cx - 5.2f * u, cy - 2f * u),
                    new PointF(cx - 2.5f * u, cy - 2f * u),
                    new PointF(cx + 0.6f * u, cy - 4.8f * u),
                    new PointF(cx + 0.6f * u, cy + 4.8f * u),
                    new PointF(cx - 2.5f * u, cy + 2f * u),
                    new PointF(cx - 5.2f * u, cy + 2f * u)
                });
                g.DrawArc(pen, cx + 0.8f * u, cy - 2.8f * u, 3.2f * u, 5.6f * u, -65, 130);
                g.DrawArc(pen, cx + 1.2f * u, cy - 4.8f * u, 4.8f * u, 9.6f * u, -65, 130);
                break;

            case VectorIcon.VolumeOff:
                g.DrawPolygon(pen, new[]
                {
                    new PointF(cx - 5.2f * u, cy - 2f * u),
                    new PointF(cx - 2.5f * u, cy - 2f * u),
                    new PointF(cx + 0.4f * u, cy - 4.6f * u),
                    new PointF(cx + 0.4f * u, cy + 4.6f * u),
                    new PointF(cx - 2.5f * u, cy + 2f * u),
                    new PointF(cx - 5.2f * u, cy + 2f * u)
                });
                g.DrawLine(pen, cx + 2.2f * u, cy - 2.2f * u, cx + 5.4f * u, cy + 2.2f * u);
                g.DrawLine(pen, cx + 5.4f * u, cy - 2.2f * u, cx + 2.2f * u, cy + 2.2f * u);
                break;

            case VectorIcon.Printer:
                g.DrawRectangle(pen, cx - 3.2f * u, cy - 5.2f * u, 6.4f * u, 2.8f * u);
                using (var gp = GraphicsExt.CreateRoundedRect(new RectangleF(cx - 5.2f * u, cy - 2.4f * u, 10.4f * u, 5.2f * u), 1.3f * u))
                    g.DrawPath(pen, gp);
                g.DrawRectangle(pen, cx - 3.2f * u, cy + 1.2f * u, 6.4f * u, 4f * u);
                break;

            case VectorIcon.Save:
                using (var gp = GraphicsExt.CreateRoundedRect(new RectangleF(cx - 4.8f * u, cy - 4.8f * u, 9.6f * u, 9.6f * u), 1.2f * u))
                    g.DrawPath(pen, gp);
                g.DrawRectangle(pen, cx - 2.6f * u, cy - 4.8f * u, 4.6f * u, 3.2f * u);
                g.DrawRectangle(pen, cx - 3f * u, cy + 0.6f * u, 6f * u, 4.2f * u);
                break;

            case VectorIcon.FilePdf:
                g.DrawPolygon(pen, new[]
                {
                    new PointF(cx - 4f * u, cy - 5.4f * u),
                    new PointF(cx + 1.6f * u, cy - 5.4f * u),
                    new PointF(cx + 4f * u, cy - 3f * u),
                    new PointF(cx + 4f * u, cy + 5.4f * u),
                    new PointF(cx - 4f * u, cy + 5.4f * u)
                });
                g.DrawLines(pen, new[]
                {
                    new PointF(cx + 1.6f * u, cy - 5.4f * u),
                    new PointF(cx + 1.6f * u, cy - 3f * u),
                    new PointF(cx + 4f * u, cy - 3f * u)
                });
                g.DrawLine(pen, cx - 2.2f * u, cy + 0.4f * u, cx + 2.2f * u, cy + 0.4f * u);
                g.DrawLine(pen, cx - 2.2f * u, cy + 2.8f * u, cx + 1.4f * u, cy + 2.8f * u);
                break;

            case VectorIcon.Trash:
                g.DrawLine(pen, cx - 4.8f * u, cy - 3.2f * u, cx + 4.8f * u, cy - 3.2f * u);
                g.DrawLine(pen, cx - 2f * u, cy - 5f * u, cx + 2f * u, cy - 5f * u);
                g.DrawLine(pen, cx - 2f * u, cy - 5f * u, cx - 2f * u, cy - 3.2f * u);
                g.DrawLine(pen, cx + 2f * u, cy - 5f * u, cx + 2f * u, cy - 3.2f * u);
                g.DrawPolygon(pen, new[]
                {
                    new PointF(cx - 3.8f * u, cy - 3.2f * u),
                    new PointF(cx + 3.8f * u, cy - 3.2f * u),
                    new PointF(cx + 3f * u, cy + 5.2f * u),
                    new PointF(cx - 3f * u, cy + 5.2f * u)
                });
                g.DrawLine(pen, cx - 1.2f * u, cy - 1f * u, cx - 1f * u, cy + 3.2f * u);
                g.DrawLine(pen, cx + 1.2f * u, cy - 1f * u, cx + 1f * u, cy + 3.2f * u);
                break;

            case VectorIcon.Sun:
                g.DrawEllipse(pen, cx - 2.6f * u, cy - 2.6f * u, 5.2f * u, 5.2f * u);
                for (int i = 0; i < 8; i++)
                {
                    double ang = i * Math.PI / 4.0;
                    g.DrawLine(pen,
                        cx + (float)(Math.Cos(ang) * 4.1f * u),
                        cy + (float)(Math.Sin(ang) * 4.1f * u),
                        cx + (float)(Math.Cos(ang) * 5.6f * u),
                        cy + (float)(Math.Sin(ang) * 5.6f * u));
                }
                break;

            case VectorIcon.Moon:
                g.DrawArc(pen, cx - 5f * u, cy - 5f * u, 10f * u, 10f * u, 40, 230);
                g.DrawArc(pen, cx - 1.5f * u, cy - 5.2f * u, 7f * u, 7.6f * u, 105, 165);
                break;

            case VectorIcon.RefreshUpdate:
                g.DrawArc(pen, cx - 4.8f * u, cy - 4.8f * u, 9.6f * u, 9.6f * u, -55, 290);
                g.DrawLines(pen, new[]
                {
                    new PointF(cx + 1.4f * u, cy - 5.2f * u),
                    new PointF(cx + 4.4f * u, cy - 4.4f * u),
                    new PointF(cx + 3.6f * u, cy - 1.4f * u)
                });
                g.DrawLine(pen, cx, cy - 2f * u, cx, cy + 2f * u);
                g.DrawLines(pen, new[]
                {
                    new PointF(cx - 1.6f * u, cy + 0.4f * u),
                    new PointF(cx, cy + 2f * u),
                    new PointF(cx + 1.6f * u, cy + 0.4f * u)
                });
                break;

            case VectorIcon.DockRight:
                using (var gp = GraphicsExt.CreateRoundedRect(new RectangleF(cx - 5.2f * u, cy - 4.4f * u, 10.4f * u, 8.8f * u), 1.3f * u))
                    g.DrawPath(pen, gp);
                g.DrawLine(pen, cx + 1.4f * u, cy - 4.4f * u, cx + 1.4f * u, cy + 4.4f * u);
                g.FillRectangle(brush, cx + 1.8f * u, cy - 3.6f * u, 3f * u, 7.2f * u);
                break;

            case VectorIcon.DockBottom:
                using (var gp = GraphicsExt.CreateRoundedRect(new RectangleF(cx - 5.2f * u, cy - 4.4f * u, 10.4f * u, 8.8f * u), 1.3f * u))
                    g.DrawPath(pen, gp);
                g.DrawLine(pen, cx - 5.2f * u, cy + 1f * u, cx + 5.2f * u, cy + 1f * u);
                g.FillRectangle(brush, cx - 4.4f * u, cy + 1.4f * u, 8.8f * u, 2.6f * u);
                break;

            case VectorIcon.ExternalWindow:
                using (var gp = GraphicsExt.CreateRoundedRect(new RectangleF(cx - 5f * u, cy - 3.4f * u, 8.4f * u, 8.4f * u), 1.2f * u))
                    g.DrawPath(pen, gp);
                g.DrawLine(pen, cx + 0.2f * u, cy - 0.2f * u, cx + 5.2f * u, cy - 5.2f * u);
                g.DrawLines(pen, new[]
                {
                    new PointF(cx + 1.8f * u, cy - 5.2f * u),
                    new PointF(cx + 5.2f * u, cy - 5.2f * u),
                    new PointF(cx + 5.2f * u, cy - 1.8f * u)
                });
                break;

            case VectorIcon.InspectCursor:
                g.DrawLines(pen, new[]
                {
                    new PointF(cx - 1.2f * u, cy + 4.8f * u),
                    new PointF(cx - 5f * u, cy + 4.8f * u),
                    new PointF(cx - 5f * u, cy - 5f * u),
                    new PointF(cx + 4.8f * u, cy - 5f * u),
                    new PointF(cx + 4.8f * u, cy - 1.2f * u)
                });
                g.DrawPolygon(pen, new[]
                {
                    new PointF(cx - 0.4f * u, cy - 0.4f * u),
                    new PointF(cx + 5.2f * u, cy + 1.8f * u),
                    new PointF(cx + 2.6f * u, cy + 2.6f * u),
                    new PointF(cx + 1.8f * u, cy + 5.2f * u)
                });
                break;

            case VectorIcon.DeviceMobile:
                using (var gp = GraphicsExt.CreateRoundedRect(new RectangleF(cx - 3.4f * u, cy - 5.4f * u, 6.8f * u, 10.8f * u), 1.4f * u))
                    g.DrawPath(pen, gp);
                g.FillEllipse(brush, cx - 0.8f * u, cy + 2.8f * u, 1.6f * u, 1.6f * u);
                break;

            case VectorIcon.Terminal:
                using (var gp = GraphicsExt.CreateRoundedRect(new RectangleF(cx - 5.2f * u, cy - 4.4f * u, 10.4f * u, 8.8f * u), 1.4f * u))
                    g.DrawPath(pen, gp);
                g.DrawLines(pen, new[]
                {
                    new PointF(cx - 3f * u, cy - 1.8f * u),
                    new PointF(cx - 0.6f * u, cy),
                    new PointF(cx - 3f * u, cy + 1.8f * u)
                });
                g.DrawLine(pen, cx + 0.6f * u, cy + 2f * u, cx + 3.2f * u, cy + 2f * u);
                break;

            case VectorIcon.Network:
                g.DrawLine(pen, cx - 2.6f * u, cy - 4.8f * u, cx - 2.6f * u, cy + 4.8f * u);
                g.DrawLines(pen, new[] { new PointF(cx - 4.6f * u, cy - 2.6f * u), new PointF(cx - 2.6f * u, cy - 4.8f * u), new PointF(cx - 0.6f * u, cy - 2.6f * u) });
                g.DrawLine(pen, cx + 2.6f * u, cy - 4.8f * u, cx + 2.6f * u, cy + 4.8f * u);
                g.DrawLines(pen, new[] { new PointF(cx + 0.6f * u, cy + 2.6f * u), new PointF(cx + 2.6f * u, cy + 4.8f * u), new PointF(cx + 4.6f * u, cy + 2.6f * u) });
                break;

            case VectorIcon.Database:
                g.DrawEllipse(pen, cx - 4.6f * u, cy - 5.2f * u, 9.2f * u, 3.2f * u);
                g.DrawArc(pen, cx - 4.6f * u, cy - 1.4f * u, 9.2f * u, 3.2f * u, 0, 180);
                g.DrawArc(pen, cx - 4.6f * u, cy + 2.2f * u, 9.2f * u, 3.2f * u, 0, 180);
                g.DrawLine(pen, cx - 4.6f * u, cy - 3.6f * u, cx - 4.6f * u, cy + 3.8f * u);
                g.DrawLine(pen, cx + 4.6f * u, cy - 3.6f * u, cx + 4.6f * u, cy + 3.8f * u);
                break;

            case VectorIcon.Exit:
                g.DrawLines(pen, new[]
                {
                    new PointF(cx + 0.8f * u, cy - 4.8f * u),
                    new PointF(cx - 4.6f * u, cy - 4.8f * u),
                    new PointF(cx - 4.6f * u, cy + 4.8f * u),
                    new PointF(cx + 0.8f * u, cy + 4.8f * u)
                });
                g.DrawLine(pen, cx - 1f * u, cy, cx + 5f * u, cy);
                g.DrawLines(pen, new[]
                {
                    new PointF(cx + 2.6f * u, cy - 2.4f * u),
                    new PointF(cx + 5f * u, cy),
                    new PointF(cx + 2.6f * u, cy + 2.4f * u)
                });
                break;

            case VectorIcon.Puzzle:
                using (var gp = new GraphicsPath())
                {
                    gp.AddLine(cx - 4.6f * u, cy - 2.4f * u, cx - 1.4f * u, cy - 2.4f * u);
                    gp.AddArc(cx - 1.4f * u, cy - 5.2f * u, 2.8f * u, 2.8f * u, 160, 220);
                    gp.AddLine(cx + 1.4f * u, cy - 2.4f * u, cx + 4f * u, cy - 2.4f * u);
                    gp.AddLine(cx + 4f * u, cy - 2.4f * u, cx + 4f * u, cy - 0.6f * u);
                    gp.AddArc(cx + 2.8f * u, cy - 1.2f * u, 2.8f * u, 2.8f * u, -110, 220);
                    gp.AddLine(cx + 4f * u, cy + 1.6f * u, cx + 4f * u, cy + 4.6f * u);
                    gp.AddLine(cx + 4f * u, cy + 4.6f * u, cx - 4.6f * u, cy + 4.6f * u);
                    gp.AddLine(cx - 4.6f * u, cy + 4.6f * u, cx - 4.6f * u, cy - 2.4f * u);
                    gp.CloseFigure();
                    g.DrawPath(pen, gp);
                }
                break;

            case VectorIcon.Sidebar:
                using (var gp = GraphicsExt.CreateRoundedRect(new RectangleF(cx - 5.2f * u, cy - 4.4f * u, 10.4f * u, 8.8f * u), 1.3f * u))
                    g.DrawPath(pen, gp);
                g.DrawLine(pen, cx - 1.4f * u, cy - 4.4f * u, cx - 1.4f * u, cy + 4.4f * u);
                g.FillRectangle(brush, cx - 4.5f * u, cy - 3.6f * u, 2.6f * u, 7.2f * u);
                break;

            case VectorIcon.Book:
                g.DrawLines(pen, new[] { new PointF(cx, cy - 3.4f * u), new PointF(cx - 5f * u, cy - 4.4f * u), new PointF(cx - 5f * u, cy + 3.8f * u), new PointF(cx, cy + 4.8f * u) });
                g.DrawLines(pen, new[] { new PointF(cx, cy - 3.4f * u), new PointF(cx + 5f * u, cy - 4.4f * u), new PointF(cx + 5f * u, cy + 3.8f * u), new PointF(cx, cy + 4.8f * u) });
                g.DrawLine(pen, cx, cy - 3.4f * u, cx, cy + 4.8f * u);
                break;

            case VectorIcon.SplitView:
                using (var gp = GraphicsExt.CreateRoundedRect(new RectangleF(cx - 5.2f * u, cy - 4.4f * u, 10.4f * u, 8.8f * u), 1.3f * u))
                    g.DrawPath(pen, gp);
                g.DrawLine(pen, cx, cy - 4.4f * u, cx, cy + 4.4f * u);
                break;

            case VectorIcon.Users:
                g.DrawEllipse(pen, cx - 3.6f * u, cy - 4.6f * u, 4.4f * u, 4.4f * u);
                g.DrawArc(pen, cx - 5.2f * u, cy + 0.6f * u, 7.6f * u, 5.2f * u, 180, 180);
                g.DrawEllipse(pen, cx + 1.4f * u, cy - 3.8f * u, 3.2f * u, 3.2f * u);
                g.DrawArc(pen, cx + 0.6f * u, cy + 1f * u, 4.8f * u, 4.4f * u, 210, 140);
                break;

            case VectorIcon.Activity:
                g.DrawLines(pen, new[]
                {
                    new PointF(cx - 5.4f * u, cy + 0.4f * u),
                    new PointF(cx - 2.6f * u, cy + 0.4f * u),
                    new PointF(cx - 1.0f * u, cy - 4.4f * u),
                    new PointF(cx + 1.2f * u, cy + 4.6f * u),
                    new PointF(cx + 2.8f * u, cy - 0.6f * u),
                    new PointF(cx + 5.4f * u, cy - 0.6f * u)
                });
                break;

            case VectorIcon.MediaPlay:
                g.DrawEllipse(pen, cx - 5.2f * u, cy - 5.2f * u, 10.4f * u, 10.4f * u);
                g.FillPolygon(brush, new[]
                {
                    new PointF(cx - 1.5f * u, cy - 2.6f * u),
                    new PointF(cx + 3.0f * u, cy),
                    new PointF(cx - 1.5f * u, cy + 2.6f * u)
                });
                break;

            case VectorIcon.VerticalTabs:
                using (var gp = GraphicsExt.CreateRoundedRect(new RectangleF(cx - 5.2f * u, cy - 4.4f * u, 10.4f * u, 8.8f * u), 1.3f * u))
                    g.DrawPath(pen, gp);
                g.DrawLine(pen, cx - 1.2f * u, cy - 4.4f * u, cx - 1.2f * u, cy + 4.4f * u);
                g.DrawLine(pen, cx - 4f * u, cy - 2f * u, cx - 2.2f * u, cy - 2f * u);
                g.DrawLine(pen, cx - 4f * u, cy, cx - 2.2f * u, cy);
                g.DrawLine(pen, cx - 4f * u, cy + 2f * u, cx - 2.2f * u, cy + 2f * u);
                break;

            case VectorIcon.Translate:
                // Left glyph: clean geometric 'A'
                g.DrawLine(pen, cx - 5.2f * u, cy + 3.2f * u, cx - 3.1f * u, cy - 3.6f * u);
                g.DrawLine(pen, cx - 3.1f * u, cy - 3.6f * u, cx - 1.0f * u, cy + 3.2f * u);
                g.DrawLine(pen, cx - 4.5f * u, cy + 1.0f * u, cx - 1.7f * u, cy + 1.0f * u);
                // Right glyph: Asian character / switch stroke + top bar
                g.DrawLine(pen, cx + 1.0f * u, cy - 3.4f * u, cx + 5.2f * u, cy - 3.4f * u);
                g.DrawLine(pen, cx + 3.1f * u, cy - 4.8f * u, cx + 3.1f * u, cy - 3.4f * u);
                g.DrawLine(pen, cx + 4.4f * u, cy - 3.2f * u, cx + 1.2f * u, cy + 3.2f * u);
                g.DrawLine(pen, cx + 1.6f * u, cy - 1.4f * u, cx + 4.8f * u, cy + 3.4f * u);
                break;

            case VectorIcon.Cast:
                // Classic Cast screen frame (open at bottom-left for broadcast waves)
                g.DrawLine(pen, cx - 5.5f * u, cy - 1.4f * u, cx - 5.5f * u, cy - 4.2f * u);
                g.DrawLine(pen, cx - 5.5f * u, cy - 4.2f * u, cx + 5.5f * u, cy - 4.2f * u);
                g.DrawLine(pen, cx + 5.5f * u, cy - 4.2f * u, cx + 5.5f * u, cy + 4.2f * u);
                g.DrawLine(pen, cx + 5.5f * u, cy + 4.2f * u, cx + 1.2f * u, cy + 4.2f * u);
                // Bottom-left broadcast waves
                g.FillEllipse(brush, cx - 5.8f * u, cy + 3.2f * u, 1.8f * u, 1.8f * u);
                g.DrawArc(pen, cx - 8.2f * u, cy + 0.8f * u, 6.2f * u, 6.2f * u, 270, 90);
                g.DrawArc(pen, cx - 10.6f * u, cy - 1.6f * u, 11.0f * u, 11.0f * u, 270, 90);
                break;
        }
    }
}

/// <summary>
/// Theme-aware, zero-focus-stealing hover tooltip shared across toolbar controls.
/// Unlike WinForms ToolTip (whose ShowAlways defaults to false when out-of-process WebView2 holds focus),
/// this popup always renders reliably when hovering toolbar buttons.
/// </summary>
public static class HoverTooltipManager
{
    private sealed class TooltipPopupForm : Form
    {
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        private const int CS_DROPSHADOW = 0x00020000;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        private string _text = string.Empty;
        private ThemePalette _p = ThemeService.Dark;

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= CS_DROPSHADOW;
                cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT;
                return cp;
            }
        }

        public TooltipPopupForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            Font = new Font("Segoe UI", 8.5f, FontStyle.Regular);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int pref = 2; // DWMWCP_ROUND
                _ = DwmSetWindowAttribute(Handle, 33, ref pref, sizeof(int));
            }
            catch { }
        }

        public void ShowAt(ThemePalette palette, string text, Rectangle anchorScreenRect)
        {
            _p = palette;
            _text = text;
            BackColor = _p.ElevatedBg;

            var measured = TextRenderer.MeasureText(
                _text,
                Font,
                new Size(340, 0),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);

            int padX = 10;
            int padY = 6;
            int w = Math.Max(36, measured.Width + padX * 2);
            int h = Math.Max(26, measured.Height + padY * 2);

            var wa = Screen.FromRectangle(anchorScreenRect).WorkingArea;
            int x = anchorScreenRect.Left + (anchorScreenRect.Width - w) / 2;
            x = Math.Clamp(x, wa.Left + 6, Math.Max(wa.Left + 6, wa.Right - w - 6));

            int y = anchorScreenRect.Bottom + 6;
            if (y + h > wa.Bottom - 6)
                y = Math.Max(wa.Top + 6, anchorScreenRect.Top - h - 6);

            _ = Handle;
            Bounds = new Rectangle(x, y, w, h);
            if (!Visible)
                Visible = true; // Uses ShowWithoutActivation => SW_SHOWNA, updates Form.Visible cleanly
            SetWindowPos(Handle, new IntPtr(-1), x, y, w, h, 0x0010 | 0x0040); // SWP_NOACTIVATE | SWP_SHOWWINDOW
            Invalidate();
        }

        public void HidePopup()
        {
            if (Visible)
                Hide();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var gp = GraphicsExt.CreateRoundedRect(rect, 7f))
            {
                using (var br = new SolidBrush(_p.ElevatedBg))
                    g.FillPath(br, gp);
                using (var pen = new Pen(_p.Border, 1f))
                    g.DrawPath(pen, gp);
            }

            using (var accentBr = new SolidBrush(_p.Accent))
                g.FillRectangle(accentBr, 2, 6, 2.5f, Height - 12);

            var textRect = new Rectangle(10, 5, Math.Max(10, Width - 18), Math.Max(10, Height - 10));
            TextRenderer.DrawText(g, _text, Font, textRect, _p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }

    private static TooltipPopupForm? _popup;
    private static System.Windows.Forms.Timer? _delayTimer;
    private static System.Windows.Forms.Timer? _watchTimer;
    private static Control? _pendingTarget;
    private static Control? _visibleTarget;
    private static string _pendingText = string.Empty;
    private static string _visibleText = string.Empty;
    private static ThemePalette _palette = ThemeService.Dark;
    private static long _lastHiddenTickMs;

    public static bool IsShowing => _popup is { IsDisposed: false, Visible: true };
    public static string ActiveText => IsShowing ? _visibleText : string.Empty;

    public static void ApplyTheme(ThemePalette palette)
    {
        _palette = palette;
        if (IsShowing && _visibleTarget is { IsDisposed: false, IsHandleCreated: true, Visible: true })
            _popup!.ShowAt(_palette, _visibleText, _visibleTarget.RectangleToScreen(_visibleTarget.ClientRectangle));
    }

    public static void Schedule(Control target, string text)
    {
        if (string.IsNullOrWhiteSpace(text) || target.IsDisposed || !target.IsHandleCreated)
            return;

        EnsureTimers();
        _pendingTarget = target;
        _pendingText = text;
        _delayTimer!.Stop();

        long elapsedSinceHide = Environment.TickCount64 - _lastHiddenTickMs;
        bool rapidSlide = IsShowing || (elapsedSinceHide >= 0 && elapsedSinceHide < 600);
        _delayTimer.Interval = rapidSlide ? 45 : 220;
        _delayTimer.Start();
    }

    public static void UpdateLiveTextIfTarget(Control target, string text)
    {
        if (_pendingTarget == target)
            _pendingText = text;

        if (_visibleTarget == target && IsShowing)
        {
            if (string.IsNullOrWhiteSpace(text))
                Hide();
            else
            {
                _visibleText = text;
                _popup!.ShowAt(_palette, text, target.RectangleToScreen(target.ClientRectangle));
            }
        }
    }

    public static void HideIfTarget(Control target)
    {
        if (_pendingTarget == target)
        {
            _delayTimer?.Stop();
            _pendingTarget = null;
            _pendingText = string.Empty;
        }
        if (_visibleTarget == target)
            Hide();
    }

    public static void ShowImmediateForTest(Control target, string text)
    {
        if (string.IsNullOrWhiteSpace(text) || target.IsDisposed || !target.IsHandleCreated)
            return;

        EnsureTimers();
        _delayTimer?.Stop();
        _pendingTarget = null;
        _visibleTarget = target;
        _visibleText = text;
        _popup ??= new TooltipPopupForm();
        _popup.ShowAt(_palette, text, target.RectangleToScreen(target.ClientRectangle));
    }

    public static void Hide()
    {
        _delayTimer?.Stop();
        _watchTimer?.Stop();
        if (_popup is { IsDisposed: false, Visible: true })
        {
            _popup.HidePopup();
            _lastHiddenTickMs = Environment.TickCount64;
        }
        _visibleTarget = null;
        _visibleText = string.Empty;
    }

    private static void EnsureTimers()
    {
        if (_delayTimer is null)
        {
            _delayTimer = new System.Windows.Forms.Timer { Interval = 220 };
            _delayTimer.Tick += (_, _) =>
            {
                _delayTimer.Stop();
                if (_pendingTarget is { IsDisposed: false, IsHandleCreated: true, Visible: true } t &&
                    !string.IsNullOrWhiteSpace(_pendingText))
                {
                    var rect = t.RectangleToScreen(t.ClientRectangle);
                    if (rect.Contains(Cursor.Position))
                    {
                        _visibleTarget = t;
                        _visibleText = _pendingText;
                        _popup ??= new TooltipPopupForm();
                        _popup.ShowAt(_palette, _visibleText, rect);
                        _watchTimer?.Start();
                        return;
                    }
                }
                _pendingTarget = null;
            };
        }

        if (_watchTimer is null)
        {
            _watchTimer = new System.Windows.Forms.Timer { Interval = 120 };
            _watchTimer.Tick += (_, _) =>
            {
                if (_visibleTarget is null || _visibleTarget.IsDisposed || !_visibleTarget.IsHandleCreated || !_visibleTarget.Visible)
                {
                    Hide();
                    return;
                }
                if (Control.MouseButtons != MouseButtons.None ||
                    !_visibleTarget.RectangleToScreen(_visibleTarget.ClientRectangle).Contains(Cursor.Position))
                {
                    Hide();
                }
            };
        }
    }
}

public sealed class IconButton : Control
{
    private bool _hovered;
    private bool _pressed;
    private VectorIcon _icon = VectorIcon.None;
    private string _labelText = string.Empty;
    private bool _pillBorder;
    private Color _normalBg = Color.Transparent;
    private Color _hoverBg = Color.FromArgb(40, 255, 255, 255);
    private Color _iconColor = Color.White;
    private Color _borderColor = Color.Transparent;
    private string _tooltipText = string.Empty;

    public string TooltipText => _tooltipText;

    public VectorIcon IconType
    {
        get => _icon;
        set { _icon = value; Invalidate(); }
    }

    public string LabelText
    {
        get => _labelText;
        set
        {
            _labelText = value ?? string.Empty;
            UpdateAutoWidth();
            Invalidate();
        }
    }

    public bool PillBorder
    {
        get => _pillBorder;
        set { _pillBorder = value; Invalidate(); }
    }

    public bool AutoWidthFromText { get; set; }
    public int CornerRadius { get; set; } = 8;
    public int IconSizePx { get; set; } = 15;
    public bool IsActive { get; set; }

    public Color NormalBg
    {
        get => _normalBg;
        set { _normalBg = value; Invalidate(); }
    }

    public Color HoverBg
    {
        get => _hoverBg;
        set { _hoverBg = value; Invalidate(); }
    }

    public Color IconColor
    {
        get => _iconColor;
        set { _iconColor = value; Invalidate(); }
    }

    public Color BorderColor
    {
        get => _borderColor;
        set { _borderColor = value; Invalidate(); }
    }

    public IconButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        Font = new Font("Segoe UI", 8.75f, FontStyle.Regular);
        Size = new Size(32, 32);
    }

    public void SetTooltip(string tip)
    {
        _tooltipText = tip ?? string.Empty;
        HoverTooltipManager.UpdateLiveTextIfTarget(this, _tooltipText);
    }

    public void UpdateAutoWidth(int maxWidth = 180)
    {
        if (!AutoWidthFromText) return;
        float sc = GraphicsExt.DpiScale(this);
        int padX = (int)(10 * sc);
        int iconW = _icon != VectorIcon.None ? (int)(18 * sc) : 0;
        int gap = (_icon != VectorIcon.None && !string.IsNullOrEmpty(_labelText)) ? (int)(5 * sc) : 0;
        int txtW = string.IsNullOrEmpty(_labelText)
            ? 0
            : TextRenderer.MeasureText(_labelText, Font, new Size(int.MaxValue, Height), TextFormatFlags.NoPadding).Width;
        int target = Math.Min((int)(maxWidth * sc), padX * 2 + iconW + gap + txtW + 4);
        Width = Math.Max((int)(32 * sc), target);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hovered = true;
        Invalidate();
        if (!string.IsNullOrWhiteSpace(_tooltipText))
            HoverTooltipManager.Schedule(this, _tooltipText);
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hovered = false;
        _pressed = false;
        Invalidate();
        HoverTooltipManager.HideIfTarget(this);
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        HoverTooltipManager.HideIfTarget(this);
        if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnVisibleChanged(EventArgs e)
    {
        if (!Visible)
            HoverTooltipManager.HideIfTarget(this);
        base.OnVisibleChanged(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            HoverTooltipManager.HideIfTarget(this);
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        float sc = GraphicsExt.DpiScale(this);
        var rect = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
        float rad = _pillBorder ? rect.Height / 2f : CornerRadius * sc;

        Color bg = _pressed
            ? ControlPaint.Dark(_hoverBg, 0.08f)
            : (_hovered || IsActive) ? _hoverBg : _normalBg;

        using (var path = GraphicsExt.CreateRoundedRect(rect, rad))
        {
            if (bg.A > 0 && bg != Color.Transparent)
            {
                using var bgBrush = new SolidBrush(bg);
                g.FillPath(bgBrush, path);
            }
            if (_borderColor.A > 0 && _borderColor != Color.Transparent)
            {
                using var pen = new Pen(_borderColor, 1f);
                g.DrawPath(pen, path);
            }
        }

        Color fg = Enabled ? _iconColor : Color.FromArgb(95, _iconColor);
        float iconSz = IconSizePx * sc;

        if (string.IsNullOrEmpty(_labelText))
        {
            var iconRect = new RectangleF(
                (Width - iconSz) / 2f,
                (Height - iconSz) / 2f,
                iconSz,
                iconSz);
            IconPainter.Draw(g, _icon, iconRect, fg, 1.65f * Math.Max(1f, sc * 0.9f));
        }
        else
        {
            float padX = _icon == VectorIcon.None ? 4f * sc : 9f * sc;
            float x = padX;
            if (_icon != VectorIcon.None)
            {
                var iconRect = new RectangleF(x, (Height - iconSz) / 2f, iconSz, iconSz);
                IconPainter.Draw(g, _icon, iconRect, fg, 1.6f * Math.Max(1f, sc * 0.9f));
                x += iconSz + 5f * sc;
            }
            var txtRect = new Rectangle((int)x, 0, Math.Max(10, Width - (int)x - (int)(_icon == VectorIcon.None ? 4f * sc : 6f * sc)), Height);
            TextRenderer.DrawText(g, _labelText, Font, txtRect, fg,
                (_icon == VectorIcon.None ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left) |
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}

public sealed class ModernToggleSwitch : Control
{
    private bool _checked;
    private bool _hovered;

    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public Color OnColorStart { get; set; } = Color.FromArgb(56, 189, 248);
    public Color OnColorEnd { get; set; } = Color.FromArgb(129, 140, 248);
    public Color OffTrackColor { get; set; } = Color.FromArgb(55, 62, 86);
    public Color ThumbColor { get; set; } = Color.White;

    public event EventHandler? CheckedChanged;

    public ModernToggleSwitch()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        Size = new Size(44, 24);
        TabStop = true;
    }

    protected override void OnClick(EventArgs e)
    {
        Checked = !Checked;
        base.OnClick(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter)
        {
            Checked = !Checked;
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        float sc = GraphicsExt.DpiScale(this);
        float w = Math.Max(36f * sc, Width - 4f);
        float h = Math.Max(20f * sc, Math.Min(Height - 4f, w * 0.54f));
        var track = new RectangleF((Width - w) / 2f, (Height - h) / 2f, w, h);

        using (var path = GraphicsExt.CreateRoundedRect(track, h / 2f))
        {
            if (_checked)
            {
                using var br = new LinearGradientBrush(track, OnColorStart, OnColorEnd, 0f);
                g.FillPath(br, path);
            }
            else
            {
                using var br = new SolidBrush(_hovered ? ControlPaint.Light(OffTrackColor, 0.1f) : OffTrackColor);
                g.FillPath(br, path);
            }
        }

        float pad = 3f * sc;
        float thumbD = h - pad * 2f;
        float thumbX = _checked ? (track.Right - pad - thumbD) : (track.X + pad);
        var thumbRect = new RectangleF(thumbX, track.Y + pad, thumbD, thumbD);
        using var thumbBr = new SolidBrush(ThumbColor);
        g.FillEllipse(thumbBr, thumbRect);
    }
}

public sealed class ModernButton : Control
{
    private bool _hovered;
    private bool _pressed;

    public bool Primary { get; set; }
    public Color AccentStart { get; set; } = Color.FromArgb(56, 189, 248);
    public Color AccentEnd { get; set; } = Color.FromArgb(129, 140, 248);
    public Color SecondaryBg { get; set; } = Color.FromArgb(32, 34, 58);
    public Color SecondaryHoverBg { get; set; } = Color.FromArgb(46, 50, 82);
    public Color SecondaryBorder { get; set; } = Color.FromArgb(62, 66, 98);
    public Color SecondaryText { get; set; } = Color.FromArgb(226, 232, 240);
    public DialogResult DialogResult { get; set; }

    public ModernButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        Font = new Font("Segoe UI", 9.25f, FontStyle.Bold);
        Size = new Size(120, 34);
        TabStop = true;
    }

    public void ApplyTheme(ThemePalette p)
    {
        AccentStart = p.Accent;
        AccentEnd = p.AccentPurple;
        SecondaryBg = p.ElevatedBg;
        SecondaryHoverBg = p.HoverBg;
        SecondaryBorder = p.Border;
        SecondaryText = p.TextPrimary;
        Invalidate();
    }

    public void FitWidthToText(int minWidth = 90, int padX = 32)
    {
        float sc = GraphicsExt.DpiScale(this);
        int w = TextRenderer.MeasureText(Text ?? "", Font, new Size(int.MaxValue, Height), TextFormatFlags.NoPadding).Width;
        Width = Math.Max((int)(minWidth * sc), w + (int)(padX * sc));
    }

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        if (DialogResult != DialogResult.None && FindForm() is Form f)
        {
            f.DialogResult = DialogResult;
            f.Close();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        float sc = GraphicsExt.DpiScale(this);
        var rect = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
        float rad = 8f * sc;

        using (var path = GraphicsExt.CreateRoundedRect(rect, rad))
        {
            if (Primary)
            {
                Color c1 = _pressed ? ControlPaint.Dark(AccentStart, 0.1f) : _hovered ? ControlPaint.Light(AccentStart, 0.08f) : AccentStart;
                Color c2 = _pressed ? ControlPaint.Dark(AccentEnd, 0.1f) : _hovered ? ControlPaint.Light(AccentEnd, 0.08f) : AccentEnd;
                using var br = new LinearGradientBrush(rect, c1, c2, 0f);
                g.FillPath(br, path);
            }
            else
            {
                Color bg = _pressed ? ControlPaint.Dark(SecondaryHoverBg, 0.06f) : _hovered ? SecondaryHoverBg : SecondaryBg;
                using var br = new SolidBrush(bg);
                g.FillPath(br, path);
                using var pen = new Pen(_hovered ? AccentStart : SecondaryBorder, 1f);
                g.DrawPath(pen, path);
            }
        }

        Color textColor = Primary ? Color.FromArgb(10, 14, 24) : SecondaryText;
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, textColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

public sealed class RoundedTextBox : Panel
{
    public TextBox Inner { get; }
    private bool _focused;

    public bool PillShape { get; set; }
    public Color FillColor { get; set; } = Color.FromArgb(12, 12, 20);
    public Color BorderColor { get; set; } = Color.FromArgb(52, 56, 86);
    public Color FocusBorderColor { get; set; } = Color.FromArgb(56, 189, 248);

    public new string Text
    {
        get => Inner.Text;
        set => Inner.Text = value;
    }

    public string PlaceholderText
    {
        get => Inner.PlaceholderText;
        set => Inner.PlaceholderText = value;
    }

    public bool UseSystemPasswordChar
    {
        get => Inner.UseSystemPasswordChar;
        set => Inner.UseSystemPasswordChar = value;
    }

    public RoundedTextBox()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = 36;
        Padding = new Padding(12, 6, 12, 6);

        Inner = new TextBox
        {
            BorderStyle = BorderStyle.None,
            Font = new Font("Segoe UI", 9.75f),
            BackColor = FillColor,
            ForeColor = Color.FromArgb(226, 232, 240)
        };
        Inner.GotFocus += (_, _) => { _focused = true; Invalidate(); };
        Inner.LostFocus += (_, _) => { _focused = false; Invalidate(); };
        Inner.TextChanged += (_, e) => OnTextChanged(e);
        Inner.KeyDown += (_, e) => OnKeyDown(e);

        Controls.Add(Inner);
        Resize += (_, _) => LayoutInner();
        FontChanged += (_, _) => { Inner.Font = Font; LayoutInner(); };
        Click += (_, _) => Inner.Focus();
    }

    public void ApplyTheme(ThemePalette p, bool elevated = false)
    {
        FillColor = elevated ? p.ElevatedBg : p.BaseBg;
        BorderColor = p.Border;
        FocusBorderColor = p.Accent;
        Inner.BackColor = FillColor;
        Inner.ForeColor = p.TextPrimary;
        Invalidate();
    }

    private void LayoutInner()
    {
        int padX = GraphicsExt.Scale(this, 12);
        int ih = Inner.PreferredHeight;
        Inner.Location = new Point(padX, Math.Max(2, (Height - ih) / 2));
        Inner.Width = Math.Max(40, Width - padX * 2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float sc = GraphicsExt.DpiScale(this);
        var rect = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
        float rad = PillShape ? rect.Height / 2f : 8f * sc;

        using var path = GraphicsExt.CreateRoundedRect(rect, rad);
        using (var fill = new SolidBrush(FillColor))
            g.FillPath(fill, path);

        if (_focused)
        {
            using var glow = new Pen(Color.FromArgb(65, FocusBorderColor), 3f);
            g.DrawPath(glow, path);
        }
        using var pen = new Pen(_focused ? FocusBorderColor : BorderColor, 1.2f);
        g.DrawPath(pen, path);
    }
}

public sealed class ModernCardPanel : Panel
{
    public Color FillColor { get; set; } = Color.FromArgb(22, 22, 40);
    public Color BorderColor { get; set; } = Color.FromArgb(44, 48, 74);

    public ModernCardPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float sc = GraphicsExt.DpiScale(this);
        var rect = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
        using var path = GraphicsExt.CreateRoundedRect(rect, 10f * sc);
        using (var br = new SolidBrush(FillColor))
            g.FillPath(br, path);
        using var pen = new Pen(BorderColor, 1f);
        g.DrawPath(pen, path);
    }
}

public sealed class ModernTabItem
{
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public bool Active { get; init; }
    public bool Loading { get; init; }
    public bool Sleeping { get; init; }
    public bool DeepUnloaded { get; init; }
    public bool Pinned { get; init; }
    public bool PlayingAudio { get; init; }
    public bool Muted { get; init; }
    public string GroupName { get; init; } = string.Empty;
    public Color GroupColor { get; init; } = Color.Empty;
    public Image? Favicon { get; init; }
}

public sealed class ModernTabBar : Control
{
    private readonly List<ModernTabItem> _items = new();
    private readonly List<RectangleF> _tabRects = new();
    private readonly List<RectangleF> _closeRects = new();
    private RectangleF _plusRect;
    private int _hoverTab = -1;
    private int _hoverClose = -1;
    private bool _hoverPlus;
    private readonly ToolTip _tip = new();
    private int _lastTipTab = -1;

    public bool IsIncognito { get; set; }
    public ThemePalette Palette { get; private set; } = ThemeService.Dark;

    public event Action<string>? TabSelected;
    public event Action<string>? TabClosed;
    public event Action<string, Point>? TabRightClicked;
    public event Action? NewTabClicked;

    public ModernTabBar()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Top;
        Height = 40;
        Font = new Font("Segoe UI", 8.75f, FontStyle.Regular);
        _tip.ShowAlways = true;
        _tip.InitialDelay = 250;
        _tip.ReshowDelay = 80;
        _tip.AutoPopDelay = 7000;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _tip.Dispose();
        base.Dispose(disposing);
    }

    public void ApplyTheme(ThemePalette p)
    {
        Palette = p;
        Invalidate();
    }

    public void SetTabs(IEnumerable<ModernTabItem> items)
    {
        _items.Clear();
        _items.AddRange(items);
        RecalculateLayout();
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        RecalculateLayout();
    }

    private void RecalculateLayout()
    {
        _tabRects.Clear();
        _closeRects.Clear();

        float sc = GraphicsExt.DpiScale(this);
        float leftPad = (IsIncognito ? 116f : 10f) * sc;
        float plusSize = 28f * sc;
        float rightReserve = plusSize + 18f * sc;
        float avail = Math.Max(80f, Width - leftPad - rightReserve);

        float gap = 4f * sc;
        int pinnedCount = _items.Count(x => x.Pinned);
        int normalCount = _items.Count - pinnedCount;
        float pinnedW = 48f * sc;
        float pinnedTotalW = pinnedCount > 0 ? pinnedCount * (pinnedW + gap) : 0f;
        float availNormal = Math.Max(60f, avail - pinnedTotalW);

        float tabW = normalCount == 0
            ? 180f * sc
            : Math.Clamp((availNormal - gap * Math.Max(0, normalCount - 1)) / normalCount, 96f * sc, 215f * sc);
        float tabH = Height - 6f * sc;
        float y = 6f * sc;
        float x = leftPad;

        for (int i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            float w = item.Pinned ? pinnedW : tabW;
            var r = new RectangleF(x, y, w, tabH);
            _tabRects.Add(r);
            float cSz = 18f * sc;
            _closeRects.Add(item.Pinned
                ? RectangleF.Empty
                : new RectangleF(r.Right - cSz - 6f * sc, r.Y + (r.Height - cSz) / 2f, cSz, cSz));
            x += w + gap;
        }

        _plusRect = new RectangleF(x + 2f * sc, y + (tabH - plusSize) / 2f, plusSize, plusSize);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int newTab = -1, newClose = -1;
        for (int i = 0; i < _tabRects.Count; i++)
        {
            if (!_closeRects[i].IsEmpty && _closeRects[i].Contains(e.Location)) { newTab = i; newClose = i; break; }
            if (_tabRects[i].Contains(e.Location)) { newTab = i; break; }
        }
        bool newPlus = _plusRect.Contains(e.Location);

        if (newTab != _lastTipTab)
        {
            _lastTipTab = newTab;
            _tip.SetToolTip(this, newTab >= 0 && newTab < _items.Count ? _items[newTab].Title : (newPlus ? "Yeni Sekme (Ctrl+T)" : ""));
        }

        if (newTab != _hoverTab || newClose != _hoverClose || newPlus != _hoverPlus)
        {
            _hoverTab = newTab;
            _hoverClose = newClose;
            _hoverPlus = newPlus;
            Cursor = (newTab >= 0 || newPlus) ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hoverTab = -1;
        _hoverClose = -1;
        _hoverPlus = false;
        Cursor = Cursors.Default;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && _plusRect.Contains(e.Location))
        {
            NewTabClicked?.Invoke();
            return;
        }

        for (int i = 0; i < _tabRects.Count; i++)
        {
            if (!_tabRects[i].Contains(e.Location)) continue;
            var item = _items[i];

            if ((e.Button == MouseButtons.Middle && !item.Pinned) ||
                (e.Button == MouseButtons.Left && !_closeRects[i].IsEmpty && _closeRects[i].Contains(e.Location)))
                TabClosed?.Invoke(item.Id);
            else if (e.Button == MouseButtons.Left)
                TabSelected?.Invoke(item.Id);
            else if (e.Button == MouseButtons.Right)
                TabRightClicked?.Invoke(item.Id, PointToScreen(e.Location));
            return;
        }

        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        using (var bg = new SolidBrush(Palette.SurfaceBg))
            g.FillRectangle(bg, ClientRectangle);

        using (var sep = new Pen(Palette.Border, 1f))
            g.DrawLine(sep, 0, Height - 1, Width, Height - 1);

        float sc = GraphicsExt.DpiScale(this);

        if (IsIncognito)
        {
            var badge = new RectangleF(8f * sc, 7f * sc, 100f * sc, Height - 12f * sc);
            using var gp = GraphicsExt.CreateRoundedRect(badge, badge.Height / 2f);
            using var br = new SolidBrush(Palette.ElevatedBg);
            g.FillPath(br, gp);
            IconPainter.Draw(g, VectorIcon.Incognito, new RectangleF(badge.X + 8f * sc, badge.Y + 4f * sc, 15f * sc, 15f * sc), Palette.Accent, 1.5f);
            TextRenderer.DrawText(g, "Gizli Mod", new Font(Font.FontFamily, 8.25f, FontStyle.Bold),
                new Rectangle((int)(badge.X + 26f * sc), (int)badge.Y, (int)(badge.Width - 28f * sc), (int)badge.Height),
                Palette.Accent, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        for (int i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            var r = _tabRects[i];
            float rad = 8f * sc;

            using var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, rad * 2, rad * 2, 180, 90);
            path.AddArc(r.Right - rad * 2, r.Y, rad * 2, rad * 2, 270, 90);
            path.AddLine(r.Right, r.Bottom, r.X, r.Bottom);
            path.CloseFigure();

            Color tabBg = item.Active
                ? Palette.BaseBg
                : (_hoverTab == i ? Palette.HoverBg : Palette.ElevatedBg);
            using (var br = new SolidBrush(tabBg))
                g.FillPath(br, path);

            if (!string.IsNullOrEmpty(item.GroupName) && !item.GroupColor.IsEmpty)
            {
                var grpBar = new RectangleF(r.X + rad, r.Bottom - 2.5f * sc, Math.Max(4, r.Width - rad * 2), 2.5f * sc);
                using var grpBr = new SolidBrush(item.GroupColor);
                g.FillRectangle(grpBr, grpBar);
            }

            if (item.Active)
            {
                using var borderPen = new Pen(Palette.Border, 1f);
                g.DrawPath(borderPen, path);

                var topBar = new RectangleF(r.X + rad, r.Y, Math.Max(4, r.Width - rad * 2), 2.5f * sc);
                using var accBr = item.GroupColor.IsEmpty
                    ? (Brush)new LinearGradientBrush(topBar, Palette.Accent, Palette.AccentPurple, 0f)
                    : new SolidBrush(item.GroupColor);
                g.FillRectangle(accBr, topBar);

                using var cover = new Pen(Palette.BaseBg, 2f);
                g.DrawLine(cover, r.X + 1, Height - 1, r.Right - 1, Height - 1);
            }

            float iconSz = 14f * sc;
            VectorIcon glyph = item.Loading ? VectorIcon.Reload
                : (item.Sleeping || item.DeepUnloaded) ? VectorIcon.Sleep
                : item.Pinned ? VectorIcon.Pin
                : VectorIcon.Globe;
            Color glyphColor = item.Loading ? Palette.Accent
                : (item.Sleeping || item.DeepUnloaded) ? Palette.AccentPurple
                : (item.Active || item.Pinned ? Palette.Accent : Palette.TextMuted);

            if (item.Pinned)
            {
                float px = (item.PlayingAudio || item.Muted) ? r.X + 9f * sc : r.X + (r.Width - iconSz) / 2f;
                var pinRect = new RectangleF(px, r.Y + (r.Height - iconSz) / 2f, iconSz, iconSz);
                if (!item.Loading && item.Favicon is not null)
                    g.DrawImage(item.Favicon, pinRect);
                else
                    IconPainter.Draw(g, glyph, pinRect, glyphColor, 1.5f);
                if (item.PlayingAudio || item.Muted)
                {
                    float aSz = 11f * sc;
                    IconPainter.Draw(g, item.Muted ? VectorIcon.VolumeOff : VectorIcon.VolumeOn,
                        new RectangleF(r.Right - aSz - 7f * sc, r.Y + (r.Height - aSz) / 2f, aSz, aSz),
                        item.Muted ? Palette.Red : Palette.Accent, 1.4f);
                }
                continue;
            }

            var iconRect = new RectangleF(r.X + 10f * sc, r.Y + (r.Height - iconSz) / 2f, iconSz, iconSz);
            if (!item.Loading && !item.Sleeping && !item.DeepUnloaded && item.Favicon is not null)
                g.DrawImage(item.Favicon, iconRect);
            else
                IconPainter.Draw(g, glyph, iconRect, glyphColor, 1.45f);

            float rightStopX = _closeRects[i].X;
            if (item.PlayingAudio || item.Muted)
            {
                float aSz = 12f * sc;
                float ax = _closeRects[i].X - aSz - 4f * sc;
                IconPainter.Draw(g, item.Muted ? VectorIcon.VolumeOff : VectorIcon.VolumeOn,
                    new RectangleF(ax, r.Y + (r.Height - aSz) / 2f, aSz, aSz),
                    item.Muted ? Palette.Red : Palette.Accent, 1.4f);
                rightStopX = ax;
            }

            var titleRect = new Rectangle(
                (int)(iconRect.Right + 6f * sc),
                (int)r.Y,
                Math.Max(10, (int)(rightStopX - iconRect.Right - 8f * sc)),
                (int)r.Height);
            using var titleFont = new Font(Font.FontFamily, Font.Size, item.Active ? FontStyle.Bold : FontStyle.Regular);
            TextRenderer.DrawText(g, item.Title, titleFont, titleRect,
                item.Active ? Palette.TextPrimary : Palette.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            var cr = _closeRects[i];
            if (_hoverClose == i)
            {
                using var cbg = new SolidBrush(Color.FromArgb(65, Palette.Red));
                g.FillEllipse(cbg, cr);
            }
            float pad = 4.2f * sc;
            IconPainter.Draw(g, VectorIcon.Close,
                new RectangleF(cr.X + pad, cr.Y + pad, cr.Width - pad * 2, cr.Height - pad * 2),
                _hoverClose == i ? Palette.Red : Palette.TextMuted, 1.45f);
        }

        if (_hoverPlus)
        {
            using var pbg = new SolidBrush(Palette.HoverBg);
            g.FillEllipse(pbg, _plusRect);
        }
        float ppad = 7f * sc;
        IconPainter.Draw(g, VectorIcon.Plus,
            new RectangleF(_plusRect.X + ppad, _plusRect.Y + ppad, _plusRect.Width - ppad * 2, _plusRect.Height - ppad * 2),
            _hoverPlus ? Palette.Accent : Palette.TextSecondary, 1.75f);
    }
}

public sealed class ModernMenuRenderer : ToolStripProfessionalRenderer
{
    private readonly ThemePalette _p;

    public ModernMenuRenderer(ThemePalette palette) : base(new PaletteColorTable(palette))
    {
        _p = palette;
        RoundedEdges = true;
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? _p.TextPrimary : _p.TextMuted;
        base.OnRenderItemText(e);
    }

    private sealed class PaletteColorTable : ProfessionalColorTable
    {
        private readonly ThemePalette _p;
        public PaletteColorTable(ThemePalette p) => _p = p;
        public override Color ToolStripDropDownBackground => _p.SurfaceBg;
        public override Color MenuBorder => _p.Border;
        public override Color MenuItemBorder => _p.HoverBg;
        public override Color MenuItemSelected => _p.HoverBg;
        public override Color MenuItemSelectedGradientBegin => _p.HoverBg;
        public override Color MenuItemSelectedGradientEnd => _p.HoverBg;
        public override Color ImageMarginGradientBegin => _p.SurfaceBg;
        public override Color ImageMarginGradientMiddle => _p.SurfaceBg;
        public override Color ImageMarginGradientEnd => _p.SurfaceBg;
        public override Color SeparatorDark => _p.Border;
        public override Color SeparatorLight => _p.Border;
    }
}
