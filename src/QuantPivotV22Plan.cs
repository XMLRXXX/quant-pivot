using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace QuantPivot
{
    // ======================= v3.0 exact plan / rules =======================

    class PlanTarget
    {
        public string code { get; set; }
        public double weight { get; set; }
        public string strategyType { get; set; }   // trend / reversal / core / value
        public string benchmark { get; set; }
        public PlanTarget() { code = ""; strategyType = ""; benchmark = ""; }
    }

    class PlanConfig
    {
        public double cash { get; set; }
        public double band { get; set; }
        public double minDiff { get; set; }
        public double minTrade { get; set; }
        public int maxOrders { get; set; }
        public bool enableShortTerm { get; set; }
        public int feeGuardDays { get; set; }
        public double attackRatio { get; set; }
        public double neutralRatio { get; set; }
        public double defenseRatio { get; set; }
        public List<PlanTarget> targets { get; set; }
        public bool isDefault { get; set; }
        // v3.0 risk parameters (defaults keep old plan.json compatible)
        public double riskPerTradePct { get; set; }     // 0.0075 = 0.75%
        public double maxDailyRiskPct { get; set; }     // 0.02 = 2%
        public double maxFundPct { get; set; }          // 25%
        public double maxClusterPct { get; set; }       // 35%
        public bool defenseNoBuy { get; set; }
        public bool takeProfitEnabled { get; set; }
        public double trailingDrawdownPct { get; set; }
        public double dailyLossLimitPct { get; set; }   // 0.02 = 2%
        public double weeklyLossLimitPct { get; set; }  // 0.05 = 5%
        public double monthlyLossLimitPct { get; set; } // 0.10 = 10%
        public string cashUpdatedAt { get; set; }
        public int cashStaleDays { get; set; }

        public PlanConfig()
        {
            cash = 0;
            band = 3.0;
            minDiff = 200;
            minTrade = 100;
            maxOrders = 4;
            enableShortTerm = true;
            feeGuardDays = 0; // v3.4: 默认不冻结卖单，只提示赎回费；需要硬保护可自行设为 7 等天数
            attackRatio = 1.00;
            neutralRatio = 0.85;
            defenseRatio = 0.70;
            targets = new List<PlanTarget>();
            isDefault = true;
            riskPerTradePct = 0.0075;
            maxDailyRiskPct = 0.02;
            maxFundPct = 25.0;
            maxClusterPct = 35.0;
            defenseNoBuy = true;
            takeProfitEnabled = true;
            trailingDrawdownPct = 8.0;
            dailyLossLimitPct = 0.02;
            weeklyLossLimitPct = 0.05;
            monthlyLossLimitPct = 0.10;
            cashUpdatedAt = "";
            cashStaleDays = 15;
        }
    }

    class PlanOrder
    {
        public string id = "";
        public string code = "";
        public string name = "";
        public string side = "buy";       // buy / sell
        public string type = "rebalance"; // short / rebalance
        public decimal amount;
        public double currentAmount, targetAmount, currentWeight, targetWeight;
        public string reason = "";
        public string detail = "";
        public string feeNote = "";
        public string status = "ok";      // ok / locked / review / preschedule / blocked
        public string lockReason = "";
        public double feeRate = double.NaN;
        public decimal feeAmount;
        public double holdingDays = double.NaN;
        public bool _checked;
        // v3.0 fields
        public double configuredWeight;
        public string strategyType = "";
        public double riskAmount;
        public double riskPct;
        public double confidence = double.NaN;
        public string invalidationRule = "";
        public string profitTargetRule = "";
        public string gate = "";
        public string blockReason = "";
        public bool executable;
    }

    class PlanResult
    {
        public string ruleVersion = "3.0";
        public string date = "";
        public string generatedAt = "";
        public string band = "中性";
        public string bandReason = "";
        public double targetRatio = 0.85;
        public double totalAssets, cash, targetEquity, buyTotal, sellTotal;
        public int executableCount, lockedCount;
        public List<PlanOrder> orders = new List<PlanOrder>();
        public List<string> notices = new List<string>();
        public List<LookStock> lookthrough = new List<LookStock>();
        public double overlapExposure = double.NaN;
        public bool ok = true;
        public string error = "";
        // v3.0 fields
        public string dataStatus = "PASS";
        public List<string> dataReasons = new List<string>();
        public bool actionable = true;
        public string windowStatus = "";
        public bool stale = false;
        public int prescheduleCount;
        public int reviewCount;
        public List<PlanOrder> blockedOrders = new List<PlanOrder>();
        public double buyBudget;
        public double equityAfter;
        public double riskUsedPct;
        public string action = "hold"; // buy / reduce / wait / hold
        public string noTradeReason = "";
        public string submittedAt = "";
        public bool loadedFromLock;
        public double drawdownPct = double.NaN;
        public double dailyPnlPct = double.NaN;
        public double weeklyPnlPct = double.NaN;
        public double monthlyPnlPct = double.NaN;
        public double highWater = double.NaN;
        public string pendingProceedsNote = "";

        public PlanResult()
        {
            orders = new List<PlanOrder>(); notices = new List<string>(); lookthrough = new List<LookStock>();
            blockedOrders = new List<PlanOrder>(); dataReasons = new List<string>();
        }
    }

    static class PlanStore
    {
        static readonly Dictionary<string, double> DefaultWeights = BuildDefaultWeights();

        static Dictionary<string, double> BuildDefaultWeights()
        {
            Dictionary<string, double> d = new Dictionary<string, double>();
            d["016452"] = 25.0;
            d["025832"] = 12.5;
            d["025833"] = 12.5;
            d["017141"] = 8.0;
            d["016708"] = 5.0;
            d["011630"] = 4.0;
            d["019875"] = 3.0;
            d["021075"] = 10.0;
            d["012551"] = 8.0;
            d["020274"] = 7.0;
            d["025500"] = 5.0;
            return d;
        }

        public static string ConfigPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "plan.json"); }
        }

        public static string StateDir
        {
            get { return Path.Combine(Store.DataRoot, "plan"); }
        }

        public static string ClearedPath
        {
            get { return Path.Combine(StateDir, "cleared.json"); }
        }

        public static string StatePath
        {
            get { return Path.Combine(StateDir, "state.json"); }
        }

        public static string ResultPath(string date)
        {
            return Path.Combine(StateDir, "result-" + date + ".json");
        }

        public static double DefaultWeight(string code, bool hasDefault)
        {
            double w;
            if (hasDefault && DefaultWeights.TryGetValue(code, out w)) return w;
            return 0;
        }

        public static void NormalizeConfig(PlanConfig cfg)
        {
            if (cfg == null) return;
            if (cfg.targets == null) cfg.targets = new List<PlanTarget>();
            if (cfg.minTrade <= 0) cfg.minTrade = 100;
            if (cfg.maxOrders <= 0) cfg.maxOrders = 4;
            if (cfg.feeGuardDays < 0) cfg.feeGuardDays = 0;
            if (cfg.attackRatio <= 0) cfg.attackRatio = 1.0;
            if (cfg.neutralRatio <= 0) cfg.neutralRatio = 0.85;
            if (cfg.defenseRatio <= 0) cfg.defenseRatio = 0.70;
            if (cfg.riskPerTradePct <= 0) cfg.riskPerTradePct = 0.0075;
            if (cfg.maxDailyRiskPct <= 0) cfg.maxDailyRiskPct = 0.02;
            if (cfg.maxFundPct <= 0) cfg.maxFundPct = 25.0;
            if (cfg.maxClusterPct <= 0) cfg.maxClusterPct = 35.0;
            if (cfg.trailingDrawdownPct <= 0) cfg.trailingDrawdownPct = 8.0;
            if (cfg.dailyLossLimitPct <= 0) cfg.dailyLossLimitPct = 0.02;
            if (cfg.weeklyLossLimitPct <= 0) cfg.weeklyLossLimitPct = 0.05;
            if (cfg.monthlyLossLimitPct <= 0) cfg.monthlyLossLimitPct = 0.10;
            if (cfg.cashStaleDays <= 0) cfg.cashStaleDays = 15;
            if (cfg.cashUpdatedAt == null) cfg.cashUpdatedAt = "";
            foreach (PlanTarget t in cfg.targets)
            {
                if (t == null) continue;
                if (t.strategyType == null) t.strategyType = "";
                if (t.benchmark == null) t.benchmark = "";
            }
        }

        public static PlanConfig LoadConfig(PortfolioData data)
        {
            PlanConfig cfg = null;
            bool loaded = false;
            try
            {
                if (File.Exists(ConfigPath))
                {
                    cfg = Api.Deserialize<PlanConfig>(File.ReadAllText(ConfigPath, Encoding.UTF8));
                    if (cfg != null) { loaded = true; cfg.isDefault = false; }
                }
            }
            catch { cfg = null; loaded = false; }
            bool changed = false;
            if (cfg == null) { cfg = new PlanConfig(); changed = true; }
            NormalizeConfig(cfg);

            bool hasKnownDefault = false;
            if (data != null && data.funds != null)
            {
                foreach (PortfolioFund f in data.funds)
                {
                    if (f == null || string.IsNullOrEmpty(f.code) || f.archived) continue;
                    bool found = false;
                    foreach (PlanTarget t in cfg.targets) if (t != null && t.code == f.code) { found = true; break; }
                    if (!found)
                    {
                        PlanTarget nt = new PlanTarget();
                        nt.code = f.code;
                        nt.weight = 0;
                        nt.strategyType = AutoStrategy(f, nt.code);
                        nt.benchmark = DefaultBenchmark(f);
                        if (!loaded)
                        {
                            double w;
                            if (DefaultWeights.TryGetValue(f.code, out w)) { nt.weight = w; hasKnownDefault = true; }
                        }
                        cfg.targets.Add(nt);
                        changed = true;
                    }
                }
            }
            if (changed && !loaded) cfg.isDefault = true;
            if (changed) SaveConfig(cfg);
            return cfg;
        }

        public static void SaveConfig(PlanConfig cfg)
        {
            try
            {
                if (cfg != null) cfg.isDefault = false;
                NormalizeConfig(cfg);
                File.WriteAllText(ConfigPath, Api.Serialize(cfg), new UTF8Encoding(false));
            }
            catch { }
        }

        public static double WeightOf(PlanConfig cfg, string code)
        {
            if (cfg == null || cfg.targets == null) return 0;
            foreach (PlanTarget t in cfg.targets) if (t != null && t.code == code) return t.weight;
            return 0;
        }

        public static PlanTarget FindTarget(PlanConfig cfg, string code)
        {
            if (cfg == null || cfg.targets == null) return null;
            foreach (PlanTarget t in cfg.targets) if (t != null && t.code == code) return t;
            return null;
        }

        public static string AutoStrategy(PortfolioFund f, string code)
        {
            if (f == null) return "trend";
            string n = (f.name ?? "") + " " + (f.indexName ?? "") + " " + (f.group ?? "");
            if (code == "016452" || n.IndexOf("纳斯达克") >= 0 || n.IndexOf("纳指") >= 0 || n.IndexOf("标普") >= 0 || n.IndexOf("沪深300") >= 0 || n.IndexOf("中证") >= 0 || n.IndexOf("红利") >= 0) return "core";
            if (code == "025500" || (string.IsNullOrEmpty(f.etfCode) && (n.IndexOf("混合") >= 0 || n.IndexOf("主动") >= 0 || n.IndexOf("精选") >= 0 || n.IndexOf("成长") >= 0))) return "value";
            return "trend";
        }

        public static string DefaultBenchmark(PortfolioFund f)
        {
            if (f == null) return "沪深300";
            string n = (f.name ?? "") + " " + (f.indexName ?? "");
            if (n.IndexOf("纳斯达克") >= 0 || n.IndexOf("纳指") >= 0) return "纳斯达克100";
            if (n.IndexOf("标普") >= 0) return "标普500";
            if (n.IndexOf("黄金") >= 0 || n.IndexOf("金ETF") >= 0) return "黄金";
            if (n.IndexOf("有色") >= 0) return "有色金属";
            if (n.IndexOf("电网") >= 0 || n.IndexOf("电力") >= 0) return "电网设备";
            if (n.IndexOf("半导体") >= 0 || n.IndexOf("电子") >= 0) return "电子/半导体";
            if (n.IndexOf("化工") >= 0) return "化工";
            if (n.IndexOf("科技") >= 0) return "科技成长";
            return "沪深300";
        }

        public static string ResolveStrategy(PlanConfig cfg, PortfolioFund f)
        {
            PlanTarget t = f == null ? null : FindTarget(cfg, f.code);
            if (t != null && !string.IsNullOrEmpty(t.strategyType))
                return QpStopMatrix.NormalizeRole(t.strategyType);
            return AutoStrategy(f, f == null ? "" : f.code);
        }

        public static string ResolveBenchmark(PlanConfig cfg, PortfolioFund f)
        {
            PlanTarget t = f == null ? null : FindTarget(cfg, f.code);
            if (t != null && !string.IsNullOrEmpty(t.benchmark)) return t.benchmark;
            return DefaultBenchmark(f);
        }

        public static PlanCheckedState LoadState(string date)
        {
            try
            {
                if (File.Exists(StatePath))
                {
                    PlanCheckedState st = Api.Deserialize<PlanCheckedState>(File.ReadAllText(StatePath, Encoding.UTF8));
                    if (st != null && st.date == date)
                    {
                        if (st.checkedIds == null) st.checkedIds = new List<string>();
                        if (st.submittedIds == null) st.submittedIds = new List<string>();
                        if (st.submittedAt == null) st.submittedAt = "";
                        return st;
                    }
                }
            }
            catch { }
            return new PlanCheckedState { date = date };
        }

        public static void SaveState(PlanCheckedState st)
        {
            try
            {
                if (st == null) return;
                Directory.CreateDirectory(StateDir);
                File.WriteAllText(StatePath, Api.Serialize(st), new UTF8Encoding(false));
            }
            catch { }
        }

        public static HashSet<string> LoadChecked(string date)
        {
            PlanCheckedState st = LoadState(date);
            HashSet<string> set = new HashSet<string>();
            if (st.checkedIds != null) foreach (string id in st.checkedIds) set.Add(id);
            return set;
        }

        public static void SaveChecked(string date, HashSet<string> ids)
        {
            PlanCheckedState st = LoadState(date);
            st.date = date;
            st.checkedIds = new List<string>(ids);
            SaveState(st);
        }

        public static void MarkSubmitted(string date, string orderId)
        {
            PlanCheckedState st = LoadState(date);
            st.date = date;
            if (string.IsNullOrEmpty(st.submittedAt)) st.submittedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            if (!string.IsNullOrEmpty(orderId) && !st.submittedIds.Contains(orderId)) st.submittedIds.Add(orderId);
            SaveState(st);
        }

        public static string SubmittedAt(string date)
        {
            return LoadState(date).submittedAt ?? "";
        }

        public static bool HasSubmitted(string date)
        {
            return !string.IsNullOrEmpty(SubmittedAt(date));
        }

        public static PlanResult LoadResult(string date)
        {
            try
            {
                string p = ResultPath(date);
                if (!File.Exists(p)) return null;
                return Api.Deserialize<PlanResult>(File.ReadAllText(p, Encoding.UTF8));
            }
            catch { return null; }
        }

        public static bool HasPendingClear()
        {
            return File.Exists(ClearedPath);
        }

        public static void MarkGenerated()
        {
            try { if (File.Exists(ClearedPath)) File.Delete(ClearedPath); } catch { }
        }

        public static int ClearHistory()
        {
            int removed = 0;
            try
            {
                if (Directory.Exists(StateDir))
                {
                    foreach (string p in Directory.GetFiles(StateDir, "result-*.json"))
                    {
                        try { File.Delete(p); removed++; } catch { }
                    }
                    try { if (File.Exists(StatePath)) { File.Delete(StatePath); removed++; } } catch { }
                    try { if (File.Exists(QpPlanLedger.AuditPath)) { File.Delete(QpPlanLedger.AuditPath); removed++; } } catch { }
                    if (Directory.Exists(QpPlanLedger.LedgerDir))
                    {
                        foreach (string p in Directory.GetFiles(QpPlanLedger.LedgerDir))
                        {
                            try { File.Delete(p); removed++; } catch { }
                        }
                    }
                }
                Directory.CreateDirectory(StateDir);
                File.WriteAllText(ClearedPath, "{\"clearedAt\":\"" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "\",\"removed\":" + removed.ToString(CultureInfo.InvariantCulture) + "}", new UTF8Encoding(false));
            }
            catch { }
            return removed;
        }

        public static void SaveResult(PlanResult r)
        {
            try
            {
                if (r == null || string.IsNullOrEmpty(r.date) || r.loadedFromLock) return;
                Directory.CreateDirectory(StateDir);
                File.WriteAllText(ResultPath(r.date), Api.Serialize(r), new UTF8Encoding(false));
                if (r.ruleVersion == "3.0")
                {
                    QpPlanLedger.SaveSnapshot(r);
                    MarkGenerated();
                }
            }
            catch { }
        }
    }

    class PlanCheckedState
    {
        public string date { get; set; }
        public List<string> checkedIds { get; set; }
        public string submittedAt { get; set; }
        public List<string> submittedIds { get; set; }
        public PlanCheckedState() { date = ""; checkedIds = new List<string>(); submittedAt = ""; submittedIds = new List<string>(); }
    }

    static class PlanEngine
    {
        static decimal Money2(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return 0m;
            return decimal.Round((decimal)v, 2, MidpointRounding.AwayFromZero);
        }

        static string M(decimal v) { return "¥" + v.ToString("N2", CultureInfo.InvariantCulture); }
        public static decimal GetCash(PlanConfig cfg) { return Money2(cfg == null ? 0 : cfg.cash); }

        static string FirstReason(QpDataAudit a)
        {
            if (a == null || a.reasons == null || a.reasons.Count == 0) return "数据审计未通过";
            return a.reasons[0];
        }

        static double MaAt(List<Bar> bars, int period, int offsetFromEnd)
        {
            if (bars == null) return double.NaN;
            int idx = bars.Count - 1 - offsetFromEnd;
            if (idx < period - 1) return double.NaN;
            double sum = 0;
            for (int i = idx - period + 1; i <= idx; i++) sum += bars[i].close;
            return sum / period;
        }

        static double HighestHigh(List<Bar> bars, int n)
        {
            if (bars == null || bars.Count == 0) return double.NaN;
            double hi = double.MinValue;
            int start = Math.Max(0, bars.Count - n);
            for (int i = start; i < bars.Count; i++) if (bars[i].high > hi) hi = bars[i].high;
            return hi;
        }

        static double LowestLow(List<Bar> bars, int n)
        {
            if (bars == null || bars.Count == 0) return double.NaN;
            double lo = double.MaxValue;
            int start = Math.Max(0, bars.Count - n);
            for (int i = start; i < bars.Count; i++) if (bars[i].low < lo) lo = bars[i].low;
            return lo;
        }

        static int LastSellDaysAgo(PortfolioData data, string code, DateTime now)
        {
            if (data == null || data.trades == null) return -1;
            DateTime last = DateTime.MinValue;
            foreach (TradeRecord t in data.trades)
            {
                if (t == null || t.code != code || t.type != "sell") continue;
                DateTime d;
                if (!DateTime.TryParseExact(t.date ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) continue;
                if (d.Date > now.Date) continue;
                if (d > last) last = d;
            }
            if (last == DateTime.MinValue) return -1;
            return (int)Math.Max(0, (now.Date - last.Date).TotalDays);
        }

        static double HoldingTradingDays(PortfolioData data, string code, DateTime now)
        {
            DateTime earliest = now.Date;
            bool found = false;
            if (data != null && data.openings != null)
                foreach (OpeningPosition o in data.openings)
                {
                    if (o == null || o.code != code) continue;
                    DateTime d;
                    if (DateTime.TryParseExact(o.date ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) && d.Date <= now.Date) { if (!found || d < earliest) earliest = d; found = true; }
                }
            if (data != null && data.trades != null)
                foreach (TradeRecord t in data.trades)
                {
                    if (t == null || t.code != code || (t.type != "buy" && t.type != "dividend")) continue;
                    DateTime d;
                    if (DateTime.TryParseExact(t.date ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) && d.Date <= now.Date) { if (!found || d < earliest) earliest = d; found = true; }
                }
            if (!found) return 0;
            return Math.Max(0, (now.Date - earliest).TotalDays * 5.0 / 7.0);
        }

        static double GainPct(double cur, double profit)
        {
            double cost = cur - profit;
            if (cost <= 0.01) return 0;
            return profit / cost * 100.0;
        }

        static bool EvaluateEntry(string role, List<Bar> bars, double buyFeeRate, double redemptionFeeRate, PlanConfig cfg,
            out string reason, out double stopDistPct, out double rr, out double confidence, out string detail)
        {
            reason = ""; stopDistPct = 10.0; rr = double.NaN; confidence = 0.5; detail = "";
            role = QpStopMatrix.NormalizeRole(role);
            if (role == "core") stopDistPct = 10.0;
            else if (role == "value") stopDistPct = 12.0;
            if (bars == null || bars.Count < 60)
            {
                reason = "代理K线历史不足60根，数据覆盖不足，禁止可执行买入";
                return false;
            }
            TechSnapshot t = Quant.Analyze(bars, null);
            if (!t.ok) { reason = "技术指标计算失败：" + t.error; return false; }
            confidence = Math.Max(0, Math.Min(1, t.score / 100.0));
            double c = t.close, ma20Prev = MaAt(bars, 20, 5), ma60Prev = MaAt(bars, 60, 5);
            double high60 = HighestHigh(bars, 60), low60 = LowestLow(bars, 60);
            double mom20 = bars.Count > 20 ? (c / bars[bars.Count - 21].close - 1.0) * 100.0 : double.NaN;
            double atrPct = double.IsNaN(t.atrPct) ? 2.0 : t.atrPct;
            double feePct = (buyFeeRate + redemptionFeeRate) * 100.0;
            double gapPct = QpRiskGate.GapBuffer * 100.0;
            if (role == "core" || role == "value")
            {
                if (double.IsNaN(t.ma60) || c < t.ma60)
                {
                    reason = (role == "core" ? "核心" : "价值") + "仓只做再平衡：代理收盘 " + c.ToString("F2", CultureInfo.InvariantCulture) + " 低于 MA60 " + (double.IsNaN(t.ma60) ? "—" : t.ma60.ToString("F2", CultureInfo.InvariantCulture)) + "，不补仓";
                    return false;
                }
                rr = double.NaN;
                detail = "收盘≥MA60，按目标权重与档位再平衡；不做追涨";
                return true;
            }
            if (role == "reversal")
            {
                bool ma60FlatUp = double.IsNaN(ma60Prev) || t.ma60 >= ma60Prev * 0.998;
                bool notNewLow = !double.IsNaN(low60) && c > low60 * 1.03;
                bool aboveSupport = !double.IsNaN(t.ma20) && c >= t.ma20 * 0.95;
                if (!ma60FlatUp) { reason = "反转策略要求 MA60 走平/向上（当前仍在下行），不抄底"; return false; }
                if (!notNewLow) { reason = "反转策略要求不再创新低（现价需高于前60日低点3%以上）"; return false; }
                if (!aboveSupport) { reason = "反转策略要求回到 MA20×0.95 以上"; return false; }
                stopDistPct = Math.Max(6.0, 3.0 * atrPct);
                double potential = Math.Max((high60 > c ? (high60 / c - 1.0) * 100.0 : 0), 2.0 * atrPct) - feePct;
                rr = potential / Math.Max(0.01, stopDistPct + feePct + gapPct);
                detail = "MA60走平/向上、未创新低且回到MA20×0.95上方；ATR=" + atrPct.ToString("F1", CultureInfo.InvariantCulture) + "%";
                return true;
            }
            // trend
            stopDistPct = 10.0;
            bool aboveMa20 = !double.IsNaN(t.ma20) && c > t.ma20;
            bool ma20FlatUp = double.IsNaN(ma20Prev) || t.ma20 >= ma20Prev * 0.998;
            bool macdOk = t.macdDif >= t.macdDea || t.macdHist > 0;
            if (!aboveMa20) { reason = "趋势策略要求收盘站上 MA20（当前 " + c.ToString("F2", CultureInfo.InvariantCulture) + " / MA20 " + (double.IsNaN(t.ma20) ? "—" : t.ma20.ToString("F2", CultureInfo.InvariantCulture)) + "）"; return false; }
            if (!ma20FlatUp) { reason = "趋势策略要求 MA20 走平/上行，当前仍在下行"; return false; }
            if (double.IsNaN(mom20) || mom20 <= 0) { reason = "20日动量为负，不利买入"; return false; }
            if (!double.IsNaN(t.rsi14) && t.rsi14 > 75) { reason = "RSI14 " + t.rsi14.ToString("F1", CultureInfo.InvariantCulture) + " > 75 超买，不追涨"; return false; }
            if (!macdOk) { reason = "MACD 死叉（DIF<DEA 且绿柱），趋势未确认"; return false; }
            double upRoom = high60 > c ? (high60 / c - 1.0) * 100.0 : 0;
            double potentialTrend = Math.Max(upRoom, 2.0 * atrPct) - feePct;
            rr = potentialTrend / Math.Max(0.01, stopDistPct + feePct + gapPct);
            detail = "站上MA20、MA20走平/上行、20日动量 " + mom20.ToString("F1", CultureInfo.InvariantCulture) + "%，RSI " + (double.IsNaN(t.rsi14) ? "—" : t.rsi14.ToString("F1", CultureInfo.InvariantCulture)) + "，MACD 未死叉";
            return true;
        }

        public static PlanResult Build(PlanConfig cfg, PortfolioState st, PortfolioData data, string band, Dictionary<string, KlineSeries> series, DateTime now, bool qdiiWindowOverride)
        {
            return Build(cfg, st, data, band, series, now, qdiiWindowOverride, null);
        }

        public static PlanResult Build(PlanConfig cfg, PortfolioState st, PortfolioData data, string band, Dictionary<string, KlineSeries> series, DateTime now, bool qdiiWindowOverride, PlanRiskContext ctx)
        {
            PlanResult r = new PlanResult();
            if (cfg == null) cfg = new PlanConfig();
            PlanStore.NormalizeConfig(cfg);
            r.date = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            r.generatedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            if (st == null || st.ActiveFunds.Count == 0) { r.ok = false; r.error = "暂无持仓，无法生成操作单"; return r; }
            r.ruleVersion = "3.0";

            // 0) Data audit Gate. Empty snapshot => defense & fail, never default neutral 85%.
            QpDataAudit audit = QpDataGate.Evaluate(ctx, now, series, st);
            r.dataStatus = audit.level;
            r.dataReasons = new List<string>(audit.reasons);
            r.stale = audit.stale;
            string b = band ?? "";
            if (b.IndexOf("进攻") >= 0) r.band = "进攻";
            else if (b.IndexOf("防守") >= 0) r.band = "防守";
            else r.band = "中性";
            if (ctx != null && !ctx.hasSnapshot) r.band = "防守";
            if (audit.level == "FAIL") r.band = "防守";
            r.targetRatio = r.band == "进攻" ? cfg.attackRatio : (r.band == "防守" ? cfg.defenseRatio : cfg.neutralRatio);
            if (r.targetRatio <= 0 || r.targetRatio > 1.2) r.targetRatio = 0.85;

            decimal cash = GetCash(cfg);
            r.cash = (double)cash;
            double totalAssets = st.TotalAmount + (double)cash;
            r.totalAssets = totalAssets;
            if (totalAssets <= 0.01) { r.ok = false; r.error = "总资产为0，无法计算目标金额"; return r; }
            double targetEquity = Math.Round(totalAssets * r.targetRatio, 2);
            r.targetEquity = targetEquity;
            double drawdownPct = ctx == null ? double.NaN : ctx.drawdownPct;
            double dailyPnlPct = ctx == null ? double.NaN : ctx.dailyPnlPct;
            double weeklyPnlPct = ctx == null ? double.NaN : ctx.weeklyPnlPct;
            double monthlyPnlPct = ctx == null ? double.NaN : ctx.monthlyPnlPct;
            r.drawdownPct = drawdownPct; r.dailyPnlPct = dailyPnlPct; r.weeklyPnlPct = weeklyPnlPct; r.monthlyPnlPct = monthlyPnlPct;
            r.highWater = ctx == null ? double.NaN : ctx.highWater;
            r.submittedAt = PlanStore.SubmittedAt(r.date);
            r.buyBudget = QpRiskGate.BuildBuyBudget((double)cash, st.TotalAmount, targetEquity, cfg, drawdownPct, dailyPnlPct, weeklyPnlPct, monthlyPnlPct);
            r.pendingProceedsNote = "卖出回款未到账前不计入可用现金：普通基金按 T+2 估算（T+1–T+3），QDII 按 T+8 估算（T+7–T+10）";
            r.bandReason = "档位=" + r.band + " · 目标权益比例 " + (r.targetRatio * 100).ToString("F0", CultureInfo.InvariantCulture) + "%（进攻100% / 中性85% / 防守70%） · 数据审计 " + audit.level + "（" + FirstReason(audit) + "）";

            // 1) Decision window / QDII weekly window.
            r.actionable = QpTradeCalendar.IsActionableWindow(now, ctx);
            r.windowStatus = QpTradeCalendar.WindowStatus(now, ctx);
            bool isFriday = now.DayOfWeek == DayOfWeek.Friday;
            bool inQdiiWindow = qdiiWindowOverride || (isFriday && now.TimeOfDay >= new TimeSpan(14, 30, 0) && now.TimeOfDay <= new TimeSpan(15, 0, 0));
            if (inQdiiWindow) r.windowStatus += " · QDII 周度窗口开启（T+2 确认）";

            Dictionary<string, double> groupExposure = new Dictionary<string, double>();
            foreach (PortfolioFund f in st.ActiveFunds)
            {
                FundPosition pos = PortfolioStore.GetPosition(st, f.code);
                string g = string.IsNullOrEmpty(f.group) ? "其他" : f.group;
                if (!groupExposure.ContainsKey(g)) groupExposure[g] = 0;
                if (pos != null) groupExposure[g] += pos.amount;
            }

            Dictionary<string, PlanOrder> sells = new Dictionary<string, PlanOrder>();
            List<PlanOrder> blocked = new List<PlanOrder>();
            List<KeyValuePair<PortfolioFund, double>> buyWants = new List<KeyValuePair<PortfolioFund, double>>();

            // 2) Collect sells (type-specific stop matrix + rebalance) and buy candidates.
            foreach (PortfolioFund f in st.ActiveFunds)
            {
                if (f == null || string.IsNullOrEmpty(f.code)) continue;
                FundPosition pos = PortfolioStore.GetPosition(st, f.code);
                double cur = pos == null ? 0 : pos.amount;
                double profit = pos == null ? 0 : pos.holdingProfit;
                double w = PlanStore.WeightOf(cfg, f.code);
                double targetAmt = Math.Round(targetEquity * w / 100.0, 2);
                double diff = targetAmt - cur;
                double curW = totalAssets > 0 ? cur / totalAssets * 100.0 : 0;
                double targetW = totalAssets > 0 ? targetAmt / totalAssets * 100.0 : 0;
                double wDiff = totalAssets > 0 ? diff / totalAssets * 100.0 : 0;
                string role = PlanStore.ResolveStrategy(cfg, f);
                string group = string.IsNullOrEmpty(f.group) ? "其他" : f.group;
                double gain = GainPct(cur, profit);
                double hDays = HoldingTradingDays(data, f.code, now);
                bool qdii = QpFeeGuard.IsQdii(f);
                if (qdii && !inQdiiWindow)
                {
                    r.notices.Add(f.code + " " + f.name + "：QDII 仅在周五 14:30–15:00 窗口处理，今日只列周度观察（T+2 确认，持有天数保守后移）");
                    continue;
                }

                List<Bar> bars = null;
                KlineSeries ks = null;
                if (series != null && series.TryGetValue(f.code, out ks) && ks != null && ks.ok) bars = ks.bars;

                // 2.1) StopMatrix typed sell
                if (cfg.enableShortTerm && cur > 0.005)
                {
                    QpStopDecision sd = QpStopMatrix.Evaluate(role, bars, gain, hDays, cfg);
                    if (sd.action == "review")
                    {
                        r.notices.Add(f.code + " " + f.name + "：人工复核——" + sd.reason);
                    }
                    else if (sd.action == "sell" && sd.sellRatio > 0)
                    {
                        decimal stAmt = Money2(cur * sd.sellRatio);
                        if (stAmt >= Money2(cfg.minTrade))
                        {
                            PlanOrder o = new PlanOrder();
                            o.code = f.code; o.name = f.name; o.side = "sell"; o.type = "short";
                            o.amount = stAmt; o.currentAmount = cur; o.targetAmount = targetAmt;
                            o.currentWeight = curW; o.targetWeight = targetW; o.configuredWeight = w;
                            o.strategyType = role; o.confidence = sd.confidence;
                            o.invalidationRule = sd.invalidationRule; o.profitTargetRule = sd.profitTargetRule;
                            o.reason = sd.reason + "（" + (sd.kind == "takeProfit" ? "止盈" : (sd.kind == "timeStop" ? "时间止损" : (sd.kind == "trailing" ? "移动止盈" : (sd.kind == "atrStop" ? "ATR止损" : "止损")))) + "，卖" + (sd.sellRatio >= 0.999 ? "100%" : (sd.sellRatio >= 0.66 ? "2/3" : "1/3")) + "）";
                            o.detail = "触发规则：" + sd.reason + "；类型化 StopMatrix(" + QpStopMatrix.RoleLabel(role) + ")；当前 " + M(Money2(cur)) + "，本次卖出 " + M(stAmt);
                            sells[f.code] = o;
                        }
                    }
                }

                // 2.2) Rebalance sell (merge with stop signal: max amount, preserve stop priority)
                if (diff < 0 && Math.Abs(diff) >= cfg.minDiff && Math.Abs(wDiff) >= cfg.band)
                {
                    decimal amt = Money2(Math.Min(-diff, cur));
                    if (amt >= Money2(cfg.minTrade))
                    {
                        PlanOrder existing;
                        if (sells.TryGetValue(f.code, out existing))
                        {
                            existing.reason += "；并触发再平衡减仓：当前 " + curW.ToString("F1", CultureInfo.InvariantCulture) + "% → 实际目标 " + targetW.ToString("F1", CultureInfo.InvariantCulture) + "%（配置 " + w.ToString("F1", CultureInfo.InvariantCulture) + "% × " + r.targetRatio.ToString("F2", CultureInfo.InvariantCulture) + "）";
                            if (amt > existing.amount)
                            {
                                existing.amount = amt;
                                existing.detail += "；再平衡差额 " + M(Money2(diff)) + "，按最大卖出金额合并为 " + M(amt);
                            }
                        }
                        else
                        {
                            PlanOrder o = new PlanOrder();
                            o.code = f.code; o.name = f.name; o.side = "sell"; o.type = "rebalance";
                            o.amount = amt; o.currentAmount = cur; o.targetAmount = targetAmt;
                            o.currentWeight = curW; o.targetWeight = targetW; o.configuredWeight = w;
                            o.strategyType = role;
                            o.invalidationRule = QpStopMatrix.InvalidationRule(role); o.profitTargetRule = QpStopMatrix.ProfitRule(role);
                            o.reason = "再平衡：当前 " + curW.ToString("F1", CultureInfo.InvariantCulture) + "% → 实际目标 " + targetW.ToString("F1", CultureInfo.InvariantCulture) + "%（配置 " + w.ToString("F1", CultureInfo.InvariantCulture) + "% × 档位 " + r.targetRatio.ToString("F2", CultureInfo.InvariantCulture) + "），超配 " + Math.Abs(wDiff).ToString("F1", CultureInfo.InvariantCulture) + " 个百分点（≥带宽 " + cfg.band.ToString("F1", CultureInfo.InvariantCulture) + "%）";
                            o.detail = "目标金额 " + M(Money2(targetAmt)) + " · 当前 " + M(Money2(cur)) + " · 差额 " + M(Money2(diff));
                            sells[f.code] = o;
                        }
                    }
                }

                // 2.3) Buy candidate list (risk gates applied later after sells/fee checks)
                if (diff > 0 && diff >= cfg.minDiff && Math.Abs(wDiff) >= cfg.band)
                    buyWants.Add(new KeyValuePair<PortfolioFund, double>(f, diff));
            }

            // 3) Validate sells: fee guard applies to A/C/unrecognized share classes; FIFO + confirmation date; audit FAIL => review.
            List<PlanOrder> allSells = new List<PlanOrder>();
            HashSet<string> sellConflict = new HashSet<string>();
            foreach (PlanOrder o in sells.Values)
            {
                PortfolioFund f = PortfolioStore.FindFund(data, o.code);
                if (f == null) continue;
                bool qdii = QpFeeGuard.IsQdii(f);
                if (o.amount > Money2(o.currentAmount)) o.amount = Money2(o.currentAmount);
                if (o.amount < Money2(cfg.minTrade)) continue;
                QpFeeCheck fc = QpFeeGuard.Evaluate(data, st, f, o.amount, now, cfg.feeGuardDays, qdii);
                o.holdingDays = fc.heldDays;
                if (fc.totalHeld < Money2(cfg.minTrade)) continue;
                if (fc.locked)
                {
                    if (fc.eligible >= Money2(cfg.minTrade))
                    {
                        r.notices.Add(o.code + " " + o.name + "：仅 " + M(fc.eligible) + " 持有满 " + cfg.feeGuardDays + " 天，卖出金额已按可卖份额下调");
                        o.amount = fc.eligible;
                        o.feeRate = fc.feeRate;
                        o.feeAmount = Money2((double)o.amount * fc.feeRate);
                        o.feeNote = fc.feeNote;
                        o.status = "ok";
                    }
                    else
                    {
                        o.status = "locked";
                        o.feeRate = 0.015;
                        o.feeAmount = Money2((double)o.amount * 0.015);
                        o.lockReason = fc.lockReason;
                        o.feeNote = "未满 " + cfg.feeGuardDays + " 天：预计赎回费约 " + M(o.feeAmount) + "（1.50%，A/C/未识别份额均适用，以支付宝为准）；已冻结，不自动列入执行";
                    }
                }
                else
                {
                    o.status = "ok";
                    o.feeRate = fc.feeRate;
                    o.feeAmount = fc.feeAmount;
                    o.feeNote = fc.feeNote;
                }
                if (!audit.allowSellExecutable && o.status != "locked")
                {
                    o.status = "review";
                    o.lockReason = "数据审计 " + audit.level + "：" + FirstReason(audit) + "；卖单转人工复核";
                }
                sellConflict.Add(o.code);
                allSells.Add(o);
            }

            // 4) Buy candidates through unified Risk Gate (budget / defense / conflict / fee / entry / RR / risk / caps).
            List<PlanOrder> buys = new List<PlanOrder>();
            buyWants.Sort(delegate(KeyValuePair<PortfolioFund, double> x, KeyValuePair<PortfolioFund, double> y) { return y.Value.CompareTo(x.Value); });
            decimal cashLeft = cash;
            double equityGapLeft = Math.Max(0, targetEquity - st.TotalAmount);
            double riskUsed = 0;
            foreach (KeyValuePair<PortfolioFund, double> kv in buyWants)
            {
                PortfolioFund f = kv.Key;
                FundPosition pos = PortfolioStore.GetPosition(st, f.code);
                double cur = pos == null ? 0 : pos.amount;
                double profit = pos == null ? 0 : pos.holdingProfit;
                double w = PlanStore.WeightOf(cfg, f.code);
                double targetAmt = Math.Round(targetEquity * w / 100.0, 2);
                double diff = targetAmt - cur;
                double curW = totalAssets > 0 ? cur / totalAssets * 100.0 : 0;
                double targetW = totalAssets > 0 ? targetAmt / totalAssets * 100.0 : 0;
                string role = PlanStore.ResolveStrategy(cfg, f);
                string group = string.IsNullOrEmpty(f.group) ? "其他" : f.group;
                bool qdii = QpFeeGuard.IsQdii(f);
                double buyFee = QpFeeGuard.BuyFeeRate(f);
                const double redemptionFee = 0.015; // conservative early-redemption fee in R sizing

                KlineSeries ks = null; List<Bar> bars = null;
                if (series != null && series.TryGetValue(f.code, out ks) && ks != null && ks.ok) bars = ks.bars;
                string entryReason; double stopDist, rr, conf; string entryDetail;
                bool entryOk = EvaluateEntry(role, bars, buyFee, redemptionFee, cfg, out entryReason, out stopDist, out rr, out conf, out entryDetail);

                QpBuyContext bc = new QpBuyContext();
                bc.code = f.code; bc.name = f.name; bc.group = group; bc.role = role;
                bc.cur = cur; bc.curProfit = profit; bc.groupExposure = groupExposure.ContainsKey(group) ? groupExposure[group] : 0;
                bc.totalAssets = totalAssets; bc.cashLeft = (double)cashLeft; bc.equityGapLeft = equityGapLeft;
                bc.targetEquity = targetEquity; bc.riskUsed = riskUsed; bc.targetAmount = targetAmt;
                bc.hasSellConflict = sellConflict.Contains(f.code);
                bc.daysSinceLastSell = LastSellDaysAgo(data, f.code, now);
                bc.defense = r.band == "防守";
                bc.auditAllowBuy = audit.allowBuyExecutable;
                bc.auditReason = "数据审计 " + audit.level + "：" + FirstReason(audit);
                bc.entryOk = entryOk; bc.entryReason = entryReason; bc.stopDistPct = stopDist; bc.rr = rr;
                bc.rrRequired = (role == "trend" || role == "reversal");
                bc.confidence = conf; bc.buyFeeRate = buyFee; bc.redemptionFeeRate = redemptionFee; bc.gapBuffer = QpRiskGate.GapBuffer;
                bc.minTrade = cfg.minTrade; bc.cfg = cfg;
                QpBuyEvaluation ev = QpRiskGate.EvaluateBuy(bc);

                if (ev.pass)
                {
                    PlanOrder o = new PlanOrder();
                    o.code = f.code; o.name = f.name; o.side = "buy"; o.type = "rebalance";
                    o.amount = Money2(ev.amount);
                    o.currentAmount = cur; o.targetAmount = targetAmt;
                    o.currentWeight = curW; o.targetWeight = targetW; o.configuredWeight = w;
                    o.strategyType = role; o.confidence = conf; o.riskAmount = ev.riskAmount; o.riskPct = ev.riskPct;
                    o.invalidationRule = QpStopMatrix.InvalidationRule(role);
                    o.profitTargetRule = QpStopMatrix.ProfitRule(role);
                    o.reason = "风险预算内再平衡买入：" + QpStopMatrix.RoleLabel(role) + "策略；" + entryDetail + "；R:R " + (double.IsNaN(rr) ? "豁免（" + QpStopMatrix.RoleLabel(role) + "仓再平衡）" : rr.ToString("F2", CultureInfo.InvariantCulture));
                    o.detail = "当前 " + curW.ToString("F1", CultureInfo.InvariantCulture) + "% → 实际目标 " + targetW.ToString("F1", CultureInfo.InvariantCulture) + "%（配置 " + w.ToString("F1", CultureInfo.InvariantCulture) + "% × " + r.targetRatio.ToString("F2", CultureInfo.InvariantCulture) + "）；目标 " + M(Money2(targetAmt)) + "，本次买入 " + M(o.amount) + "（风险倒推上限，非一次性补齐）；剩余买入预算 " + M(cashLeft - o.amount) + "；单笔风险 " + ev.riskPct.ToString("F2", CultureInfo.InvariantCulture) + "%（R=止损+申赎费+跳空）";
                    o.feeNote = "预估申购费 " + (buyFee * 100).ToString("F2", CultureInfo.InvariantCulture) + "%（约 " + M(Money2(ev.amount * buyFee)) + "）；C类销售服务费已在净值扣除；15:00 前提交，按当日净值确认";
                    o.status = "ok";
                    buys.Add(o);
                    cashLeft -= o.amount;
                    equityGapLeft -= ev.amount;
                    if (equityGapLeft < 0) equityGapLeft = 0;
                    riskUsed += ev.riskAmount;
                    if (groupExposure.ContainsKey(group)) groupExposure[group] += ev.amount; else groupExposure[group] = ev.amount;
                }
                else
                {
                    PlanOrder bo = new PlanOrder();
                    bo.code = f.code; bo.name = f.name; bo.side = "buy"; bo.type = "rebalance";
                    bo.amount = Money2(Math.Min(diff, Math.Max(0, (double)cashLeft)));
                    if (bo.amount <= 0) bo.amount = Money2(diff);
                    bo.currentAmount = cur; bo.targetAmount = targetAmt;
                    bo.currentWeight = curW; bo.targetWeight = targetW; bo.configuredWeight = w;
                    bo.strategyType = role; bo.confidence = conf; bo.status = "blocked";
                    bo.gate = ev.gate; bo.blockReason = ev.message; bo.reason = ev.message;
                    bo.detail = "低配差额 " + M(Money2(diff)) + "；目标 " + M(Money2(targetAmt)) + "；当前 " + M(Money2(cur)) + "；未通过 " + ev.gate + " Gate" + (string.IsNullOrEmpty(entryDetail) ? "" : "；" + entryDetail);
                    bo.invalidationRule = QpStopMatrix.InvalidationRule(role);
                    bo.profitTargetRule = QpStopMatrix.ProfitRule(role);
                    blocked.Add(bo);
                }
            }

            // 5) Order priority: stop/take-profit sell > rebalance sell > buy. Sells never dropped by maxOrders.
            List<PlanOrder> okSells = new List<PlanOrder>();
            List<PlanOrder> otherSells = new List<PlanOrder>();
            foreach (PlanOrder o in allSells)
            {
                if (o.status == "ok" || o.status == "preschedule") okSells.Add(o); else otherSells.Add(o);
            }
            okSells.Sort(delegate(PlanOrder x, PlanOrder y)
            {
                int pa = x.type == "short" ? 0 : 1;
                int pb = y.type == "short" ? 0 : 1;
                if (pa != pb) return pa.CompareTo(pb);
                return y.amount.CompareTo(x.amount);
            });
            if (okSells.Count > cfg.maxOrders)
                r.notices.Add("卖单 " + okSells.Count + " 笔超过单日上限 " + cfg.maxOrders + " 笔：按规则卖单优先全部保留，仅压缩买单笔数");
            int buySlots = Math.Max(0, cfg.maxOrders - okSells.Count);
            buys.Sort(delegate(PlanOrder x, PlanOrder y) { return y.amount.CompareTo(x.amount); });
            List<PlanOrder> okBuys = new List<PlanOrder>();
            for (int i = 0; i < buys.Count; i++)
            {
                if (i < buySlots) okBuys.Add(buys[i]);
                else
                {
                    buys[i].status = "blocked"; buys[i].gate = "MAX_ORDERS";
                    buys[i].blockReason = "超过单日最多 " + cfg.maxOrders + " 笔限制（卖单优先占用后剩余买单 " + buySlots + " 笔），未列入今日可执行单";
                    buys[i].reason = buys[i].blockReason;
                    blocked.Add(buys[i]);
                }
            }

            List<PlanOrder> executableOrders = new List<PlanOrder>();
            executableOrders.AddRange(okSells);
            executableOrders.AddRange(okBuys);
            foreach (PlanOrder o in executableOrders) o.status = "ok";

            // 6) Outside 14:30-15:00 trading window: never label executable; mark preschedule for next trading day.
            if (!r.actionable)
            {
                int pre = 0;
                foreach (PlanOrder o in executableOrders)
                {
                    if (o.status == "ok") { o.status = "preschedule"; pre++; }
                }
                r.prescheduleCount = pre;
                if (pre > 0) r.notices.Add("当前不在 14:30–15:00 决策窗口：" + r.windowStatus + "；" + pre + " 笔订单标记为「预排」，不标注可执行，需在交易日 14:30 后刷新确认");
            }

            // 7) Assemble.
            foreach (PlanOrder o in executableOrders)
            {
                o.id = r.date + "|" + o.side + "|" + o.code + "|" + o.type;
                r.orders.Add(o);
            }
            otherSells.Sort(delegate(PlanOrder x, PlanOrder y) { return y.amount.CompareTo(x.amount); });
            foreach (PlanOrder o in otherSells)
            {
                o.id = r.date + "|" + o.side + "|" + o.code + "|" + o.type;
                r.orders.Add(o);
                if (o.status == "locked") r.lockedCount++;
                else if (o.status == "review") r.reviewCount++;
            }
            blocked.Sort(delegate(PlanOrder x, PlanOrder y)
            {
                int gx = GateRank(x.gate), gy = GateRank(y.gate);
                if (gx != gy) return gx.CompareTo(gy);
                return y.amount.CompareTo(x.amount);
            });
            foreach (PlanOrder o in blocked)
            {
                o.id = r.date + "|blocked|" + o.side + "|" + o.code + "|" + o.gate;
                r.blockedOrders.Add(o);
            }

            // Totals: executable + preschedule count as planned; locked/review excluded from executable.
            decimal buySum = 0, sellSum = 0; int exec = 0, preCnt = 0, lockCnt = 0, reviewCnt = 0;
            foreach (PlanOrder o in r.orders)
            {
                if (o.status == "ok")
                {
                    exec++; o.executable = true;
                    if (o.side == "buy") buySum += o.amount; else sellSum += o.amount;
                }
                else if (o.status == "preschedule")
                {
                    preCnt++; o.executable = false;
                    if (o.side == "buy") buySum += o.amount; else sellSum += o.amount;
                }
                else if (o.status == "locked") lockCnt++;
                else if (o.status == "review") reviewCnt++;
            }
            r.buyTotal = (double)buySum; r.sellTotal = (double)sellSum; r.executableCount = exec;
            r.prescheduleCount = preCnt; r.lockedCount = lockCnt; r.reviewCount = reviewCnt;
            r.riskUsedPct = totalAssets > 0 ? riskUsed / totalAssets * 100.0 : 0;
            r.equityAfter = Math.Round(st.TotalAmount + r.buyTotal, 2);
            // hard guarantee: never exceed target equity (rounding tolerance 0.01)
            if (r.equityAfter > targetEquity + 0.01)
                r.notices.Add("内部校验提示：计划买后持仓 ¥" + r.equityAfter.ToString("N2", CultureInfo.InvariantCulture) + " 超出目标权益 ¥" + targetEquity.ToString("N2", CultureInfo.InvariantCulture) + "，请重算");
            if (r.prescheduleCount == 0 && r.executableCount == 0 && r.lockedCount == 0 && r.reviewCount == 0 && r.blockedOrders.Count == 0)
                r.noTradeReason = "未触发再平衡带宽或类型化买卖信号";
            else if (r.executableCount == 0 && r.prescheduleCount == 0)
            {
                if (r.lockedCount > 0 && blocked.Count == 0) r.noTradeReason = "卖单因持有期保护被冻结";
                else if (blocked.Count > 0) r.noTradeReason = "仅等待：" + blocked[0].gate + " — " + blocked[0].blockReason;
                else r.noTradeReason = "当前无可执行订单";
            }
            else if (r.executableCount == 0 && r.prescheduleCount > 0)
                r.noTradeReason = "等待交易日 14:30–15:00 决策窗口确认";
            if (r.executableCount > 0)
            {
                if (buySum > 0 && sellSum > 0) r.action = "rebalance";
                else if (buySum > 0) r.action = "buy";
                else r.action = "reduce";
            }
            else r.action = "wait";

            if (audit.level == "FAIL") r.notices.Insert(0, "数据审计 FAIL：" + FirstReason(audit) + "；按防守档处理，全部买单进入未通过区，卖单转人工复核");
            else if (audit.level == "WARN") r.notices.Insert(0, "数据审计 WARN：" + FirstReason(audit) + "；仅允许卖出/风控单");
            if (r.band == "防守" && cfg.defenseNoBuy) r.notices.Insert(0, "防守档禁止主动买入（含低配补齐）；当日买入预算仅作上限展示");
            if (blocked.Count > 0) r.notices.Add("未通过 Gate 的买单 " + blocked.Count + " 笔已列入「未通过区」，不会执行；主要限制：" + blocked[0].gate + " — " + blocked[0].blockReason);
            if (r.lockedCount > 0) r.notices.Add("有 " + r.lockedCount + " 笔卖单因持有未满 " + cfg.feeGuardDays + " 天被冻结（你已开启持有期硬保护；设为 0 可关闭，仅提示赎回费）");
            if (ctx != null && ctx.historyWarnings != null)
                foreach (string w in ctx.historyWarnings) if (!string.IsNullOrEmpty(w) && !r.notices.Contains(w)) r.notices.Add(w);
            if (!double.IsNaN(drawdownPct) && drawdownPct >= 5.0)
                r.notices.Add("组合自高点回撤 " + drawdownPct.ToString("F1", CultureInfo.InvariantCulture) + "%：" + (drawdownPct >= 15 ? "熔断，禁止新增买入并冷静 5 个交易日" : (drawdownPct >= 10 ? "暂停新增买入" : "次日买入预算减半，降杠杆预警")));
            string cbn = QpCircuitBreaker.ActiveText();
            if (!string.IsNullOrEmpty(cbn) && (double.IsNaN(drawdownPct) || drawdownPct < 15)) r.notices.Add(cbn);
            if (!double.IsNaN(dailyPnlPct) && dailyPnlPct <= -cfg.dailyLossLimitPct * 100)
                r.notices.Add("单日亏损 " + dailyPnlPct.ToString("F2", CultureInfo.InvariantCulture) + "% 触及 -" + (cfg.dailyLossLimitPct * 100).ToString("F0", CultureInfo.InvariantCulture) + "% 限额：今日暂停新增风险");
            if (!double.IsNaN(weeklyPnlPct) && weeklyPnlPct <= -cfg.weeklyLossLimitPct * 100)
                r.notices.Add("本周亏损 " + weeklyPnlPct.ToString("F2", CultureInfo.InvariantCulture) + "% 触及 -" + (cfg.weeklyLossLimitPct * 100).ToString("F0", CultureInfo.InvariantCulture) + "% 限额：买入预算减半");
            if (!double.IsNaN(monthlyPnlPct) && monthlyPnlPct <= -cfg.monthlyLossLimitPct * 100)
                r.notices.Add("本月亏损 " + monthlyPnlPct.ToString("F2", CultureInfo.InvariantCulture) + "% 触及 -" + (cfg.monthlyLossLimitPct * 100).ToString("F0", CultureInfo.InvariantCulture) + "% 限额：暂停新增风险");
            return r;
        }

        static int GateRank(string gate)
        {
            string g = gate ?? "";
            if (g == "DATA") return 0;
            if (g == "DEFENSE") return 1;
            if (g == "CONFLICT") return 2;
            if (g == "FEE") return 3;
            if (g == "BUDGET") return 4;
            if (g == "ENTRY") return 5;
            if (g == "RR") return 6;
            if (g == "CAP") return 7;
            if (g == "RISK") return 8;
            if (g == "MAX_ORDERS") return 9;
            return 10;
        }
    }

    static class PlanService
    {
        static void ComputeRiskMetrics(PlanRiskContext ctx, PortfolioState st, double cash, DateTime now)
        {
            try
            {
                double current = st.TotalAmount + cash;
                double high = current;
                List<HistoryPoint> pts = HistoryStore.LoadPoints();
                if (pts != null && pts.Count > 0)
                {
                    List<HistoryPoint> valid = new List<HistoryPoint>();
                    foreach (HistoryPoint p in pts)
                    {
                        if (p == null || string.IsNullOrEmpty(p.date) || double.IsNaN(p.fundsTotal) || p.fundsTotal <= 0) continue;
                        if (string.CompareOrdinal(p.date, now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) > 0) continue;
                        valid.Add(p);
                    }
                    valid.Sort(delegate(HistoryPoint a, HistoryPoint b) { return string.CompareOrdinal(a.date, b.date); });
                    for (int i = 0; i < valid.Count; i++)
                    {
                        double v = valid[i].fundsTotal + cash;
                        if (v > high) high = v;
                    }
                    if (high > 0.01) ctx.drawdownPct = Math.Max(0, (high - current) / high * 100.0);
                    string today = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    double prevDay = double.NaN, prevWeek = double.NaN, prevMonth = double.NaN;
                    for (int i = valid.Count - 1; i >= 0; i--)
                    {
                        if (valid[i].date == today) continue;
                        if (double.IsNaN(prevDay)) prevDay = valid[i].fundsTotal + cash;
                        break;
                    }
                    int distinctBack = 0; string lastDate = "";
                    for (int i = valid.Count - 1; i >= 0 && (double.IsNaN(prevMonth) || double.IsNaN(prevWeek)); i--)
                    {
                        if (valid[i].date == today) continue;
                        if (valid[i].date == lastDate) continue;
                        lastDate = valid[i].date; distinctBack++;
                        if (distinctBack == 5 && double.IsNaN(prevWeek)) prevWeek = valid[i].fundsTotal + cash;
                        if (distinctBack == 20 && double.IsNaN(prevMonth)) prevMonth = valid[i].fundsTotal + cash;
                    }
                    if (!double.IsNaN(prevDay) && prevDay > 0) ctx.dailyPnlPct = (current / prevDay - 1.0) * 100.0;
                    if (!double.IsNaN(prevWeek) && prevWeek > 0) ctx.weeklyPnlPct = (current / prevWeek - 1.0) * 100.0;
                    if (!double.IsNaN(prevMonth) && prevMonth > 0) ctx.monthlyPnlPct = (current / prevMonth - 1.0) * 100.0;
                    if (valid.Count > 0)
                    {
                        DateTime last;
                        if (DateTime.TryParseExact(valid[valid.Count - 1].date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out last))
                            if ((now.Date - last.Date).TotalDays > 10) ctx.historyWarnings.Add("历史基准日 " + valid[valid.Count - 1].date + " 距今超过10天，回撤/损益指标可能过期");
                    }
                }
                List<QpLedgerRecord> recs = QpPlanLedger.LoadRecords();
                foreach (QpLedgerRecord rec in recs)
                {
                    if (rec == null || string.IsNullOrEmpty(rec.date)) continue;
                    if (string.CompareOrdinal(rec.date, now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) > 0) continue;
                    if (rec.totalAssets > high) high = rec.totalAssets;
                }
                ctx.highWater = high;
                if (double.IsNaN(ctx.drawdownPct) && high > 0) ctx.drawdownPct = Math.Max(0, (high - current) / high * 100.0);
            }
            catch { }
        }

        public static PlanResult BuildNow(PlanConfig cfg, PortfolioData data, PortfolioState st, QuoteSnapshot snap, bool forceFetch)
        {
            DateTime now = DateTime.Now;
            string today = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (PlanStore.HasSubmitted(today))
            {
                PlanResult locked = PlanStore.LoadResult(today);
                if (locked != null)
                {
                    locked.loadedFromLock = true;
                    if (!string.IsNullOrEmpty(locked.submittedAt))
                        locked.notices.Insert(0, "已提交订单锁定：今日不再自动重算覆盖（提交于 " + locked.submittedAt + "），仅保留账本修订记录");
                    return locked;
                }
            }
            Dictionary<string, KlineSeries> series = new Dictionary<string, KlineSeries>();
            if (st != null && st.ActiveFunds != null)
            {
                foreach (PortfolioFund f in st.ActiveFunds)
                {
                    string m, c, label;
                    if (!KlineService.ResolveFundProxy(f, out m, out c, out label)) continue;
                    try
                    {
                        KlineSeries ks = KlineService.LoadOrFetch(m, c, "etf", "day", 160, forceFetch);
                        if (ks != null) series[f.code] = ks;
                    }
                    catch { }
                }
            }
            PlanRiskContext ctx = new PlanRiskContext();
            if (cfg == null) cfg = new PlanConfig();
            PlanStore.NormalizeConfig(cfg);
            ctx.hasSnapshot = snap != null;
            if (snap != null)
            {
                ctx.snapshotDate = snap.time ?? "";
                ctx.snapshotTradeDate = snap.tradeDate ?? "";
                ctx.scTotal = snap.scTotal;
                ctx.dataComplete = snap.dataComplete;
                ctx.dataMissing = snap.dataMissing ?? "";
                ctx.sourceSummary = snap.sourceSummary ?? "";
                ctx.warnings = snap.warnings ?? "";
                ctx.tradingDayHint = snap.tradingDay;
            }
            ComputeRiskMetrics(ctx, st, (double)PlanEngine.GetCash(cfg), now);
            // cash / holdings base date stale check
            string cashBase = cfg.cashUpdatedAt;
            if (string.IsNullOrEmpty(cashBase) && data != null) cashBase = data.openingDate ?? "";
            DateTime cb;
            if (!string.IsNullOrEmpty(cashBase) && DateTime.TryParseExact(cashBase, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out cb))
            {
                int days = (int)(now.Date - cb.Date).TotalDays;
                if (days > cfg.cashStaleDays)
                    ctx.historyWarnings.Add("现金/持仓基准日 " + cashBase + " 已 " + days + " 天未更新（阈值 " + cfg.cashStaleDays + " 天），请核对可用现金与持仓金额");
            }
            string band = snap == null ? "防守" : (string.IsNullOrEmpty(snap.band) ? "中性" : snap.band);
            PlanResult r = PlanEngine.Build(cfg, st, data, band, series, now, false, ctx);
            if (snap == null)
                r.bandReason = "无行情快照 → 强制防守档（不再默认中性 85%） · " + r.bandReason;
            else
                r.bandReason = r.bandReason + " · 总览评分 " + snap.scTotal + " 分 → " + band;
            if (r.notices.Count == 0 || r.bandReason.Length > 0) { }
            return r;
        }
    }

    static class PlanText
    {
        public static string Build(PlanResult r)
        {
            StringBuilder sb = new StringBuilder();
            if (r == null) return "无操作单";
            if (!r.ok) return "无法生成操作单：" + r.error;
            string when = r.generatedAt ?? "";
            if (string.IsNullOrEmpty(when)) when = r.date;
            else if (!when.StartsWith(r.date)) when = r.date + " " + when;
            string ver = string.IsNullOrEmpty(r.ruleVersion) ? "3.0" : r.ruleVersion;
            sb.AppendLine("枢机 QuantPivot v" + ver + " · 今日操作单（" + when + "）");
            sb.AppendLine("档位：" + r.band + " · 目标权益 " + (r.targetRatio * 100).ToString("F0", CultureInfo.InvariantCulture) + "% · 依据：" + r.bandReason);
            sb.AppendLine("总资产 ¥" + r.totalAssets.ToString("N2", CultureInfo.InvariantCulture) + " · 现金 ¥" + r.cash.ToString("N2", CultureInfo.InvariantCulture) + " · 目标权益 ¥" + r.targetEquity.ToString("N2", CultureInfo.InvariantCulture) + " · 当日买入预算 ¥" + r.buyBudget.ToString("N2", CultureInfo.InvariantCulture));
            sb.AppendLine("数据审计：" + (string.IsNullOrEmpty(r.dataStatus) ? "PASS" : r.dataStatus) + " · " + (r.dataReasons != null && r.dataReasons.Count > 0 ? string.Join("；", r.dataReasons.ToArray()) : "通过"));
            sb.AppendLine("窗口：" + r.windowStatus + (r.actionable ? "（可执行）" : "（不标注可执行）"));
            sb.AppendLine("可执行 " + r.executableCount + " 笔 · 预排 " + r.prescheduleCount + " 笔（买 ¥" + r.buyTotal.ToString("N2", CultureInfo.InvariantCulture) + " / 卖 ¥" + r.sellTotal.ToString("N2", CultureInfo.InvariantCulture) + "） · 冻结 " + r.lockedCount + " 笔 · 待复核 " + r.reviewCount + " 笔 · 未通过买单 " + (r.blockedOrders == null ? 0 : r.blockedOrders.Count) + " 笔 · 单笔风险累计 " + r.riskUsedPct.ToString("F2", CultureInfo.InvariantCulture) + "%");
            if (!string.IsNullOrEmpty(r.noTradeReason)) sb.AppendLine("当前结论：" + r.noTradeReason);
            sb.AppendLine("说明：场外基金 15:00 截止；14:30–14:45 决策，14:45–14:50 重算，14:50–15:00 最后确认；15:00 后为下一交易日预排。买入预算=min(可用已结算现金, max(0, 目标权益−当前持仓))；卖出回款未到账前不计入现金。");
            sb.AppendLine();
            if (r.orders.Count == 0) sb.AppendLine("（无订单）");
            foreach (PlanOrder o in r.orders)
            {
                string tag = "";
                if (o.status == "locked") tag = "【冻结】";
                else if (o.status == "review") tag = "【转人工复核】";
                else if (o.status == "preschedule") tag = "【预排·不可执行】";
                else tag = "【可执行】";
                sb.AppendLine(tag + (o.side == "sell" ? "卖出 " : "买入 ") + o.code + " " + o.name + "  ¥" + o.amount.ToString("N2", CultureInfo.InvariantCulture) + (o.side == "buy" ? " · 单笔风险 " + o.riskPct.ToString("F2", CultureInfo.InvariantCulture) + "%（¥" + o.riskAmount.ToString("N2", CultureInfo.InvariantCulture) + "）" : ""));
                sb.AppendLine("  当前 " + o.currentWeight.ToString("F1", CultureInfo.InvariantCulture) + "% → 实际目标 " + o.targetWeight.ToString("F1", CultureInfo.InvariantCulture) + "%（配置 " + o.configuredWeight.ToString("F1", CultureInfo.InvariantCulture) + "%）｜" + QpStopMatrix.RoleLabel(o.strategyType) + "仓｜" + o.reason);
                if (!string.IsNullOrEmpty(o.detail)) sb.AppendLine("  " + o.detail);
                if (!string.IsNullOrEmpty(o.invalidationRule)) sb.AppendLine("  失效条件：" + o.invalidationRule);
                if (!string.IsNullOrEmpty(o.profitTargetRule)) sb.AppendLine("  止盈纪律：" + o.profitTargetRule);
                if (!string.IsNullOrEmpty(o.feeNote)) sb.AppendLine("  费用/确认：" + o.feeNote);
                if (o.status == "locked" && !string.IsNullOrEmpty(o.lockReason)) sb.AppendLine("  冻结原因：" + o.lockReason);
                if (o.status == "review" && !string.IsNullOrEmpty(o.lockReason)) sb.AppendLine("  复核原因：" + o.lockReason);
            }
            if (r.blockedOrders != null && r.blockedOrders.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("未通过 Gate 的买单（未通过区，不执行）：");
                foreach (PlanOrder o in r.blockedOrders)
                    sb.AppendLine(" × " + o.code + " " + o.name + " 目标差额 ¥" + o.amount.ToString("N2", CultureInfo.InvariantCulture) + " [" + o.gate + "] " + o.blockReason);
            }
            if (r.notices.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("提示与约束：");
                foreach (string n in r.notices) sb.AppendLine(" · " + n);
            }
            sb.AppendLine();
            sb.AppendLine("免责声明：以上由规则引擎按您设定的目标模板、类型化止损与风险预算生成，不构成投资建议；交易请在支付宝由本人确认，不自动下单。");
            return sb.ToString();
        }
    }

    static class PlanCli
    {
        public static void Dump(string path)
        {
            AppConfig cfg = ConfigStore.Load();
            PortfolioData data = PortfolioStore.LoadOrMigrate(cfg);
            PortfolioState st = PortfolioStore.BuildState(data);
            QuoteSnapshot snap = HistoryStore.LoadLatest();
            if (snap == null) { try { snap = new Collector().Fetch(cfg); } catch { } }
            PlanConfig pcfg = PlanStore.LoadConfig(data);
            PlanResult r = PlanService.BuildNow(pcfg, data, st, snap, false);
            PlanStore.SaveResult(r);
            File.WriteAllText(path, PlanText.Build(r), new UTF8Encoding(false));
        }
    }
}
