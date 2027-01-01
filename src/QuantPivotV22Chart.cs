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
                string emptyMsg = klineLoading ? "K线加载中…" : (string.IsNullOrEmpty(klineEmptyReason) ? "选择标的后加载K线" : klineEmptyReason);
                DrawKit.Center(g, emptyMsg, f12, p.muted, r.X, r.Y, r.Width, r.Height, false);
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
            int maxOff = Math.Max(0, total - count);
            if (klinePanOffset < 0) klinePanOffset = 0;
            if (klinePanOffset > maxOff) klinePanOffset = maxOff;
            int endExclusive = total - klinePanOffset;
            int start = Math.Max(0, endExclusive - count);
            count = endExclusive - start;
            if (count < 2) { start = 0; endExclusive = total; count = total; klinePanOffset = 0; }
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
            for (int i = start; i < endExclusive; i++)
            {
                if (ks.bars[i].low < mn) mn = ks.bars[i].low;
                if (ks.bars[i].high > mx) mx = ks.bars[i].high;
                if (klineMaMode == "boll" && ks.period != "min")
                {
                    if (i < bu.Length && !double.IsNaN(bu[i]) && bu[i] > mx) mx = bu[i];
                    if (i < bl.Length && !double.IsNaN(bl[i]) && bl[i] < mn) mn = bl[i];
                }
            }
            if (mx <= mn) { mx = mn + 1; }
            double pad = (mx - mn) * 0.05;
            mn -= pad; mx += pad;
            float step = priceRect.Width / count;
            float bodyW = Math.Max(1.5f, Math.Min(12f, step * 0.62f));

            // grid + y labels（窄幅/低价 ETF 自动提高小数位，避免 1.59/1.59 重复刻度）
            using (Pen grid = new Pen(p.line, 1f)) { grid.DashStyle = DashStyle.Dash; }
            string yfmt = (mx - mn) < 0.15 ? "F3" : "F2";
            for (int i = 0; i <= 4; i++)
            {
                float gy = priceRect.Y + priceRect.Height * i / 4f;
                using (Pen grid = new Pen(p.line, 1f)) g.DrawLine(grid, priceRect.X, gy, priceRect.Right, gy);
                double val = mx - (mx - mn) * i / 4.0;
                DrawKit.Left(g, val.ToString(yfmt, CultureInfo.InvariantCulture), f10, p.muted, priceRect.Right + 6, gy - 8, axisW - 4, 16, false);
            }

            // 分时图：价格折线；其余周期：蜡烛图
            if (ks.period == "min")
            {
                V22DrawSeries(g, p.accent, c, start, count, mn, mx, priceRect, 1.6f);
            }
            else
            {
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
            }

            // overlays（分时图不叠均线/BOLL，保持分时曲线干净）
            if (ks.period != "min")
            {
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
            }

            // signal markers (B/S) from historical rule（分时图不叠加日线级别 B/S）
            if (ks.period != "min")
            {
                List<SignalPoint> marks = Quant.Markers(ks.bars);
                foreach (SignalPoint sp in marks)
                {
                    if (sp.index < start || sp.index >= endExclusive) continue;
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
            }

            // crosshair
            if (klineHoverIdx >= start && klineHoverIdx < endExclusive)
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
                for (int i = start; i < endExclusive; i++) amax = Math.Max(amax, Math.Max(Math.Abs(dif[i]), Math.Max(Math.Abs(dea[i]), Math.Abs(hist[i]))));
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
                for (int i = start; i < endExclusive; i++) { smn = Math.Min(smn, Math.Min(k[i], Math.Min(d[i], j[i]))); smx = Math.Max(smx, Math.Max(k[i], Math.Max(d[i], j[i]))); }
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
                for (int i = start; i < endExclusive; i++) if (ks.bars[i].volume > vmax) vmax = ks.bars[i].volume;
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
            int last = endExclusive - 1;
            int mid = start + Math.Max(0, (count - 1) / 2);
            int[] picks = { start, mid, last };
            float ly = r.Bottom - labelH;
            for (int i = 0; i < picks.Length; i++)
            {
                if (picks[i] < 0 || picks[i] >= total) continue;
                string dt = ks.bars[picks[i]].date ?? "";
                if (ks.period == "min" && dt.Length >= 16) dt = dt.Substring(11, 5);
                else if (KlineService.IsIntradayPeriod(ks.period) && dt.Length >= 16) dt = dt.Substring(5, 11);
                else if (dt.Length >= 10) dt = dt.Substring(0, 10);
                if (i == 0) DrawKit.Left(g, dt, f10, p.muted, plotAll.X, ly, plotAll.Width / 2f, labelH, false);
                else if (i == 1) DrawKit.Center(g, dt, f10, p.muted, plotAll.X, ly, plotAll.Width, labelH, false);
                else DrawKit.Right(g, dt, f10, p.muted, plotAll.X, ly, plotAll.Width, labelH, false);
            }
            // 历史区间/缩放状态水印（缩放/平移时提示当前窗口）
            if (ks.period != "min" && (count < total))
            {
                string span = "显示 " + count + " / " + total + " 根 · " + ks.bars[start].date.Substring(0, Math.Min(10, ks.bars[start].date.Length)) + " ~ " + ks.bars[last].date.Substring(0, Math.Min(10, ks.bars[last].date.Length));
                DrawKit.Right(g, span, f10, p.muted, plotAll.X, plotAll.Y + 2, plotAll.Width - 4, 14, true);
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

    // ======================= rules dialog (v2.4 themed / resizable) =======================

    class PlanRulesDialog : Form
    {
        public PlanConfig Config;
        PlanConfig src;
        PortfolioData pdata;
        PortfolioState pstate;
        Palette P;
        float k;

        Panel head, footer, scroll, body;
        static void EnablePanelDoubleBuffer(Control c)
        {
            try
            {
                System.Reflection.PropertyInfo pi = typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (pi != null) pi.SetValue(c, true, null);
            }
            catch { }
        }
        QpCardPanel cardBasic, cardShort, cardRisk, cardWeight;
        QpText tbCash, tbMinCash, tbCashAttack, tbCashNeutral, tbCashDefense, tbBatchDays, tbBand, tbCoreBand, tbMinDiff, tbMinTrade, tbMaxOrders, tbGuard, tbCooldownStop, tbCooldownReb;
        QpText[] basicFields;
        Label[] basicLabels;
        QpCheck cbCashAuto, cbBatchAuto;
        Button btnAdoptCash;
        QpText tbRiskTrade, tbRiskDaily, tbFundMax, tbSatMax, tbClusterMax, tbTop2Max, tbRiskContribMax, tbTrail, tbDayLoss, tbWeekLoss, tbMonthLoss;
        QpText[] riskFields;
        Label[] riskLabels;
        QpCheck cbRiskDefense, cbRiskTakeProfit;
        QpCheck cbShort;
        Label shortHint, sumLabel, errLabel;
        Button btnSuggest;
        string[] manualWeights;
        bool weightModeInit;
        List<QpText> weightBoxes = new List<QpText>();
        List<Panel> weightRows = new List<Panel>();
        List<Label> weightNames = new List<Label>();
        List<Label> weightPcts = new List<Label>();
        List<PortfolioFund> funds = new List<PortfolioFund>();
        Button btnReset, btnCancel, btnOk;

        Font fTitle, fSub, fSection, fLabel, fHint, fInput, fBtn, fSum;

        public PlanRulesDialog(PlanConfig cfg, PortfolioData data, PortfolioState st, Palette pal)
        {
            P = pal ?? UiTheme.Build(false);
            k = UiTheme.DpiScale(this);
            src = cfg ?? new PlanConfig();
            PlanStore.NormalizeConfig(src);
            pdata = data; pstate = st;
            if (st != null && st.ActiveFunds != null) funds = new List<PortfolioFund>(st.ActiveFunds);

            Text = "操作单规则设置";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = P.page;
            ForeColor = P.ink;
            ClientSize = new Size(UiTheme.S(740, k), UiTheme.S(720, k));
            MinimumSize = new Size(UiTheme.S(660, k), UiTheme.S(580, k));
            DoubleBuffered = true;
            KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            fTitle = UiTheme.Px(19f, FontStyle.Bold, k);
            fSub = UiTheme.Px(12f, FontStyle.Regular, k);
            fSection = UiTheme.Px(14.5f, FontStyle.Bold, k);
            fLabel = UiTheme.Px(12f, FontStyle.Regular, k);
            fHint = UiTheme.Px(11.5f, FontStyle.Regular, k);
            fInput = UiTheme.Px(13.5f, FontStyle.Regular, k);
            fBtn = UiTheme.Px(13f, FontStyle.Bold, k);
            fSum = UiTheme.Px(12.5f, FontStyle.Bold, k);

            head = new Panel();
            head.BackColor = P.card;
            head.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(P.line, 1f))
                    e.Graphics.DrawLine(pen, 0, head.Height - 1, head.Width, head.Height - 1);
            };
            Controls.Add(head);

            Label title = new Label();
            title.Text = "操作单规则设置";
            title.Font = fTitle; title.ForeColor = P.ink; title.BackColor = P.card;
            title.AutoSize = false; title.TextAlign = ContentAlignment.MiddleLeft;
            title.Name = "headTitle";
            head.Controls.Add(title);

            Label sub = new Label();
            sub.Text = "调整资金、目标权重、现金模式与 v4 风控/策略参数；保存后立即重算今日操作单";
            sub.Font = fSub; sub.ForeColor = P.muted; sub.BackColor = P.card;
            sub.AutoSize = false; sub.TextAlign = ContentAlignment.MiddleLeft;
            sub.Name = "headSub";
            head.Controls.Add(sub);

            footer = new Panel();
            footer.BackColor = P.card;
            footer.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(P.line, 1f))
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };
            Controls.Add(footer);

            scroll = new Panel();
            scroll.BackColor = P.page;
            scroll.AutoScroll = true;
            EnablePanelDoubleBuffer(scroll);
            scroll.HandleCreated += delegate { UiTheme.ApplyNativeControlTheme(scroll, P.dark); };
            Controls.Add(scroll);
            body = new Panel();
            body.BackColor = P.page;
            EnablePanelDoubleBuffer(body);
            scroll.Controls.Add(body);

            // -------- basic section --------
            cardBasic = new QpCardPanel(P);
            body.Controls.Add(cardBasic);
            Label tBasic = SectionTitle("资金与交易参数");
            cardBasic.Controls.Add(tBasic);

            tbCash = AddField(cardBasic, Fmt(src.cash));
            tbMinCash = AddField(cardBasic, Fmt(Math.Max(0, src.minCashReserve)));
            tbCashAttack = AddField(cardBasic, (src.cashRatioAttack * 100).ToString("0.#", CultureInfo.InvariantCulture));
            tbCashNeutral = AddField(cardBasic, (src.cashRatioNeutral * 100).ToString("0.#", CultureInfo.InvariantCulture));
            tbCashDefense = AddField(cardBasic, (src.cashRatioDefense * 100).ToString("0.#", CultureInfo.InvariantCulture));
            tbBatchDays = AddField(cardBasic, Math.Max(1, src.batchFixedDays).ToString(CultureInfo.InvariantCulture));
            tbBand = AddField(cardBasic, src.band.ToString("F1", CultureInfo.InvariantCulture));
            tbCoreBand = AddField(cardBasic, src.coreBand.ToString("F1", CultureInfo.InvariantCulture));
            tbMinDiff = AddField(cardBasic, src.minDiff.ToString("F0", CultureInfo.InvariantCulture));
            tbMinTrade = AddField(cardBasic, src.minTrade.ToString("F0", CultureInfo.InvariantCulture));
            tbMaxOrders = AddField(cardBasic, src.maxOrders.ToString(CultureInfo.InvariantCulture));
            tbGuard = AddField(cardBasic, src.feeGuardDays.ToString(CultureInfo.InvariantCulture));
            tbCooldownStop = AddField(cardBasic, src.stopCooldownDays.ToString(CultureInfo.InvariantCulture));
            tbCooldownReb = AddField(cardBasic, src.rebalanceCooldownDays.ToString(CultureInfo.InvariantCulture));
            basicFields = new QpText[] { tbCash, tbMinCash, tbCashAttack, tbCashNeutral, tbCashDefense, tbBatchDays, tbBand, tbCoreBand, tbMinDiff, tbMinTrade, tbMaxOrders, tbGuard, tbCooldownStop, tbCooldownReb };
            string[] names = new string[] {
                "可用现金（元；不猜支付宝余额，请手动核对）",
                "最低保留现金（元，硬底线，可高于可用现金）",
                "进攻档目标现金（% 总资产，推荐10）",
                "中性档目标现金（% 总资产，推荐20）",
                "防守档目标现金（% 总资产，推荐35）",
                "固定分批交易日数（2–5；自动模式忽略，1=一次性）",
                "卫星仓再平衡带宽（百分点，|偏离|≥此值）",
                "核心仓再平衡带宽（百分点，默认5）",
                "单只最小差额（元）",
                "单笔最低金额（元）",
                "单日最多可执行笔数（卖单优先，不丢卖单）",
                "持有保护（天；0=不冻结仅提示费用）",
                "止损/止盈后冷静期（交易日，默认5）",
                "普通再平衡卖出后冷静期（交易日，默认2）"
            };
            basicLabels = new Label[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                Label lb = new Label();
                lb.Text = names[i]; lb.Font = fLabel; lb.ForeColor = P.ink2; lb.BackColor = P.card;
                lb.AutoSize = false; lb.TextAlign = ContentAlignment.MiddleLeft; lb.AutoEllipsis = true;
                cardBasic.Controls.Add(lb);
                basicLabels[i] = lb;
            }
            cbCashAuto = new QpCheck(P, k, "自动配置模式（按当前持仓金额占比自动分配目标权重；只读预览，保留手工权重，可用现金仍需手填）", src.cashMode == "auto");
            cbCashAuto.Font = UiTheme.Px(12.5f, FontStyle.Regular, k);
            cbCashAuto.BackColor = P.card; cbCashAuto.ForeColor = P.ink;
            cardBasic.Controls.Add(cbCashAuto);
            cbBatchAuto = new QpCheck(P, k, "自动跨日分批（组合缺口≤3%总资产 1 天；3–10% 2 天；>10% 3 天；同基金同日合并 1 笔）", src.batchMode == "auto");
            cbBatchAuto.Font = UiTheme.Px(12.5f, FontStyle.Regular, k);
            cbBatchAuto.BackColor = P.card; cbBatchAuto.ForeColor = P.ink;
            cardBasic.Controls.Add(cbBatchAuto);
            btnAdoptCash = new QpButton("采用推荐现金 10/20/35%", P, false, false);
            btnAdoptCash.Font = UiTheme.Px(12.5f, FontStyle.Bold, k);
            btnAdoptCash.Click += delegate { tbCashAttack.Box.Text = "10"; tbCashNeutral.Box.Text = "20"; tbCashDefense.Box.Text = "35"; };
            cardBasic.Controls.Add(btnAdoptCash);

            // -------- short-term section --------
            cardShort = new QpCardPanel(P);
            body.Controls.Add(cardShort);
            cardShort.Controls.Add(SectionTitle("短线波段信号"));
            cbShort = new QpCheck(P, k, "启用短线波段信号", src.enableShortTerm);
            cbShort.Font = UiTheme.Px(13f, FontStyle.Regular, k);
            cbShort.BackColor = P.card; cbShort.ForeColor = P.ink;
            cardShort.Controls.Add(cbShort);
            shortHint = new Label();
            shortHint.Text = "启用后按类型化 StopMatrix：趋势破MA20/MACD或-10%止损；+1R卖1/3、+2R再卖剩余1/2（记档，不重复）；时间止损仅对真实买入份额生效";
            shortHint.Font = fHint; shortHint.ForeColor = P.muted; shortHint.BackColor = P.card;
            shortHint.AutoSize = false; shortHint.TextAlign = ContentAlignment.MiddleLeft; shortHint.AutoEllipsis = true;
            cardShort.Controls.Add(shortHint);

            // -------- v3 risk / discipline section --------
            cardRisk = new QpCardPanel(P);
            body.Controls.Add(cardRisk);
            cardRisk.Controls.Add(SectionTitle("风控、仓位上限与纪律参数"));
            tbRiskTrade = AddField(cardRisk, (src.riskPerTradePct * 100).ToString("0.###", CultureInfo.InvariantCulture));
            tbRiskDaily = AddField(cardRisk, (src.maxDailyRiskPct * 100).ToString("0.###", CultureInfo.InvariantCulture));
            tbFundMax = AddField(cardRisk, src.coreMaxFundPct.ToString("0.#", CultureInfo.InvariantCulture));
            tbSatMax = AddField(cardRisk, src.satMaxFundPct.ToString("0.#", CultureInfo.InvariantCulture));
            tbClusterMax = AddField(cardRisk, src.maxClusterPct.ToString("0.#", CultureInfo.InvariantCulture));
            tbTop2Max = AddField(cardRisk, src.top2MaxPct.ToString("0.#", CultureInfo.InvariantCulture));
            tbRiskContribMax = AddField(cardRisk, src.riskContribMaxPct.ToString("0.#", CultureInfo.InvariantCulture));
            tbTrail = AddField(cardRisk, src.trailingDrawdownPct.ToString("0.#", CultureInfo.InvariantCulture));
            tbDayLoss = AddField(cardRisk, (src.dailyLossLimitPct * 100).ToString("0.###", CultureInfo.InvariantCulture));
            tbWeekLoss = AddField(cardRisk, (src.weeklyLossLimitPct * 100).ToString("0.###", CultureInfo.InvariantCulture));
            tbMonthLoss = AddField(cardRisk, (src.monthlyLossLimitPct * 100).ToString("0.###", CultureInfo.InvariantCulture));
            riskFields = new QpText[] { tbRiskTrade, tbRiskDaily, tbFundMax, tbSatMax, tbClusterMax, tbTop2Max, tbRiskContribMax, tbTrail, tbDayLoss, tbWeekLoss, tbMonthLoss };
            string[] rnames = new string[] {
                "单笔风险上限（% 总资产，R≤此值）",
                "单日风险上限（% 总资产）",
                "核心单只上限（% 总资产，建议40）",
                "卫星单只上限（% 总资产，建议20）",
                "同主题/高相关簇上限（% 总资产）",
                "前两大持仓合计上限（% 总资产）",
                "单只风险贡献上限（%，按止损估算）",
                "移动止盈回撤（%，从浮盈高点）",
                "日亏损限额（%，当日暂停买入）",
                "周亏损限额（%）",
                "月亏损限额（%）"
            };
            riskLabels = new Label[rnames.Length];
            for (int i = 0; i < rnames.Length; i++)
            {
                Label lb = new Label();
                lb.Text = rnames[i]; lb.Font = fLabel; lb.ForeColor = P.ink2; lb.BackColor = P.card;
                lb.AutoSize = false; lb.TextAlign = ContentAlignment.MiddleLeft; lb.AutoEllipsis = true;
                cardRisk.Controls.Add(lb);
                riskLabels[i] = lb;
            }
            cbRiskDefense = new QpCheck(P, k, "防守档禁止新增买入（强闸）", src.defenseNoBuy);
            cbRiskDefense.Font = UiTheme.Px(12.5f, FontStyle.Regular, k);
            cbRiskDefense.BackColor = P.card; cbRiskDefense.ForeColor = P.ink;
            cardRisk.Controls.Add(cbRiskDefense);
            cbRiskTakeProfit = new QpCheck(P, k, "启用 +1R/+2R 分批止盈", src.takeProfitEnabled);
            cbRiskTakeProfit.Font = UiTheme.Px(12.5f, FontStyle.Regular, k);
            cbRiskTakeProfit.BackColor = P.card; cbRiskTakeProfit.ForeColor = P.ink;
            cardRisk.Controls.Add(cbRiskTakeProfit);

            // -------- weight section --------
            cardWeight = new QpCardPanel(P);
            body.Controls.Add(cardWeight);
            cardWeight.Controls.Add(SectionTitle("目标权重（自动模式仅预览，不覆盖手工）"));
            btnSuggest = new QpButton("按得分÷波动生成建议权重", P, false, false);
            btnSuggest.Font = UiTheme.Px(12f, FontStyle.Bold, k);
            btnSuggest.Click += delegate
            {
                ClearErrors();
                PlanConfig tempCfg = src;
                try { tempCfg = Api.Deserialize<PlanConfig>(Api.Serialize(src)); } catch { tempCfg = src; }
                double tv;
                if (tempCfg != null)
                {
                    if (ParseNum(tbFundMax.Box.Text, out tv) && tv >= 5 && tv <= 100) tempCfg.coreMaxFundPct = tv;
                    if (ParseNum(tbSatMax.Box.Text, out tv) && tv >= 5 && tv <= 100) tempCfg.satMaxFundPct = tv;
                    if (ParseNum(tbCashAttack.Box.Text, out tv) && tv >= 0 && tv <= 100) tempCfg.cashRatioAttack = tv / 100.0;
                    if (ParseNum(tbCashNeutral.Box.Text, out tv) && tv >= 0 && tv <= 100) tempCfg.cashRatioNeutral = tv / 100.0;
                    if (ParseNum(tbCashDefense.Box.Text, out tv) && tv >= 0 && tv <= 100) tempCfg.cashRatioDefense = tv / 100.0;
                }
                string msg;
                Dictionary<string, double> sug = QpStrategyAdvisor.SuggestWeights(tempCfg, pdata, pstate, out msg);
                if (sug == null) { errLabel.ForeColor = P.rise; errLabel.Text = msg ?? "无法生成建议权重"; return; }
                weightModeInit = false;
                cbCashAuto.Checked = false;
                for (int i = 0; i < funds.Count; i++)
                {
                    double wv;
                    sug.TryGetValue(funds[i].code, out wv);
                    weightBoxes[i].Box.Text = wv.ToString("0.##", CultureInfo.InvariantCulture);
                    if (manualWeights != null && i < manualWeights.Length) manualWeights[i] = weightBoxes[i].Box.Text;
                    weightBoxes[i].Box.ReadOnly = false;
                }
                weightModeInit = true;
                errLabel.ForeColor = P.muted; errLabel.Text = msg ?? "";
                UpdateSum();
            };
            cardWeight.Controls.Add(btnSuggest);
            sumLabel = new Label();
            sumLabel.Font = fSum; sumLabel.ForeColor = P.fall; sumLabel.BackColor = P.card;
            sumLabel.AutoSize = false; sumLabel.TextAlign = ContentAlignment.MiddleRight;
            cardWeight.Controls.Add(sumLabel);

            manualWeights = new string[funds.Count];
            for (int i = 0; i < funds.Count; i++)
            {
                PortfolioFund f = funds[i];
                manualWeights[i] = PlanStore.WeightOf(src, f.code).ToString("0.##", CultureInfo.InvariantCulture);
                Color rowBg = (i % 2 == 1) ? P.rowAlt : P.card;
                Panel row = new Panel();
                row.BackColor = rowBg;
                cardWeight.Controls.Add(row);
                Label nm = new Label();
                nm.Text = f.code + "  " + f.name;
                nm.Font = UiTheme.Px(12.5f, FontStyle.Regular, k);
                nm.ForeColor = P.ink; nm.BackColor = rowBg;
                nm.AutoSize = false; nm.TextAlign = ContentAlignment.MiddleLeft; nm.AutoEllipsis = true;
                row.Controls.Add(nm);
                QpText q = new QpText(P, k, manualWeights[i], false, true);
                q.SetInputFont(fInput);
                q.SetHostColor(rowBg);
                q.Box.TextChanged += delegate { if (weightModeInit && !cbCashAuto.Checked) UpdateSum(); };
                row.Controls.Add(q);
                Label pc = new Label();
                pc.Text = "%"; pc.Font = fLabel; pc.ForeColor = P.muted; pc.BackColor = rowBg;
                pc.AutoSize = false; pc.TextAlign = ContentAlignment.MiddleRight;
                row.Controls.Add(pc);
                weightRows.Add(row); weightNames.Add(nm); weightBoxes.Add(q); weightPcts.Add(pc);
            }
            if (funds.Count == 0)
            {
                Label none = new Label();
                none.Text = "当前没有可配置权重的持仓基金。";
                none.Font = fLabel; none.ForeColor = P.muted; none.BackColor = P.card;
                none.AutoSize = false; none.TextAlign = ContentAlignment.MiddleLeft;
                none.Name = "noFunds";
                cardWeight.Controls.Add(none);
            }

            // -------- footer --------
            btnReset = new QpButton("恢复默认值", P, false, false);
            btnReset.Font = fBtn;
            btnReset.Click += delegate { ResetDefaults(); };
            footer.Controls.Add(btnReset);
            btnCancel = new QpButton("取消", P, false, false);
            btnCancel.Font = fBtn;
            btnCancel.DialogResult = DialogResult.Cancel;
            footer.Controls.Add(btnCancel);
            btnOk = new QpButton("保存并重算", P, true, false);
            btnOk.Font = fBtn;
            btnOk.Click += delegate { if (Collect()) { DialogResult = DialogResult.OK; Close(); } };
            footer.Controls.Add(btnOk);
            AcceptButton = btnOk; CancelButton = btnCancel;

            errLabel = new Label();
            errLabel.Text = ""; errLabel.Font = fHint; errLabel.ForeColor = P.rise; errLabel.BackColor = P.card;
            errLabel.AutoSize = false; errLabel.TextAlign = ContentAlignment.MiddleLeft; errLabel.AutoEllipsis = true;
            footer.Controls.Add(errLabel);

            cbCashAuto.CheckedChanged += delegate { OnCashModeChanged(); };
            weightModeInit = true;
            RefreshWeightMode();
            DoLayout();
            Shown += delegate { tbCash.FocusInput(); };
        }

        void OnCashModeChanged()
        {
            if (!weightModeInit) return;
            if (cbCashAuto.Checked)
            {
                if (manualWeights != null)
                    for (int i = 0; i < weightBoxes.Count && i < manualWeights.Length; i++) manualWeights[i] = weightBoxes[i].Box.Text;
                RefreshWeightMode();
            }
            else
            {
                if (manualWeights != null)
                    for (int i = 0; i < weightBoxes.Count && i < manualWeights.Length; i++) weightBoxes[i].Box.Text = manualWeights[i];
                RefreshWeightMode();
            }
        }

        void RefreshWeightMode()
        {
            bool auto = cbCashAuto != null && cbCashAuto.Checked;
            if (auto)
            {
                double total = PlanStore.TotalHoldings(pstate);
                for (int i = 0; i < weightBoxes.Count; i++)
                {
                    double cur = 0;
                    if (total > 0.005 && pstate != null && i < funds.Count)
                    {
                        FundPosition pos = PortfolioStore.GetPosition(pstate, funds[i].code);
                        cur = pos == null ? 0 : Math.Max(0, pos.amount);
                    }
                    weightBoxes[i].Box.Text = total > 0.005 ? (cur / total * 100).ToString("0.##", CultureInfo.InvariantCulture) : "0";
                    weightBoxes[i].Box.ReadOnly = true;
                }
            }
            else
            {
                for (int i = 0; i < weightBoxes.Count; i++) weightBoxes[i].Box.ReadOnly = false;
            }
            UpdateSum();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UiTheme.ApplyTitleBar(this, P.dark);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (body != null) DoLayout();
        }

        Label SectionTitle(string text)
        {
            Label l = new Label();
            l.Text = text; l.Font = fSection; l.ForeColor = P.ink; l.BackColor = P.card;
            l.AutoSize = false; l.TextAlign = ContentAlignment.MiddleLeft;
            l.Name = "sectionTitle";
            return l;
        }

        QpText AddField(QpCardPanel card, string val)
        {
            QpText q = new QpText(P, k, val, false, false);
            q.SetInputFont(fInput);
            q.SetHostColor(P.card);
            q.Box.TextChanged += delegate { q.SetError(false); if (errLabel != null) errLabel.Text = ""; };
            card.Controls.Add(q);
            return q;
        }

        void DoLayout()
        {
            if (head == null || footer == null || scroll == null) return;
            int W = ClientSize.Width, H = ClientSize.Height;
            int headH = UiTheme.S(74, k);
            int footerH = UiTheme.S(64, k);
            head.Bounds = new Rectangle(0, 0, W, headH);
            footer.Bounds = new Rectangle(0, H - footerH, W, footerH);
            scroll.Bounds = new Rectangle(0, headH, W, Math.Max(10, H - headH - footerH));

            Control[] hc = head.Controls.Find("headTitle", false);
            if (hc.Length > 0) hc[0].Bounds = new Rectangle(UiTheme.S(24, k), UiTheme.S(12, k), Math.Max(100, W - UiTheme.S(48, k)), UiTheme.S(30, k));
            Control[] hs = head.Controls.Find("headSub", false);
            if (hs.Length > 0) hs[0].Bounds = new Rectangle(UiTheme.S(24, k), UiTheme.S(42, k), Math.Max(100, W - UiTheme.S(48, k)), UiTheme.S(22, k));

            // Footer buttons/messages
            int btnH = UiTheme.S(38, k);
            int by = Math.Max(0, (footerH - btnH) / 2);
            int pad = UiTheme.S(20, k), gap = UiTheme.S(10, k);
            int okW = UiTheme.S(124, k), cancelW = UiTheme.S(90, k), resetW = UiTheme.S(112, k);
            btnOk.Bounds = new Rectangle(W - pad - okW, by, okW, btnH);
            btnCancel.Bounds = new Rectangle(btnOk.Left - gap - cancelW, by, cancelW, btnH);
            btnReset.Bounds = new Rectangle(pad, by, resetW, btnH);
            int errX = btnReset.Right + UiTheme.S(14, k);
            int errW = Math.Max(40, btnCancel.Left - UiTheme.S(14, k) - errX);
            errLabel.Bounds = new Rectangle(errX, by, errW, btnH);

            int scrollbarW = SystemInformation.VerticalScrollBarWidth;
            int outPad = UiTheme.S(20, k);
            int bodyW = Math.Max(UiTheme.S(520, k), scroll.ClientSize.Width - outPad * 2 - scrollbarW);
            body.Location = new Point(outPad, UiTheme.S(18, k));
            body.Width = bodyW;

            int y = 0;
            LayoutBasicCard(bodyW, ref y);
            y += UiTheme.S(14, k);
            LayoutShortCard(bodyW, ref y);
            y += UiTheme.S(14, k);
            LayoutRiskCard(bodyW, ref y);
            y += UiTheme.S(14, k);
            LayoutWeightCard(bodyW, ref y);
            body.Height = Math.Max(y, UiTheme.S(10, k));
        }

        void LayoutBasicCard(int w, ref int y)
        {
            int pad = UiTheme.S(18, k);
            int titleH = UiTheme.S(24, k);
            int gridTop = UiTheme.S(50, k);
            int labelH = UiTheme.S(20, k);
            int fieldH = UiTheme.S(38, k);
            int gap = UiTheme.S(16, k);
            int rowGap = UiTheme.S(14, k);
            int rowH = labelH + UiTheme.S(5, k) + fieldH + rowGap;
            int colW = Math.Max(UiTheme.S(180, k), (w - pad * 2 - gap) / 2);
            int rows = (basicFields.Length + 1) / 2;
            int extraH = UiTheme.S(146, k);
            int h = gridTop + rows * rowH + extraH;
            cardBasic.Bounds = new Rectangle(0, y, w, h);
            int titleW = Math.Max(80, w - pad * 2);
            foreach (Control c in cardBasic.Controls)
                if (c.Name == "sectionTitle") c.Bounds = new Rectangle(pad, UiTheme.S(14, k), titleW, titleH);
            for (int i = 0; i < basicFields.Length; i++)
            {
                int col = i % 2, row = i / 2;
                int x = pad + col * (colW + gap);
                int ly = gridTop + row * rowH;
                basicLabels[i].Bounds = new Rectangle(x, ly, colW, labelH);
                basicFields[i].Bounds = new Rectangle(x, ly + labelH + UiTheme.S(5, k), colW, fieldH);
            }
            int innerW = Math.Max(120, w - pad * 2);
            int cy = gridTop + rows * rowH;
            cbCashAuto.Bounds = new Rectangle(pad, cy, innerW, UiTheme.S(46, k));
            btnAdoptCash.Bounds = new Rectangle(pad, cy + UiTheme.S(50, k), UiTheme.S(232, k), UiTheme.S(32, k));
            cbBatchAuto.Bounds = new Rectangle(pad, cy + UiTheme.S(90, k), innerW, UiTheme.S(46, k));
            y += h;
        }

        void LayoutShortCard(int w, ref int y)
        {
            int pad = UiTheme.S(18, k);
            int h = UiTheme.S(104, k);
            cardShort.Bounds = new Rectangle(0, y, w, h);
            foreach (Control c in cardShort.Controls)
                if (c.Name == "sectionTitle") c.Bounds = new Rectangle(pad, UiTheme.S(14, k), Math.Max(80, w - pad * 2), UiTheme.S(24, k));
            cbShort.Bounds = new Rectangle(pad, UiTheme.S(46, k), Math.Max(100, w - pad * 2), UiTheme.S(28, k));
            shortHint.Bounds = new Rectangle(pad, UiTheme.S(76, k), Math.Max(100, w - pad * 2), UiTheme.S(20, k));
            y += h;
        }

        void LayoutRiskCard(int w, ref int y)
        {
            int pad = UiTheme.S(18, k);
            int titleH = UiTheme.S(24, k);
            int gridTop = UiTheme.S(50, k);
            int labelH = UiTheme.S(20, k);
            int fieldH = UiTheme.S(38, k);
            int gap = UiTheme.S(16, k);
            int rowGap = UiTheme.S(14, k);
            int rowH = labelH + UiTheme.S(5, k) + fieldH + rowGap;
            int colW = Math.Max(UiTheme.S(180, k), (w - pad * 2 - gap) / 2);
            int rows = (riskFields.Length + 1) / 2;
            int checkH = UiTheme.S(38, k);
            int h = gridTop + rows * rowH + checkH + UiTheme.S(4, k);
            cardRisk.Bounds = new Rectangle(0, y, w, h);
            foreach (Control c in cardRisk.Controls)
                if (c.Name == "sectionTitle") c.Bounds = new Rectangle(pad, UiTheme.S(14, k), Math.Max(80, w - pad * 2), titleH);
            for (int i = 0; i < riskFields.Length; i++)
            {
                int col = i % 2, row = i / 2;
                int x = pad + col * (colW + gap);
                int ly = gridTop + row * rowH;
                riskLabels[i].Bounds = new Rectangle(x, ly, colW, labelH);
                riskFields[i].Bounds = new Rectangle(x, ly + labelH + UiTheme.S(5, k), colW, fieldH);
            }
            int cy = gridTop + rows * rowH;
            int halfW = Math.Max(120, (w - pad * 2 - gap) / 2);
            cbRiskDefense.Bounds = new Rectangle(pad, cy, halfW, checkH);
            cbRiskTakeProfit.Bounds = new Rectangle(pad + halfW + gap, cy, halfW, checkH);
            y += h;
        }

        void LayoutWeightCard(int w, ref int y)
        {
            int pad = UiTheme.S(18, k);
            int gridTop = UiTheme.S(90, k);
            int innerW = Math.Max(UiTheme.S(200, k), w - pad * 2);
            int cols = funds.Count > 1 && innerW >= UiTheme.S(520, k) ? 2 : 1;
            int gap = UiTheme.S(16, k);
            int cellW = (innerW - (cols - 1) * gap) / cols;
            int rowH = UiTheme.S(42, k);
            int rows = funds.Count == 0 ? 1 : (funds.Count + cols - 1) / cols;
            int h = gridTop + rows * rowH + UiTheme.S(14, k);
            cardWeight.Bounds = new Rectangle(0, y, w, h);
            foreach (Control c in cardWeight.Controls)
                if (c.Name == "sectionTitle") c.Bounds = new Rectangle(pad, UiTheme.S(12, k), innerW, UiTheme.S(24, k));
            int sugW = UiTheme.S(196, k);
            btnSuggest.Bounds = new Rectangle(pad, UiTheme.S(46, k), sugW, UiTheme.S(30, k));
            sumLabel.Bounds = new Rectangle(pad + sugW + UiTheme.S(10, k), UiTheme.S(46, k), Math.Max(80, innerW - sugW - UiTheme.S(10, k)), UiTheme.S(30, k));
            if (funds.Count == 0)
            {
                foreach (Control c in cardWeight.Controls)
                    if (c.Name == "noFunds") c.Bounds = new Rectangle(pad, gridTop, innerW, rowH);
            }
            for (int i = 0; i < funds.Count; i++)
            {
                int col = i % cols, row = i / cols;
                int x = pad + col * (cellW + gap);
                int ry = gridTop + row * rowH;
                Panel rp = weightRows[i];
                rp.Bounds = new Rectangle(x, ry, cellW, rowH);
                int boxW = UiTheme.S(74, k);
                int pctW = UiTheme.S(18, k);
                int padInner = UiTheme.S(8, k);
                int boxH = UiTheme.S(32, k);
                weightPcts[i].Bounds = new Rectangle(cellW - padInner - pctW, 0, pctW, rowH);
                weightBoxes[i].Bounds = new Rectangle(weightPcts[i].Left - UiTheme.S(6, k) - boxW, (rowH - boxH) / 2, boxW, boxH);
                int nameW = Math.Max(50, weightBoxes[i].Left - UiTheme.S(8, k));
                weightNames[i].Bounds = new Rectangle(UiTheme.S(8, k), 0, nameW, rowH);
            }
            y += h;
        }

        static string Fmt(double v) { return v.ToString("0.##", CultureInfo.InvariantCulture); }

        static bool ParseNum(string s, out double v)
        {
            s = (s ?? "").Trim();
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return true;
            return double.TryParse(s, NumberStyles.Float, CultureInfo.CurrentCulture, out v);
        }

        void UpdateSum()
        {
            double sum = 0; bool anyBad = false;
            for (int i = 0; i < weightBoxes.Count; i++)
            {
                double v;
                if (!ParseNum(weightBoxes[i].Box.Text, out v)) { anyBad = true; continue; }
                sum += v;
            }
            bool auto = cbCashAuto != null && cbCashAuto.Checked;
            if (auto)
            {
                bool hasHold = PlanStore.TotalHoldings(pstate) > 0.005;
                sumLabel.Text = anyBad ? "自动预览 —" : (hasHold ? "自动预览（持仓占比）" : "自动模式需要持仓");
                sumLabel.ForeColor = hasHold && !anyBad ? P.accent : P.warn;
                return;
            }
            bool ok = !anyBad && Math.Abs(sum - 100.0) <= 0.05;
            sumLabel.Text = anyBad ? "合计 —" : ("合计 " + sum.ToString("0.##", CultureInfo.InvariantCulture) + "%");
            sumLabel.ForeColor = ok ? P.fall : P.warn;
        }

        void ClearErrors()
        {
            errLabel.Text = "";
            if (basicFields != null) for (int i = 0; i < basicFields.Length; i++) basicFields[i].SetError(false);
            if (riskFields != null) for (int i = 0; i < riskFields.Length; i++) riskFields[i].SetError(false);
            for (int i = 0; i < weightBoxes.Count; i++) weightBoxes[i].SetError(false);
        }

        bool Fail(string msg, QpText field)
        {
            errLabel.ForeColor = P.rise;
            errLabel.Text = msg;
            if (field != null) { field.SetError(true); field.FocusInput(); }
            return false;
        }

        void ResetDefaults()
        {
            ClearErrors();
            weightModeInit = false;
            PlanConfig d = new PlanConfig();
            tbCash.Box.Text = Fmt(d.cash); tbMinCash.Box.Text = Fmt(d.minCashReserve);
            tbCashAttack.Box.Text = (d.cashRatioAttack * 100).ToString("0.#", CultureInfo.InvariantCulture);
            tbCashNeutral.Box.Text = (d.cashRatioNeutral * 100).ToString("0.#", CultureInfo.InvariantCulture);
            tbCashDefense.Box.Text = (d.cashRatioDefense * 100).ToString("0.#", CultureInfo.InvariantCulture);
            tbBatchDays.Box.Text = d.batchFixedDays.ToString(CultureInfo.InvariantCulture);
            tbBand.Box.Text = Fmt(d.band); tbCoreBand.Box.Text = Fmt(d.coreBand);
            tbMinDiff.Box.Text = Fmt(d.minDiff); tbMinTrade.Box.Text = Fmt(d.minTrade);
            tbMaxOrders.Box.Text = d.maxOrders.ToString(CultureInfo.InvariantCulture); tbGuard.Box.Text = d.feeGuardDays.ToString(CultureInfo.InvariantCulture);
            tbCooldownStop.Box.Text = d.stopCooldownDays.ToString(CultureInfo.InvariantCulture); tbCooldownReb.Box.Text = d.rebalanceCooldownDays.ToString(CultureInfo.InvariantCulture);
            cbCashAuto.Checked = d.cashMode == "auto";
            cbBatchAuto.Checked = d.batchMode == "auto";
            cbShort.Checked = d.enableShortTerm;
            tbRiskTrade.Box.Text = (d.riskPerTradePct * 100).ToString("0.###", CultureInfo.InvariantCulture);
            tbRiskDaily.Box.Text = (d.maxDailyRiskPct * 100).ToString("0.###", CultureInfo.InvariantCulture);
            tbFundMax.Box.Text = d.coreMaxFundPct.ToString("0.#", CultureInfo.InvariantCulture);
            tbSatMax.Box.Text = d.satMaxFundPct.ToString("0.#", CultureInfo.InvariantCulture);
            tbClusterMax.Box.Text = d.maxClusterPct.ToString("0.#", CultureInfo.InvariantCulture);
            tbTop2Max.Box.Text = d.top2MaxPct.ToString("0.#", CultureInfo.InvariantCulture);
            tbRiskContribMax.Box.Text = d.riskContribMaxPct.ToString("0.#", CultureInfo.InvariantCulture);
            tbTrail.Box.Text = d.trailingDrawdownPct.ToString("0.#", CultureInfo.InvariantCulture);
            tbDayLoss.Box.Text = (d.dailyLossLimitPct * 100).ToString("0.###", CultureInfo.InvariantCulture);
            tbWeekLoss.Box.Text = (d.weeklyLossLimitPct * 100).ToString("0.###", CultureInfo.InvariantCulture);
            tbMonthLoss.Box.Text = (d.monthlyLossLimitPct * 100).ToString("0.###", CultureInfo.InvariantCulture);
            cbRiskDefense.Checked = d.defenseNoBuy;
            cbRiskTakeProfit.Checked = d.takeProfitEnabled;
            for (int i = 0; i < funds.Count; i++)
            {
                string w0 = PlanStore.DefaultWeight(funds[i].code, false).ToString("0.##", CultureInfo.InvariantCulture);
                weightBoxes[i].Box.Text = w0;
                if (manualWeights != null && i < manualWeights.Length) manualWeights[i] = w0;
                weightBoxes[i].Box.ReadOnly = false;
            }
            weightModeInit = true;
            RefreshWeightMode();
        }

        bool Collect()
        {
            ClearErrors();
            double cash, minCash, cashAtt, cashNeu, cashDef, batchDaysD, band, coreBand, minDiff, minTrade, guard, cdStop, cdReb; int maxOrders;
            if (!ParseNum(tbCash.Box.Text, out cash) || cash < 0) return Fail("可用现金需为不小于 0 的数字", tbCash);
            if (!ParseNum(tbMinCash.Box.Text, out minCash) || minCash < 0) return Fail("最低保留现金需为不小于 0 的数字", tbMinCash);
            if (!ParseNum(tbCashAttack.Box.Text, out cashAtt) || cashAtt < 0 || cashAtt > 100) return Fail("进攻档目标现金比例需在 0–100 之间", tbCashAttack);
            if (!ParseNum(tbCashNeutral.Box.Text, out cashNeu) || cashNeu < 0 || cashNeu > 100) return Fail("中性档目标现金比例需在 0–100 之间", tbCashNeutral);
            if (!ParseNum(tbCashDefense.Box.Text, out cashDef) || cashDef < 0 || cashDef > 100) return Fail("防守档目标现金比例需在 0–100 之间", tbCashDefense);
            if (!ParseNum(tbBatchDays.Box.Text, out batchDaysD) || batchDaysD < 1 || batchDaysD > 5) return Fail("固定分批天数需为 1–5（1=一次性）", tbBatchDays);
            if (!ParseNum(tbBand.Box.Text, out band) || band < 0 || band > 100) return Fail("卫星仓再平衡带宽需在 0–100 之间", tbBand);
            if (!ParseNum(tbCoreBand.Box.Text, out coreBand) || coreBand < 0 || coreBand > 100) return Fail("核心仓再平衡带宽需在 0–100 之间", tbCoreBand);
            if (!ParseNum(tbMinDiff.Box.Text, out minDiff) || minDiff < 0) return Fail("最小差额需为不小于 0 的数字", tbMinDiff);
            if (!ParseNum(tbMinTrade.Box.Text, out minTrade) || minTrade <= 0) return Fail("单笔最低金额需大于 0", tbMinTrade);
            if (!int.TryParse(tbMaxOrders.Box.Text.Trim(), out maxOrders) || maxOrders < 1 || maxOrders > 20) return Fail("单日最多笔数需为 1–20 的整数", tbMaxOrders);
            if (!ParseNum(tbGuard.Box.Text, out guard) || guard < 0 || guard > 365) return Fail("持有保护天数需在 0–365 之间", tbGuard);
            if (!ParseNum(tbCooldownStop.Box.Text, out cdStop) || cdStop < 0 || cdStop > 60) return Fail("止损冷静期需在 0–60 个交易日内", tbCooldownStop);
            if (!ParseNum(tbCooldownReb.Box.Text, out cdReb) || cdReb < 0 || cdReb > 60) return Fail("再平衡冷静期需在 0–60 个交易日内", tbCooldownReb);
            double rTrade, rDaily, fMax, sMax, cMax, top2, rContrib, trail, dLoss, wLoss, mLoss;
            if (!ParseNum(tbRiskTrade.Box.Text, out rTrade) || rTrade <= 0 || rTrade > 5) return Fail("单笔风险上限需在 0–5% 之间", tbRiskTrade);
            if (!ParseNum(tbRiskDaily.Box.Text, out rDaily) || rDaily <= 0 || rDaily > 20) return Fail("单日风险上限需在 0–20% 之间", tbRiskDaily);
            if (!ParseNum(tbFundMax.Box.Text, out fMax) || fMax < 5 || fMax > 100) return Fail("核心单只上限需在 5–100% 之间", tbFundMax);
            if (!ParseNum(tbSatMax.Box.Text, out sMax) || sMax < 5 || sMax > 100) return Fail("卫星单只上限需在 5–100% 之间", tbSatMax);
            if (!ParseNum(tbClusterMax.Box.Text, out cMax) || cMax < 5 || cMax > 100) return Fail("同主题/高相关簇上限需在 5–100% 之间", tbClusterMax);
            if (!ParseNum(tbTop2Max.Box.Text, out top2) || top2 < 5 || top2 > 100) return Fail("前两大持仓合计上限需在 5–100% 之间", tbTop2Max);
            if (!ParseNum(tbRiskContribMax.Box.Text, out rContrib) || rContrib < 5 || rContrib > 100) return Fail("单只风险贡献上限需在 5–100% 之间", tbRiskContribMax);
            if (!ParseNum(tbTrail.Box.Text, out trail) || trail < 0 || trail > 50) return Fail("移动止盈回撤需在 0–50% 之间", tbTrail);
            if (!ParseNum(tbDayLoss.Box.Text, out dLoss) || dLoss < 0 || dLoss > 20) return Fail("日亏损限额需在 0–20% 之间", tbDayLoss);
            if (!ParseNum(tbWeekLoss.Box.Text, out wLoss) || wLoss < 0 || wLoss > 50) return Fail("周亏损限额需在 0–50% 之间", tbWeekLoss);
            if (!ParseNum(tbMonthLoss.Box.Text, out mLoss) || mLoss < 0 || mLoss > 100) return Fail("月亏损限额需在 0–100% 之间", tbMonthLoss);
            bool auto = cbCashAuto.Checked;
            if (auto && PlanStore.TotalHoldings(pstate) <= 0.005)
                return Fail("自动配置模式需要至少一只持仓金额大于 0 的基金；当前持仓合计为 0，请改回自定义模式", null);
            double sum = 0; double[] ws = new double[weightBoxes.Count];
            if (auto)
            {
                for (int i = 0; i < weightBoxes.Count; i++)
                {
                    string raw = (manualWeights != null && i < manualWeights.Length) ? manualWeights[i] : PlanStore.WeightOf(src, funds[i].code).ToString("0.##", CultureInfo.InvariantCulture);
                    if (!ParseNum(raw, out ws[i]) || ws[i] < 0 || ws[i] > 100)
                        return Fail("手工目标权重需在 0–100 之间（自动模式仍保留并校验手工权重，不覆盖）", null);
                }
            }
            else
            {
                for (int i = 0; i < weightBoxes.Count; i++)
                {
                    if (!ParseNum(weightBoxes[i].Box.Text, out ws[i]) || ws[i] < 0 || ws[i] > 100)
                        return Fail("目标权重需在 0–100 之间", weightBoxes[i]);
                    sum += ws[i];
                }
                if (Math.Abs(sum - 100.0) > 0.05)
                    return Fail("自定义模式目标权重合计必须等于 100%（当前 " + sum.ToString("0.##", CultureInfo.InvariantCulture) + "%）；或勾选自动配置模式", null);
            }
            PlanConfig c = null;
            try { c = Api.Deserialize<PlanConfig>(Api.Serialize(src)); } catch { c = null; }
            if (c == null) c = new PlanConfig();
            c.configVersion = 4;
            c.cash = cash; c.minCashReserve = minCash; c.band = band; c.coreBand = coreBand;
            c.minDiff = minDiff; c.minTrade = minTrade; c.maxOrders = maxOrders;
            c.enableShortTerm = cbShort.Checked; c.feeGuardDays = (int)Math.Round(guard);
            c.stopCooldownDays = (int)Math.Round(cdStop); c.rebalanceCooldownDays = (int)Math.Round(cdReb);
            c.cashMode = auto ? "auto" : "custom";
            c.cashRatioAttack = cashAtt / 100.0; c.cashRatioNeutral = cashNeu / 100.0; c.cashRatioDefense = cashDef / 100.0;
            int fixedDays = Math.Max(1, Math.Min(10, (int)Math.Round(batchDaysD, MidpointRounding.AwayFromZero)));
            string newBatchMode = cbBatchAuto.Checked ? "auto" : (fixedDays <= 1 ? "once" : "fixed");
            if (newBatchMode != (src.batchMode ?? "auto") || fixedDays != Math.Max(1, src.batchFixedDays))
            {
                c.batchStartDate = ""; c.batchPlannedDays = 0;
            }
            c.batchMode = newBatchMode; c.batchFixedDays = fixedDays;
            c.dailyBuyPct = newBatchMode == "auto" ? (src.dailyBuyPct > 0 ? src.dailyBuyPct : 33.0) : (newBatchMode == "once" ? 100.0 : 100.0 / fixedDays);
            c.riskPerTradePct = rTrade / 100.0; c.maxDailyRiskPct = rDaily / 100.0;
            c.coreMaxFundPct = fMax; c.satMaxFundPct = sMax; c.maxFundPct = fMax;
            c.maxClusterPct = cMax; c.top2MaxPct = top2; c.riskContribMaxPct = rContrib;
            c.trailingDrawdownPct = trail;
            c.dailyLossLimitPct = dLoss / 100.0; c.weeklyLossLimitPct = wLoss / 100.0; c.monthlyLossLimitPct = mLoss / 100.0;
            c.defenseNoBuy = cbRiskDefense.Checked; c.takeProfitEnabled = cbRiskTakeProfit.Checked;
            c.cashUpdatedAt = Math.Abs(cash - src.cash) > 0.001 ? DateTime.Now.ToString("yyyy-MM-dd") : (src.cashUpdatedAt ?? "");
            c.cashStaleDays = src.cashStaleDays;
            c.targets = new List<PlanTarget>();
            for (int i = 0; i < funds.Count; i++)
            {
                PlanTarget t = new PlanTarget(); t.code = funds[i].code; t.weight = ws[i];
                PlanTarget old = src.targets == null ? null : src.targets.Find(delegate(PlanTarget x) { return x != null && x.code == t.code; });
                t.strategyType = old == null ? "" : (old.strategyType ?? "");
                t.benchmark = old == null ? "" : (old.benchmark ?? "");
                c.targets.Add(t);
            }
            // 只保存当前持仓基金的目标；孤立/已归档目标不再自动复制保留
            c.isDefault = false;
            c.cashUpdatedAt = c.cashUpdatedAt ?? "";
            PlanStore.NormalizeConfig(c);
            Config = c;
            return true;
        }
    }

    // ======================= Ctrl+K command palette (v2.4 themed / resizable) =======================

    class CommandPaletteDialog : Form
    {
        Palette P;
        float k;
        QpText box;
        QpListBox list;
        Label tip, hint;
        System.Windows.Forms.Timer timer;
        int seq = 0;
        List<SearchItem> items = new List<SearchItem>();
        public SearchItem SelectedItem;
        public string Command = "";
        public string TradeSide = "";
        public string TradeCode = "";

        public CommandPaletteDialog(Palette pal)
        {
            P = pal ?? UiTheme.Build(false);
            k = UiTheme.DpiScale(this);
            Text = "快捷命令（Ctrl+K）";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(UiTheme.S(620, k), UiTheme.S(460, k));
            MinimumSize = new Size(UiTheme.S(480, k), UiTheme.S(320, k));
            BackColor = P.page;
            ForeColor = P.ink;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            tip = new Label();
            tip.Text = "搜索代码 / 名称（含美股：苹果、英伟达、NDX）；或输入「加仓 510300」「操作单」「美股」「涨跌停」";
            tip.Font = UiTheme.Px(11.5f, FontStyle.Regular, k);
            tip.ForeColor = P.muted; tip.BackColor = P.page;
            tip.AutoSize = false; tip.TextAlign = ContentAlignment.MiddleLeft; tip.AutoEllipsis = true;
            Controls.Add(tip);

            box = new QpText(P, k, "", false, false);
            box.SetInputFont(UiTheme.Px(15f, FontStyle.Regular, k));
            box.SetHostColor(P.page);
            Controls.Add(box);

            list = new QpListBox(P, k);
            list.DoubleClick += delegate { Pick(); };
            Controls.Add(list);

            hint = new Label();
            hint.Text = "↑↓ 选择   Enter 打开   Esc 取消";
            hint.Font = UiTheme.Px(11.5f, FontStyle.Regular, k);
            hint.ForeColor = P.muted; hint.BackColor = P.page;
            hint.AutoSize = false; hint.TextAlign = ContentAlignment.MiddleLeft;
            Controls.Add(hint);

            timer = new System.Windows.Forms.Timer(); timer.Interval = 280;
            timer.Tick += delegate { timer.Stop(); DoSearch(); };
            box.Box.TextChanged += delegate { timer.Stop(); timer.Start(); };
            box.Box.KeyDown += delegate(object s, KeyEventArgs e)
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
            DoLayout();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UiTheme.ApplyTitleBar(this, P.dark);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (box != null) DoLayout();
        }

        void DoLayout()
        {
            int W = ClientSize.Width, H = ClientSize.Height;
            int pad = UiTheme.S(18, k);
            int top = UiTheme.S(14, k);
            int tipH = UiTheme.S(24, k);
            tip.Bounds = new Rectangle(pad, top, Math.Max(80, W - pad * 2), tipH);
            int boxY = top + tipH + UiTheme.S(6, k);
            int boxH = UiTheme.S(44, k);
            box.Bounds = new Rectangle(pad, boxY, Math.Max(120, W - pad * 2), boxH);
            int hintH = UiTheme.S(24, k);
            int hintY = H - pad - hintH;
            hint.Bounds = new Rectangle(pad, hintY, Math.Max(80, W - pad * 2), hintH);
            int listY = boxY + boxH + UiTheme.S(12, k);
            int listH = Math.Max(60, hintY - UiTheme.S(8, k) - listY);
            list.Bounds = new Rectangle(pad, listY, Math.Max(120, W - pad * 2), listH);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            box.FocusInput();
            ShowCommands();
        }

        void ShowCommands()
        {
            items = new List<SearchItem>();
            items.Add(Cmd("今日操作单 / 精确买卖金额", "plan"));
            items.Add(Cmd("今天怎么操作？/ 新手买卖指导", "guide"));
            items.Add(Cmd("模拟盘（独立隔离 · 验证规则胜率）", "paper"));
            items.Add(Cmd("模拟买入（只写模拟盘）", "paper_buy"));
            items.Add(Cmd("模拟卖出（只写模拟盘）", "paper_sell"));
            items.Add(Cmd("信号中心 / 量化扫描", "plan_signals"));
            items.Add(Cmd("策略回测（沪深300）", "plan_backtest"));
            items.Add(Cmd("手机同步（局域网连接手机）", "sync"));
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
            string q = box.Box.Text.Trim();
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
            string q = box.Box.Text.Trim();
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
