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
    partial class MainForm
    {
        // ======================= v2.2 state =======================
        bool v22Init;
        string klinePeriod = "day";
        string klineSub = "vol";
        string klineMaMode = "ma";
        KlineSeries klineSeries;
        bool klineLoading;
        bool klineLiveLoading;
        int klineSeq;
        string klineProxyLabel = "";
        string klineEmptyReason = "";
        int klineCount = 120;
        int klineHoverIdx = -1;
        int klinePanOffset = 0;
        int klineLiveCount = 0;
        DateTime klineLastLive = DateTime.MinValue;
        bool klineDragging = false;
        float klineDragX = 0f;
        int klineDragStartOffset = 0;
        RectangleF klineRect = RectangleF.Empty;
        RectangleF klinePlotRect = RectangleF.Empty;
        int klineStartIndex = 0;
        int klineVisibleCount = 0;
        StockProfile quoteProfile;
        int profileSeq;
        List<MacroQuote> macroList = new List<MacroQuote>();
        bool macroLoading;
        List<UsQuote> usList = new List<UsQuote>();
        bool usLoading;
        int usSeq;
        string quoteListTab = "watch";
        int linkBackPage = 1;

        PlanConfig planConfig;
        PlanResult planResult;
        bool planLoading;
        int planSeq;
        bool annLoading;
        HashSet<string> planChecked = new HashSet<string>();
        string planTab = "today";
        List<ScanSignal> scanList = new List<ScanSignal>();
        bool scanLoading;
        int scanSeq;
        string backtestStrategy = "趋势波段";
        string backtestFeeMode = "simple"; // simple=双边固定；fund=场外基金申购费+持有期分档赎回费
        BacktestResult backtestResult;
        bool backtestLoading;
        int backtestSeq;
        RiskSummary riskSummary;
        bool riskLoading;
        int riskSeq;
        RecoveryConfig recoveryConfig;

        RecoveryPlan GetRecoveryPlan()
        {
            if (planConfig == null) { try { planConfig = PlanStore.LoadConfig(portfolio); } catch { planConfig = new PlanConfig(); } }
            double cash = planConfig == null ? 0 : planConfig.cash;
            if (recoveryConfig == null) recoveryConfig = RecoveryService.LoadOrInit(pstate, cash);
            string band = planResult != null && !string.IsNullOrEmpty(planResult.band) ? planResult.band : (snapshot != null && !string.IsNullOrEmpty(snapshot.band) ? snapshot.band : "");
            string dataStatus = planResult != null ? planResult.dataStatus : "WAIT";
            bool hasShortSignal = false;
            if (recommendAll != null && recommendAll.items != null)
                foreach (QpRecommendItem it in recommendAll.items)
                    if (it != null && it.horizon == "短线" && it.action == "关注" && it.score >= 70) hasShortSignal = true;
            bool actionable = planResult != null && planResult.actionable;
            return RecoveryService.Build(recoveryConfig, pstate, cash, band, dataStatus, hasShortSignal, actionable);
        }

        void V22Post(Action a)
        {
            if (closing || IsDisposed) return;
            try
            {
                if (IsHandleCreated && !curOffscreen) BeginInvoke(a);
            }
            catch { }
        }

        int V22DefaultVisibleCount(string period)
        {
            if (period == "min") return 320;
            if (period == "m1") return 120;
            return 120;
        }

        void V22ResetKlineView()
        {
            klinePanOffset = 0;
            klineHoverIdx = -1;
            klineDragging = false;
            klineCount = V22DefaultVisibleCount(klinePeriod);
        }

        int V22KlineMaxCount()
        {
            if (klineSeries == null || klineSeries.bars == null || klineSeries.bars.Count == 0) return klineCount;
            return Math.Min(KlineService.MaxHistoryBars, klineSeries.bars.Count);
        }

        void V22EnsureInit()
        {
            if (v22Init) return;
            v22Init = true;
            try { planConfig = PlanStore.LoadConfig(portfolio); } catch { planConfig = new PlanConfig(); }
            try
            {
                string today = DateTime.Now.ToString("yyyy-MM-dd");
                planChecked = PlanStore.LoadChecked(today);
                string rp = Path.Combine(PlanStore.StateDir, "result-" + today + ".json");
                if (File.Exists(rp))
                {
                    PlanResult r = Api.Deserialize<PlanResult>(File.ReadAllText(rp, Encoding.UTF8));
                    if (r != null && r.date == today)
                    {
                        planResult = r;
                        foreach (PlanOrder o in planResult.orders) o._checked = planChecked.Contains(o.id);
                    }
                }
            }
            catch { }
            try
            {
                QpRecommendResult rc = QpRecommendService.LoadCache();
                if (rc != null) recommendAll = QpRecommendService.TopMixed(rc, 3);
            }
            catch { }
            try { recoveryConfig = RecoveryService.LoadOrInit(pstate, planConfig == null ? 0 : planConfig.cash); }
            catch { recoveryConfig = null; }
            try { StartAnnouncementRefresh(false); } catch { }
        }

        static bool IsSixDigits(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length != 6) return false;
            for (int i = 0; i < s.Length; i++) if (s[i] < '0' || s[i] > '9') return false;
            return true;
        }

        void StartAnnouncementRefresh(bool force)
        {
            if (annLoading) { if (force) ShowToast("正在读取基金公告…"); return; }
            if (pstate == null || pstate.ActiveFunds == null) return;
            List<string> codes = new List<string>();
            DateTime now = DateTime.Now;
            foreach (PortfolioFund f in pstate.ActiveFunds)
            {
                if (f == null || f.exchangeTraded || !IsSixDigits(f.code)) continue;
                if (!force)
                {
                    DateTime t;
                    if (!string.IsNullOrEmpty(f.annUpdatedAt) && DateTime.TryParse(f.annUpdatedAt, out t) && (now - t).TotalHours < 12) continue;
                }
                codes.Add(f.code);
            }
            if (codes.Count == 0) { if (force) ShowToast("场外基金公告均已是最新（12 小时内更新）"); return; }
            annLoading = true;
            if (force) ShowToast("正在读取基金公告 " + codes.Count + " 只…");
            Thread th = new Thread(delegate()
            {
                Dictionary<string, QpAnnouncementResult> results = new Dictionary<string, QpAnnouncementResult>();
                int ok = 0, fail = 0;
                foreach (string code in codes)
                {
                    PortfolioFund probe = new PortfolioFund(); probe.code = code;
                    QpAnnouncementResult r = QpFundAnnouncements.Fetch(probe);
                    results[code] = r;
                    if (r != null && r.ok) ok++; else fail++;
                }
                V22Post(delegate
                {
                    try
                    {
                        DateTime now2 = DateTime.Now;
                        foreach (KeyValuePair<string, QpAnnouncementResult> kv in results)
                        {
                            PortfolioFund f = PortfolioStore.FindFund(portfolio, kv.Key);
                            if (f != null) QpFundAnnouncements.Apply(f, kv.Value, now2);
                        }
                        AfterPortfolioChange();
                        StartPlanBuild(false);
                        if (force) ShowToast("基金公告已更新 " + ok + " 只" + (fail > 0 ? "，失败 " + fail + " 只" : ""));
                        Invalidate();
                    }
                    catch (Exception ex) { if (force) ShowToast("公告刷新失败：" + ex.Message); }
                    finally { annLoading = false; }
                });
            });
            th.IsBackground = true;
            th.Start();
        }

        void V22EnsureRecommendAsync(bool force)
        {
            if (recommendLoading) return;
            recommendLoading = true;
            int seq = ++recommendSeq;
            ThreadPool.QueueUserWorkItem(delegate
            {
                QpRecommendResult res = null;
                try { res = QpRecommendService.Refresh(portfolio, force); } catch { }
                V22Post(delegate
                {
                    if (seq != recommendSeq || closing) return;
                    recommendLoading = false;
                    if (res != null)
                    {
                        recommendAll = QpRecommendService.TopMixed(res, 3);
                        Invalidate();
                    }
                });
            });
        }

        void V22PrepareShot(string variant)
        {
            V22EnsureInit();
            if (page == 1)
            {
                V22EnsureUsSync();
                V22EnsureKlineSync();
            }
            else if (page == 2)
            {
                V22EnsureRiskSync();
            }
            else if (page == 4)
            {
                if (variant == "signals") { planTab = "signals"; V22EnsureScanSync(); }
                else if (variant == "backtest") { planTab = "backtest"; V22EnsureBacktestSync(); }
                else planTab = "today";
                V22BuildPlanSync(false);
            }
            else if (page == 0)
            {
                V22EnsureUsSync();
                // 总览不强制拉取计划，保留已有缓存
            }
        }

        void V22EnsureUsSync()
        {
            if (usList != null && usList.Count > 0) return;
            try
            {
                List<UsQuote> l = UsMarketService.Fetch(false);
                if (l != null && l.Count > 0) usList = l;
            }
            catch { }
        }

        void StartUsFetch()
        {
            if (usLoading) return;
            usLoading = true;
            int seq = ++usSeq;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<UsQuote> l = null;
                try { l = UsMarketService.Fetch(false); } catch { }
                V22Post(delegate
                {
                    if (seq != usSeq || closing) return;
                    usLoading = false;
                    if (l != null && l.Count > 0) { usList = l; Invalidate(); }
                });
            });
        }

        // ======================= kline / profile / macro fetching =======================

        bool V22ResolveKlineTarget(out string m, out string c, out string kind, out string label, out bool isProxy)
        {
            m = ""; c = ""; kind = ""; label = ""; isProxy = false;
            if (activeItem == null) return false;
            if (activeItem.kind == "fund")
            {
                PortfolioFund f = PortfolioStore.FindFund(portfolio, activeItem.code);
                if (f != null && KlineService.ResolveFundProxy(f, out m, out c, out label))
                {
                    kind = "etf"; isProxy = true;
                    return true;
                }
                // 自选/搜索里的场外基金不在持仓账本时，按名称或自选名称匹配代理 ETF/指数（仅用于看图，不改账本）
                string fundName = activeItem.name ?? "";
                if (string.IsNullOrEmpty(fundName) || fundName == activeItem.code)
                {
                    try
                    {
                        foreach (WatchItem w in WatchStore.Load())
                        {
                            if (w != null && w.code == activeItem.code && !string.IsNullOrEmpty(w.name)) { fundName = w.name; break; }
                        }
                    }
                    catch { }
                }
                PortfolioFund synth = new PortfolioFund();
                synth.code = activeItem.code;
                synth.name = fundName;
                if (KlineService.ResolveFundProxy(synth, out m, out c, out label))
                {
                    kind = "etf"; isProxy = true;
                    return true;
                }
                return false;
            }
            m = activeItem.market; c = activeItem.code; kind = activeItem.kind;
            label = (string.IsNullOrEmpty(activeItem.name) ? activeItem.code : activeItem.name) + " " + activeItem.typeLabel;
            return !string.IsNullOrEmpty(m) && !string.IsNullOrEmpty(c) && m != "jj";
        }

        void V22EnsureKlineSync()
        {
            if (activeItem == null) return;
            klineSeq++;
            string m, c, kind, label; bool proxy;
            if (!V22ResolveKlineTarget(out m, out c, out kind, out label, out proxy))
            {
                klineSeries = null; klineLoading = false; klineProxyLabel = ""; klineEmptyReason = activeItem.kind == "fund" ? "该场外基金暂无对应场内ETF/指数，无法绘制K线" : "暂无可绘制的K线目标";
            }
            else
            {
                klineEmptyReason = ""; klineProxyLabel = label;
                int count = KlineService.DefaultCount(klinePeriod);
                try
                {
                    klineSeries = KlineService.LoadOrFetch(m, c, kind == "stock" || kind == "index" || kind == "etf" ? kind : "etf", klinePeriod, count, false);
                    if (klineSeries != null && klineSeries.ok) klineLastLive = DateTime.Now;
                }
                catch (Exception ex) { KlineSeries ks = new KlineSeries(); ks.ok = false; ks.error = ex.Message; klineSeries = ks; }
                klineLoading = false;
            }
            if (activeItem.kind != "fund") quoteProfile = StockProfileService.Fetch(activeItem.market, activeItem.code, activeItem.kind);
            macroList = MacroService.Fetch();
            V22EnsureUsSync();
        }

        void StartKlineFetch()
        {
            if (activeItem == null) return;
            int seq = ++klineSeq;
            string m, c, kind, label; bool proxy;
            if (!V22ResolveKlineTarget(out m, out c, out kind, out label, out proxy))
            {
                klineSeries = null; klineLoading = false; klineProxyLabel = "";
                klineEmptyReason = activeItem.kind == "fund" ? "该场外基金暂无对应场内ETF/指数，无法绘制K线" : "暂无可绘制的K线目标";
                Invalidate();
                return;
            }
            klineEmptyReason = ""; klineProxyLabel = label;
            klineLoading = true; klineSeries = null; klineHoverIdx = -1;
            Invalidate();
            string period = klinePeriod;
            int count = KlineService.DefaultCount(period);
            ThreadPool.QueueUserWorkItem(delegate
            {
                KlineSeries ks = null;
                try { ks = KlineService.LoadOrFetch(m, c, kind == "stock" || kind == "index" || kind == "etf" ? kind : "etf", period, count, false); }
                catch (Exception ex) { ks = new KlineSeries(); ks.ok = false; ks.error = ex.Message; }
                V22Post(delegate
                {
                    if (seq != klineSeq || closing) return;
                    klineSeries = ks;
                    klineLoading = false;
                    if (ks != null && ks.ok) { klineLastLive = DateTime.Now; klineLiveCount = 1; }
                    Invalidate();
                });
            });
        }

        // 交易时段准实时刷新：分钟周期 5 秒、日K 30 秒，静默更新当前最新一根，不闪烁、不重置自选/周期/hover
        bool V22KlineLivePolling()
        {
            if (closing || page != 1 || activeItem == null) return false;
            if (activeItem.market == "us") return false;
            if (klinePeriod != "day" && !KlineService.IsIntradayPeriod(klinePeriod)) return false;
            if (WindowState == FormWindowState.Minimized) return false;
            return KlineService.IsTradingTime(DateTime.Now);
        }

        void V22TickKlineLive()
        {
            if (!V22KlineLivePolling()) return;
            if (klineLoading || klineLiveLoading) return;
            int quiet = KlineService.IsIntradayPeriod(klinePeriod) ? 5 : 30;
            if (klineLiveCount == 0) quiet = 1; // 非交易日/首次进入后遇到开盘，尽快刷新
            if ((DateTime.Now - klineLastLive).TotalSeconds < quiet) return;
            V22StartKlineLiveFetch();
        }

        void V22StartKlineLiveFetch()
        {
            if (activeItem == null || klineLiveLoading) return;
            string m, c, kind, label; bool proxy;
            if (!V22ResolveKlineTarget(out m, out c, out kind, out label, out proxy)) return;
            int seq = ++klineSeq;
            string period = klinePeriod;
            int count = KlineService.DefaultCount(period);
            klineLiveLoading = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                KlineSeries ks = null;
                try { ks = KlineService.LoadOrFetch(m, c, kind == "stock" || kind == "index" || kind == "etf" ? kind : "etf", period, count, true); }
                catch (Exception ex) { ks = new KlineSeries(); ks.ok = false; ks.error = ex.Message; }
                V22Post(delegate
                {
                    klineLiveLoading = false;
                    if (seq != klineSeq || closing) return;
                    if (ks != null)
                    {
                        klineSeries = ks;
                        klineLiveCount++;
                        if (ks.ok) klineLastLive = DateTime.Now;
                        Invalidate();
                    }
                });
            });
        }

        void StartProfileFetch()
        {
            if (activeItem == null) return;
            if (activeItem.kind == "fund") { quoteProfile = null; return; }
            int seq = ++profileSeq;
            string m = activeItem.market, c = activeItem.code, kind = activeItem.kind;
            quoteProfile = null;
            ThreadPool.QueueUserWorkItem(delegate
            {
                StockProfile sp = null;
                try { sp = StockProfileService.Fetch(m, c, kind); } catch { }
                V22Post(delegate
                {
                    if (seq != profileSeq || closing) return;
                    quoteProfile = sp;
                    Invalidate();
                });
            });
        }

        void StartMacroFetch()
        {
            if (macroLoading) return;
            macroLoading = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<MacroQuote> list = null;
                List<UsQuote> ul = null;
                try { list = MacroService.Fetch(); } catch { }
                try { ul = UsMarketService.Fetch(false); } catch { }
                V22Post(delegate
                {
                    macroLoading = false;
                    if (list != null && list.Count > 0) macroList = list;
                    if (ul != null && ul.Count > 0) usList = ul;
                    if (list != null || ul != null) Invalidate();
                });
            });
        }

        void V22OnActiveChanged(bool resetPeriod)
        {
            if (resetPeriod)
            {
                klinePeriod = "day"; klineSub = "vol"; klineMaMode = "ma";
                klineLiveCount = 0; klineLastLive = DateTime.MinValue;
            }
            V22ResetKlineView();
            StartKlineFetch();
            StartProfileFetch();
            StartMacroFetch();
            Invalidate();
        }

        void OpenSecurity(string market, string code, string name, string kind, string typeLabel, int backPage)
        {
            if (string.IsNullOrEmpty(market) || string.IsNullOrEmpty(code)) return;
            if (string.IsNullOrEmpty(kind)) kind = "stock";
            if (string.IsNullOrEmpty(typeLabel)) typeLabel = kind == "stock" ? "A股" : (kind == "etf" ? "ETF" : (kind == "index" ? "指数" : "场外基金"));
            linkBackPage = backPage;
            activeSource = "link";
            SearchItem si = new SearchItem();
            si.market = market; si.code = code; si.name = string.IsNullOrEmpty(name) ? code : name; si.kind = kind; si.typeLabel = typeLabel;
            activeItem = si;
            activeQuote = null; activeQuoteLoading = false;
            quoteSeq++;
            if (searchBox != null && searchBox.Text.Length > 0)
            {
                suppressSearchEvent = true; searchBox.Text = ""; suppressSearchEvent = false;
            }
            quoteQuery = ""; searchResults.Clear(); searchLoading = false; searchSeq++;
            GoPage(1);
            StartQuoteFetch(activeItem);
            V22OnActiveChanged(true);
        }

        bool V22HandleMouseMove(PointF lp)
        {
            if (page != 1 || klineRect.Width <= 0) return false;
            if (klineDragging)
            {
                int total = klineSeries != null && klineSeries.bars != null ? klineSeries.bars.Count : 0;
                if (total <= 0 || klineVisibleCount <= 0 || klinePlotRect.Width <= 0) return true;
                float pxPerBar = klinePlotRect.Width / (float)klineVisibleCount;
                int delta = (int)Math.Round((klineDragX - lp.X) / Math.Max(0.5f, pxPerBar));
                int maxOff = Math.Max(0, total - klineCount);
                int no = klineDragStartOffset + delta;
                if (no < 0) no = 0;
                if (no > maxOff) no = maxOff;
                if (no != klinePanOffset) { klinePanOffset = no; klineHoverIdx = -1; Invalidate(); }
                return true;
            }
            if (klinePlotRect.Width <= 0 || klineVisibleCount <= 0) return false;
            bool inside = lp.X >= klinePlotRect.X && lp.X <= klinePlotRect.Right && lp.Y >= klineRect.Y && lp.Y <= klineRect.Bottom;
            int idx = -1;
            if (inside && klineSeries != null && klineSeries.bars != null)
            {
                float frac = (lp.X - klinePlotRect.X) / klinePlotRect.Width;
                idx = klineStartIndex + (int)Math.Floor(frac * klineVisibleCount);
                if (idx < klineStartIndex) idx = klineStartIndex;
                int maxIdx = klineStartIndex + klineVisibleCount - 1;
                if (maxIdx >= klineSeries.bars.Count) maxIdx = klineSeries.bars.Count - 1;
                if (idx > maxIdx) idx = maxIdx;
            }
            if (idx != klineHoverIdx)
            {
                klineHoverIdx = idx;
                Invalidate();
            }
            return false;
        }

        bool V22HandleWheel(PointF lp, int delta)
        {
            if (page != 1 || klineRect.Width <= 0) return false;
            if (lp.X < klineRect.X || lp.X > klineRect.Right || lp.Y < klineRect.Y || lp.Y > klineRect.Bottom) return false;
            int total = klineSeries != null && klineSeries.bars != null ? klineSeries.bars.Count : 0;
            int maxCount = total > 0 ? Math.Min(KlineService.MaxHistoryBars, total) : klineCount;
            int step = Math.Max(5, klineCount / 10);
            if (delta > 0) step = -step;
            int nc = klineCount + step;
            if (nc < 20) nc = 20;
            if (nc > Math.Max(20, maxCount)) nc = Math.Max(20, maxCount);
            if (nc != klineCount)
            {
                klineCount = nc;
                int maxOff = Math.Max(0, total - klineCount);
                if (klinePanOffset > maxOff) klinePanOffset = maxOff;
                klineHoverIdx = -1; Invalidate();
            }
            return true;
        }

        void V22ShowContextMenu(PointF lp)
        {
            HitArea h = HitTest(lp);
            if (h == null) return;
            if (h.Action == "open_security")
            {
                string[] p = (h.Tag ?? "").Split('|');
                if (p.Length < 3) return;
                string mk = p[0], code = p[1], name = p[2];
                string kind = p.Length > 3 ? p[3] : "stock";
                string label = p.Length > 4 ? p[4] : "A股";
                string back = p.Length > 5 ? p[5] : "1";
                int bp; if (!int.TryParse(back, out bp)) bp = 1;
                ContextMenuStrip menu = new ContextMenuStrip();
                menu.Items.Add("看K线", null, delegate { OpenSecurity(mk, code, name, kind, label, bp); });
                menu.Items.Add("加入 / 移出自选", null, delegate { V22ToggleWatch(mk, code, name, kind, label); });
                menu.Items.Add("复制代码", null, delegate { try { Clipboard.SetText(code); ShowToast("已复制 " + code); } catch { } });
                menu.Items.Add("查看资讯", null, delegate { GoPage(5); });
                menu.Show(this, new Point((int)Math.Round(lp.X * dpiScale), (int)Math.Round(lp.Y * dpiScale)));
            }
        }

        void V22ToggleWatch(string market, string code, string name, string kind, string label)
        {
            int idx = -1;
            for (int i = 0; i < watchlist.Count; i++) if (watchlist[i].code == code && watchlist[i].market == market) { idx = i; break; }
            if (idx >= 0) { watchlist.RemoveAt(idx); ShowToast("已移出自选"); }
            else { watchlist.Add(MakeWatch(code, name, market, kind, label)); ShowToast("已加入自选"); }
            WatchStore.Save(watchlist);
            Invalidate();
        }

        void V22OpenLimitPool()
        {
            string date = snapshot == null ? "" : snapshot.tradeDate;
            if (string.IsNullOrEmpty(date)) date = DateTime.Now.ToString("yyyy-MM-dd");
            Cursor = Cursors.WaitCursor;
            LimitPoolData d = null;
            try { d = LimitPoolService.Fetch(date, false); } catch { }
            Cursor = Cursors.Default;
            if (d == null) { ShowToast("涨跌停数据暂不可用"); return; }
            using (LimitPoolDialog dlg = new LimitPoolDialog(d, palette))
            {
                dlg.ShowDialog(this);
            }
        }

        void V22ExportKline()
        {
            if (klineSeries == null || !klineSeries.ok || klineSeries.bars == null || klineSeries.bars.Count == 0) { ShowToast("暂无可导出的K线"); return; }
            try
            {
                using (SaveFileDialog dlg = new SaveFileDialog())
                {
                    dlg.Filter = "CSV 文件 (*.csv)|*.csv";
                    dlg.FileName = klineSeries.code + "_" + klineSeries.period + "_" + DateTime.Now.ToString("yyyyMMdd") + ".csv";
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine("date,open,high,low,close,volume,amount,pct");
                    foreach (Bar b in klineSeries.bars)
                    {
                        sb.AppendLine((b.date ?? "") + "," + b.open.ToString("F4", CultureInfo.InvariantCulture) + "," + b.high.ToString("F4", CultureInfo.InvariantCulture) + "," + b.low.ToString("F4", CultureInfo.InvariantCulture) + "," + b.close.ToString("F4", CultureInfo.InvariantCulture) + "," + (double.IsNaN(b.volume) ? "" : b.volume.ToString("F2", CultureInfo.InvariantCulture)) + "," + (double.IsNaN(b.amount) ? "" : b.amount.ToString("F2", CultureInfo.InvariantCulture)) + "," + (double.IsNaN(b.pct) ? "" : b.pct.ToString("F2", CultureInfo.InvariantCulture)));
                    }
                    File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(false));
                    ShowToast("K线 CSV 已导出");
                }
            }
            catch (Exception ex) { ShowToast("导出失败：" + ex.Message); }
        }

        bool V22HandleAction(string action, string tag)
        {
            if (action == "open_security")
            {
                string[] p = (tag ?? "").Split('|');
                if (p.Length >= 3)
                {
                    int bp = 1; if (p.Length > 5) int.TryParse(p[5], out bp);
                    OpenSecurity(p[0], p[1], p[2], p.Length > 3 ? p[3] : "stock", p.Length > 4 ? p[4] : "A股", bp);
                }
                return true;
            }
            if (action == "quote_back") { GoPage(linkBackPage); return true; }
            if (action == "open_limit_pool") { V22OpenLimitPool(); return true; }
            if (action == "quote_tab") { quoteListTab = (tag == "holdings" || tag == "us") ? tag : "watch"; if (quoteListTab == "us" && usList.Count == 0) StartUsFetch(); Invalidate(); return true; }
            if (action == "select_us")
            {
                UsQuote u = null;
                for (int i = 0; i < usList.Count; i++) if (usList[i].code == tag) { u = usList[i]; break; }
                string cd = u != null ? u.code : tag;
                string nm = UsMarketService.NameOf(cd);
                string kd = UsMarketService.KindOf(cd);
                SearchItem si = new SearchItem();
                si.market = "us"; si.code = cd; si.name = nm; si.kind = kd; si.typeLabel = UsMarketService.LabelOf(cd);
                activeSource = "us"; activeItem = si; activeQuote = null; activeQuoteLoading = false; quoteSeq++;
                if (searchBox != null && searchBox.Text.Length > 0) { suppressSearchEvent = true; searchBox.Text = ""; suppressSearchEvent = false; }
                quoteQuery = ""; searchResults.Clear(); searchLoading = false; searchSeq++;
                StartQuoteFetch(activeItem);
                V22OnActiveChanged(true);
                return true;
            }
            if (action == "select_hold")
            {
                PortfolioFund f = PortfolioStore.FindFund(portfolio, tag);
                if (f == null) return true;
                SearchItem si = new SearchItem();
                si.market = "jj"; si.code = f.code; si.name = f.name; si.kind = "fund"; si.typeLabel = "场外基金";
                activeSource = "hold"; activeItem = si; activeQuote = null; activeQuoteLoading = false; quoteSeq++;
                if (searchBox != null && searchBox.Text.Length > 0) { suppressSearchEvent = true; searchBox.Text = ""; suppressSearchEvent = false; }
                quoteQuery = ""; searchResults.Clear(); searchLoading = false; searchSeq++;
                StartQuoteFetch(activeItem);
                V22OnActiveChanged(true);
                return true;
            }
            if (action == "kline_period")
            {
                if (KlineService.IsSupportedPeriod(tag))
                {
                    if (klinePeriod != tag)
                    {
                        klinePeriod = tag;
                        klineLiveCount = 0; klineLastLive = DateTime.MinValue;
                        V22ResetKlineView();
                        StartKlineFetch();
                    }
                }
                return true;
            }
            if (action == "kline_all")
            {
                int maxCount = V22KlineMaxCount();
                if (maxCount > 0) { klineCount = maxCount; klinePanOffset = 0; klineHoverIdx = -1; Invalidate(); }
                return true;
            }
            if (action == "kline_latest") { klinePanOffset = 0; klineHoverIdx = -1; Invalidate(); return true; }
            if (action == "kline_sub") { if (tag == "vol" || tag == "macd" || tag == "kdj" || tag == "rsi") { klineSub = tag; Invalidate(); } return true; }
            if (action == "kline_ma") { if (tag == "ma" || tag == "boll") { klineMaMode = tag; Invalidate(); } return true; }
            if (action == "kline_export") { V22ExportKline(); return true; }
            if (action == "quote_open_etf")
            {
                string[] p = (tag ?? "").Split('|');
                if (p.Length >= 2) OpenSecurity(p[0], p[1], p.Length > 2 ? p[2] : p[1], "etf", "ETF", 1);
                return true;
            }
            if (action == "quote_goto_news") { GoPage(5); return true; }
            if (action == "quote_goto_plan") { GoPage(4); return true; }
            if (action == "risk_refresh") { StartRiskBuild(true); return true; }
            if (action == "recommend_refresh") { V22EnsureRecommendAsync(true); ShowToast("正在刷新非持仓量化推荐…"); return true; }
            if (action == "recommend_open")
            {
                string[] rp = (tag ?? "").Split('|');
                if (rp.Length >= 2) OpenSecurity("jj", rp[0], rp[1], "fund", "场外基金", 0);
                return true;
            }
            if (action == "recovery_open")
            {
                if (recoveryConfig == null) recoveryConfig = RecoveryService.LoadOrInit(pstate, planConfig == null ? 0 : planConfig.cash);
                RecoveryPlan rp = GetRecoveryPlan();
                using (RecoveryPlanDialog dlg = new RecoveryPlanDialog(recoveryConfig, rp, palette))
                {
                    if (dlg.ShowDialog(this) == DialogResult.Retry)
                    {
                        recoveryConfig = RecoveryService.Reset(pstate, planConfig == null ? 0 : planConfig.cash);
                        Invalidate();
                        ShowToast("已按当前资产与可用现金重置回本起点");
                    }
                }
                return true;
            }
            if (action == "plan_clear")
            {
                bool confirmed = ConfirmDialog.Ask(this, config, "清空历史操作订单",
                    "清空全部历史操作单、修订账本与审计日志，不改规则、持仓与缓存。\n清空后需手动点「重新计算」。\n\n确认清空？",
                    "确认清空", true);
                if (confirmed)
                {
                    int n = PlanStore.ClearHistory();
                    planResult = null;
                    planChecked.Clear();
                    planLoading = false;
                    forwardStats = null;
                    forwardLoaded = false;
                    forwardError = "";
                    ShowToast("已清空历史操作单数据（删除 " + n + " 个文件）");
                    Invalidate();
                }
                return true;
            }

            if (action == "plan_tab")
            {
                if (tag == "today" || tag == "signals" || tag == "backtest")
                {
                    planTab = tag; scrollY = 0;
                    if (tag == "today") { if (planResult == null && !planLoading) StartPlanBuild(false); }
                    else if (tag == "signals") { if (scanList.Count == 0 && !scanLoading) StartScan(false); }
                    else if (tag == "backtest") { if (backtestResult == null && !backtestLoading) StartBacktest(false); }
                    Invalidate();
                }
                return true;
            }
            if (action == "plan_history")
            {
                using (PlanHistoryDialog dlg = new PlanHistoryDialog(config)) dlg.ShowDialog(this);
                return true;
            }
            if (action == "plan_recalc") { StartPlanBuild(true); ShowToast("正在重算今日操作单…"); return true; }
            if (action == "plan_ann") { StartAnnouncementRefresh(true); return true; }
            if (action == "plan_dca")
            {
                V22EnsureInit();
                using (DcaDialog dlg = new DcaDialog(config, portfolio, planConfig, delegate { AfterPortfolioChange(); StartPlanBuild(false); }))
                    dlg.ShowDialog(this);
                V22EnsureInit();
                Invalidate();
                return true;
            }
            if (action == "plan_rules")
            {
                V22EnsureInit();
                using (PlanRulesDialog dlg = new PlanRulesDialog(planConfig, portfolio, pstate, palette))
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK && dlg.Config != null)
                    {
                        planConfig = dlg.Config;
                        PlanStore.SaveConfig(planConfig);
                        StartPlanBuild(true);
                        ShowToast("规则已保存，正在重算操作单");
                    }
                }
                return true;
            }
            if (action == "plan_copy")
            {
                if (planResult == null) { StartPlanBuild(false); ShowToast("正在生成操作单，请稍后再复制"); return true; }
                try { Clipboard.SetText(PlanText.Build(planResult)); ShowToast("今日操作单已复制（含金额与费用）"); }
                catch (Exception ex) { ShowToast("复制失败：" + ex.Message); }
                return true;
            }
            if (action == "plan_check")
            {
                if (planResult == null) return true;
                if (planChecked.Contains(tag)) planChecked.Remove(tag); else planChecked.Add(tag);
                foreach (PlanOrder o in planResult.orders) if (o.id == tag) o._checked = planChecked.Contains(tag);
                PlanStore.SaveChecked(planResult.date, planChecked);
                Invalidate();
                return true;
            }
            if (action == "plan_exec")
            {
                if (planResult == null) return true;
                PlanOrder target = null;
                foreach (PlanOrder o in planResult.orders) if (o.id == tag) target = o;
                if (target != null) V22OpenPlanTrade(target);
                return true;
            }
            if (action == "plan_scan") { StartScan(true); ShowToast("正在扫描信号…"); return true; }
            if (action == "plan_bt")
            {
                if (tag == "趋势波段" || tag == "20日突破" || tag == "回踩均线")
                {
                    backtestStrategy = tag; StartBacktest(true); scrollY = 0; Invalidate();
                }
                return true;
            }
            if (action == "plan_bt_fee")
            {
                backtestFeeMode = backtestFeeMode == "fund" ? "simple" : "fund";
                StartBacktest(true); scrollY = 0; Invalidate();
                return true;
            }
            return false;
        }

        void V22OpenPlanTrade(PlanOrder o)
        {
            if (o == null || o.status != "ok") return;
            PortfolioFund f = PortfolioStore.FindFund(portfolio, o.code);
            if (f == null) { ShowToast("持仓中未找到该基金"); return; }
            double amt = (double)o.amount;
            string presetNote = "";
            if (o.side == "sell")
            {
                if (o.stopKind == "takeProfit") presetNote = "计划卖出·止盈";
                else if (o.stopKind == "trailing") presetNote = "计划卖出·移动止盈";
                else if (o.stopKind == "timeStop") presetNote = "计划卖出·时间止损";
                else if (o.stopKind == "atrStop") presetNote = "计划卖出·ATR止损";
                else if (o.stopKind == "stop") presetNote = "计划卖出·止损";
                else presetNote = "计划再平衡卖出";
            }
            else if (o.side == "buy") presetNote = string.IsNullOrEmpty(o.batchNote) ? "计划买入" : ("计划买入·" + o.batchNote);
            using (FundTradeDialog dlg = new FundTradeDialog(config, portfolio, o.code, f.name, o.side, amt, null, presetNote))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    bool tpChanged = false;
                    if (planConfig != null && o.takeProfitTier > 0)
                    {
                        if (planConfig.takeProfitDone == null) planConfig.takeProfitDone = new Dictionary<string, int>();
                        int mask;
                        planConfig.takeProfitDone.TryGetValue(o.code, out mask);
                        if (o.takeProfitTier == 1) mask |= 1;
                        else if (o.takeProfitTier == 2) mask |= 2;
                        else if (o.takeProfitTier == 3) mask |= 3;
                        planConfig.takeProfitDone[o.code] = mask;
                        tpChanged = true;
                    }
                    planChecked.Add(o.id); o._checked = true;
                    if (planResult != null)
                    {
                        PlanStore.SaveChecked(planResult.date, planChecked);
                        PlanStore.MarkSubmitted(planResult.date, o.id);
                        planResult.submittedAt = PlanStore.SubmittedAt(planResult.date);
                    }
                    AfterPortfolioChange();
                    if (planConfig != null)
                    {
                        FundPosition tpAfter = PortfolioStore.GetPosition(pstate, o.code);
                        if ((tpAfter == null || tpAfter.amount <= 0.005) && planConfig.takeProfitDone != null && planConfig.takeProfitDone.Remove(o.code)) tpChanged = true;
                        if (tpChanged) PlanStore.SaveConfig(planConfig);
                    }
                    ShowToast("交易已记录；已提交订单锁定，今日自动重算不覆盖");
                    StartPlanBuild(false);
                }
            }
        }

        // ======================= risks =======================

        RiskSummary V22BuildRiskNow(bool force)
        {
            Dictionary<string, KlineSeries> proxies = new Dictionary<string, KlineSeries>();
            List<KeyValuePair<string, List<Bar>>> series = new List<KeyValuePair<string, List<Bar>>>();
            if (pstate != null)
            {
                foreach (PortfolioFund f in pstate.ActiveFunds)
                {
                    string m, c, label;
                    if (!KlineService.ResolveFundProxy(f, out m, out c, out label)) continue;
                    KlineSeries ks;
                    if (!proxies.TryGetValue(m + c, out ks))
                    {
                        try { ks = KlineService.LoadOrFetch(m, c, "etf", "day", 160, force); } catch { ks = null; }
                        proxies[m + c] = ks;
                    }
                    if (ks != null && ks.ok && ks.bars != null && ks.bars.Count >= 25) series.Add(new KeyValuePair<string, List<Bar>>(f.code, ks.bars));
                }
            }
            double overlap;
            LookthroughEngine.Build(pstate, holdingsCache, out overlap);
            RiskSummary rs = Quant.PortfolioRisk(pstate, series);
            if (rs.ok) rs.overlapExposure = overlap;
            return rs;
        }

        void V22EnsureRiskSync()
        {
            try { riskSummary = V22BuildRiskNow(false); } catch (Exception ex) { riskSummary = new RiskSummary(); riskSummary.ok = false; riskSummary.error = ex.Message; }
            riskLoading = false;
        }

        void StartRiskBuild(bool force)
        {
            if (riskLoading) return;
            int seq = ++riskSeq; riskLoading = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                RiskSummary rs = null;
                try { rs = V22BuildRiskNow(force); } catch (Exception ex) { rs = new RiskSummary(); rs.ok = false; rs.error = ex.Message; }
                V22Post(delegate
                {
                    if (seq != riskSeq || closing) return;
                    riskSummary = rs; riskLoading = false; Invalidate();
                });
            });
        }

        // ======================= holdings extra: look-through + risk =======================

        float V22DrawHoldingsExtra(Graphics g, Palette p, float x, float y, float w)
        {
            V22EnsureInit();
            if (riskSummary == null && !riskLoading && IsHandleCreated && !curOffscreen) StartRiskBuild(false);
            float gap = 14f;
            float lw = (float)Math.Floor((w - gap) * 0.54f);
            float rw = w - lw - gap;
            float h = 318f;
            DrawKit.Card(g, p, x, y, lw, h);
            DrawKit.Card(g, p, x + lw + gap, y, rw, h);
            double overlap;
            List<LookStock> look = LookthroughEngine.Build(pstate, holdingsCache, out overlap);
            DrawKit.Left(g, "穿透持仓汇总", f15b, p.ink, x + 18, y + 12, 130, 24, false);
            DrawKit.Right(g, "多基金重叠敞口 " + Num(overlap, "F2") + "%", f11, p.muted, x + lw - 190, y + 14, 172, 20, true);
            DrawKit.Left(g, "股票", f10, p.muted, x + 18, y + 38, 140, 16, false);
            DrawKit.Right(g, "占组合穿透", f10, p.muted, x + lw - 200, y + 38, 74, 16, false);
            DrawKit.Right(g, "基金数", f10, p.muted, x + lw - 118, y + 38, 40, 16, false);
            DrawKit.Left(g, "持有基金", f10, p.muted, x + lw - 72, y + 38, 58, 16, false);
            if (look == null || look.Count == 0)
            {
                DrawKit.Left(g, "暂无穿透数据（需刷新前十大持仓）", f11, p.muted, x + 18, y + 76, lw - 36, 20, true);
            }
            else
            {
                for (int i = 0; i < look.Count && i < 8; i++)
                {
                    LookStock ls = look[i];
                    float ry = y + 58 + i * 29;
                    bool hov = hoverKey == ("open_security|" + StockMarketFor(ls.code) + "|" + ls.code + "|" + ls.name + "|stock|A股|2");
                    if (hov) DrawKit.FillRound(g, new RectangleF(x + 10, ry, lw - 20, 27), 8, p.soft);
                    DrawKit.Left(g, ls.name, f12b, p.ink, x + 18, ry, 112, 27, true);
                    DrawKit.Left(g, ls.code, f10, p.muted, x + 132, ry, 52, 27, false);
                    DrawKit.Right(g, ls.exposure.ToString("F2", CultureInfo.InvariantCulture) + "%", f12b, p.accent, x + lw - 200, ry, 74, 27, false);
                    DrawKit.Right(g, ls.fundCount.ToString(CultureInfo.InvariantCulture), f11, p.ink2, x + lw - 118, ry, 40, 27, false);
                    DrawKit.Left(g, ls.funds, f10, p.muted, x + lw - 72, ry, 62, 27, true);
                    string mk = StockMarketFor(ls.code);
                    if (mk != null) AddHit(x + 10, ry, lw - 20, 27, "open_security", mk + "|" + ls.code + "|" + ls.name + "|stock|A股|2");
                }
                DrawKit.Left(g, "点击股票查看K线与信号", f10, p.muted, x + 18, y + h - 26, lw - 36, 18, true);
            }

            float rx = x + lw + gap;
            DrawKit.Left(g, "组合风险与集中度", f15b, p.ink, rx + 18, y + 12, 170, 24, false);
            DrawBtn(g, p, "重新评估", rx + rw - 18 - 74, y + 10, 74, 26, "ghost", "risk_refresh", "");
            if (riskSummary == null || riskLoading)
            {
                DrawKit.Left(g, "正在按持仓权重与场内代理K线估算风险…", f12, p.muted, rx + 18, y + 80, rw - 36, 20, true);
                return y + h;
            }
            if (!riskSummary.ok)
            {
                DrawKit.Left(g, string.IsNullOrEmpty(riskSummary.error) ? "暂无足够数据" : riskSummary.error, f12, p.muted, rx + 18, y + 80, rw - 36, 20, true);
                return y + h;
            }
            string[,] cells = new string[8, 2];
            cells[0, 0] = "最大回撤"; cells[0, 1] = PctText(riskSummary.maxDrawdown);
            cells[1, 0] = "年化波动"; cells[1, 1] = riskSummary.annVol.ToString("F2", CultureInfo.InvariantCulture) + "%";
            cells[2, 0] = "年化收益（代理）"; cells[2, 1] = PctText(riskSummary.annReturn);
            cells[3, 0] = "夏普比率（rf 1.5%）"; cells[3, 1] = Num(riskSummary.sharpe, "F2");
            cells[4, 0] = "单一最大权重"; cells[4, 1] = riskSummary.concentration.ToString("F2", CultureInfo.InvariantCulture) + "%";
            cells[5, 0] = "前五集中度"; cells[5, 1] = riskSummary.top5.ToString("F2", CultureInfo.InvariantCulture) + "%";
            cells[6, 0] = "多基金重叠敞口"; cells[6, 1] = Num(riskSummary.overlapExposure, "F2") + "%";
            cells[7, 0] = "估算样本"; cells[7, 1] = riskSummary.days + " 个交易日";
            float cw2 = (rw - 36 - 10) / 2f;
            for (int i = 0; i < 8; i++)
            {
                float px = rx + 18 + (i % 2) * (cw2 + 10);
                float py = y + 48 + (i / 2) * 30;
                DrawKit.Left(g, cells[i, 0], f11, p.muted, px, py, cw2 - 70, 22, true);
                DrawKit.Right(g, cells[i, 1], f13b, p.ink, px + cw2 - 80, py, 80, 22, true);
            }
            DrawKit.Left(g, "按持仓权重 × 代理K线近120日估算，非实盘净值。", f10, p.muted, rx + 18, y + h - 28, rw - 36, 18, true);
            return y + h;
        }

        static string StockMarketFor(string code)
        {
            code = (code ?? "").Trim();
            if (code.Length != 6) return null;
            foreach (char ch in code) if (ch < '0' || ch > '9') return null;
            if (code.StartsWith("6")) return "sh";
            if (code.StartsWith("0") || code.StartsWith("3")) return "sz";
            if (code.StartsWith("4") || code.StartsWith("8") || code.StartsWith("9")) return "bj";
            return null;
        }

        // ======================= quotes page v2.2 =======================

        static string V22Safe(double v, string fmt)
        {
            if (!Ok(v)) return "—";
            return v.ToString(fmt, CultureInfo.InvariantCulture);
        }

        void V22DrawSmallTab(Graphics g, Palette p, string label, float x, float y, float w, float h, bool active, string action, string tag)
        {
            bool hov = hoverKey == (action + "|" + tag);
            Color bg = active ? p.accentSoft : (hov ? p.soft : Color.Transparent);
            DrawKit.FillRound(g, new RectangleF(x, y, w, h), 8, bg);
            DrawKit.Center(g, label, active ? f12b : f12, active ? p.accent : p.ink2, x, y, w, h, false);
            AddHit(x, y, w, h, action, tag);
        }

        float V22DrawQuotes(Graphics g, Palette p, float cx, float cy, float cw, float ch, bool offscreen)
        {
            V22EnsureInit();
            if (macroList.Count == 0 && !macroLoading && IsHandleCreated && !curOffscreen) StartMacroFetch();
            float leftW = QuotesLeftWidth(cw);
            float gap = 14f;
            float rightW = cw - leftW - gap;
            float hx = 0, rx = cx + leftW + gap;
            float rh = 1120f;
            float topY = cy;
            // ---------- left list card ----------
            int shown = quoteQuery.Length > 0 ? Math.Min(8, searchResults.Count) : 0;
            float listY = cy + 66f;
            float searchH = 0f;
            if (quoteQuery.Length > 0)
            {
                searchH = 24f + Math.Max(1, searchLoading ? 1 : shown) * 48f + 16f + (searchResults.Count > 8 && !searchLoading ? 18f : 0f);
            }
            float tabsY = listY + searchH;
            float rowsStart = tabsY + 38f;
            int rowCount = quoteListTab == "holdings" ? pstate.ActiveFunds.Count : (quoteListTab == "us" ? Math.Max(1, usList.Count) : Math.Min(14, watchlist.Count));
            float needLeft = (rowsStart - cy) + Math.Max(1, rowCount) * 46f + 14f;
            float leftH = Math.Max(714f, needLeft);
            DrawKit.Card(g, p, cx, cy, leftW, leftH);
            RectangleF sr = new RectangleF(cx + 16, cy + 16, leftW - 32, 38);
            bool focused = !offscreen && searchBox != null && searchBox.Focused;
            DrawKit.FillRound(g, sr, 12, p.soft);
            DrawKit.StrokeRound(g, new RectangleF(sr.X + 0.5f, sr.Y + 0.5f, sr.Width - 1, sr.Height - 1), 12, focused ? p.accent : p.line, focused ? 1.5f : 1f);
            using (Pen pen = new Pen(p.muted, 1.5f))
            {
                g.DrawEllipse(pen, sr.X + 14, sr.Y + 11, 11, 11);
                g.DrawLine(pen, sr.X + 23, sr.Y + 20, sr.X + 29, sr.Y + 26);
            }
            if (offscreen)
            {
                string shownTxt = string.IsNullOrEmpty(quoteQuery) ? "搜索 A股 / ETF / 基金 / 美股" : quoteQuery;
                DrawKit.Left(g, shownTxt, f14, string.IsNullOrEmpty(quoteQuery) ? p.muted : p.ink, sr.X + 40, sr.Y, sr.Width - 50, sr.Height, true);
            }
            AddHit(sr.X, sr.Y, sr.Width, sr.Height, "focus_search", "");

            float y = listY;
            if (quoteQuery.Length > 0)
            {
                DrawKit.Left(g, "搜索结果", f12, p.muted, cx + 18, y, 100, 20, false);
                DrawKit.Right(g, searchLoading ? "搜索中…" : ("共 " + searchResults.Count + " 项"), f11, p.muted, cx + leftW - 114, y, 98, 20, true);
                y += 24;
                if (searchLoading) { DrawKit.Left(g, "搜索中…", f12, p.muted, cx + 22, y + 10, leftW - 44, 22, false); y += 48; }
                else if (searchResults.Count == 0) { DrawKit.Left(g, "未找到匹配结果", f12, p.muted, cx + 22, y + 10, leftW - 44, 22, false); y += 48; }
                else
                {
                    for (int i = 0; i < shown; i++)
                    {
                        SearchItem it = searchResults[i];
                        float ry = y + i * 48;
                        RectangleF rr = new RectangleF(cx + 10, ry, leftW - 20, 46);
                        bool sel = activeItem != null && activeItem.code == it.code && activeItem.market == it.market;
                        if (sel) DrawKit.FillRound(g, rr, 10, p.accentSoft);
                        else if (hoverKey == ("select_search|" + i)) DrawKit.FillRound(g, rr, 10, p.soft);
                        DrawKit.Left(g, it.name, f13b, sel ? p.accent : p.ink, cx + 18, ry + 4, leftW - 96, 20, true);
                        DrawKit.Left(g, it.code + " · " + it.typeLabel, f11, p.muted, cx + 18, ry + 23, leftW - 96, 17, true);
                        if (IsWatched(it.market, it.code)) { float pw = PillWidth(g, "自选"); DrawPill(g, p, "自选", p.muted, p.soft, cx + leftW - 16 - pw, ry + 12, 22); }
                        AddHit(cx + 10, ry, leftW - 20, 46, "select_search", i.ToString());
                    }
                    y += shown * 48;
                    if (searchResults.Count > 8) { DrawKit.Left(g, "输入更精确关键词可缩小范围", f10, p.muted, cx + 18, y + 1, leftW - 36, 16, false); y += 18; }
                }
                y += 8;
            }
            // tabs 自选 / 持仓 / 美股
            tabsY = y;
            float tabW = (leftW - 36 - 16) / 3f;
            V22DrawSmallTab(g, p, "自选 " + watchlist.Count, cx + 18, tabsY, tabW, 28, quoteListTab == "watch", "quote_tab", "watch");
            V22DrawSmallTab(g, p, "持仓 " + pstate.ActiveFunds.Count, cx + 18 + tabW + 8, tabsY, tabW, 28, quoteListTab == "holdings", "quote_tab", "holdings");
            V22DrawSmallTab(g, p, "美股 " + usList.Count, cx + 18 + (tabW + 8) * 2, tabsY, tabW, 28, quoteListTab == "us", "quote_tab", "us");
            rowsStart = tabsY + 38f;
            y = rowsStart;
            if (quoteListTab == "us")
            {
                if (usList.Count == 0)
                {
                    DrawKit.Left(g, usLoading ? "正在加载美股行情…" : "点击刷新美股行情", f12, p.muted, cx + 22, y + 8, leftW - 44, 22, false);
                    AddHit(cx + 10, y, leftW - 20, 40, "quote_tab", "us");
                    StartUsFetch();
                }
                for (int i = 0; i < usList.Count; i++)
                {
                    UsQuote u = usList[i];
                    float ry = y + i * 46;
                    RectangleF rr = new RectangleF(cx + 10, ry, leftW - 20, 44);
                    bool sel = activeItem != null && activeItem.market == "us" && activeItem.code == u.code;
                    if (sel) DrawKit.FillRound(g, rr, 10, p.accentSoft);
                    else if (hoverKey == ("select_us|" + u.code)) DrawKit.FillRound(g, rr, 10, p.soft);
                    DrawKit.Left(g, u.name, f13b, sel ? p.accent : p.ink, cx + 18, ry + 2, leftW - 108, 20, true);
                    DrawKit.Left(g, u.code + " · " + (u.kind == "index" ? "美股指数" : "美股"), f11, p.muted, cx + 18, ry + 22, leftW - 108, 17, true);
                    if (Ok(u.pct))
                    {
                        float pw = 62f;
                        Color pc = UpDownColor(p, u.pct);
                        Color pbg = Math.Abs(u.pct) < 0.0001 ? p.soft : (u.pct > 0 ? p.riseSoft : p.fallSoft);
                        DrawKit.FillRound(g, new RectangleF(cx + leftW - 18 - pw, ry + 11, pw, 22), 11, pbg);
                        DrawKit.Center(g, PctText(u.pct), f11b, pc, cx + leftW - 18 - pw, ry + 11, pw, 22, false);
                    }
                    AddHit(cx + 10, ry, leftW - 20, 44, "select_us", u.code);
                }
            }
            else if (quoteListTab == "holdings")
            {
                if (pstate.ActiveFunds.Count == 0)
                    DrawKit.Left(g, "暂无持仓基金", f12, p.muted, cx + 22, y + 8, leftW - 44, 22, false);
                for (int i = 0; i < pstate.ActiveFunds.Count; i++)
                {
                    PortfolioFund f = pstate.ActiveFunds[i];
                    FundRow fr = FindFundRow(f.code);
                    float ry = y + i * 46;
                    RectangleF rr = new RectangleF(cx + 10, ry, leftW - 20, 44);
                    bool sel = activeItem != null && activeItem.code == f.code && activeSource == "hold";
                    if (sel) DrawKit.FillRound(g, rr, 10, p.accentSoft);
                    else if (hoverKey == ("select_hold|" + f.code)) DrawKit.FillRound(g, rr, 10, p.soft);
                    DrawKit.Left(g, f.name, f13b, sel ? p.accent : p.ink, cx + 18, ry + 2, leftW - 120, 20, true);
                    FundPosition fp = PortfolioStore.GetPosition(pstate, f.code);
                    DrawKit.Left(g, f.code + " · ¥" + (fp == null ? "0" : fp.amount.ToString("N2", CultureInfo.InvariantCulture)), f11, p.muted, cx + 18, ry + 22, leftW - 120, 17, true);
                    double pct = fr == null ? double.NaN : fr.pct;
                    if (Ok(pct))
                    {
                        float pw = 62f;
                        Color pc = UpDownColor(p, pct);
                        Color pbg = Math.Abs(pct) < 0.0001 ? p.soft : (pct > 0 ? p.riseSoft : p.fallSoft);
                        DrawKit.FillRound(g, new RectangleF(cx + leftW - 18 - pw, ry + 11, pw, 22), 11, pbg);
                        DrawKit.Center(g, PctText(pct), f11b, pc, cx + leftW - 18 - pw, ry + 11, pw, 22, false);
                    }
                    AddHit(cx + 10, ry, leftW - 20, 44, "select_hold", f.code);
                }
            }
            else
            {
                if (watchlist.Count == 0)
                    DrawKit.Left(g, "还没有自选 · 搜索后点击「＋自选」", f12, p.muted, cx + 22, y + 8, leftW - 44, 22, true);
                int wc = Math.Min(14, watchlist.Count);
                for (int i = 0; i < wc; i++)
                {
                    WatchItem wi = watchlist[i];
                    float ry = y + i * 46;
                    RectangleF rr = new RectangleF(cx + 10, ry, leftW - 20, 44);
                    bool sel = activeItem != null && activeItem.code == wi.code && activeItem.market == wi.market;
                    if (sel) DrawKit.FillRound(g, rr, 10, p.accentSoft);
                    else if (hoverKey == ("select_watch|" + i)) DrawKit.FillRound(g, rr, 10, p.soft);
                    DrawKit.Left(g, wi.name, f13b, sel ? p.accent : p.ink, cx + 18, ry + 2, leftW - 94, 20, true);
                    DrawKit.Left(g, wi.code + " · " + wi.typeLabel, f11, p.muted, cx + 18, ry + 22, leftW - 94, 17, true);
                    AddHit(cx + 10, ry, leftW - 54, 44, "select_watch", i.ToString());
                    DrawBtn(g, p, "×", cx + leftW - 42, ry + 11, 24, 22, "ghost", "watch_remove", i.ToString());
                }
            }

            // ---------- right detail card ----------
            DrawKit.Card(g, p, rx, topY, rightW, rh);
            if (activeItem == null)
            {
                DrawKit.Center(g, "搜索或从左侧选择一只标的", f16b, p.ink2, rx, topY + 260, rightW, 30, false);
                DrawKit.Center(g, "A股 · ETF · 指数 · 场外基金", f12, p.muted, rx, topY + 300, rightW, 24, true);
                return cy + Math.Max(leftH, rh) + 74f;
            }
            hx = rx + 20f;
            float innerW = rightW - 40f;
            string nm = activeQuote != null && activeQuote.ok && !string.IsNullOrEmpty(activeQuote.name) ? activeQuote.name : activeItem.name;
            bool watched = IsWatched(activeItem.market, activeItem.code);
            bool isFund = activeItem.kind == "fund";
            PortfolioFund pf = isFund ? PortfolioStore.FindFund(portfolio, activeItem.code) : null;
            FundPosition ppos = pf == null ? null : PortfolioStore.GetPosition(pstate, pf.code);
            bool held = pf != null && !pf.archived && ppos != null && ppos.amount > 0.005;

            float btnX = rx + rightW - 20f;
            if (activeSource == "link")
            {
                btnX -= 64f;
                DrawBtn(g, p, "← 返回", btnX, topY + 16, 64, 30, "soft", "quote_back", "");
                btnX -= 8f;
            }
            float ww = 74f;
            btnX -= ww;
            DrawBtn(g, p, watched ? "已自选" : "＋ 自选", btnX, topY + 16, ww, 30, watched ? "soft" : "ghost", "watch_toggle", activeItem.code);
            if (isFund)
            {
                btnX -= 8f; float fw = 84f; btnX -= fw;
                DrawBtn(g, p, held ? "查看持仓" : "加入持仓", btnX, topY + 16, fw, 30, held ? "soft" : "accent", held ? "quote_goto_holdings" : "quote_add_fund", activeItem.code);
            }
            DrawKit.Left(g, nm, f20b, p.ink, hx, topY + 14, Math.Max(100, btnX - hx - 10), 32, true);
            string sub = activeItem.code + " · " + activeItem.typeLabel + " · " + activeItem.market.ToUpperInvariant();
            if (activeQuote != null && activeQuote.ok && !string.IsNullOrEmpty(activeQuote.source)) sub += " · " + activeQuote.source;
            DrawKit.Left(g, sub, f11, p.muted, hx, topY + 48, innerW, 18, true);

            // price block
            float py = topY + 76f;
            if (activeQuoteLoading)
            {
                DrawKit.Left(g, "加载行情…", f14, p.muted, hx, py + 20, innerW, 24, false);
            }
            else if (activeQuote == null || !activeQuote.ok)
            {
                DrawKit.Left(g, "—", f42b, p.muted, hx, py, 200, 54, false);
                DrawKit.Left(g, activeQuote == null ? "未获取到行情" : ("获取失败：" + activeQuote.error), f12, p.muted, hx, py + 58, innerW, 20, true);
            }
            else
            {
                QuoteDetail q = activeQuote;
                double pct = q.pct;
                Color pcol = UpDownColor(p, pct);
                string clock = q.statusText + "  " + q.timeText;
                DrawKit.Right(g, clock, f11, p.muted, rx + rightW - 250, py + 4, 230, 18, true);
                if (isFund)
                {
                    DrawKit.Left(g, Num(q.nav, "F4"), f42b, p.ink, hx, py, 220, 54, false);
                    DrawPill(g, p, PctText(pct), pcol, pct > 0.0001 ? p.riseSoft : (pct < -0.0001 ? p.fallSoft : p.soft), hx + 214, py + 14, 28);
                    DrawKit.Left(g, Signed(q.change, 4), f13b, pcol, hx + 214, py + 44, 120, 20, false);
                    string navInfo = "净值日期 " + (string.IsNullOrEmpty(q.navDate) ? "—" : q.navDate) + " · 前净值 " + Num(q.prevClose, "F4");
                    FundRow fr = FindFundRow(activeItem.code);
                    if (fr != null) navInfo += " · 盘中估算 " + PctText(fr.pct);
                    DrawKit.Left(g, navInfo, f12, p.ink2, hx, py + 58, innerW, 20, true);
                }
                else
                {
                    DrawKit.Left(g, Num(q.price, "F2"), f42b, p.ink, hx, py, 220, 54, false);
                    DrawPill(g, p, PctText(pct), pcol, pct > 0.0001 ? p.riseSoft : (pct < -0.0001 ? p.fallSoft : p.soft), hx + 220, py + 14, 28);
                    DrawKit.Left(g, Signed(q.change, 2), f13b, pcol, hx + 220, py + 44, 120, 20, false);
                    string line = "昨收 " + Num(q.prevClose, "F2") + " · 今开 " + Num(q.open, "F2") + " · 最高 " + Num(q.high, "F2") + " · 最低 " + Num(q.low, "F2");
                    DrawKit.Left(g, line, f12, p.ink2, hx, py + 58, innerW, 20, true);
                }
            }

            // chart header：第1行标题+穿透标签+质量徽标；第2行周期/缩放+均线；第3行副图+实时状态；第4行图例
            float chartY = topY + 160f;
            DrawKit.HLine(g, p.line, hx, chartY - 8, hx + innerW);
            DrawKit.Left(g, "K线图 · " + KlineService.PeriodLabel(klinePeriod), f13b, p.ink, hx, chartY, 104, 24, false);
            Color kqCol = p.muted;
            string kqText = "";
            if (klineSeries != null && klineSeries.ok)
            {
                int bc = klineSeries.bars == null ? 0 : klineSeries.bars.Count;
                if (klineSeries.qualityLevel == "WARN") { kqText = "WARN · " + bc + "根"; kqCol = p.warn; }
                else { kqText = "PASS · " + bc + "根"; kqCol = p.rise; }
            }
            else if (klineSeries != null && !klineSeries.ok && !klineLoading)
            {
                kqText = "FAIL"; kqCol = p.fall;
            }
            if (kqText.Length > 0)
                DrawKit.Right(g, kqText, f10, kqCol, hx + innerW - 128f, chartY, 128f, 24, true);
            if (isFund && !string.IsNullOrEmpty(klineProxyLabel))
            {
                float proxyW = innerW - 104f - 132f;
                if (proxyW > 80f) DrawKit.Left(g, "场内穿透：" + klineProxyLabel.Replace("（代理）", ""), f10, p.muted, hx + 104f, chartY, proxyW, 24, true);
            }
            float row2Y = chartY + 27f;
            string[] periods = { "min", "m1", "m5", "m15", "m30", "m60", "day", "week", "month" };
            string[] plabels = { "分时", "1分", "5分", "15分", "30分", "60分", "日K", "周K", "月K" };
            float tw = 32f;
            float pX = hx;
            for (int i = 0; i < periods.Length; i++)
            {
                if (activeItem.market == "us" && KlineService.IsIntradayPeriod(periods[i])) continue;
                V22DrawSmallTab(g, p, plabels[i], pX, row2Y, tw - 2, 24, klinePeriod == periods[i], "kline_period", periods[i]);
                pX += tw;
            }
            if (klinePeriod != "min" && klineSeries != null && klineSeries.ok && klineSeries.bars != null && klineSeries.bars.Count > 0)
            {
                bool allShown = klineCount >= Math.Min(KlineService.MaxHistoryBars, klineSeries.bars.Count);
                pX += 4f;
                V22DrawSmallTab(g, p, "全部", pX, row2Y, 36, 24, allShown, "kline_all", "all");
            }
            float maX = hx + innerW;
            if (klinePeriod != "min")
            {
                string[] mas = { "boll", "ma" }; string[] mlabels = { "BOLL", "MA" }; float mw = 38f;
                for (int i = 0; i < mas.Length; i++)
                {
                    maX -= mw;
                    V22DrawSmallTab(g, p, mlabels[i], maX, row2Y, mw - 2, 24, klineMaMode == mas[i], "kline_ma", mas[i]);
                }
            }
            // sub tabs + 实时状态
            float subTabY = chartY + 55f;
            string[] subs = { "vol", "macd", "kdj", "rsi" }; string[] sl = { "成交量", "MACD", "KDJ", "RSI" };
            for (int i = 0; i < subs.Length; i++)
                V22DrawSmallTab(g, p, sl[i], hx + i * 54f, subTabY, 52, 24, klineSub == subs[i], "kline_sub", subs[i]);

            string liveText = "";
            Color liveCol = p.muted;
            if (klineLoading) { liveText = "K线加载中…"; }
            else if (klineSeries == null) { liveText = "滚轮缩放 · 拖动平移"; }
            else if (!klineSeries.ok) { liveText = "数据异常 · 已阻断显示"; liveCol = p.fall; }
            else if (activeItem.market == "us")
            {
                liveText = "已加载 " + klineSeries.bars.Count + " 根 · 更新 " + klineSeries.fetchedAtText;
            }
            else if (klinePeriod == "day" || KlineService.IsIntradayPeriod(klinePeriod))
            {
                bool trading = KlineService.IsTradingTime(DateTime.Now);
                if (V22KlineLivePolling())
                {
                    int sec = KlineService.IsIntradayPeriod(klinePeriod) ? 5 : 30;
                    liveText = "实时 " + sec + "秒 · 更新 " + klineSeries.fetchedAtText;
                    liveCol = p.rise;
                }
                else
                {
                    liveText = (trading ? "待刷新" : "非交易时段") + " · 更新 " + klineSeries.fetchedAtText;
                }
            }
            else
            {
                liveText = "已加载 " + klineSeries.bars.Count + " 根 · 更新 " + klineSeries.fetchedAtText;
            }
            if (klineSeries != null && klineSeries.ok && klineSeries.qualityLevel == "WARN" && !string.IsNullOrEmpty(klineSeries.qualityNote))
            {
                liveText = "WARN · " + klineSeries.qualityNote;
                liveCol = p.warn;
            }
            if (liveText.Length > 0)
                DrawKit.Right(g, liveText, f10, liveCol, hx + innerW - 260f, subTabY, 256f, 24, true);

            // legend（整行展示 OHLC + 涨跌 + 量，质量/休眠提示见上方徽标与实时状态）
            float legendY = chartY + 83f;
            string legend = "—";
            if (klineSeries != null && klineSeries.ok && klineSeries.bars != null && klineSeries.bars.Count > 0)
            {
                int li = klineHoverIdx >= 0 && klineHoverIdx < klineSeries.bars.Count ? klineHoverIdx : klineSeries.bars.Count - 1;
                Bar hb = klineSeries.bars[li];
                string dt = hb.date ?? "";
                if (dt.Length > 16) dt = dt.Substring(0, 16);
                legend = dt + "  开 " + Num(hb.open, "F2") + "  高 " + Num(hb.high, "F2") + "  低 " + Num(hb.low, "F2") + "  收 " + Num(hb.close, "F2") + "  " + PctText(hb.pct) + "  量 " + V22FmtVol(hb.volume);
            }
            DrawKit.Left(g, legend, f11, p.ink2, hx, legendY, innerW, 18, true);

            // chart rect
            RectangleF chartRect = new RectangleF(hx, legendY + 20f, innerW, 244f);
            V22DrawKlineChart(g, p, chartRect, klineSeries);

            // data grid
            float gy = chartRect.Bottom + 16f;
            DrawKit.Left(g, "关键数据", f13b, p.ink, hx, gy, 100, 22, false);
            gy += 28f;
            List<string> labs = new List<string>();
            List<string> vals = new List<string>();
            if (isFund)
            {
                QuoteDetail q = activeQuote;
                FundRow fr = FindFundRow(activeItem.code);
                labs.AddRange(new string[] { "最新净值", "净值日期", "前净值", "盘中估算", "估算收益", "持仓金额", "持有收益", "持有收益率", "对应ETF", "场内穿透K线", "数据来源", "估值依据" });
                double estPct = fr == null ? double.NaN : fr.pct;
                double amt = ppos == null ? 0 : ppos.amount;
                double hp = ppos == null ? 0 : ppos.holdingProfit;
                vals.Add(q == null ? "—" : Num(q.nav, "F4"));
                vals.Add(q == null || string.IsNullOrEmpty(q.navDate) ? "—" : q.navDate);
                vals.Add(q == null ? "—" : Num(q.prevClose, "F4"));
                vals.Add(PctText(estPct));
                vals.Add(Ok(estPct) && ppos != null ? Signed(amt * estPct / 100.0, 2) : "—");
                vals.Add(ppos == null ? "—" : Money(amt));
                vals.Add(ppos == null ? "—" : Signed(hp, 2));
                vals.Add(ppos != null && amt - hp > 0.01 ? PctText(hp / (amt - hp) * 100.0) : "—");
                string proxyShort = (klineProxyLabel ?? "").Replace("（代理）", "").Trim();
                string etfText = (pf != null && !string.IsNullOrEmpty(pf.etfCode))
                    ? (pf.etfCode + (string.IsNullOrEmpty(pf.etfName) ? "" : " " + pf.etfName))
                    : (!string.IsNullOrEmpty(proxyShort) ? proxyShort : "—");
                vals.Add(etfText);
                vals.Add(string.IsNullOrEmpty(proxyShort) ? "—" : proxyShort);
                vals.Add(q == null ? "—" : q.source);
                vals.Add(fr == null ? "—" : BasisText(fr, pf));
            }
            else if (activeItem.market == "us")
            {
                QuoteDetail q = activeQuote;
                StockProfile sp = quoteProfile;
                labs.AddRange(new string[] { "今开", "最高", "最低", "昨收", "成交量", "成交额", "振幅", "换手率", "市盈率(TTM)", "总市值", "流通市值", "52周高", "52周低", "涨跌额", "行情源", "数据时间", "K线源", "市场", "货币", "状态" });
                vals.Add(q == null ? "—" : Num(q.open, "F2"));
                vals.Add(q == null ? "—" : Num(q.high, "F2"));
                vals.Add(q == null ? "—" : Num(q.low, "F2"));
                vals.Add(q == null ? "—" : Num(q.prevClose, "F2"));
                vals.Add(q == null || !Ok(q.volume) ? "—" : (q.volume >= 10000 ? (q.volume / 10000).ToString("F2", CultureInfo.InvariantCulture) + " 万股" : q.volume.ToString("N0", CultureInfo.InvariantCulture) + " 股"));
                vals.Add(q == null ? "—" : FmtShareAmount(q.amount));
                vals.Add(sp != null && sp.ok ? V22Safe(sp.amplitude, "F2") + "%" : "—");
                vals.Add(sp != null && sp.ok ? V22Safe(sp.turnover, "F2") + "%" : "—");
                vals.Add(sp != null && sp.ok && Ok(sp.pe) && sp.pe != 0 ? V22Safe(sp.pe, "F2") : "—");
                vals.Add(sp != null && sp.ok && Ok(sp.totalMv) && sp.totalMv > 0 ? "$" + FmtAmount(sp.totalMv) : "—");
                vals.Add(sp != null && sp.ok && Ok(sp.floatMv) && sp.floatMv > 0 ? "$" + FmtAmount(sp.floatMv) : "—");
                vals.Add(sp != null && sp.ok ? V22Safe(sp.high52, "F2") : "—");
                vals.Add(sp != null && sp.ok ? V22Safe(sp.low52, "F2") : "—");
                vals.Add(q == null ? "—" : Signed(q.change, 2));
                vals.Add(q == null ? "—" : q.source);
                vals.Add(q == null ? "—" : q.timeText);
                vals.Add(klineSeries != null && klineSeries.ok ? klineSeries.source : (klineSeries == null ? "加载中…" : (string.IsNullOrEmpty(klineSeries.error) ? "—" : klineSeries.error)));
                vals.Add("美股");
                vals.Add("USD");
                vals.Add(q == null ? "—" : q.statusText);
            }
            else
            {
                QuoteDetail q = activeQuote;
                StockProfile sp = quoteProfile;
                labs.AddRange(new string[] { "今开", "最高", "最低", "昨收", "涨停", "跌停", "成交量", "成交额", "振幅", "换手率", "量比", "市盈率(TTM)", "市净率", "总市值", "流通市值", "52周高", "52周低", "涨跌额", "行情源", "数据时间" });
                vals.Add(q == null ? "—" : Num(q.open, "F2"));
                vals.Add(q == null ? "—" : Num(q.high, "F2"));
                vals.Add(q == null ? "—" : Num(q.low, "F2"));
                vals.Add(q == null ? "—" : Num(q.prevClose, "F2"));
                vals.Add((sp != null && sp.ok && activeItem.kind != "index") ? V22Safe(sp.limitUp, "F2") : "—");
                vals.Add((sp != null && sp.ok && activeItem.kind != "index") ? V22Safe(sp.limitDown, "F2") : "—");
                vals.Add(q == null ? "—" : (Ok(q.volume) ? (q.volume >= 10000 ? (q.volume / 10000).ToString("F2", CultureInfo.InvariantCulture) + " 万手" : q.volume.ToString("N0", CultureInfo.InvariantCulture) + " 手") : "—"));
                vals.Add(q == null ? "—" : FmtShareAmount(q.amount));
                vals.Add(sp != null && sp.ok ? V22Safe(sp.amplitude, "F2") + "%" : "—");
                vals.Add(sp != null && sp.ok ? V22Safe(sp.turnover, "F2") + "%" : "—");
                vals.Add(sp != null && sp.ok ? V22Safe(sp.volRatio, "F2") : "—");
                vals.Add(sp != null && sp.ok && Ok(sp.pe) && sp.pe != 0 ? V22Safe(sp.pe, "F2") : "—");
                vals.Add(sp != null && sp.ok && Ok(sp.pb) && sp.pb != 0 ? V22Safe(sp.pb, "F2") : "—");
                vals.Add(sp != null && sp.ok && Ok(sp.totalMv) && sp.totalMv > 0 ? FmtAmount(sp.totalMv) : "—");
                vals.Add(sp != null && sp.ok && Ok(sp.floatMv) && sp.floatMv > 0 ? FmtAmount(sp.floatMv) : "—");
                vals.Add(sp != null && sp.ok ? V22Safe(sp.high52, "F2") : "—");
                vals.Add(sp != null && sp.ok ? V22Safe(sp.low52, "F2") : "—");
                vals.Add(q == null ? "—" : Signed(q.change, 2));
                vals.Add(q == null ? "—" : q.source);
                vals.Add(q == null ? "—" : q.timeText);
            }
            int cols = 4;
            labs.Add("K线源");
            vals.Add(klineSeries == null ? (klineLoading ? "加载中…" : "—") : (klineSeries.ok ? (klineSeries.source + (string.IsNullOrEmpty(klineSeries.adjust) ? "" : " · " + klineSeries.adjust)) : (string.IsNullOrEmpty(klineSeries.error) ? "—" : klineSeries.error)));
            labs.Add("K线校验");
            vals.Add(klineSeries == null ? "—" : (string.IsNullOrEmpty(klineSeries.qualityLevel) ? "—" : (klineSeries.qualityLevel + (string.IsNullOrEmpty(klineSeries.qualityNote) ? "" : " · " + klineSeries.qualityNote))));
            labs.Add("K线根数");
            vals.Add(klineSeries != null && klineSeries.ok && klineSeries.bars != null ? (klineSeries.bars.Count + " 根 · 显示 " + Math.Min(klineCount, klineSeries.bars.Count)) : "—");
            float cellW = (innerW - 18f) / cols;
            float cellH = 46f;
            int rows = (labs.Count + cols - 1) / cols;
            for (int i = 0; i < labs.Count; i++)
            {
                float mx = hx + (i % cols) * (cellW + 6f);
                float my = gy + (i / cols) * cellH;
                DrawKit.Left(g, labs[i], f10, p.muted, mx, my, cellW, 16, false);
                DrawKit.Left(g, vals[i], f13b, p.ink, mx, my + 17, cellW, 20, true);
            }
            float gridBottom = gy + rows * cellH;
            float qy = gridBottom + 6f;

            // quant card
            float qh = 154f;
            DrawKit.FillRound(g, new RectangleF(hx, qy, innerW, qh), 12, p.soft);
            TechSnapshot tech = klineSeries != null && klineSeries.ok && klineSeries.bars != null && klineSeries.bars.Count >= 20 ? Quant.Analyze(klineSeries.bars, null) : null;
            DrawKit.Left(g, "量化评分", f12b, p.ink, hx + 14, qy + 8, 100, 20, false);
            if (tech != null && tech.ok)
            {
                Color scCol = tech.score >= 70 ? p.rise : (tech.score <= 40 ? p.fall : p.warn);
                DrawKit.Left(g, tech.score.ToString(CultureInfo.InvariantCulture), f36b, scCol, hx + 14, qy + 28, 76, 44, false);
                DrawPill(g, p, tech.rating, scCol, tech.score >= 70 ? p.riseSoft : (tech.score <= 40 ? p.fallSoft : p.warnSoft), hx + 88, qy + 34, 24);
                DrawKit.Left(g, "动作：" + tech.action, f11b, p.ink2, hx + 88, qy + 64, 110, 18, true);
                DrawKit.Left(g, isFund && !string.IsNullOrEmpty(klineProxyLabel) ? "基于场内穿透K线" : ("基于" + KlineService.PeriodLabel(klineSeries.period) + "K线"), f10, p.muted, hx + 14, qy + 76, 140, 16, true);
                float ix = hx + 190f;
                float iw = innerW - 204f;
                if (iw < 150f) { ix = hx + 14f; iw = innerW - 28f; }
                float half = iw / 2f;
                string[,] qd = new string[6, 2];
                qd[0, 0] = "MA5 / MA20"; qd[0, 1] = Num(tech.ma5, "F2") + " / " + Num(tech.ma20, "F2");
                qd[1, 0] = "MA60 / RSI14"; qd[1, 1] = Num(tech.ma60, "F2") + " / " + Num(tech.rsi14, "F1");
                qd[2, 0] = "MACD DIF / DEA"; qd[2, 1] = Num(tech.macdDif, "F3") + " / " + Num(tech.macdDea, "F3");
                qd[3, 0] = "MACD 柱"; qd[3, 1] = Num(tech.macdHist, "F3");
                qd[4, 0] = "KDJ K / D"; qd[4, 1] = Num(tech.kdjK, "F1") + " / " + Num(tech.kdjD, "F1");
                qd[5, 0] = "ATR% / 量比"; qd[5, 1] = Num(tech.atrPct, "F2") + "% / " + Num(tech.volRatio, "F2");
                for (int i = 0; i < 6; i++)
                {
                    float col = i % 2, row = i / 2;
                    float x = ix + col * half;
                    DrawKit.Left(g, qd[i, 0], f10, p.muted, x, qy + 8 + row * 23, half - 90, 18, true);
                    DrawKit.Right(g, qd[i, 1], f11b, p.ink2, x + half - 96, qy + 8 + row * 23, 92, 18, false);
                }
                string sum = tech.summary + (tech.signals.Count > 1 ? " · " + tech.signals[1] : "");
                DrawKit.Left(g, sum, f11, p.ink2, hx + 14, qy + 122, innerW - 28, 22, true);
            }
            else
            {
                DrawKit.Left(g, klineLoading ? "K线加载中，指标稍后计算…" : "K线不足20根，暂无评分", f11, p.muted, hx + 14, qy + 60, innerW - 28, 22, true);
            }

            // related holdings / news
            float ry2 = qy + qh + 10f;
            DrawKit.Left(g, "关联持仓与资讯", f13b, p.ink, hx, ry2, 140, 22, false);
            ry2 += 26f;
            bool anyRel = false;
            if (!isFund && activeItem.kind == "stock")
            {
                double ov; List<LookStock> look = LookthroughEngine.Build(pstate, holdingsCache, out ov);
                foreach (LookStock ls in look)
                {
                    if (ls.code == activeItem.code)
                    {
                        anyRel = true;
                        DrawKit.FillRound(g, new RectangleF(hx, ry2, innerW, 26), 8, p.accentSoft);
                        DrawKit.Left(g, "穿透：持有该股的基金 " + ls.fundCount + " 只，合计占组合 " + ls.exposure.ToString("F2", CultureInfo.InvariantCulture) + "%", f11b, p.accent, hx + 10, ry2, innerW - 90, 26, true);
                        DrawBtn(g, p, "持仓", hx + innerW - 54, ry2 + 2, 46, 22, "ghost", "goto", "holdings");
                        ry2 += 30;
                        break;
                    }
                }
            }
            int newsShown = 0;
            if (intel != null && intel.Items != null && !string.IsNullOrEmpty(nm))
            {
                foreach (NewsItem ni in intel.Items)
                {
                    if (ni == null || newsShown >= 2) continue;
                    bool hit = (!string.IsNullOrEmpty(ni.related) && (ni.related.Contains(nm) || ni.related.Contains(activeItem.code))) || (!string.IsNullOrEmpty(ni.title) && ni.title.Contains(nm));
                    if (!hit) continue;
                    anyRel = true;
                    DrawKit.Left(g, "[" + ModuleLabel(ni.module) + "] " + ni.title, f11, p.ink2, hx, ry2, innerW - 60, 20, true);
                    DrawKit.Right(g, string.IsNullOrEmpty(ni.time) ? "" : ni.time, f10, p.muted, hx + innerW - 96, ry2, 96, 20, true);
                    AddHit(hx, ry2, innerW, 20, "news_open", ni.id);
                    ry2 += 22; newsShown++;
                }
            }
            if (!anyRel)
            {
                DrawKit.Left(g, "暂无关联持仓或资讯", f11, p.muted, hx, ry2, innerW, 20, true);
                ry2 += 22;
            }
            // footer buttons
            float fy = topY + rh - 42f;
            DrawBtn(g, p, "查看资讯", hx, fy, 78, 28, "ghost", "quote_goto_news", "");
            DrawBtn(g, p, "操作单", hx + 86, fy, 68, 28, "ghost", "quote_goto_plan", "");
            DrawBtn(g, p, "导出K线CSV", hx + 162, fy, 86, 28, "ghost", "kline_export", "");
            if (klineSeries != null && klineSeries.ok && !string.IsNullOrEmpty(klineSeries.source))
                DrawKit.Right(g, "K线源 " + klineSeries.source, f10, p.muted, hx + innerW - 220, fy, 220, 28, true);
            // macro strip below
            float macroY = topY + Math.Max(rh, leftH) + 14f;
            V22DrawMacroStrip(g, p, cx, macroY, cw);
            return macroY + 64f;
        }
    }
}
