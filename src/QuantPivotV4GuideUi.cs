using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

namespace QuantPivot
{
    partial class MainForm
    {
        // ======================= v3.8 第 8 页：指导（今日指导 / 模拟盘） =======================

        GuideConfig v4GuideCfg;
        string v4PaperTab = "guide";
        PaperRuntime v4Paper;
        bool v4PaperLoading;
        int v4PaperSeq;
        string v4PaperMsg = "";

        void V4EnsureGuideCfg()
        {
            if (v4GuideCfg == null) v4GuideCfg = GuideStore.Load();
        }

        GuideResult V4BuildGuide()
        {
            V4EnsureGuideCfg();
            try { return GuideEngine.Build(planResult, v4GuideCfg, DateTime.Now); }
            catch (Exception ex)
            {
                GuideResult r = new GuideResult();
                r.light = "red"; r.lightLabel = "红灯 · 暂不操作"; r.headline = "指导生成失败"; r.summary = ex.Message;
                r.disclaimer = "本指导仅解释并收紧现有操作单，不构成投资建议，不保证收益。";
                return r;
            }
        }

        void V4AfterPlanBuilt()
        {
            V4EnsureGuideCfg();
            if (v4GuideCfg != null && v4GuideCfg.autoFollow && planResult != null && planResult.ok && planResult.actionable && !v4PaperLoading)
                V4StartPaperRefresh(false, true);
            if (page == 7) Invalidate();
        }

        void V4StartPaperRefresh(bool forceNav, bool allowAutoFollow)
        {
            if (v4PaperLoading) return;
            V4EnsureGuideCfg();
            v4PaperLoading = true;
            int seq = ++v4PaperSeq;
            PortfolioData pf = portfolio;
            PlanResult pr = planResult;
            GuideConfig gc = v4GuideCfg;
            DateTime now = DateTime.Now;
            ThreadPool.QueueUserWorkItem(delegate
            {
                PaperRuntime rt = null; string err = "";
                try
                {
                    rt = PaperEngine.Sync(pf, pr, gc, now, forceNav, allowAutoFollow);
                    try { PaperEngine.BuildViews(rt, pf, now, true); } catch { }
                }
                catch (Exception ex) { err = ex.Message; }
                V22Post(delegate
                {
                    if (seq != v4PaperSeq || closing) return;
                    v4PaperLoading = false;
                    if (rt != null) { v4Paper = rt; if (!string.IsNullOrEmpty(rt.message)) v4PaperMsg = rt.message; }
                    if (!string.IsNullOrEmpty(err)) { v4PaperMsg = "模拟盘刷新失败：" + err; ShowToast(v4PaperMsg); }
                    if (page == 7) Invalidate();
                });
            });
        }

        void V4StartPaperTask(Func<PaperRuntime> task)
        {
            if (v4PaperLoading) { ShowToast("模拟盘正在处理，请稍候…"); return; }
            v4PaperLoading = true;
            int seq = ++v4PaperSeq;
            PortfolioData pf = portfolio;
            DateTime now = DateTime.Now;
            ThreadPool.QueueUserWorkItem(delegate
            {
                PaperRuntime rt = null; string err = "";
                try
                {
                    rt = task();
                    if (rt != null) { try { PaperEngine.BuildViews(rt, pf, DateTime.Now, true); } catch { } }
                }
                catch (Exception ex) { err = ex.Message; }
                V22Post(delegate
                {
                    if (seq != v4PaperSeq || closing) return;
                    v4PaperLoading = false;
                    string msg = err;
                    if (rt != null) { v4Paper = rt; if (!string.IsNullOrEmpty(rt.message)) msg = rt.message; }
                    if (!string.IsNullOrEmpty(msg)) { v4PaperMsg = msg; ShowToast(msg); }
                    if (page == 7) Invalidate();
                });
            });
        }

        PlanOrder V4FindOrder(string id)
        {
            if (planResult == null || planResult.orders == null || string.IsNullOrEmpty(id)) return null;
            foreach (PlanOrder o in planResult.orders) if (o != null && o.id == id) return o;
            return null;
        }

        void V4PlacePlanOrderToPaper(PlanOrder o)
        {
            if (o == null) { ShowToast("未找到该操作单"); return; }
            if (o.code == "") return;
            string sideTxt = o.side == "buy" ? "买入" : "卖出";
            string msg = "只写入模拟盘，不改真实持仓、流水或操作单执行状态。\n\n" + o.name + "（" + o.code + "）\n模拟" + sideTxt + " ¥" + o.amount.ToString("N2", CultureInfo.InvariantCulture) + "\n\n确认记入模拟盘？";
            if (!ConfirmDialog.Ask(this, config, "只记模拟盘", msg, "记入模拟盘", false)) return;
            V4EnsureGuideCfg();
            PortfolioData pf = portfolio; PlanResult pr = planResult; GuideConfig gc = v4GuideCfg; PlanOrder target = o; DateTime now = DateTime.Now;
            V4StartPaperTask(delegate
            {
                bool ok; string m;
                return PaperEngine.PlaceManualPlanOrder(pf, pr, gc, target, now, out ok, out m);
            });
        }

        bool V4HandleAction(string action, string tag)
        {
            if (action == "v4_tab")
            {
                if (tag == "guide" || tag == "paper")
                {
                    v4PaperTab = tag; scrollY = 0;
                    if (tag == "paper" && v4Paper == null && !v4PaperLoading) V4StartPaperRefresh(false, false);
                    Invalidate();
                }
                return true;
            }
            if (action == "guide_refresh")
            {
                V4EnsureGuideCfg();
                if (planResult == null && !planLoading) StartPlanBuild(false);
                else StartPlanBuild(true);
                if (v4PaperTab == "paper") V4StartPaperRefresh(false, true);
                ShowToast("正在刷新今日指导与操作单…");
                return true;
            }
            if (action == "guide_explain" || action == "plan_explain")
            {
                PlanOrder o = V4FindOrder(tag);
                if (o == null) { ShowToast("未找到该操作单"); return true; }
                string txt = QpEvidenceService.ExplainOrder(o, planResult, config, snapshot, pstate, portfolio, planConfig, true);
                using (QpInsightForm dlg = new QpInsightForm("看讲解 · " + o.name, txt)) dlg.ShowDialog(this);
                return true;
            }
            if (action == "guide_sim" || action == "plan_sim")
            {
                PlanOrder o = V4FindOrder(tag);
                V4PlacePlanOrderToPaper(o);
                return true;
            }
            if (action == "paper_refresh")
            {
                V4StartPaperRefresh(true, true);
                ShowToast("正在刷新模拟盘并结算正式净值…");
                return true;
            }
            if (action == "paper_toggle_auto")
            {
                V4EnsureGuideCfg();
                v4GuideCfg.autoFollow = !v4GuideCfg.autoFollow;
                GuideStore.Save(v4GuideCfg);
                GuideConfig gc = v4GuideCfg; bool on = gc.autoFollow;
                PortfolioData pf = portfolio; PlanResult pr = planResult; DateTime now = DateTime.Now;
                V4StartPaperTask(delegate { return PaperEngine.Sync(pf, pr, gc, now, false, on); });
                ShowToast("模拟盘自动跟随已" + (on ? "开启（只影响模拟盘）" : "关闭"));
                return true;
            }
            if (action == "paper_buy" || action == "paper_sell")
            {
                string side = action == "paper_buy" ? "buy" : "sell";
                using (PaperTradeDialog dlg = new PaperTradeDialog(config, portfolio, side, "", 1000))
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK) return true;
                    string code = dlg.SelectedCode; string sd = dlg.SelectedSide; double amount = dlg.Amount;
                    V4EnsureGuideCfg();
                    PortfolioData pf = portfolio; PlanResult pr = planResult; GuideConfig gc = v4GuideCfg; DateTime now = DateTime.Now;
                    V4StartPaperTask(delegate
                    {
                        bool ok; string m;
                        return PaperEngine.PlaceManual(pf, pr, gc, code, sd, amount, now, out ok, out m);
                    });
                }
                return true;
            }
            if (action == "paper_cancel_order")
            {
                if (!ConfirmDialog.Ask(this, config, "撤销模拟单", "撤销后释放冻结资金/份额，不产生真实影响。\n\n确认撤销该模拟单？", "撤销", false)) return true;
                V4EnsureGuideCfg();
                PortfolioData pf = portfolio; PlanResult pr = planResult; GuideConfig gc = v4GuideCfg; DateTime now = DateTime.Now; string oid = tag;
                V4StartPaperTask(delegate
                {
                    bool ok; string m;
                    return PaperEngine.CancelOrder(pf, pr, gc, oid, now, out ok, out m);
                });
                return true;
            }
            if (action == "paper_reset")
            {
                if (!ConfirmDialog.Ask(this, config, "重置模拟轮次", "将归档当前模拟轮次（配置/账户/订单/流水/权益），并以同样初始资金新建一轮。\n真实持仓、流水和操作单不受影响。\n\n确认重置？", "归档并重置", true)) return true;
                V4EnsureGuideCfg();
                PortfolioData pf = portfolio; PlanResult pr = planResult; GuideConfig gc = v4GuideCfg; DateTime now = DateTime.Now;
                V4StartPaperTask(delegate
                {
                    string adir;
                    return PaperEngine.ResetAll(pf, pr, gc, now, out adir);
                });
                return true;
            }
            if (action == "paper_tab_orders") { scrollY = Math.Max(0, scrollY + 160); Invalidate(); return true; }
            return false;
        }

        // ======================= 绘制工具 =======================

        static Color V4LightColor(string light)
        {
            if (light == "green") return Color.FromArgb(22, 163, 74);
            if (light == "yellow") return Color.FromArgb(202, 138, 4);
            return Color.FromArgb(220, 38, 38);
        }

        static string V4Money(double v, int digits)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "—";
            return "¥" + v.ToString("N" + digits, CultureInfo.InvariantCulture);
        }

        static string V4Pct(double v, int digits)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "—";
            return (v > 0 ? "+" : "") + v.ToString("F" + digits, CultureInfo.InvariantCulture) + "%";
        }

        float V4Wrap(Graphics g, string text, Font font, Color color, float x, float y, float w, float h, StringAlignment lineAlign)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.Alignment = StringAlignment.Near;
                sf.LineAlignment = lineAlign;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = 0;
                using (SolidBrush b = new SolidBrush(color))
                    g.DrawString(text ?? "", font, b, new RectangleF(x, y, w, h), sf);
            }
            return h;
        }

        void V4StatRow(Graphics g, Palette p, float x, float y, float w, string label, string value, Color vcol)
        {
            DrawKit.Left(g, label, f12, p.muted, x, y, w * 0.5f, 22, false);
            DrawKit.Right(g, value, f12b, vcol, x + w * 0.5f, y, w * 0.5f, 22, true);
        }

        void V4Section(Graphics g, Palette p, float x, float y, float w, string title)
        {
            DrawKit.Left(g, title, f13b, p.ink, x, y, w, 24, false);
            DrawKit.HLine(g, p.line, x, y + 26, x + w);
        }

        // ======================= 第 8 页入口 =======================

        float V4DrawGuidePage(Graphics g, Palette p, float cx, float cy, float cw, float ch)
        {
            V4EnsureGuideCfg();
            float ty = cy;
            V22DrawSmallTab(g, p, "今日指导", cx, ty, 94, 32, v4PaperTab != "paper", "v4_tab", "guide");
            V22DrawSmallTab(g, p, "模拟盘", cx + 100, ty, 86, 32, v4PaperTab == "paper", "v4_tab", "paper");
            DrawKit.Right(g, "模拟盘与真实账本隔离 · 默认不同步手机端", f11, p.muted, cx + cw - 360, ty, 360, 32, true);
            float by = ty + 44f;
            if (v4PaperTab == "paper") return V4DrawPaperBody(g, p, cx, by, cw, ch);
            return V4DrawGuideBody(g, p, cx, by, cw, ch);
        }

        // ======================= 今日指导 =======================

        float V4DrawGuideBody(Graphics g, Palette p, float cx, float by, float cw, float ch)
        {
            GuideResult gr = V4BuildGuide();
            float y = by;
            Color lc = V4LightColor(gr.light);
            Color lbg = p.dark ? UiTheme.A(lc, 44) : UiTheme.A(lc, 26);
            float headH = 130f;
            DrawKit.Card(g, p, cx, y, cw, headH);
            float pw = Math.Max(88f, DrawKit.Measure(g, gr.lightLabel, f12b) + 30f);
            DrawKit.FillRound(g, new RectangleF(cx + 18, y + 14, pw, 26), 13, lbg);
            DrawKit.Center(g, gr.lightLabel, f12b, lc, cx + 18, y + 14, pw, 26, false);
            string meta = (string.IsNullOrEmpty(gr.date) ? "" : gr.date) + (string.IsNullOrEmpty(gr.band) ? "" : " · 档位 " + gr.band) + " · 规则 " + gr.ruleVersion;
            DrawKit.Left(g, meta, f11, p.muted, cx + 18 + pw + 12, y + 14, cw - pw - 240, 26, true);
            if (planResult != null && planResult.ok && !string.IsNullOrEmpty(planResult.windowStatus))
                DrawKit.Right(g, planResult.windowStatus, f11b, gr.actionable ? lc : p.warn, cx + cw - 230, y + 14, 212, 26, true);
            DrawKit.Left(g, gr.headline, f20b, p.ink, cx + 18, y + 44, cw - 36, 32, true);
            V4Wrap(g, gr.summary, f12, p.ink2, cx + 18, y + 78, cw - 240, 40, StringAlignment.Near);
            float bw = 88f;
            DrawBtn(g, p, "打开操作单", cx + cw - 18 - bw, y + 86, bw, 28, "accent", "goto", "plan");
            DrawBtn(g, p, "刷新指导", cx + cw - 18 - bw * 2 - 8, y + 86, bw, 28, "ghost", "guide_refresh", "");
            y += headH + 14f;

            // 动作卡片
            DrawKit.Left(g, "今天只做这几件事", f15b, p.ink, cx, y, 220, 24, false);
            DrawKit.Right(g, gr.light == "green" ? ("最多 3 个动作" + (gr.hiddenActions > 0 ? " · 另有 " + gr.hiddenActions + " 笔在操作单" : "")) : "黄/红灯不出新买单", f11, p.muted, cx + cw - 300, y + 2, 300, 22, true);
            y += 30f;
            if (gr.actions == null || gr.actions.Count == 0)
            {
                float eh = 74f;
                DrawKit.Card(g, p, cx, y, cw, eh);
                DrawKit.Left(g, gr.light == "green" ? "今天不需要操作，保持现金等待下一次信号。" : "先不要下单，等数据/窗口确认后再看这里。", f14b, p.ink2, cx + 18, y + 12, cw - 36, 24, true);
                string sub = gr.dataStatus == "PASS" ? "当前数据体检通过；没有符合稳健优先收紧条件的可执行动作。" : "可点右上角「刷新指导」或到「操作」页查看数据审计原因。";
                DrawKit.Left(g, sub, f11, p.muted, cx + 18, y + 40, cw - 36, 20, true);
                y += eh + 12f;
            }
            else
            {
                for (int i = 0; i < gr.actions.Count; i++)
                {
                    GuideAction a = gr.actions[i];
                    float ah = 116f;
                    DrawKit.Card(g, p, cx, y, cw, ah);
                    float badgeW = 50f;
                    Color bcol = a.side == "buy" ? p.accent : p.fall;
                    DrawKit.FillRound(g, new RectangleF(cx + 16, y + 14, badgeW, 26), 8, bcol);
                    DrawKit.Center(g, a.side == "buy" ? "买入" : "卖出", f12b, Color.White, cx + 16, y + 14, badgeW, 26, false);
                    DrawKit.Left(g, (i + 1).ToString(CultureInfo.InvariantCulture) + ". " + a.name, f15b, p.ink, cx + 76, y + 12, cw - 76 - 170, 24, true);
                    DrawKit.Left(g, a.code + " · " + a.actionTitle + (string.IsNullOrEmpty(a.strategy) ? "" : " · " + a.strategy), f11, p.muted, cx + 76, y + 38, cw - 76 - 170, 18, true);
                    DrawKit.Right(g, "¥" + a.amount.ToString("N2", CultureInfo.InvariantCulture), f20b, p.ink, cx + cw - 170, y + 10, 152, 30, true);
                    DrawKit.Left(g, a.reason, f11, p.ink2, cx + 16, y + 60, cw - 32, 18, true);
                    DrawKit.Left(g, a.riskNote, f10, p.muted, cx + 16, y + 79, cw - 32, 16, true);
                    DrawBtn(g, p, "看步骤", cx + 16, y + 94, 66, 20, "ghost", "guide_explain", a.orderId);
                    DrawBtn(g, p, "只记模拟盘", cx + 88, y + 94, 86, 20, "soft", "guide_sim", a.orderId);
                    DrawKit.Right(g, "先在支付宝手动操作；完成后回操作单勾选并点「已执行」", f10, p.muted, cx + 184, y + 94, cw - 200, 20, true);
                    y += ah + 10f;
                }
                if (gr.hiddenActions > 0)
                {
                    DrawKit.Left(g, "另有 " + gr.hiddenActions + " 笔动作超出每日最多新买笔数，仍保留在「操作」页操作单中，可自行决定是否执行。", f11, p.warn, cx, y, cw, 20, true);
                    y += 24f;
                }
            }

            // 四步流程
            DrawKit.Left(g, "照着做 · 四步", f15b, p.ink, cx, y, 200, 24, false);
            y += 30f;
            string[] stepTitles = { "01 账户体检", "02 今日结论", "03 支付宝照着做", "04 回来确认" };
            float gap = 12f;
            float cardW = (cw - gap) / 2f;
            float cardH = 96f;
            for (int i = 0; i < 4; i++)
            {
                float x = cx + (i % 2) * (cardW + gap);
                float yy = y + (i / 2) * (cardH + 10f);
                DrawKit.Card(g, p, x, yy, cardW, cardH);
                DrawKit.Left(g, stepTitles[i], f13b, p.accent, x + 16, yy + 10, cardW - 32, 22, false);
                string body = gr.steps != null && i < gr.steps.Count ? gr.steps[i] : "";
                V4Wrap(g, body, f11, p.ink2, x + 16, yy + 36, cardW - 32, cardH - 42, StringAlignment.Near);
            }
            y += cardH * 2 + 10f + 14f;

            // 提示与免责声明
            string notice = "";
            if (gr.notices != null && gr.notices.Count > 0) notice = gr.notices[0];
            if (!string.IsNullOrEmpty(notice))
            {
                float nh = 40f;
                DrawKit.FillRound(g, new RectangleF(cx, y, cw, nh), 10, p.warnSoft);
                DrawKit.Left(g, "提示：" + notice, f11, p.warn, cx + 14, y, cw - 28, nh, true);
                y += nh + 10f;
            }
            string extra = "";
            if (planResult != null && !planResult.ok && !string.IsNullOrEmpty(planResult.error)) extra = "操作单错误：" + planResult.error;
            else if (planResult == null) extra = planLoading ? "正在生成今日操作单…若长时间无结果，请点「刷新指导」。" : "今日操作单尚未生成。";
            if (!string.IsNullOrEmpty(extra))
            {
                DrawKit.Left(g, extra, f11, p.warn, cx, y, cw, 20, true);
                y += 22f;
            }
            V4Wrap(g, gr.disclaimer + " 今日指导只解释并收紧现有操作单，不会另造信号，也不会绕过数据/风控/费用闸门。", f10, p.muted, cx, y, cw, 40, StringAlignment.Near);
            return y + 44f;
        }

        // ======================= 模拟盘 =======================

        float V4DrawPaperBody(Graphics g, Palette p, float cx, float by, float cw, float ch)
        {
            float y = by;
            if (v4Paper == null)
            {
                DrawKit.Card(g, p, cx, y, cw, 110f);
                DrawKit.Left(g, v4PaperLoading ? "正在初始化模拟盘…" : "模拟盘尚未加载", f15b, p.ink, cx + 18, y + 16, cw - 36, 26, false);
                DrawKit.Left(g, "模拟盘独立存放在 data\\paper，首次使用会给 ¥10,000 初始资金；不读写真实持仓与流水。", f11, p.muted, cx + 18, y + 46, cw - 180, 20, true);
                DrawBtn(g, p, "加载模拟盘", cx + cw - 18 - 98, y + 38, 98, 30, "accent", "paper_refresh", "");
                return y + 110f;
            }
            PaperRuntime rt = v4Paper;
            PaperStats st = rt.stats ?? new PaperStats();
            PaperConfig cfg = rt.config ?? new PaperConfig();
            PaperAccount acc = rt.account ?? new PaperAccount();
            if (!v4PaperLoading && IsHandleCreated && !curOffscreen) { /* 数据由 手动刷新 / 自动跟随 / 进入页面 触发，不在绘制里发起网络 */ }

            // 控制卡
            float hh = 124f;
            DrawKit.Card(g, p, cx, y, cw, hh);
            DrawKit.Left(g, "模拟盘 · " + cfg.runId, f15b, p.ink, cx + 18, y + 12, cw - 340, 24, true);
            string sub = "规则 " + cfg.ruleVersion + " · 稳健优先 · 起点 " + acc.startDate + " · 初始 " + V4Money(acc.initialCash, 0) + " · 自动跟随 " + (cfg.autoFollow ? "开启（仅模拟）" : "关闭");
            DrawKit.Left(g, sub, f11, p.muted, cx + 18, y + 38, cw - 340, 18, true);
            DrawKit.Right(g, V4Money(st.totalEquity, 2), f24b, p.ink, cx + cw - 300, y + 8, 282, 32, true);
            Color rc = double.IsNaN(st.totalReturnPct) ? p.muted : UpDownColor(p, st.totalReturnPct);
            string rtxt = "累计 " + V4Pct(st.totalReturnPct, 2) + (st.benchReturnPct == st.benchReturnPct ? " · 沪深300 " + V4Pct(st.benchReturnPct, 2) : "");
            DrawKit.Right(g, rtxt, f11b, rc, cx + cw - 360, y + 40, 342, 18, true);

            float bx = cx + 18;
            DrawBtn(g, p, v4PaperLoading ? "刷新中…" : "刷新净值", bx, y + 82, 86, 28, "accent", "paper_refresh", ""); bx += 94;
            DrawBtn(g, p, "模拟买入", bx, y + 82, 82, 28, "soft", "paper_buy", ""); bx += 90;
            DrawBtn(g, p, "模拟卖出", bx, y + 82, 82, 28, "soft", "paper_sell", ""); bx += 90;
            DrawBtn(g, p, cfg.autoFollow ? "自动跟随：开" : "自动跟随：关", bx, y + 82, 122, 28, "ghost", "paper_toggle_auto", ""); bx += 130;
            DrawBtn(g, p, "重置轮次", bx, y + 82, 84, 28, "danger", "paper_reset", "");
            string msg = !string.IsNullOrEmpty(v4PaperMsg) ? v4PaperMsg : (rt.message ?? "");
            if (!string.IsNullOrEmpty(msg))
                DrawKit.Right(g, msg, f10, p.muted, cx + cw - 420, y + 88, 402, 20, true);
            y += hh + 12f;

            float gap = 14f;
            float leftW = (float)Math.Floor((cw - gap) * 0.54f);
            float rightW = cw - leftW - gap;
            float rightX = cx + leftW + gap;

            // 左：账户与统计
            float ly = y;
            float statH = 724f;
            DrawKit.Card(g, p, cx, ly, leftW, statH);
            DrawKit.Left(g, "账户与统计", f15b, p.ink, cx + 16, ly + 12, 160, 24, false);
            string mode = st.sampleSufficient ? "样本达标" : "样本不足 · 暂不评估胜率";
            float mpw = PillWidth(g, mode);
            DrawPill(g, p, mode, st.sampleSufficient ? p.live : p.warn, st.sampleSufficient ? p.liveSoft : p.warnSoft, cx + leftW - 16 - mpw, ly + 13, 22);
            float sx = cx + 16, sw = leftW - 32, sy = ly + 44;

            V4Section(g, p, sx, sy, sw, "资金");
            sy += 30;
            V4StatRow(g, p, sx, sy, sw, "总权益", V4Money(st.totalEquity, 2), p.ink); sy += 23;
            V4StatRow(g, p, sx, sy, sw, "可用现金", V4Money(st.cash, 2), p.ink2); sy += 23;
            V4StatRow(g, p, sx, sy, sw, "冻结买单现金", V4Money(st.frozenBuyCash, 2), st.frozenBuyCash > 0.005 ? p.warn : p.muted); sy += 23;
            V4StatRow(g, p, sx, sy, sw, "持仓市值", V4Money(st.positionsValue, 2), p.ink2); sy += 23;
            V4StatRow(g, p, sx, sy, sw, "在途赎回（未到账不可用）", V4Money(st.pendingValue, 2), st.pendingValue > 0.005 ? p.warn : p.muted); sy += 23;
            V4StatRow(g, p, sx, sy, sw, "已实现盈亏 / 累计费用", V4Money(st.realizedPnl, 2) + " / " + V4Money(st.totalFees, 2), st.realizedPnl > 0 ? p.rise : (st.realizedPnl < 0 ? p.fall : p.ink2)); sy += 26;

            V4Section(g, p, sx, sy, sw, "收益与回撤"); sy += 30;
            V4StatRow(g, p, sx, sy, sw, "累计收益率", V4Pct(st.totalReturnPct, 2), UpDownColor(p, st.totalReturnPct)); sy += 23;
            V4StatRow(g, p, sx, sy, sw, "沪深300 同期", V4Pct(st.benchReturnPct, 2), double.IsNaN(st.benchReturnPct) ? p.muted : UpDownColor(p, st.benchReturnPct)); sy += 23;
            V4StatRow(g, p, sx, sy, sw, "相对沪深300", V4Pct(st.excessPct, 2), double.IsNaN(st.excessPct) ? p.muted : UpDownColor(p, st.excessPct)); sy += 23;
            V4StatRow(g, p, sx, sy, sw, "最大回撤", st.maxDrawdownPct > 0.0001 ? ("-" + st.maxDrawdownPct.ToString("F2", CultureInfo.InvariantCulture) + "%") : "0.00%", p.muted); sy += 26;

            V4Section(g, p, sx, sy, sw, "交易口径 · FIFO 批次扣费后"); sy += 30;
            V4StatRow(g, p, sx, sy, sw, "已平仓样本 / 运行周数", st.closedCount + " 笔 / " + st.weeks.ToString("F1", CultureInfo.InvariantCulture) + " 周", p.ink2); sy += 23;
            string wr = st.closedCount > 0 && st.winRate == st.winRate ? (st.winRate * 100).ToString("F1", CultureInfo.InvariantCulture) + "%" : "—";
            string wrRange = st.closedCount > 0 ? "（95% Wilson " + (st.wilsonLow * 100).ToString("F1", CultureInfo.InvariantCulture) + "%–" + (st.wilsonHigh * 100).ToString("F1", CultureInfo.InvariantCulture) + "%）" : "";
            V4StatRow(g, p, sx, sy, sw, "胜率" + wrRange, st.sampleSufficient ? wr : wr + "（参考）", st.sampleSufficient ? p.ink : p.muted); sy += 23;
            V4StatRow(g, p, sx, sy, sw, "平均盈利 / 平均亏损", V4Money(st.avgWin, 2) + " / " + V4Money(st.avgLoss, 2), p.ink2); sy += 23;
            string pfTxt = double.IsPositiveInfinity(st.profitFactor) ? "∞" : (double.IsNaN(st.profitFactor) ? "—" : st.profitFactor.ToString("F2", CultureInfo.InvariantCulture));
            string payoff = double.IsNaN(st.payoffRatio) ? "—" : st.payoffRatio.ToString("F2", CultureInfo.InvariantCulture);
            V4StatRow(g, p, sx, sy, sw, "盈亏比 / Profit Factor", payoff + " / " + pfTxt, p.ink2); sy += 23;
            V4StatRow(g, p, sx, sy, sw, "单笔期望 / 平均持有天数", V4Money(st.expectancy, 2) + " / " + (double.IsNaN(st.avgHoldDays) ? "—" : st.avgHoldDays.ToString("F1", CultureInfo.InvariantCulture) + " 天"), p.ink2); sy += 26;

            // 样本不足提示框
            float nh = 40f;
            bool enough = st.sampleSufficient;
            DrawKit.FillRound(g, new RectangleF(sx, sy, sw, nh), 9, enough ? p.liveSoft : p.warnSoft);
            V4Wrap(g, st.sampleNote, f11, enough ? p.live : p.warn, sx + 10, sy + 3, sw - 20, nh - 4, StringAlignment.Center);
            sy += nh + 12;

            V4Section(g, p, sx, sy, sw, "信号口径（跟随买单）"); sy += 30;
            PaperSignalStats sg = st.signals ?? new PaperSignalStats();
            string s5 = sg.eval5 > 0 ? (sg.win5 + "/" + sg.eval5 + " 胜 · 均 " + V4Pct(sg.avgRet5Pct, 2)) : "待定（样本未满 T+5）";
            string s20 = sg.eval20 > 0 ? (sg.win20 + "/" + sg.eval20 + " 胜 · 均 " + V4Pct(sg.avgRet20Pct, 2)) : "待定（样本未满 T+20）";
            V4StatRow(g, p, sx, sy, sw, "跟随买单 / T+5 正收益", sg.followBuys + " 笔 · " + s5, p.ink2); sy += 23;
            V4StatRow(g, p, sx, sy, sw, "T+20 正收益", s20, p.ink2); sy += 23;
            string rel = sg.relEval20 > 0 ? (sg.relWin20 + "/" + sg.relEval20 + " 跑赢沪深300") : "待定";
            V4StatRow(g, p, sx, sy, sw, "相对沪深300（T+20）", rel, p.ink2); sy += 23;
            V4StatRow(g, p, sx, sy, sw, "先触 +1R / -1R / 同日不确定", sg.hit1R + " / " + sg.hitMinus1R + " / " + sg.ambiguous1R + (sg.unresolved1R > 0 ? " · 未决 " + sg.unresolved1R : ""), p.ink2); sy += 23;
            string pendingTxt = st.pendingOrders > 0 ? ("待确认/在途 " + st.pendingOrders + " 笔（按正式净值依次结算）") : "没有待确认或到账中的订单";
            DrawKit.Left(g, pendingTxt, f10, p.muted, sx, sy + 2, sw, 18, true);
            sy += 24;

            // 右：持仓
            float ry = y;
            float posH = 48f + Math.Max(1, rt.positions.Count) * 48f + 10f;
            DrawKit.Card(g, p, rightX, ry, rightW, posH);
            DrawKit.Left(g, "模拟持仓", f15b, p.ink, rightX + 16, ry + 12, 140, 24, false);
            DrawKit.Right(g, rt.positions.Count + " 只 · 按最新正式净值估值", f10, p.muted, rightX + rightW - 224, ry + 14, 208, 20, true);
            if (rt.positions.Count == 0)
            {
                DrawKit.Center(g, "暂无持仓（买入确认份额后显示）", f12, p.muted, rightX + 12, ry + 54, rightW - 24, 36, false);
            }
            else
            {
                float py = ry + 46f;
                for (int i = 0; i < rt.positions.Count; i++)
                {
                    PaperPositionView v = rt.positions[i];
                    if (i % 2 == 0) DrawKit.FillRound(g, new RectangleF(rightX + 10, py, rightW - 20, 44f), 9, p.soft);
                    DrawKit.Left(g, v.name, f13b, p.ink, rightX + 18, py + 2, rightW - 150, 20, true);
                    DrawKit.Left(g, v.code + " · " + v.shares.ToString("F2", CultureInfo.InvariantCulture) + " 份 · 净值 " + v.nav.ToString("F4", CultureInfo.InvariantCulture) + "（" + v.navDate + "）", f10, p.muted, rightX + 18, py + 22, rightW - 150, 18, true);
                    DrawKit.Right(g, V4Money(v.marketValue, 2), f13b, p.ink, rightX + rightW - 130, py + 2, 114, 20, true);
                    double pp = v.cost > 0.01 ? v.unrealizedPnl / v.cost * 100.0 : double.NaN;
                    DrawKit.Right(g, V4Pct(pp, 2) + " · 占 " + v.weightPct.ToString("F1", CultureInfo.InvariantCulture) + "%", f11b, UpDownColor(p, v.unrealizedPnl), rightX + rightW - 130, py + 22, 114, 18, true);
                    py += 48f;
                }
            }
            ry += posH + 12f;

            // 右：订单
            List<PaperOrder> showOrders = new List<PaperOrder>();
            for (int i = rt.orders.Count - 1; i >= 0 && showOrders.Count < 8; i--) if (rt.orders[i] != null) showOrders.Add(rt.orders[i]);
            float ordH = 48f + Math.Max(1, showOrders.Count) * 62f + 8f;
            DrawKit.Card(g, p, rightX, ry, rightW, ordH);
            DrawKit.Left(g, "模拟订单 · 最近 8 笔", f15b, p.ink, rightX + 16, ry + 12, 220, 24, false);
            DrawKit.Right(g, rt.orders.Count + " 笔", f11, p.muted, rightX + rightW - 90, ry + 14, 74, 20, true);
            if (showOrders.Count == 0)
            {
                DrawKit.Center(g, "暂无模拟订单", f12, p.muted, rightX + 12, ry + 54, rightW - 24, 36, false);
            }
            else
            {
                float oy = ry + 46f;
                for (int i = 0; i < showOrders.Count; i++)
                {
                    PaperOrder o = showOrders[i];
                    bool pending = o.status == "pending_confirm";
                    DrawKit.FillRound(g, new RectangleF(rightX + 8, oy, rightW - 16, 58f), 9, pending ? (p.dark ? UiTheme.A(p.warn, 26) : UiTheme.A(p.warn, 18)) : p.soft);
                    Color sc = o.side == "buy" ? p.accent : p.fall;
                    DrawKit.FillRound(g, new RectangleF(rightX + 14, oy + 6, 38, 20), 6, sc);
                    DrawKit.Center(g, o.side == "buy" ? "买" : "卖", f11b, Color.White, rightX + 14, oy + 6, 38, 20, false);
                    DrawKit.Left(g, o.name, f12b, p.ink, rightX + 58, oy + 4, rightW - 58 - 100 - 58, 20, true);
                    string stTag = o.status == "pending_confirm" ? "待确认" : (o.status == "pending_arrival" ? "赎回到账中" : (o.status == "confirmed" ? "已确认" : (o.status == "cancelled" ? "已撤销" : o.status)));
                    DrawKit.Right(g, stTag, f11b, pending ? p.warn : (o.status == "confirmed" ? p.live : p.muted), rightX + rightW - 62 - 90, oy + 5, 90, 18, false);
                    DrawKit.Left(g, o.code + " · " + (o.source == "follow" ? "跟随指导" : "手动") + " · ¥" + o.amount.ToString("N2", CultureInfo.InvariantCulture), f10, p.muted, rightX + 58, oy + 23, rightW - 58 - 100 - 16, 16, true);
                    string line3 = "净值日 " + o.tradeDate + (o.side == "buy" ? " · 份额 " + (o.shares > 0 ? o.shares.ToString("F2", CultureInfo.InvariantCulture) : "待确认") : " · " + o.shares.ToString("F2", CultureInfo.InvariantCulture) + " 份 · 到账 " + o.arrivalDate);
                    DrawKit.Left(g, line3, f10, p.ink2, rightX + 14, oy + 39, rightW - 28 - 52, 16, true);
                    if (pending) DrawBtn(g, p, "撤单", rightX + rightW - 60, oy + 30, 46, 22, "ghost", "paper_cancel_order", o.id);
                    oy += 62f;
                }
            }
            ry += ordH + 12f;

            // 底部口径
            float footY = Math.Max(ly + statH, ry) + 12f;
            float footH = 68f;
            DrawKit.Card(g, p, cx, footY, cw, footH);
            string foot = "口径：场外基金 15:00 截止（之后/周末/节假日顺延）；只使用正式公布净值，不估算、不用未来数据；普通基金 T+1 确认、QDII T+2；买入冻结现金、卖出冻结份额，赎回款到账前不计入可用现金；费用复用费率守卫（未配置按保守默认并标注）。";
            V4Wrap(g, foot, f10, p.muted, cx + 16, footY + 8, cw - 32, 34, StringAlignment.Near);
            V4Wrap(g, "隔离：数据仅在 data\\paper，与真实 portfolio.json 完全隔离；默认不参与手机同步；不自动下实盘单；少于 20 个已平仓样本或运行不足 4 周只显示「样本不足，暂不评估胜率」，不承诺保证胜率或收益。", f10, p.muted, cx + 16, footY + 36, cw - 32, 30, StringAlignment.Near);
            return footY + footH;
        }
    }
}
