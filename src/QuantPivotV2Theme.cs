using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace QuantPivot
{
    class Palette
    {
        public bool dark;
        public Color page, card, soft, side, ink, ink2, muted, line, strong, accent, accent2;
        public Color rise, fall, warn, tip, live;
        public Color accentSoft, riseSoft, fallSoft, warnSoft, liveSoft;
    }

    static class UiTheme
    {
        public const string FontName = "Microsoft YaHei UI";

        public static Color Hex(string hex)
        {
            try { return ColorTranslator.FromHtml(hex); }
            catch { return Color.Black; }
        }

        public static Color A(Color c, int alpha)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), c.R, c.G, c.B);
        }

        public static Color Mix(Color a, Color b, float t)
        {
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            return Color.FromArgb(
                (int)Math.Round(a.A + (b.A - a.A) * t),
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        public static bool SystemDark()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("AppsUseLightTheme");
                        if (v is int) return ((int)v) == 0;
                    }
                }
            }
            catch { }
            return false;
        }

        public static bool ResolveDark(AppConfig cfg)
        {
            string mode = cfg == null ? "system" : (cfg.theme ?? "system");
            if (mode == "dark") return true;
            if (mode == "light") return false;
            return SystemDark();
        }

        public static Palette Resolve(AppConfig cfg)
        {
            return Build(ResolveDark(cfg));
        }

        public static Palette Build(bool dark)
        {
            Palette p = new Palette();
            p.dark = dark;
            if (!dark)
            {
                p.page = Hex("#f8f8f6");
                p.card = Hex("#ffffff");
                p.soft = Hex("#f1f1ef");
                p.side = Hex("#f3f3f1");
                p.ink = Hex("#17171a");
                p.ink2 = Hex("#48484d");
                p.muted = Hex("#66666d");
                p.line = Color.FromArgb(19, 0, 0, 0);
                p.strong = Color.FromArgb(36, 0, 0, 0);
                p.accent = Hex("#3e63dd");
                p.accent2 = Hex("#6b8afd");
                p.rise = Hex("#d23f45");
                p.fall = Hex("#0f7f57");
                p.warn = Hex("#c98a00");
                p.tip = Hex("#1f2530");
                p.live = Hex("#12a150");
            }
            else
            {
                p.page = Hex("#0b0b0d");
                p.card = Hex("#141417");
                p.soft = Hex("#1c1c20");
                p.side = Hex("#101013");
                p.ink = Hex("#f3f3f5");
                p.ink2 = Hex("#c4c4ca");
                p.muted = Hex("#8c8c95");
                p.line = Color.FromArgb(20, 255, 255, 255);
                p.strong = Color.FromArgb(41, 255, 255, 255);
                p.accent = Hex("#7b96ff");
                p.accent2 = Hex("#a3b6ff");
                p.rise = Hex("#ff6b70");
                p.fall = Hex("#34c48b");
                p.warn = Hex("#f6b100");
                p.tip = Hex("#2a3548");
                p.live = Hex("#34c48b");
            }
            p.accentSoft = A(p.accent, dark ? 34 : 22);
            p.riseSoft = A(p.rise, dark ? 34 : 20);
            p.fallSoft = A(p.fall, dark ? 34 : 20);
            p.warnSoft = A(p.warn, dark ? 34 : 22);
            p.liveSoft = A(p.live, dark ? 34 : 20);
            return p;
        }

        public static string GroupColorKey(string group)
        {
            if (string.IsNullOrEmpty(group)) return "其他";
            return group;
        }
    }

    static class DrawKit
    {
        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float rad = Math.Min(radius, Math.Min(r.Width, r.Height) / 2f);
            if (rad <= 0.1f) { path.AddRectangle(r); return path; }
            float d = rad * 2f;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRound(Graphics g, RectangleF r, float radius, Color c)
        {
            using (GraphicsPath path = RoundRect(r, radius))
            using (SolidBrush b = new SolidBrush(c))
                g.FillPath(b, path);
        }

        public static void StrokeRound(Graphics g, RectangleF r, float radius, Color c, float width)
        {
            using (GraphicsPath path = RoundRect(r, radius))
            using (Pen pen = new Pen(c, width))
                g.DrawPath(pen, path);
        }

        public static void Card(Graphics g, Palette p, float x, float y, float w, float h)
        {
            if (w <= 0 || h <= 0) return;
            RectangleF r = new RectangleF(x, y, w, h);
            FillRound(g, r, 16, p.card);
            StrokeRound(g, new RectangleF(x + 0.5f, y + 0.5f, w - 1f, h - 1f), 16, p.line, 1f);
        }

        public static StringFormat SF(StringAlignment align, StringAlignment lineAlign, bool ellipsis)
        {
            StringFormat sf = new StringFormat(StringFormat.GenericTypographic);
            sf.Alignment = align;
            sf.LineAlignment = lineAlign;
            sf.FormatFlags |= StringFormatFlags.NoWrap;
            if (ellipsis) sf.Trimming = StringTrimming.EllipsisCharacter;
            return sf;
        }

        public static void Text(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment align, StringAlignment lineAlign, bool ellipsis)
        {
            if (s == null) s = "";
            using (StringFormat sf = SF(align, lineAlign, ellipsis))
            using (SolidBrush b = new SolidBrush(c))
                g.DrawString(s, f, b, r, sf);
        }

        public static void Left(Graphics g, string s, Font f, Color c, float x, float y, float w, float h, bool ellipsis)
        {
            Text(g, s, f, c, new RectangleF(x, y, w, h), StringAlignment.Near, StringAlignment.Center, ellipsis);
        }

        public static void Right(Graphics g, string s, Font f, Color c, float x, float y, float w, float h, bool ellipsis)
        {
            Text(g, s, f, c, new RectangleF(x, y, w, h), StringAlignment.Far, StringAlignment.Center, ellipsis);
        }

        public static void Center(Graphics g, string s, Font f, Color c, float x, float y, float w, float h, bool ellipsis)
        {
            Text(g, s, f, c, new RectangleF(x, y, w, h), StringAlignment.Center, StringAlignment.Center, ellipsis);
        }

        public static float Measure(Graphics g, string s, Font f)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            using (StringFormat sf = SF(StringAlignment.Near, StringAlignment.Center, false))
                return g.MeasureString(s, f, 10000, sf).Width;
        }

        public static void HLine(Graphics g, Color c, float x1, float y, float x2)
        {
            using (Pen pen = new Pen(c, 1f)) g.DrawLine(pen, x1, y, x2, y);
        }
    }
}
