using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WindowsFormsApp1
{
    /// <summary>编辑器配色（对照参考截图：浅色窗口框架 + 深色编辑区）</summary>
    internal static class Theme
    {
        public static readonly Color Accent = Color.FromArgb(19, 122, 203);
        public static readonly Color WindowBg = Color.FromArgb(242, 242, 242);
        public static readonly Color WindowBorder = Color.FromArgb(190, 190, 190);
        public static readonly Color TitleText = Color.FromArgb(28, 28, 28);
        public static readonly Color TitleButtonHover = Color.FromArgb(228, 228, 228);
        public static readonly Color MenuText = Color.FromArgb(32, 32, 32);
        public static readonly Color MenuDisabled = Color.FromArgb(150, 150, 150);
        public static readonly Color MenuHover = Color.FromArgb(220, 235, 248);
        public static readonly Color MenuActive = Color.FromArgb(206, 229, 246);
        public static readonly Color MenuActiveText = Color.FromArgb(11, 95, 165);
        public static readonly Color MenuSeparator = Color.FromArgb(224, 224, 224);
        public static readonly Color MenuBorder = Color.FromArgb(178, 178, 178);

        public static readonly Color ToolbarBg = Color.FromArgb(31, 31, 31);
        public static readonly Color ToolbarIcon = Color.FromArgb(200, 200, 200);
        public static readonly Color ToolbarIconDim = Color.FromArgb(120, 120, 120);
        public static readonly Color ToolbarHover = Color.FromArgb(52, 52, 52);

        public static readonly Color SceneToolBg = Color.FromArgb(42, 42, 42);
        public static readonly Color SceneToolText = Color.FromArgb(190, 190, 190);
        public static readonly Color ChipBg = Color.FromArgb(58, 58, 58);
        public static readonly Color ChipBorder = Color.FromArgb(72, 72, 72);
        public static readonly Color ChipText = Color.FromArgb(214, 214, 214);
        public static readonly Color ChipActive = Color.FromArgb(44, 111, 184);

        public static readonly Color SceneBg = Color.FromArgb(56, 56, 56);
        public static readonly Color GridMinor = Color.FromArgb(65, 65, 65);
        public static readonly Color GridMajor = Color.FromArgb(78, 78, 78);
        public static readonly Color CameraFrame = Color.FromArgb(238, 238, 238);

        public static readonly Color DockTabBar = Color.FromArgb(32, 32, 32);
        public static readonly Color DockTabHover = Color.FromArgb(48, 48, 48);
        public static readonly Color DockTabActive = Color.FromArgb(56, 56, 56);
        public static readonly Color DockTabText = Color.FromArgb(168, 168, 168);
        public static readonly Color DockTabTextActive = Color.FromArgb(232, 232, 232);

        public static readonly Color PanelBg = Color.FromArgb(56, 56, 56);
        public static readonly Color PanelBgDark = Color.FromArgb(45, 45, 45);
        public static readonly Color Divider = Color.FromArgb(38, 38, 38);
        public static readonly Color TreeText = Color.FromArgb(205, 205, 205);
        public static readonly Color TreeHeader = Color.FromArgb(228, 228, 228);
        public static readonly Color TreeSelected = Color.FromArgb(44, 93, 135);
        public static readonly Color TreeHover = Color.FromArgb(66, 66, 66);
        public static readonly Color Breadcrumb = Color.FromArgb(200, 200, 200);
        public static readonly Color BreadcrumbDim = Color.FromArgb(160, 160, 160);
        public static readonly Color SearchBg = Color.FromArgb(43, 43, 43);
        public static readonly Color SearchBorder = Color.FromArgb(30, 30, 30);
        public static readonly Color ScrollTrack = Color.FromArgb(43, 43, 43);
        public static readonly Color ScrollThumb = Color.FromArgb(95, 95, 95);
        public static readonly Color FolderIcon = Color.FromArgb(180, 195, 208);
        public static readonly Color ScriptIcon = Color.FromArgb(112, 178, 112);
        public static readonly Color StarIcon = Color.FromArgb(200, 200, 200);

        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = radius * 2f;
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, RectangleF r, float radius, Color color)
        {
            using (var p = RoundRect(r, radius))
            using (var b = new SolidBrush(color))
                g.FillPath(b, p);
        }

        public static void DrawRound(Graphics g, RectangleF r, float radius, Color color, float width = 1f)
        {
            using (var p = RoundRect(r, radius))
            using (var pen = new Pen(color, width))
                g.DrawPath(pen, p);
        }
    }

    internal enum IconKind
    {
        None, Min, Max, Restore, Close, Play, Pause, Step, Reload, Search, Layers, MoreV, MoreH,
        ChevronDown, ChevronRight, ChevronLeft, Hand, Move, Rotate, Scale, Rect, Transform,
        Avatar, Notify, Pivot, Globe, Magnet, GridSnap, Compass, Help, Frame, Lock, Eye, Star,
        Folder, FolderOpen, Script, SceneFile, Package, Console, Hierarchy, Info, Plus, Sort,
        GridView, ListView, Copy, Check, Sphere, Cube, Prefab, Light, Camera, Dot, Bell, Tag, Audio,
        Texture, Animation, Animator, Shader, Model
    }

    /// <summary>GDI+ 矢量图标（不依赖任何图片资源）</summary>
    internal static class Icons
    {
        private static readonly Font GlyphFont = new Font("Segoe UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point);

        public static void Draw(Graphics g, IconKind kind, RectangleF r, Color color)
        {
            if (kind == IconKind.None) return;

            float size = Math.Min(r.Width, r.Height);
            float cx = r.X + r.Width / 2f;
            float cy = r.Y + r.Height / 2f;
            var box = new RectangleF(cx - size / 2f, cy - size / 2f, size, size);

            using (var pen = new Pen(color, Math.Max(1f, size / 12f)))
            using (var brush = new SolidBrush(color))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;

                switch (kind)
                {
                    case IconKind.Min:
                        g.DrawLine(pen, box.X + size * 0.22f, cy, box.Right - size * 0.22f, cy);
                        break;
                    case IconKind.Max:
                        g.DrawRectangle(pen, box.X + size * 0.24f, box.Y + size * 0.24f, size * 0.52f, size * 0.52f);
                        break;
                    case IconKind.Restore:
                        g.DrawRectangle(pen, box.X + size * 0.24f, box.Y + size * 0.32f, size * 0.4f, size * 0.4f);
                        g.DrawLine(pen, box.X + size * 0.36f, box.Y + size * 0.32f, box.X + size * 0.36f, box.Y + size * 0.24f);
                        g.DrawLine(pen, box.X + size * 0.36f, box.Y + size * 0.24f, box.X + size * 0.76f, box.Y + size * 0.24f);
                        g.DrawLine(pen, box.X + size * 0.76f, box.Y + size * 0.24f, box.X + size * 0.76f, box.Y + size * 0.64f);
                        g.DrawLine(pen, box.X + size * 0.64f, box.Y + size * 0.64f, box.X + size * 0.76f, box.Y + size * 0.64f);
                        break;
                    case IconKind.Close:
                        g.DrawLine(pen, box.X + size * 0.26f, box.Y + size * 0.26f, box.Right - size * 0.26f, box.Bottom - size * 0.26f);
                        g.DrawLine(pen, box.Right - size * 0.26f, box.Y + size * 0.26f, box.X + size * 0.26f, box.Bottom - size * 0.26f);
                        break;
                    case IconKind.Play:
                        g.FillPolygon(brush, new[]
                        {
                            new PointF(box.X + size * 0.3f, box.Y + size * 0.18f),
                            new PointF(box.X + size * 0.3f, box.Bottom - size * 0.18f),
                            new PointF(box.Right - size * 0.2f, cy)
                        });
                        break;
                    case IconKind.Pause:
                        g.FillRectangle(brush, box.X + size * 0.28f, box.Y + size * 0.2f, size * 0.16f, size * 0.6f);
                        g.FillRectangle(brush, box.X + size * 0.56f, box.Y + size * 0.2f, size * 0.16f, size * 0.6f);
                        break;
                    case IconKind.Step:
                        g.FillPolygon(brush, new[]
                        {
                            new PointF(box.X + size * 0.22f, box.Y + size * 0.2f),
                            new PointF(box.X + size * 0.22f, box.Bottom - size * 0.2f),
                            new PointF(box.X + size * 0.68f, cy)
                        });
                        g.FillRectangle(brush, box.X + size * 0.72f, box.Y + size * 0.2f, size * 0.1f, size * 0.6f);
                        break;
                    case IconKind.Reload:
                        g.DrawArc(pen, box.X + size * 0.2f, box.Y + size * 0.2f, size * 0.6f, size * 0.6f, -50, 290);
                        g.FillPolygon(brush, new[]
                        {
                            new PointF(box.X + size * 0.5f, box.Y + size * 0.08f),
                            new PointF(box.X + size * 0.72f, box.Y + size * 0.22f),
                            new PointF(box.X + size * 0.52f, box.Y + size * 0.32f)
                        });
                        break;
                    case IconKind.Search:
                        g.DrawEllipse(pen, box.X + size * 0.18f, box.Y + size * 0.18f, size * 0.48f, size * 0.48f);
                        g.DrawLine(pen, box.X + size * 0.62f, box.Y + size * 0.62f, box.Right - size * 0.14f, box.Bottom - size * 0.14f);
                        break;
                    case IconKind.Layers:
                        g.DrawPolygon(pen, new[]
                        {
                            new PointF(cx, box.Y + size * 0.12f),
                            new PointF(box.Right - size * 0.1f, box.Y + size * 0.36f),
                            new PointF(cx, box.Y + size * 0.6f),
                            new PointF(box.X + size * 0.1f, box.Y + size * 0.36f)
                        });
                        g.DrawLine(pen, box.X + size * 0.1f, box.Y + size * 0.54f, cx, box.Y + size * 0.78f);
                        g.DrawLine(pen, cx, box.Y + size * 0.78f, box.Right - size * 0.1f, box.Y + size * 0.54f);
                        break;
                    case IconKind.MoreV:
                        for (int i = -1; i <= 1; i++)
                            g.FillEllipse(brush, cx - size * 0.07f, cy + i * size * 0.26f - size * 0.07f, size * 0.14f, size * 0.14f);
                        break;
                    case IconKind.MoreH:
                        for (int i = -1; i <= 1; i++)
                            g.FillEllipse(brush, cx + i * size * 0.26f - size * 0.07f, cy - size * 0.07f, size * 0.14f, size * 0.14f);
                        break;
                    case IconKind.ChevronDown:
                        g.DrawLines(pen, new[]
                        {
                            new PointF(box.X + size * 0.28f, box.Y + size * 0.4f),
                            new PointF(cx, box.Y + size * 0.62f),
                            new PointF(box.Right - size * 0.28f, box.Y + size * 0.4f)
                        });
                        break;
                    case IconKind.ChevronRight:
                        g.DrawLines(pen, new[]
                        {
                            new PointF(box.X + size * 0.4f, box.Y + size * 0.26f),
                            new PointF(box.X + size * 0.62f, cy),
                            new PointF(box.X + size * 0.4f, box.Bottom - size * 0.26f)
                        });
                        break;
                    case IconKind.ChevronLeft:
                        g.DrawLines(pen, new[]
                        {
                            new PointF(box.X + size * 0.6f, box.Y + size * 0.26f),
                            new PointF(box.X + size * 0.38f, cy),
                            new PointF(box.X + size * 0.6f, box.Bottom - size * 0.26f)
                        });
                        break;
                    case IconKind.Hand:
                        g.DrawArc(pen, box.X + size * 0.26f, box.Y + size * 0.42f, size * 0.48f, size * 0.42f, 10, 160);
                        g.DrawLine(pen, box.X + size * 0.3f, box.Y + size * 0.55f, box.X + size * 0.3f, box.Y + size * 0.36f);
                        g.DrawLine(pen, box.X + size * 0.42f, box.Y + size * 0.5f, box.X + size * 0.42f, box.Y + size * 0.22f);
                        g.DrawLine(pen, box.X + size * 0.54f, box.Y + size * 0.5f, box.X + size * 0.54f, box.Y + size * 0.18f);
                        g.DrawLine(pen, box.X + size * 0.66f, box.Y + size * 0.52f, box.X + size * 0.66f, box.Y + size * 0.28f);
                        break;
                    case IconKind.Move:
                        g.DrawLine(pen, box.X + size * 0.2f, cy, box.Right - size * 0.2f, cy);
                        g.DrawLine(pen, cx, box.Y + size * 0.2f, cx, box.Bottom - size * 0.2f);
                        DrawArrowHead(g, brush, new PointF(box.Right - size * 0.13f, cy), 1);
                        DrawArrowHead(g, brush, new PointF(box.X + size * 0.13f, cy), 3);
                        DrawArrowHead(g, brush, new PointF(cx, box.Y + size * 0.13f), 0);
                        DrawArrowHead(g, brush, new PointF(cx, box.Bottom - size * 0.13f), 2);
                        break;
                    case IconKind.Rotate:
                        g.DrawArc(pen, box.X + size * 0.2f, box.Y + size * 0.2f, size * 0.6f, size * 0.6f, 20, 290);
                        g.FillPolygon(brush, new[]
                        {
                            new PointF(box.X + size * 0.82f, box.Y + size * 0.22f),
                            new PointF(box.X + size * 0.66f, box.Y + size * 0.5f),
                            new PointF(box.X + size * 0.94f, box.Y + size * 0.5f)
                        });
                        g.FillEllipse(brush, cx - size * 0.1f, cy - size * 0.1f, size * 0.2f, size * 0.2f);
                        break;
                    case IconKind.Scale:
                        g.DrawRectangle(pen, box.X + size * 0.2f, box.Y + size * 0.2f, size * 0.34f, size * 0.34f);
                        g.DrawLine(pen, box.X + size * 0.54f, box.Y + size * 0.54f, box.Right - size * 0.16f, box.Bottom - size * 0.16f);
                        g.FillRectangle(brush, box.Right - size * 0.22f, box.Bottom - size * 0.22f, size * 0.16f, size * 0.16f);
                        break;
                    case IconKind.Rect:
                        using (var dp = new Pen(color, Math.Max(1f, size / 14f)) { DashStyle = DashStyle.Dash, DashPattern = new[] { 2f, 1.6f } })
                            g.DrawRectangle(dp, box.X + size * 0.2f, box.Y + size * 0.2f, size * 0.6f, size * 0.6f);
                        break;
                    case IconKind.Transform:
                        g.DrawRectangle(pen, box.X + size * 0.28f, box.Y + size * 0.28f, size * 0.44f, size * 0.44f);
                        foreach (var pt in new[]
                        {
                            new PointF(box.X + size * 0.28f, box.Y + size * 0.28f),
                            new PointF(box.Right - size * 0.28f, box.Y + size * 0.28f),
                            new PointF(box.Right - size * 0.28f, box.Bottom - size * 0.28f),
                            new PointF(box.X + size * 0.28f, box.Bottom - size * 0.28f)
                        })
                            g.FillRectangle(brush, pt.X - size * 0.07f, pt.Y - size * 0.07f, size * 0.14f, size * 0.14f);
                        break;
                    case IconKind.Avatar:
                        g.DrawEllipse(pen, cx - size * 0.18f, box.Y + size * 0.18f, size * 0.36f, size * 0.36f);
                        g.DrawArc(pen, box.X + size * 0.18f, box.Y + size * 0.56f, size * 0.64f, size * 0.5f, 180, 180);
                        break;
                    case IconKind.Notify:
                    case IconKind.Bell:
                        g.DrawArc(pen, box.X + size * 0.26f, box.Y + size * 0.2f, size * 0.48f, size * 0.48f, 185, 170);
                        g.DrawLine(pen, box.X + size * 0.24f, box.Y + size * 0.5f, box.X + size * 0.24f, box.Y + size * 0.66f);
                        g.DrawLine(pen, box.Right - size * 0.24f, box.Y + size * 0.5f, box.Right - size * 0.24f, box.Y + size * 0.66f);
                        g.DrawLine(pen, box.X + size * 0.18f, box.Y + size * 0.68f, box.Right - size * 0.18f, box.Y + size * 0.68f);
                        g.DrawArc(pen, cx - size * 0.09f, box.Y + size * 0.7f, size * 0.18f, size * 0.16f, 0, 180);
                        break;
                    case IconKind.Pivot:
                        g.DrawEllipse(pen, cx - size * 0.2f, cy - size * 0.2f, size * 0.4f, size * 0.4f);
                        g.FillEllipse(brush, cx - size * 0.07f, cy - size * 0.07f, size * 0.14f, size * 0.14f);
                        break;
                    case IconKind.Globe:
                        g.DrawEllipse(pen, box.X + size * 0.18f, box.Y + size * 0.18f, size * 0.64f, size * 0.64f);
                        g.DrawEllipse(pen, cx - size * 0.16f, box.Y + size * 0.18f, size * 0.32f, size * 0.64f);
                        g.DrawLine(pen, box.X + size * 0.18f, cy, box.Right - size * 0.18f, cy);
                        break;
                    case IconKind.Magnet:
                        g.DrawArc(pen, box.X + size * 0.22f, box.Y + size * 0.16f, size * 0.56f, size * 0.56f, 0, 180);
                        g.DrawLine(pen, box.X + size * 0.22f, cy, box.X + size * 0.22f, box.Bottom - size * 0.2f);
                        g.DrawLine(pen, box.Right - size * 0.22f, cy, box.Right - size * 0.22f, box.Bottom - size * 0.2f);
                        g.DrawLine(pen, box.X + size * 0.14f, box.Bottom - size * 0.2f, box.X + size * 0.3f, box.Bottom - size * 0.2f);
                        g.DrawLine(pen, box.Right - size * 0.3f, box.Bottom - size * 0.2f, box.Right - size * 0.14f, box.Bottom - size * 0.2f);
                        break;
                    case IconKind.GridSnap:
                        for (int i = 0; i < 3; i++)
                            for (int j = 0; j < 3; j++)
                                g.FillRectangle(brush, box.X + size * (0.2f + i * 0.26f), box.Y + size * (0.2f + j * 0.26f), size * 0.12f, size * 0.12f);
                        break;
                    case IconKind.Compass:
                        g.DrawEllipse(pen, box.X + size * 0.18f, box.Y + size * 0.18f, size * 0.64f, size * 0.64f);
                        g.FillPolygon(brush, new[]
                        {
                            new PointF(box.X + size * 0.38f, box.Bottom - size * 0.36f),
                            new PointF(box.X + size * 0.64f, box.Y + size * 0.34f),
                            new PointF(box.X + size * 0.44f, box.Y + size * 0.5f)
                        });
                        break;
                    case IconKind.Help:
                        g.DrawEllipse(pen, box.X + size * 0.16f, box.Y + size * 0.16f, size * 0.68f, size * 0.68f);
                        TextRenderer.DrawText(g, "?", GlyphFont, Rectangle.Round(box), color,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        break;
                    case IconKind.Frame:
                        g.DrawLine(pen, box.X + size * 0.2f, box.Y + size * 0.2f, box.X + size * 0.4f, box.Y + size * 0.2f);
                        g.DrawLine(pen, box.X + size * 0.2f, box.Y + size * 0.2f, box.X + size * 0.2f, box.Y + size * 0.4f);
                        g.DrawLine(pen, box.Right - size * 0.2f, box.Y + size * 0.2f, box.Right - size * 0.4f, box.Y + size * 0.2f);
                        g.DrawLine(pen, box.Right - size * 0.2f, box.Y + size * 0.2f, box.Right - size * 0.2f, box.Y + size * 0.4f);
                        g.DrawLine(pen, box.X + size * 0.2f, box.Bottom - size * 0.2f, box.X + size * 0.4f, box.Bottom - size * 0.2f);
                        g.DrawLine(pen, box.X + size * 0.2f, box.Bottom - size * 0.2f, box.X + size * 0.2f, box.Bottom - size * 0.4f);
                        g.DrawLine(pen, box.Right - size * 0.2f, box.Bottom - size * 0.2f, box.Right - size * 0.4f, box.Bottom - size * 0.2f);
                        g.DrawLine(pen, box.Right - size * 0.2f, box.Bottom - size * 0.2f, box.Right - size * 0.2f, box.Bottom - size * 0.4f);
                        break;
                    case IconKind.Lock:
                        g.DrawRectangle(pen, box.X + size * 0.26f, box.Y + size * 0.46f, size * 0.48f, size * 0.36f);
                        g.DrawArc(pen, box.X + size * 0.34f, box.Y + size * 0.18f, size * 0.32f, size * 0.36f, 180, 180);
                        break;
                    case IconKind.Eye:
                        g.DrawArc(pen, box.X + size * 0.12f, box.Y + size * 0.26f, size * 0.76f, size * 0.48f, 200, 140);
                        g.DrawArc(pen, box.X + size * 0.12f, box.Y + size * 0.26f, size * 0.76f, size * 0.48f, 20, 140);
                        g.FillEllipse(brush, cx - size * 0.1f, cy - size * 0.1f, size * 0.2f, size * 0.2f);
                        break;
                    case IconKind.Star:
                        using (var star = StarPath(box))
                            g.DrawPath(pen, star);
                        break;
                    case IconKind.Folder:
                        using (var folder = FolderPath(box, false))
                            g.DrawPath(pen, folder);
                        break;
                    case IconKind.FolderOpen:
                        using (var folderOpen = FolderPath(box, true))
                            g.DrawPath(pen, folderOpen);
                        break;
                    case IconKind.Script:
                    case IconKind.SceneFile:
                        DrawPage(g, box, color);
                        break;
                    case IconKind.Package:
                        g.DrawRectangle(pen, box.X + size * 0.24f, box.Y + size * 0.3f, size * 0.52f, size * 0.44f);
                        g.DrawLine(pen, box.X + size * 0.24f, box.Y + size * 0.3f, cx, box.Y + size * 0.16f);
                        g.DrawLine(pen, box.Right - size * 0.24f, box.Y + size * 0.3f, cx, box.Y + size * 0.16f);
                        g.DrawLine(pen, cx, box.Y + size * 0.16f, cx, box.Y + size * 0.46f);
                        break;
                    case IconKind.Console:
                        g.DrawRectangle(pen, box.X + size * 0.14f, box.Y + size * 0.2f, size * 0.72f, size * 0.6f);
                        g.DrawLines(pen, new[]
                        {
                            new PointF(box.X + size * 0.28f, box.Y + size * 0.36f),
                            new PointF(box.X + size * 0.42f, box.Y + size * 0.48f),
                            new PointF(box.X + size * 0.28f, box.Y + size * 0.6f)
                        });
                        g.DrawLine(pen, box.X + size * 0.52f, box.Y + size * 0.62f, box.X + size * 0.72f, box.Y + size * 0.62f);
                        break;
                    case IconKind.Hierarchy:
                        g.DrawLine(pen, box.X + size * 0.2f, box.Y + size * 0.3f, box.X + size * 0.8f, box.Y + size * 0.3f);
                        g.DrawLine(pen, box.X + size * 0.32f, box.Y + size * 0.5f, box.X + size * 0.8f, box.Y + size * 0.5f);
                        g.DrawLine(pen, box.X + size * 0.44f, box.Y + size * 0.7f, box.X + size * 0.8f, box.Y + size * 0.7f);
                        break;
                    case IconKind.Info:
                        g.DrawEllipse(pen, box.X + size * 0.16f, box.Y + size * 0.16f, size * 0.68f, size * 0.68f);
                        g.FillEllipse(brush, cx - size * 0.05f, box.Y + size * 0.3f, size * 0.1f, size * 0.1f);
                        g.DrawLine(pen, cx, box.Y + size * 0.44f, cx, box.Y + size * 0.7f);
                        break;
                    case IconKind.Plus:
                        g.DrawLine(pen, cx, box.Y + size * 0.24f, cx, box.Bottom - size * 0.24f);
                        g.DrawLine(pen, box.X + size * 0.24f, cy, box.Right - size * 0.24f, cy);
                        break;
                    case IconKind.Sort:
                        g.DrawLine(pen, box.X + size * 0.3f, box.Y + size * 0.2f, box.Right - size * 0.3f, box.Y + size * 0.2f);
                        g.DrawLine(pen, box.X + size * 0.3f, cy, box.Right - size * 0.4f, cy);
                        g.DrawLine(pen, box.X + size * 0.3f, box.Bottom - size * 0.2f, cx, box.Bottom - size * 0.2f);
                        break;
                    case IconKind.GridView:
                        g.DrawRectangle(pen, box.X + size * 0.18f, box.Y + size * 0.18f, size * 0.28f, size * 0.28f);
                        g.DrawRectangle(pen, box.X + size * 0.54f, box.Y + size * 0.18f, size * 0.28f, size * 0.28f);
                        g.DrawRectangle(pen, box.X + size * 0.18f, box.Y + size * 0.54f, size * 0.28f, size * 0.28f);
                        g.DrawRectangle(pen, box.X + size * 0.54f, box.Y + size * 0.54f, size * 0.28f, size * 0.28f);
                        break;
                    case IconKind.ListView:
                        g.DrawRectangle(pen, box.X + size * 0.18f, box.Y + size * 0.2f, size * 0.64f, size * 0.16f);
                        g.DrawRectangle(pen, box.X + size * 0.18f, box.Y + size * 0.42f, size * 0.64f, size * 0.16f);
                        g.DrawRectangle(pen, box.X + size * 0.18f, box.Y + size * 0.64f, size * 0.64f, size * 0.16f);
                        break;
                    case IconKind.Copy:
                        g.DrawRectangle(pen, box.X + size * 0.18f, box.Y + size * 0.3f, size * 0.4f, size * 0.5f);
                        g.DrawRectangle(pen, box.X + size * 0.42f, box.Y + size * 0.18f, size * 0.4f, size * 0.5f);
                        break;
                    case IconKind.Check:
                        g.DrawLines(pen, new[]
                        {
                            new PointF(box.X + size * 0.2f, box.Y + size * 0.52f),
                            new PointF(box.X + size * 0.42f, box.Y + size * 0.72f),
                            new PointF(box.X + size * 0.82f, box.Y + size * 0.3f)
                        });
                        break;
                    case IconKind.Sphere:
                        g.DrawEllipse(pen, box.X + size * 0.18f, box.Y + size * 0.18f, size * 0.64f, size * 0.64f);
                        g.DrawArc(pen, box.X + size * 0.3f, box.Y + size * 0.26f, size * 0.4f, size * 0.4f, 200, 110);
                        break;
                    case IconKind.Cube:
                    case IconKind.Prefab:
                        DrawCube(g, pen, box);
                        break;
                    case IconKind.Light:
                        g.DrawEllipse(pen, cx - size * 0.18f, box.Y + size * 0.2f, size * 0.36f, size * 0.36f);
                        g.DrawRectangle(pen, cx - size * 0.12f, box.Y + size * 0.58f, size * 0.24f, size * 0.14f);
                        g.DrawLine(pen, cx - size * 0.12f, box.Y + size * 0.78f, cx + size * 0.12f, box.Y + size * 0.78f);
                        break;
                    case IconKind.Camera:
                        g.DrawRectangle(pen, box.X + size * 0.15f, box.Y + size * 0.3f, size * 0.5f, size * 0.4f);
                        g.FillPolygon(brush, new[]
                        {
                            new PointF(box.Right - size * 0.35f, box.Y + size * 0.4f),
                            new PointF(box.Right - size * 0.15f, box.Y + size * 0.32f),
                            new PointF(box.Right - size * 0.15f, box.Y + size * 0.68f),
                            new PointF(box.Right - size * 0.35f, box.Y + size * 0.6f)
                        });
                        break;
                    case IconKind.Dot:
                        g.FillEllipse(brush, cx - size * 0.14f, cy - size * 0.14f, size * 0.28f, size * 0.28f);
                        break;
                    case IconKind.Tag:
                        using (var tagPath = Theme.RoundRect(new RectangleF(box.X + size * 0.16f, box.Y + size * 0.16f, size * 0.68f, size * 0.5f), size * 0.08f))
                            g.DrawPath(pen, tagPath);
                        break;
                    case IconKind.Audio:
                        // 音符：左右两个符头 + 两根符干 + 顶部连梁
                        float headW = size * 0.26f, headH = size * 0.19f;
                        g.FillEllipse(brush, box.X + size * 0.14f, box.Bottom - size * 0.14f - headH, headW, headH);
                        g.FillEllipse(brush, box.X + size * 0.58f, box.Bottom - size * 0.22f - headH, headW, headH);
                        float stemW = Math.Max(1.4f, size * 0.07f);
                        g.FillRectangle(brush, box.X + size * 0.33f, box.Y + size * 0.14f, stemW, size * 0.64f);
                        g.FillRectangle(brush, box.X + size * 0.77f, box.Y + size * 0.06f, stemW, size * 0.64f);
                        g.FillPolygon(brush, new[]
                        {
                            new PointF(box.X + size * 0.33f, box.Y + size * 0.12f),
                            new PointF(box.X + size * 0.77f + stemW, box.Y + size * 0.04f),
                            new PointF(box.X + size * 0.77f + stemW, box.Y + size * 0.24f),
                            new PointF(box.X + size * 0.33f, box.Y + size * 0.32f)
                        });
                        break;
                    case IconKind.Texture:
                        // 相框 + 山形折线 + 太阳
                        g.DrawRectangle(pen, box.X + size * 0.16f, box.Y + size * 0.22f, size * 0.68f, size * 0.56f);
                        g.FillEllipse(brush, box.X + size * 0.26f, box.Y + size * 0.31f, size * 0.12f, size * 0.12f);
                        g.DrawLines(pen, new[]
                        {
                            new PointF(box.X + size * 0.2f, box.Y + size * 0.72f),
                            new PointF(box.X + size * 0.4f, box.Y + size * 0.5f),
                            new PointF(box.X + size * 0.56f, box.Y + size * 0.68f),
                            new PointF(box.X + size * 0.68f, box.Y + size * 0.56f),
                            new PointF(box.X + size * 0.8f, box.Y + size * 0.72f)
                        });
                        break;
                    case IconKind.Animation:
                        // 圆环 + 内部动画曲线
                        g.DrawEllipse(pen, box.X + size * 0.16f, box.Y + size * 0.16f, size * 0.68f, size * 0.68f);
                        g.DrawLines(pen, new[]
                        {
                            new PointF(box.X + size * 0.26f, box.Y + size * 0.6f),
                            new PointF(box.X + size * 0.4f, box.Y + size * 0.34f),
                            new PointF(box.X + size * 0.54f, box.Y + size * 0.62f),
                            new PointF(box.X + size * 0.72f, box.Y + size * 0.38f)
                        });
                        break;
                    case IconKind.Animator:
                        // 状态机：两个节点 + 连线 + 起点
                        g.DrawRectangle(pen, box.X + size * 0.14f, box.Y + size * 0.18f, size * 0.26f, size * 0.22f);
                        g.DrawRectangle(pen, box.X + size * 0.58f, box.Y + size * 0.58f, size * 0.28f, size * 0.24f);
                        g.DrawLine(pen, box.X + size * 0.4f, box.Y + size * 0.29f, box.X + size * 0.72f, box.Y + size * 0.58f);
                        g.FillEllipse(brush, box.X + size * 0.37f, box.Y + size * 0.255f, size * 0.07f, size * 0.07f);
                        break;
                    case IconKind.Shader:
                        // < / >
                        g.DrawLines(pen, new[]
                        {
                            new PointF(box.X + size * 0.34f, box.Y + size * 0.28f),
                            new PointF(box.X + size * 0.16f, box.Y + size * 0.5f),
                            new PointF(box.X + size * 0.34f, box.Y + size * 0.72f)
                        });
                        g.DrawLines(pen, new[]
                        {
                            new PointF(box.X + size * 0.66f, box.Y + size * 0.28f),
                            new PointF(box.X + size * 0.84f, box.Y + size * 0.5f),
                            new PointF(box.X + size * 0.66f, box.Y + size * 0.72f)
                        });
                        g.DrawLine(pen, box.X + size * 0.56f, box.Y + size * 0.22f, box.X + size * 0.44f, box.Y + size * 0.78f);
                        break;
                    case IconKind.Model:
                        // 网格模型：等轴测立方体 + 顶点
                        g.DrawPolygon(pen, new[]
                        {
                            new PointF(box.X + size * 0.5f, box.Y + size * 0.12f),
                            new PointF(box.X + size * 0.86f, box.Y + size * 0.32f),
                            new PointF(box.X + size * 0.86f, box.Y + size * 0.7f),
                            new PointF(box.X + size * 0.5f, box.Y + size * 0.9f),
                            new PointF(box.X + size * 0.14f, box.Y + size * 0.7f),
                            new PointF(box.X + size * 0.14f, box.Y + size * 0.32f)
                        });
                        g.DrawLine(pen, box.X + size * 0.5f, box.Y + size * 0.12f, box.X + size * 0.5f, box.Y + size * 0.5f);
                        g.DrawLine(pen, box.X + size * 0.14f, box.Y + size * 0.32f, box.X + size * 0.5f, box.Y + size * 0.5f);
                        g.DrawLine(pen, box.X + size * 0.86f, box.Y + size * 0.32f, box.X + size * 0.5f, box.Y + size * 0.5f);
                        g.DrawLine(pen, box.X + size * 0.5f, box.Y + size * 0.5f, box.X + size * 0.5f, box.Y + size * 0.9f);
                        g.FillEllipse(brush, box.X + size * 0.44f, box.Y + size * 0.44f, size * 0.12f, size * 0.12f);
                        break;
                }
            }
        }

        private static void DrawArrowHead(Graphics g, Brush brush, PointF tip, int dir)
        {
            float s = 5f;
            PointF[] pts;
            switch (dir)
            {
                case 0: pts = new[] { tip, new PointF(tip.X - s, tip.Y + s), new PointF(tip.X + s, tip.Y + s) }; break;
                case 1: pts = new[] { tip, new PointF(tip.X - s, tip.Y - s), new PointF(tip.X - s, tip.Y + s) }; break;
                case 2: pts = new[] { tip, new PointF(tip.X - s, tip.Y - s), new PointF(tip.X + s, tip.Y - s) }; break;
                default: pts = new[] { tip, new PointF(tip.X + s, tip.Y - s), new PointF(tip.X + s, tip.Y + s) }; break;
            }
            g.FillPolygon(brush, pts);
        }

        private static GraphicsPath StarPath(RectangleF r)
        {
            var p = new GraphicsPath();
            float cx = r.X + r.Width / 2f;
            float cy = r.Y + r.Height / 2f;
            float outer = Math.Min(r.Width, r.Height) * 0.44f;
            float inner = outer * 0.45f;
            var pts = new PointF[10];
            for (int i = 0; i < 10; i++)
            {
                double ang = -Math.PI / 2 + i * Math.PI / 5;
                float rad = (i % 2 == 0) ? outer : inner;
                pts[i] = new PointF(cx + (float)Math.Cos(ang) * rad, cy + (float)Math.Sin(ang) * rad);
            }
            p.AddPolygon(pts);
            return p;
        }

        private static GraphicsPath FolderPath(RectangleF r, bool open)
        {
            float w = r.Width, h = r.Height;
            float x = r.X + w * 0.12f, y = r.Y + h * 0.26f;
            float fw = w * 0.76f, fh = h * 0.5f;
            var p = new GraphicsPath();
            p.AddLine(x, y, x + fw * 0.32f, y);
            p.AddLine(x + fw * 0.32f, y, x + fw * 0.44f, y + fh * 0.2f);
            p.AddLine(x + fw * 0.44f, y + fh * 0.2f, x + fw, y + fh * 0.2f);
            p.AddLine(x + fw, y + fh * 0.2f, x + fw, y + fh);
            p.AddLine(x + fw, y + fh, x, y + fh);
            p.CloseFigure();
            if (open)
            {
                p.AddLine(x, y + fh * 0.5f, x + fw + w * 0.06f, y + fh * 0.5f);
                p.AddLine(x + fw + w * 0.06f, y + fh * 0.5f, x + fw - w * 0.06f, y + fh);
                p.AddLine(x + fw - w * 0.06f, y + fh, x, y + fh);
                p.CloseFigure();
            }
            return p;
        }

        private static void DrawPage(Graphics g, RectangleF box, Color color)
        {
            float s = box.Width;
            var page = new RectangleF(box.X + s * 0.22f, box.Y + s * 0.14f, s * 0.56f, s * 0.72f);
            using (var p = Theme.RoundRect(page, 2f))
            using (var b = new SolidBrush(Color.FromArgb(238, 238, 238)))
            using (var pen = new Pen(Color.FromArgb(190, 190, 190), 1f))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }
            TextRenderer.DrawText(g, "#", GlyphFont, new Rectangle((int)page.X, (int)page.Y + 2, (int)page.Width, (int)page.Height - 2),
                Theme.ScriptIcon, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        private static void DrawCube(Graphics g, Pen pen, RectangleF box)
        {
            float s = box.Width;
            float cx = box.X + s * 0.5f;
            float top = box.Y + s * 0.18f;
            float bottom = box.Y + s * 0.82f;
            float left = box.X + s * 0.18f;
            float right = box.X + s * 0.82f;
            float midY = box.Y + s * 0.5f;
            g.DrawPolygon(pen, new[]
            {
                new PointF(cx, top),
                new PointF(right, box.Y + s * 0.34f),
                new PointF(right, box.Y + s * 0.68f),
                new PointF(cx, bottom),
                new PointF(left, box.Y + s * 0.68f),
                new PointF(left, box.Y + s * 0.34f)
            });
            g.DrawLine(pen, left, box.Y + s * 0.34f, cx, midY);
            g.DrawLine(pen, right, box.Y + s * 0.34f, cx, midY);
            g.DrawLine(pen, cx, midY, cx, bottom);
        }

        /// <summary>工程面板里白底绿色 # 的脚本资源图标</summary>
        public static void DrawScriptAsset(Graphics g, RectangleF r)
        {
            using (var path = Theme.RoundRect(r, 4f))
            using (var b = new SolidBrush(Color.FromArgb(245, 245, 245)))
            using (var pen = new Pen(Color.FromArgb(205, 205, 205), 1f))
            {
                g.FillPath(b, path);
                g.DrawPath(pen, path);
            }
            using (var f = new Font("Consolas", r.Height * 0.42f, FontStyle.Bold, GraphicsUnit.Pixel))
                TextRenderer.DrawText(g, "#", f, Rectangle.Round(r), Color.FromArgb(90, 170, 90),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}
