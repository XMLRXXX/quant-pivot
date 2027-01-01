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
            if (PlanStore.HasPendingClear() && !force) { planResult = null; planLoading = false; return; }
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
            if (!force && PlanStore.HasPendingClear())
            {
                planResult = null;
                Invalidate();
                return;
            }
            if (!force && PlanStore.HasSubmitted(DateTime.Now.ToString("yyyy-MM-dd")))
            {
                if (planResult == null) planResult = PlanStore.LoadResult(DateTime.Now.ToString("yyyy-MM-dd"));
                Invalidate();
                return;
            }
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
                    try { V4AfterPlanBuilt(); } catch { }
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

        static BacktestResult V22BacktestNow(string strategy, string feeMode, bool force)
        {
            try
            {
                KlineSeries hs = KlineService.LoadOrFetch("sh", "000300", "index", "day", 240, force);
                if (hs == null || !hs.ok) { BacktestResult bad = new BacktestResult(); bad.ok = false; bad.error = "沪深300 K线获取失败"; return bad; }
                BacktestFeeModel fm = new BacktestFeeModel();
                fm.mode = feeMode == "fund" ? "fund" : "simple";
                BacktestResult r = Quant.Backtest(hs.bars, strategy, 0.0025, fm);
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
            try { backtestResult = V22BacktestNow(backtestStrategy, backtestFeeMode, false); } catch (Exception ex) { backtestResult = new BacktestResult(); backtestResult.ok = false; backtestResult.error = ex.Message; }
            backtestLoading = false;
        }

        string V22BacktestFeeBrief()
        {
            if (backtestFeeMode == "fund") return "基金申赎：申购 0.15%，赎回 <7天 1.5% / 7–30天 1.0% / 30–180天 0.5% / ≥180天 0";
            return "双边各 0.25%";
        }

        void StartBacktest(bool force)
        {
            if (backtestLoading) return;
            int seq = ++backtestSeq; backtestLoading = true; backtestResult = null;
            string strat = backtestStrategy;
            string fmode = backtestFeeMode;
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                BacktestResult r = V22BacktestNow(strat, fmode, force);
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
            if (t < new TimeSpan(15, 0, 0)) return "14:30–15:00 · 决策窗口（15:00 前可提交）";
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
            // buttons: P0 主操作（橙色）→ P1 次操作 → P2 辅助
            float btnX = cx + cw - 18f;
            DrawBtn(g, p, "重新计算", btnX - 82, cy + 10, 82, 28, "accent", "plan_recalc", ""); btnX -= 88;
            DrawBtn(g, p, "规则设置", btnX - 72, cy + 10, 72, 28, "soft", "plan_rules", ""); btnX -= 78;
            DrawBtn(g, p, "复制操作单", btnX - 82, cy + 10, 82, 28, "ghost", "plan_copy", ""); btnX -= 88;
            DrawBtn(g, p, "查看资讯", btnX - 72, cy + 10, 72, 28, "ghost", "quote_goto_news", ""); btnX -= 78;
            DrawBtn(g, p, "定投计划", btnX - 72, cy + 10, 72, 28, "ghost", "plan_dca", ""); btnX -= 78;
            DrawBtn(g, p, "刷新公告", btnX - 72, cy + 10, 72, 28, "ghost", "plan_ann", "");

            string metrics;
            if (planResult != null && planResult.ok)
            {
                metrics = "总资产 ¥" + planResult.totalAssets.ToString("N2", CultureInfo.InvariantCulture) + " · 现金 ¥" + planResult.cash.ToString("N2", CultureInfo.InvariantCulture) + " · 目标权益 ¥" + planResult.targetEquity.ToString("N2", CultureInfo.InvariantCulture) + "（" + (planResult.targetRatio * 100).ToString("F0", CultureInfo.InvariantCulture) + "%） · 可执行 " + planResult.executableCount + " · 预排 " + planResult.prescheduleCount + " · 冻结 " + planResult.lockedCount + " · 待复核 " + planResult.reviewCount + " · 未通过 " + (planResult.blockedOrders == null ? 0 : planResult.blockedOrders.Count);
            }
            else
            {
                double cash = planConfig == null ? 0 : planConfig.cash;
                metrics = "总资产 ¥" + (pstate.TotalAmount + cash).ToString("N2", CultureInfo.InvariantCulture) + " · 现金 ¥" + cash.ToString("N2", CultureInfo.InvariantCulture) + " · 待生成操作单";
            }
            DrawKit.Left(g, metrics, f12b, p.ink2, cx + 18, cy + 42, cw - 36, 20, true);
            string breason;
            if (planResult != null && planResult.ok)
            {
                breason = planResult.bandReason;
                if (!string.IsNullOrEmpty(planResult.noTradeReason)) breason += " · 结论：" + planResult.noTradeReason;
            }
            else breason = "等待数据审计";
            DrawKit.Left(g, breason, f11, p.muted, cx + 18, cy + 68, cw - 260, 20, true);
            float dataPillX = bx0 + PillWidth(g, band + "档") + 8;
            if (planResult != null && planResult.ok)
            {
                string ds = string.IsNullOrEmpty(planResult.dataStatus) ? "PASS" : planResult.dataStatus;
                Color dc = ds == "FAIL" ? p.fall : (ds == "WARN" ? p.warn : p.live);
                DrawPill(g, p, "数据 " + ds, dc, ds == "FAIL" ? p.fallSoft : (ds == "WARN" ? p.warnSoft : p.liveSoft), dataPillX, cy + 13, 22);
            }
            string winTxt = planResult != null && planResult.ok && !string.IsNullOrEmpty(planResult.windowStatus) ? planResult.windowStatus : win;
            float wpw = Math.Min(cw * 0.46f, Math.Max(170f, PillWidth(g, winTxt) + 4f));
            bool inWin = planResult != null && planResult.ok ? planResult.actionable : (now.TimeOfDay <= new TimeSpan(15, 0, 0) && now.DayOfWeek != DayOfWeek.Saturday && now.DayOfWeek != DayOfWeek.Sunday && now.TimeOfDay >= new TimeSpan(14, 30, 0));
            DrawPill(g, p, winTxt, inWin ? p.accent : p.muted, p.soft, cx + cw - 18 - wpw, cy + 44, 22);

            // tabs
            float ty = cy + topH + 10f;
            V22DrawSmallTab(g, p, "今日操作单", cx, ty, 94, 30, planTab == "today", "plan_tab", "today");
            V22DrawSmallTab(g, p, "信号中心", cx + 100, ty, 84, 30, planTab == "signals", "plan_tab", "signals");
            V22DrawSmallTab(g, p, "策略回测", cx + 190, ty, 84, 30, planTab == "backtest", "plan_tab", "backtest");
            DrawKit.Right(g, "不自动下单 · 15:00 截止", f11, p.muted, cx + cw - 220, ty, 220, 30, true);
            float by = ty + 42f;

            if (planTab == "signals") return V22DrawSignals(g, p, cx, by, cw);
            if (planTab == "backtest") return V22DrawBacktest(g, p, cx, by, cw);
            if (planResult == null && !planLoading && !PlanStore.HasPendingClear()) StartPlanBuild(false);
            return V22DrawPlanToday(g, p, cx, by, cw);
        }

        float V22DrawPlanToday(Graphics g, Palette p, float cx, float by, float cw)
        {
            float gap = 14f;
            float leftW = (float)Math.Floor((cw - gap) * 0.56f);
            float rightW = cw - leftW - gap;
            int orderCount = planResult == null ? 0 : planResult.orders.Count;
            int blockedCount = planResult == null || planResult.blockedOrders == null ? 0 : planResult.blockedOrders.Count;
            float blockedH = blockedCount > 0 ? 34f + blockedCount * 42f : 0f;
            float ordersTotalH = 0f;
            if (planResult != null && planResult.orders != null)
                foreach (PlanOrder oo in planResult.orders)
                {
                    bool sp = oo != null && (oo.status == "locked" || oo.status == "review");
                    bool ex = oo != null && oo.executable && oo.status == "ok";
                    ordersTotalH += sp ? 144f : (ex ? 126f : 104f);
                }
            if (ordersTotalH <= 0) ordersTotalH = 104f;
            float leftH = Math.Max(430f, 76f + ordersTotalH + blockedH + 16f);
            DrawKit.Card(g, p, cx, by, leftW, leftH);
            DrawKit.Left(g, "精确订单 · v3 风控闸门", f15b, p.ink, cx + 16, by + 12, 190, 24, false);
            string subhead = planLoading ? "正在重算…" : (planResult == null ? (PlanStore.HasPendingClear() ? "历史已清空" : "等待生成") : ("可执行 " + planResult.executableCount + " · 预排 " + planResult.prescheduleCount + " · 冻结 " + planResult.lockedCount + " · 待复核 " + planResult.reviewCount));
            DrawKit.Right(g, subhead, f11, p.muted, cx + leftW - 280, by + 14, 264, 22, true);
            float ry = by + 56f;
            if (planResult == null && planLoading)
            {
                DrawKit.Center(g, "正在拉取代理K线并计算目标权重/短线信号…", f13, p.muted, cx, by + 150, leftW, 30, false);
            }
            else if (planResult == null && PlanStore.HasPendingClear())
            {
                DrawKit.Center(g, "历史操作单已清空", f14b, p.ink2, cx, by + 140, leftW, 28, false);
                DrawKit.Center(g, "点击右上角「重新计算」生成操作单", f11, p.muted, cx + 16, by + 174, leftW - 32, 22, true);
                if (planResult != null && planResult.notices != null && planResult.notices.Count > 0)
                    DrawKit.Center(g, planResult.notices[0], f11, p.muted, cx + 20, by + 204, leftW - 40, 22, true);
            }
            else if (planResult != null && !planResult.ok)
            {
                DrawKit.Center(g, "无法生成：" + planResult.error, f13, p.fall, cx + 16, by + 120, leftW - 32, 40, true);
            }
            else if (planResult == null || (planResult.orders.Count == 0 && blockedCount == 0))
            {
                DrawKit.Center(g, "今日暂无可执行或待确认订单", f14b, p.ink2, cx, by + 130, leftW, 28, false);
                DrawKit.Center(g, "未触发再平衡带宽（≥" + planConfig.band.ToString("F1", CultureInfo.InvariantCulture) + " 个百分点且差额≥¥" + planConfig.minDiff.ToString("F0", CultureInfo.InvariantCulture) + "）或类型化买卖信号", f11, p.muted, cx + 20, by + 164, leftW - 40, 22, true);
                if (planResult != null && planResult.noTradeReason.Length > 0)
                    DrawKit.Center(g, "结论：" + planResult.noTradeReason, f11, p.warn, cx + 20, by + 190, leftW - 40, 22, true);
                if (planResult != null && planResult.notices.Count > 0)
                    DrawKit.Center(g, planResult.notices[0], f11, p.muted, cx + 20, by + 216, leftW - 40, 22, true);
            }
            else
            {
                float rw = leftW - 28f, x0 = cx + 14f;
                float y = ry;
                for (int i = 0; i < planResult.orders.Count; i++)
                {
                    PlanOrder o = planResult.orders[i];
                    bool locked = o.status == "locked";
                    bool exec = o.executable && o.status == "ok";
                    bool pre = o.status == "preschedule";
                    bool review = o.status == "review";
                    bool blocked = o.status == "blocked";
                    bool special = locked || review;
                    bool execCard = exec && !special;
                    float cardH = special ? 136f : (execCard ? 120f : 98f);
                    float pitch = special ? 144f : (execCard ? 126f : 104f);
                    Color bg = locked || review ? p.warnSoft : (blocked ? p.fallSoft : (pre ? p.soft : (o._checked ? p.accentSoft : p.soft)));
                    RectangleF rr = new RectangleF(x0, y, rw, cardH);
                    DrawKit.FillRound(g, rr, 12, bg);
                    // direction badge
                    RectangleF badge = new RectangleF(x0 + 12, y + 10, 44, 24);
                    Color bcol = o.side == "buy" ? p.accent : p.fall;
                    if (!exec) bcol = Color.FromArgb(120, bcol);
                    DrawKit.FillRound(g, badge, 7, bcol);
                    DrawKit.Center(g, o.side == "buy" ? "买入" : "卖出", f11b, exec ? Color.White : p.ink2, badge.X, badge.Y, badge.Width, badge.Height, false);
                    DrawKit.Left(g, o.name, f14b, exec ? p.ink : p.ink2, x0 + 64, y + 7, rw - 64 - 156, 22, true);
                    string stTag = locked ? "已冻结" : (blocked ? "未通过" : (review ? "待复核" : (pre ? "预排" : (exec ? "可执行" : o.status))));
                    string strat = o.strategyType == "trend" ? "趋势" : (o.strategyType == "reversal" ? "反转" : (o.strategyType == "value" ? "价值" : (o.strategyType == "core" ? "核心" : "再平衡")));
                    DrawKit.Left(g, o.code + " · " + strat + (o.type == "short" ? " · 短线" : "") + " · " + stTag, f10, blocked ? p.fall : (locked || review ? p.warn : p.muted), x0 + 64, y + 27, rw - 64 - 156, 16, true);
                    DrawKit.Right(g, (exec ? "¥" : "约 ¥") + o.amount.ToString("N2", CultureInfo.InvariantCulture), f18b, exec ? p.ink : p.muted, x0 + rw - 170, y + 6, 158, 28, true);
                    string wtxt = "当前 " + o.currentWeight.ToString("F1", CultureInfo.InvariantCulture) + "% → 目标 " + o.targetWeight.ToString("F1", CultureInfo.InvariantCulture) + "%";
                    if (exec && o.riskAmount > 0) wtxt += " · 风险 ¥" + o.riskAmount.ToString("N2", CultureInfo.InvariantCulture) + " (" + o.riskPct.ToString("F2", CultureInfo.InvariantCulture) + "%)";
                    if (!string.IsNullOrEmpty(o.batchNote)) wtxt += " · " + o.batchNote;
                    DrawKit.Left(g, wtxt, f11b, exec ? p.accent : p.muted, x0 + 64, y + 43, rw - 64 - 16, 16, true);
                    if (special)
                    {
                        // 冻结/复核订单：明确展示原因，不折叠不截断
                        string trigger = (locked ? "触发卖出：" : "待复核订单：") + o.reason;
                        DrawKit.Left(g, trigger, f10, p.muted, x0 + 12, y + 58, rw - 24, 15, true);
                        RectangleF lr = new RectangleF(x0 + 10, y + 73, rw - 20, 57);
                        DrawKit.FillRound(g, lr, 9, p.dark ? UiTheme.A(p.warn, 34) : UiTheme.A(p.warn, 22));
                        DrawKit.FillRound(g, new RectangleF(x0 + 10, y + 73, 3f, 57f), 1.5f, p.warn);
                        if (locked)
                        {
                            string dtxt = double.IsNaN(o.holdingDays) ? "" : "约 " + Math.Round(o.holdingDays).ToString("F0", CultureInfo.InvariantCulture) + " 天";
                            string l1 = "冻结原因：持有" + dtxt + "，未满 " + planConfig.feeGuardDays + " 天持有保护期";
                            double fr = double.IsNaN(o.feeRate) || o.feeRate <= 0 ? 0.015 : o.feeRate;
                            string l2 = "A/C 份额均适用；预计赎回费 " + (fr * 100).ToString("F2", CultureInfo.InvariantCulture) + "%（约 ¥" + o.feeAmount.ToString("N2", CultureInfo.InvariantCulture) + "），冻结期间不列入执行";
                            DrawKit.Left(g, l1, f11b, p.warn, x0 + 21, y + 76, rw - 36, 18, false);
                            DrawKit.Left(g, l2, f10, p.ink2, x0 + 21, y + 96, rw - 36, 18, true);
                        }
                        else
                        {
                            string l1 = "复核原因：" + (string.IsNullOrEmpty(o.lockReason) ? "数据审计要求人工确认" : o.lockReason);
                            DrawKit.Left(g, l1, f11b, p.warn, x0 + 21, y + 76, rw - 36, 18, true);
                            DrawKit.Left(g, "数据未确认前不自动执行；刷新行情并确认后重新计算", f10, p.ink2, x0 + 21, y + 96, rw - 36, 18, true);
                        }
                    }
                    else
                    {
                        float ctrlLeft;
                        float pw = 0;
                        if (exec) { ctrlLeft = x0 + rw - 12 - 62 - 8 - 66; }
                        else { string bt = blocked ? "未通过" : (pre ? "预排 · 14:30 后确认" : o.status); pw = PillWidth(g, bt); ctrlLeft = x0 + rw - 12 - pw; }
                        float textW = Math.Max(80f, ctrlLeft - 8f - (x0 + 12));
                        string mainLine = exec ? o.reason : ((!string.IsNullOrEmpty(o.gate) && o.gate != "ok" ? "[" + o.gate + "] " : "") + (!string.IsNullOrEmpty(o.blockReason) ? o.blockReason : o.reason));
                        DrawKit.Left(g, mainLine, f11, p.ink2, x0 + 12, y + 61, textW, 16, true);
                        string foot = exec ? ("失效：" + o.invalidationRule + " · 止盈：" + o.profitTargetRule + " · 费 ¥" + o.feeAmount.ToString("F2", CultureInfo.InvariantCulture)) : (!string.IsNullOrEmpty(o.feeNote) ? o.feeNote : o.reason);
                        DrawKit.Left(g, foot, f10, blocked ? p.fall : p.muted, x0 + 12, y + 79, textW, 14, true);
                        if (exec)
                        {
                            // checkbox 已核对
                            float cbX = ctrlLeft;
                            float cbY = y + 60;
                            RectangleF box = new RectangleF(cbX, cbY + 2, 13, 13);
                            DrawKit.StrokeRound(g, box, 3, o._checked ? p.accent : p.strong, 1.2f);
                            if (o._checked)
                            {
                                DrawKit.FillRound(g, new RectangleF(box.X + 1, box.Y + 1, box.Width - 2, box.Height - 2), 2, p.accent);
                                DrawKit.Center(g, "✓", f11b, Color.White, box.X, box.Y - 1, box.Width, box.Height, false);
                            }
                            DrawKit.Left(g, "已核对", f11, p.ink2, cbX + 18, cbY, 46, 20, false);
                            AddHit(cbX - 2, cbY - 2, 68, 24, "plan_check", o.id);
                            DrawBtn(g, p, "已执行", x0 + rw - 12 - 62, y + 56, 62, 24, "accent", "plan_exec", o.id);
                            // v3.8：先看讲解 / 只记模拟盘，不改变真实执行状态
                            DrawBtn(g, p, "看讲解", x0 + 12, y + 94, 62, 22, "ghost", "plan_explain", o.id);
                            DrawBtn(g, p, "只记模拟盘", x0 + 80, y + 94, 86, 22, "soft", "plan_sim", o.id);
                            DrawKit.Left(g, "不懂先看讲解；想验证可只记模拟盘", f10, p.muted, x0 + 174, y + 94, rw - 186, 22, true);
                        }
                        else
                        {
                            string bt = blocked ? "未通过" : (pre ? "预排 · 14:30 后确认" : (o.executable ? "可执行" : o.status));
                            Color pc = blocked ? p.fall : p.muted;
                            DrawPill(g, p, bt, pc, blocked ? p.fallSoft : p.soft, ctrlLeft, y + 56, 22);
                        }
                    }
                    y += pitch;
                }
                if (blockedCount > 0)
                {
                    float bBy = ry + ordersTotalH + 4f;
                    DrawKit.Left(g, "未通过买单 · 不执行（" + blockedCount + " 笔）", f12b, p.fall, x0 + 6, bBy, rw - 12, 22, false);
                    for (int bi = 0; bi < blockedCount; bi++)
                    {
                        PlanOrder bo = planResult.blockedOrders[bi];
                        if (bo == null) continue;
                        float rowY = bBy + 28f + bi * 42f;
                        RectangleF brr = new RectangleF(x0 + 4, rowY, rw - 8, 38f);
                        DrawKit.FillRound(g, brr, 9, p.fallSoft);
                        DrawKit.Left(g, "×", f14b, p.fall, x0 + 14, rowY + 7, 18, 22, false);
                        float brRight = 146f;
                        DrawKit.Left(g, bo.code + "  " + bo.name, f12b, p.ink, x0 + 34, rowY + 2, rw - 34 - brRight, 18, true);
                        string br = (!string.IsNullOrEmpty(bo.gate) ? "[" + bo.gate + "] " : "") + (!string.IsNullOrEmpty(bo.blockReason) ? bo.blockReason : bo.reason);
                        DrawKit.Left(g, br, f10, p.ink2, x0 + 34, rowY + 19, rw - 34 - brRight, 16, true);
                        DrawKit.Right(g, bo.amount > 0 ? "预算内 ¥" + bo.amount.ToString("N2", CultureInfo.InvariantCulture) : "预算已满", f11b, p.muted, x0 + rw - 146, rowY + 8, 134, 22, true);
                    }
                }
            }
            return V22DrawPlanRight(g, p, cx + leftW + gap, by, rightW, leftH);
        }

        float V22WrapHeight(Graphics g, string text, Font font, float width)
        {
            if (string.IsNullOrEmpty(text)) return 14f;
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.Alignment = StringAlignment.Near;
                sf.LineAlignment = StringAlignment.Near;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                SizeF sz = g.MeasureString(text, font, new SizeF(Math.Max(40f, width), 4000f), sf);
                return Math.Max(14f, (float)Math.Ceiling(sz.Height) + 2f);
            }
        }

        float V22DrawPlanRight(Graphics g, Palette p, float rx, float by, float rw, float minBottomFromLeft)
        {
            float y = by;
            double reserveCash = planConfig == null ? 0 : Math.Max(0, planConfig.minCashReserve);
            double totalAssetsDisplay = pstate.TotalAmount + (planConfig == null ? 0 : planConfig.cash);
            double targetCashDisplay = planResult != null && planResult.ok ? planResult.targetCash : Math.Max(totalAssetsDisplay * PlanStore.CashRatioForBand(planConfig, "中性"), reserveCash);
            // rules card
            float rh = 374f;
            DrawKit.Card(g, p, rx, y, rw, rh);
            DrawKit.Left(g, "规则核对 · v4 统一现金/仓位口径", f15b, p.ink, rx + 16, y + 12, 220, 22, false);
            bool histHover = hoverKey == "plan_history|";
            DrawKit.Right(g, "修订历史 ›", f11b, histHover ? p.accent : p.ink2, rx + rw - 104, y + 10, 88, 24, false);
            AddHit(rx + rw - 108, y + 8, 96, 28, "plan_history", "");
            string[] labs = { "档位 / 目标权益", "数据审计", "决策窗口", "评分覆盖 / 确认", "现金模式 / 目标现金", "再平衡带宽（卫星 / 核心）", "最小差额 / 单笔最低", "单日最多笔数", "买入预算 / 分批", "单笔 / 日风险上限", "单只上限（核心 / 卫星）", "簇 / 前二 / 风险贡献", "持有期保护", "止损 / 止盈纪律", "冷静期（止损 / 普通）", "QDII 窗口", "可用现金 / 最低保留" };
            string shortTxt = planConfig.enableShortTerm ? "趋势10%硬止损；反转/价值逻辑止损；+1R/+2R分两批止盈（记档，不重复触发）" : "未启用（仅类型化止损与再平衡）";
            string dataTxt = planResult != null && planResult.ok ? (string.IsNullOrEmpty(planResult.dataStatus) ? "PASS" : planResult.dataStatus) + (planResult.dataReasons != null && planResult.dataReasons.Count > 0 ? " · " + planResult.dataReasons[0] : "") : "等待生成";
            string winTxt = planResult != null && planResult.ok && !string.IsNullOrEmpty(planResult.windowStatus) ? planResult.windowStatus : "—";
            string covTxt = planResult != null && planResult.ok ? planResult.scoreCoverage.ToString("F0", CultureInfo.InvariantCulture) + "%" + (string.IsNullOrEmpty(planResult.confirmNote) ? "" : " · " + planResult.confirmNote) : "—";
            string batchModeTxt = planConfig.batchMode == "auto" ? "自动" : (planConfig.batchMode == "once" ? "一次性" : "固定" + planConfig.batchFixedDays + "日");
            string[] vals = {
                (planResult != null && planResult.ok ? planResult.band : "待定") + " / " + ((planResult != null && planResult.ok ? planResult.targetRatio : (1.0 - PlanStore.CashRatioForBand(planConfig, "中性"))) * 100).ToString("F0", CultureInfo.InvariantCulture) + "%",
                dataTxt,
                winTxt,
                covTxt,
                (planConfig.cashMode == "auto" ? "自动（当前持仓占比，只读预览）" : "自定义（手工权重合计100%）") + " · 目标现金 ¥" + targetCashDisplay.ToString("N0", CultureInfo.InvariantCulture) + "（" + ((targetCashDisplay / Math.Max(1.0, totalAssetsDisplay)) * 100).ToString("F0", CultureInfo.InvariantCulture) + "% 总资产）",
                "卫星 ≥ " + planConfig.band.ToString("F1", CultureInfo.InvariantCulture) + " / 核心 ≥ " + planConfig.coreBand.ToString("F1", CultureInfo.InvariantCulture) + " 个百分点",
                "≥ ¥" + planConfig.minDiff.ToString("F0", CultureInfo.InvariantCulture) + " / ≥ ¥" + planConfig.minTrade.ToString("F0", CultureInfo.InvariantCulture),
                planConfig.maxOrders + " 笔（仅压缩买单，不丢卖单；同基金同日最多1笔）",
                "¥" + (planResult != null && planResult.ok ? planResult.buyBudget.ToString("N2", CultureInfo.InvariantCulture) + "（" + batchModeTxt + "分批 · 第 " + planResult.batchDay + "/" + planResult.batchDays + " 个交易日，剩余缺口÷" + planResult.batchRemainDays + " 天，再经回撤/亏损限额折减）" : "—"),
                (planConfig.riskPerTradePct * 100).ToString("F2", CultureInfo.InvariantCulture) + "% / " + (planConfig.maxDailyRiskPct * 100).ToString("F0", CultureInfo.InvariantCulture) + "% · 已用 " + (planResult != null && planResult.ok ? planResult.riskUsedPct.ToString("F2", CultureInfo.InvariantCulture) : "0") + "%",
                planConfig.coreMaxFundPct.ToString("F0", CultureInfo.InvariantCulture) + "% / " + planConfig.satMaxFundPct.ToString("F0", CultureInfo.InvariantCulture) + "% 总资产",
                planConfig.maxClusterPct.ToString("F0", CultureInfo.InvariantCulture) + "% / " + planConfig.top2MaxPct.ToString("F0", CultureInfo.InvariantCulture) + "% / " + planConfig.riskContribMaxPct.ToString("F0", CultureInfo.InvariantCulture) + "%",
                planConfig.feeGuardDays <= 0 ? "已关闭（不冻结，只提示赎回费）" : "< " + planConfig.feeGuardDays + " 天冻结卖出（A/C 均保护，QDII +2 天）",
                shortTxt,
                planConfig.stopCooldownDays + " / " + planConfig.rebalanceCooldownDays + " 个交易日（止损止盈豁免普通冷静期）",
                "QDII 每开放日 15:00 前可申赎（T+2 确认，到账 T+10 内）",
                "¥" + planConfig.cash.ToString("N2", CultureInfo.InvariantCulture) + " · 最低保留 ¥" + reserveCash.ToString("N0", CultureInfo.InvariantCulture) + "（硬底线；卖出回款到账前不可用）"
            };
            for (int i = 0; i < labs.Length; i++)
            {
                float ly = y + 40 + i * 18.5f;
                DrawKit.Left(g, labs[i], f10, p.muted, rx + 16, ly, 136, 18, false);
                DrawKit.Left(g, vals[i], f10, p.ink2, rx + 154, ly, rw - 168, 18, true);
            }
            y += rh + 12f;

            // target allocation comparison（按新口径：目标金额=目标权益×有效权重；自动模式预览）
            double totalAssets = totalAssetsDisplay;
            double ratio = planResult != null && planResult.ok ? planResult.targetRatio : (1.0 - PlanStore.CashRatioForBand(planConfig, "中性"));
            double targetEq = planResult != null && planResult.ok ? planResult.targetEquity : Math.Max(0, totalAssets - targetCashDisplay);
            Dictionary<string, double> effWeightsView = PlanStore.EffectiveWeights(planConfig, pstate);
            double wsum = 0; if (effWeightsView != null) foreach (double ww in effWeightsView.Values) wsum += ww;
            double manualSum = PlanStore.TargetWeightSum(planConfig);
            bool autoMode = planConfig != null && planConfig.cashMode == "auto";
            bool weightBad = !autoMode && Math.Abs(manualSum - 100.0) > 0.05;
            string cfgErr = planResult != null && !planResult.ok ? (planResult.configError ?? "") : "";
            bool cfgBad = weightBad || !string.IsNullOrEmpty(cfgErr);
            int nf = pstate.ActiveFunds.Count;
            float th = 70f + Math.Max(1, nf) * 38f + 8f;
            DrawKit.Card(g, p, rx, y, rw, th);
            DrawKit.Left(g, "目标配置对照", f15b, p.ink, rx + 16, y + 12, 110, 22, false);
            string subT = cfgBad
                ? "配置异常：" + (!string.IsNullOrEmpty(cfgErr) ? cfgErr : ("自定义权重合计 " + manualSum.ToString("0.##", CultureInfo.InvariantCulture) + "%（必须等于 100%）")) 
                : (autoMode
                    ? "自动配置模式：权重=当前持仓金额占比（只读预览） · 目标=目标权益 ¥" + targetEq.ToString("N0", CultureInfo.InvariantCulture) + "×权重 · 合计 " + wsum.ToString("0.##", CultureInfo.InvariantCulture) + "%"
                    : "目标=目标权益 ¥" + targetEq.ToString("N0", CultureInfo.InvariantCulture) + "（总资产−目标现金 ¥" + targetCashDisplay.ToString("N0", CultureInfo.InvariantCulture) + "）×权重 · 手动合计 " + manualSum.ToString("0.##", CultureInfo.InvariantCulture) + "%") + " · 分批 第 " + (planResult != null && planResult.ok ? planResult.batchDay + "/" + planResult.batchDays : "1/1") + " 日";
            DrawKit.Left(g, subT, f10, cfgBad ? p.fall : p.muted, rx + 112, y + 14, rw - 126, 20, true);
            DrawKit.Left(g, "基金 / 对照状态", f10, p.muted, rx + 16, y + 38, rw - 200, 16, true);
            DrawKit.Right(g, "现→目标", f10, p.muted, rx + rw - 196, y + 38, 76, 16, false);
            DrawKit.Right(g, "目标金额", f10, p.muted, rx + rw - 134, y + 38, 68, 16, false);
            DrawKit.Right(g, "差额", f10, p.muted, rx + rw - 62, y + 38, 48, 16, false);
            if (nf == 0) DrawKit.Left(g, "暂无持仓", f11, p.muted, rx + 16, y + 68, rw - 32, 20, false);
            for (int i = 0; i < nf; i++)
            {
                PortfolioFund f = pstate.ActiveFunds[i];
                FundPosition pos = PortfolioStore.GetPosition(pstate, f.code);
                double cur = pos == null ? 0 : pos.amount;
                double tw = 0;
                if (effWeightsView != null && !effWeightsView.TryGetValue(f.code, out tw)) tw = 0;
                if (effWeightsView == null) tw = PlanStore.WeightOf(planConfig, f.code);
                double target = Math.Round(targetEq * tw / 100.0, 2);
                double cwv = totalAssets > 0 ? cur / totalAssets * 100 : 0;
                double twPct = totalAssets > 0 ? target / totalAssets * 100 : 0;
                double diff = target - cur;
                string roleView = PlanStore.ResolveStrategy(planConfig, f);
                double bwv = (roleView == "core" || roleView == "value") ? planConfig.coreBand : planConfig.band;
                float ly = y + 58 + i * 38f;
                bool hasPos = false; string stateTxt = "仅对照（未生成订单）"; Color stateCol = p.muted;
                if (cfgBad)
                {
                    stateTxt = "配置异常：未生成操作单"; stateCol = p.fall;
                }
                else if (planResult != null && planResult.ok)
                {
                    foreach (PlanOrder o in planResult.blockedOrders)
                        if (o != null && o.code == f.code && o.side == "buy") { hasPos = true; stateTxt = "未通过 [" + o.gate + "] " + (string.IsNullOrEmpty(o.blockReason) ? o.reason : o.blockReason); stateCol = p.fall; break; }
                    if (!hasPos)
                        foreach (PlanOrder o in planResult.orders)
                            if (o != null && o.code == f.code)
                            {
                                hasPos = true;
                                string st = o.status == "preschedule" ? "预排" : (o.status == "ok" && o.executable ? (o.side == "buy" ? "可执行加仓" : "可执行减仓") : (o.status == "locked" ? "卖出冻结" : (o.status == "review" ? "卖出待复核" : o.status)));
                                stateTxt = (o.side == "buy" ? "订单：" : "订单：") + st + (o.side == "buy" && o.status != "ok" ? " · " + o.blockReason : "");
                                stateCol = o.status == "ok" ? (o.side == "buy" ? p.accent : p.fall) : p.warn;
                                break;
                            }
                    if (!hasPos && Math.Abs(diff) >= planConfig.minDiff && Math.Abs(cwv - twPct) >= bwv)
                        stateTxt = diff > 0 ? "低于目标 · 未生成可执行买单（见未通过/提示）" : "高于目标 · 未生成可执行卖单";
                }
                DrawKit.Left(g, f.code + " " + f.name, f11b, p.ink, rx + 16, ly, rw - 220, 20, true);
                DrawKit.Right(g, cwv.ToString("F1", CultureInfo.InvariantCulture) + "→" + twPct.ToString("F1", CultureInfo.InvariantCulture) + "%", f11, p.ink2, rx + rw - 196, ly, 76, 20, false);
                DrawKit.Right(g, "¥" + target.ToString("N2", CultureInfo.InvariantCulture), f11, p.ink2, rx + rw - 134, ly, 68, 20, false);
                bool act = hasPos && stateTxt.StartsWith("订单：可执行");
                Color dcol = act ? (diff > 0 ? p.accent : p.fall) : p.muted;
                DrawKit.Right(g, (diff >= 0 ? "+" : "-") + "¥" + Math.Abs(diff).ToString("N0", CultureInfo.InvariantCulture), f11b, dcol, rx + rw - 62, ly, 50, 20, false);
                DrawKit.Left(g, stateTxt, f10, stateCol, rx + 16, ly + 17, rw - 32, 16, true);
            }
            y += th + 12f;

            // 仓位体检 / 策略解释（完整换行展示，不截断）
            List<string> posLines = planResult != null && planResult.ok && planResult.positionLines != null ? planResult.positionLines : new List<string>();
            if (posLines.Count > 0)
            {
                float innerW = Math.Max(120f, rw - 36f);
                float ph = 38f;
                for (int i = 0; i < posLines.Count; i++)
                {
                    ph += V22WrapHeight(g, "· " + posLines[i], f10, innerW) + 3f;
                }
                ph += 8f;
                DrawKit.Card(g, p, rx, y, rw, ph);
                DrawKit.Left(g, "仓位体检 · 当前 → 目标（现金独立仓位）", f15b, p.ink, rx + 16, y + 12, rw - 120, 22, false);
                DrawKit.Right(g, posLines.Count + " 条", f10, p.muted, rx + rw - 90, y + 14, 74, 20, false);
                float py = y + 38f;
                for (int i = 0; i < posLines.Count; i++)
                {
                    float lh = V22WrapHeight(g, "· " + posLines[i], f10, innerW);
                    V4Wrap(g, "· " + posLines[i], f10, i == 0 ? p.accent : p.ink2, rx + 18, py, innerW, lh, StringAlignment.Near);
                    py += lh + 3f;
                }
                y += ph + 12f;
            }
            List<string> strategyLines = planResult != null && planResult.ok && planResult.strategyLines != null ? planResult.strategyLines : new List<string>();
            if (strategyLines.Count > 0)
            {
                float innerW = Math.Max(120f, rw - 36f);
                float sh = 38f;
                for (int i = 0; i < strategyLines.Count; i++)
                    sh += V22WrapHeight(g, "· " + strategyLines[i], f10, innerW) + 3f;
                sh += 8f;
                DrawKit.Card(g, p, rx, y, rw, sh);
                DrawKit.Left(g, "策略解释 · 为什么这样买/卖", f15b, p.ink, rx + 16, y + 12, rw - 120, 22, false);
                DrawKit.Right(g, strategyLines.Count + " 条", f10, p.muted, rx + rw - 90, y + 14, 74, 20, false);
                float sy = y + 38f;
                for (int i = 0; i < strategyLines.Count; i++)
                {
                    float lh = V22WrapHeight(g, "· " + strategyLines[i], f10, innerW);
                    V4Wrap(g, "· " + strategyLines[i], f10, p.ink2, rx + 18, sy, innerW, lh, StringAlignment.Near);
                    sy += lh + 3f;
                }
                y += sh + 12f;
            }

            // execution window card
            float wh = 152f;
            DrawKit.Card(g, p, rx, y, rw, wh);
            DrawKit.Left(g, "执行时点与纪律", f15b, p.ink, rx + 16, y + 12, 130, 22, false);
            string[] steps = { "14:30 前：预演，不出决策单", "14:30–15:00：决策单（15:00 前提交）", "15:00 后：订单失效，仅供下一交易日预排" };
            int curStep = -1;
            DateTime now = DateTime.Now;
            PlanRiskContext calCtx = new PlanRiskContext();
            calCtx.tradingDayHint = true;
            if (QpTradeCalendar.IsTradingDay(now, calCtx))
            {
                TimeSpan t = now.TimeOfDay;
                if (t < new TimeSpan(14, 30, 0)) curStep = 0;
                else if (t < new TimeSpan(15, 0, 0)) curStep = 1;
                else curStep = 2;
            }
            for (int i = 0; i < steps.Length; i++)
            {
                DrawKit.Left(g, (i == curStep ? "● " : "○ ") + steps[i], i == curStep ? f11b : f11, i == curStep ? p.accent : p.ink2, rx + 16, y + 40 + i * 19f, rw - 32, 18, true);
            }
            DrawKit.Left(g, "卖出回款到账前不计入可用现金。", f10, p.muted, rx + 16, y + wh - 22, rw - 32, 16, true);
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
            DrawKit.Left(g, "持仓代理 · 自选 · 穿透前十大（最多14个）", f11, p.muted, cx + 190, by + 14, cw - 340, 20, true);
            DrawBtn(g, p, "重新扫描", cx + cw - 16 - 78, by + 10, 78, 28, "ghost", "plan_scan", "");
            if (scanLoading)
            {
                DrawKit.Center(g, "正在扫描日线…", f13, p.muted, cx, by + 90, cw, 30, false);
                return by + h;
            }
            if (n == 0)
            {
                DrawKit.Center(g, "暂无信号：点击「重新扫描」", f13, p.muted, cx, by + 90, cw, 30, false);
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
                bool isRisk = s.action == "技术转弱" || s.action == "回撤提示" || s.action == "止损减仓" || s.action == "止盈减仓";
                bool isHot = s.action == "过热提示";
                bool isPos = s.action == "趋势偏多" || (s.action == "持有" && s.rating == "偏多");
                Color ac = isRisk ? p.fall : (isHot ? p.warn : p.muted);
                Color abg = isRisk ? p.fallSoft : (isHot ? p.warnSoft : (isPos ? p.riseSoft : p.soft));
                float apw = PillWidth(g, s.action);
                DrawPill(g, p, s.action, ac, abg, cx + 248, ry + 14, 22);
                DrawKit.Right(g, Ok(s.price) ? s.price.ToString("F2", CultureInfo.InvariantCulture) : "—", f13b, p.ink, cx + cw - 140, ry + 8, 88, 22, true);
                DrawKit.Left(g, s.reason, f11, p.ink2, cx + 248 + apw + 10, ry + 13, cx + cw - 140 - (cx + 248 + apw + 10) - 8, 40, true);
                if (s.ok) AddHit(cx + 12, ry, cw - 24, 52, "open_security", s.market + "|" + s.code + "|" + s.name + "|" + V22KindFromLabel(s.typeLabel) + "|" + s.typeLabel + "|4");
            }
            DrawKit.Left(g, "评分 0–100 · 仅技术观察，不构成交易指令。", f10, p.muted, cx + 16, by + h - 24, cw - 32, 16, true);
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
            DrawBtn(g, p, backtestFeeMode == "fund" ? "费用：基金申赎" : "费用：双边固定", cx + cw - 16 - 136, by + 36, 136, 24, "soft", "plan_bt_fee", "");
            DrawBtn(g, p, "重新回测", cx + cw - 16 - 76, by + 18, 76, 28, "ghost", "plan_bt", backtestStrategy);
            float y = by + ch0 + 12f;
            float leftW = 300f;
            float rightW = cw - leftW - 14f;
            float cardH = 372f;
            DrawKit.Card(g, p, cx, y, leftW, cardH);
            DrawKit.Card(g, p, cx + leftW + 14f, y, rightW, cardH);
            DrawKit.Left(g, "回测结果 · 固定参数", f15b, p.ink, cx + 16, y + 12, 190, 22, false);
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
                string[,] rows = new string[11, 2];
                rows[0, 0] = "策略总收益"; rows[0, 1] = PctText(r.totalReturn);
                rows[1, 0] = "沪深300 同期"; rows[1, 1] = PctText(r.benchReturn);
                rows[2, 0] = "策略年化"; rows[2, 1] = PctText(r.annReturn);
                rows[3, 0] = "最大回撤（策略）"; rows[3, 1] = PctText(r.maxDrawdown);
                rows[4, 0] = "最大回撤（基准）"; rows[4, 1] = PctText(r.benchMaxDrawdown);
                rows[5, 0] = "夏普（rf 1.5%）"; rows[5, 1] = Num(r.sharpe, "F2");
                rows[6, 0] = "胜率 / 交易次数"; rows[6, 1] = (Ok(r.winRate) ? r.winRate.ToString("F0", CultureInfo.InvariantCulture) + "%" : "—") + " / " + r.trades;
                rows[7, 0] = "样本内前 70%"; rows[7, 1] = r.hasOos ? PctText(r.isReturn) + " · 回撤 " + PctText(r.isMaxDrawdown) : "—";
                rows[8, 0] = "样本外后 30%"; rows[8, 1] = r.hasOos ? PctText(r.oosReturn) + " · 回撤 " + PctText(r.oosMaxDrawdown) : "—";
                rows[9, 0] = "样本外 vs 基准"; rows[9, 1] = r.hasOos ? PctText(r.oosReturn - r.oosBenchReturn) : "—";
                rows[10, 0] = "交易日 / 累计费用"; rows[10, 1] = r.days + " 天 · " + (double.IsNaN(r.totalFeePct) ? "—" : r.totalFeePct.ToString("F2", CultureInfo.InvariantCulture) + "%");
                for (int i = 0; i < 11; i++)
                {
                    float ry = y + 42 + i * 28f;
                    DrawKit.Left(g, rows[i, 0], f11, p.muted, cx + 16, ry, 150, 22, false);
                    Color vc = p.ink;
                    if (i == 0 || i == 1 || i == 7 || i == 8 || i == 9)
                    {
                        double vv = i == 0 ? r.totalReturn : (i == 1 ? r.benchReturn : (i == 7 ? r.isReturn : (i == 8 ? r.oosReturn : (r.hasOos ? r.oosReturn - r.oosBenchReturn : 0))));
                        vc = UpDownColor(p, vv);
                    }
                    if (i == 3 || i == 4) vc = p.fall;
                    DrawKit.Right(g, rows[i, 1], f11b, vc, cx + leftW - 166, ry, 150, 22, false);
                }
            }
            float rx = cx + leftW + 14f;
            DrawKit.Left(g, "资金曲线（起始=1.0）", f15b, p.ink, rx + 16, y + 12, 190, 22, false);
            RectangleF er = new RectangleF(rx + 16, y + 44, rightW - 32, 246);
            V22DrawEquityChart(g, p, er, backtestResult != null && backtestResult.ok ? backtestResult.equity : null, backtestResult != null && backtestResult.ok ? backtestResult.bench : null);
            DrawKit.Left(g, "固定参数不寻优 · T+1 执行 · 样本 70/30 · " + V22BacktestFeeBrief() + " · 历史回测不代表未来。", f10, p.muted, rx + 16, y + 300, rightW - 32, 36, true);
            return y + cardH + 24f;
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

                // v3.8.1 场内穿透精确映射 + K线校验 + 全量历史口径
                string prm, prc, prl; PortfolioFund p012643 = new PortfolioFund { code = "012643", name = "招商中证红利ETF联接A" };
                bool p012643ok = KlineService.ResolveFundProxy(p012643, out prm, out prc, out prl) && prc == "515080";
                PortfolioFund p004433 = new PortfolioFund { code = "004433", name = "南方有色金属联接C" };
                bool p004433ok = KlineService.ResolveFundProxy(p004433, out prm, out prc, out prl) && prc == "512400";
                string hc0, hl0;
                bool goldStockOk = HoldingRules.TryProxyHint("华夏黄金股ETF联接C", out hc0, out hl0) && hc0 == "159562";
                bool plainRedHint = HoldingRules.TryProxyHint("某红利主题基金", out hc0, out hl0);
                check("v38 fund proxy exact", p012643ok && p004433ok && goldStockOk && !plainRedHint,
                    "012643=" + p012643ok + " 004433=" + p004433ok + " goldStock=" + goldStockOk + " plainRedHint=" + plainRedHint);

                KlineSeries vks = new KlineSeries(); vks.ok = true; vks.source = "selftest";
                vks.bars.Add(new Bar { date = DateTime.Today.AddDays(-2).ToString("yyyy-MM-dd"), open = 1, high = 1.2, low = 0.9, close = 1.1, volume = 100 });
                vks.bars.Add(new Bar { date = DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd"), open = 1.1, high = 1.3, low = 1.0, close = 1.2, volume = 120 });
                KlineService.ValidateSeries(vks);
                KlineSeries badks = new KlineSeries(); badks.ok = true; badks.source = "selftest";
                badks.bars.Add(new Bar { date = DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd"), open = 1, high = 0.8, low = 0.9, close = 1.1, volume = 100 });
                KlineService.ValidateSeries(badks);
                check("v381 kline validate", vks.ok && vks.qualityLevel == "PASS" && !badks.ok && badks.qualityLevel == "FAIL",
                    "good=" + vks.qualityLevel + " bad=" + badks.qualityLevel + " " + badks.error);
                check("v381 kline history counts", KlineService.DefaultCount("day") == 640 && KlineService.DefaultCount("week") == 640 && KlineService.DefaultCount("month") == 640 && KlineService.DefaultCount("m60") == 320 && KlineService.DefaultCount("min") == 320 && KlineService.PeriodLabel("min") == "分时" && KlineService.PeriodLabel("m5") == "5分",
                    "day=" + KlineService.DefaultCount("day") + " m60=" + KlineService.DefaultCount("m60"));

                BacktestResult bt = Quant.Backtest(bars, "趋势波段", 0.0025);
                check("v22 backtest", bt.ok && bt.equity.Count == bars.Count && !double.IsNaN(bt.maxDrawdown) && bt.trades >= 0, "ret=" + bt.totalReturn.ToString("F2", CultureInfo.InvariantCulture) + " dd=" + bt.maxDrawdown.ToString("F2", CultureInfo.InvariantCulture) + " trades=" + bt.trades);
                BacktestFeeModel fundFee = new BacktestFeeModel(); fundFee.mode = "fund";
                BacktestResult btf = Quant.Backtest(bars, "趋势波段", 0.0025, fundFee);
                check("v22 backtest fund fee", btf.ok && btf.feeMode == "fund" && (btf.trades == 0 || btf.totalFeePct > 0) && Math.Abs(btf.buyFeePct + btf.sellFeePct - btf.totalFeePct) < 1e-6, "fee=" + btf.totalFeePct.ToString("F3", CultureInfo.InvariantCulture) + "% trades=" + btf.trades);
                BacktestResult btZero = Quant.Backtest(bars, "趋势波段", 0);
                check("v22 backtest zero fee", btZero.ok && btZero.feeRate == 0 && Math.Abs(btZero.totalFeePct) < 1e-9, "rate=" + btZero.feeRate.ToString(CultureInfo.InvariantCulture));
                QpExchangeFeeResult xBuy = QpExchangeFee.Quote(10000, false, false, 0.025, 5, 0.05, 0.001);
                QpExchangeFeeResult xSell = QpExchangeFee.Quote(10000, true, false, 0.025, 5, 0.05, 0.001);
                QpExchangeFeeResult xEtf = QpExchangeFee.Quote(10000, true, true, 0.025, 5, 0.05, 0.001);
                check("exchange fee stock/etf", Math.Abs(xBuy.total - 5.10) < 0.001 && Math.Abs(xSell.total - 10.10) < 0.001 && Math.Abs(xEtf.total - 5.0) < 0.001 && xEtf.transfer == 0 && xEtf.stamp == 0,
                    "stockBuy=" + xBuy.total.ToString("F2", CultureInfo.InvariantCulture) + " stockSell=" + xSell.total.ToString("F2", CultureInfo.InvariantCulture) + " etfSell=" + xEtf.total.ToString("F2", CultureInfo.InvariantCulture));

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

                // v3.0 plan engine: empty snapshot -> defense FAIL; synthetic portfolio tests gates / budget / 7-day fee guard
                // 自检必须使用内存合成账本，不能读取本机真实持仓/计划配置
                PortfolioData data = new PortfolioData(); data.openingDate = "2026-01-01";
                data.funds.Add(new PortfolioFund { code = "100001", name = "测试核心A" });
                data.openings.Add(new OpeningPosition { code = "100001", amount = 1000, date = "2026-01-01" });
                PortfolioState st = PortfolioStore.BuildState(data);
                PlanConfig pc = new PlanConfig(); pc.isDefault = false;
                pc.targets.Add(new PlanTarget { code = "100001", weight = 100, strategyType = "core" });
                check("v4 plan defaults", Math.Abs(pc.riskPerTradePct - 0.0075) < 1e-9 && Math.Abs(pc.maxDailyRiskPct - 0.02) < 1e-9 && pc.maxFundPct == 40 && pc.coreMaxFundPct == 40 && pc.satMaxFundPct == 20 && pc.top2MaxPct == 60 && pc.riskContribMaxPct == 35 && pc.maxClusterPct == 35 && pc.defenseNoBuy && pc.takeProfitEnabled && pc.feeGuardDays == 0 && Math.Abs(pc.dailyBuyPct - 33.0) < 1e-9 && pc.cashMode == "custom" && Math.Abs(pc.cashRatioAttack - 0.10) < 1e-9 && Math.Abs(pc.cashRatioNeutral - 0.20) < 1e-9 && Math.Abs(pc.cashRatioDefense - 0.35) < 1e-9 && pc.batchMode == "auto" && pc.batchFixedDays == 3 && Math.Abs(pc.band - 3.0) < 1e-9 && Math.Abs(pc.coreBand - 5.0) < 1e-9 && pc.stopCooldownDays == 5 && pc.rebalanceCooldownDays == 2,
                    "risk=" + pc.riskPerTradePct + " fund=" + pc.coreMaxFundPct + "/" + pc.satMaxFundPct + " cluster=" + pc.maxClusterPct + " cash=" + pc.cashRatioAttack + "/" + pc.cashRatioNeutral + "/" + pc.cashRatioDefense + " batch=" + pc.batchMode + "/" + pc.batchFixedDays + " dailyBuyPct=" + pc.dailyBuyPct);
                DateTime asOf = new DateTime(2026, 12, 31, 14, 35, 0);
                Dictionary<string, KlineSeries> noSeries = new Dictionary<string, KlineSeries>();
                PlanRiskContext noSnap = new PlanRiskContext(); noSnap.hasSnapshot = false;
                PlanResult prFail = PlanEngine.Build(pc, st, data, "中性", noSeries, asOf, false, noSnap);
                bool failHasExecBuy = false;
                foreach (PlanOrder o in prFail.orders) if (o.side == "buy" && o.executable) failHasExecBuy = true;
                check("v3 empty snapshot -> defense FAIL", prFail.ok && prFail.band == "防守" && prFail.dataStatus == "FAIL" && prFail.executableCount == 0 && !failHasExecBuy, "band=" + prFail.band + " data=" + prFail.dataStatus + " exec=" + prFail.executableCount + " budget=" + prFail.buyBudget.ToString("F2", CultureInfo.InvariantCulture));

                PortfolioData sd = new PortfolioData(); sd.openingDate = "2026-01-01";
                string[] scodes = { "100001", "100002", "100003", "100004", "100005" };
                string[] snames = { "测试核心A", "测试趋势A", "测试反转A", "测试价值A", "测试新基C" };
                string[] sgroups = { "银行", "科技", "消费", "科技", "消费" };
                for (int i = 0; i < scodes.Length; i++) { PortfolioFund f = new PortfolioFund(); f.code = scodes[i]; f.name = snames[i]; f.group = sgroups[i]; sd.funds.Add(f); }
                sd.openings.Add(new OpeningPosition { code = "100001", amount = 3000, holdingProfit = 300, date = "2026-01-01" });
                sd.openings.Add(new OpeningPosition { code = "100002", amount = 2500, holdingProfit = 250, date = "2026-01-01" });
                sd.openings.Add(new OpeningPosition { code = "100003", amount = 2000, holdingProfit = 200, date = "2026-01-01" });
                sd.openings.Add(new OpeningPosition { code = "100004", amount = 2500, holdingProfit = 250, date = "2026-01-01" });
                sd.openings.Add(new OpeningPosition { code = "100005", amount = 1000, holdingProfit = 0, date = "2026-12-30" });
                PortfolioState sst = PortfolioStore.BuildState(sd);
                PlanConfig scfg = new PlanConfig();
                scfg.cash = 4000; scfg.band = 2; scfg.coreBand = 2; scfg.minDiff = 50; scfg.minTrade = 100; scfg.maxOrders = 6; scfg.maxClusterPct = 80; scfg.isDefault = false;
                scfg.feeGuardDays = 7; // v3.4: 默认 0（不冻结），此处显式开启 7 天硬保护以验证可选项仍生效
                scfg.targets.Add(new PlanTarget { code = "100001", weight = 30, strategyType = "core" });
                scfg.targets.Add(new PlanTarget { code = "100002", weight = 25, strategyType = "trend" });
                scfg.targets.Add(new PlanTarget { code = "100003", weight = 20, strategyType = "reversal" });
                scfg.targets.Add(new PlanTarget { code = "100004", weight = 25, strategyType = "value" });
                scfg.targets.Add(new PlanTarget { code = "100005", weight = 0, strategyType = "core" });
                PlanRiskContext ctxOk = new PlanRiskContext();
                ctxOk.hasSnapshot = true; ctxOk.snapshotTradeDate = "2026-12-31"; ctxOk.snapshotDate = "2026-12-31 14:34:00";
                ctxOk.scTotal = 60; ctxOk.dataComplete = 5; ctxOk.tradingDayHint = true;
                Dictionary<string, KlineSeries> sseries = new Dictionary<string, KlineSeries>();
                foreach (string c in scodes)
                {
                    KlineSeries ks = new KlineSeries(); ks.ok = true; ks.code = c; ks.period = "day";
                    for (int i = 0; i < 70; i++)
                    {
                        double px = 1.0 + i * 0.002 + Math.Sin(i * 0.3) * 0.01;
                        Bar b = new Bar(); b.date = d0.AddDays(i).ToString("yyyy-MM-dd");
                        b.open = px; b.close = px + 0.004; b.high = px + 0.012; b.low = px - 0.010; b.volume = 100000;
                        ks.bars.Add(b);
                    }
                    sseries[c] = ks;
                }
                PlanResult pr3 = PlanEngine.Build(scfg, sst, sd, "中性", sseries, asOf, false, ctxOk);
                int buyCnt = 0; decimal buySum = 0; bool riskAllOk = true; bool newLocked = false;
                foreach (PlanOrder o in pr3.orders)
                {
                    if (o.side == "buy" && o.status == "ok" && o.executable) { buyCnt++; buySum += o.amount; if (o.riskPct > 0.75 + 1e-6 || o.riskAmount > scfg.riskPerTradePct * pr3.totalAssets + 0.02) riskAllOk = false; }
                    if (o.code == "100005" && o.side == "sell" && o.status == "locked") newLocked = true;
                }
                check("v4 cash target + auto batch budget", pr3.ok && pr3.dataStatus == "PASS" && pr3.actionable && buyCnt > 0 && buySum <= 500.01m && Math.Abs(pr3.buyBudget - 500.0) < 0.05 && Math.Abs(pr3.targetCash - 3000.0) < 0.05 && Math.Abs(pr3.targetEquity - 12000.0) < 0.05 && pr3.cashMode == "custom" && pr3.batchMode == "auto" && pr3.batchDays == 2 && pr3.batchDay == 1 && pr3.batchRemainDays == 2,
                    "execBuy=" + buyCnt + " sum=" + buySum.ToString("F2", CultureInfo.InvariantCulture) + " budget=" + pr3.buyBudget.ToString("F2", CultureInfo.InvariantCulture) + " targetCash=" + pr3.targetCash.ToString("F2", CultureInfo.InvariantCulture) + " te=" + pr3.targetEquity.ToString("F2", CultureInfo.InvariantCulture) + " batch=" + pr3.batchDay + "/" + pr3.batchDays + " data=" + pr3.dataStatus + " action=" + pr3.action);
                check("v4 per-trade risk <= 0.75%", riskAllOk, "limit=" + (scfg.riskPerTradePct * pr3.totalAssets).ToString("F2", CultureInfo.InvariantCulture));
                check("v36 buy sum <= buyBudget", buySum <= (decimal)pr3.buyBudget + 0.01m, "buySum=" + buySum.ToString("F2", CultureInfo.InvariantCulture) + " budget=" + pr3.buyBudget.ToString("F2", CultureInfo.InvariantCulture));
                // v3.7: 目标权重合计必须 100%，异常时阻止生成买单
                PlanConfig badCfg = Api.Deserialize<PlanConfig>(Api.Serialize(scfg));
                badCfg.targets[0].weight = 60;
                PlanResult prBadCfg = PlanEngine.Build(badCfg, sst, sd, "中性", sseries, asOf, false, ctxOk);
                check("v37 target sum 130% -> CONFIG block", !prBadCfg.ok && !string.IsNullOrEmpty(prBadCfg.configError) && prBadCfg.configError.IndexOf("130") >= 0, "ok=" + prBadCfg.ok + " err=" + prBadCfg.configError);
                PlanConfig resCfg = Api.Deserialize<PlanConfig>(Api.Serialize(scfg));
                resCfg.minCashReserve = 5000;
                PlanResult prRes = PlanEngine.Build(resCfg, sst, sd, "中性", sseries, asOf, false, ctxOk);
                check("v4 minCashReserve hard floor > cash allowed", prRes.ok && Math.Abs(prRes.targetCash - 5000.0) < 0.05 && Math.Abs(prRes.targetEquity - 10000.0) < 0.05 && Math.Abs(prRes.minCashReserve - 5000) < 0.01,
                    "ok=" + prRes.ok + " cash=" + prRes.targetCash.ToString("F2", CultureInfo.InvariantCulture) + " te=" + prRes.targetEquity.ToString("F2", CultureInfo.InvariantCulture) + " err=" + prRes.error);
                // v3.7: 反转 ATR 止损公式应为 成本×(1-stop)，示例 现价110 浮盈10% 成本100 止损10% => 90（跌破90才触发，亏损超10%）
                double rsp = QpStopMatrix.ReversalStopPrice(110, 10, 10);
                check("v37 reversal ATR stop price", Math.Abs(rsp - 90.0) < 1e-9, "stop=" + rsp.ToString("F4", CultureInfo.InvariantCulture));
                double rspLoss = QpStopMatrix.ReversalStopPrice(85, -15, 10);
                check("v37 reversal ATR stop triggers on loss > stopDist", Math.Abs(rspLoss - 90.0) < 1e-9 && 85 < rspLoss, "stop=" + rspLoss.ToString("F4", CultureInfo.InvariantCulture));
                // v3.7: +1R/+2R 分批止盈记档，不重复触发
                PlanConfig tpCfg = new PlanConfig(); tpCfg.takeProfitEnabled = true;
                List<Bar> trendBars = sseries["100002"].bars;
                QpStopDecision tp1 = QpStopMatrix.Evaluate("trend", trendBars, 15, 5, tpCfg, 0);
                QpStopDecision tp1Dup = QpStopMatrix.Evaluate("trend", trendBars, 15, 5, tpCfg, 1);
                QpStopDecision tp2 = QpStopMatrix.Evaluate("trend", trendBars, 25, 5, tpCfg, 1);
                QpStopDecision tp2Dup = QpStopMatrix.Evaluate("trend", trendBars, 25, 5, tpCfg, 3);
                check("v37 take-profit tier state", tp1.action == "sell" && tp1.kind == "takeProfit" && tp1.tier == 1 && Math.Abs(tp1.sellRatio - 1.0 / 3.0) < 1e-9
                    && !(tp1Dup.action == "sell" && tp1Dup.kind == "takeProfit")
                    && tp2.action == "sell" && tp2.kind == "takeProfit" && tp2.tier == 2 && Math.Abs(tp2.sellRatio - 0.5) < 1e-9
                    && !(tp2Dup.action == "sell" && tp2Dup.kind == "takeProfit"),
                    "tp1=" + tp1.action + "/" + tp1.kind + "/" + tp1.tier + " dup=" + tp1Dup.action + " tp2=" + tp2.action + "/" + tp2.tier + " skip=" + tp2Dup.action);
                // v3.7: 买入预算风控折减（回撤 5% 减半，10% 归零；日亏损限额归零）
                DateTime asOf2030 = new DateTime(2030, 1, 3, 14, 35, 0);
                double bbBatch = QpRiskGate.BuildBuyBudget(1000, 0, 1000, new PlanConfig(), double.NaN, double.NaN, double.NaN, double.NaN, asOf2030);
                double bb5 = QpRiskGate.BuildBuyBudget(1000, 0, 1000, scfg, 5, double.NaN, double.NaN, double.NaN, asOf2030);
                double bb10 = QpRiskGate.BuildBuyBudget(1000, 0, 1000, scfg, 10, double.NaN, double.NaN, double.NaN, asOf2030);
                double bbDaily = QpRiskGate.BuildBuyBudget(1000, 0, 1000, scfg, double.NaN, -2.1, double.NaN, double.NaN, asOf2030);
                PlanConfig fullCfg = new PlanConfig(); fullCfg.batchMode = "once";
                double bbFull = QpRiskGate.BuildBuyBudget(1000, 0, 1000, fullCfg, double.NaN, double.NaN, double.NaN, double.NaN, asOf2030);
                PlanConfig fixedCfg = new PlanConfig(); fixedCfg.batchMode = "fixed"; fixedCfg.batchFixedDays = 4;
                double bbFixed = QpRiskGate.BuildBuyBudget(1000, 0, 1000, fixedCfg, double.NaN, double.NaN, double.NaN, double.NaN, asOf2030);
                check("v4 auto batch 3d / once / fixed", Math.Abs(bbBatch - 333.33) < 0.05 && Math.Abs(bbFull - 1000.0) < 0.05 && Math.Abs(bbFixed - 250.0) < 0.05,
                    "auto=" + bbBatch + " once=" + bbFull + " fixed4=" + bbFixed);
                check("v37 buy budget risk halving/block", Math.Abs(bb5 - 166.67) < 0.05 && bb10 == 0 && bbDaily == 0, "dd5=" + bb5 + " dd10=" + bb10 + " daily=" + bbDaily);
                // v4 自动分批档位：≤3% 1天、3–10% 2天、>10% 3天
                check("v4 batch auto gap thresholds", QpBatchPlan.ChooseAutoDays(100, 10000) == 1 && QpBatchPlan.ChooseAutoDays(300, 10000) == 1 && QpBatchPlan.ChooseAutoDays(301, 10000) == 2 && QpBatchPlan.ChooseAutoDays(1000, 10000) == 2 && QpBatchPlan.ChooseAutoDays(1001, 10000) == 3,
                    "1%=" + QpBatchPlan.ChooseAutoDays(100, 10000) + " 3%=" + QpBatchPlan.ChooseAutoDays(300, 10000) + " 3.01%=" + QpBatchPlan.ChooseAutoDays(301, 10000) + " 10%=" + QpBatchPlan.ChooseAutoDays(1000, 10000) + " 10.01%=" + QpBatchPlan.ChooseAutoDays(1001, 10000));
                // v1.4/v4 跨日分批：固定3日，起始 2026-12-30，次日应为第 2/3 日、剩 2 天
                PlanConfig batchCfg = new PlanConfig(); batchCfg.batchMode = "fixed"; batchCfg.batchFixedDays = 3; batchCfg.batchPlannedDays = 3; batchCfg.batchStartDate = "2026-12-30";
                QpBatchInfo batchInfo = QpBatchPlan.Resolve(batchCfg, new DateTime(2026, 12, 31, 10, 0, 0));
                check("v4 cross-day batch day2", batchInfo.day == 2 && batchInfo.days == 3 && batchInfo.remainDays == 2 && batchInfo.startDate == "2026-12-30", "day=" + batchInfo.day + "/" + batchInfo.days + " remain=" + batchInfo.remainDays + " start=" + batchInfo.startDate);
                // v4 配置迁移：旧权益比例换算为目标现金比例（旧默认 1.0/0.85/0.70 → 0/15/30%）
                PlanConfig mig = new PlanConfig(); mig.configVersion = 0; mig.attackRatio = 1.0; mig.neutralRatio = 0.85; mig.defenseRatio = 0.70;
                PlanStore.NormalizeConfig(mig);
                check("v4 config migration equity->cash ratio", mig.configVersion == 4 && Math.Abs(mig.cashRatioAttack - 0.0) < 1e-9 && Math.Abs(mig.cashRatioNeutral - 0.15) < 1e-9 && Math.Abs(mig.cashRatioDefense - 0.30) < 1e-9 && Math.Abs(mig.attackRatio - 1.0) < 1e-9 && Math.Abs(mig.neutralRatio - 0.85) < 1e-9 && Math.Abs(mig.defenseRatio - 0.70) < 1e-9 && QpBatchPlan.FixedDaysFromPct(33) == 3 && QpBatchPlan.FixedDaysFromPct(100) == 1,
                    "c=" + mig.cashRatioAttack + "/" + mig.cashRatioNeutral + "/" + mig.cashRatioDefense + " legacy=" + mig.attackRatio + "/" + mig.neutralRatio + "/" + mig.defenseRatio);
                // v4 自动现金模式：有效权重=当前持仓金额占比，不覆盖手工权重，不要求手工合计 100%
                PlanConfig autoCfg = new PlanConfig(); autoCfg.cashMode = "auto"; autoCfg.cash = 1000; autoCfg.band = 0.5; autoCfg.coreBand = 0.5; autoCfg.minDiff = 1; autoCfg.minTrade = 1; autoCfg.maxOrders = 10; autoCfg.stableBand = "中性"; autoCfg.isDefault = false;
                autoCfg.targets.Add(new PlanTarget { code = "100001", weight = 50, strategyType = "core" });
                autoCfg.targets.Add(new PlanTarget { code = "100002", weight = 20, strategyType = "trend" });
                autoCfg.targets.Add(new PlanTarget { code = "100003", weight = 0, strategyType = "reversal" });
                autoCfg.targets.Add(new PlanTarget { code = "100004", weight = 0, strategyType = "value" });
                autoCfg.targets.Add(new PlanTarget { code = "100005", weight = 0, strategyType = "core" });
                PlanResult autoPr = PlanEngine.Build(autoCfg, sst, sd, "中性", sseries, asOf, false, ctxOk);
                Dictionary<string, double> autoEff = PlanStore.EffectiveWeights(autoCfg, sst);
                double autoEffSum = 0; foreach (double aw in autoEff.Values) autoEffSum += aw;
                check("v4 auto cash mode weights", autoPr.ok && autoPr.cashMode == "auto" && string.IsNullOrEmpty(PlanStore.ValidateConfig(autoCfg, sst)) && Math.Abs(PlanStore.WeightOf(autoCfg, "100001") - 50) < 1e-9 && autoEff.ContainsKey("100001") && Math.Abs(autoEff["100001"] - 3000.0 / 11000.0 * 100.0) < 0.01 && autoEff.ContainsKey("100005") && Math.Abs(autoEff["100005"] - 1000.0 / 11000.0 * 100.0) < 0.01 && Math.Abs(autoEffSum - 100.0) < 0.01,
                    "ok=" + autoPr.ok + " err=" + autoPr.error + " w100001=" + (autoEff.ContainsKey("100001") ? autoEff["100001"].ToString("F2", CultureInfo.InvariantCulture) : "-") + " manual=" + PlanStore.WeightOf(autoCfg, "100001") + " sum=" + autoEffSum.ToString("F2", CultureInfo.InvariantCulture));
                // v4 覆盖度闸门 + 两日确认
                PlanConfig confCfg = new PlanConfig(); confCfg.stableBand = "中性";
                PlanRiskContext c80 = new PlanRiskContext(); c80.hasSnapshot = true; c80.scTotal = 80; c80.dataComplete = 5; c80.scoreCoverage = 80;
                string confNote1, confNote2;
                DateTime dayA = new DateTime(2027, 1, 4, 10, 0, 0), dayB = new DateTime(2027, 1, 5, 10, 0, 0);
                string confB1 = PlanEngine.ResolveConfirmedBand(confCfg, "进攻", c80, dayA, out confNote1);
                string confB2 = PlanEngine.ResolveConfirmedBand(confCfg, "进攻", c80, dayB, out confNote2);
                PlanConfig covCfg = new PlanConfig(); covCfg.stableBand = "中性";
                PlanRiskContext c50 = new PlanRiskContext(); c50.hasSnapshot = true; c50.scTotal = 80; c50.dataComplete = 5; c50.scoreCoverage = 50;
                string covNote; string covBand = PlanEngine.ResolveConfirmedBand(covCfg, "进攻", c50, dayA, out covNote);
                PlanConfig covCfg2 = new PlanConfig();
                PlanRiskContext c30 = new PlanRiskContext(); c30.hasSnapshot = true; c30.scTotal = 80; c30.dataComplete = 5; c30.scoreCoverage = 30;
                string covNote2; string covBand2 = PlanEngine.ResolveConfirmedBand(covCfg2, "中性", c30, dayA, out covNote2);
                check("v4 coverage gate + 2-day band confirm", confB1 == "中性" && confB2 == "进攻" && confNote2.IndexOf("两日确认") >= 0 && covBand == "中性" && covNote.IndexOf("不得进攻") >= 0 && covBand2 == "防守" && Math.Abs(PlanEngine.ScoreCoverageOf(ctxOk) - 100.0) < 1e-9,
                    "b1=" + confB1 + " b2=" + confB2 + " cov50=" + covBand + " cov30=" + covBand2 + " note=" + confNote2);
                // v4 硬闸门不得被两日确认绕过：覆盖不足/趋势总闸对高位稳定档立即压降
                PlanConfig hardCfg = new PlanConfig(); hardCfg.stableBand = "进攻";
                PlanRiskContext cLow = new PlanRiskContext(); cLow.hasSnapshot = true; cLow.scTotal = 82; cLow.dataComplete = 5; cLow.scoreCoverage = 50;
                string hardNote1; string hardBand1 = PlanEngine.ResolveConfirmedBand(hardCfg, "进攻", cLow, dayA, out hardNote1);
                PlanConfig hardCfg2 = new PlanConfig(); hardCfg2.stableBand = "进攻";
                PlanRiskContext cTrend = new PlanRiskContext(); cTrend.hasSnapshot = true; cTrend.scTotal = 78; cTrend.dataComplete = 5; cTrend.scoreCoverage = 80;
                string hardNote2; string hardBand2 = PlanEngine.ResolveConfirmedBand(hardCfg2, "中性", cTrend, dayA, out hardNote2);
                PlanConfig hardCfg3 = new PlanConfig(); hardCfg3.stableBand = "中性";
                PlanRiskContext cVeryLow = new PlanRiskContext(); cVeryLow.hasSnapshot = true; cVeryLow.scTotal = 68; cVeryLow.dataComplete = 5; cVeryLow.scoreCoverage = 30;
                string hardNote3; string hardBand3 = PlanEngine.ResolveConfirmedBand(hardCfg3, "中性", cVeryLow, dayA, out hardNote3);
                check("v4 hard gates override stable/pending", hardBand1 == "中性" && hardCfg.stableBand == "中性" && hardNote1.IndexOf("覆盖") >= 0 && hardBand2 == "中性" && hardCfg2.stableBand == "中性" && hardNote2.IndexOf("趋势总闸") >= 0 && hardBand3 == "防守" && hardCfg3.stableBand == "防守",
                    "cov50=" + hardBand1 + "/" + hardCfg.stableBand + " trend=" + hardBand2 + "/" + hardCfg2.stableBand + " cov30=" + hardBand3 + "/" + hardCfg3.stableBand);
                // v4 计划卖单备注可区分止盈/止损与普通再平衡，供冷静期识别
                PortfolioData cd = new PortfolioData();
                cd.trades.Add(new TradeRecord { code = "100001", type = "sell", date = dayA.ToString("yyyy-MM-dd"), amount = 100, status = "confirmed", note = "计划卖出·止盈" });
                bool wasStop1; int ago1 = PlanEngine.LastSellTradingDaysAgo(cd, "100001", dayB, out wasStop1);
                PortfolioData cd2 = new PortfolioData();
                cd2.trades.Add(new TradeRecord { code = "100001", type = "sell", date = dayA.ToString("yyyy-MM-dd"), amount = 100, status = "confirmed", note = "计划再平衡卖出" });
                bool wasStop2; int ago2 = PlanEngine.LastSellTradingDaysAgo(cd2, "100001", dayB, out wasStop2);
                check("v4 sell note stop classification", wasStop1 && ago1 == 1 && !wasStop2 && ago2 == 1, "stop=" + wasStop1 + "/" + ago1 + " reb=" + wasStop2 + "/" + ago2);
                // v4 冷静期 / 核心卫星单只上限 / R:R 闸门
                PlanConfig gateCfg = new PlanConfig(); gateCfg.coreMaxFundPct = 40; gateCfg.satMaxFundPct = 20; gateCfg.maxClusterPct = 100; gateCfg.top2MaxPct = 100; gateCfg.riskContribMaxPct = 100; gateCfg.stopCooldownDays = 5; gateCfg.rebalanceCooldownDays = 2; gateCfg.riskPerTradePct = 0.0075; gateCfg.maxDailyRiskPct = 0.02;
                QpBuyContext bc = new QpBuyContext();
                bc.auditAllowBuy = true; bc.defense = false; bc.role = "trend"; bc.rrRequired = false; bc.entryOk = true; bc.cfg = gateCfg;
                bc.totalAssets = 15000; bc.cur = 0; bc.curProfit = 0; bc.cashLeft = 5000; bc.equityGapLeft = 5000; bc.buyBudget = 5000; bc.buyBudgetLeft = 5000; bc.targetAmount = 1000; bc.minTrade = 100;
                bc.stopDistPct = 10; bc.buyFeeRate = 0; bc.redemptionFeeRate = 0; bc.gapBuffer = 0; bc.top2Exposure = 0; bc.groupExposure = 0; bc.existingRisk = 0; bc.riskUsed = 0; bc.daysSinceLastSell = -1;
                bc.lastSellWasStop = true; bc.tradingDaysSinceLastSell = 3;
                QpBuyEvaluation evStopCd = QpRiskGate.EvaluateBuy(bc);
                bc.tradingDaysSinceLastSell = 5;
                QpBuyEvaluation evStopOk = QpRiskGate.EvaluateBuy(bc);
                bc.lastSellWasStop = false; bc.tradingDaysSinceLastSell = 1;
                QpBuyEvaluation evRebCd = QpRiskGate.EvaluateBuy(bc);
                bc.tradingDaysSinceLastSell = 2;
                QpBuyEvaluation evRebOk = QpRiskGate.EvaluateBuy(bc);
                check("v4 sell cooldown gates", evStopCd.gate == "COOLDOWN" && evStopOk.pass && evRebCd.gate == "COOLDOWN" && evRebOk.pass,
                    "stop3=" + evStopCd.gate + " stop5=" + evStopOk.gate + "/" + evStopOk.pass + " reb1=" + evRebCd.gate + " reb2=" + evRebOk.gate + "/" + evRebOk.pass);
                QpBuyContext capC = new QpBuyContext(); capC.auditAllowBuy = true; capC.entryOk = true; capC.cfg = gateCfg; capC.rrRequired = false; capC.role = "core";
                capC.totalAssets = 15000; capC.cur = 6000; capC.cashLeft = 5000; capC.equityGapLeft = 5000; capC.buyBudget = 5000; capC.buyBudgetLeft = 5000; capC.targetAmount = 7000; capC.minTrade = 100; capC.stopDistPct = 10; capC.buyFeeRate = 0; capC.redemptionFeeRate = 0; capC.gapBuffer = 0; capC.top2Exposure = 0; capC.groupExposure = 0; capC.existingRisk = 0; capC.daysSinceLastSell = -1; capC.tradingDaysSinceLastSell = -1;
                QpBuyEvaluation evCoreCap = QpRiskGate.EvaluateBuy(capC);
                capC.role = "trend"; capC.cur = 3000; capC.targetAmount = 4000;
                QpBuyEvaluation evSatCap = QpRiskGate.EvaluateBuy(capC);
                capC.role = "trend"; capC.cur = 0; capC.targetAmount = 1000; capC.rrRequired = true; capC.rr = 1.5;
                QpBuyEvaluation evRRBad = QpRiskGate.EvaluateBuy(capC);
                capC.rr = 2.0;
                QpBuyEvaluation evRROk = QpRiskGate.EvaluateBuy(capC);
                QpBuyContext capC2 = new QpBuyContext(); capC2.auditAllowBuy = true; capC2.entryOk = true; capC2.rrRequired = false; capC2.role = "core";
                PlanConfig clusterCfg = new PlanConfig(); clusterCfg.coreMaxFundPct = 60; clusterCfg.maxClusterPct = 35; clusterCfg.top2MaxPct = 80; clusterCfg.riskContribMaxPct = 100;
                capC2.cfg = clusterCfg; capC2.totalAssets = 15000; capC2.cur = 0; capC2.cashLeft = 5000; capC2.equityGapLeft = 5000; capC2.buyBudget = 5000; capC2.buyBudgetLeft = 5000; capC2.targetAmount = 1000; capC2.minTrade = 100; capC2.stopDistPct = 10; capC2.buyFeeRate = 0; capC2.redemptionFeeRate = 0; capC2.gapBuffer = 0; capC2.top2Exposure = 0; capC2.groupExposure = 5250; capC2.existingRisk = 0; capC2.daysSinceLastSell = -1; capC2.tradingDaysSinceLastSell = -1;
                QpBuyEvaluation evClusterCap = QpRiskGate.EvaluateBuy(capC2);
                check("v4 caps + R:R gates", evCoreCap.gate == "CAP" && evSatCap.gate == "CAP" && evClusterCap.gate == "CAP" && evRRBad.gate == "RR" && evRROk.pass,
                    "core=" + evCoreCap.gate + " sat=" + evSatCap.gate + " cluster=" + evClusterCap.gate + "/" + evClusterCap.message + " rr15=" + evRRBad.gate + " rr20=" + evRROk.gate + "/" + evRROk.pass);
                // v1.4 公告解析：限购金额、暂停、恢复、巨额赎回
                double limAmt = QpFundAnnouncements.ParseLimitAmount("限制申购、定期定额申购及转换转入金额（单位：万元） 100");
                PortfolioFund annF = new PortfolioFund { code = "000001", name = "测试A", fundType = "equity", shareClass = "A" };
                QpAnnouncementResult annR = new QpAnnouncementResult(); annR.ok = true; annR.purchase = "limit"; annR.giant = true; annR.giantDate = "2026-12-30"; annR.limitAmount = limAmt; annR.date = "2026-12-18"; annR.title = "限制申购公告";
                QpFundAnnouncements.Apply(annF, annR, new DateTime(2026, 12, 31));
                check("v14 announcement limit/giant", Math.Abs(limAmt - 1000000) < 0.01 && annF.maxDailyBuy == 1000000 && !annF.purchasePaused && annF.giantRedemptionDate == "2026-12-30" && annF.annNote.IndexOf("巨额赎回") >= 0,
                    "amt=" + limAmt + " max=" + annF.maxDailyBuy + " note=" + annF.annNote);
                check("v14 announcement pause/resume classify", QpFundAnnouncements.ClassifyPurchase("关于暂停申购、赎回、转换及定期定额投资业务的公告") == "pause"
                    && QpFundAnnouncements.ClassifyRedeem("关于暂停申购、赎回、转换及定期定额投资业务的公告") == "pause"
                    && QpFundAnnouncements.ClassifyPurchase("关于恢复大额申购及转换转入业务的公告") == "resume",
                    "classify ok");
                string tDirect = "华宝基金管理有限公司关于旗下部分基金份额在直销机构暂停申购、转换转入及定期定额投资业务的公告";
                string tHk = "华夏中证沪深港黄金产业股票交易型开放式指数证券投资基金发起式联接基金在2026年非港股通交易日等日期暂停申购、赎回等业务的公告";
                check("v14 scoped announcements do not block", QpFundAnnouncements.ClassifyPurchase(tDirect) == "" && QpFundAnnouncements.IsScoped(tDirect)
                    && QpFundAnnouncements.ClassifyPurchase(tHk) == "" && QpFundAnnouncements.ClassifyRedeem(tHk) == "" && QpFundAnnouncements.IsScoped(tHk),
                    "direct/hk scoped ignored");
                PortfolioFund scopeF = new PortfolioFund { code = "000004", name = "旧误判", purchasePaused = true, redeemPaused = true, annNote = "暂停申购 · 暂停赎回" };
                QpAnnouncementResult scopeR = new QpAnnouncementResult(); scopeR.ok = true; scopeR.scopeLimited = true; scopeR.title = tDirect; scopeR.date = "2026-12-20";
                QpFundAnnouncements.Apply(scopeF, scopeR, new DateTime(2026, 12, 31));
                check("v14 scoped apply clears old auto pause", !scopeF.purchasePaused && !scopeF.redeemPaused && scopeF.annNote.IndexOf("常规申赎不受影响") >= 0, "note=" + scopeF.annNote);
                PortfolioFund oldGiant = new PortfolioFund { code = "000005", name = "旧巨额" };
                QpAnnouncementResult oldGiantR = new QpAnnouncementResult(); oldGiantR.ok = true; oldGiantR.giant = true; oldGiantR.giantDate = "2026-11-30"; oldGiantR.date = "2026-11-30";
                QpFundAnnouncements.Apply(oldGiant, oldGiantR, new DateTime(2026, 12, 31));
                check("v14 giant redemption older than 30d ignored", string.IsNullOrEmpty(oldGiant.giantRedemptionDate) && oldGiant.annNote.IndexOf("巨额赎回") < 0, "note=" + oldGiant.annNote);
                PortfolioFund unknownLim = new PortfolioFund { code = "000006", name = "未知限额" };
                QpAnnouncementResult unknownLimR = new QpAnnouncementResult(); unknownLimR.ok = true; unknownLimR.purchase = "limit"; unknownLimR.limitAmount = 0; unknownLimR.limitUnknown = true; unknownLimR.date = "2026-12-20";
                QpFundAnnouncements.Apply(unknownLim, unknownLimR, new DateTime(2026, 12, 31));
                check("v14 unknown limit conservative 1000", unknownLim.maxDailyBuy == 1000 && unknownLim.annLimit && unknownLim.annApproxLimit && unknownLim.annNote.IndexOf("保守估算") >= 0, "max=" + unknownLim.maxDailyBuy + " note=" + unknownLim.annNote);
                // v1.4 存量基金默认费率补全（不覆盖手工费率）
                PortfolioFund feeF = new PortfolioFund { code = "000002", name = "债券C", fundType = "bond", shareClass = "C" };
                bool feeFilled = QpFeeGuard.AutoFillFundFees(feeF);
                PortfolioFund manualF = new PortfolioFund { code = "000003", name = "手工费率", fundType = "equity", shareClass = "A", buyFeeRate = 0.001 };
                bool manualUntouched = !QpFeeGuard.AutoFillFundFees(manualF) && manualF.buyFeeRate == 0.001;
                check("v14 fee autofill + manual preserved", feeFilled && feeF.feeAuto && feeF.buyFeeRate == 0 && feeF.redeemLt7 == 0.015 && feeF.redeemLt30 == 0 && manualUntouched,
                    "filled=" + feeFilled + " buy=" + feeF.buyFeeRate + " r30=" + feeF.redeemLt30);
                // v3.7 数据层：质量报告生成、兜底/降级扣分，以及 QualityReport 驱动 DataGate 阻断买单/卖单
                QuoteSnapshot qgood = new QuoteSnapshot();
                qgood.tradeDate = asOf.ToString("yyyy-MM-dd");
                qgood.time = asOf.ToString("HH:mm:ss");
                qgood.dataComplete = 5;
                qgood.scTotal = 60;
                qgood.indices.Add(new IndexRow { code = "000001", name = "上证指数", price = 3200, pct = 0.5, amount = 4000, up = 2000, down = 1000 });
                qgood.indices.Add(new IndexRow { code = "399001", name = "深证成指", price = 10000, pct = 0.6, amount = 5000, up = 2500, down = 1200 });
                qgood.indices.Add(new IndexRow { code = "000300", name = "沪深300", price = 3800, pct = 0.4, amount = 3000, up = 0, down = 0 });
                qgood.shPrice = 3200; qgood.shPct = 0.5; qgood.hs300Price = 3800; qgood.hs300Pct = 0.4;
                qgood.ma20 = 3150; qgood.hsMa20 = 3750;
                qgood.up = 4500; qgood.down = 2200; qgood.zt = 60; qgood.dt = 5; qgood.amount = 9000;
                qgood.mainFlow = 10; qgood.pctGrid = 1; qgood.pctMetal = 0.5; qgood.pctGold = 0.3; qgood.pctNdx = 0.4;
                qgood.boardSource = "东财";
                qgood.funds.Add(new FundRow { code = "910003", name = "测试基金", pct = 0.2 });
                QpDataQuality.FinalizeSnapshot(qgood, asOf, "东方财富指数", "em", "东方财富涨跌停池");
                check("v37 quality report PASS + registry TTL", qgood.quality != null && qgood.quality.level == "PASS" && qgood.quality.score == 100 && qgood.dataSources.Count >= 6
                    && qgood.schemaVersion == QpDataQuality.SchemaVersion && QpDataSourceRegistry.TtlFor("K线/趋势") == 3600,
                    "level=" + (qgood.quality == null ? "null" : qgood.quality.level) + " score=" + (qgood.quality == null ? -1 : qgood.quality.score));
                PlanRiskContext qctx = new PlanRiskContext();
                qctx.hasSnapshot = true; qctx.snapshotTradeDate = qgood.tradeDate; qctx.scTotal = 60; qctx.dataComplete = 5; qctx.tradingDayHint = true; qctx.quality = qgood.quality;
                QpDataAudit qaPass = QpDataGate.Evaluate(qctx, asOf, null, null);
                qgood.quality.level = "WARN"; qgood.quality.allowBuyExecutable = false; qgood.quality.summary = "质量分 80、WARN：模拟降级";
                qctx.quality = qgood.quality;
                QpDataAudit qaWarn = QpDataGate.Evaluate(qctx, asOf, null, null);
                qgood.quality.level = "FAIL"; qgood.quality.allowSellExecutable = false; qgood.quality.summary = "质量分 40、FAIL：模拟过期";
                qctx.quality = qgood.quality;
                QpDataAudit qaFail = QpDataGate.Evaluate(qctx, asOf, null, null);
                check("v37 QualityReport drives DataGate buy/sell gates", qaPass.level == "PASS" && qaPass.allowBuyExecutable && qaWarn.level == "WARN" && !qaWarn.allowBuyExecutable && qaWarn.allowSellExecutable && qaFail.level == "FAIL" && !qaFail.allowBuyExecutable && !qaFail.allowSellExecutable,
                    "pass=" + qaPass.level + "/" + qaPass.allowBuyExecutable + " warn=" + qaWarn.level + "/" + qaWarn.allowBuyExecutable + " fail=" + qaFail.level + "/" + qaFail.allowSellExecutable);
                // 清洗口径：负数归零、重复指数去重、未来交易日 PIT 标记
                QuoteSnapshot qdirty = new QuoteSnapshot(); qdirty.tradeDate = "2099-01-01"; qdirty.time = "25:99";
                qdirty.indices.Add(new IndexRow { code = "000001", name = "上证指数", price = 3200, pct = 0.5 });
                qdirty.indices.Add(new IndexRow { code = "000001", name = "上证指数重复", price = 3200, pct = 0.5 });
                qdirty.up = -5; qdirty.amount = -1; qdirty.zt = -3;
                List<string> qnotes = QpDataQuality.CleanSnapshot(qdirty, asOf);
                check("v37 clean rules + PIT future guard", qdirty.indices.Count == 1 && qdirty.up == 0 && qdirty.amount == 0 && double.IsNaN(qdirty.zt) && qnotes.Count >= 3,
                    "idx=" + qdirty.indices.Count + " notes=" + qnotes.Count);
                QpDataQuality.FinalizeSnapshot(qdirty, asOf, "东方财富指数", "em", "东方财富涨跌停池");
                check("v37 future tradeDate -> quality FAIL", qdirty.quality != null && qdirty.quality.level == "FAIL" && qdirty.quality.stale && !qdirty.quality.allowSellExecutable,
                    "level=" + (qdirty.quality == null ? "null" : qdirty.quality.level));
                check("v3 A/C 7-day guard locked", newLocked && pr3.lockedCount >= 1, "locked=" + pr3.lockedCount);
                QpFeeCheck fc = QpFeeGuard.Evaluate(sd, sst, sd.funds[4], 500m, asOf, 7, false);
                check("v3 FIFO fee guard <7d 1.5%", fc.locked && Math.Abs(fc.feeRate - 0.015) < 1e-9 && fc.eligible == 0m, "locked=" + fc.locked + " rate=" + fc.feeRate.ToString("F3", CultureInfo.InvariantCulture) + " fee=" + fc.feeAmount.ToString("F2", CultureInfo.InvariantCulture));
                // v3.4: 默认不冻结卖单，只提示赎回费（guardDays=0）
                QpFeeCheck fcDef = QpFeeGuard.Evaluate(sd, sst, sd.funds[4], 500m, asOf, pc.feeGuardDays, false);
                check("v34 default no freeze only fee hint", pc.feeGuardDays == 0 && !fcDef.locked && fcDef.eligible == 1000m && Math.Abs(fcDef.feeRate - 0.015) < 1e-9 && fcDef.feeNote.IndexOf("1.50%") >= 0 && fcDef.feeNote.IndexOf("不拦卖单") >= 0,
                    "locked=" + fcDef.locked + " eligible=" + fcDef.eligible.ToString("F2", CultureInfo.InvariantCulture) + " rate=" + fcDef.feeRate.ToString("F3", CultureInfo.InvariantCulture) + " note=" + fcDef.feeNote);
                // v3.3: 期初快照（销售平台建账）date 只是快照基准日，不是买入日，不能按持有 1 天冻结
                PortfolioData snapD = new PortfolioData(); snapD.openingDate = "2026-12-30";
                snapD.funds.Add(new PortfolioFund { code = "910003", name = "测试权益A", addedDate = "2026-12-30" });
                snapD.funds.Add(new PortfolioFund { code = "910004", name = "测试海外A", addedDate = "2026-12-30" });
                snapD.openings.Add(new OpeningPosition { code = "910003", amount = 796.34, date = "2026-12-30", note = "期初快照（销售平台）" });
                snapD.openings.Add(new OpeningPosition { code = "910004", amount = 1537.77, date = "2026-12-30", note = "期初快照（销售平台）" });
                PortfolioState snapSt = PortfolioStore.BuildState(snapD);
                double snapDays = PlanEngine.HoldingTradingDays(snapD, "910003", asOf);
                check("v37 snapshot opening excluded from holding days", Math.Abs(snapDays) < 1e-9, "days=" + snapDays.ToString("F1", CultureInfo.InvariantCulture));
                QpFeeCheck fsA = QpFeeGuard.Evaluate(snapD, snapSt, snapD.funds[0], 231.52m, asOf, 7, false);
                QpFeeCheck fsQ = QpFeeGuard.Evaluate(snapD, snapSt, snapD.funds[1], 300m, asOf, 7, true);
                check("v33 opening snapshot not frozen (legacy note auto-migrated)", snapD.openings[0].snapshot && snapD.openings[1].snapshot && !fsA.locked && fsA.eligible == 796.34m && Math.Abs(fsA.heldDays - 7.0) < 1e-9 && Math.Abs(fsA.feeRate - 0.0075) < 1e-9 && fsA.snapshotHeld && fsA.feeNote.IndexOf("期初快照") >= 0,
                    "locked=" + fsA.locked + " held=" + fsA.heldDays.ToString("F1", CultureInfo.InvariantCulture) + " eligible=" + fsA.eligible.ToString("F2", CultureInfo.InvariantCulture) + " rate=" + fsA.feeRate.ToString("F3", CultureInfo.InvariantCulture));
                check("v33 QDII opening snapshot not frozen", !fsQ.locked && fsQ.eligible == 1537.77m && Math.Abs(fsQ.heldDays - 7.0) < 1e-9 && Math.Abs(fsQ.feeRate - 0.005) < 1e-9 && fsQ.settlementDays == 10,
                    "locked=" + fsQ.locked + " held=" + fsQ.heldDays.ToString("F1", CultureInfo.InvariantCulture) + " eligible=" + fsQ.eligible.ToString("F2", CultureInfo.InvariantCulture) + " rate=" + fsQ.feeRate.ToString("F3", CultureInfo.InvariantCulture));
                // v3.3: 期初快照 + 快照后新买入（未满 7 天）混合：只允许期初部分可卖，新买入仍冻结
                snapD.trades.Add(new TradeRecord { id = "t1", date = "2026-12-31", code = "910003", type = "buy", amount = 100, createdAt = 1 });
                PortfolioState snapSt2 = PortfolioStore.BuildState(snapD);
                QpFeeCheck fsM = QpFeeGuard.Evaluate(snapD, snapSt2, snapD.funds[0], 850m, asOf, 7, false);
                check("v33 snapshot + new buy keeps 7d guard", fsM.locked && Math.Abs(fsM.eligible - 796.34m) < 0.02m && fsM.snapshotHeld == false,
                    "locked=" + fsM.locked + " eligible=" + fsM.eligible.ToString("F2", CultureInfo.InvariantCulture));
                // v3.3: 显式 snapshot 标记（真实 portfolio.json 写入）同样生效
                PortfolioData snapD2 = new PortfolioData(); snapD2.openingDate = "2026-12-30";
                snapD2.funds.Add(new PortfolioFund { code = "910003", name = "测试权益A" });
                snapD2.openings.Add(new OpeningPosition { code = "910003", amount = 796.34, date = "2026-12-30", note = "期初快照（销售平台）", snapshot = true });
                PortfolioState snapSt3 = PortfolioStore.BuildState(snapD2);
                QpFeeCheck fsE = QpFeeGuard.Evaluate(snapD2, snapSt3, snapD2.funds[0], 231.52m, asOf, 7, false);
                check("v33 explicit snapshot flag not frozen", !fsE.locked && fsE.eligible == 796.34m && fsE.snapshotHeld, "locked=" + fsE.locked + " eligible=" + fsE.eligible.ToString("F2", CultureInfo.InvariantCulture));
                // v3.7.2 全盘复核：别名流水、重复期初、校准昨日收益、在途资产与待确认卖出占用
                PortfolioData openD = new PortfolioData();
                openD.funds.Add(new PortfolioFund { code = "910010", name = "测试基金" });
                openD.openings.Add(new OpeningPosition { code = "910010", amount = 100, holdingProfit = 2, yesterdayPnl = 1, date = "2026-01-01" });
                openD.openings.Add(new OpeningPosition { code = "910010", amount = 200, holdingProfit = 3, yesterdayPnl = 2, date = "2026-01-02" });
                PortfolioState openSt = PortfolioStore.BuildState(openD);
                check("v372 multiple openings sum", Math.Abs(openSt.Positions["910010"].amount - 300) < 0.001 && Math.Abs(openSt.Positions["910010"].holdingProfit - 5) < 0.001 && Math.Abs(openSt.Positions["910010"].yesterdayPnl - 3) < 0.001,
                    "amount=" + openSt.Positions["910010"].amount.ToString("F2", CultureInfo.InvariantCulture));
                PortfolioData aliasD = new PortfolioData();
                aliasD.funds.Add(new PortfolioFund { code = "910010", name = "测试基金" });
                aliasD.openings.Add(new OpeningPosition { code = "910010", amount = 1000, holdingProfit = 100, yesterdayPnl = 2, date = "2026-01-01" });
                aliasD.trades.Add(new TradeRecord { id = "alias-redeem", code = "910010", type = "redeem", amount = 200, date = "2026-01-02", status = "confirmed" });
                aliasD.trades.Add(new TradeRecord { id = "alias-cash", code = "910010", type = "现金分红", amount = 50, date = "2026-01-03", status = "confirmed" });
                aliasD.trades.Add(new TradeRecord { id = "alias-cal", code = "910010", type = "calibrate", amount = 800, profit = 88, yesterdayPnl = 7, date = "2026-01-04", status = "confirmed" });
                aliasD.trades.Add(new TradeRecord { id = "alias-pending", code = "910010", type = "赎回", amount = 100, date = "2026-01-05", status = "pending" });
                PortfolioState aliasSt = PortfolioStore.BuildState(aliasD);
                check("v372 aliases + calibrate yesterday + pending reserve", aliasD.trades[0].type == "sell" && aliasD.trades[1].type == "cashdividend" && PortfolioStore.NormalizeTradeType("mystery") == "mystery"
                    && Math.Abs(aliasSt.Positions["910010"].amount - 800) < 0.001 && Math.Abs(aliasSt.Positions["910010"].holdingProfit - 88) < 0.001 && Math.Abs(aliasSt.Positions["910010"].yesterdayPnl - 7) < 0.001
                    && Math.Abs(PortfolioStore.PendingOutReserved(aliasD, "910010", null) - 100) < 0.001,
                    "amount=" + aliasSt.Positions["910010"].amount.ToString("F2", CultureInfo.InvariantCulture) + " yesterday=" + aliasSt.Positions["910010"].yesterdayPnl.ToString("F2", CultureInfo.InvariantCulture));

                PortfolioData occD = new PortfolioData(); occD.openingDate = "2026-01-01";
                occD.funds.Add(new PortfolioFund { code = "100001", name = "测试核心A" });
                occD.openings.Add(new OpeningPosition { code = "100001", amount = 1000, date = "2026-01-01" });
                occD.trades.Add(new TradeRecord { id = "pending-sell", code = "100001", type = "sell", amount = 500, date = "2026-12-31", status = "pending" });
                PortfolioState occSt = PortfolioStore.BuildState(occD);
                PlanConfig occCfg = new PlanConfig(); occCfg.isDefault = false; occCfg.cash = 0; occCfg.defenseRatio = 0.30; occCfg.defenseNoBuy = false;
                occCfg.minDiff = 1; occCfg.minTrade = 1; occCfg.minRedeemAmount = 0.01; occCfg.maxOrders = 10; occCfg.enableShortTerm = false; occCfg.feeGuardDays = 0;
                occCfg.maxFundPct = 100; occCfg.maxClusterPct = 100; occCfg.targets.Add(new PlanTarget { code = "100001", weight = 100, strategyType = "core" });
                PlanResult occPr = PlanEngine.Build(occCfg, occSt, occD, "防守", sseries, asOf, false, ctxOk);
                decimal occSell = 0; foreach (PlanOrder oo in occPr.orders) if (oo.side == "sell") occSell += oo.amount;
                check("v372 pending sell occupancy in plan", occPr.ok && occSell <= 500.01m, "newSell=" + occSell.ToString("F2", CultureInfo.InvariantCulture) + " expected<=500");
                PortfolioData pbD = new PortfolioData(); pbD.openingDate = "2026-01-01";
                pbD.funds.Add(new PortfolioFund { code = "100001", name = "测试核心A" });
                pbD.openings.Add(new OpeningPosition { code = "100001", amount = 100, date = "2026-01-01" });
                pbD.trades.Add(new TradeRecord { id = "pending-buy", code = "100001", type = "buy", amount = 1000, date = "2026-12-31", status = "pending" });
                PortfolioState pbSt = PortfolioStore.BuildState(pbD);
                PlanConfig pbCfg = new PlanConfig(); pbCfg.isDefault = false; pbCfg.cash = 10000; pbCfg.minDiff = 1; pbCfg.minTrade = 1; pbCfg.maxOrders = 10; pbCfg.maxFundPct = 100; pbCfg.maxClusterPct = 100;
                pbCfg.targets.Add(new PlanTarget { code = "100001", weight = 100, strategyType = "core" });
                PlanResult pbPr = PlanEngine.Build(pbCfg, pbSt, pbD, "进攻", sseries, asOf, false, ctxOk);
                check("v372 pending buy keeps gross assets", pbPr.ok && Math.Abs(pbPr.totalAssets - 10100) < 0.02 && Math.Abs(pbPr.cash - 9000) < 0.02 && pbPr.ruleVersion == "4.0",
                    "assets=" + pbPr.totalAssets.ToString("F2", CultureInfo.InvariantCulture) + " cash=" + pbPr.cash.ToString("F2", CultureInfo.InvariantCulture) + " rules=" + pbPr.ruleVersion);
                DateTime redeemAfter = QpFeeGuard.EstimateRedeemArrival(openD.funds[0], new DateTime(2026, 12, 30, 15, 1, 0));
                DateTime redeemNext = QpFeeGuard.EstimateRedeemArrival(openD.funds[0], new DateTime(2026, 12, 31, 14, 59, 0));
                PortfolioFund qdiiTestF = new PortfolioFund { name = "测试海外A", fundType = "qdii", qdii = true };
                DateTime redeemQdii = QpFeeGuard.EstimateRedeemArrival(qdiiTestF, new DateTime(2026, 12, 31, 14, 0, 0));
                check("v372 redeem arrival T+7/T+10 from application", redeemAfter == redeemNext && redeemNext == new DateTime(2027, 1, 12) && redeemQdii == new DateTime(2027, 1, 15),
                    "normal=" + redeemNext.ToString("yyyy-MM-dd") + " qdii=" + redeemQdii.ToString("yyyy-MM-dd"));

                string txt = PlanText.Build(pr3);
                check("v4 plan text", txt.IndexOf("免责声明") >= 0 && txt.IndexOf("数据审计") >= 0 && txt.IndexOf("¥") >= 0 && txt.IndexOf("冻结") >= 0 && txt.IndexOf("仓位体检") >= 0 && txt.IndexOf("策略解释") >= 0, "len=" + txt.Length);
                RecoveryConfig rcfg = new RecoveryConfig();
                rcfg.startTotal = 6455.13; rcfg.targetTotal = 8121.25; rcfg.startedAt = "2026-12-31 04:50:00";
                PortfolioState rst = new PortfolioState(); rst.TotalAmount = 4455.13; rst.TotalProfit = -1666.12;
                RecoveryPlan rpWait = RecoveryService.Build(rcfg, rst, 2000, "防守", "WARN", false, false);
                bool rpWaitOk = rpWait.ok && rpWait.stage == 1 && rpWait.status == "等待" && rpWait.reasons.Count >= 3
                    && Math.Abs(rpWait.gap - 1666.12) < 0.02 && Math.Abs(rpWait.needReturnPct - 25.81) < 0.02
                    && Math.Abs(rpWait.sleeveCap - 645.51) < 0.02 && Math.Abs(rpWait.perTradeRisk - 48.41) < 0.02
                    && Math.Abs(rpWait.riskPositionCap - 1075.8) < 0.05 && Math.Abs(rpWait.firstPositionCap - 645.51) < 0.02
                    && rpWait.monthsConservative == 29 && rpWait.monthsBase == 16 && rpWait.monthsAggressive == 10
                    && Math.Abs(rpWait.requiredSleeveMonthlyBasePct - 6.0) < 0.01;
                check("v3 recovery plan wait/stage1/math", rpWaitOk,
                    "status=" + rpWait.status + " stage=" + rpWait.stage + " gap=" + rpWait.gap.ToString("F2", CultureInfo.InvariantCulture) + " need=" + rpWait.needReturnPct.ToString("F2", CultureInfo.InvariantCulture) + " sleeve=" + rpWait.sleeveCap.ToString("F2", CultureInfo.InvariantCulture) + " risk=" + rpWait.perTradeRisk.ToString("F2", CultureInfo.InvariantCulture) + " months=" + rpWait.monthsConservative + "/" + rpWait.monthsBase + "/" + rpWait.monthsAggressive + " reasons=" + rpWait.reasons.Count);
                RecoveryPlan rpGo = RecoveryService.Build(rcfg, rst, 2000, "中性", "PASS", true, true);
                check("v3 recovery plan allowed when gates pass", rpGo.ok && rpGo.status == "可执行计划" && rpGo.tone == "ok" && rpGo.reasons.Count == 0, "status=" + rpGo.status + " reasons=" + rpGo.reasons.Count);
                PortfolioState rst3 = new PortfolioState(); rst3.TotalAmount = 5300; rst3.TotalProfit = -1136.12;
                RecoveryPlan rpStage3 = RecoveryService.Build(rcfg, rst3, 2000, "中性", "PASS", true, true);
                check("v3 recovery plan stage up to 25%", rpStage3.stage == 3 && Math.Abs(rpStage3.stagePct - 25.0) < 1e-6 && Math.Abs(rpStage3.sleeveCap - 1825.0) < 0.05, "stage=" + rpStage3.stage + " pct=" + rpStage3.stagePct.ToString("F1", CultureInfo.InvariantCulture) + " cap=" + rpStage3.sleeveCap.ToString("F2", CultureInfo.InvariantCulture));
                // v4 旧 plan.json（无 configVersion / batchMode）加载迁移：旧 33% → 固定3天，旧权益比例 → 目标现金比例
                try
                {
                    string oldRaw = "{\"cash\":4000,\"minCashReserve\":0,\"attackRatio\":1.0,\"neutralRatio\":0.85,\"defenseRatio\":0.70,\"dailyBuyPct\":33,\"band\":3,\"minDiff\":200,\"minTrade\":100,\"maxOrders\":4,\"feeGuardDays\":0,\"targets\":[]}";
                    File.WriteAllText(PlanStore.ConfigPath, oldRaw, new UTF8Encoding(false));
                    PlanConfig oldLoaded = PlanStore.LoadConfig(null);
                    check("v4 old plan.json load migration", oldLoaded != null && oldLoaded.configVersion == 4 && oldLoaded.batchMode == "fixed" && oldLoaded.batchFixedDays == 3 && Math.Abs(oldLoaded.cashRatioAttack - 0.0) < 1e-9 && Math.Abs(oldLoaded.cashRatioNeutral - 0.15) < 1e-9 && Math.Abs(oldLoaded.cashRatioDefense - 0.30) < 1e-9,
                        "ver=" + (oldLoaded == null ? -1 : oldLoaded.configVersion) + " batch=" + (oldLoaded == null ? "" : oldLoaded.batchMode + "/" + oldLoaded.batchFixedDays) + " cash=" + (oldLoaded == null ? "" : oldLoaded.cashRatioAttack + "/" + oldLoaded.cashRatioNeutral + "/" + oldLoaded.cashRatioDefense));
                }
                catch (Exception exOld) { check("v4 old plan.json load migration", false, exOld.GetType().Name + ": " + exOld.Message); }
                PlanStore.SaveConfig(pc); // 自检在隔离目录准备一份合成配置，避免依赖本机真实 plan.json
                int clearedN = PlanStore.ClearHistory();
                check("v3 clear history keeps config", clearedN >= 0 && PlanStore.HasPendingClear() && File.Exists(PlanStore.ConfigPath), "removed=" + clearedN + " pending=" + PlanStore.HasPendingClear());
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
                    RecoveryConfig rcfgDlg = new RecoveryConfig(); rcfgDlg.startTotal = 6455.13; rcfgDlg.targetTotal = 8121.25; rcfgDlg.startedAt = "2026-12-31 04:50:00";
                    using (RecoveryPlanDialog d = new RecoveryPlanDialog(rcfgDlg, RecoveryService.Build(rcfgDlg, st, 2000, "防守", "WARN", false, false), null)) { }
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
