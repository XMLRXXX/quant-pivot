using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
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
        // v2.4 semantic surface tokens used by themed dialogs/controls.
        public Color raised, field, fieldLine, header, rowAlt, inkDisabled;
    }

    static class UiTheme
    {
        public const string FontName = "Microsoft YaHei UI";
        public const string NumFontName = "Bahnschrift";

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hwnd, string subApp, string subIdList);
        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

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
                // MusicSorter 浅色：雾灰底 + 白卡大圆角 + 橙色主色
                p.page = Hex("#f4f5f9");
                p.card = Hex("#ffffff");
                p.soft = Hex("#f2f3f7");
                p.side = Hex("#ffffff");
                p.ink = Hex("#1d1d1f");
                p.ink2 = Hex("#62626a");
                p.muted = Hex("#8e8e93");
                p.line = Color.FromArgb(28, 60, 60, 67);
                p.strong = Color.FromArgb(52, 60, 60, 67);
                p.accent = Hex("#ff8a1f");
                p.accent2 = Hex("#ffb340");
                p.rise = Hex("#f04438");
                p.fall = Hex("#12a150");
                p.warn = Hex("#d97706");
                p.tip = Hex("#1c1c1e");
                p.live = Hex("#34c759");
                p.raised = Hex("#ffffff");
                p.field = Hex("#f2f3f7");
                p.fieldLine = Hex("#dde0e7");
                p.header = Hex("#f7f8fb");
                p.rowAlt = Hex("#fafbfd");
                p.inkDisabled = Hex("#a1a1a6");
            }
            else
            {
                // MusicSorter 深色：纯黑底 + #1C1C1E 卡片 + 橙色主色
                p.page = Hex("#000000");
                p.card = Hex("#1c1c1e");
                p.soft = Hex("#2c2c2e");
                p.side = Hex("#141416");
                p.ink = Hex("#f5f5f7");
                p.ink2 = Hex("#c7c7cc");
                p.muted = Hex("#8e8e93");
                p.line = Color.FromArgb(24, 255, 255, 255);
                p.strong = Color.FromArgb(46, 255, 255, 255);
                p.accent = Hex("#ff9f0a");
                p.accent2 = Hex("#ffb340");
                p.rise = Hex("#ff453a");
                p.fall = Hex("#30d158");
                p.warn = Hex("#ffd60a");
                p.tip = Hex("#2c2c2e");
                p.live = Hex("#30d158");
                p.raised = Hex("#2c2c2e");
                p.field = Hex("#141416");
                p.fieldLine = Hex("#3a3a3c");
                p.header = Hex("#242426");
                p.rowAlt = Hex("#222224");
                p.inkDisabled = Hex("#6e6e73");
            }
            p.accentSoft = A(p.accent, dark ? 38 : 24);
            p.riseSoft = A(p.rise, dark ? 38 : 22);
            p.fallSoft = A(p.fall, dark ? 38 : 22);
            p.warnSoft = A(p.warn, dark ? 38 : 24);
            p.liveSoft = A(p.live, dark ? 38 : 22);
            return p;
        }

        public static string GroupColorKey(string group)
        {
            if (string.IsNullOrEmpty(group)) return "其他";
            return group;
        }

        // v2.4: scale + font helpers (logical px @96dpi, matching MainForm's canvas).
        public static float DpiScale(Control c)
        {
            try
            {
                IntPtr h = (c != null && c.IsHandleCreated) ? c.Handle : IntPtr.Zero;
                using (Graphics g = Graphics.FromHwnd(h))
                    return Math.Max(1f, g.DpiX / 96f);
            }
            catch { return 1f; }
        }

        public static int S(float logical, float scale)
        {
            return (int)Math.Round(logical * Math.Max(1f, scale));
        }

        public static Font Px(float logicalPx, FontStyle style, float scale)
        {
            return new Font(FontName, Math.Max(6f, logicalPx * Math.Max(1f, scale)), style, GraphicsUnit.Pixel);
        }

        public static bool IsWindows11()
        {
            try { return Environment.OSVersion.Version.Major >= 10 && Environment.OSVersion.Version.Build >= 22000; }
            catch { return false; }
        }

        // Native dark/light title bar for main window and every dialog.
        public static void ApplyTitleBar(Form f, bool dark)
        {
            if (f == null) return;
            if (!f.IsHandleCreated)
            {
                EventHandler onCreated = null;
                onCreated = delegate
                {
                    f.HandleCreated -= onCreated;
                    ApplyTitleBar(f, dark);
                };
                f.HandleCreated += onCreated;
                return;
            }
            int v = dark ? 1 : 0;
            try { DwmSetWindowAttribute(f.Handle, 20, ref v, sizeof(int)); } catch { }
            try { DwmSetWindowAttribute(f.Handle, 19, ref v, sizeof(int)); } catch { }
        }

        public static void ApplyNativeControlTheme(Control c, bool dark)
        {
            if (c == null || !c.IsHandleCreated) return;
            try { SetWindowTheme(c.Handle, dark ? "DarkMode_Explorer" : "Explorer", null); } catch { }
        }
    }

    // ======================= v2.4 themed controls =======================

    class QpButton : Button
    {
        readonly Palette P;
        readonly bool primary;
        readonly bool danger;
        bool hover, down;

        public QpButton(string text, Palette p, bool isPrimary, bool isDanger)
        {
            P = p ?? UiTheme.Build(false);
            primary = isPrimary; danger = isDanger;
            Text = text ?? "";
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            BackColor = P.card;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        void UpdateRoundedRegion()
        {
            if (Width <= 0 || Height <= 0) return;
            float k = UiTheme.DpiScale(this);
            float rad = Math.Min(13f * k, Math.Min(Width, Height) / 2f);
            using (GraphicsPath path = DrawKit.RoundRect(new RectangleF(0, 0, Width, Height), rad))
            {
                Region old = Region;
                Region = new Region(path);
                if (old != null) old.Dispose();
            }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); UpdateRoundedRegion(); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); UpdateRoundedRegion(); }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            base.OnMouseDown(mevent);
            if (mevent.Button == MouseButtons.Left) { down = true; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            base.OnMouseUp(mevent);
            down = false; Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); down = false; hover = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = UiTheme.DpiScale(this);
            RectangleF r = new RectangleF(0.5f, 0.5f, Math.Max(1, Width - 1f), Math.Max(1, Height - 1f));
            float rad = Math.Min(13f * k, Math.Min(r.Width, r.Height) / 2f);

            Color fg, border;
            Color top = Color.Empty, bot = Color.Empty;
            int sheenA = 0;
            bool flat = false;
            if (!Enabled)
            {
                flat = true;
                fg = P.inkDisabled;
                border = P.dark ? Color.FromArgb(255, 58, 58, 62) : Color.FromArgb(255, 228, 231, 238);
            }
            else if (danger)
            {
                // 危险操作：语义红玻璃胶囊（全不透明色，避免半透明描边在控件缓冲上发黑）
                top = P.dark ? UiTheme.Mix(P.card, P.rise, down ? 0.28f : (hover ? 0.26f : 0.21f)) : UiTheme.Hex(down ? "#ffe0dd" : (hover ? "#ffdfdc" : "#ffe9e7"));
                bot = P.dark ? UiTheme.Mix(P.card, P.rise, down ? 0.24f : 0.17f) : UiTheme.Hex(down ? "#ffd3cf" : "#ffe0dd");
                fg = P.dark ? UiTheme.Mix(P.rise, Color.White, 0.28f) : UiTheme.Hex("#b4231a");
                border = P.dark ? (hover ? UiTheme.Hex("#9d544c") : UiTheme.Hex("#8b4a43")) : (hover ? UiTheme.Hex("#f2b5b0") : UiTheme.Hex("#f6c7c3"));
                sheenA = P.dark ? 32 : 110;
            }
            else if (primary)
            {
                // P0 主操作：MusicSorter 橙色渐变玻璃胶囊，深色文字保证对比度
                top = P.dark ? P.accent2 : UiTheme.Hex("#ffb340");
                bot = P.dark ? P.accent : UiTheme.Hex("#ff8a1f");
                if (down) { top = UiTheme.Mix(top, Color.Black, 0.10f); bot = UiTheme.Mix(bot, Color.Black, 0.12f); }
                else if (hover) { top = UiTheme.Mix(top, Color.White, 0.09f); bot = UiTheme.Mix(bot, Color.White, 0.06f); }
                fg = UiTheme.Hex("#1c1c1e");
                border = P.dark ? UiTheme.Hex("#ffc56e") : UiTheme.Hex("#ffd596");
                sheenA = 120;
            }
            else
            {
                // P1 次操作：冷白磨砂玻璃胶囊（浅色细边，不要黑描边）
                if (P.dark)
                {
                    top = UiTheme.Mix(P.soft, Color.White, down ? 0.05f : (hover ? 0.17f : 0.12f));
                    bot = UiTheme.Mix(P.soft, Color.Black, down ? 0.12f : 0.06f);
                    border = hover ? UiTheme.Hex("#555760") : UiTheme.Hex("#45464e");
                }
                else
                {
                    top = down ? UiTheme.Hex("#e6ebf4") : (hover ? Color.White : UiTheme.Hex("#fbfcff"));
                    bot = down ? UiTheme.Hex("#d8e0ed") : (hover ? UiTheme.Hex("#eef3fb") : UiTheme.Hex("#e7ecf6"));
                    border = down ? UiTheme.Hex("#cad4e6") : (hover ? UiTheme.Hex("#d4ddea") : UiTheme.Hex("#e3e9f3"));
                }
                fg = P.ink;
                sheenA = P.dark ? 34 : 165;
            }

            // 先铺不透明底面，切断控件缓冲区黑底从不透明描边外缘渗出
            g.Clear(P.card);
            using (GraphicsPath path = DrawKit.RoundRect(r, rad))
            {
                if (flat)
                {
                    using (SolidBrush b = new SolidBrush(P.soft)) g.FillPath(b, path);
                }
                else
                {
                    using (LinearGradientBrush lgb = new LinearGradientBrush(
                        new RectangleF(0, -1, Math.Max(2, Width), Math.Max(2, Height + 2)), top, bot, LinearGradientMode.Vertical))
                        g.FillPath(lgb, path);
                    if (sheenA > 0)
                    {
                        GraphicsState st = g.Save();
                        g.SetClip(path, CombineMode.Intersect);
                        float sh = Math.Max(2f, Height * 0.56f);
                        using (LinearGradientBrush sheen = new LinearGradientBrush(
                            new RectangleF(0, 0, Math.Max(2, Width), sh + 1f), Color.FromArgb(sheenA, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical))
                            g.FillRectangle(sheen, 0, 0, Width, sh);
                        g.Restore(st);
                    }
                }
                using (Pen pen = new Pen(border, 1f)) g.DrawPath(pen, path);
            }

            if (Focused && ShowFocusCues)
            {
                RectangleF fr = new RectangleF(3f * k, 3f * k, Math.Max(1, Width - 6f * k), Math.Max(1, Height - 6f * k));
                using (GraphicsPath fp = DrawKit.RoundRect(fr, Math.Max(2f, rad - 3f * k)))
                using (Pen pen = new Pen(UiTheme.A(P.dark ? Color.Black : Color.White, 140), 1.4f * k))
                    g.DrawPath(pen, fp);
            }

            TextRenderer.DrawText(g, Text, Font, ClientRectangle, fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    class QpCardPanel : Panel
    {
        readonly Palette P;
        public int Radius = 20;
        public bool StrongBorder;

        public QpCardPanel(Palette p)
        {
            P = p ?? UiTheme.Build(false);
            BackColor = P.page;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = UiTheme.DpiScale(this);
            g.Clear(BackColor);
            float rad = Math.Min(Radius * k, Math.Min(Width, Height) / 2f);
            RectangleF shadow = new RectangleF(0.5f, 2.5f, Math.Max(1, Width - 1f), Math.Max(1, Height - 3f));
            using (GraphicsPath sp = DrawKit.RoundRect(shadow, Math.Max(2, rad)))
            using (SolidBrush sb = new SolidBrush(UiTheme.A(P.dark ? Color.Black : Color.FromArgb(15, 23, 42), P.dark ? 70 : 12)))
                g.FillPath(sb, sp);
            RectangleF r = new RectangleF(0.5f, 0.5f, Math.Max(1, Width - 1f), Math.Max(1, Height - 2f));
            using (GraphicsPath path = DrawKit.RoundRect(r, rad))
            {
                using (LinearGradientBrush fill = new LinearGradientBrush(
                    new RectangleF(0.5f, 0.5f, Math.Max(2, Width - 1f), Math.Max(2, Height - 1f)),
                    P.dark ? Color.FromArgb(212, P.card) : Color.FromArgb(238, 255, 255, 255),
                    P.dark ? P.card : P.card, LinearGradientMode.Vertical))
                    g.FillPath(fill, path);
                // frosted sheen strip (kept shallow so child labels never sit on it)
                GraphicsState st = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                float strip = Math.Max(2f, 12f * k);
                using (LinearGradientBrush sheen = new LinearGradientBrush(
                    new RectangleF(0.5f, 0.5f, Math.Max(2, Width - 1f), strip + 1f),
                    P.dark ? Color.FromArgb(20, 255, 255, 255) : Color.FromArgb(120, 255, 255, 255),
                    Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical))
                    g.FillRectangle(sheen, 0.5f, 0.5f, Width - 1f, strip);
                g.Restore(st);
                using (Pen pen = new Pen(StrongBorder ? P.strong : P.line, 1f)) g.DrawPath(pen, path);
            }
            // subtle top rim highlight
            using (Pen rim = new Pen(Color.FromArgb(P.dark ? 56 : 235, 255, 255, 255), 1f))
                g.DrawLine(rim, 16f * k, 1.1f, Math.Max(17f * k, Width - 16f * k), 1.1f);
        }
    }

    class QpText : Control
    {
        readonly Palette P;
        public readonly TextBox Box;
        readonly bool multiline;
        bool focused, invalid;
        Color hostBg = Color.Empty;

        public QpText(Palette p, float scale, string text, bool isMultiline, bool rightAlign)
        {
            P = p ?? UiTheme.Build(false);
            multiline = isMultiline;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = P.card;
            Box = new TextBox();
            Box.BorderStyle = BorderStyle.None;
            Box.Multiline = isMultiline;
            Box.AcceptsReturn = isMultiline;
            Box.ScrollBars = isMultiline ? ScrollBars.Vertical : ScrollBars.None;
            Box.Text = text ?? "";
            Box.TextAlign = rightAlign ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            Box.Font = UiTheme.Px(13f, FontStyle.Regular, scale);
            Box.BackColor = P.field;
            Box.ForeColor = P.ink;
            Box.GotFocus += delegate { focused = true; Invalidate(); };
            Box.LostFocus += delegate { focused = false; Invalidate(); };
            Box.HandleCreated += delegate { UiTheme.ApplyNativeControlTheme(Box, P.dark); };
            Controls.Add(Box);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (Box != null && Box.IsHandleCreated) UiTheme.ApplyNativeControlTheme(Box, P.dark);
        }

        public new string Text { get { return Box == null ? "" : Box.Text; } set { if (Box != null) Box.Text = value ?? ""; } }
        public bool UseSystemPasswordChar { get { return Box != null && Box.UseSystemPasswordChar; } set { if (Box != null) Box.UseSystemPasswordChar = value; } }
        public new event KeyEventHandler KeyDown { add { if (Box != null) Box.KeyDown += value; } remove { if (Box != null) Box.KeyDown -= value; } }
        public void SetHostColor(Color c) { hostBg = c; BackColor = c; Invalidate(); }
        public void SetError(bool bad) { if (invalid != bad) { invalid = bad; Invalidate(); } }
        public void SetInputFont(Font f) { Box.Font = f; PerformLayout(); Invalidate(); }
        public void FocusInput() { try { Box.Focus(); Box.SelectAll(); } catch { } }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            LayoutBox();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutBox();
            Invalidate();
        }

        void LayoutBox()
        {
            if (Box == null) return;
            float k = UiTheme.DpiScale(this);
            int padX = Math.Max(5, (int)Math.Round(11f * k));
            if (multiline)
            {
                int padY = Math.Max(4, (int)Math.Round(8f * k));
                Box.Bounds = new Rectangle(padX, padY, Math.Max(10, Width - padX * 2), Math.Max(10, Height - padY * 2));
            }
            else
            {
                int bh = Box.PreferredHeight;
                int top = Math.Max(0, (Height - bh) / 2);
                Box.Bounds = new Rectangle(padX, top, Math.Max(10, Width - padX * 2), bh + 1);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = UiTheme.DpiScale(this);
            Color bg = hostBg.IsEmpty ? BackColor : hostBg;
            g.Clear(bg);
            float rad = 8f * k;
            RectangleF r = new RectangleF(1f, 1f, Math.Max(1, Width - 2f), Math.Max(1, Height - 2f));
            using (GraphicsPath path = DrawKit.RoundRect(r, rad))
            {
                using (SolidBrush b = new SolidBrush(P.field)) g.FillPath(b, path);
                Color bc = invalid ? P.rise : (focused ? P.accent : P.fieldLine);
                float bw = (focused || invalid) ? 1.6f * k : 1f;
                using (Pen pen = new Pen(bc, bw)) g.DrawPath(pen, path);
            }
        }
    }

    class QpCheck : Control
    {
        readonly Palette P;
        bool checkedValue;
        bool hover;
        public event EventHandler CheckedChanged;

        public QpCheck(Palette p, float scale, string text, bool value)
        {
            P = p ?? UiTheme.Build(false);
            checkedValue = value;
            Text = text ?? "";
            Font = UiTheme.Px(13f, FontStyle.Regular, scale);
            ForeColor = P.ink;
            BackColor = P.card;
            Cursor = Cursors.Hand;
            TabStop = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            MouseEnter += delegate { hover = true; Invalidate(); };
            MouseLeave += delegate { hover = false; Invalidate(); };
        }

        public bool Checked
        {
            get { return checkedValue; }
            set { if (checkedValue != value) { checkedValue = value; Invalidate(); } }
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            checkedValue = !checkedValue;
            Invalidate();
            EventHandler h = CheckedChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space) { e.Handled = true; OnClick(EventArgs.Empty); }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            float k = UiTheme.DpiScale(this);
            int size = Math.Max(16, (int)Math.Round(18f * k));
            int x = (int)Math.Round(2f * k);
            int y = (Height - size) / 2;
            RectangleF box = new RectangleF(x, y, size, size);
            float rad = 5f * k;
            using (GraphicsPath path = DrawKit.RoundRect(box, rad))
            {
                if (checkedValue)
                {
                    using (SolidBrush b = new SolidBrush(P.accent)) g.FillPath(b, path);
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(P.field)) g.FillPath(b, path);
                    using (Pen bp = new Pen(hover || Focused ? P.accent : P.fieldLine, 1.2f * k)) g.DrawPath(bp, path);
                }
            }
            if (checkedValue)
            {
                using (Pen cp = new Pen(P.dark ? UiTheme.Hex("#0b0d14") : Color.White, 2.0f * k))
                {
                    cp.StartCap = LineCap.Round; cp.EndCap = LineCap.Round; cp.LineJoin = LineJoin.Round;
                    PointF[] pts = new PointF[] {
                        new PointF(box.X + box.Width * 0.24f, box.Y + box.Height * 0.52f),
                        new PointF(box.X + box.Width * 0.43f, box.Y + box.Height * 0.70f),
                        new PointF(box.X + box.Width * 0.77f, box.Y + box.Height * 0.32f)
                    };
                    g.DrawLines(cp, pts);
                }
            }
            if (Focused && ShowFocusCues)
            {
                RectangleF fr = new RectangleF(x - 2f * k, y - 2f * k, size + 4f * k, size + 4f * k);
                using (GraphicsPath fp = DrawKit.RoundRect(fr, rad + 2f * k))
                using (Pen pen = new Pen(P.accent, 1.2f * k)) g.DrawPath(pen, fp);
            }
            Rectangle tr = new Rectangle((int)(x + size + 10f * k), 0, Math.Max(10, Width - (int)(x + size + 10f * k)), Height);
            TextRenderer.DrawText(g, Text, Font, tr, ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }

    class QpTabStrip : Control
    {
        readonly Palette P;
        readonly System.Collections.Generic.List<string> labels = new System.Collections.Generic.List<string>();
        int selectedIndex, hoverIndex = -1;
        public event EventHandler SelectedIndexChanged;

        public QpTabStrip(Palette p, float scale)
        {
            P = p ?? UiTheme.Build(false);
            Font = UiTheme.Px(13f, FontStyle.Regular, scale);
            Cursor = Cursors.Hand;
            TabStop = true;
            BackColor = P.page;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        }

        public int SelectedIndex
        {
            get { return selectedIndex; }
            set
            {
                int n = Math.Max(0, Math.Min(labels.Count - 1, value));
                if (n == selectedIndex) return;
                selectedIndex = n; Invalidate();
                EventHandler h = SelectedIndexChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        public void SetLabels(params string[] items)
        {
            labels.Clear();
            if (items != null) labels.AddRange(items);
            if (selectedIndex < 0 || selectedIndex >= labels.Count) selectedIndex = 0;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = IndexAt(e.X);
            if (idx != hoverIndex) { hoverIndex = idx; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hoverIndex = -1; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int idx = IndexAt(e.X);
            if (idx >= 0) SelectedIndex = idx;
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (labels.Count == 0) return;
            if (e.KeyCode == Keys.Right) { SelectedIndex = Math.Min(labels.Count - 1, selectedIndex + 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Left) { SelectedIndex = Math.Max(0, selectedIndex - 1); e.Handled = true; }
        }

        int IndexAt(int x)
        {
            if (labels.Count == 0) return -1;
            float k = UiTheme.DpiScale(this);
            float pad = 4f * k;
            float inner = Math.Max(1f, Width - pad * 2f);
            float seg = inner / labels.Count;
            int idx = (int)((x - pad) / seg);
            return idx < 0 || idx >= labels.Count ? -1 : idx;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : P.page);
            float k = UiTheme.DpiScale(this);
            float pad = 4f * k;
            RectangleF outer = new RectangleF(0.5f, 0.5f, Math.Max(1, Width - 1f), Math.Max(1, Height - 1f));
            using (GraphicsPath path = DrawKit.RoundRect(outer, 11f * k))
            {
                using (SolidBrush b = new SolidBrush(P.soft)) g.FillPath(b, path);
                using (Pen pen = new Pen(P.line, 1f)) g.DrawPath(pen, path);
            }
            if (labels.Count == 0) return;
            float seg = (Width - pad * 2f) / labels.Count;
            for (int i = 0; i < labels.Count; i++)
            {
                RectangleF r = new RectangleF(pad + i * seg, pad, seg, Height - pad * 2f);
                bool sel = i == selectedIndex;
                if (sel)
                {
                    RectangleF thumb = new RectangleF(r.X + 1f, r.Y + 1f, Math.Max(1, r.Width - 2f), Math.Max(1, r.Height - 2f));
                    using (GraphicsPath sp = DrawKit.RoundRect(thumb, 8f * k))
                    {
                        using (SolidBrush b = new SolidBrush(P.card)) g.FillPath(b, sp);
                        using (Pen pen = new Pen(P.strong, 1f)) g.DrawPath(pen, sp);
                    }
                }
                else if (i == hoverIndex)
                {
                    using (GraphicsPath hp = DrawKit.RoundRect(r, 8f * k))
                    using (SolidBrush b = new SolidBrush(UiTheme.A(P.card, 70))) g.FillPath(b, hp);
                }
                Color fc = sel ? P.accent : P.ink2;
                Font useFont = sel ? new Font(Font, FontStyle.Bold) : Font;
                TextRenderer.DrawText(g, labels[i], useFont, Rectangle.Round(r), fc,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                if (useFont != Font) useFont.Dispose();
            }
            if (Focused && ShowFocusCues)
            {
                using (GraphicsPath fp = DrawKit.RoundRect(new RectangleF(1.5f * k, 1.5f * k, Width - 3f * k, Height - 3f * k), 9f * k))
                using (Pen pen = new Pen(P.accent, 1.2f * k)) g.DrawPath(pen, fp);
            }
        }
    }

    class QpTableColumn
    {
        public string Header;
        public int Width;
        public HorizontalAlignment Align;
        public QpTableColumn(string header, int width, HorizontalAlignment align)
        {
            Header = header ?? ""; Width = width; Align = align;
        }
    }

    class QpTableRow
    {
        public string[] Cells;
        public Color ForeColor = Color.Empty;
        public object Tag;
    }

    // Custom-drawn data table: predictable themed painting, no native header/scrollbar artefacts.
    class QpDataTable : ScrollableControl
    {
        readonly Palette P;
        readonly float scale;
        readonly List<QpTableColumn> columns = new List<QpTableColumn>();
        readonly List<QpTableRow> rows = new List<QpTableRow>();
        readonly Font headerFont;
        readonly Font bodyFont;
        int rowHeight = 34;
        int headerHeight = 36;
        int selected = -1;
        int hover = -1;

        public event EventHandler SelectedIndexChanged;
        public event EventHandler RowDoubleClick;

        public QpDataTable(Palette p, float dpiScale)
        {
            P = p ?? UiTheme.Build(false);
            scale = Math.Max(1f, dpiScale);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = P.card;
            ForeColor = P.ink;
            AutoScroll = true;
            TabStop = true;
            headerFont = UiTheme.Px(12f, FontStyle.Bold, scale);
            bodyFont = UiTheme.Px(13f, FontStyle.Regular, scale);
            headerHeight = UiTheme.S(36, scale);
            rowHeight = UiTheme.S(34, scale);
        }

        public List<QpTableColumn> Columns { get { return columns; } }
        public List<QpTableRow> Rows { get { return rows; } }
        public int RowHeightPx { get { return rowHeight; } }
        public int HeaderHeightPx { get { return headerHeight; } }

        public int SelectedIndex
        {
            get { return selected; }
            set
            {
                int v = (value < 0 || value >= rows.Count) ? -1 : value;
                if (v == selected) return;
                selected = v;
                Invalidate();
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        public void SetRowHeight(int px)
        {
            rowHeight = Math.Max(18, px);
            UpdateScrollSize();
        }

        public void UpdateScrollSize()
        {
            int h = headerHeight + rows.Count * rowHeight + UiTheme.S(2, scale);
            int max = Math.Max(0, h - Math.Max(1, Height));
            AutoScrollMinSize = new Size(0, Math.Max(h, Height));
            if (max == 0) AutoScrollPosition = new Point(0, 0);
            Invalidate();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UiTheme.ApplyNativeControlTheme(this, P.dark);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateScrollSize();
        }

        int ColX(int index)
        {
            int x = 0;
            for (int i = 0; i < index && i < columns.Count; i++) x += columns[i].Width;
            return x;
        }

        int ColWidth(int index, int totalW)
        {
            if (index < 0 || index >= columns.Count) return 0;
            if (index == columns.Count - 1)
            {
                int used = 0;
                for (int i = 0; i < index; i++) used += columns[i].Width;
                return Math.Max(UiTheme.S(40, scale), totalW - used);
            }
            return columns[index].Width;
        }

        int RowAt(int y)
        {
            int yy = y - headerHeight - AutoScrollPosition.Y;
            if (yy < 0) return -1;
            int idx = yy / Math.Max(1, rowHeight);
            return idx >= 0 && idx < rows.Count ? idx : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = RowAt(e.Y);
            if (idx != hover) { hover = idx; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover != -1) { hover = -1; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            int idx = RowAt(e.Y);
            SelectedIndex = idx;
        }

        protected override void OnDoubleClick(EventArgs e)
        {
            base.OnDoubleClick(e);
            if (selected >= 0 && RowDoubleClick != null) RowDoubleClick(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            int W = ClientSize.Width, H = ClientSize.Height;
            using (SolidBrush bg = new SolidBrush(P.card)) g.FillRectangle(bg, 0, 0, W, H);
            int scrollY = AutoScrollPosition.Y;

            // rows
            if (W > 0 && H > headerHeight)
            {
                Region old = g.Clip;
                g.SetClip(new Rectangle(0, headerHeight, W, H - headerHeight));
                int y = headerHeight + scrollY;
                for (int ri = 0; ri < rows.Count; ri++)
                {
                    if (y + rowHeight < headerHeight || y > H) { y += rowHeight; continue; }
                    QpTableRow row = rows[ri];
                    bool sel = ri == selected;
                    Color bgc = sel ? UiTheme.Mix(P.card, P.accent, P.dark ? 0.24f : 0.10f)
                        : (ri == hover ? P.soft : (ri % 2 == 1 ? P.rowAlt : P.card));
                    using (SolidBrush rb = new SolidBrush(bgc)) g.FillRectangle(rb, 0, y, W, rowHeight);
                    using (Pen ln = new Pen(P.line, 1f)) g.DrawLine(ln, 0, y + rowHeight - 1, W, y + rowHeight - 1);
                    if (sel)
                    {
                        using (SolidBrush ab = new SolidBrush(P.accent))
                            g.FillRectangle(ab, 0, y, Math.Max(2, (int)Math.Round(3f * scale)), rowHeight);
                    }
                    Color fg = row.ForeColor.IsEmpty ? P.ink : row.ForeColor;
                    int pad = Math.Max(4, (int)Math.Round(8f * scale));
                    for (int ci = 0; ci < columns.Count; ci++)
                    {
                        int cx = ColX(ci), cw = ColWidth(ci, W);
                        if (cx >= W) break;
                        string text = (row.Cells != null && ci < row.Cells.Length) ? (row.Cells[ci] ?? "") : "";
                        Rectangle r = new Rectangle(cx + pad, y, Math.Max(4, cw - pad * 2), rowHeight);
                        TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
                        if (columns[ci].Align == HorizontalAlignment.Right) flags |= TextFormatFlags.Right;
                        else if (columns[ci].Align == HorizontalAlignment.Center) flags |= TextFormatFlags.HorizontalCenter;
                        else flags |= TextFormatFlags.Left;
                        TextRenderer.DrawText(g, text, bodyFont, r, fg, flags);
                    }
                    y += rowHeight;
                }
                g.Clip = old;
            }

            // header (pinned)
            if (W > 0)
            {
                using (SolidBrush hb = new SolidBrush(P.header)) g.FillRectangle(hb, 0, 0, W, headerHeight);
                using (Pen ln = new Pen(P.line, 1f)) g.DrawLine(ln, 0, headerHeight - 1, W, headerHeight - 1);
                int pad = Math.Max(4, (int)Math.Round(8f * scale));
                for (int ci = 0; ci < columns.Count; ci++)
                {
                    int cx = ColX(ci), cw = ColWidth(ci, W);
                    if (cx >= W) break;
                    Rectangle r = new Rectangle(cx + pad, 0, Math.Max(4, cw - pad * 2), headerHeight - 1);
                    TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
                    if (columns[ci].Align == HorizontalAlignment.Right) flags |= TextFormatFlags.Right;
                    else if (columns[ci].Align == HorizontalAlignment.Center) flags |= TextFormatFlags.HorizontalCenter;
                    else flags |= TextFormatFlags.Left;
                    TextRenderer.DrawText(g, columns[ci].Header ?? "", headerFont, r, P.muted, flags);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { headerFont.Dispose(); } catch { }
                try { bodyFont.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }
    }

    // v2.4 themed numeric/date/dropdown inputs for the legacy fixed dialogs.
    class QpNumBox : Control
    {
        readonly Palette P;
        readonly float scale;
        readonly TextBox box;
        decimal min, max, val, inc;
        readonly int decimals;

        public QpNumBox(Palette p, float k, decimal minValue, decimal maxValue, decimal value, int places)
        {
            P = p ?? UiTheme.Build(false);
            scale = Math.Max(1f, k);
            decimals = Math.Max(0, places);
            min = minValue; max = maxValue;
            inc = decimals > 0 ? 1m : 100m;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = P.card;
            box = new TextBox();
            box.BorderStyle = BorderStyle.None;
            box.BackColor = P.field;
            box.ForeColor = P.ink;
            box.Font = UiTheme.Px(13f, FontStyle.Regular, scale);
            box.Enter += delegate { Invalidate(); };
            box.Leave += delegate { Normalize(); Invalidate(); };
            box.MouseWheel += delegate(object s, MouseEventArgs e)
            {
                if (!Enabled) return;
                Step(e.Delta > 0 ? inc : -inc);
            };
            box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (!Enabled) return;
                if (e.KeyCode == Keys.Up) { Step(inc); e.Handled = true; e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Down) { Step(-inc); e.Handled = true; e.SuppressKeyPress = true; }
            };
            Controls.Add(box);
            Value = value;
            LayoutBox();
        }

        public decimal Minimum { get { return min; } set { min = value; } }
        public decimal Maximum { get { return max; } set { max = value; } }
        public decimal Increment { get { return inc; } set { inc = value; } }

        public decimal Value
        {
            get { ReadBox(); return val; }
            set
            {
                decimal v = value;
                if (v < min) v = min;
                if (v > max) v = max;
                val = v;
                box.Text = val.ToString("F" + decimals, CultureInfo.CurrentCulture);
            }
        }

        void Step(decimal delta)
        {
            Value = Value + delta;
            box.SelectAll();
        }

        void ReadBox()
        {
            string t = (box.Text ?? "").Trim();
            if (t.Length == 0) return;
            decimal v;
            if (decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out v)
                || decimal.TryParse(t, NumberStyles.Number, CultureInfo.CurrentCulture, out v))
            {
                if (v < min) v = min;
                if (v > max) v = max;
                val = v;
            }
        }

        void Normalize()
        {
            ReadBox();
            box.Text = val.ToString("F" + decimals, CultureInfo.CurrentCulture);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            box.Enabled = Enabled;
            box.ForeColor = Enabled ? P.ink : P.muted;
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutBox();
        }

        void LayoutBox()
        {
            int pad = Math.Max(5, UiTheme.S(8f, scale));
            int aw = Math.Max(16, UiTheme.S(22f, scale));
            int h = box.PreferredHeight;
            box.Bounds = new Rectangle(pad, Math.Max(0, (Height - h) / 2), Math.Max(10, Width - pad * 2 - aw), h);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled) return;
            int aw = Math.Max(16, UiTheme.S(22f, scale));
            if (e.X >= Width - aw)
            {
                Step(e.Y < Height / 2 ? inc : -inc);
                box.Focus();
            }
            else box.Focus();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(BackColor)) g.FillRectangle(b, ClientRectangle);
            RectangleF r = new RectangleF(0.5f, 0.5f, Math.Max(1, Width - 1f), Math.Max(1, Height - 1f));
            using (GraphicsPath gp = DrawKit.RoundRect(r, UiTheme.S(8f, scale)))
            {
                using (SolidBrush fb = new SolidBrush(P.field)) g.FillPath(fb, gp);
                using (Pen pen = new Pen(box.Focused ? P.accent : P.fieldLine, box.Focused ? 1.4f * scale : 1f))
                    g.DrawPath(pen, gp);
            }
            if (Enabled)
            {
                int aw = Math.Max(16, UiTheme.S(22f, scale));
                float cx = Width - aw * 0.5f;
                float cy = Height * 0.5f;
                float u = Math.Max(2.5f, 3.6f * scale);
                using (Pen p = new Pen(P.muted, Math.Max(1f, 1.2f * scale)))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                    g.DrawLine(p, cx - u, cy - u * 0.35f, cx, cy - u * 1.15f);
                    g.DrawLine(p, cx, cy - u * 1.15f, cx + u, cy - u * 0.35f);
                    g.DrawLine(p, cx - u, cy + u * 0.35f, cx, cy + u * 1.15f);
                    g.DrawLine(p, cx, cy + u * 1.15f, cx + u, cy + u * 0.35f);
                }
            }
        }
    }

    class QpDateBox : Control
    {
        readonly Palette P;
        readonly float scale;
        readonly TextBox box;
        DateTime value;

        public QpDateBox(Palette p, float k, DateTime initial)
        {
            P = p ?? UiTheme.Build(false);
            scale = Math.Max(1f, k);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = P.card;
            value = initial.Date;
            box = new TextBox();
            box.BorderStyle = BorderStyle.None;
            box.BackColor = P.field;
            box.ForeColor = P.ink;
            box.Font = UiTheme.Px(13f, FontStyle.Regular, scale);
            box.Text = value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            box.Enter += delegate { Invalidate(); };
            box.Leave += delegate { DateTime dt = Value; box.Text = dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); Invalidate(); };
            box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Down && e.Alt) { OpenCalendar(); e.Handled = true; e.SuppressKeyPress = true; }
            };
            Controls.Add(box);
            LayoutBox();
        }

        public DateTime Value
        {
            get
            {
                DateTime dt;
                string t = (box.Text ?? "").Trim();
                if (DateTime.TryParseExact(t, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)
                    || DateTime.TryParse(t, out dt))
                    value = dt.Date;
                return value;
            }
            set
            {
                this.value = value.Date;
                box.Text = this.value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            box.Enabled = Enabled;
            box.ForeColor = Enabled ? P.ink : P.muted;
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutBox();
        }

        void LayoutBox()
        {
            int pad = Math.Max(5, UiTheme.S(8f, scale));
            int aw = Math.Max(18, UiTheme.S(26f, scale));
            int h = box.PreferredHeight;
            box.Bounds = new Rectangle(pad, Math.Max(0, (Height - h) / 2), Math.Max(10, Width - pad * 2 - aw), h);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int aw = Math.Max(18, UiTheme.S(26f, scale));
            if (e.X >= Width - aw) { OpenCalendar(); return; }
            if (Enabled) box.Focus();
        }

        void OpenCalendar()
        {
            if (!Enabled) return;
            try
            {
                Form pop = new Form();
                pop.FormBorderStyle = FormBorderStyle.None;
                pop.ShowInTaskbar = false;
                pop.StartPosition = FormStartPosition.Manual;
                pop.BackColor = P.card;
                int pad = Math.Max(4, UiTheme.S(6f, scale));
                MonthCalendar mc = new MonthCalendar();
                mc.MaxSelectionCount = 1;
                mc.BackColor = P.card;
                mc.ForeColor = P.ink;
                mc.TitleBackColor = P.field;
                mc.TitleForeColor = P.ink;
                mc.TrailingForeColor = P.muted;
                mc.SetDate(Value);
                mc.Location = new Point(pad, pad);
                mc.DateSelected += delegate(object s, DateRangeEventArgs ev) { Value = ev.Start; pop.Close(); };
                pop.Controls.Add(mc);
                int mw = Math.Max(UiTheme.S(230f, scale), mc.PreferredSize.Width);
                int mh = Math.Max(UiTheme.S(160f, scale), mc.PreferredSize.Height);
                mc.Size = new Size(mw, mh);
                pop.ClientSize = new Size(mw + pad * 2, mh + pad * 2);
                Point pt = PointToScreen(new Point(0, Height + UiTheme.S(2f, scale)));
                Rectangle wa = Screen.FromControl(this).WorkingArea;
                if (pt.Y + pop.Height > wa.Bottom) pt.Y = PointToScreen(new Point(0, 0)).Y - pop.Height - UiTheme.S(2f, scale);
                if (pt.X + pop.Width > wa.Right) pt.X = wa.Right - pop.Width;
                pop.Location = pt;
                pop.Deactivate += delegate { pop.Close(); };
                Form host = FindForm();
                if (host != null) pop.Show(host); else pop.Show();
                mc.Focus();
            }
            catch { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(BackColor)) g.FillRectangle(b, ClientRectangle);
            RectangleF r = new RectangleF(0.5f, 0.5f, Math.Max(1, Width - 1f), Math.Max(1, Height - 1f));
            using (GraphicsPath gp = DrawKit.RoundRect(r, UiTheme.S(8f, scale)))
            {
                using (SolidBrush fb = new SolidBrush(P.field)) g.FillPath(fb, gp);
                using (Pen pen = new Pen(box.Focused ? P.accent : P.fieldLine, box.Focused ? 1.4f * scale : 1f))
                    g.DrawPath(pen, gp);
            }
            int aw = Math.Max(18, UiTheme.S(26f, scale));
            float w = Math.Max(11f, 13f * scale), h = Math.Max(10f, 12f * scale);
            float x = Width - aw * 0.5f - w * 0.5f, y = (Height - h) * 0.5f;
            using (Pen p = new Pen(Enabled ? P.muted : P.inkDisabled, Math.Max(1f, 1.2f * scale)))
            {
                g.DrawRectangle(p, x, y, w, h);
                g.DrawLine(p, x + w * 0.25f, y - 2.2f * scale, x + w * 0.25f, y + 1.8f * scale);
                g.DrawLine(p, x + w * 0.75f, y - 2.2f * scale, x + w * 0.75f, y + 1.8f * scale);
                g.DrawLine(p, x + 1.5f * scale, y, x + w - 1.5f * scale, y);
            }
        }
    }

    class QpCombo : Control
    {
        readonly Palette P;
        readonly float scale;
        readonly List<string> items = new List<string>();
        int selected = -1;
        bool hot;

        public event EventHandler SelectedIndexChanged;

        public QpCombo(Palette p, float k)
        {
            P = p ?? UiTheme.Build(false);
            scale = Math.Max(1f, k);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            BackColor = P.card;
            Font = UiTheme.Px(13f, FontStyle.Regular, scale);
            Cursor = Cursors.Hand;
        }

        public void SetItems(IEnumerable<string> values, int select)
        {
            items.Clear();
            if (values != null) foreach (string s in values) items.Add(s ?? "");
            int v = Math.Max(0, Math.Min(items.Count - 1, select));
            selected = v;
            Invalidate();
        }

        public int SelectedIndex
        {
            get { return selected; }
            set
            {
                int v = Math.Max(-1, Math.Min(items.Count - 1, value));
                if (v == selected) return;
                selected = v;
                Invalidate();
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            OpenList();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Down) { if (selected < items.Count - 1) SelectedIndex = selected + 1; e.Handled = true; }
            else if (e.KeyCode == Keys.Up) { if (selected > 0) SelectedIndex = selected - 1; e.Handled = true; }
            else if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { OpenList(); e.Handled = true; }
        }

        void OpenList()
        {
            if (items.Count == 0) return;
            try
            {
                Form pop = new Form();
                pop.FormBorderStyle = FormBorderStyle.None;
                pop.ShowInTaskbar = false;
                pop.StartPosition = FormStartPosition.Manual;
                pop.BackColor = P.card;
                int pad = Math.Max(3, UiTheme.S(4f, scale));
                QpListBox lb = new QpListBox(P, scale);
                lb.IntegralHeight = false;
                foreach (string s in items) lb.Items.Add(s);
                if (selected >= 0 && selected < lb.Items.Count) lb.SelectedIndex = selected;
                int w = Math.Max(Width, UiTheme.S(180f, scale));
                int maxH = UiTheme.S(250f, scale);
                int h = Math.Min(maxH, lb.ItemHeight * items.Count + pad * 2);
                lb.Location = new Point(pad, pad);
                lb.Size = new Size(w - pad * 2, h - pad * 2);
                pop.ClientSize = new Size(w, h);
                Point pt = PointToScreen(new Point(0, Height + UiTheme.S(2f, scale)));
                Rectangle wa = Screen.FromControl(this).WorkingArea;
                if (pt.Y + pop.Height > wa.Bottom) pt.Y = PointToScreen(new Point(0, 0)).Y - pop.Height - UiTheme.S(2f, scale);
                if (pt.X + pop.Width > wa.Right) pt.X = wa.Right - pop.Width;
                pop.Location = pt;
                lb.Click += delegate
                {
                    if (lb.SelectedIndex >= 0)
                    {
                        int s = lb.SelectedIndex;
                        pop.Close();
                        SelectedIndex = s;
                        Focus();
                    }
                    else pop.Close();
                };
                lb.KeyDown += delegate(object s, KeyEventArgs e)
                {
                    if (e.KeyCode == Keys.Enter) { int idx = lb.SelectedIndex; pop.Close(); if (idx >= 0) SelectedIndex = idx; Focus(); }
                    else if (e.KeyCode == Keys.Escape) pop.Close();
                };
                pop.Deactivate += delegate { pop.Close(); };
                pop.Controls.Add(lb);
                Form host = FindForm();
                if (host != null) pop.Show(host); else pop.Show();
                lb.Focus();
            }
            catch { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(BackColor)) g.FillRectangle(b, ClientRectangle);
            RectangleF r = new RectangleF(0.5f, 0.5f, Math.Max(1, Width - 1f), Math.Max(1, Height - 1f));
            bool focus = Focused || hot;
            using (GraphicsPath gp = DrawKit.RoundRect(r, UiTheme.S(8f, scale)))
            {
                using (SolidBrush fb = new SolidBrush(P.field)) g.FillPath(fb, gp);
                using (Pen pen = new Pen(focus ? P.accent : P.fieldLine, focus ? 1.4f * scale : 1f))
                    g.DrawPath(pen, gp);
            }
            int pad = Math.Max(5, UiTheme.S(9f, scale));
            int aw = Math.Max(18, UiTheme.S(26f, scale));
            string text = selected >= 0 && selected < items.Count ? items[selected] : "";
            Rectangle tr = new Rectangle(pad, 0, Math.Max(8, Width - pad * 2 - aw), Height);
            TextRenderer.DrawText(g, text, Font, tr, Enabled ? P.ink : P.muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            float cx = Width - aw * 0.5f, cy = Height * 0.5f;
            float u = Math.Max(2.5f, 3.6f * scale);
            using (Pen p = new Pen(Enabled ? P.muted : P.inkDisabled, Math.Max(1f, 1.3f * scale)))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawLine(p, cx - u, cy - u * 0.45f, cx, cy + u * 0.55f);
                g.DrawLine(p, cx, cy + u * 0.55f, cx + u, cy - u * 0.45f);
            }
        }
    }

    class QpListView : ListView
    {
        readonly Palette P;
        readonly float scale;
        readonly Font headerFont;
        ImageList rowImages;
        int hoverIndex = -1;

        public QpListView(Palette p, float dpiScale)
        {
            P = p ?? UiTheme.Build(false);
            scale = Math.Max(1f, dpiScale);
            OwnerDraw = true;
            View = View.Details;
            FullRowSelect = true;
            HideSelection = false;
            GridLines = false;
            HeaderStyle = ColumnHeaderStyle.Clickable;
            BorderStyle = BorderStyle.None;
            BackColor = P.card;
            ForeColor = P.ink;
            Font = UiTheme.Px(13f, FontStyle.Regular, scale);
            headerFont = UiTheme.Px(12f, FontStyle.Bold, scale);
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }

        public int HeaderHeightPx()
        {
            try
            {
                if (!IsHandleCreated) return Math.Max(1, (int)Math.Round(34f * scale));
                IntPtr h = UiTheme.SendMessage(Handle, 0x101F, IntPtr.Zero, IntPtr.Zero); // LVM_GETHEADER
                RECT r;
                if (h != IntPtr.Zero && GetWindowRect(h, out r)) return Math.Max(1, r.Bottom - r.Top);
            }
            catch { }
            return Math.Max(1, (int)Math.Round(34f * scale));
        }

        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        public void SetRowHeight(int px)
        {
            try
            {
                if (rowImages != null) rowImages.Dispose();
                rowImages = new ImageList();
                rowImages.ImageSize = new Size(1, Math.Max(16, px));
                SmallImageList = rowImages;
            }
            catch { }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UiTheme.ApplyNativeControlTheme(this, P.dark);
            try
            {
                const int LVM_GETEXTENDEDLISTVIEWSTYLE = 0x1037;
                const int LVM_SETEXTENDEDLISTVIEWSTYLE = 0x1036;
                const int LVS_EX_GRIDLINES = 0x1;
                const int LVS_EX_FULLROWSELECT = 0x20;
                const int LVS_EX_DOUBLEBUFFER = 0x10000;
                IntPtr st = UiTheme.SendMessage(Handle, LVM_GETEXTENDEDLISTVIEWSTYLE, IntPtr.Zero, IntPtr.Zero);
                int ns = (int)st.ToInt64();
                ns &= ~LVS_EX_GRIDLINES;
                ns |= LVS_EX_FULLROWSELECT | LVS_EX_DOUBLEBUFFER;
                UiTheme.SendMessage(Handle, LVM_SETEXTENDEDLISTVIEWSTYLE, new IntPtr(ns), new IntPtr(ns));
            }
            catch { }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = -1;
            try { ListViewHitTestInfo hit = HitTest(e.Location); if (hit != null && hit.Item != null) idx = hit.Item.Index; } catch { }
            if (idx != hoverIndex) { hoverIndex = idx; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverIndex != -1) { hoverIndex = -1; Invalidate(); }
        }

        protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
        {
            e.DrawDefault = false;
            Graphics g = e.Graphics;
            using (SolidBrush hb = new SolidBrush(P.header)) g.FillRectangle(hb, e.Bounds);
            using (Pen pen = new Pen(P.line, 1f))
                g.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            if (e.Header.TextAlign == HorizontalAlignment.Right) flags |= TextFormatFlags.Right;
            else if (e.Header.TextAlign == HorizontalAlignment.Center) flags |= TextFormatFlags.HorizontalCenter;
            else flags |= TextFormatFlags.Left;
            int pad = Math.Max(4, (int)Math.Round(8f * scale));
            Rectangle r = new Rectangle(e.Bounds.X + pad, e.Bounds.Y + 1, Math.Max(4, e.Bounds.Width - pad * 2), Math.Max(4, e.Bounds.Height - 2));
            TextRenderer.DrawText(g, e.Header.Text, headerFont, r, P.muted, flags);
        }

        protected override void OnDrawItem(DrawListViewItemEventArgs e)
        {
            e.DrawDefault = false;
            if (e.ItemIndex < 0 || e.Item == null) return;
            Graphics g = e.Graphics;
            bool sel = e.Item.Selected;
            bool hov = e.ItemIndex == hoverIndex;
            Color bg = sel ? UiTheme.Mix(P.card, P.accent, P.dark ? 0.24f : 0.10f)
                : (hov ? P.soft : (e.ItemIndex % 2 == 1 ? P.rowAlt : P.card));
            using (SolidBrush b = new SolidBrush(bg)) g.FillRectangle(b, e.Bounds);
            using (Pen pen = new Pen(P.line, 1f))
                g.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            if (sel)
            {
                using (SolidBrush ab = new SolidBrush(P.accent))
                    g.FillRectangle(ab, e.Bounds.Left, e.Bounds.Top, Math.Max(2, (int)Math.Round(3f * scale)), e.Bounds.Height);
            }
        }

        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            e.DrawDefault = false;
            if (e.Item == null || e.SubItem == null) return;
            Graphics g = e.Graphics;
            Color fg = e.Item.ForeColor;
            if (fg.IsEmpty) fg = ForeColor;
            TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            HorizontalAlignment al = HorizontalAlignment.Left;
            try { al = Columns[e.ColumnIndex].TextAlign; } catch { }
            if (al == HorizontalAlignment.Right) flags |= TextFormatFlags.Right;
            else if (al == HorizontalAlignment.Center) flags |= TextFormatFlags.HorizontalCenter;
            else flags |= TextFormatFlags.Left;
            int pad = Math.Max(4, (int)Math.Round(8f * scale));
            Rectangle r = new Rectangle(e.Bounds.X + pad, e.Bounds.Y, Math.Max(4, e.Bounds.Width - pad * 2), e.Bounds.Height);
            TextRenderer.DrawText(g, e.SubItem.Text ?? "", Font, r, fg, flags);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { headerFont.Dispose(); } catch { }
                try { if (rowImages != null) rowImages.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }
    }

    class QpListBox : ListBox
    {
        readonly Palette P;
        readonly float scale;
        int hoverIndex = -1;

        public QpListBox(Palette p, float dpiScale)
        {
            P = p ?? UiTheme.Build(false);
            scale = Math.Max(1f, dpiScale);
            DrawMode = DrawMode.OwnerDrawFixed;
            IntegralHeight = false;
            BorderStyle = BorderStyle.None;
            BackColor = P.card;
            ForeColor = P.ink;
            Font = UiTheme.Px(13.5f, FontStyle.Regular, scale);
            ItemHeight = (int)Math.Round(34f * scale);
            DoubleBuffered = true;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UiTheme.ApplyNativeControlTheme(this, P.dark);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = IndexFromPoint(e.Location);
            if (idx != hoverIndex) { hoverIndex = idx; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverIndex != -1) { hoverIndex = -1; Invalidate(); }
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            Graphics g = e.Graphics;
            bool sel = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            Color bg = sel ? UiTheme.Mix(P.card, P.accent, P.dark ? 0.24f : 0.10f)
                : (e.Index == hoverIndex ? P.soft : (e.Index % 2 == 1 ? P.rowAlt : P.card));
            using (SolidBrush b = new SolidBrush(bg)) g.FillRectangle(b, e.Bounds);
            if (sel)
            {
                using (SolidBrush ab = new SolidBrush(P.accent))
                    g.FillRectangle(ab, e.Bounds.Left, e.Bounds.Top, Math.Max(2, (int)Math.Round(3f * scale)), e.Bounds.Height);
            }
            string txt = "";
            try { txt = GetItemText(Items[e.Index]); } catch { txt = Convert.ToString(Items[e.Index]); }
            int pad = Math.Max(6, (int)Math.Round(13f * scale));
            Rectangle r = new Rectangle(e.Bounds.X + pad, e.Bounds.Y, Math.Max(4, e.Bounds.Width - pad * 2), e.Bounds.Height);
            TextRenderer.DrawText(g, txt ?? "", Font, r, sel ? P.ink : ForeColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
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

        // v3.1 frosted glass helpers: soft radial glow + ambient backdrop.
        public static void Glow(Graphics g, RectangleF r, Color center, int centerAlpha)
        {
            if (r.Width <= 1f || r.Height <= 1f) return;
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddEllipse(r);
                using (PathGradientBrush pgb = new PathGradientBrush(path))
                {
                    pgb.CenterPoint = new PointF(r.X + r.Width / 2f, r.Y + r.Height / 2f);
                    pgb.CenterColor = Color.FromArgb(Math.Max(0, Math.Min(255, centerAlpha)), center);
                    pgb.SurroundColors = new Color[] { Color.FromArgb(0, center) };
                    g.FillPath(pgb, path);
                }
            }
        }

        public static void Ambient(Graphics g, Palette p, int W, int H)
        {
            if (W <= 1 || H <= 1) return;
            Color c0, c1, c2;
            if (p.dark)
            {
                c0 = UiTheme.Hex("#090b11"); c1 = UiTheme.Hex("#08080c"); c2 = UiTheme.Hex("#0c0906");
            }
            else
            {
                c0 = UiTheme.Hex("#edf2fb"); c1 = UiTheme.Hex("#f4f4f9"); c2 = UiTheme.Hex("#fbf2e9");
            }
            using (LinearGradientBrush bg = new LinearGradientBrush(new RectangleF(0, 0, W, H), c0, c2, 38f))
            {
                ColorBlend cb = new ColorBlend(3);
                cb.Colors = new Color[] { c0, c1, c2 };
                cb.Positions = new float[] { 0f, 0.56f, 1f };
                bg.InterpolationColors = cb;
                g.FillRectangle(bg, 0, 0, W, H);
            }
            int aa = 1;
            Glow(g, new RectangleF(W * 0.66f, -H * 0.18f, W * 0.56f, H * 0.58f), UiTheme.Hex("#ff9a2e"), (p.dark ? 46 : 76) * aa);
            Glow(g, new RectangleF(-W * 0.16f, H * 0.08f, W * 0.54f, H * 0.62f), UiTheme.Hex("#4f8cff"), (p.dark ? 38 : 50) * aa);
            Glow(g, new RectangleF(W * 0.50f, H * 0.60f, W * 0.54f, H * 0.52f), UiTheme.Hex("#38c7a6"), (p.dark ? 26 : 38) * aa);
            Glow(g, new RectangleF(W * 0.18f, H * 0.56f, W * 0.40f, H * 0.42f), UiTheme.Hex("#9b7cff"), (p.dark ? 22 : 30) * aa);
        }

        public static void Card(Graphics g, Palette p, float x, float y, float w, float h)
        {
            if (w <= 1 || h <= 1) return;
            float rad = 16f;
            Color shadowCol = p.dark ? Color.Black : Color.FromArgb(18, 26, 44);
            FillRound(g, new RectangleF(x, y + 2.4f, w, h), rad + 1f, UiTheme.A(shadowCol, p.dark ? 46 : 11));
            using (GraphicsPath path = RoundRect(new RectangleF(x, y, w, h), rad))
            {
                Color[] cols = p.dark
                    ? new Color[] { Color.FromArgb(200, 40, 42, 50), Color.FromArgb(176, 34, 35, 42), Color.FromArgb(208, 24, 24, 30) }
                    : new Color[] { Color.FromArgb(216, 255, 255, 255), Color.FromArgb(190, 255, 255, 255), Color.FromArgb(232, 250, 251, 254) };
                using (LinearGradientBrush fill = new LinearGradientBrush(
                    new RectangleF(x, y - 1f, Math.Max(2f, w), Math.Max(2f, h + 2f)), cols[0], cols[2], LinearGradientMode.Vertical))
                {
                    ColorBlend cb = new ColorBlend(3);
                    cb.Colors = cols;
                    cb.Positions = new float[] { 0f, 0.36f, 1f };
                    fill.InterpolationColors = cb;
                    g.FillPath(fill, path);
                }
                using (Pen pen = new Pen(p.dark ? Color.FromArgb(56, 255, 255, 255) : Color.FromArgb(72, 150, 166, 195), 1f))
                    g.DrawPath(pen, path);
            }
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
