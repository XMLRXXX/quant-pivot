using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace QuantPivot
{
    class V22ScanTarget
    {
        public string market = "", code = "", name = "", label = "", kind = "etf";
    }

    partial class MainForm
    {
        // ======================= plan background builders =======================

        void V22BuildPlanSync(bool force)
        {
            V22EnsureInit();
            if (planConfig == null) planConfig = PlanStore.LoadConfig(portfolio);
            try
            {
                planResult = PlanService.BuildNow(planConfig, portfolio, pstate, snapshot, force);
                planChecked = PlanStore.LoadChecked(planResult.date);
                foreach (PlanOrder o in planResult.orders) o._checked = planChecked.Contains(o.id);
                PlanStore.SaveResult(planResult);
            }
            catch (Exception ex)
            {
                planResult = new PlanResult();
                planResult.ok = false; planResult.error = ex.Message;
                planResult.date = DateTime.Now.ToString("yyyy-MM-dd");
                planResult.generatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            }
            planLoading = false;
        }

        void StartPlanBuild(bool force)
        {
            if (planLoading) return;
            V22EnsureInit();
            if (planConfig == null) planConfig = PlanStore.LoadConfig(portfolio);
            int seq = ++planSeq;
            planLoading = true;
            PlanConfig cfg = planConfig;
            PortfolioData pdata = portfolio;
            PortfolioState st = pstate;
            QuoteSnapshot snap = snapshot;
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                PlanResult r = null;
                try { r = PlanService.BuildNow(cfg, pdata, st, snap, force); }
                catch (Exception ex)
                {
                    r = new PlanResult(); r.ok = false; r.error = ex.Message;
                    r.date = DateTime.Now.ToString("yyyy-MM-dd"); r.generatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                }
                try { if (r != null && r.ok) PlanStore.SaveResult(r); } catch { }
                V22Post(delegate
                {
                    if (seq != planSeq || closing) return;
                    planResult = r; planLoading = false;
                    if (r != null && !string.IsNullOrEmpty(r.date))
                    {
                        planChecked = PlanStore.LoadChecked(r.date);
                        foreach (PlanOrder o in r.orders) o._checked = planChecked.Contains(o.id);
                    }
                    Invalidate();
                });
            });
        }

        static string V22KindFromLabel(string label)
        {
            if (!string.IsNullOrEmpty(label) && label.IndexOf("ETF", StringComparison.OrdinalIgnoreCase) >= 0) return "etf";
            if (!string.IsNullOrEmpty(label) && label.IndexOf("LOF", StringComparison.OrdinalIgnoreCase) >= 0) return "etf";
            if (!string.IsNullOrEmpty(label) && label.IndexOf("指数", StringComparison.Ordinal) >= 0) return "index";
            return "stock";
        }

        List<V22ScanTarget> V22BuildScanInputs()
        {
            List<V22ScanTarget> targets = new List<V22ScanTarget>();
            HashSet<string> seen = new HashSet<string>();
            // 1) 持仓代理ETF/指数
            if (pstate != null)
            {
                foreach (PortfolioFund f in pstate.ActiveFunds)
                {
                    string m, c, label;
                    if (!KlineService.ResolveFundProxy(f, out m, out c, out label)) continue;
                    string key = m + c;
                    if (!seen.Add(key)) continue;
                    V22ScanTarget t = new V22ScanTarget();
                    t.market = m; t.code = c; t.name = label; t.label = "ETF代理"; t.kind = "etf";
                    targets.Add(t);
                }
            }
            // 2) 自选
            foreach (WatchItem w in watchlist)
            {
                if (w == null) continue;
                string m = w.market, c = w.code;
                if (w.kind == "fund")
                {
                    PortfolioFund pf = PortfolioStore.FindFund(portfolio, w.code);
                    string label;
                    if (pf == null || !KlineService.ResolveFundProxy(pf, out m, out c, out label)) continue;
                }
                string key = m + c;
                if (!seen.Add(key)) continue;
                V22ScanTarget t = new V22ScanTarget();
                t.market = m; t.code = c; t.name = w.name; t.label = w.typeLabel; t.kind = w.kind == "fund" ? "etf" : (string.IsNullOrEmpty(w.kind) ? "stock" : w.kind);
                targets.Add(t);
                if (targets.Count >= 10) break;
            }
            // 3) 穿透前十大持仓股
            double ov;
            List<LookStock> look = LookthroughEngine.Build(pstate, holdingsCache, out ov);
            int addedStocks = 0;
            foreach (LookStock ls in look)
            {
                if (targets.Count >= 14 || addedStocks >= 6) break;
                string mk = StockMarketFor(ls.code);
                if (mk == null) continue;
                string key = mk + ls.code;
                if (!seen.Add(key)) continue;
                V22ScanTarget t = new V22ScanTarget();
                t.market = mk; t.code = ls.code; t.name = ls.name; t.label = "A股"; t.kind = "stock";
                targets.Add(t); addedStocks++;
            }
            return targets;
        }

        List<ScanSignal> V22ScanNow(bool force)
        {
            List<V22ScanTarget> targets = V22BuildScanInputs();
            List<KeyValuePair<string, List<Bar>>> inputs = new List<KeyValuePair<string, List<Bar>>>();
            foreach (V22ScanTarget t in targets)
            {
                try
                {
                    KlineSeries ks = KlineService.LoadOrFetch(t.market, t.code, t.kind, "day", 120, force);
                    if (ks != null && ks.ok && ks.bars != null && ks.bars.Count >= 20)
                        inputs.Add(new KeyValuePair<string, List<Bar>>(t.market + "|" + t.code + "|" + t.name + "|" + t.label, ks.bars));
                }
                catch { }
            }
            List<Bar> bench = null;
            try
            {
                KlineSeries hs = KlineService.LoadOrFetch("sh", "000300", "index", "day", 160, force);
                if (hs != null && hs.ok) bench = hs.bars;
            }
            catch { }
            return Quant.Scan(inputs, bench);
        }

        void V22EnsureScanSync()
        {
            try { scanList = V22ScanNow(false); } catch { scanList = new List<ScanSignal>(); }
            scanLoading = false;
        }

        void StartScan(bool force)
        {
            if (scanLoading) return;
            int seq = ++scanSeq; scanLoading = true;
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<ScanSignal> res = new List<ScanSignal>();
                try { res = V22ScanNow(force); } catch { }
                V22Post(delegate
                {
                    if (seq != scanSeq || closing) return;
                    scanList = res; scanLoading = false; Invalidate();
                });
            });
        }

        static BacktestResult V22BacktestNow(string strategy, bool force)
        {
            try
            {
                KlineSeries hs = KlineService.LoadOrFetch("sh", "000300", "index", "day", 240, force);
                if (hs == null || !hs.ok) { BacktestResult bad = new BacktestResult(); bad.ok = false; bad.error = "沪深300 K线获取失败"; return bad; }
                BacktestResult r = Quant.Backtest(hs.bars, strategy, 0.0025);
                r.name = "沪深300（sh000300）";
                return r;
            }
            catch (Exception ex)
            {
                BacktestResult bad = new BacktestResult(); bad.ok = false; bad.error = ex.Message; return bad;
            }
        }

        void V22EnsureBacktestSync()
        {
            try { backtestResult = V22BacktestNow(backtestStrategy, false); } catch (Exception ex) { backtestResult = new BacktestResult(); backtestResult.ok = false; backtestResult.error = ex.Message; }
            backtestLoading = false;
        }

        void StartBacktest(bool force)
        {
            if (backtestLoading) return;
            int seq = ++backtestSeq; backtestLoading = true; backtestResult = null;
            string strat = backtestStrategy;
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                BacktestResult r = V22BacktestNow(strat, force);
                V22Post(delegate
                {
                    if (seq != backtestSeq || closing) return;
                    backtestResult = r; backtestLoading = false; Invalidate();
                });
            });
        }

        // ======================= operations page =======================

        static string V22WindowText(DateTime now)
        {
            if (now.DayOfWeek == DayOfWeek.Saturday || now.DayOfWeek == DayOfWeek.Sunday) return "休市 · 仅供下一交易日预排";
            TimeSpan t = now.TimeOfDay;
            if (t < new TimeSpan(14, 30, 0)) return "14:30 前 · 预演（未到决策窗口）";
            if (t <= new TimeSpan(14, 45, 0)) return "14:30–14:45 · 决策单";
            if (t <= new TimeSpan(14, 50, 0)) return "14:45–14:50 · 重算窗口";
            if (t <= new TimeSpan(15, 0, 0)) return "14:50–15:00 · 最后确认";
            return "15:00 后 · 今日订单失效，仅供下一交易日预排";
        }

        float V22DrawPlan(Graphics g, Palette p, float cx, float cy, float cw, float ch)
        {
            V22EnsureInit();
            if (planConfig == null) planConfig = PlanStore.LoadConfig(portfolio);
            DateTime now = DateTime.Now;
            string win = V22WindowText(now);
            // top strip
            float topH = 104f;
            DrawKit.Card(g, p, cx, cy, cw, topH);
            string title = "今日操作单 · " + now.ToString("yyyy-MM-dd");
            DrawKit.Left(g, title, f18b, p.ink, cx + 18, cy + 8, 250, 30, false);
            string band = planResult != null && planResult.ok ? planResult.band : "中性";
            Color bc = band == "进攻" ? p.rise : (band == "防守" ? p.fall : p.warn);
            Color bgs = band == "进攻" ? p.riseSoft : (band == "防守" ? p.fallSoft : p.warnSoft);
            float bx0 = cx + 18 + DrawKit.Measure(g, title, f18b) + 10;
            DrawPill(g, p, band + "档", bc, bgs, bx0, cy + 13, 22);
            // buttons
            float btnX = cx + cw - 18f;
            DrawBtn(g, p, "规则设置", btnX - 72, cy + 10, 72, 28, "ghost", "plan_rules", ""); btnX -= 78;
            DrawBtn(g, p, "重新计算", btnX - 72, cy + 10, 72, 28, "ghost", "plan_recalc", ""); btnX -= 78;
            DrawBtn(g, p, "复制操作单", btnX - 82, cy + 10, 82, 28, "ghost", "plan_copy", ""); btnX -= 88;
            DrawBtn(g, p, "查看资讯", btnX - 72, cy + 10, 72, 28, "ghost", "quote_goto_news", "");

            string metrics;
            if (planResult != null && planResult.ok)
            {
                metrics = "总资产 ¥" + planResult.totalAssets.ToString("N2", CultureInfo.InvariantCulture) + " · 现金 ¥" + planResult.cash.ToString("N2", CultureInfo.InvariantCulture) + " · 目标权益 ¥" + planResult.targetEquity.ToString("N2", CultureInfo.InvariantCulture) + "（" + (planResult.targetRatio * 100).ToString("F0", CultureInfo.InvariantCulture) + "%） · 可执行 " + planResult.executableCount + " 笔（买 ¥" + planResult.buyTotal.ToString("N2", CultureInfo.InvariantCulture) + " / 卖 ¥" + planResult.sellTotal.ToString("N2", CultureInfo.InvariantCulture) + "） · 冻结 " + planResult.lockedCount + " 笔";
            }
            else
            {
                double cash = planConfig == null ? 0 : planConfig.cash;
                metrics = "总资产 ¥" + (pstate.TotalAmount + cash).ToString("N2", CultureInfo.InvariantCulture) + " · 现金 ¥" + cash.ToString("N2", CultureInfo.InvariantCulture) + " · 正在生成精确订单…";
            }
            DrawKit.Left(g, metrics, f12b, p.ink2, cx + 18, cy + 42, cw - 36, 20, true);
            string breason = planResult != null && planResult.ok ? planResult.bandReason : ("档位依据：" + (snapshot == null ? "无行情快照，默认中性档" : ("总览评分 " + snapshot.scTotal + " 分")));
            DrawKit.Left(g, breason, f11, p.muted, cx + 18, cy + 68, cw - 260, 20, true);
            float wpw = Math.Max(170f, PillWidth(g, win) + 4f);
            DrawPill(g, p, win, now.TimeOfDay <= new TimeSpan(15, 0, 0) && now.DayOfWeek != DayOfWeek.Saturday && now.DayOfWeek != DayOfWeek.Sunday ? p.accent : p.muted, p.soft, cx + cw - 18 - wpw, cy + 44, 22);

            // tabs
            float ty = cy + topH + 10f;
            V22DrawSmallTab(g, p, "今日操作单", cx, ty, 94, 30, planTab == "today", "plan_tab", "today");
            V22DrawSmallTab(g, p, "信号中心", cx + 100, ty, 84, 30, planTab == "signals", "plan_tab", "signals");
            V22DrawSmallTab(g, p, "策略回测", cx + 190, ty, 84, 30, planTab == "backtest", "plan_tab", "backtest");
            DrawKit.Right(g, "不自动下单 · 交易由本人在支付宝确认 · 场外基金 15:00 截止", f11, p.muted, cx + cw - 380, ty, 380, 30, true);
            float by = ty + 42f;

            if (planTab == "signals") return V22DrawSignals(g, p, cx, by, cw);
            if (planTab == "backtest") return V22DrawBacktest(g, p, cx, by, cw);
            if (planResult == null && !planLoading) StartPlanBuild(false);
            return V22DrawPlanToday(g, p, cx, by, cw);
        }

        float V22DrawPlanToday(Graphics g, Palette p, float cx, float by, float cw)
        {
            float gap = 14f;
            float leftW = (float)Math.Floor((cw - gap) * 0.56f);
            float rightW = cw - leftW - gap;
            int orderCount = planResult == null ? 0 : planResult.orders.Count;
            float leftH = Math.Max(430f, 76f + Math.Max(1, orderCount) * 96f + 16f);
            DrawKit.Card(g, p, cx, by, leftW, leftH);
            DrawKit.Left(g, "精确订单", f15b, p.ink, cx + 16, by + 12, 80, 24, false);
            string subhead = planLoading ? "正在重算…" : (planResult == null ? "等待生成" : ("可执行 " + planResult.executableCount + " 笔 · 买 ¥" + planResult.buyTotal.ToString("N2", CultureInfo.InvariantCulture) + " / 卖 ¥" + planResult.sellTotal.ToString("N2", CultureInfo.InvariantCulture) + " · 冻结 " + planResult.lockedCount + " 笔"));
            DrawKit.Right(g, subhead, f11, p.muted, cx + leftW - 260, by + 14, 244, 22, true);
            float ry = by + 56f;
            if (planResult == null && planLoading)
            {
                DrawKit.Center(g, "正在拉取代理K线并计算目标权重/短线信号…", f13, p.muted, cx, by + 150, leftW, 30, false);
            }
            else if (planResult != null && !planResult.ok)
            {
                DrawKit.Center(g, "无法生成：" + planResult.error, f13, p.fall, cx + 16, by + 120, leftW - 32, 40, true);
            }
            else if (planResult == null || planResult.orders.Count == 0)
            {
                DrawKit.Center(g, "今日暂无可执行或待确认订单", f14b, p.ink2, cx, by + 130, leftW, 28, false);
                DrawKit.Center(g, "未触发再平衡带宽（≥" + planConfig.band.ToString("F1", CultureInfo.InvariantCulture) + " 个百分点且差额≥¥" + planConfig.minDiff.ToString("F0", CultureInfo.InvariantCulture) + "）或短线纪律", f11, p.muted, cx + 20, by + 164, leftW - 40, 22, true);
                if (planResult != null && planResult.notices.Count > 0)
                    DrawKit.Center(g, planResult.notices[0], f11, p.muted, cx + 20, by + 194, leftW - 40, 22, true);
            }
            else
            {
                for (int i = 0; i < planResult.orders.Count; i++)
                {
                    PlanOrder o = planResult.orders[i];
                    float y = ry + i * 96f;
                    float rw = leftW - 28f, x0 = cx + 14f;
                    bool locked = o.status == "locked";
                    RectangleF rr = new RectangleF(x0, y, rw, 90f);
                    DrawKit.FillRound(g, rr, 12, locked ? p.warnSoft : (o._checked ? p.accentSoft : p.soft));
                    // direction badge
                    RectangleF badge = new RectangleF(x0 + 12, y + 12, 44, 24);
                    Color bcol = o.side == "buy" ? p.accent : p.fall;
                    DrawKit.FillRound(g, badge, 7, locked ? p.muted : bcol);
                    DrawKit.Center(g, o.side == "buy" ? "买入" : "卖出", f11b, Color.White, badge.X, badge.Y, badge.Width, badge.Height, false);
                    DrawKit.Left(g, o.name, f14b, p.ink, x0 + 64, y + 9, rw - 64 - 156, 22, true);
                    DrawKit.Left(g, o.code + (o.type == "short" ? " · 短线信号" : " · 再平衡") + (locked ? " · 已冻结" : ""), f10, locked ? p.fall : p.muted, x0 + 64, y + 28, rw - 64 - 156, 16, true);
                    DrawKit.Right(g, "¥" + o.amount.ToString("N2", CultureInfo.InvariantCulture), f20b, p.ink, x0 + rw - 166, y + 8, 154, 30, true);
                    string wtxt = "当前 " + o.currentWeight.ToString("F1", CultureInfo.InvariantCulture) + "% → 目标 " + o.targetWeight.ToString("F1", CultureInfo.InvariantCulture) + "%";
                    DrawKit.Left(g, wtxt, f11b, p.accent, x0 + 64, y + 44, rw - 64 - 16, 16, true);
                    float ctrlLeft;
                    float pw = 0;
                    if (locked) { pw = PillWidth(g, "已冻结"); ctrlLeft = x0 + rw - 12 - pw; }
                    else { ctrlLeft = x0 + rw - 12 - 62 - 8 - 66; }
                    float textW = Math.Max(80f, ctrlLeft - 8f - (x0 + 12));
                    DrawKit.Left(g, o.reason, f11, p.ink2, x0 + 12, y + 60, textW, 16, true);
                    string foot = locked ? o.lockReason : o.feeNote;
                    DrawKit.Left(g, foot, f10, locked ? p.fall : p.muted, x0 + 12, y + 75, textW, 14, true);
                    if (locked)
                    {
                        DrawPill(g, p, "已冻结", p.warn, p.warnSoft, ctrlLeft, y + 56, 22);
                    }
                    else
                    {
                        // checkbox 已核对
                        float cbX = ctrlLeft;
                        float cbY = y + 58;
                        RectangleF box = new RectangleF(cbX, cbY + 2, 13, 13);
                        DrawKit.StrokeRound(g, box, 3, o._checked ? p.accent : p.strong, 1.2f);
                        if (o._checked)
                        {
                            DrawKit.FillRound(g, new RectangleF(box.X + 1, box.Y + 1, box.Width - 2, box.Height - 2), 2, p.accent);
                            DrawKit.Center(g, "✓", f11b, Color.White, box.X, box.Y - 1, box.Width, box.Height, false);
                        }
                        DrawKit.Left(g, "已核对", f11, p.ink2, cbX + 18, cbY, 46, 20, false);
                        AddHit(cbX - 2, cbY - 2, 68, 24, "plan_check", o.id);
                        DrawBtn(g, p, "已执行", x0 + rw - 12 - 62, y + 54, 62, 24, "accent", "plan_exec", o.id);
                    }
                }
            }
            return V22DrawPlanRight(g, p, cx + leftW + gap, by, rightW, leftH);
        }

        float V22DrawPlanRight(Graphics g, Palette p, float rx, float by, float rw, float minBottomFromLeft)
        {
            float y = by;
            // rules card
            float rh = 216f;
            DrawKit.Card(g, p, rx, y, rw, rh);
            DrawKit.Left(g, "规则核对", f15b, p.ink, rx + 16, y + 12, 100, 22, false);
            DrawKit.Right(g, "plan.json", f10, p.muted, rx + rw - 90, y + 14, 74, 20, true);
            string[] labs = { "档位 / 目标权益", "再平衡带宽", "最小差额 / 单笔最低", "单日最多笔数", "持有期保护（C类）", "短线策略", "QDII 窗口", "可用现金" };
            string shortTxt = planConfig.enableShortTerm ? "启用 · 破MA20+MACD走弱→卖50%；RSI>75或回撤>5%破MA10→止盈50%" : "未启用（仅再平衡）";
            string[] vals = {
                (planResult != null && planResult.ok ? planResult.band : "中性") + " / " + ((planResult != null && planResult.ok ? planResult.targetRatio : planConfig.neutralRatio) * 100).ToString("F0", CultureInfo.InvariantCulture) + "%",
                "≥ " + planConfig.band.ToString("F1", CultureInfo.InvariantCulture) + " 个百分点",
                "≥ ¥" + planConfig.minDiff.ToString("F0", CultureInfo.InvariantCulture) + " / ≥ ¥" + planConfig.minTrade.ToString("F0", CultureInfo.InvariantCulture),
                planConfig.maxOrders + " 笔",
                "< " + planConfig.feeGuardDays + " 天冻结卖出，避免 1.5% 赎回费",
                shortTxt,
                "016452 仅周五 14:30–15:00 处理",
                "¥" + planConfig.cash.ToString("N2", CultureInfo.InvariantCulture) + "（今日可买入；卖出回款到账前不可用）"
            };
            for (int i = 0; i < labs.Length; i++)
            {
                float ly = y + 40 + i * 21f;
                DrawKit.Left(g, labs[i], f11, p.muted, rx + 16, ly, 132, 19, false);
                DrawKit.Left(g, vals[i], f11b, p.ink2, rx + 150, ly, rw - 164, 19, true);
            }
            y += rh + 12f;

            // target allocation comparison
            double totalAssets = pstate.TotalAmount + (planConfig == null ? 0 : planConfig.cash);
            double ratio = planResult != null && planResult.ok ? planResult.targetRatio : planConfig.neutralRatio;
            int nf = pstate.ActiveFunds.Count;
            float th = 70f + Math.Max(1, nf) * 26f + 8f;
            DrawKit.Card(g, p, rx, y, rw, th);
            DrawKit.Left(g, "目标配置对照", f15b, p.ink, rx + 16, y + 12, 110, 22, false);
            DrawKit.Left(g, "目标金额 = 总资产 × " + (ratio * 100).ToString("F0", CultureInfo.InvariantCulture) + "% × 目标权重", f10, p.muted, rx + 112, y + 14, rw - 126, 20, true);
            DrawKit.Left(g, "基金", f10, p.muted, rx + 16, y + 38, 120, 16, false);
            DrawKit.Right(g, "现→目标", f10, p.muted, rx + rw - 196, y + 38, 76, 16, false);
            DrawKit.Right(g, "目标金额", f10, p.muted, rx + rw - 134, y + 38, 68, 16, false);
            DrawKit.Right(g, "差额", f10, p.muted, rx + rw - 62, y + 38, 48, 16, false);
            if (nf == 0) DrawKit.Left(g, "暂无持仓", f11, p.muted, rx + 16, y + 68, rw - 32, 20, false);
            for (int i = 0; i < nf; i++)
            {
                PortfolioFund f = pstate.ActiveFunds[i];
                FundPosition pos = PortfolioStore.GetPosition(pstate, f.code);
                double cur = pos == null ? 0 : pos.amount;
                double tw = PlanStore.WeightOf(planConfig, f.code);
                double target = Math.Round(totalAssets * ratio * tw / 100.0, 2);
                double cwv = totalAssets > 0 ? cur / totalAssets * 100 : 0;
                double diff = target - cur;
                float ly = y + 58 + i * 26f;
                DrawKit.Left(g, f.code + " " + f.name, f11b, p.ink, rx + 16, ly, rw - 220, 22, true);
                DrawKit.Right(g, cwv.ToString("F1", CultureInfo.InvariantCulture) + "→" + tw.ToString("F1", CultureInfo.InvariantCulture) + "%", f11, p.ink2, rx + rw - 196, ly, 76, 22, false);
                DrawKit.Right(g, "¥" + target.ToString("N2", CultureInfo.InvariantCulture), f11, p.ink2, rx + rw - 134, ly, 68, 22, false);
                DrawKit.Right(g, (diff >= 0 ? "+" : "-") + "¥" + Math.Abs(diff).ToString("N0", CultureInfo.InvariantCulture), f11b, Math.Abs(diff) < 1 ? p.muted : (diff > 0 ? p.rise : p.fall), rx + rw - 62, ly, 50, 22, false);
            }
            y += th + 12f;

            // execution window card
            float wh = 152f;
            DrawKit.Card(g, p, rx, y, rw, wh);
            DrawKit.Left(g, "执行时点与纪律", f15b, p.ink, rx + 16, y + 12, 130, 22, false);
            string[] steps = { "14:30 前：预演，不出决策单", "14:30–14:45：决策单（T 日 15:00 前提交）", "14:45–14:50：重算（纳入午后行情）", "14:50–15:00：最后确认并提交支付宝", "15:00 后：订单失效，仅供下一交易日预排" };
            int curStep = -1;
            DateTime now = DateTime.Now;
            if (now.DayOfWeek != DayOfWeek.Saturday && now.DayOfWeek != DayOfWeek.Sunday)
            {
                TimeSpan t = now.TimeOfDay;
                if (t < new TimeSpan(14, 30, 0)) curStep = 0;
                else if (t <= new TimeSpan(14, 45, 0)) curStep = 1;
                else if (t <= new TimeSpan(14, 50, 0)) curStep = 2;
                else if (t <= new TimeSpan(15, 0, 0)) curStep = 3;
                else curStep = 4;
            }
            for (int i = 0; i < steps.Length; i++)
            {
                DrawKit.Left(g, (i == curStep ? "● " : "○ ") + steps[i], i == curStep ? f11b : f11, i == curStep ? p.accent : p.ink2, rx + 16, y + 40 + i * 19f, rw - 32, 18, true);
            }
            DrawKit.Left(g, "卖出回款到账前不可用于同日买入；QDII T+2 确认；不自动下单。", f10, p.muted, rx + 16, y + wh - 22, rw - 32, 16, true);
            y += wh + 12f;

            // notices
            List<string> notices = planResult != null && planResult.ok ? planResult.notices : new List<string>();
            if (notices.Count > 0)
            {
                int showN = Math.Min(6, notices.Count);
                float nh = 42f + showN * 20f;
                DrawKit.Card(g, p, rx, y, rw, nh);
                DrawKit.Left(g, "提示与约束（" + notices.Count + "）", f13b, p.ink, rx + 16, y + 10, 160, 22, false);
                for (int i = 0; i < showN; i++)
                    DrawKit.Left(g, "· " + notices[i], f10, p.ink2, rx + 16, y + 34 + i * 20f, rw - 32, 18, true);
                y += nh + 12f;
            }
            return Math.Max(y, minBottomFromLeft);
        }

        float V22DrawSignals(Graphics g, Palette p, float cx, float by, float cw)
        {
            int n = scanList == null ? 0 : scanList.Count;
            float h = 78f + Math.Max(1, n) * 56f + 16f;
            DrawKit.Card(g, p, cx, by, cw, h);
            DrawKit.Left(g, "信号中心 · 量化扫描", f15b, p.ink, cx + 16, by + 12, 180, 24, false);
            DrawKit.Left(g, "范围：持仓代理ETF/指数 · 自选 · 穿透前十大持仓股（最多14个）", f11, p.muted, cx + 190, by + 14, cw - 340, 20, true);
            DrawBtn(g, p, "重新扫描", cx + cw - 16 - 78, by + 10, 78, 28, "ghost", "plan_scan", "");
            if (scanLoading)
            {
                DrawKit.Center(g, "正在拉取日线并扫描 MA/MACD/RSI/KDJ/量比…", f13, p.muted, cx, by + 90, cw, 30, false);
                return by + h;
            }
            if (n == 0)
            {
                DrawKit.Center(g, "暂无信号数据：点击「重新扫描」或检查网络/K线接口", f13, p.muted, cx, by + 90, cw, 30, false);
                return by + h;
            }
            for (int i = 0; i < n; i++)
            {
                ScanSignal s = scanList[i];
                float ry = by + 52 + i * 56f;
                RectangleF rr = new RectangleF(cx + 12, ry, cw - 24, 52f);
                bool hov = hoverKey == ("open_security|" + s.market + "|" + s.code + "|" + s.name + "|" + V22KindFromLabel(s.typeLabel) + "|" + s.typeLabel + "|4");
                if (hov) DrawKit.FillRound(g, rr, 10, p.soft);
                Color scCol = s.ok ? (s.score >= 70 ? p.rise : (s.score <= 40 ? p.fall : p.warn)) : p.muted;
                DrawKit.FillRound(g, new RectangleF(cx + 20, ry + 10, 48, 30), 9, s.ok ? (s.score >= 70 ? p.riseSoft : (s.score <= 40 ? p.fallSoft : p.warnSoft)) : p.soft);
                DrawKit.Center(g, s.ok ? s.score.ToString(CultureInfo.InvariantCulture) : "—", f15b, scCol, cx + 20, ry + 10, 48, 30, false);
                DrawKit.Left(g, s.name, f13b, p.ink, cx + 78, ry + 6, 150, 22, true);
                DrawKit.Left(g, s.code + " · " + s.typeLabel + (s.ok ? " · " + s.rating : ""), f10, p.muted, cx + 78, ry + 27, 160, 18, true);
                Color ac = s.action == "止损减仓" || s.action == "止盈减仓" ? p.fall : (s.action == "持有" && s.rating == "偏多" ? p.rise : p.muted);
                Color abg = s.action == "止损减仓" || s.action == "止盈减仓" ? p.fallSoft : (s.action == "持有" && s.rating == "偏多" ? p.riseSoft : p.soft);
                float apw = PillWidth(g, s.action);
                DrawPill(g, p, s.action, ac, abg, cx + 248, ry + 14, 22);
                DrawKit.Right(g, Ok(s.price) ? s.price.ToString("F2", CultureInfo.InvariantCulture) : "—", f13b, p.ink, cx + cw - 140, ry + 8, 88, 22, true);
                DrawKit.Left(g, s.reason, f11, p.ink2, cx + 248 + apw + 10, ry + 13, cx + cw - 140 - (cx + 248 + apw + 10) - 8, 40, true);
                if (s.ok) AddHit(cx + 12, ry, cw - 24, 52, "open_security", s.market + "|" + s.code + "|" + s.name + "|" + V22KindFromLabel(s.typeLabel) + "|" + s.typeLabel + "|4");
            }
            DrawKit.Left(g, "评分为 0–100 规则打分（MA/MACD/RSI/KDJ/量比/布林），动作按短线纪律；不构成投资建议。", f10, p.muted, cx + 16, by + h - 24, cw - 32, 16, true);
            return by + h;
        }

        float V22DrawBacktest(Graphics g, Palette p, float cx, float by, float cw)
        {
            // controls
            float ch0 = 66f;
            DrawKit.Card(g, p, cx, by, cw, ch0);
            DrawKit.Left(g, "策略回测 · 沪深300（sh000300）日线", f14b, p.ink, cx + 16, by + 10, 260, 24, false);
            float bx = cx + 16;
            string[] strats = { "趋势波段", "20日突破", "回踩均线" };
            for (int i = 0; i < strats.Length; i++)
                V22DrawSmallTab(g, p, strats[i], bx + i * 88, by + 36, 84, 24, backtestStrategy == strats[i], "plan_bt", strats[i]);
            DrawBtn(g, p, "重新回测", cx + cw - 16 - 76, by + 18, 76, 28, "ghost", "plan_bt", backtestStrategy);
            float y = by + ch0 + 12f;
            float leftW = 300f;
            float rightW = cw - leftW - 14f;
            float cardH = 320f;
            DrawKit.Card(g, p, cx, y, leftW, cardH);
            DrawKit.Card(g, p, cx + leftW + 14f, y, rightW, cardH);
            DrawKit.Left(g, "回测结果", f15b, p.ink, cx + 16, y + 12, 110, 22, false);
            if (backtestLoading || backtestResult == null)
            {
                DrawKit.Center(g, "正在回测…", f13, p.muted, cx, y + 120, leftW, 30, false);
            }
            else if (!backtestResult.ok)
            {
                DrawKit.Left(g, "回测失败：" + backtestResult.error, f12, p.muted, cx + 16, y + 80, leftW - 32, 40, true);
            }
            else
            {
                BacktestResult r = backtestResult;
                string[,] rows = new string[9, 2];
                rows[0, 0] = "策略总收益"; rows[0, 1] = PctText(r.totalReturn);
                rows[1, 0] = "沪深300 同期"; rows[1, 1] = PctText(r.benchReturn);
                rows[2, 0] = "策略年化"; rows[2, 1] = PctText(r.annReturn);
                rows[3, 0] = "最大回撤（策略）"; rows[3, 1] = PctText(r.maxDrawdown);
                rows[4, 0] = "最大回撤（基准）"; rows[4, 1] = PctText(r.benchMaxDrawdown);
                rows[5, 0] = "夏普（rf 1.5%）"; rows[5, 1] = Num(r.sharpe, "F2");
                rows[6, 0] = "胜率 / 交易次数"; rows[6, 1] = (Ok(r.winRate) ? r.winRate.ToString("F0", CultureInfo.InvariantCulture) + "%" : "—") + " / " + r.trades;
                rows[7, 0] = "样本交易日"; rows[7, 1] = r.days + " 天";
                rows[8, 0] = "费用假设"; rows[8, 1] = "双边各 0.25%";
                for (int i = 0; i < 9; i++)
                {
                    float ry = y + 46 + i * 28f;
                    DrawKit.Left(g, rows[i, 0], f11, p.muted, cx + 16, ry, 140, 22, false);
                    Color vc = i <= 3 && i != 2 ? UpDownColor(p, i == 0 ? r.totalReturn : (i == 1 ? r.benchReturn : (i == 3 ? r.maxDrawdown : 0))) : p.ink;
                    if (i == 3 || i == 4) vc = p.fall;
                    DrawKit.Right(g, rows[i, 1], f12b, vc, cx + leftW - 116, ry, 100, 22, false);
                }
            }
            float rx = cx + leftW + 14f;
            DrawKit.Left(g, "资金曲线（起始=1.0）", f15b, p.ink, rx + 16, y + 12, 190, 22, false);
            RectangleF er = new RectangleF(rx + 16, y + 44, rightW - 32, 228);
            V22DrawEquityChart(g, p, er, backtestResult != null && backtestResult.ok ? backtestResult.equity : null, backtestResult != null && backtestResult.ok ? backtestResult.bench : null);
            DrawKit.Left(g, "规则：日线收盘出信号 → 次日收盘执行（T+1），避免未来函数；双边各 0.25% 费用估算。", f10, p.muted, rx + 16, y + 280, rightW - 32, 16, true);
            DrawKit.Left(g, "历史回测不代表未来，也不保证实盘收益；场外基金还有 15:00 截止、T+1/QDII T+2 确认与赎回费约束。", f11, p.muted, cx + 16, y + cardH + 14, cw - 32, 22, true);
            return y + cardH + 48f;
        }

        // ======================= self test hooks =======================

        internal static void V22SelfTest(Action<string, bool, string> check)
        {
            try
            {
                List<Bar> bars = new List<Bar>();
                DateTime d0 = new DateTime(2026, 8, 1);
                for (int i = 0; i < 90; i++)
                {
                    Bar b = new Bar();
                    b.date = d0.AddDays(i).ToString("yyyy-MM-dd");
                    double baseP = 10.0 + i * 0.06 + Math.Sin(i * 0.35) * 0.25;
                    b.open = baseP - 0.05; b.close = baseP + 0.03; b.high = baseP + 0.18; b.low = baseP - 0.16;
                    b.volume = 100000 + i * 1000;
                    if (i > 0) b.pct = (b.close / bars[i - 1].close - 1) * 100;
                    bars.Add(b);
                }
                TechSnapshot tech = Quant.Analyze(bars, null);
                check("v22 indicators", tech.ok && !double.IsNaN(tech.ma20) && !double.IsNaN(tech.rsi14) && !double.IsNaN(tech.macdHist) && tech.score >= 0 && tech.score <= 100, "score=" + tech.score + " ma20=" + tech.ma20.ToString("F2", CultureInfo.InvariantCulture) + " rsi=" + tech.rsi14.ToString("F1", CultureInfo.InvariantCulture));

                BacktestResult bt = Quant.Backtest(bars, "趋势波段", 0.0025);
                check("v22 backtest", bt.ok && bt.equity.Count == bars.Count && !double.IsNaN(bt.maxDrawdown) && bt.trades >= 0, "ret=" + bt.totalReturn.ToString("F2", CultureInfo.InvariantCulture) + " dd=" + bt.maxDrawdown.ToString("F2", CultureInfo.InvariantCulture) + " trades=" + bt.trades);

                // look-through aggregation with synthetic cache
                Dictionary<string, HoldingsEntry> hc = new Dictionary<string, HoldingsEntry>();
                HoldingsEntry he1 = new HoldingsEntry(); he1.items.Add(new HoldingItem { code = "601899", name = "紫金矿业", weight = 10 }); he1.items.Add(new HoldingItem { code = "600000", name = "浦发银行", weight = 5 });
                HoldingsEntry he2 = new HoldingsEntry(); he2.items.Add(new HoldingItem { code = "601899", name = "紫金矿业", weight = 20 });
                hc["A"] = he1; hc["B"] = he2;
                PortfolioData ld = new PortfolioData(); ld.openingDate = "2026-12-30";
                ld.funds.Add(new PortfolioFund { code = "A", name = "基金A" });
                ld.funds.Add(new PortfolioFund { code = "B", name = "基金B" });
                ld.openings.Add(new OpeningPosition { code = "A", amount = 500, date = "2026-12-30" });
                ld.openings.Add(new OpeningPosition { code = "B", amount = 500, date = "2026-12-30" });
                PortfolioState lst = PortfolioStore.BuildState(ld);
                double overlap;
                List<LookStock> look = LookthroughEngine.Build(lst, hc, out overlap);
                check("v22 lookthrough overlap", look.Count == 2 && look[0].code == "601899" && look[0].fundCount == 2 && Math.Abs(look[0].exposure - 15.0) < 0.01 && Math.Abs(overlap - 15.0) < 0.01, "exposure=" + (look.Count > 0 ? look[0].exposure.ToString("F2") : "none") + " overlap=" + overlap.ToString("F2"));

                // plan engine with temp portfolio (11 funds), synthetic bearish proxy for 025832
                AppConfig cfg = ConfigStore.Load();
                PortfolioData data = PortfolioStore.LoadOrMigrate(cfg);
                PortfolioState st = PortfolioStore.BuildState(data);
                PlanConfig pc = PlanStore.LoadConfig(data);
                check("v22 plan default weights", Math.Abs(pc.band - 3.0) < 0.001 && pc.feeGuardDays == 7 && pc.targets.Count >= 11, "targets=" + pc.targets.Count + " band=" + pc.band);
                Dictionary<string, KlineSeries> series = new Dictionary<string, KlineSeries>();
                KlineSeries down = new KlineSeries(); down.ok = true; down.code = "562720"; down.period = "day";
                for (int i = 0; i < 45; i++)
                {
                    Bar b = new Bar(); b.date = d0.AddDays(i).ToString("yyyy-MM-dd");
                    double px = 1.0 - i * 0.008 + Math.Sin(i * 0.4) * 0.004;
                    b.open = px + 0.002; b.close = px; b.high = px + 0.006; b.low = px - 0.006; b.volume = 100000;
                    down.bars.Add(b);
                }
                series["025832"] = down; series["025833"] = down;
                DateTime asOf = new DateTime(2026, 12, 31, 14, 35, 0);
                PlanResult pr = PlanEngine.Build(pc, st, data, "中性", series, asOf, false);
                PlanOrder sellA = null, sellC = null; bool qdiiNotice = false, hasBuy = false;
                foreach (PlanOrder o in pr.orders)
                {
                    if (o.code == "025832" && o.side == "sell") sellA = o;
                    if (o.code == "025833" && o.side == "sell") sellC = o;
                    if (o.side == "buy") hasBuy = true;
                }
                foreach (string n in pr.notices) if (n.IndexOf("016452") >= 0 && n.IndexOf("QDII") >= 0) qdiiNotice = true;
                check("v22 plan QDII weekly skip", qdiiNotice && pr.ok, "notices=" + pr.notices.Count);
                check("v22 plan A class sell allowed", sellA != null && sellA.status == "ok" && sellA.amount == 398.17m, sellA == null ? "none" : (sellA.status + " amt=" + sellA.amount.ToString("F2", CultureInfo.InvariantCulture) + " type=" + sellA.type));
                check("v22 plan C class fee guard locked", sellC != null && sellC.status == "locked" && sellC.amount == 361.01m, sellC == null ? "none" : (sellC.status + " amt=" + sellC.amount.ToString("F2", CultureInfo.InvariantCulture) + " days=" + sellC.holdingDays.ToString("F1", CultureInfo.InvariantCulture)));
                check("v22 plan cash 0 no buy", !hasBuy && Math.Abs(pr.buyTotal) < 0.001, "buyTotal=" + pr.buyTotal.ToString("F2", CultureInfo.InvariantCulture));
                check("v22 plan decimal amounts", sellA != null && sellC != null && decimal.Round(sellA.amount, 2) == sellA.amount && decimal.Round(sellC.amount, 2) == sellC.amount, "");

                PlanConfig pc2 = PlanStore.LoadConfig(data);
                pc2.cash = 2000; pc2.isDefault = false;
                PlanResult pr2 = PlanEngine.Build(pc2, st, data, "中性", series, asOf, false);
                decimal buySum = 0; int buyCnt = 0;
                foreach (PlanOrder o in pr2.orders) if (o.side == "buy" && o.status == "ok") { buySum += o.amount; buyCnt++; }
                check("v22 plan buys capped by cash", buyCnt > 0 && buySum <= 2000m && Math.Abs(pr2.cash - 2000) < 0.01, "buys=" + buyCnt + " sum=" + buySum.ToString("F2", CultureInfo.InvariantCulture));

                string txt = PlanText.Build(pr);
                check("v22 plan text", txt.IndexOf("免责声明") >= 0 && txt.IndexOf("¥") >= 0 && txt.IndexOf("卖出 025833") >= 0, "len=" + txt.Length);
                string ztSample = "{\"data\":{\"tc\":1,\"pool\":[{\"c\":\"000001\",\"n\":\"测试股\",\"p\":12340,\"zdp\":10.02,\"lbc\":2,\"fund\":100000000,\"fbt\":92500,\"zbc\":1,\"hybk\":\"银行\"}]}}";
                string dtSample = "{\"data\":{\"tc\":1,\"pool\":[{\"c\":\"000002\",\"n\":\"跌停股\",\"p\":900,\"zdp\":-10.0,\"fund\":5000000,\"lbt\":143000,\"hybk\":\"地产\"}]}}";
                string fbSample = "{\"data\":{\"fenbu\":[{\"-11\":3,\"11\":1,\"1\":5,\"0\":2}]}}";
                LimitPoolData lpd = LimitPoolService.Parse("2026-12-30", ztSample, dtSample, fbSample);
                check("v23 limit pool parse", lpd.ok && lpd.up.Count == 1 && lpd.down.Count == 1 && lpd.up[0].price == 12.34 && lpd.up[0].boards == 2 && lpd.up[0].firstTime == "09:25" && lpd.up[0].fund == 1.0 && lpd.dist[0] == 3 && lpd.dist[22] == 1,
                    "up=" + lpd.up.Count + " down=" + lpd.down.Count + " price=" + (lpd.up.Count > 0 ? lpd.up[0].price.ToString("F2", CultureInfo.InvariantCulture) : "-") + " fund=" + (lpd.up.Count > 0 ? lpd.up[0].fund.ToString("F2", CultureInfo.InvariantCulture) : "-"));
                check("v23 US symbol map", MarketQuoteService.NormalizeUsCode("aapl.oq") == "AAPL" && MarketQuoteService.NormalizeUsCode(".NDX") == "NDX" && MarketQuoteService.NormalizeUsCode(".INX") == "SPX" && UsMarketService.NameOf("NDX").IndexOf("纳斯达克") >= 0 && UsMarketService.LabelOf("AAPL") == "美股",
                    "NDX=" + UsMarketService.NameOf("NDX") + " AAPL=" + MarketQuoteService.NormalizeUsCode("aapl.oq"));
                try
                {
                    using (PlanRulesDialog d = new PlanRulesDialog(pc, data, st, null)) { }
                    using (CommandPaletteDialog d = new CommandPaletteDialog(null)) { }
                    using (LimitPoolDialog d = new LimitPoolDialog(lpd, null)) { }
                    check("v22 dialogs init", true, "");
                }
                catch (Exception ex) { check("v22 dialogs init", false, ex.GetType().Name + ": " + ex.Message); }
            }
            catch (Exception ex)
            {
                check("v22 offline checks", false, ex.GetType().Name + ": " + ex.Message);
            }
        }
    }
}
