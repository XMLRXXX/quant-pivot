using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;

namespace QuantPivot
{
    class RecoveryCanvas : Panel
    {
        public Action<Graphics> PaintContent;
        Bitmap contentCache;
        int cacheW, cacheH;
        public RecoveryCanvas()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            AutoScroll = true;
            BackColor = Color.White;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (PaintContent == null) { base.OnPaint(e); return; }
            int vw = ClientSize.Width, vh = ClientSize.Height;
            if (vw <= 1 || vh <= 1) return;
            int contentH = Math.Max(vh, AutoScrollMinSize.Height);
            if (contentCache == null || cacheW != vw || cacheH != contentH)
            {
                if (contentCache != null) { try { contentCache.Dispose(); } catch { } }
                contentCache = new Bitmap(vw, contentH, PixelFormat.Format32bppPArgb);
                using (Graphics cg = Graphics.FromImage(contentCache))
                {
                    cg.Clear(BackColor);
                    cg.SmoothingMode = SmoothingMode.AntiAlias;
                    cg.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                    cg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    PaintContent(cg);
                }
                cacheW = vw; cacheH = contentH;
            }
            int sx = Math.Max(0, -AutoScrollPosition.X);
            int sy = Math.Max(0, -AutoScrollPosition.Y);
            if (sy + vh > cacheH) sy = Math.Max(0, cacheH - vh);
            e.Graphics.DrawImage(contentCache, new Rectangle(0, 0, vw, vh), new Rectangle(sx, sy, vw, vh), GraphicsUnit.Pixel);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && contentCache != null) { try { contentCache.Dispose(); } catch { } }
            base.Dispose(disposing);
        }
    }

    class RecoveryPlanDialog : Form
    {
        readonly Palette P;
        readonly RecoveryConfig cfg;
        readonly RecoveryPlan plan;
        readonly float k;
        Panel head, footer;
        RecoveryCanvas canvas;
        QpButton btnReset, btnClose;
        Font fTitle, fSub, fSection, fBody, fBodyB, fSmall, fTiny, fBig, fNum, fNumB, fBtn;
        int contentBottomPx;

        public RecoveryPlanDialog(RecoveryConfig c, RecoveryPlan p, Palette pal)
        {
            P = pal ?? UiTheme.Build(false);
            cfg = c ?? new RecoveryConfig();
            plan = p;
            k = UiTheme.DpiScale(this);

            Text = "小资金渐进回本计划";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = P.page;
            ForeColor = P.ink;
            ClientSize = new Size(UiTheme.S(900, k), UiTheme.S(820, k));
            MinimumSize = new Size(UiTheme.S(760, k), UiTheme.S(620, k));
            DoubleBuffered = true;
            KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            // Graphics below is scaled by k, so fonts are created at logical pixel sizes.
            fTitle = UiTheme.Px(20f, FontStyle.Bold, 1f);
            fSub = UiTheme.Px(12f, FontStyle.Regular, 1f);
            fSection = UiTheme.Px(14f, FontStyle.Bold, 1f);
            fBody = UiTheme.Px(12f, FontStyle.Regular, 1f);
            fBodyB = UiTheme.Px(12f, FontStyle.Bold, 1f);
            fSmall = UiTheme.Px(11f, FontStyle.Regular, 1f);
            fTiny = UiTheme.Px(10.5f, FontStyle.Regular, 1f);
            fBig = UiTheme.Px(28f, FontStyle.Bold, 1f);
            fNum = UiTheme.Px(15f, FontStyle.Regular, 1f);
            fNumB = UiTheme.Px(16f, FontStyle.Bold, 1f);
            fBtn = UiTheme.Px(13f, FontStyle.Bold, k);

            head = new Panel();
            head.BackColor = P.card;
            head.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(P.line, 1f))
                    e.Graphics.DrawLine(pen, 0, head.Height - 1, head.Width, head.Height - 1);
            };
            Controls.Add(head);
            Label title = new Label();
            title.Text = "小资金渐进回本计划";
            title.Font = UiTheme.Px(19f, FontStyle.Bold, k); title.ForeColor = P.ink; title.BackColor = P.card;
            title.AutoSize = false; title.TextAlign = ContentAlignment.MiddleLeft; title.Name = "headTitle";
            head.Controls.Add(title);
            Label sub = new Label();
            sub.Text = "不追加本金 · 不指定基金 · 只定阶段仓位/止损/冷静期规则；不承诺收益";
            sub.Font = UiTheme.Px(12f, FontStyle.Regular, k); sub.ForeColor = P.muted; sub.BackColor = P.card;
            sub.AutoSize = false; sub.TextAlign = ContentAlignment.MiddleLeft; sub.Name = "headSub";
            head.Controls.Add(sub);

            canvas = new RecoveryCanvas();
            canvas.BackColor = P.page;
            canvas.PaintContent = PaintBody;
            canvas.HandleCreated += delegate { UiTheme.ApplyNativeControlTheme(canvas, P.dark); };
            Controls.Add(canvas);

            footer = new Panel();
            footer.BackColor = P.card;
            footer.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(P.line, 1f))
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };
            Controls.Add(footer);

            btnReset = new QpButton("重置回本起点", P, false, false);
            btnReset.Font = fBtn;
            btnReset.Click += delegate
            {
                bool confirmed = ConfirmDialog.Ask(this, ConfigStore.Load(), "重置回本起点",
                    "将按当前持仓与可用现金重新记录回本起点和目标总资产。\n历史操作单不受影响。\n\n确认重置？",
                    "确认重置", false);
                if (confirmed) { DialogResult = DialogResult.Retry; Close(); }
            };
            footer.Controls.Add(btnReset);

            btnClose = new QpButton("关闭", P, true, false);
            btnClose.Font = fBtn;
            btnClose.DialogResult = DialogResult.Cancel;
            footer.Controls.Add(btnClose);
            AcceptButton = btnClose;
            CancelButton = btnClose;
            DoLayout();
            Shown += delegate { DoLayout(); canvas.Focus(); };
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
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
            DoLayout();
        }

        void DoLayout()
        {
            if (head == null || footer == null || canvas == null) return;
            int W = ClientSize.Width, H = ClientSize.Height;
            int headH = UiTheme.S(74, k), footerH = UiTheme.S(64, k);
            head.Bounds = new Rectangle(0, 0, W, headH);
            footer.Bounds = new Rectangle(0, H - footerH, W, footerH);
            canvas.Bounds = new Rectangle(0, headH, W, Math.Max(10, H - headH - footerH));
            canvas.AutoScrollMinSize = new Size(0, UiTheme.S(1210f, k));
            Control[] hc = head.Controls.Find("headTitle", false);
            if (hc.Length > 0) hc[0].Bounds = new Rectangle(UiTheme.S(24, k), UiTheme.S(12, k), Math.Max(100, W - UiTheme.S(48, k)), UiTheme.S(30, k));
            Control[] hs = head.Controls.Find("headSub", false);
            if (hs.Length > 0) hs[0].Bounds = new Rectangle(UiTheme.S(24, k), UiTheme.S(42, k), Math.Max(100, W - UiTheme.S(48, k)), UiTheme.S(22, k));
            int btnH = UiTheme.S(38, k), by = Math.Max(0, (footerH - btnH) / 2);
            int pad = UiTheme.S(20, k), gap = UiTheme.S(10, k);
            int closeW = UiTheme.S(92, k), resetW = UiTheme.S(124, k);
            btnClose.Bounds = new Rectangle(W - pad - closeW, by, closeW, btnH);
            btnReset.Bounds = new Rectangle(btnClose.Left - gap - resetW, by, resetW, btnH);
        }

        void T(Graphics g, string s, Font f, Color c, float x, float y, float w, float h, bool ellipsis)
        {
            DrawKit.Left(g, s, f, c, x, y, w, h, ellipsis);
        }

        void TR(Graphics g, string s, Font f, Color c, float x, float y, float w, float h, bool ellipsis)
        {
            DrawKit.Right(g, s, f, c, x, y, w, h, ellipsis);
        }

        void TC(Graphics g, string s, Font f, Color c, float x, float y, float w, float h, bool ellipsis)
        {
            DrawKit.Center(g, s, f, c, x, y, w, h, ellipsis);
        }

        static string Money(double v) { return "¥" + v.ToString("N2", CultureInfo.InvariantCulture); }
        static string Pct(double v) { return v.ToString("0.0", CultureInfo.InvariantCulture) + "%"; }

        void PaintBody(Graphics g)
        {
            float kk = k;
            float cw = Math.Max(660f, canvas.ClientSize.Width / kk - 28f);
            float x = 12f;
            float right = x + cw;
            float y = 0f;
            g.ScaleTransform(kk, kk);

            RecoveryPlan p = plan;
            if (p == null)
            {
                DrawKit.Card(g, P, x, y, cw, 80f);
                T(g, "暂无可计算的回本计划数据", fSection, P.muted, x + 20, y + 24, cw - 40, 28, false);
                canvas.AutoScrollMinSize = new Size(0, UiTheme.S(110, kk));
                return;
            }

            // ---------- card 1: current progress ----------
            float c1h = 250f;
            DrawKit.Card(g, P, x, y, cw, c1h);
            T(g, "回本进度 · 不追加本金", fSection, P.ink, x + 20, y + 14, 260, 24, false);
            string pill = "不指定基金 · 只给规则";
            float pw = DrawKit.Measure(g, pill, fSmall) + 18f;
            DrawKit.FillRound(g, new RectangleF(x + 20 + DrawKit.Measure(g, "回本进度 · 不追加本金", fSection) + 12, y + 16, pw, 21), 10, P.accentSoft);
            TC(g, pill, fSmall, P.accent, x + 20 + DrawKit.Measure(g, "回本进度 · 不追加本金", fSection) + 12, y + 16, pw, 21, false);
            TR(g, "计划起点 " + (string.IsNullOrEmpty(cfg.startedAt) ? "—" : cfg.startedAt.Substring(0, Math.Min(10, cfg.startedAt.Length))), fTiny, P.muted, right - 240, y + 16, 220, 20, true);

            T(g, "待回本", fSmall, P.muted, x + 20, y + 52, 100, 16, false);
            T(g, p.gap > 0.005 ? Money(p.gap) : "已回本", fBig, p.gap > 0.005 ? P.accent : P.rise, x + 20, y + 66, 300, 38, false);
            TR(g, "当前总资产 " + Money(p.currentTotal) + "  →  目标 " + Money(p.targetTotal), fBody, P.ink2, right - 470, y + 58, 450, 20, true);
            string prog = p.gap <= 0.005 ? "已达成目标 · 不再扩大短线仓" : ("已回收 " + Pct(p.progressPct) + " · 还需总资产 +" + Pct(p.needReturnPct));
            TR(g, prog, fBodyB, p.gap <= 0.005 ? P.rise : P.ink, right - 470, y + 80, 450, 22, true);

            float barX = x + 20f, barY = y + 112f, barW = cw - 40f;
            DrawKit.FillRound(g, new RectangleF(barX, barY, barW, 8f), 4, P.soft);
            float frac = (float)Math.Max(0.0, Math.Min(1.0, p.progressPct / 100.0));
            if (frac > 0.001f) DrawKit.FillRound(g, new RectangleF(barX, barY, Math.Max(5f, barW * frac), 8f), 4, p.gap > 0.005 ? P.accent : P.rise);
            for (int mi = 1; mi <= 3; mi++)
            {
                float mx = barX + barW * (mi * 0.25f);
                using (Pen pen = new Pen(P.card, 1.5f)) g.DrawLine(pen, mx, barY - 2, mx, barY + 10);
            }

            float sy = y + 136f;
            float colW = (cw - 40f) / 4f;
            string[] labels = { "当前阶段", "阶段短线仓上限", "单笔风险上限", "基准回本路径" };
            string[] vals = {
                "阶段 " + p.stage + " · " + (p.stage == 1 ? "试运行" : (p.stage == 2 ? "稳定" : "滚动")) + " " + p.stagePct.ToString("0.#", CultureInfo.InvariantCulture) + "%",
                Money(p.sleeveCap) + "（≤可用现金）",
                Money(p.perTradeRisk) + "（0.75% 总资产）",
                p.monthsBase > 0 ? ("约 " + p.monthsBase + " 个月（+" + p.monthlyBasePct.ToString("0.#", CultureInfo.InvariantCulture) + "%/月）") : "已达成"
            };
            for (int i = 0; i < 4; i++)
            {
                float cx = x + 20 + i * colW;
                T(g, labels[i], fTiny, P.muted, cx, sy, colW - 6, 16, false);
                T(g, vals[i], i == 1 ? fBodyB : fBody, i == 1 ? P.accent : P.ink, cx, sy + 17, colW - 6, 20, true);
            }

            RectangleF stBox = new RectangleF(x + 20, y + 194, cw - 40, 42);
            bool okTone = p.tone == "ok";
            DrawKit.FillRound(g, stBox, 9, okTone ? P.riseSoft : P.warnSoft);
            string stTitle = "当前执行状态：" + p.status + (p.status == "等待" ? "（暂不开短线仓）" : "");
            DrawKit.Left(g, stTitle, fBodyB, okTone ? P.rise : P.warn, stBox.X + 12, stBox.Y + 3, 260, 18, false);
            string reason = p.reasons.Count == 0 ? "条件已满足：按本计划规则执行，具体标的由你自行确认" : string.Join(" · ", p.reasons.ToArray());
            DrawKit.Left(g, reason, fTiny, P.ink2, stBox.X + 12, stBox.Y + 21, stBox.Width - 24, 17, true);
            y += c1h + 12f;

            // ---------- card 2: stages ----------
            float c2h = 168f;
            DrawKit.Card(g, P, x, y, cw, c2h);
            T(g, "三档推进 · 慢慢加额度", fSection, P.ink, x + 20, y + 14, 300, 24, false);
            TR(g, "阶段只升不猛跳；回撤即降档", fTiny, P.muted, right - 260, y + 16, 240, 20, true);
            float sw = (cw - 40f) / 3f;
            string[] stageTitles = { "阶段 1 · 试运行", "阶段 2 · 稳定", "阶段 3 · 滚动" };
            string[] stTrigger = { "回收 <10% 亏损", "回收 ≥10% 亏损", "回收 ≥35% 亏损" };
            string[] stCap = { "短线仓上限 10% · " + Money(p.currentTotal * 0.10), "短线仓上限 18% · " + Money(p.currentTotal * 0.18), "短线仓上限 25% · " + Money(p.currentTotal * 0.25) };
            string[] stDesc = { "先用小额度跑顺规则，不急着回本", "只做符合规则的 7–30 天波段", "回收 100% 即达成目标，不再扩大" };
            for (int i = 0; i < 3; i++)
            {
                float cx = x + 20f + i * sw;
                RectangleF box = new RectangleF(cx, y + 46, sw - 10, 86);
                Color bg = i + 1 == p.stage ? P.accentSoft : P.soft;
                DrawKit.FillRound(g, box, 10, bg);
                Color tc = i + 1 == p.stage ? P.accent : P.ink;
                T(g, stageTitles[i], fBodyB, tc, box.X + 12, box.Y + 7, box.Width - 24, 20, false);
                T(g, stTrigger[i] + "  ·  " + stCap[i], fTiny, P.ink2, box.X + 12, box.Y + 28, box.Width - 24, 17, true);
                T(g, stDesc[i], fSmall, P.muted, box.X + 12, box.Y + 52, box.Width - 24, 24, true);
            }
            T(g, "任一阶段：该阶段短线本金回撤 >" + cfg.stageDrawdownLimitPct.ToString("0.#", CultureInfo.InvariantCulture) + "%，或月度亏损 >" + cfg.monthlyLossLimitPct.ToString("0.#", CultureInfo.InvariantCulture) + "% → 退回上一档 / 暂停；不借钱、不追加本金。", fTiny, P.muted, x + 20, y + 140, cw - 40, 18, true);
            y += c2h + 12f;

            // ---------- card 3: math path ----------
            float c3h = 176f;
            DrawKit.Card(g, P, x, y, cw, c3h);
            T(g, "目标路径 · 数学推演（不是收益承诺）", fSection, P.ink, x + 20, y + 14, 360, 24, false);
            TR(g, "复利换算 · 实际可能更久或继续亏损", fTiny, P.muted, right - 300, y + 16, 280, 20, true);
            string[] sc = { "保守", "基准", "进取" };
            double[] mr = { p.monthlyConservativePct, p.monthlyBasePct, p.monthlyAggressivePct };
            double[] ma = { p.monthlyConservativeAmt, p.monthlyBaseAmt, p.monthlyAggressiveAmt };
            int[] mm = { p.monthsConservative, p.monthsBase, p.monthsAggressive };
            for (int i = 0; i < 3; i++)
            {
                float ry = y + 48 + i * 28f;
                RectangleF row = new RectangleF(x + 20, ry, cw - 40, 24);
                if (i == 1) DrawKit.FillRound(g, row, 7, P.accentSoft);
                Color tc = i == 1 ? P.accent : P.ink;
                T(g, sc[i], fBodyB, tc, row.X + 10, ry, 70, 24, false);
                T(g, "月净 +" + mr[i].ToString("0.#", CultureInfo.InvariantCulture) + "% 总资产", fBody, tc, row.X + 90, ry, 220, 24, false);
                T(g, "每月约 " + Money(ma[i]), fBody, tc, row.X + 320, ry, 180, 24, false);
                TR(g, mm[i] > 0 ? ("约 " + mm[i] + " 个月") : "已达成", fBodyB, tc, row.X + row.Width - 170, ry, 160, 24, true);
            }
            T(g, "要把总资产做到月净 +" + p.monthlyBasePct.ToString("0.#", CultureInfo.InvariantCulture) + "%，若短线仓用满 25%，短线仓自身需月净 +" + p.requiredSleeveMonthlyBasePct.ToString("0.0", CultureInfo.InvariantCulture) + "%；做不到就按保守路径走，不靠加仓硬追。", fTiny, P.muted, x + 20, y + 138, cw - 40, 17, true);
            T(g, "月增金额按当前总资产 " + Money(p.currentTotal) + " 计算；目标总资产 " + Money(p.targetTotal) + " 保持不变。", fTiny, P.muted, x + 20, y + 154, cw - 40, 16, true);
            y += c3h + 12f;

            // ---------- card 4: discipline ----------
            string[][] rules = new string[][] {
                new string[] { "不追加本金", "只用现有可用现金 " + Money(p.cash) + " 内的阶段额度；不借钱、不动生活备用金。" },
                new string[] { "不指定基金", "本计划只给金额、仓位、止损止盈与阶段规则；具体标的由你自行确认，软件不推荐也不自动下单。" },
                new string[] { "开仓前提（有利才动）", "档位非防守 + 数据审计 PASS + 出现合格短线信号；缺一条就空仓等待，无利不动。" },
                new string[] { "最短持有 7 天", "场外基金持有不足 7 天赎回费 1.5%；只做 7–30 天波段，不做 T+1 追涨杀跌。" },
                new string[] { "单笔风险上限", "单笔最多亏 0.75% 总资产（" + Money(p.perTradeRisk) + "）；按 -" + p.stopLossPct.ToString("0.#", CultureInfo.InvariantCulture) + "% 止损反推仓位上限 " + Money(p.riskPositionCap) + "，且受阶段额度 " + Money(p.sleeveCap) + " 更低者约束。" },
                new string[] { "止盈规则", "+1R 卖 1/3 并把止损移到成本；+2R 再卖 1/3；剩余跌破 MA10 或自高点回撤 8% 走。" },
                new string[] { "熔断与冷静期", "连续 " + cfg.pauseAfterLosses + " 笔止损停 " + cfg.pauseDays + " 个交易日；单日亏 >2% 次日停手；单周 >4% 当周停手；月亏 >8% 退回阶段 1。" },
                new string[] { "回本后收手", "每回收 10% 亏损就把对应利润转回现金/低风险；达成 100% 后停止短线加码，回到核心配置。" }
            };
            float c4h = 50f + rules.Length * 36f + 12f;
            DrawKit.Card(g, P, x, y, cw, c4h);
            T(g, "操作纪律 · 先活下来，再谈回本", fSection, P.ink, x + 20, y + 14, 360, 24, false);
            TR(g, "本计划不指定基金，只约束手", fTiny, P.muted, right - 260, y + 16, 240, 20, true);
            for (int i = 0; i < rules.Length; i++)
            {
                float ry = y + 46 + i * 36f;
                DrawKit.FillRound(g, new RectangleF(x + 20, ry + 1, 22, 22), 7, P.accentSoft);
                TC(g, (i + 1).ToString(CultureInfo.InvariantCulture), fBodyB, P.accent, x + 20, ry + 1, 22, 22, false);
                T(g, rules[i][0], fBodyB, P.ink, x + 52, ry - 1, 190, 20, false);
                T(g, rules[i][1], fSmall, P.ink2, x + 52, ry + 17, cw - 84, 17, true);
            }
            y += c4h + 12f;

            // ---------- card 5: milestones ----------
            float c5h = 164f;
            DrawKit.Card(g, P, x, y, cw, c5h);
            T(g, "回本里程碑", fSection, P.ink, x + 20, y + 14, 220, 24, false);
            TR(g, "初始待回本 " + Money(p.initialGap), fTiny, P.muted, right - 240, y + 16, 220, 20, true);
            double[] ms = { 0.25, 0.50, 0.75, 1.00 };
            float mw = (cw - 40f) / 4f;
            for (int i = 0; i < ms.Length; i++)
            {
                float mx = x + 20f + i * mw;
                RectangleF box = new RectangleF(mx, y + 46, mw - 10, 78);
                DrawKit.FillRound(g, box, 10, i == 3 ? P.accentSoft : P.soft);
                double rec = p.initialGap * ms[i];
                double tot = p.startTotal + rec;
                Color hc = i == 3 ? P.accent : P.ink;
                T(g, (ms[i] * 100).ToString("0", CultureInfo.InvariantCulture) + "%", fNumB, hc, box.X + 12, box.Y + 7, box.Width - 24, 22, false);
                T(g, "回收 " + Money(rec), fSmall, P.ink2, box.X + 12, box.Y + 31, box.Width - 24, 18, false);
                T(g, "总资产 " + Money(tot), fSmall, P.muted, box.X + 12, box.Y + 50, box.Width - 24, 18, false);
            }
            T(g, "每跨过一个里程碑，不提高风险，只把该阶段盈利转为现金/低风险仓位。", fTiny, P.muted, x + 20, y + 136, cw - 40, 18, true);
            y += c5h + 10f;

            T(g, "本计划仅为资金管理与交易纪律工具，不构成投资建议；基金有风险，盈亏由本人承担，软件不自动下单。", fTiny, P.muted, x + 20, y, cw - 40, 18, true);
            y += 30f;
            contentBottomPx = UiTheme.S(1210f, kk);
        }
    }
}
