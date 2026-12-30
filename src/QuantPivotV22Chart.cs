using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace QuantPivot
{
    partial class MainForm
    {
        // ======================= v2.2 K-line chart =======================

        static string V22FmtVol(double v)
        {
            if (!Ok(v) || v <= 0) return "—";
            if (v >= 100000000) return (v / 100000000.0).ToString("F2", CultureInfo.InvariantCulture) + "亿";
            if (v >= 10000) return (v / 10000.0).ToString("F2", CultureInfo.InvariantCulture) + "万";
            return v.ToString("N0", CultureInfo.InvariantCulture);
        }

        static float V22MapY(double v, double mn, double mx, RectangleF r)
        {
            if (mx - mn < 1e-12) return r.Y + r.Height / 2f;
            return r.Bottom - (float)((v - mn) / (mx - mn)) * r.Height;
        }

        static void V22DrawSeries(Graphics g, Color color, double[] arr, int start, int count, double mn, double mx, RectangleF plot, float width)
        {
            if (arr == null || arr.Length == 0) return;
            using (Pen pen = new Pen(color, width))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                List<PointF> pts = new List<PointF>();
                float step = plot.Width / Math.Max(1, count);
                for (int i = 0; i < count; i++)
                {
                    int idx = start + i;
                    if (idx < 0 || idx >= arr.Length) continue;
                    double v = arr[idx];
                    if (double.IsNaN(v)) { if (pts.Count >= 2) g.DrawLines(pen, pts.ToArray()); pts.Clear(); continue; }
                    float x = plot.X + (i + 0.5f) * step;
                    float y = V22MapY(v, mn, mx, plot);
                    pts.Add(new PointF(x, y));
                }
                if (pts.Count >= 2) g.DrawLines(pen, pts.ToArray());
            }
        }

        void V22DrawKlineChart(Graphics g, Palette p, RectangleF r, KlineSeries ks)
        {
            klineRect = r;
            klinePlotRect = RectangleF.Empty;
            if (ks == null)
            {
                DrawKit.Center(g, klineLoading ? "K线加载中…" : "选择标的后加载K线", f12, p.muted, r.X, r.Y, r.Width, r.Height, false);
                return;
            }
            if (!ks.ok || ks.bars == null || ks.bars.Count < 2)
            {
                string msg = string.IsNullOrEmpty(ks.error) ? "暂无K线数据" : ("暂无K线数据：" + ks.error);
                DrawKit.Center(g, msg, f12, p.muted, r.X, r.Y, r.Width, r.Height, true);
                return;
            }
            int total = ks.bars.Count;
            int count = Math.Max(20, Math.Min(klineCount, total));
            if (count > total) count = total;
            int start = total - count;
            float axisW = 46f, labelH = 16f;
            RectangleF plotAll = new RectangleF(r.X, r.Y, r.Width - axisW, r.Height - labelH);
            float priceH = (float)Math.Floor(plotAll.Height * 0.69f);
            RectangleF priceRect = new RectangleF(plotAll.X, plotAll.Y, plotAll.Width, priceH);
            RectangleF subRect = new RectangleF(plotAll.X, plotAll.Y + priceH + 8f, plotAll.Width, Math.Max(24f, plotAll.Height - priceH - 8f));
            klinePlotRect = priceRect; klineStartIndex = start; klineVisibleCount = count;

            double[] c = Quant.Closes(ks.bars);
            double[] ma5 = Quant.SMA(c, 5), ma10 = Quant.SMA(c, 10), ma20 = Quant.SMA(c, 20), ma60 = Quant.SMA(c, 60);
            double[] bu, bm, bl;
            Quant.BOLL(ks.bars, out bu, out bm, out bl);
            double mn = double.MaxValue, mx = double.MinValue;
            for (int i = start; i < total; i++)
            {
                if (ks.bars[i].low < mn) mn = ks.bars[i].low;
                if (ks.bars[i].high > mx) mx = ks.bars[i].high;
                if (klineMaMode == "boll")
                {
                    if (i < bu.Length && !double.IsNaN(bu[i]) && bu[i] > mx) mx = bu[i];
                    if (i < bl.Length && !double.IsNaN(bl[i]) && bl[i] < mn) mn = bl[i];
                }
            }
            if (mx <= mn) { mx = mn + 1; }
            double pad = (mx - mn) * 0.05;
            mn -= pad; mx += pad;
            float step = priceRect.Width / count;
            float bodyW = Math.Max(2f, step * 0.62f);

            // grid + y labels
            using (Pen grid = new Pen(p.line, 1f)) { grid.DashStyle = DashStyle.Dash; }
            for (int i = 0; i <= 4; i++)
            {
                float gy = priceRect.Y + priceRect.Height * i / 4f;
                using (Pen grid = new Pen(p.line, 1f)) g.DrawLine(grid, priceRect.X, gy, priceRect.Right, gy);
                double val = mx - (mx - mn) * i / 4.0;
                DrawKit.Left(g, val.ToString("F2", CultureInfo.InvariantCulture), f10, p.muted, priceRect.Right + 6, gy - 8, axisW - 4, 16, false);
            }

            // candles
            for (int i = 0; i < count; i++)
            {
                Bar b = ks.bars[start + i];
                float x = priceRect.X + (i + 0.5f) * step;
                float yh = V22MapY(b.high, mn, mx, priceRect);
                float yl = V22MapY(b.low, mn, mx, priceRect);
                float yo = V22MapY(b.open, mn, mx, priceRect);
                float yc = V22MapY(b.close, mn, mx, priceRect);
                Color col = b.close >= b.open ? p.rise : p.fall;
                using (Pen wick = new Pen(col, 1f)) g.DrawLine(wick, x, yh, x, yl);
                float top = Math.Min(yo, yc);
                float hgt = Math.Max(1f, Math.Abs(yc - yo));
                using (SolidBrush body = new SolidBrush(col)) g.FillRectangle(body, x - bodyW / 2f, top, bodyW, hgt);
            }

            // overlays
            if (klineMaMode == "boll")
            {
                V22DrawSeries(g, p.accent2, bu, start, count, mn, mx, priceRect, 1.2f);
                V22DrawSeries(g, p.warn, bm, start, count, mn, mx, priceRect, 1.2f);
                V22DrawSeries(g, p.fall, bl, start, count, mn, mx, priceRect, 1.2f);
            }
            else
            {
                V22DrawSeries(g, p.accent2, ma5, start, count, mn, mx, priceRect, 1.2f);
                V22DrawSeries(g, p.warn, ma10, start, count, mn, mx, priceRect, 1.2f);
                V22DrawSeries(g, p.accent, ma20, start, count, mn, mx, priceRect, 1.4f);
                V22DrawSeries(g, p.muted, ma60, start, count, mn, mx, priceRect, 1.1f);
            }

            // signal markers (B/S) from historical rule
            List<SignalPoint> marks = Quant.Markers(ks.bars);
            foreach (SignalPoint sp in marks)
            {
                if (sp.index < start || sp.index >= total) continue;
                int vi = sp.index - start;
                float x = priceRect.X + (vi + 0.5f) * step;
                if (sp.kind == "B")
                {
                    float y = V22MapY(ks.bars[sp.index].low, mn, mx, priceRect) + 4;
                    DrawKit.Center(g, "B", f11b, p.rise, x - 8, Math.Min(priceRect.Bottom - 14, y), 16, 14, false);
                }
                else
                {
                    float y = V22MapY(ks.bars[sp.index].high, mn, mx, priceRect) - 18;
                    DrawKit.Center(g, "S", f11b, p.fall, x - 8, Math.Max(priceRect.Y, y), 16, 14, false);
                }
            }

            // crosshair
            if (klineHoverIdx >= start && klineHoverIdx < total)
            {
                int vi = klineHoverIdx - start;
                float cx = priceRect.X + (vi + 0.5f) * step;
                float cyv = V22MapY(ks.bars[klineHoverIdx].close, mn, mx, priceRect);
                using (Pen ch = new Pen(p.strong, 1f))
                {
                    ch.DashStyle = DashStyle.Dash;
                    g.DrawLine(ch, cx, priceRect.Y, cx, subRect.Bottom);
                    g.DrawLine(ch, priceRect.X, cyv, priceRect.Right, cyv);
                }
                using (SolidBrush dot = new SolidBrush(p.accent)) g.FillEllipse(dot, cx - 3, cyv - 3, 6, 6);
            }

            // sub panel
            string subLabel = "成交量";
            if (klineSub == "macd") subLabel = "MACD(12,26,9)";
            else if (klineSub == "kdj") subLabel = "KDJ(9,3,3)";
            else if (klineSub == "rsi") subLabel = "RSI(14)";
            DrawKit.Left(g, subLabel, f10, p.muted, subRect.X, subRect.Y - 2, 120, 14, false);
            if (klineSub == "macd")
            {
                double[] dif, dea, hist; Quant.MACD(ks.bars, out dif, out dea, out hist);
                double amax = 0.0001;
                for (int i = start; i < total; i++) amax = Math.Max(amax, Math.Max(Math.Abs(dif[i]), Math.Max(Math.Abs(dea[i]), Math.Abs(hist[i]))));
                double smn = -amax, smx = amax;
                RectangleF sr = new RectangleF(subRect.X, subRect.Y + 12, subRect.Width, subRect.Height - 12);
                float zeroY = V22MapY(0, smn, smx, sr);
                using (Pen z = new Pen(p.line, 1f)) g.DrawLine(z, sr.X, zeroY, sr.Right, zeroY);
                for (int i = 0; i < count; i++)
                {
                    int idx = start + i;
                    float x = sr.X + (i + 0.5f) * step;
                    float y = V22MapY(hist[idx], smn, smx, sr);
                    float top = Math.Min(y, zeroY), hgt = Math.Max(1f, Math.Abs(y - zeroY));
                    Color col = hist[idx] >= 0 ? p.rise : p.fall;
                    using (SolidBrush b = new SolidBrush(p.dark ? UiTheme.A(col, 190) : UiTheme.A(col, 170))) g.FillRectangle(b, x - bodyW / 2f, top, bodyW, hgt);
                }
                V22DrawSeries(g, p.accent2, dif, start, count, smn, smx, sr, 1.1f);
                V22DrawSeries(g, p.warn, dea, start, count, smn, smx, sr, 1.1f);
            }
            else if (klineSub == "kdj")
            {
                double[] k, d, j; Quant.KDJ(ks.bars, out k, out d, out j);
                double smn = 0, smx = 100;
                for (int i = start; i < total; i++) { smn = Math.Min(smn, Math.Min(k[i], Math.Min(d[i], j[i]))); smx = Math.Max(smx, Math.Max(k[i], Math.Max(d[i], j[i]))); }
                RectangleF sr = new RectangleF(subRect.X, subRect.Y + 12, subRect.Width, subRect.Height - 12);
                using (Pen refp = new Pen(p.line, 1f)) g.DrawLine(refp, sr.X, V22MapY(80, smn, smx, sr), sr.Right, V22MapY(80, smn, smx, sr));
                using (Pen refp = new Pen(p.line, 1f)) g.DrawLine(refp, sr.X, V22MapY(20, smn, smx, sr), sr.Right, V22MapY(20, smn, smx, sr));
                V22DrawSeries(g, p.accent, k, start, count, smn, smx, sr, 1.1f);
                V22DrawSeries(g, p.warn, d, start, count, smn, smx, sr, 1.1f);
                V22DrawSeries(g, p.live, j, start, count, smn, smx, sr, 1.1f);
            }
            else if (klineSub == "rsi")
            {
                double[] rsi = Quant.RSI(ks.bars, 14);
                RectangleF sr = new RectangleF(subRect.X, subRect.Y + 12, subRect.Width, subRect.Height - 12);
                using (Pen refp = new Pen(p.warn, 1f)) { refp.DashStyle = DashStyle.Dash; g.DrawLine(refp, sr.X, V22MapY(70, 0, 100, sr), sr.Right, V22MapY(70, 0, 100, sr)); }
                using (Pen refp = new Pen(p.line, 1f)) { refp.DashStyle = DashStyle.Dash; g.DrawLine(refp, sr.X, V22MapY(30, 0, 100, sr), sr.Right, V22MapY(30, 0, 100, sr)); }
                V22DrawSeries(g, p.accent, rsi, start, count, 0, 100, sr, 1.3f);
            }
            else
            {
                double vmax = 0.0001;
                for (int i = start; i < total; i++) if (ks.bars[i].volume > vmax) vmax = ks.bars[i].volume;
                RectangleF sr = new RectangleF(subRect.X, subRect.Y + 12, subRect.Width, subRect.Height - 12);
                for (int i = 0; i < count; i++)
                {
                    Bar b = ks.bars[start + i];
                    float x = sr.X + (i + 0.5f) * step;
                    float bh = (float)Math.Max(1, b.volume / vmax * sr.Height);
                    Color col = b.close >= b.open ? p.rise : p.fall;
                    using (SolidBrush br = new SolidBrush(p.dark ? UiTheme.A(col, 180) : UiTheme.A(col, 150)))
                        g.FillRectangle(br, x - bodyW / 2f, sr.Bottom - bh, bodyW, bh);
                }
            }

            // date axis labels
            int[] picks = { start, start + count / 2, total - 1 };
            float ly = r.Bottom - labelH;
            for (int i = 0; i < picks.Length; i++)
            {
                string dt = ks.bars[picks[i]].date ?? "";
                if (ks.period == "m60" && dt.Length >= 16) dt = dt.Substring(5, 11);
                else if (dt.Length >= 10) dt = dt.Substring(0, 10);
                if (i == 0) DrawKit.Left(g, dt, f10, p.muted, plotAll.X, ly, plotAll.Width / 2f, labelH, false);
                else if (i == 1) DrawKit.Center(g, dt, f10, p.muted, plotAll.X, ly, plotAll.Width, labelH, false);
                else DrawKit.Right(g, dt, f10, p.muted, plotAll.X, ly, plotAll.Width, labelH, false);
            }
        }

        void V22DrawMacroStrip(Graphics g, Palette p, float x, float y, float w)
        {
            DrawKit.Card(g, p, x, y, w, 64);
            DrawKit.Left(g, "全球关联", f13b, p.ink, x + 16, y + 10, 80, 22, false);
            DrawKit.Left(g, "纳指/美股/黄金/铜（国际盘）", f10, p.muted, x + 16, y + 34, 150, 18, true);
            if (macroList == null || macroList.Count == 0)
            {
                DrawKit.Left(g, macroLoading ? "加载中…" : "暂无数据（接口不可用时不显示）", f12, p.muted, x + 170, y, w - 190, 64, false);
                return;
            }
            float sx = x + 168;
            float avail = w - 184;
            int show = Math.Min(macroList.Count, 5);
            float cellW = avail / show;
            for (int i = 0; i < show; i++)
            {
                MacroQuote m = macroList[i];
                float mx = sx + i * cellW;
                DrawKit.Left(g, m.name, f10, p.muted, mx, y + 10, cellW - 8, 16, true);
                DrawKit.Left(g, m.text, f12b, p.ink, mx, y + 26, cellW - 8, 20, true);
                DrawKit.Right(g, PctText(m.pct), f11b, UpDownColor(p, m.pct), mx, y + 10, cellW - 10, 16, true);
            }
        }

        // ======================= simple equity curve =======================

        void V22DrawEquityChart(Graphics g, Palette p, RectangleF r, List<double> eq, List<double> bench)
        {
            using (SolidBrush bg = new SolidBrush(p.soft)) g.FillRectangle(bg, r);
            using (Pen pen = new Pen(p.line, 1f))
            {
                g.DrawLine(pen, r.X, r.Y + r.Height * 0.25f, r.Right, r.Y + r.Height * 0.25f);
                g.DrawLine(pen, r.X, r.Y + r.Height * 0.5f, r.Right, r.Y + r.Height * 0.5f);
                g.DrawLine(pen, r.X, r.Y + r.Height * 0.75f, r.Right, r.Y + r.Height * 0.75f);
            }
            if (eq == null || eq.Count < 2) { DrawKit.Center(g, "回测加载中…", f12, p.muted, r.X, r.Y, r.Width, r.Height, false); return; }
            double mn = double.MaxValue, mx = double.MinValue;
            for (int i = 0; i < eq.Count; i++) { if (eq[i] < mn) mn = eq[i]; if (eq[i] > mx) mx = eq[i]; }
            if (bench != null) for (int i = 0; i < bench.Count; i++) { if (bench[i] < mn) mn = bench[i]; if (bench[i] > mx) mx = bench[i]; }
            if (mx - mn < 1e-6) { mx += 0.05; mn -= 0.05; }
            float pad = 8f;
            RectangleF pr = new RectangleF(r.X + pad, r.Y + pad, r.Width - pad * 2, r.Height - pad * 2);
            if (bench != null && bench.Count >= 2)
            {
                PointF[] bp = new PointF[bench.Count];
                for (int i = 0; i < bench.Count; i++) bp[i] = new PointF(pr.X + pr.Width * i / (bench.Count - 1), V22MapY(bench[i], mn, mx, pr));
                using (Pen pen = new Pen(p.muted, 1.2f)) { pen.DashStyle = DashStyle.Dash; g.DrawLines(pen, bp); }
            }
            PointF[] pts = new PointF[eq.Count];
            for (int i = 0; i < eq.Count; i++) pts[i] = new PointF(pr.X + pr.Width * i / (eq.Count - 1), V22MapY(eq[i], mn, mx, pr));
            using (Pen pen = new Pen(p.accent, 1.8f)) { pen.LineJoin = LineJoin.Round; g.DrawLines(pen, pts); }
            DrawKit.Left(g, "策略", f10, p.accent, r.X + 8, r.Y + 4, 40, 14, false);
            DrawKit.Left(g, "沪深300", f10, p.muted, r.X + 46, r.Y + 4, 60, 14, false);
        }
    }

    // ======================= rules dialog =======================

    class PlanRulesDialog : Form
    {
        public PlanConfig Config;
        PlanConfig src;
        PortfolioData pdata;
        PortfolioState pstate;
        TextBox tbCash, tbBand, tbMinDiff, tbMinTrade, tbMaxOrders, tbGuard;
        CheckBox cbShort;
        List<TextBox> weightBoxes = new List<TextBox>();
        List<PortfolioFund> funds = new List<PortfolioFund>();
        Panel panel;

        public PlanRulesDialog(PlanConfig cfg, PortfolioData data, PortfolioState st, Palette pal)
        {
            src = cfg ?? new PlanConfig();
            pdata = data; pstate = st;
            Text = "操作单规则设置";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            ClientSize = new Size(540, 620);
            BackColor = Color.White;
            try { if (cfg != null) { } } catch { }
            if (st != null && st.ActiveFunds != null) funds = new List<PortfolioFund>(st.ActiveFunds);

            panel = new Panel();
            panel.Location = new Point(0, 0);
            panel.Size = new Size(540, 548);
            panel.AutoScroll = true;
            Controls.Add(panel);

            int y = 14;
            AddLabel("可用现金（元）", 18, y); tbCash = AddBox(200, y, Fmt(src.cash)); y += 36;
            AddLabel("再平衡带宽（百分点，|偏离|≥此值）", 18, y); tbBand = AddBox(380, y, src.band.ToString("F1", CultureInfo.InvariantCulture)); y += 36;
            AddLabel("单只最小差额（元）", 18, y); tbMinDiff = AddBox(200, y, src.minDiff.ToString("F0", CultureInfo.InvariantCulture)); y += 36;
            AddLabel("单笔最低金额（元）", 18, y); tbMinTrade = AddBox(200, y, src.minTrade.ToString("F0", CultureInfo.InvariantCulture)); y += 36;
            AddLabel("单日最多可执行笔数", 18, y); tbMaxOrders = AddBox(200, y, src.maxOrders.ToString(CultureInfo.InvariantCulture)); y += 36;
            AddLabel("C类/未识别份额持有保护（天，<此天数冻结卖出）", 18, y); tbGuard = AddBox(380, y, src.feeGuardDays.ToString(CultureInfo.InvariantCulture)); y += 36;
            cbShort = new CheckBox();
            cbShort.Text = "启用短线波段信号（跌破MA20+MACD走弱 卖50%；RSI>75 或 回撤>5%且破MA10 止盈50%）";
            cbShort.Location = new Point(120, y); cbShort.Size = new Size(390, 38); cbShort.Font = UI(11); cbShort.Checked = src.enableShortTerm;
            panel.Controls.Add(cbShort); y += 46;

            AddLabel("目标权重（%，合计必须 = 100）", 18, y); y += 26;
            foreach (PortfolioFund f in funds)
            {
                Label lb = new Label();
                lb.Text = f.code + "  " + f.name;
                lb.Location = new Point(24, y + 4); lb.Size = new Size(300, 22); lb.Font = UI(11); lb.AutoEllipsis = true;
                panel.Controls.Add(lb);
                TextBox tb = new TextBox();
                tb.Location = new Point(340, y); tb.Size = new Size(90, 24); tb.Font = UI(11);
                tb.Text = PlanStore.WeightOf(src, f.code).ToString("0.##", CultureInfo.InvariantCulture);
                panel.Controls.Add(tb); weightBoxes.Add(tb);
                Label pc = new Label(); pc.Text = "%"; pc.Location = new Point(438, y + 4); pc.Size = new Size(24, 20); pc.Font = UI(11);
                panel.Controls.Add(pc);
                y += 30;
            }
            y += 10;
            Button btnReset = new Button(); btnReset.Text = "恢复默认值"; btnReset.Location = new Point(24, 568); btnReset.Size = new Size(96, 32); btnReset.Font = UI(11);
            btnReset.Click += delegate { ResetDefaults(); };
            Controls.Add(btnReset);
            Button btnCancel = new Button(); btnCancel.Text = "取消"; btnCancel.Location = new Point(340, 568); btnCancel.Size = new Size(78, 32); btnCancel.Font = UI(11);
            btnCancel.DialogResult = DialogResult.Cancel;
            Controls.Add(btnCancel);
            Button btnOk = new Button(); btnOk.Text = "保存并重算"; btnOk.Location = new Point(426, 568); btnOk.Size = new Size(96, 32); btnOk.Font = UI(11, true);
            btnOk.BackColor = pal != null ? pal.accent : Color.FromArgb(62, 99, 221); btnOk.ForeColor = Color.White; btnOk.FlatStyle = FlatStyle.Flat; btnOk.FlatAppearance.BorderSize = 0;
            btnOk.Click += delegate { if (Collect()) { DialogResult = DialogResult.OK; Close(); } };
            Controls.Add(btnOk);
            AcceptButton = btnOk; CancelButton = btnCancel;
        }

        static Font UI(float px) { return new Font(UiTheme.FontName, px, FontStyle.Regular, GraphicsUnit.Pixel); }
        static Font UI(float px, bool bold) { return new Font(UiTheme.FontName, px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel); }
        static string Fmt(double v) { return v.ToString("0.##", CultureInfo.InvariantCulture); }

        void AddLabel(string text, int x, int y)
        {
            Label lb = new Label(); lb.Text = text; lb.Location = new Point(x, y + 4); lb.Size = new Size(360, 22); lb.Font = UI(11);
            panel.Controls.Add(lb);
        }
        TextBox AddBox(int x, int y, string val)
        {
            TextBox tb = new TextBox(); tb.Location = new Point(x, y); tb.Size = new Size(96, 24); tb.Font = UI(11); tb.Text = val;
            panel.Controls.Add(tb); return tb;
        }

        static bool ParseNum(string s, out double v)
        {
            s = (s ?? "").Trim();
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return true;
            return double.TryParse(s, NumberStyles.Float, CultureInfo.CurrentCulture, out v);
        }

        void ResetDefaults()
        {
            PlanConfig d = new PlanConfig();
            tbCash.Text = Fmt(d.cash); tbBand.Text = Fmt(d.band); tbMinDiff.Text = Fmt(d.minDiff); tbMinTrade.Text = Fmt(d.minTrade);
            tbMaxOrders.Text = d.maxOrders.ToString(CultureInfo.InvariantCulture); tbGuard.Text = d.feeGuardDays.ToString(CultureInfo.InvariantCulture);
            cbShort.Checked = d.enableShortTerm;
            for (int i = 0; i < funds.Count; i++)
                weightBoxes[i].Text = PlanStore.DefaultWeight(funds[i].code, true).ToString("0.##", CultureInfo.InvariantCulture);
        }

        bool Collect()
        {
            double cash, band, minDiff, minTrade, guard; int maxOrders;
            if (!ParseNum(tbCash.Text, out cash) || cash < 0) { MessageBox.Show("可用现金需为不小于0的数字"); return false; }
            if (!ParseNum(tbBand.Text, out band) || band < 0 || band > 100) { MessageBox.Show("再平衡带宽需在 0–100 之间"); return false; }
            if (!ParseNum(tbMinDiff.Text, out minDiff) || minDiff < 0) { MessageBox.Show("最小差额需为不小于0的数字"); return false; }
            if (!ParseNum(tbMinTrade.Text, out minTrade) || minTrade <= 0) { MessageBox.Show("单笔最低金额需大于0"); return false; }
            if (!int.TryParse(tbMaxOrders.Text.Trim(), out maxOrders) || maxOrders < 1 || maxOrders > 20) { MessageBox.Show("单日最多笔数需为 1–20 的整数"); return false; }
            if (!ParseNum(tbGuard.Text, out guard) || guard < 0 || guard > 365) { MessageBox.Show("持有保护天数需在 0–365 之间"); return false; }
            double sum = 0; double[] ws = new double[weightBoxes.Count];
            for (int i = 0; i < weightBoxes.Count; i++)
            {
                if (!ParseNum(weightBoxes[i].Text, out ws[i]) || ws[i] < 0 || ws[i] > 100) { MessageBox.Show("目标权重需在 0–100 之间"); return false; }
                sum += ws[i];
            }
            if (Math.Abs(sum - 100.0) > 0.05)
            {
                MessageBox.Show("目标权重合计必须等于 100%（当前 " + sum.ToString("0.##", CultureInfo.InvariantCulture) + "%），请调整后再保存。");
                return false;
            }
            PlanConfig c = new PlanConfig();
            c.cash = cash; c.band = band; c.minDiff = minDiff; c.minTrade = minTrade; c.maxOrders = maxOrders;
            c.enableShortTerm = cbShort.Checked; c.feeGuardDays = (int)Math.Round(guard);
            c.attackRatio = src.attackRatio; c.neutralRatio = src.neutralRatio; c.defenseRatio = src.defenseRatio;
            c.targets = new List<PlanTarget>();
            HashSet<string> done = new HashSet<string>();
            for (int i = 0; i < funds.Count; i++)
            {
                PlanTarget t = new PlanTarget(); t.code = funds[i].code; t.weight = ws[i];
                c.targets.Add(t); done.Add(funds[i].code);
            }
            if (src.targets != null)
            {
                foreach (PlanTarget t in src.targets)
                    if (t != null && !done.Contains(t.code)) { PlanTarget nt = new PlanTarget(); nt.code = t.code; nt.weight = t.weight; c.targets.Add(nt); }
            }
            c.isDefault = false;
            Config = c;
            return true;
        }
    }

    // ======================= Ctrl+K command palette =======================

    class CommandPaletteDialog : Form
    {
        TextBox box;
        ListBox list;
        System.Windows.Forms.Timer timer;
        int seq = 0;
        List<SearchItem> items = new List<SearchItem>();
        public SearchItem SelectedItem;
        public string Command = "";
        public string TradeSide = "";
        public string TradeCode = "";

        public CommandPaletteDialog(Palette pal)
        {
            Text = "快捷命令（Ctrl+K）";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            ClientSize = new Size(560, 420);
            BackColor = pal != null ? pal.card : Color.White;
            Label tip = new Label();
            tip.Text = "搜代码/名称（含美股：苹果、英伟达、NDX）；或「加仓 017141」「操作单」「美股」「涨跌停」";
            tip.Location = new Point(14, 10); tip.Size = new Size(530, 20); tip.Font = new Font(UiTheme.FontName, 11, FontStyle.Regular, GraphicsUnit.Pixel);
            tip.ForeColor = pal != null ? pal.muted : Color.Gray;
            Controls.Add(tip);
            box = new TextBox();
            box.Location = new Point(14, 34); box.Size = new Size(532, 30);
            box.Font = new Font(UiTheme.FontName, 15, FontStyle.Regular, GraphicsUnit.Pixel);
            box.BackColor = pal != null ? pal.soft : Color.FromArgb(241, 241, 239);
            box.ForeColor = pal != null ? pal.ink : Color.Black;
            box.BorderStyle = BorderStyle.FixedSingle;
            Controls.Add(box);
            list = new ListBox();
            list.Location = new Point(14, 74); list.Size = new Size(532, 328);
            list.Font = new Font(UiTheme.FontName, 12, FontStyle.Regular, GraphicsUnit.Pixel);
            list.IntegralHeight = false;
            list.DoubleClick += delegate { Pick(); };
            Controls.Add(list);
            timer = new System.Windows.Forms.Timer(); timer.Interval = 280;
            timer.Tick += delegate { timer.Stop(); DoSearch(); };
            box.TextChanged += delegate { timer.Stop(); timer.Start(); };
            box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Pick(); }
                else if (e.KeyCode == Keys.Escape) { Close(); }
                else if (e.KeyCode == Keys.Down && list.Items.Count > 0)
                {
                    e.SuppressKeyPress = true;
                    list.SelectedIndex = Math.Min(list.Items.Count - 1, list.SelectedIndex + 1);
                }
                else if (e.KeyCode == Keys.Up && list.Items.Count > 0)
                {
                    e.SuppressKeyPress = true;
                    list.SelectedIndex = Math.Max(0, list.SelectedIndex - 1);
                }
            };
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            box.Focus();
            ShowCommands();
        }

        void ShowCommands()
        {
            items = new List<SearchItem>();
            items.Add(Cmd("今日操作单 / 精确买卖金额", "plan"));
            items.Add(Cmd("信号中心 / 量化扫描", "plan_signals"));
            items.Add(Cmd("策略回测（沪深300）", "plan_backtest"));
            items.Add(Cmd("美股行情（纳指100 / 标普500 / 道指）", "us"));
            items.Add(Cmd("涨停 / 跌停池与涨跌分布", "limit"));
            items.Add(Cmd("刷新行情与资讯", "refresh"));
            FillList();
        }

        static SearchItem Cmd(string name, string code)
        {
            SearchItem it = new SearchItem(); it.code = code; it.name = name; it.kind = "__cmd"; it.typeLabel = "命令";
            return it;
        }

        void FillList()
        {
            list.Items.Clear();
            foreach (SearchItem it in items)
                list.Items.Add(it.kind == "__cmd" ? it.name : (it.name + "  " + it.code + " · " + it.typeLabel));
            if (list.Items.Count > 0) list.SelectedIndex = 0;
        }

        void DoSearch()
        {
            string q = box.Text.Trim();
            if (q.Length == 0) { ShowCommands(); return; }
            int mySeq = ++seq;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<SearchItem> res = new List<SearchItem>();
                try { res = MarketQuoteService.Search(q); } catch { }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (mySeq != seq || IsDisposed) return;
                        items = res;
                        FillList();
                    });
                }
                catch { }
            });
        }

        void Pick()
        {
            string q = box.Text.Trim();
            if (q.StartsWith("加仓") || q.StartsWith("减仓"))
            {
                string side = q.StartsWith("加仓") ? "buy" : "sell";
                string rest = q.Substring(2).Trim();
                string code = "";
                foreach (char ch in rest) { if (char.IsDigit(ch)) code += ch; else if (code.Length > 0) break; }
                if (code.Length == 6) { TradeSide = side; TradeCode = code; DialogResult = DialogResult.OK; Close(); return; }
            }
            if (list.SelectedIndex >= 0 && list.SelectedIndex < items.Count)
            {
                SearchItem it = items[list.SelectedIndex];
                if (it.kind == "__cmd") { Command = it.code; DialogResult = DialogResult.OK; Close(); return; }
                if (it.kind == "fund") { SelectedItem = it; DialogResult = DialogResult.OK; Close(); return; }
                SelectedItem = it; DialogResult = DialogResult.OK; Close(); return;
            }
            if (q.Length == 6) { DoSearch(); }
        }
    }
}
