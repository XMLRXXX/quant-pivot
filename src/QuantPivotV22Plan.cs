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

    class AssetPoint
    {
        public string date { get; set; }
        public double totalAssets { get; set; }
        public AssetPoint() { date = ""; }
    }

    class PlanConfig
    {
        // 配置结构版本：v4 统一“现金是独立仓位”口径；旧配置在 Load/Normalize 时迁移
        public int configVersion { get; set; }
        public double cash { get; set; }
        // 最低保留现金：硬底线；目标现金=max(总资产×档位目标现金比例, 最低保留现金)
        public double minCashReserve { get; set; }
        // 现金模式：custom=手工目标权重；auto=自动权重（按当前持仓金额占比，不覆盖手工权重）
        public string cashMode { get; set; }
        // 档位目标现金比例（占总资产）：推荐 进攻10% / 中性20% / 防守35%
        public double cashRatioAttack { get; set; }
        public double cashRatioNeutral { get; set; }
        public double cashRatioDefense { get; set; }
        // 旧字段保留用于同步/兼容；新口径以 cashRatio* 为准，Normalize 会回写为 1-cashRatio
        public double attackRatio { get; set; }
        public double neutralRatio { get; set; }
        public double defenseRatio { get; set; }
        // 分批方式：auto=按缺口/总资产自动（≤3% 1天，3–10% 2天，>10% 3天）；fixed=固定天数；once=一次性
        public string batchMode { get; set; }
        public int batchFixedDays { get; set; }
        // 旧字段：保留给旧配置迁移与兼容（fixed 模式按 100/dailyBuyPct 反推天数）
        public double dailyBuyPct { get; set; }
        public const double DefaultDailyBuyPct = 33.0;
        public int batchPlannedDays { get; set; }
        // 风控历史只记录“当时持仓+当时现金”，避免同步/清理演示数据被误算成盈亏
        public List<AssetPoint> assetHistory { get; set; }
        // 分批止盈已执行档位：bit1=+1R 已卖，bit2=+2R 已卖
        public Dictionary<string, int> takeProfitDone { get; set; }
        public double band { get; set; }            // 卫星仓再平衡带宽（百分点）
        public double coreBand { get; set; }        // 核心仓再平衡带宽（百分点，默认5）
        public double minDiff { get; set; }
        public double minTrade { get; set; }       // 单笔最低买入金额（基金级 minBuyAmount 可覆盖）
        public double minRedeemAmount { get; set; } // 单笔最低赎回金额/份额门槛（不再与买入共用 100）
        public int maxOrders { get; set; }
        public bool enableShortTerm { get; set; }
        public int feeGuardDays { get; set; }
        public List<PlanTarget> targets { get; set; }
        public bool isDefault { get; set; }
        // v3.0 risk parameters (defaults keep old plan.json compatible)
        public double riskPerTradePct { get; set; }     // 0.0075 = 0.75%
        public double maxDailyRiskPct { get; set; }     // 0.02 = 2%
        public double maxFundPct { get; set; }          // 旧字段：保留兼容；新口径用 coreMaxFundPct / satMaxFundPct
        public double maxClusterPct { get; set; }       // 35%
        public double coreMaxFundPct { get; set; }      // 核心单只上限（% 总资产）默认40
        public double satMaxFundPct { get; set; }       // 卫星单只上限（% 总资产）默认20
        public double top2MaxPct { get; set; }          // 前两大持仓合计上限（% 总资产）默认60
        public double riskContribMaxPct { get; set; }   // 单只风险贡献上限（%）默认35
        public double coreMinPct { get; set; }          // 核心配置占比参考下限（占目标权益）默认50
        public double coreMaxPct { get; set; }          // 核心配置占比参考上限默认60
        public double satMinPct { get; set; }           // 卫星配置占比参考下限默认40
        public double satMaxPct { get; set; }           // 卫星配置占比参考上限默认50
        public int stopCooldownDays { get; set; }       // 止损/止盈后冷静期（交易日）默认5
        public int rebalanceCooldownDays { get; set; }  // 普通再平衡卖出后冷静期（交易日）默认2
        // 档位两日确认状态（持久化在 plan.json）
        public string stableBand { get; set; }
        public string pendingBand { get; set; }
        public int pendingBandDays { get; set; }
        public string pendingBandDate { get; set; }
        // 大额目标再平衡卖出分两日：代码 -> 本批起始交易日
        public Dictionary<string, string> rebalanceSellStart { get; set; }
        public bool defenseNoBuy { get; set; }
        public bool takeProfitEnabled { get; set; }
        public double trailingDrawdownPct { get; set; }
        public double dailyLossLimitPct { get; set; }   // 0.02 = 2%
        public double weeklyLossLimitPct { get; set; }  // 0.05 = 5%
        public double monthlyLossLimitPct { get; set; } // 0.10 = 10%
        public string cashUpdatedAt { get; set; }
        public int cashStaleDays { get; set; }
        // 跨日分批建仓：本轮起始交易日（持久化在 plan.json），按剩余缺口÷剩余交易日摊分批预算
        public string batchStartDate { get; set; }
        // 独立定投模块（独立于每日再平衡操作单）
        public List<DcaPlan> dcaPlans { get; set; }
        public List<DcaRun> dcaRuns { get; set; }

        public PlanConfig()
        {
            configVersion = 4;
            cash = 0;
            minCashReserve = 0;
            cashMode = "custom";
            cashRatioAttack = 0.10;
            cashRatioNeutral = 0.20;
            cashRatioDefense = 0.35;
            attackRatio = 0.90;
            neutralRatio = 0.80;
            defenseRatio = 0.65;
            batchMode = "auto";
            batchFixedDays = 3;
            batchPlannedDays = 0;
            dailyBuyPct = DefaultDailyBuyPct;
            assetHistory = new List<AssetPoint>();
            takeProfitDone = new Dictionary<string, int>();
            band = 3.0;
            coreBand = 5.0;
            minDiff = 200;
            minTrade = 100;
            minRedeemAmount = 1;
            maxOrders = 4;
            enableShortTerm = true;
            feeGuardDays = 0; // v3.4: 默认不冻结卖单，只提示赎回费；需要硬保护可自行设为 7 等天数
            targets = new List<PlanTarget>();
            isDefault = true;
            riskPerTradePct = 0.0075;
            maxDailyRiskPct = 0.02;
            maxFundPct = 40.0;
            maxClusterPct = 35.0;
            coreMaxFundPct = 40.0;
            satMaxFundPct = 20.0;
            top2MaxPct = 60.0;
            riskContribMaxPct = 35.0;
            coreMinPct = 50.0;
            coreMaxPct = 60.0;
            satMinPct = 40.0;
            satMaxPct = 50.0;
            stopCooldownDays = 5;
            rebalanceCooldownDays = 2;
            stableBand = "";
            pendingBand = "";
            pendingBandDays = 0;
            pendingBandDate = "";
            rebalanceSellStart = new Dictionary<string, string>();
            defenseNoBuy = true;
            takeProfitEnabled = true;
            trailingDrawdownPct = 8.0;
            dailyLossLimitPct = 0.02;
            weeklyLossLimitPct = 0.05;
            monthlyLossLimitPct = 0.10;
            cashUpdatedAt = "";
            cashStaleDays = 15;
            batchStartDate = "";
            dcaPlans = new List<DcaPlan>();
            dcaRuns = new List<DcaRun>();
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
        public string stopKind = "";
        public int takeProfitTier;
        public bool executable;
        public string batchNote = "";
    }

    class PlanResult
    {
        public string ruleVersion = "4.0";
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
        public string configError = "";
        public double targetWeightSum;
        public double minCashReserve;
        public int batchDays = 3, batchDay = 1, batchRemainDays = 3;
        public string batchStartDate = "";
        public double dailyBudgetBase;
        public double batchRemainingGap;
        public double rawBuyBudget;
        // v4 统一现金/仓位与策略解释
        public string cashMode = "custom";
        public double cashRatio;
        public double targetCash;
        public double currentEquity;
        public double scoreCoverage = 100;
        public string batchMode = "auto";
        public string confirmNote = "";
        public List<string> positionLines = new List<string>();
        public List<string> strategyLines = new List<string>();

        public PlanResult()
        {
            orders = new List<PlanOrder>(); notices = new List<string>(); lookthrough = new List<LookStock>();
            blockedOrders = new List<PlanOrder>(); dataReasons = new List<string>();
            positionLines = new List<string>(); strategyLines = new List<string>();
            targetRatio = 0.80;
        }
    }

    static class PlanStore
    {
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
            return 0; // 面向大众：不预置任何基金代码的默认目标权重
        }

        public static bool ValidBand(string s)
        {
            return s == "进攻" || s == "中性" || s == "防守";
        }

        static double Clamp01(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return 0;
            return Math.Max(0, Math.Min(1, v));
        }

        static void NormalizeConfigCore(PlanConfig cfg)
        {
            if (cfg.targets == null) cfg.targets = new List<PlanTarget>();
            // v4 配置迁移：旧版 attackRatio/neutralRatio/defenseRatio 是“权益比例”，等价换算为目标现金比例
            if (cfg.configVersion < 4)
            {
                double oldA = cfg.attackRatio > 0 ? cfg.attackRatio : 1.0;
                double oldN = cfg.neutralRatio > 0 ? cfg.neutralRatio : 0.85;
                double oldD = cfg.defenseRatio > 0 ? cfg.defenseRatio : 0.70;
                cfg.cashRatioAttack = Clamp01(1.0 - oldA);
                cfg.cashRatioNeutral = Clamp01(1.0 - oldN);
                cfg.cashRatioDefense = Clamp01(1.0 - oldD);
                cfg.configVersion = 4;
            }
            if (string.IsNullOrEmpty(cfg.cashMode)) cfg.cashMode = "custom";
            cfg.cashMode = cfg.cashMode.Trim().ToLowerInvariant();
            if (cfg.cashMode != "auto") cfg.cashMode = "custom";
            if (double.IsNaN(cfg.cashRatioAttack) || cfg.cashRatioAttack < 0 || cfg.cashRatioAttack > 1) cfg.cashRatioAttack = 0.10;
            if (double.IsNaN(cfg.cashRatioNeutral) || cfg.cashRatioNeutral < 0 || cfg.cashRatioNeutral > 1) cfg.cashRatioNeutral = 0.20;
            if (double.IsNaN(cfg.cashRatioDefense) || cfg.cashRatioDefense < 0 || cfg.cashRatioDefense > 1) cfg.cashRatioDefense = 0.35;
            // 旧字段回写为权益比例，兼容同步/旧界面读取
            cfg.attackRatio = 1.0 - cfg.cashRatioAttack;
            cfg.neutralRatio = 1.0 - cfg.cashRatioNeutral;
            cfg.defenseRatio = 1.0 - cfg.cashRatioDefense;
            if (string.IsNullOrEmpty(cfg.batchMode)) cfg.batchMode = "auto";
            cfg.batchMode = cfg.batchMode.Trim().ToLowerInvariant();
            if (cfg.batchMode != "auto" && cfg.batchMode != "fixed" && cfg.batchMode != "once") cfg.batchMode = "auto";
            if (cfg.batchFixedDays <= 0) cfg.batchFixedDays = Math.Max(1, Math.Min(10, (int)Math.Round(100.0 / Math.Max(1.0, cfg.dailyBuyPct <= 0 ? PlanConfig.DefaultDailyBuyPct : cfg.dailyBuyPct), MidpointRounding.AwayFromZero)));
            if (cfg.batchFixedDays > 10) cfg.batchFixedDays = 10;
            if (cfg.batchPlannedDays < 0 || cfg.batchPlannedDays > 10) cfg.batchPlannedDays = 0;
            if (cfg.minCashReserve < 0) cfg.minCashReserve = 0;
            if (cfg.dailyBuyPct <= 0 || cfg.dailyBuyPct > 100) cfg.dailyBuyPct = PlanConfig.DefaultDailyBuyPct;
            if (cfg.batchStartDate == null) cfg.batchStartDate = "";
            DateTime bsd;
            if (!string.IsNullOrEmpty(cfg.batchStartDate) && !DateTime.TryParseExact(cfg.batchStartDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out bsd)) cfg.batchStartDate = "";
            if (cfg.dcaPlans == null) cfg.dcaPlans = new List<DcaPlan>();
            if (cfg.dcaRuns == null) cfg.dcaRuns = new List<DcaRun>();
            if (cfg.assetHistory == null) cfg.assetHistory = new List<AssetPoint>();
            if (cfg.takeProfitDone == null) cfg.takeProfitDone = new Dictionary<string, int>();
            if (cfg.rebalanceSellStart == null) cfg.rebalanceSellStart = new Dictionary<string, string>();
            if (cfg.coreMaxFundPct <= 0) cfg.coreMaxFundPct = 40.0;
            if (cfg.satMaxFundPct <= 0) cfg.satMaxFundPct = 20.0;
            if (cfg.top2MaxPct <= 0) cfg.top2MaxPct = 60.0;
            if (cfg.riskContribMaxPct <= 0) cfg.riskContribMaxPct = 35.0;
            if (cfg.coreBand <= 0) cfg.coreBand = 5.0;
            if (cfg.band <= 0) cfg.band = 3.0;
            if (cfg.coreMinPct <= 0) cfg.coreMinPct = 50.0;
            if (cfg.coreMaxPct <= 0) cfg.coreMaxPct = 60.0;
            if (cfg.satMinPct <= 0) cfg.satMinPct = 40.0;
            if (cfg.satMaxPct <= 0) cfg.satMaxPct = 50.0;
            if (cfg.stopCooldownDays < 0) cfg.stopCooldownDays = 5;
            if (cfg.rebalanceCooldownDays < 0) cfg.rebalanceCooldownDays = 2;
            if (cfg.maxFundPct <= 0) cfg.maxFundPct = cfg.coreMaxFundPct;
            if (cfg.maxClusterPct <= 0) cfg.maxClusterPct = 35.0;
            if (!ValidBand(cfg.stableBand ?? "")) cfg.stableBand = "";
            if (!ValidBand(cfg.pendingBand ?? "")) { cfg.pendingBand = ""; cfg.pendingBandDays = 0; cfg.pendingBandDate = ""; }
            if (cfg.pendingBandDate == null) cfg.pendingBandDate = "";
            if (cfg.pendingBandDays < 0) cfg.pendingBandDays = 0;
            if (cfg.stableBand == "") { cfg.pendingBand = ""; cfg.pendingBandDays = 0; cfg.pendingBandDate = ""; }
            // 只保留合法日期且每天一个点，按日期排序；最多保留 500 个交易日
            Dictionary<string, AssetPoint> byDate = new Dictionary<string, AssetPoint>();
            foreach (AssetPoint ap in cfg.assetHistory)
            {
                if (ap == null || string.IsNullOrEmpty(ap.date)) continue;
                DateTime d;
                if (!DateTime.TryParseExact(ap.date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) continue;
                if (double.IsNaN(ap.totalAssets) || double.IsInfinity(ap.totalAssets) || ap.totalAssets <= 0) continue;
                AssetPoint x = new AssetPoint(); x.date = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); x.totalAssets = ap.totalAssets;
                byDate[x.date] = x;
            }
            cfg.assetHistory = new List<AssetPoint>(byDate.Values);
            cfg.assetHistory.Sort(delegate(AssetPoint a, AssetPoint b) { return string.CompareOrdinal(a.date, b.date); });
            if (cfg.assetHistory.Count > 500) cfg.assetHistory.RemoveRange(0, cfg.assetHistory.Count - 500);
            if (cfg.minTrade <= 0) cfg.minTrade = 100;
            if (cfg.minRedeemAmount <= 0) cfg.minRedeemAmount = 1;
            if (cfg.maxOrders <= 0) cfg.maxOrders = 4;
            if (cfg.feeGuardDays < 0) cfg.feeGuardDays = 0;
            if (cfg.riskPerTradePct <= 0) cfg.riskPerTradePct = 0.0075;
            if (cfg.maxDailyRiskPct <= 0) cfg.maxDailyRiskPct = 0.02;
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

        public static void NormalizeConfig(PlanConfig cfg)
        {
            if (cfg == null) return;
            NormalizeConfigCore(cfg);
        }

        public static PlanConfig LoadConfig(PortfolioData data)
        {
            PlanConfig cfg = null;
            bool loaded = false;
            try
            {
                if (File.Exists(ConfigPath))
                {
                    string raw = File.ReadAllText(ConfigPath, Encoding.UTF8);
                    cfg = Api.Deserialize<PlanConfig>(raw);
                    if (cfg != null)
                    {
                        loaded = true; cfg.isDefault = false;
                        // 旧 plan.json 没有 configVersion / batchMode：显式迁移，避免反序列化默认值掩盖旧口径
                        if (raw.IndexOf("\"configVersion\"", StringComparison.Ordinal) < 0) cfg.configVersion = 0;
                        if (raw.IndexOf("\"batchMode\"", StringComparison.Ordinal) < 0)
                        {
                            // 旧版 33% → 固定 3 天；100% → 一次性
                            if (cfg.dailyBuyPct >= 99.5) { cfg.batchMode = "once"; cfg.batchFixedDays = 1; }
                            else { cfg.batchMode = "fixed"; cfg.batchFixedDays = Math.Max(1, Math.Min(10, (int)Math.Round(100.0 / Math.Max(1.0, cfg.dailyBuyPct), MidpointRounding.AwayFromZero))); }
                        }
                    }
                }
            }
            catch { cfg = null; loaded = false; }
            bool changed = false;
            if (cfg == null) { cfg = new PlanConfig(); changed = true; }
            NormalizeConfig(cfg);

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
                        nt.weight = 0; // 新持仓不预置任何权重，由用户自行配置
                        nt.strategyType = AutoStrategy(f, nt.code);
                        nt.benchmark = DefaultBenchmark(f);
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

        public static double TargetWeightSum(PlanConfig cfg)
        {
            double sum = 0;
            if (cfg != null && cfg.targets != null)
                foreach (PlanTarget t in cfg.targets) if (t != null) sum += t.weight;
            return sum;
        }

        public static double TotalHoldings(PortfolioState st)
        {
            double sum = 0;
            if (st == null || st.ActiveFunds == null) return 0;
            foreach (PortfolioFund f in st.ActiveFunds)
            {
                if (f == null) continue;
                FundPosition pos = PortfolioStore.GetPosition(st, f.code);
                if (pos != null && pos.amount > 0) sum += pos.amount;
            }
            return sum;
        }

        // 有效目标权重：自定义=手工权重；自动=当前持仓金额占比（不覆盖/不改写 plan.json 的手工权重）
        public static Dictionary<string, double> EffectiveWeights(PlanConfig cfg, PortfolioState st)
        {
            Dictionary<string, double> map = new Dictionary<string, double>();
            if (st == null || st.ActiveFunds == null) return map;
            bool auto = cfg != null && string.Equals(cfg.cashMode ?? "", "auto", StringComparison.OrdinalIgnoreCase);
            if (auto)
            {
                double sum = TotalHoldings(st);
                foreach (PortfolioFund f in st.ActiveFunds)
                {
                    if (f == null || string.IsNullOrEmpty(f.code)) continue;
                    FundPosition pos = PortfolioStore.GetPosition(st, f.code);
                    double cur = pos == null ? 0 : Math.Max(0, pos.amount);
                    map[f.code] = sum > 0.005 ? cur / sum * 100.0 : 0;
                }
            }
            else
            {
                foreach (PortfolioFund f in st.ActiveFunds)
                    if (f != null && !string.IsNullOrEmpty(f.code)) map[f.code] = WeightOf(cfg, f.code);
            }
            return map;
        }

        public static double EffectiveWeight(PlanConfig cfg, PortfolioState st, string code)
        {
            Dictionary<string, double> m = EffectiveWeights(cfg, st);
            double w;
            return m.TryGetValue(code ?? "", out w) ? w : 0;
        }

        public static double CashRatioForBand(PlanConfig cfg, string band)
        {
            if (cfg == null) cfg = new PlanConfig();
            if ((band ?? "").IndexOf("进攻") >= 0) return Math.Max(0, Math.Min(1, cfg.cashRatioAttack));
            if ((band ?? "").IndexOf("防守") >= 0) return Math.Max(0, Math.Min(1, cfg.cashRatioDefense));
            return Math.Max(0, Math.Min(1, cfg.cashRatioNeutral));
        }

        // 操作单生成前的配置闸门：重复目标、孤立目标；自定义模式要求权重合计=100%，自动模式要求有持仓
        public static string ValidateConfig(PlanConfig cfg, PortfolioState st)
        {
            if (cfg == null || cfg.targets == null) return "目标配置为空";
            HashSet<string> seen = new HashSet<string>();
            HashSet<string> active = new HashSet<string>();
            if (st != null && st.ActiveFunds != null)
                foreach (PortfolioFund f in st.ActiveFunds) if (f != null && !string.IsNullOrEmpty(f.code)) active.Add(f.code);
            double sum = 0;
            foreach (PlanTarget t in cfg.targets)
            {
                if (t == null) continue;
                string c = (t.code ?? "").Trim();
                if (c.Length == 0) return "存在空代码的目标配置";
                if (!seen.Add(c)) return "目标配置存在重复基金 " + c;
                if (t.weight < 0 || double.IsNaN(t.weight) || double.IsInfinity(t.weight)) return "基金 " + c + " 目标权重非法";
                if (active.Count > 0 && !active.Contains(c)) return "目标配置包含非当前持仓基金 " + c + "（请先清理孤立目标）";
                sum += t.weight;
            }
            foreach (string c in active)
                if (!seen.Contains(c)) return "持仓 " + c + " 缺少目标权重";
            bool auto = string.Equals(cfg.cashMode ?? "", "auto", StringComparison.OrdinalIgnoreCase);
            if (auto)
            {
                if (TotalHoldings(st) <= 0.01) return "自动配置模式需要至少一只持仓金额大于 0 的基金；当前持仓合计为 0，请改回自定义模式或先录入持仓";
                return "";
            }
            if (Math.Abs(sum - 100.0) > 0.05)
                return "目标权重合计 " + sum.ToString("0.##", CultureInfo.InvariantCulture) + "%，必须等于 100%";
            return "";
        }

        // 记录每日风控基准点（持仓+当时现金），同日覆盖；ComputeRiskMetrics 计算时只读取今天之前的历史
        public static void RecordAssetPoint(PlanConfig cfg, string date, double totalAssets)
        {
            if (cfg == null || string.IsNullOrEmpty(date) || double.IsNaN(totalAssets) || totalAssets <= 0) return;
            try
            {
                if (cfg.assetHistory == null) cfg.assetHistory = new List<AssetPoint>();
                bool changed = false;
                AssetPoint found = null;
                foreach (AssetPoint ap in cfg.assetHistory) if (ap != null && ap.date == date) { found = ap; break; }
                if (found == null)
                {
                    AssetPoint np = new AssetPoint(); np.date = date; np.totalAssets = totalAssets;
                    cfg.assetHistory.Add(np); changed = true;
                }
                else if (Math.Abs(found.totalAssets - totalAssets) > 0.005)
                {
                    found.totalAssets = totalAssets; changed = true;
                }
                if (changed)
                {
                    NormalizeConfig(cfg);
                    SaveConfig(cfg);
                }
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
            if (n.IndexOf("纳斯达克") >= 0 || n.IndexOf("纳指") >= 0 || n.IndexOf("标普") >= 0 || n.IndexOf("沪深300") >= 0 || n.IndexOf("中证") >= 0 || n.IndexOf("红利") >= 0) return "core";
            if (string.IsNullOrEmpty(f.etfCode) && (n.IndexOf("混合") >= 0 || n.IndexOf("主动") >= 0 || n.IndexOf("精选") >= 0 || n.IndexOf("成长") >= 0)) return "value";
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
                if (!string.IsNullOrEmpty(r.ruleVersion))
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
                if (t == null || t.code != code || PortfolioStore.NormalizeTradeType(t.type) != "sell") continue;
                string stt = string.IsNullOrEmpty(t.status) ? "confirmed" : t.status.Trim().ToLowerInvariant();
                if (stt != "confirmed") continue;
                DateTime d;
                if (!DateTime.TryParseExact(t.date ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) continue;
                if (d.Date > now.Date) continue;
                if (d > last) last = d;
            }
            if (last == DateTime.MinValue) return -1;
            return (int)Math.Max(0, (now.Date - last.Date).TotalDays);
        }

        internal static int LastSellTradingDaysAgo(PortfolioData data, string code, DateTime now, out bool wasStop)
        {
            wasStop = false;
            if (data == null || data.trades == null) return -1;
            DateTime last = DateTime.MinValue; string lastNote = "";
            foreach (TradeRecord t in data.trades)
            {
                if (t == null || t.code != code || PortfolioStore.NormalizeTradeType(t.type) != "sell") continue;
                string stt = string.IsNullOrEmpty(t.status) ? "confirmed" : t.status.Trim().ToLowerInvariant();
                if (stt != "confirmed") continue;
                DateTime d;
                if (!DateTime.TryParseExact(t.date ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) continue;
                if (d.Date > now.Date) continue;
                if (d >= last) { last = d; lastNote = t.note ?? ""; }
            }
            if (last == DateTime.MinValue) return -1;
            string n = lastNote ?? "";
            wasStop = n.IndexOf("止损") >= 0 || n.IndexOf("止盈") >= 0 || n.IndexOf("移动止盈") >= 0 || n.IndexOf("ATR") >= 0 || n.IndexOf("时间止损") >= 0;
            return Math.Max(0, QpTradeCalendar.TradingDaysBetween(last.Date, now.Date));
        }

        internal static double HoldingTradingDays(PortfolioData data, string code, DateTime now)
        {
            // 期初快照日期不是实际买入日；时间止损只对建账后真实买入的份额生效。
            // 仅存在期初快照时返回 0，表示“持有期未知，不触发时间止损”。
            DateTime earliest = now.Date;
            bool found = false;
            if (data != null && data.trades != null)
                foreach (TradeRecord t in data.trades)
                {
                    if (t == null || t.code != code || PortfolioStore.NormalizeTradeType(t.type) != "buy") continue;
                    string stt = string.IsNullOrEmpty(t.status) ? "confirmed" : t.status.Trim().ToLowerInvariant();
                    if (stt != "confirmed") continue;
                    DateTime d;
                    if (DateTime.TryParseExact(t.date ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) && d.Date <= now.Date) { if (!found || d < earliest) earliest = d; found = true; }
                }
            if (!found) return 0;
            return QpTradeCalendar.TradingDaysBetween(earliest.Date, now.Date);
        }

        static double GainPct(double cur, double profit)
        {
            double cost = cur - profit;
            if (cost <= 0.01) return 0;
            return profit / cost * 100.0;
        }

        static bool EvaluateEntry(string role, List<Bar> bars, List<Bar> benchBars, double buyFeeRate, double redemptionFeeRate, PlanConfig cfg,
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
            double ext20Pct = !double.IsNaN(t.ma20) && t.ma20 > 0 ? (c / t.ma20 - 1.0) * 100.0 : double.NaN;
            // 20日相对沪深300超额：卫星仓必须为正（不追弱势）；基准缺失时不允许卫星仓买入
            double rs20 = double.NaN;
            if (benchBars != null && benchBars.Count > 20 && bars.Count > 20 && bars[bars.Count - 21].close > 0 && benchBars[benchBars.Count - 21].close > 0)
            {
                double fundRet = c / bars[bars.Count - 21].close - 1.0;
                double benchRet = benchBars[benchBars.Count - 1].close / benchBars[benchBars.Count - 21].close - 1.0;
                rs20 = (fundRet - benchRet) * 100.0;
            }
            bool satellite = role == "trend" || role == "reversal";
            if (satellite)
            {
                if (double.IsNaN(rs20)) { reason = "沪深300基准K线不足，无法验证20日相对强弱；卫星仓（趋势/反转）暂不允许买入"; return false; }
                if (rs20 <= 0) { reason = "20日相对沪深300超额 " + rs20.ToString("F2", CultureInfo.InvariantCulture) + "% ≤ 0，弱势基金不买（卫星仓要求相对强弱为正）"; return false; }
            }
            // 全角色统一不追涨：偏离MA20超过8%禁止买入
            if (!double.IsNaN(ext20Pct) && ext20Pct > 8.0)
            {
                reason = "现价高于MA20 " + ext20Pct.ToString("F1", CultureInfo.InvariantCulture) + "%（>8%），不追涨";
                return false;
            }
            if (role == "core" || role == "value")
            {
                if (double.IsNaN(t.ma60) || c < t.ma60)
                {
                    reason = (role == "core" ? "核心" : "价值") + "仓只做再平衡：代理收盘 " + c.ToString("F2", CultureInfo.InvariantCulture) + " 低于 MA60 " + (double.IsNaN(t.ma60) ? "—" : t.ma60.ToString("F2", CultureInfo.InvariantCulture)) + "，不补仓";
                    return false;
                }
                rr = double.NaN;
                detail = "收盘≥MA60，按目标权重与档位再平衡；偏离MA20 " + (double.IsNaN(ext20Pct) ? "—" : ext20Pct.ToString("F1", CultureInfo.InvariantCulture) + "%") + "（≤8%，不追涨）";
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
                detail = "MA60走平/向上、未创新低且回到MA20×0.95上方；20日RS +" + rs20.ToString("F1", CultureInfo.InvariantCulture) + "% vs 沪深300；ATR=" + atrPct.ToString("F1", CultureInfo.InvariantCulture) + "%";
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
            detail = "站上MA20、MA20走平/上行、20日动量 " + mom20.ToString("F1", CultureInfo.InvariantCulture) + "%，20日RS +" + rs20.ToString("F1", CultureInfo.InvariantCulture) + "% vs 沪深300，RSI " + (double.IsNaN(t.rsi14) ? "—" : t.rsi14.ToString("F1", CultureInfo.InvariantCulture)) + "，MACD 未死叉";
            return true;
        }

        public static PlanResult Build(PlanConfig cfg, PortfolioState st, PortfolioData data, string band, Dictionary<string, KlineSeries> series, DateTime now, bool qdiiWindowOverride)
        {
            return Build(cfg, st, data, band, series, now, qdiiWindowOverride, null);
        }

        static double Correlation60(List<Bar> a, List<Bar> b)
        {
            if (a == null || b == null || a.Count < 61 || b.Count < 61) return double.NaN;
            int n = 60;
            int ai = a.Count - 1, bi = b.Count - 1;
            double[] ra = new double[n], rb = new double[n];
            for (int i = 0; i < n; i++)
            {
                double pa = a[ai - i].close, pa0 = a[ai - i - 1].close;
                double pb = b[bi - i].close, pb0 = b[bi - i - 1].close;
                if (pa <= 0 || pa0 <= 0 || pb <= 0 || pb0 <= 0) return double.NaN;
                ra[i] = pa / pa0 - 1.0; rb[i] = pb / pb0 - 1.0;
            }
            double ma = 0, mb = 0;
            for (int i = 0; i < n; i++) { ma += ra[i]; mb += rb[i]; }
            ma /= n; mb /= n;
            double cov = 0, va = 0, vb = 0;
            for (int i = 0; i < n; i++) { double da = ra[i] - ma, db = rb[i] - mb; cov += da * db; va += da * da; vb += db * db; }
            if (va <= 1e-12 || vb <= 1e-12) return double.NaN;
            return cov / Math.Sqrt(va * vb);
        }

        // 有效簇：同主题/同 group 直接并簇；60日收益相关性>0.8 的基金自动并簇（标注“估算”）
        static Dictionary<string, string> BuildClusterRoots(PortfolioState st, Dictionary<string, KlineSeries> series, out bool usedCorrelation)
        {
            usedCorrelation = false;
            Dictionary<string, string> parent = new Dictionary<string, string>();
            if (st == null || st.ActiveFunds == null) return parent;
            List<string> codes = new List<string>();
            foreach (PortfolioFund f in st.ActiveFunds)
                if (f != null && !string.IsNullOrEmpty(f.code)) { parent[f.code] = f.code; codes.Add(f.code); }
            Dictionary<string, string> groupFirst = new Dictionary<string, string>();
            foreach (PortfolioFund f in st.ActiveFunds)
            {
                if (f == null || string.IsNullOrEmpty(f.code)) continue;
                string g = (f.group ?? "").Trim();
                if (g.Length > 0)
                {
                    string first;
                    if (groupFirst.TryGetValue(g, out first)) { string ra = FindRoot(parent, first), rb = FindRoot(parent, f.code); if (ra != rb) parent[rb] = ra; }
                    else groupFirst[g] = f.code;
                }
            }
            for (int i = 0; i < codes.Count; i++)
            {
                for (int j = i + 1; j < codes.Count; j++)
                {
                    KlineSeries ka, kb;
                    if (series == null || !series.TryGetValue(codes[i], out ka) || !series.TryGetValue(codes[j], out kb) || ka == null || kb == null || !ka.ok || !kb.ok) continue;
                    double corr = Correlation60(ka.bars, kb.bars);
                    if (!double.IsNaN(corr) && corr > 0.8)
                    {
                        usedCorrelation = true;
                        string ra = FindRoot(parent, codes[i]), rb = FindRoot(parent, codes[j]);
                        if (ra != rb) parent[rb] = ra;
                    }
                }
            }
            Dictionary<string, string> rootOf = new Dictionary<string, string>();
            foreach (string c in codes) rootOf[c] = FindRoot(parent, c);
            return rootOf;
        }

        static string FindRoot(Dictionary<string, string> parent, string x)
        {
            string p;
            while (parent.TryGetValue(x, out p) && p != x) { x = p; }
            return x;
        }

        static Dictionary<string, double> BuildClusterExposure(PortfolioState st, Dictionary<string, string> rootOf)
        {
            Dictionary<string, double> byRoot = new Dictionary<string, double>();
            Dictionary<string, double> byCode = new Dictionary<string, double>();
            if (st == null || st.ActiveFunds == null) return byCode;
            foreach (PortfolioFund f in st.ActiveFunds)
            {
                if (f == null || string.IsNullOrEmpty(f.code)) continue;
                FundPosition pos = PortfolioStore.GetPosition(st, f.code);
                double amt = pos == null ? 0 : Math.Max(0, pos.amount);
                string root = rootOf.ContainsKey(f.code) ? rootOf[f.code] : f.code;
                if (!byRoot.ContainsKey(root)) byRoot[root] = 0;
                byRoot[root] += amt;
            }
            foreach (PortfolioFund f in st.ActiveFunds)
            {
                if (f == null || string.IsNullOrEmpty(f.code)) continue;
                string root = rootOf.ContainsKey(f.code) ? rootOf[f.code] : f.code;
                byCode[f.code] = byRoot[root];
            }
            return byCode;
        }

        public static double ScoreCoverageOf(PlanRiskContext ctx)
        {
            if (ctx == null) return 100.0;
            if (ctx.scoreCoverage > 0.01) return Math.Max(0, Math.Min(100, ctx.scoreCoverage));
            if (ctx.hasSnapshot) return Math.Max(0, Math.Min(100, ctx.dataComplete * 20.0));
            return 0;
        }

        // 档位两日确认 + 题材覆盖对进攻/防守的硬约束；持久化在 plan.json 的 stableBand/pendingBand
        static int BandRank(string b) { return b == "进攻" ? 2 : (b == "防守" ? 0 : 1); }

        public static string ResolveConfirmedBand(PlanConfig cfg, string rawBand, PlanRiskContext ctx, DateTime now, out string note)
        {
            note = "";
            string gate = PlanStore.ValidBand(rawBand) ? rawBand : "中性";
            if (cfg == null) return gate;
            bool changed = false;
            double coverage = ScoreCoverageOf(ctx);
            // 覆盖度硬闸门：<40 直接强制防守（不等两日确认），<60 进攻直接降为中性且不得升回进攻
            string covNote = "";
            if (coverage < 40.0 - 1e-9)
            {
                gate = "防守";
                covNote = "评分数据覆盖 " + coverage.ToString("F0", CultureInfo.InvariantCulture) + "% <40%，强制防守";
            }
            else if (coverage < 60.0 - 1e-9 && BandRank(gate) > 1)
            {
                gate = "中性";
                covNote = "评分数据覆盖 " + coverage.ToString("F0", CultureInfo.InvariantCulture) + "% <60%，不得进攻，最高中性";
            }
            if (ctx == null || !ctx.hasSnapshot) { note = covNote; return gate; }
            string today = now.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            string stable = PlanStore.ValidBand(cfg.stableBand ?? "") ? cfg.stableBand : "";
            if (stable == "")
            {
                cfg.stableBand = gate; cfg.pendingBand = ""; cfg.pendingBandDays = 0; cfg.pendingBandDate = "";
                PlanStore.SaveConfig(cfg);
                note = covNote.Length > 0 ? covNote + "；首次确认档位：" + gate + "（评分 " + ctx.scTotal + "）" : ("首次确认档位：" + gate + "（评分 " + ctx.scTotal + "）");
                return gate;
            }
            // 硬闸门立即压降：覆盖<40 强制防守；覆盖<60 时进攻压为中性；趋势总闸（评分本应≥70 却被原始档位压到中性）
            bool trendHardCap = coverage >= 60.0 - 1e-9 && gate == "中性" && ctx.scTotal >= 70.0;
            string capNote = covNote.Length > 0 ? covNote : (trendHardCap ? "趋势总闸：档位最高中性" : "");
            bool hardDown = false;
            if (coverage < 40.0 - 1e-9 && BandRank(stable) > 0) { stable = "防守"; hardDown = true; }
            else if (coverage < 60.0 - 1e-9 && BandRank(stable) > 1) { stable = "中性"; hardDown = true; }
            else if (trendHardCap && BandRank(stable) > 1) { stable = "中性"; hardDown = true; }
            if (hardDown)
            {
                cfg.stableBand = stable; cfg.pendingBand = ""; cfg.pendingBandDays = 0; cfg.pendingBandDate = "";
                PlanStore.SaveConfig(cfg);
                string hardNote = covNote.Length > 0 ? covNote : "趋势总闸/数据约束：档位最高中性，进攻立即降为中性";
                note = hardNote + "；当前按" + stable + "执行";
                return stable;
            }
            if (gate == stable)
            {
                if (cfg.pendingBand != "" || cfg.pendingBandDays != 0)
                {
                    cfg.pendingBand = ""; cfg.pendingBandDays = 0; cfg.pendingBandDate = ""; changed = true;
                }
                if (changed) PlanStore.SaveConfig(cfg);
                note = capNote.Length > 0 ? capNote + "；当前按" + stable + "执行" : "";
                return stable;
            }
            string desired = "";
            if (stable == "进攻") { if (ctx.scTotal < 70) desired = "中性"; }
            else if (stable == "中性") { if (ctx.scTotal >= 75) desired = "进攻"; else if (ctx.scTotal < 50) desired = "防守"; }
            else if (stable == "防守") { if (ctx.scTotal >= 55) desired = "中性"; }
            // 升档不能越过当日闸门（例如覆盖<60 或趋势总闸只允许最高中性）；越不过就取消本次升档
            if (desired != "" && BandRank(desired) > BandRank(gate) && BandRank(desired) > BandRank(stable))
                desired = BandRank(gate) > BandRank(stable) ? gate : "";
            if (desired == stable) desired = "";
            if (desired == "")
            {
                if (cfg.pendingBand != "" || cfg.pendingBandDays != 0)
                {
                    cfg.pendingBand = ""; cfg.pendingBandDays = 0; cfg.pendingBandDate = ""; changed = true;
                }
                if (changed) PlanStore.SaveConfig(cfg);
                note = capNote.Length > 0 ? capNote + "；暂按" + stable + "执行" : "";
                return stable;
            }
            if (cfg.pendingBand == desired)
            {
                if (cfg.pendingBandDate != today)
                {
                    cfg.pendingBandDays = Math.Max(1, cfg.pendingBandDays) + 1;
                    cfg.pendingBandDate = today; changed = true;
                }
            }
            else
            {
                cfg.pendingBand = desired; cfg.pendingBandDays = 1; cfg.pendingBandDate = today; changed = true;
            }
            if (cfg.pendingBandDays >= 2)
            {
                string old = stable;
                cfg.stableBand = desired; cfg.pendingBand = ""; cfg.pendingBandDays = 0; cfg.pendingBandDate = "";
                PlanStore.SaveConfig(cfg);
                note = (capNote.Length > 0 ? capNote + "；" : "") + "两日确认：" + old + "→" + desired + "（评分 " + ctx.scTotal + "，覆盖 " + coverage.ToString("F0", CultureInfo.InvariantCulture) + "%）";
                return desired;
            }
            if (changed) PlanStore.SaveConfig(cfg);
            string pend = "档位确认中：" + stable + "→" + desired + "（第 " + cfg.pendingBandDays + "/2 个交易日，评分 " + ctx.scTotal + "），暂按" + stable + "执行";
            note = capNote.Length > 0 ? capNote + "；" + pend : pend;
            return stable;
        }

        public static PlanResult Build(PlanConfig cfg, PortfolioState st, PortfolioData data, string band, Dictionary<string, KlineSeries> series, DateTime now, bool qdiiWindowOverride, PlanRiskContext ctx)
        {
            PlanResult r = new PlanResult();
            if (cfg == null) cfg = new PlanConfig();
            string batchStartBefore = cfg.batchStartDate ?? "";
            int batchPlannedBefore = cfg.batchPlannedDays;
            bool sellStateChanged = false;
            PlanStore.NormalizeConfig(cfg);
            r.date = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            r.generatedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            if (st == null || st.ActiveFunds.Count == 0) { r.ok = false; r.error = "暂无持仓，无法生成操作单"; return r; }
            r.ruleVersion = "4.0";
            r.cashMode = cfg.cashMode;
            r.batchMode = cfg.batchMode;
            string configErr = PlanStore.ValidateConfig(cfg, st);
            if (!string.IsNullOrEmpty(configErr))
            {
                r.ok = false; r.configError = configErr;
                r.error = "目标配置异常：" + configErr + "。请先修正目标权重/清理孤立目标后再生成操作单";
                return r;
            }
            Dictionary<string, double> effWeights = PlanStore.EffectiveWeights(cfg, st);
            double wsumEff = 0; foreach (double wv in effWeights.Values) wsumEff += wv;
            r.targetWeightSum = wsumEff;

            // 0) Data audit Gate. Empty snapshot => defense & fail, never default neutral 85%.
            QpDataAudit audit = QpDataGate.Evaluate(ctx, now, series, st);
            r.dataStatus = audit.level;
            r.dataReasons = new List<string>(audit.reasons);
            r.stale = audit.stale;
            double coverage = PlanEngine.ScoreCoverageOf(ctx);
            r.scoreCoverage = coverage;
            string rawBand = band ?? "";
            if (rawBand.IndexOf("进攻") >= 0) rawBand = "进攻";
            else if (rawBand.IndexOf("防守") >= 0) rawBand = "防守";
            else rawBand = "中性";
            string confirmNote = "";
            if (ctx != null && !ctx.hasSnapshot) { r.band = "防守"; confirmNote = "无行情快照：强制防守"; }
            else if (audit.level == "FAIL") { r.band = "防守"; confirmNote = "数据审计 FAIL：强制防守"; }
            else if (ctx == null) { r.band = rawBand; confirmNote = "未启用两日确认（无风险上下文）"; }
            else { r.band = PlanEngine.ResolveConfirmedBand(cfg, rawBand, ctx, now, out confirmNote); }
            r.confirmNote = confirmNote;

            decimal cash = GetCash(cfg);
            decimal ledgerCash = cash;
            decimal pendingBuy = 0m;
            if (data != null && data.trades != null)
                foreach (TradeRecord pt in data.trades)
                {
                    if (pt == null || pt.amount <= 0) continue;
                    string pst = string.IsNullOrEmpty(pt.status) ? "confirmed" : pt.status.Trim().ToLowerInvariant();
                    if (pst == "pending" && PortfolioStore.NormalizeTradeType(pt.type) == "buy") pendingBuy += (decimal)pt.amount;
                }
            if (pendingBuy > 0m)
            {
                decimal reserved = Math.Min(cash, pendingBuy);
                cash -= reserved;
                r.notices.Add("待确认买入占用现金 ¥" + pendingBuy.ToString("N2", CultureInfo.InvariantCulture) + "，操作单可用现金已按 ¥" + cash.ToString("N2", CultureInfo.InvariantCulture) + " 计算");
            }
            r.cash = (double)cash;
            // 待确认买入只占用可用现金，在途资产仍属于总资产
            double totalAssets = st.TotalAmount + (double)ledgerCash;
            r.totalAssets = totalAssets;
            if (totalAssets <= 0.01) { r.ok = false; r.error = "总资产为0，无法计算目标金额"; return r; }
            double reserve = Math.Max(0, cfg.minCashReserve);
            r.minCashReserve = reserve;
            // 统一公式：目标现金=max(总资产×档位目标现金比例, 最低保留现金)；目标权益=总资产−目标现金
            double cashRatio = PlanStore.CashRatioForBand(cfg, r.band);
            double targetCash = Math.Max(totalAssets * cashRatio, reserve);
            if (targetCash > totalAssets) targetCash = totalAssets;
            if (targetCash < 0) targetCash = 0;
            targetCash = Math.Round(targetCash, 2);
            double targetEquity = Math.Round(Math.Max(0, totalAssets - targetCash), 2);
            r.targetCash = targetCash;
            r.targetEquity = targetEquity;
            r.targetRatio = totalAssets > 0 ? targetEquity / totalAssets : 0;
            r.cashRatio = cashRatio;
            r.currentEquity = st.TotalAmount;
            if (reserve > totalAssets + 0.01) r.notices.Add("最低保留现金 ¥" + reserve.ToString("N2", CultureInfo.InvariantCulture) + " 高于总资产 ¥" + totalAssets.ToString("N2", CultureInfo.InvariantCulture) + "：目标权益按 0 处理");
            double drawdownPct = ctx == null ? double.NaN : ctx.drawdownPct;
            double dailyPnlPct = ctx == null ? double.NaN : ctx.dailyPnlPct;
            double weeklyPnlPct = ctx == null ? double.NaN : ctx.weeklyPnlPct;
            double monthlyPnlPct = ctx == null ? double.NaN : ctx.monthlyPnlPct;
            r.drawdownPct = drawdownPct; r.dailyPnlPct = dailyPnlPct; r.weeklyPnlPct = weeklyPnlPct; r.monthlyPnlPct = monthlyPnlPct;
            r.highWater = ctx == null ? double.NaN : ctx.highWater;
            r.submittedAt = PlanStore.SubmittedAt(r.date);
            double spendable = Math.Max(0, (double)cash - targetCash);
            double rawBuyGap = Math.Min(spendable, Math.Max(0, targetEquity - st.TotalAmount));
            QpBatchInfo batch = QpBatchPlan.Resolve(cfg, now, totalAssets, rawBuyGap);
            r.buyBudget = QpRiskGate.BuildBuyBudget((double)cash, st.TotalAmount, targetEquity, targetCash, cfg, drawdownPct, dailyPnlPct, weeklyPnlPct, monthlyPnlPct, now);
            // BuildBuyBudget 内部会再次 Resolve（同一天/同一缺口时不会重置批次）；以带总资产口径的 batch 为准
            r.batchDays = batch.days; r.batchDay = batch.day; r.batchRemainDays = batch.remainDays; r.batchStartDate = batch.startDate;
            r.rawBuyBudget = Math.Round(rawBuyGap, 2); r.batchRemainingGap = r.rawBuyBudget;
            r.dailyBudgetBase = Math.Round(rawBuyGap / Math.Max(1, batch.remainDays), 2);
            if (r.batchStartDate != batchStartBefore || cfg.batchPlannedDays != batchPlannedBefore) PlanStore.SaveConfig(cfg);
            string batchModeLabel = cfg.batchMode == "once" ? "一次性" : (cfg.batchMode == "fixed" ? "固定" + cfg.batchFixedDays + "日" : "自动");
            if (rawBuyGap > 0.01 && batch.days > 1)
                r.notices.Add("跨日分批建仓（" + batchModeLabel + "）：第 " + batch.day + "/" + batch.days + " 个交易日（起始 " + batch.startDate + "），剩余缺口 " + M(Money2(rawBuyGap)) + " ÷ 剩余 " + batch.remainDays + " 天 = 今日基准上限 " + M(Money2(r.dailyBudgetBase)) + "，当日生效预算 " + M(Money2(r.buyBudget)) + "；同基金同日最多 1 笔合并提交");
            else if (rawBuyGap > 0.01 && batch.days == 1)
                r.notices.Add("一次性买入（" + batchModeLabel + "）：组合缺口占 " + (totalAssets > 0 ? (rawBuyGap / totalAssets * 100).ToString("F1", CultureInfo.InvariantCulture) : "0") + "% 总资产；同基金同日最多 1 笔合并提交（15:00 前按同一净值）");
            r.pendingProceedsNote = "卖出回款未到账前不计入可用现金：普通基金 T+1 确认、到账最迟 T+7 个工作日（股混常见 T+4–T+5）；QDII T+2 确认、到账常见 T+10 内；以销售机构为准";
            r.bandReason = "档位=" + r.band + (string.IsNullOrEmpty(confirmNote) ? "" : "（" + confirmNote + "）")
                + " · 目标现金比例 " + (cashRatio * 100).ToString("F0", CultureInfo.InvariantCulture) + "%（档位目标现金=max(总资产×比例, 最低保留)）→ 目标现金 " + M(Money2(targetCash))
                + " · 目标权益 " + M(Money2(targetEquity)) + "（" + (r.targetRatio * 100).ToString("F1", CultureInfo.InvariantCulture) + "%）"
                + (reserve > 0.005 ? " · 最低保留现金 " + M(Money2(reserve)) : "")
                + " · 分批 " + batchModeLabel + " 第" + batch.day + "/" + batch.days + "日 · 数据审计 " + audit.level + "（" + FirstReason(audit) + "）";
            if (cfg.cashMode == "auto") r.notices.Add("自动配置模式：目标权重按当前持仓金额占比自动计算（只读预览，不覆盖手工目标权重）；暂停/限购/数据未通过对应的金额留在现金，不重分配给其他基金");
            string budgetBlockReason = "";
            bool budgetReduced = false;
            string cbNow = QpCircuitBreaker.ActiveText(now);
            if (!string.IsNullOrEmpty(cbNow)) budgetBlockReason = cbNow;
            if (!double.IsNaN(drawdownPct))
            {
                if (drawdownPct >= 15.0) budgetBlockReason = "组合自高点回撤 " + drawdownPct.ToString("F1", CultureInfo.InvariantCulture) + "% ≥15%，熔断冷静期禁止新增买入";
                else if (drawdownPct >= 10.0 && budgetBlockReason.Length == 0) budgetBlockReason = "组合自高点回撤 " + drawdownPct.ToString("F1", CultureInfo.InvariantCulture) + "% ≥10%，暂停新增买入";
                else if (drawdownPct >= 5.0) budgetReduced = true;
            }
            if (!double.IsNaN(dailyPnlPct) && dailyPnlPct <= -cfg.dailyLossLimitPct * 100.0 && budgetBlockReason.Length == 0)
                budgetBlockReason = "单日亏损 " + dailyPnlPct.ToString("F2", CultureInfo.InvariantCulture) + "% 触及 -" + (cfg.dailyLossLimitPct * 100).ToString("F0", CultureInfo.InvariantCulture) + "% 限额，今日暂停新增买入";
            if (!double.IsNaN(monthlyPnlPct) && monthlyPnlPct <= -cfg.monthlyLossLimitPct * 100.0 && budgetBlockReason.Length == 0)
                budgetBlockReason = "本月亏损 " + monthlyPnlPct.ToString("F2", CultureInfo.InvariantCulture) + "% 触及 -" + (cfg.monthlyLossLimitPct * 100).ToString("F0", CultureInfo.InvariantCulture) + "% 限额，暂停新增买入";
            if (!double.IsNaN(weeklyPnlPct) && weeklyPnlPct <= -cfg.weeklyLossLimitPct * 100.0) budgetReduced = true;

            // 1) Decision window：所有场外基金（含 QDII）每个开放日 15:00 前可申赎，不再设“仅周五”窗口。
            r.actionable = QpTradeCalendar.IsActionableWindow(now, ctx);
            r.windowStatus = QpTradeCalendar.WindowStatus(now, ctx);

            Dictionary<string, double> groupExposure = new Dictionary<string, double>();
            foreach (PortfolioFund f in st.ActiveFunds)
            {
                FundPosition pos = PortfolioStore.GetPosition(st, f.code);
                string g = string.IsNullOrEmpty(f.group) ? "其他" : f.group;
                if (!groupExposure.ContainsKey(g)) groupExposure[g] = 0;
                if (pos != null) groupExposure[g] += pos.amount;
            }
            bool usedCorrCluster;
            Dictionary<string, string> clusterRoot = BuildClusterRoots(st, series, out usedCorrCluster);
            Dictionary<string, double> clusterExposure = BuildClusterExposure(st, clusterRoot);
            Dictionary<string, List<string>> clusterMembers = new Dictionary<string, List<string>>();
            foreach (PortfolioFund f in st.ActiveFunds)
            {
                if (f == null || string.IsNullOrEmpty(f.code)) continue;
                string root = clusterRoot.ContainsKey(f.code) ? clusterRoot[f.code] : f.code;
                if (!clusterMembers.ContainsKey(root)) clusterMembers[root] = new List<string>();
                clusterMembers[root].Add(f.code);
            }
            if (usedCorrCluster) r.notices.Add("高相关簇：60日收益相关性>0.8 的基金已自动并簇计算上限（估算；同主题仍直接并簇）");
            double holdingsTotal = PlanStore.TotalHoldings(st);
            double existingRiskTotal = holdingsTotal * 0.10; // 统一按 10% 止损幅度估算存量风险贡献
            // 前两大持仓（不含候选）：用于前二上限的保守增量约束
            List<double> posAmounts = new List<double>();
            foreach (PortfolioFund pf in st.ActiveFunds)
            {
                FundPosition pp = PortfolioStore.GetPosition(st, pf.code);
                if (pp != null && pp.amount > 0) posAmounts.Add(pp.amount);
            }
            posAmounts.Sort(delegate(double a, double b) { return b.CompareTo(a); });
            double top2Now = 0;
            for (int ti = 0; ti < Math.Min(2, posAmounts.Count); ti++) top2Now += posAmounts[ti];

            Dictionary<string, double> pendingOutByCode = new Dictionary<string, double>();
            if (data != null && data.trades != null)
            {
                foreach (TradeRecord pt in data.trades)
                {
                    if (pt == null || string.IsNullOrEmpty(pt.code) || pt.amount <= 0) continue;
                    string pst = string.IsNullOrEmpty(pt.status) ? "confirmed" : pt.status.Trim().ToLowerInvariant();
                    if (pst != "pending") continue;
                    string pty = PortfolioStore.NormalizeTradeType(pt.type);
                    if (pty != "sell" && pty != "cashdividend") continue;
                    if (!pendingOutByCode.ContainsKey(pt.code)) pendingOutByCode[pt.code] = 0;
                    pendingOutByCode[pt.code] += pt.amount;
                }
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
                double pendingOut = pendingOutByCode.ContainsKey(f.code) ? pendingOutByCode[f.code] : 0;
                double availableCur = Math.Max(0, cur - pendingOut);
                double profit = pos == null ? 0 : pos.holdingProfit;
                double w;
                if (!effWeights.TryGetValue(f.code, out w)) w = 0;
                double targetAmt = Math.Round(targetEquity * w / 100.0, 2);
                double diff = targetAmt - cur;
                double curW = totalAssets > 0 ? cur / totalAssets * 100.0 : 0;
                double targetW = totalAssets > 0 ? targetAmt / totalAssets * 100.0 : 0;
                double wDiff = totalAssets > 0 ? diff / totalAssets * 100.0 : 0;
                string role = PlanStore.ResolveStrategy(cfg, f);
                double bandUsed = (role == "core" || role == "value") ? cfg.coreBand : cfg.band;
                string group = string.IsNullOrEmpty(f.group) ? "其他" : f.group;
                double gain = GainPct(cur, profit);
                double hDays = HoldingTradingDays(data, f.code, now);
                bool qdii = QpFeeGuard.IsQdii(f);
                if (qdii) r.notices.Add(f.code + " " + f.name + "：QDII 按开放日 15:00 前提交（T+2 确认，具体以基金公告为准）");
                if (f.exchangeTraded) continue; // 场内 ETF/股票不套用场外申赎规则

                List<Bar> bars = null;
                KlineSeries ks = null;
                if (series != null && series.TryGetValue(f.code, out ks) && ks != null && ks.ok) bars = ks.bars;

                // 2.1) StopMatrix typed sell
                if (cfg.enableShortTerm && cur > 0.005)
                {
                    int tpMask = 0;
                    if (cfg.takeProfitDone != null) cfg.takeProfitDone.TryGetValue(f.code, out tpMask);
                    QpStopDecision sd = QpStopMatrix.Evaluate(role, bars, gain, hDays, cfg, tpMask);
                    if (sd.action == "review")
                    {
                        r.notices.Add(f.code + " " + f.name + "：人工复核——" + sd.reason);
                    }
                    else if (sd.action == "sell" && sd.sellRatio > 0)
                    {
                        decimal stAmt = Money2(Math.Min(cur * sd.sellRatio, availableCur));
                        if (stAmt > 0.005m)
                        {
                            PlanOrder o = new PlanOrder();
                            o.code = f.code; o.name = f.name; o.side = "sell"; o.type = "short";
                            o.amount = stAmt; o.currentAmount = cur; o.targetAmount = targetAmt;
                            o.currentWeight = curW; o.targetWeight = targetW; o.configuredWeight = w;
                            o.strategyType = role; o.confidence = sd.confidence;
                            o.invalidationRule = sd.invalidationRule; o.profitTargetRule = sd.profitTargetRule;
                            o.reason = sd.reason + "（" + (sd.kind == "takeProfit" ? "止盈" : (sd.kind == "timeStop" ? "时间止损" : (sd.kind == "trailing" ? "移动止盈" : (sd.kind == "atrStop" ? "ATR止损" : "止损")))) + "，卖" + (sd.sellRatio >= 0.999 ? "100%" : (sd.sellRatio >= 0.66 ? "2/3" : (sd.sellRatio >= 0.49 ? "剩余仓位1/2" : "1/3"))) + "）";
                            o.stopKind = sd.kind; o.takeProfitTier = sd.tier;
                            o.detail = "触发规则：" + sd.reason + "；类型化 StopMatrix(" + QpStopMatrix.RoleLabel(role) + ")；当前 " + M(Money2(cur)) + "，本次卖出 " + M(stAmt);
                            sells[f.code] = o;
                        }
                    }
                }

                // 2.2) Rebalance sell (merge with stop signal: max amount, preserve stop priority)
                if (diff < 0 && Math.Abs(diff) >= cfg.minDiff && Math.Abs(wDiff) >= bandUsed)
                {
                    decimal excessAmt = Money2(Math.Min(Math.Min(-diff, cur), availableCur));
                    decimal amt = excessAmt;
                    string splitNote = "";
                    if (excessAmt > 0.005m)
                    {
                        PlanOrder stopExisting;
                        bool hasStop = sells.TryGetValue(f.code, out stopExisting) && stopExisting != null;
                        if (hasStop)
                        {
                            if (cfg.rebalanceSellStart != null && cfg.rebalanceSellStart.Remove(f.code)) sellStateChanged = true;
                        }
                        else
                        {
                            // 目标再平衡大额卖出（>总资产5% 或 >该基金持仓10%）拆 2 个交易日：当日先卖 50%，下一交易日卖剩余差额
                            bool largeSell = excessAmt > (decimal)(totalAssets * 0.05) || excessAmt > (decimal)(cur * 0.10);
                            if (largeSell)
                            {
                                string todayKey = now.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                                string startStr = "";
                                DateTime splitStart = now.Date;
                                bool hasSplit = cfg.rebalanceSellStart != null && cfg.rebalanceSellStart.TryGetValue(f.code, out startStr)
                                    && DateTime.TryParseExact(startStr, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out splitStart);
                                if (!hasSplit || splitStart > now.Date)
                                {
                                    if (cfg.rebalanceSellStart == null) cfg.rebalanceSellStart = new Dictionary<string, string>();
                                    cfg.rebalanceSellStart[f.code] = todayKey; sellStateChanged = true;
                                    amt = Money2((double)excessAmt * 0.5);
                                    splitNote = "目标再平衡大额卖出分批：第 1/2 个交易日先卖 50%（>总资产5% 或 >持仓10%），余款下一交易日卖出";
                                }
                                else
                                {
                                    int splitElapsed = QpTradeCalendar.CountTradingDays(splitStart.Date, now.Date);
                                    if (splitElapsed <= 0)
                                    {
                                        amt = Money2((double)excessAmt * 0.5);
                                        splitNote = "目标再平衡大额卖出分批：第 1/2 个交易日先卖 50%";
                                    }
                                    else
                                    {
                                        amt = excessAmt;
                                        cfg.rebalanceSellStart.Remove(f.code); sellStateChanged = true;
                                        splitNote = "目标再平衡大额卖出分批：第 2/2 个交易日卖出剩余目标差额";
                                    }
                                }
                            }
                            else if (cfg.rebalanceSellStart != null && cfg.rebalanceSellStart.Remove(f.code)) sellStateChanged = true;
                        }
                    }
                    if (amt > 0.005m)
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
                            o.reason = "再平衡：当前 " + curW.ToString("F1", CultureInfo.InvariantCulture) + "% → 实际目标 " + targetW.ToString("F1", CultureInfo.InvariantCulture) + "%（配置 " + w.ToString("F1", CultureInfo.InvariantCulture) + "% × 档位 " + r.targetRatio.ToString("F2", CultureInfo.InvariantCulture) + "），超配 " + Math.Abs(wDiff).ToString("F1", CultureInfo.InvariantCulture) + " 个百分点（≥" + QpStopMatrix.RoleLabel(role) + "带宽 " + bandUsed.ToString("F1", CultureInfo.InvariantCulture) + "%）" + (splitNote.Length > 0 ? "；" + splitNote : "");
                            o.detail = "目标金额 " + M(Money2(targetAmt)) + " · 当前 " + M(Money2(cur)) + " · 差额 " + M(Money2(diff)) + (splitNote.Length > 0 ? "；" + splitNote : "");
                            sells[f.code] = o;
                        }
                    }
                }

                // 2.3) Buy candidate list (risk gates applied later after sells/fee checks)
                if (diff > 0 && diff >= cfg.minDiff && Math.Abs(wDiff) >= bandUsed)
                    buyWants.Add(new KeyValuePair<PortfolioFund, double>(f, diff));
            }

            // 3) Validate sells: fee guard applies to A/C/unrecognized share classes; FIFO + confirmation date; audit FAIL => review.
            List<PlanOrder> allSells = new List<PlanOrder>();
            HashSet<string> sellConflict = new HashSet<string>();
            foreach (PlanOrder o in sells.Values)
            {
                PortfolioFund f = PortfolioStore.FindFund(data, o.code);
                if (f == null) continue;
                if (f.exchangeTraded)
                {
                    r.notices.Add(o.code + " " + o.name + "：场内 ETF/股票不适用场外申赎规则，已跳过卖单（请在券商端交易）");
                    continue;
                }
                bool qdii = QpFeeGuard.IsQdii(f);
                decimal currentAmount = Money2(o.currentAmount);
                decimal pendingOut = Money2(pendingOutByCode.ContainsKey(o.code) ? pendingOutByCode[o.code] : 0);
                decimal availableAmount = Money2(Math.Max(0, (double)(currentAmount - pendingOut)));
                if (availableAmount <= 0.005m)
                {
                    r.notices.Add(o.code + " " + o.name + "：当前持仓均已有待确认卖出/现金分红占用，不重复生成卖单");
                    continue;
                }
                if (o.amount > availableAmount)
                {
                    o.amount = availableAmount;
                    o.detail += "；待确认卖出/现金分红占用 " + M(pendingOut) + "，本次最多可卖 " + M(availableAmount);
                }
                decimal minSell = (decimal)Math.Max(0, f.minRedeemAmount > 0 ? f.minRedeemAmount : cfg.minRedeemAmount);
                bool fullRedeem = o.amount >= availableAmount - 0.005m;
                if (!fullRedeem && o.amount < minSell) continue;
                QpFeeCheck fc = QpFeeGuard.Evaluate(data, st, f, o.amount, now, Math.Max(cfg.feeGuardDays, f.lockDays), qdii);
                decimal eligibleAvailable = Math.Min(fc.eligible, availableAmount);
                o.holdingDays = fc.heldDays;
                if (fc.totalHeld <= 0.005m) continue;
                if (f.redeemPaused)
                {
                    o.status = "locked";
                    o.lockReason = "基金已设置暂停赎回（以基金公告为准），不列入可执行卖单";
                    o.feeNote = o.lockReason;
                    sellConflict.Add(o.code);
                    allSells.Add(o);
                    continue;
                }
                if (fc.locked)
                {
                    if (eligibleAvailable >= minSell || (eligibleAvailable >= availableAmount - 0.005m && eligibleAvailable > 0m))
                    {
                        r.notices.Add(o.code + " " + o.name + "：仅 " + M(eligibleAvailable) + " 持有满 " + Math.Max(cfg.feeGuardDays, f.lockDays) + " 天且未被待确认流水占用，卖出金额已按可卖份额下调");
                        o.amount = eligibleAvailable;
                        o.feeRate = fc.feeRate;
                        o.feeAmount = Money2((double)o.amount * fc.feeRate);
                        o.feeNote = fc.feeNote;
                        o.status = "ok";
                    }
                    else
                    {
                        o.status = "locked";
                        o.feeRate = fc.feeRate;
                        o.feeAmount = fc.feeAmount;
                        o.lockReason = fc.lockReason;
                        o.feeNote = fc.feeNote + "；已冻结，不自动列入执行";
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
            if (sellStateChanged) PlanStore.SaveConfig(cfg);
            List<PlanOrder> buys = new List<PlanOrder>();
            buyWants.Sort(delegate(KeyValuePair<PortfolioFund, double> x, KeyValuePair<PortfolioFund, double> y) { return y.Value.CompareTo(x.Value); });
            decimal cashLeft = (decimal)Math.Min((double)cash, Math.Max(0, r.buyBudget));
            decimal buyBudgetLeft = cashLeft;
            decimal blockedShowLeft = buyBudgetLeft;
            double equityGapLeft = Math.Max(0, targetEquity - st.TotalAmount);
            double riskUsed = 0;
            List<Bar> benchBars = null;
            KlineSeries bks;
            if (series != null && series.TryGetValue("__bench_hs300", out bks) && bks != null && bks.ok) benchBars = bks.bars;
            foreach (KeyValuePair<PortfolioFund, double> kv in buyWants)
            {
                PortfolioFund f = kv.Key;
                FundPosition pos = PortfolioStore.GetPosition(st, f.code);
                double cur = pos == null ? 0 : pos.amount;
                double profit = pos == null ? 0 : pos.holdingProfit;
                double w;
                if (!effWeights.TryGetValue(f.code, out w)) w = 0;
                double targetAmt = Math.Round(targetEquity * w / 100.0, 2);
                double diff = targetAmt - cur;
                double curW = totalAssets > 0 ? cur / totalAssets * 100.0 : 0;
                double targetW = totalAssets > 0 ? targetAmt / totalAssets * 100.0 : 0;
                string role = PlanStore.ResolveStrategy(cfg, f);
                string group = string.IsNullOrEmpty(f.group) ? "其他" : f.group;
                string clusterKey = clusterRoot.ContainsKey(f.code) ? clusterRoot[f.code] : f.code;
                bool qdii = QpFeeGuard.IsQdii(f);
                double buyFee = QpFeeGuard.BuyFeeRate(f);
                double minBuy = f.minBuyAmount > 0 ? f.minBuyAmount : cfg.minTrade;
                if (f.purchasePaused)
                {
                    PlanOrder po = new PlanOrder();
                    po.code = f.code; po.name = f.name; po.side = "buy"; po.type = "rebalance";
                    po.amount = 0; po.currentAmount = cur; po.targetAmount = targetAmt;
                    po.currentWeight = curW; po.targetWeight = targetW; po.configuredWeight = w;
                    po.strategyType = role; po.status = "blocked"; po.gate = "PAUSED";
                    po.blockReason = "基金已设置暂停申购/限大额（以基金公告为准），不生成买单";
                    po.reason = po.blockReason; po.detail = po.blockReason;
                    po.batchNote = "第" + batch.day + "/" + batch.days + "批（" + batchModeLabel + "）";
                    blocked.Add(po);
                    continue;
                }
                const double redemptionFee = 0.015; // conservative early-redemption fee in R sizing

                KlineSeries ks = null; List<Bar> bars = null;
                if (series != null && series.TryGetValue(f.code, out ks) && ks != null && ks.ok) bars = ks.bars;
                string entryReason; double stopDist, rr, conf; string entryDetail;
                bool entryOk = EvaluateEntry(role, bars, benchBars, buyFee, redemptionFee, cfg, out entryReason, out stopDist, out rr, out conf, out entryDetail);

                QpBuyContext bc = new QpBuyContext();
                bc.code = f.code; bc.name = f.name; bc.group = group; bc.role = role;
                bc.cur = cur; bc.curProfit = profit; bc.groupExposure = clusterExposure.ContainsKey(f.code) ? clusterExposure[f.code] : (groupExposure.ContainsKey(group) ? groupExposure[group] : 0);
                bc.totalAssets = totalAssets; bc.cashLeft = (double)cashLeft; bc.equityGapLeft = equityGapLeft;
                bc.buyBudget = r.buyBudget; bc.buyBudgetLeft = (double)buyBudgetLeft;
                bc.budgetBlockReason = budgetBlockReason; bc.budgetReduced = budgetReduced;
                bc.targetEquity = targetEquity; bc.riskUsed = riskUsed; bc.targetAmount = targetAmt;
                bc.hasSellConflict = sellConflict.Contains(f.code);
                bc.daysSinceLastSell = LastSellDaysAgo(data, f.code, now);
                bool lastWasStop;
                bc.tradingDaysSinceLastSell = LastSellTradingDaysAgo(data, f.code, now, out lastWasStop);
                bc.lastSellWasStop = lastWasStop;
                bc.top2Exposure = top2Now; bc.existingRisk = existingRiskTotal;
                bc.defense = r.band == "防守";
                bc.auditAllowBuy = audit.allowBuyExecutable;
                bc.auditReason = "数据审计 " + audit.level + "：" + FirstReason(audit);
                bc.entryOk = entryOk; bc.entryReason = entryReason; bc.stopDistPct = stopDist; bc.rr = rr;
                bc.rrRequired = (role == "trend" || role == "reversal");
                bc.confidence = conf; bc.buyFeeRate = buyFee; bc.redemptionFeeRate = redemptionFee; bc.gapBuffer = QpRiskGate.GapBuffer;
                bc.minTrade = minBuy; bc.cfg = cfg;
                QpBuyEvaluation ev = QpRiskGate.EvaluateBuy(bc);
                if (ev.pass && f.maxDailyBuy > 0 && ev.amount > f.maxDailyBuy)
                {
                    ev.amount = f.maxDailyBuy;
                    if (ev.amount < minBuy) { ev.pass = false; ev.gate = "LIMIT"; ev.message = "单日限购 ¥" + f.maxDailyBuy.ToString("F2", CultureInfo.InvariantCulture) + " 低于最低申购 ¥" + minBuy.ToString("F2", CultureInfo.InvariantCulture) + "，不生成买单"; }
                }
                string batchNote = "第" + batch.day + "/" + batch.days + "批（" + batchModeLabel + (batch.days > 1 ? "，剩余缺口÷剩余" + batch.remainDays + "日" : "") + "）";

                if (ev.pass)
                {
                    PlanOrder o = new PlanOrder();
                    o.code = f.code; o.name = f.name; o.side = "buy"; o.type = "rebalance";
                    o.amount = Money2(ev.amount);
                    o.currentAmount = cur; o.targetAmount = targetAmt;
                    o.currentWeight = curW; o.targetWeight = targetW; o.configuredWeight = w;
                    o.strategyType = role; o.confidence = conf; o.riskAmount = ev.riskAmount; o.riskPct = ev.riskPct;
                    o.batchNote = batchNote;
                    o.invalidationRule = QpStopMatrix.InvalidationRule(role);
                    o.profitTargetRule = QpStopMatrix.ProfitRule(role);
                    o.reason = "风险预算内再平衡买入：" + QpStopMatrix.RoleLabel(role) + "策略；" + entryDetail + "；R:R " + (double.IsNaN(rr) ? "豁免（" + QpStopMatrix.RoleLabel(role) + "仓再平衡）" : rr.ToString("F2", CultureInfo.InvariantCulture)) + "；" + batchNote;
                    o.detail = "当前 " + curW.ToString("F1", CultureInfo.InvariantCulture) + "% → 实际目标 " + targetW.ToString("F1", CultureInfo.InvariantCulture) + "%（配置 " + w.ToString("F1", CultureInfo.InvariantCulture) + "% × " + r.targetRatio.ToString("F2", CultureInfo.InvariantCulture) + "）；目标 " + M(Money2(targetAmt)) + "，本次买入 " + M(o.amount) + "（风险倒推上限与单只/簇/前二/风险贡献上限裁剪，非一次性补齐）；剩余买入预算 " + M(cashLeft - o.amount) + "；单笔风险 " + ev.riskPct.ToString("F2", CultureInfo.InvariantCulture) + "%（R=止损+申赎费+跳空）；" + batchNote;
                    o.feeNote = "预估申购费 " + (buyFee * 100).ToString("F2", CultureInfo.InvariantCulture) + "%（外扣法约 " + M(Money2(QpFeeGuard.BuyFeeAmount(f, ev.amount))) + (f.feeAuto ? "，按基金类型默认费率补全" : (QpFeeGuard.FeeConfigured(f) ? "，按基金档案费率" : "，费率未配置按默认估算")) + "）；C类销售服务费在净值内扣除；15:00 前提交，T+" + QpFeeGuard.ConfirmDays(f) + " 确认（份额与费用以确认结果为准）";
                    if (f.maxDailyBuy > 0 && ev.amount >= f.maxDailyBuy - 0.005) o.feeNote += "；已按单日限购 ¥" + f.maxDailyBuy.ToString("F2", CultureInfo.InvariantCulture) + " 截断";
                    o.status = "ok";
                    buys.Add(o);
                    cashLeft -= o.amount;
                    buyBudgetLeft -= o.amount;
                    blockedShowLeft = Math.Max(0, buyBudgetLeft);
                    equityGapLeft -= ev.amount;
                    if (equityGapLeft < 0) equityGapLeft = 0;
                    riskUsed += ev.riskAmount;
                    existingRiskTotal += ev.riskAmount;
                    top2Now += ev.amount;
                    if (groupExposure.ContainsKey(group)) groupExposure[group] += ev.amount; else groupExposure[group] = ev.amount;
                    List<string> cmem;
                    if (clusterMembers.TryGetValue(clusterKey, out cmem))
                    {
                        foreach (string mc in cmem)
                        {
                            if (!clusterExposure.ContainsKey(mc)) clusterExposure[mc] = 0;
                            clusterExposure[mc] += ev.amount;
                        }
                    }
                    else { clusterExposure[clusterKey] = (clusterExposure.ContainsKey(clusterKey) ? clusterExposure[clusterKey] : 0) + ev.amount; }
                }
                else
                {
                    PlanOrder bo = new PlanOrder();
                    bo.code = f.code; bo.name = f.name; bo.side = "buy"; bo.type = "rebalance";
                    // 未通过区也按当日预算裁剪，避免多笔拦截差额相加超过现金/预算，误导成“要把现金打满”
                    bo.amount = Money2(Math.Min(diff, Math.Max(0, (double)blockedShowLeft)));
                    if (bo.amount <= 0) bo.amount = 0;
                    blockedShowLeft -= bo.amount;
                    bo.stopKind = ""; bo.takeProfitTier = 0;
                    bo.currentAmount = cur; bo.targetAmount = targetAmt;
                    bo.currentWeight = curW; bo.targetWeight = targetW; bo.configuredWeight = w;
                    bo.strategyType = role; bo.confidence = conf; bo.status = "blocked";
                    bo.batchNote = batchNote;
                    bo.gate = ev.gate; bo.blockReason = ev.message; bo.reason = ev.message;
                    bo.detail = "低配差额 " + M(Money2(diff)) + "；目标 " + M(Money2(targetAmt)) + "；当前 " + M(Money2(cur)) + "；按当日买入预算展示上限 " + M(bo.amount) + "；未通过 " + ev.gate + " Gate" + (string.IsNullOrEmpty(entryDetail) ? "" : "；" + entryDetail);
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
            if (st != null && st.ActiveFunds != null)
            {
                foreach (PortfolioFund gf in st.ActiveFunds)
                {
                    if (gf == null || string.IsNullOrEmpty(gf.giantRedemptionDate)) continue;
                    DateTime gd;
                    if (!DateTime.TryParseExact(gf.giantRedemptionDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out gd)) continue;
                    double gDays = (now.Date - gd.Date).TotalDays;
                    if (gDays >= 0 && gDays <= 30)
                        r.notices.Add(gf.code + " " + gf.name + "：" + gf.giantRedemptionDate + " 公告发生巨额赎回，赎回可能延期或按比例确认，卖单请以确认结果为准");
                }
            }
            if (ctx != null && ctx.historyWarnings != null)
                foreach (string w in ctx.historyWarnings) if (!string.IsNullOrEmpty(w) && !r.notices.Contains(w)) r.notices.Add(w);
            if (!double.IsNaN(drawdownPct) && drawdownPct >= 5.0)
                r.notices.Add("组合自高点回撤 " + drawdownPct.ToString("F1", CultureInfo.InvariantCulture) + "%：" + (drawdownPct >= 15 ? "熔断，禁止新增买入并冷静 5 个交易日" : (drawdownPct >= 10 ? "暂停新增买入" : "买入预算减半，降杠杆预警")));
            string cbn = QpCircuitBreaker.ActiveText(now);
            if (!string.IsNullOrEmpty(cbn) && (double.IsNaN(drawdownPct) || drawdownPct < 15)) r.notices.Add(cbn);
            if (budgetReduced && string.IsNullOrEmpty(budgetBlockReason))
                r.notices.Add("风控预警：回撤/周亏损触发限额，今日买入预算已减半（未折减前上限 " + M(Money2((double)cash)) + "，当前 " + M(Money2(r.buyBudget)) + "）");
            if (!double.IsNaN(dailyPnlPct) && dailyPnlPct <= -cfg.dailyLossLimitPct * 100)
                r.notices.Add("单日亏损 " + dailyPnlPct.ToString("F2", CultureInfo.InvariantCulture) + "% 触及 -" + (cfg.dailyLossLimitPct * 100).ToString("F0", CultureInfo.InvariantCulture) + "% 限额：今日暂停新增风险");
            if (!double.IsNaN(weeklyPnlPct) && weeklyPnlPct <= -cfg.weeklyLossLimitPct * 100)
                r.notices.Add("本周亏损 " + weeklyPnlPct.ToString("F2", CultureInfo.InvariantCulture) + "% 触及 -" + (cfg.weeklyLossLimitPct * 100).ToString("F0", CultureInfo.InvariantCulture) + "% 限额：买入预算减半");
            if (!double.IsNaN(monthlyPnlPct) && monthlyPnlPct <= -cfg.monthlyLossLimitPct * 100)
                r.notices.Add("本月亏损 " + monthlyPnlPct.ToString("F2", CultureInfo.InvariantCulture) + "% 触及 -" + (cfg.monthlyLossLimitPct * 100).ToString("F0", CultureInfo.InvariantCulture) + "% 限额：暂停新增风险");

            // 8) 仓位体检 + 策略解释（直接给结论；UI 的“仓位体检/策略解释”卡片读取这两组文本）
            double pendingOutSum = 0;
            foreach (double pv in pendingOutByCode.Values) pendingOutSum += pv;
            r.positionLines.Add("现金｜可用 " + M(Money2((double)cash)) + (pendingBuy > 0m ? "（已扣待确认买入 " + M(Money2((double)pendingBuy)) + "）" : "") + " · 目标现金 " + M(Money2(r.targetCash)) + "（" + (cashRatio * 100).ToString("F0", CultureInfo.InvariantCulture) + "%）· 总资产 " + M(Money2(totalAssets)) + " · 当前权益 " + M(Money2(st.TotalAmount)) + " → 目标权益 " + M(Money2(targetEquity)) + "（" + (r.targetRatio * 100).ToString("F1", CultureInfo.InvariantCulture) + "%）" + (pendingOutSum > 0.005 ? " · 待确认卖出占用 " + M(Money2(pendingOutSum)) + " 不可重复卖/未到账不计可用" : ""));
            foreach (PortfolioFund f in st.ActiveFunds)
            {
                if (f == null || string.IsNullOrEmpty(f.code)) continue;
                FundPosition pos = PortfolioStore.GetPosition(st, f.code);
                double cur = pos == null ? 0 : pos.amount;
                double w;
                if (!effWeights.TryGetValue(f.code, out w)) w = 0;
                double tAmt = Math.Round(targetEquity * w / 100.0, 2);
                double diff = tAmt - cur;
                double cw = totalAssets > 0 ? cur / totalAssets * 100.0 : 0;
                double tw = totalAssets > 0 ? tAmt / totalAssets * 100.0 : 0;
                string role = PlanStore.ResolveStrategy(cfg, f);
                double riskContrib = holdingsTotal > 0 ? cur / holdingsTotal * 100.0 : 0;
                r.positionLines.Add(f.code + " " + f.name + "｜" + QpStopMatrix.RoleLabel(role) + "｜当前 " + cw.ToString("F1", CultureInfo.InvariantCulture) + "% " + M(Money2(cur)) + " → 目标 " + tw.ToString("F1", CultureInfo.InvariantCulture) + "% " + M(Money2(tAmt)) + "｜差额 " + (diff >= 0 ? "+" : "-") + M(Money2(Math.Abs(diff))) + "｜风险贡献≈" + riskContrib.ToString("F0", CultureInfo.InvariantCulture) + "%（同止损幅度估算）" + (f.exchangeTraded ? "｜场内不套用场外申赎" : ""));
            }
            r.strategyLines.Add("现金模式：" + (cfg.cashMode == "auto" ? "自动（权重=当前持仓金额占比，只读预览；不覆盖手工权重，不猜支付宝余额）" : "自定义（手工目标权重，合计 100%）") + "；同基金同一交易日最多 1 笔，合并提交（15:00 前按同一净值）");
            r.strategyLines.Add("入场三闸门：档位允许" + (cfg.defenseNoBuy ? "（防守禁买）" : "") + " + 信号通过（核心站上MA60；卫星20日RS>0、站上MA20且MA20走平/上行、MACD未死叉、RSI≤75、偏离MA20≤8%） + 含费R:R≥2（趋势/反转）；低配≠必买，无优势留现金；R:R " + (cfg.riskPerTradePct * 100).ToString("F2", CultureInfo.InvariantCulture) + "% 单笔风险倒推金额，单只风险贡献≤" + cfg.riskContribMaxPct.ToString("F0", CultureInfo.InvariantCulture) + "%");
            r.strategyLines.Add("卖出纪律：趋势破MA20/MACD死叉/触发止损按StopMatrix执行；+1R卖1/3、+2R再卖剩余1/2并移动止盈；核心不做短线时间止损；止损/止盈后 " + cfg.stopCooldownDays + " 个交易日冷静期，普通再平衡卖出后 " + cfg.rebalanceCooldownDays + " 个交易日冷静期；目标再平衡大额卖出>总资产5%或>持仓10%分2日（止损止盈不拖延）");
            r.strategyLines.Add("上限：核心50–60%/卫星40–50%配置参考；核心单只≤" + cfg.coreMaxFundPct.ToString("F0", CultureInfo.InvariantCulture) + "% 总资产、卫星单只≤" + cfg.satMaxFundPct.ToString("F0", CultureInfo.InvariantCulture) + "%、同主题/60日相关性>0.8簇≤" + cfg.maxClusterPct.ToString("F0", CultureInfo.InvariantCulture) + "%、前二≤" + cfg.top2MaxPct.ToString("F0", CultureInfo.InvariantCulture) + "%、单只风险贡献≤" + cfg.riskContribMaxPct.ToString("F0", CultureInfo.InvariantCulture) + "%；超限只减不增、不重分配");
            return r;
        }

        static int GateRank(string gate)
        {
            string g = gate ?? "";
            if (g == "CONFIG") return -1;
            if (g == "DATA") return 0;
            if (g == "DEFENSE") return 1;
            if (g == "CONFLICT") return 2;
            if (g == "PAUSED") return 2;
            if (g == "FEE") return 3;
            if (g == "COOLDOWN") return 3;
            if (g == "BUDGET") return 4;
            if (g == "ENTRY") return 5;
            if (g == "RR") return 6;
            if (g == "CAP") return 7;
            if (g == "LIMIT") return 7;
            if (g == "RISK") return 8;
            if (g == "MAX_ORDERS") return 9;
            return 10;
        }
    }

    static class PlanService
    {
        static void ComputeRiskMetrics(PlanRiskContext ctx, PlanConfig cfg, PortfolioState st, double cash, DateTime now)
        {
            try
            {
                double current = st.TotalAmount + cash;
                double high = current;
                string today = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                List<AssetPoint> pts = new List<AssetPoint>();
                if (cfg != null && cfg.assetHistory != null)
                    foreach (AssetPoint p in cfg.assetHistory)
                    {
                        if (p == null || string.IsNullOrEmpty(p.date) || double.IsNaN(p.totalAssets) || p.totalAssets <= 0) continue;
                        // 只使用“今天之前”的历史点；今天盘中反复刷新不参与盈亏分母
                        if (string.CompareOrdinal(p.date, today) >= 0) continue;
                        pts.Add(p);
                    }
                pts.Sort(delegate(AssetPoint a, AssetPoint b) { return string.CompareOrdinal(a.date, b.date); });
                if (pts.Count == 0)
                {
                    ctx.highWater = high;
                    ctx.drawdownPct = 0;
                    ctx.historyWarnings.Add("风控历史为空：回撤/日周月亏损从本次起按每日总资产（持仓+当时现金）记录");
                    return;
                }
                foreach (AssetPoint p in pts) if (p.totalAssets > high) high = p.totalAssets;
                ctx.highWater = high;
                ctx.drawdownPct = high > 0.01 ? Math.Max(0, (high - current) / high * 100.0) : 0;
                double prevDay = double.NaN, prevWeek = double.NaN, prevMonth = double.NaN;
                for (int i = pts.Count - 1; i >= 0; i--) { prevDay = pts[i].totalAssets; break; }
                int distinctBack = 0;
                for (int i = pts.Count - 1; i >= 0 && (double.IsNaN(prevMonth) || double.IsNaN(prevWeek)); i--)
                {
                    distinctBack++;
                    if (distinctBack == 5 && double.IsNaN(prevWeek)) prevWeek = pts[i].totalAssets;
                    if (distinctBack == 20 && double.IsNaN(prevMonth)) prevMonth = pts[i].totalAssets;
                }
                if (!double.IsNaN(prevDay) && prevDay > 0) ctx.dailyPnlPct = (current / prevDay - 1.0) * 100.0;
                if (!double.IsNaN(prevWeek) && prevWeek > 0) ctx.weeklyPnlPct = (current / prevWeek - 1.0) * 100.0;
                if (!double.IsNaN(prevMonth) && prevMonth > 0) ctx.monthlyPnlPct = (current / prevMonth - 1.0) * 100.0;
                DateTime last;
                if (DateTime.TryParseExact(pts[pts.Count - 1].date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out last))
                    if ((now.Date - last.Date).TotalDays > 10)
                        ctx.historyWarnings.Add("风控历史最后记录日 " + pts[pts.Count - 1].date + " 距今超过 10 天：回撤/周月亏损按旧基数计算，请核对持仓与现金");
            }
            catch { }
        }

        public static PlanResult BuildNow(PlanConfig cfg, PortfolioData data, PortfolioState st, QuoteSnapshot snap, bool forceFetch)
        {
            DateTime now = DateTime.Now;
            string today = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            string batchStartBefore = cfg == null ? "" : (cfg.batchStartDate ?? "");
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
            try
            {
                KlineSeries bks = KlineService.LoadOrFetch("sh", "000300", "index", "day", 160, forceFetch);
                if (bks != null && bks.ok) series["__bench_hs300"] = bks;
            }
            catch { }
            if (cfg == null) cfg = new PlanConfig();
            PlanStore.NormalizeConfig(cfg);
            bool prunedTp = false;
            if (st != null && cfg.takeProfitDone != null && cfg.takeProfitDone.Count > 0)
            {
                List<string> dead = new List<string>();
                foreach (string code in cfg.takeProfitDone.Keys)
                {
                    FundPosition tpPos = PortfolioStore.GetPosition(st, code);
                    if (tpPos == null || tpPos.amount <= 0.005) dead.Add(code);
                }
                foreach (string code in dead) { cfg.takeProfitDone.Remove(code); prunedTp = true; }
                if (prunedTp) PlanStore.SaveConfig(cfg);
            }
            ctx.hasSnapshot = snap != null;
            if (snap != null)
            {
                ctx.snapshotDate = snap.time ?? "";
                ctx.snapshotTradeDate = snap.tradeDate ?? "";
                ctx.scTotal = snap.scTotal;
                ctx.dataComplete = snap.dataComplete;
                ctx.scoreCoverage = snap.scoreCoverage;
                ctx.dataMissing = snap.dataMissing ?? "";
                ctx.sourceSummary = snap.sourceSummary ?? "";
                ctx.warnings = snap.warnings ?? "";
                ctx.tradingDayHint = snap.tradingDay;
                ctx.quality = snap.quality;
            }
            ComputeRiskMetrics(ctx, cfg, st, (double)PlanEngine.GetCash(cfg), now);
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
            if (r.ok && st != null)
            {
                // 计划生成成功后才写入“今日基准点”；同日刷新只覆盖今天，不改变今天之前的历史分母
                PlanStore.RecordAssetPoint(cfg, today, st.TotalAmount + (double)PlanEngine.GetCash(cfg));
            }
            if (snap == null)
                r.bandReason = "无行情快照 → 强制防守档（不再默认中性） · " + r.bandReason;
            else
                r.bandReason = r.bandReason + " · 总览原始评分 " + snap.scTotal + " 分（覆盖 " + r.scoreCoverage.ToString("F0", CultureInfo.InvariantCulture) + "%）→ 原始档位 " + band;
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
            string ver = string.IsNullOrEmpty(r.ruleVersion) ? "4.0" : r.ruleVersion;
            sb.AppendLine("枢机 QuantPivot v" + ver + " · 今日操作单（" + when + "）");
            sb.AppendLine("档位：" + r.band + " · 目标权益 " + (r.targetRatio * 100).ToString("F1", CultureInfo.InvariantCulture) + "% · 依据：" + r.bandReason);
            sb.AppendLine("现金模式：" + (r.cashMode == "auto" ? "自动（按当前持仓金额占比，不覆盖手工权重）" : "自定义（手工目标权重）") + " · 目标现金 ¥" + r.targetCash.ToString("N2", CultureInfo.InvariantCulture) + "（" + (r.cashRatio * 100).ToString("F0", CultureInfo.InvariantCulture) + "% 总资产，受最低保留现金托底）");
            sb.AppendLine("总资产 ¥" + r.totalAssets.ToString("N2", CultureInfo.InvariantCulture) + " · 可用现金 ¥" + r.cash.ToString("N2", CultureInfo.InvariantCulture) + " · 当前权益 ¥" + r.currentEquity.ToString("N2", CultureInfo.InvariantCulture) + " → 目标权益 ¥" + r.targetEquity.ToString("N2", CultureInfo.InvariantCulture) + " · 当日买入预算 ¥" + r.buyBudget.ToString("N2", CultureInfo.InvariantCulture));
            sb.AppendLine("数据审计：" + (string.IsNullOrEmpty(r.dataStatus) ? "PASS" : r.dataStatus) + " · 评分覆盖 " + r.scoreCoverage.ToString("F0", CultureInfo.InvariantCulture) + "% · " + (r.dataReasons != null && r.dataReasons.Count > 0 ? string.Join("；", r.dataReasons.ToArray()) : "通过"));
            sb.AppendLine("窗口：" + r.windowStatus + (r.actionable ? "（可执行）" : "（不标注可执行）"));
            sb.AppendLine("可执行 " + r.executableCount + " 笔 · 预排 " + r.prescheduleCount + " 笔（买 ¥" + r.buyTotal.ToString("N2", CultureInfo.InvariantCulture) + " / 卖 ¥" + r.sellTotal.ToString("N2", CultureInfo.InvariantCulture) + "） · 冻结 " + r.lockedCount + " 笔 · 待复核 " + r.reviewCount + " 笔 · 未通过买单 " + (r.blockedOrders == null ? 0 : r.blockedOrders.Count) + " 笔 · 单笔风险累计 " + r.riskUsedPct.ToString("F2", CultureInfo.InvariantCulture) + "%");
            if (!string.IsNullOrEmpty(r.noTradeReason)) sb.AppendLine("当前结论：" + r.noTradeReason);
            sb.AppendLine("说明：15:00 截止；14:30–15:00 为决策窗口；卖出回款到账前不计入现金；分批方式=" + (r.batchMode == "once" ? "一次性" : (r.batchMode == "fixed" ? "固定天数" : "自动：缺口≤3%总资产1天/3–10%2天/>10%3天")) + "，当前第 " + r.batchDay + "/" + r.batchDays + " 个交易日（同基金同日最多1笔，合并提交）。");
            if (r.positionLines != null && r.positionLines.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("仓位体检：");
                foreach (string ln in r.positionLines) sb.AppendLine(" · " + ln);
            }
            if (r.strategyLines != null && r.strategyLines.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("策略解释：");
                foreach (string ln in r.strategyLines) sb.AppendLine(" · " + ln);
            }
            sb.AppendLine();
            if (r.orders.Count == 0) sb.AppendLine("（无订单）");
            foreach (PlanOrder o in r.orders)
            {
                string tag = "";
                if (o.status == "locked") tag = "【冻结】";
                else if (o.status == "review") tag = "【转人工复核】";
                else if (o.status == "preschedule") tag = "【预排·不可执行】";
                else tag = "【可执行】";
                string confTxt = double.IsNaN(o.confidence) ? "" : " · 置信度 " + (o.confidence * 100).ToString("F0", CultureInfo.InvariantCulture) + "%";
                sb.AppendLine(tag + (o.side == "sell" ? "卖出 " : "买入 ") + o.code + " " + o.name + "  ¥" + o.amount.ToString("N2", CultureInfo.InvariantCulture) + (o.side == "buy" ? " · 单笔风险 " + o.riskPct.ToString("F2", CultureInfo.InvariantCulture) + "%（¥" + o.riskAmount.ToString("N2", CultureInfo.InvariantCulture) + "）" + confTxt : "") + (string.IsNullOrEmpty(o.batchNote) ? "" : " · " + o.batchNote));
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
                    sb.AppendLine(" × " + o.code + " " + o.name + " 低配差额 ¥" + Math.Max(0, o.targetAmount - o.currentAmount).ToString("N2", CultureInfo.InvariantCulture) + "；当日预算内上限 ¥" + o.amount.ToString("N2", CultureInfo.InvariantCulture) + "（未生成可执行买单） [" + o.gate + "] " + o.blockReason);
            }
            if (r.notices.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("提示与约束：");
                foreach (string n in r.notices) sb.AppendLine(" · " + n);
            }
            sb.AppendLine();
            sb.AppendLine("免责声明：仅本机复算，不自动下单；交易请在销售平台手动确认。");
            return sb.ToString();
        }
    }

    // 建议权重：∝ 策略得分 / 年化波动率，归一化后套核心/卫星单只上限；只回填输入框，用户点保存才生效
    static class QpStrategyAdvisor
    {
        public static Dictionary<string, double> SuggestWeights(PlanConfig cfg, PortfolioData data, PortfolioState st, out string message)
        {
            message = "";
            if (cfg == null) cfg = new PlanConfig();
            if (st == null || st.ActiveFunds == null || st.ActiveFunds.Count == 0) { message = "暂无持仓基金，无法生成建议权重"; return null; }
            List<PortfolioFund> funds = new List<PortfolioFund>();
            List<double> raw = new List<double>();
            List<double> caps = new List<double>();
            string band = PlanStore.ValidBand(cfg.stableBand ?? "") ? cfg.stableBand : "中性";
            double eqRatio = Math.Max(0.10, 1.0 - PlanStore.CashRatioForBand(cfg, band));
            double total = 0;
            int validCnt = 0;
            foreach (PortfolioFund f in st.ActiveFunds)
            {
                if (f == null || string.IsNullOrEmpty(f.code)) continue;
                string m, c, label;
                double score = 0, volPct = 25.0;
                try
                {
                    if (KlineService.ResolveFundProxy(f, out m, out c, out label))
                    {
                        KlineSeries ks = KlineService.LoadOrFetch(m, c, "etf", "day", 160, false);
                        if (ks != null && ks.ok && ks.bars != null && ks.bars.Count >= 61)
                        {
                            TechSnapshot t = Quant.Analyze(ks.bars, null);
                            if (t.ok)
                            {
                                score = Math.Max(0, t.score);
                                double sum = 0, sum2 = 0; int n = 20;
                                for (int i = ks.bars.Count - n; i < ks.bars.Count; i++)
                                {
                                    double r = ks.bars[i - 1].close > 0 ? ks.bars[i].close / ks.bars[i - 1].close - 1.0 : 0;
                                    sum += r; sum2 += r * r;
                                }
                                double mean = sum / n; double var = Math.Max(0, sum2 / n - mean * mean);
                                volPct = Math.Sqrt(var) * Math.Sqrt(252.0) * 100.0;
                                validCnt++;
                            }
                        }
                    }
                }
                catch { }
                double v = Math.Max(1.0, volPct);
                double rw = score <= 0.1 ? 0 : score / v;
                string role = QpStopMatrix.NormalizeRole(PlanStore.ResolveStrategy(cfg, f));
                bool coreRole = role == "core" || role == "value";
                double capPct = (coreRole ? cfg.coreMaxFundPct : cfg.satMaxFundPct) / eqRatio;
                if (capPct <= 0) capPct = coreRole ? 50.0 : 25.0;
                capPct = Math.Max(1.0, Math.Min(100.0, capPct));
                funds.Add(f); raw.Add(rw); caps.Add(capPct); total += rw;
            }
            if (validCnt == 0 || funds.Count == 0) { message = "代理K线历史不足或技术评分不可用，无法生成建议权重（请先在K线页刷新缓存）"; return null; }
            if (total <= 1e-9) { message = "当前策略得分均为 0，建议不配置权益、保留现金；未覆盖手工权重"; return null; }
            int cnt = funds.Count;
            double[] w = new double[cnt];
            for (int i = 0; i < cnt; i++) w[i] = raw[i] / total * 100.0;
            for (int pass = 0; pass < 20; pass++)
            {
                double excess = 0, freeRaw = 0;
                for (int i = 0; i < cnt; i++)
                {
                    if (w[i] > caps[i] + 1e-9) { excess += w[i] - caps[i]; w[i] = caps[i]; }
                    else if (w[i] < caps[i] - 1e-9) freeRaw += raw[i];
                }
                if (excess <= 1e-7) break;
                if (freeRaw <= 1e-9) break;
                for (int i = 0; i < cnt; i++)
                    if (w[i] < caps[i] - 1e-9) w[i] += excess * raw[i] / freeRaw;
            }
            double sumW = 0; for (int i = 0; i < cnt; i++) sumW += w[i];
            if (sumW < 99.5)
            {
                message = "受单只上限约束（核心" + cfg.coreMaxFundPct.ToString("F0", CultureInfo.InvariantCulture) + "% / 卫星" + cfg.satMaxFundPct.ToString("F0", CultureInfo.InvariantCulture) + "% 总资产），建议权重合计仅 " + sumW.ToString("F1", CultureInfo.InvariantCulture) + "%，无法达到100%；请增加持仓基金或提高单只上限";
                return null;
            }
            Dictionary<string, double> result = new Dictionary<string, double>();
            double roundedSum = 0; int lastIdx = 0;
            for (int i = 0; i < cnt; i++)
            {
                double wi = Math.Round(w[i], 2, MidpointRounding.AwayFromZero);
                if (wi < 0) wi = 0;
                // 套上限后四舍五入不能越界
                if (wi > Math.Floor(caps[i] * 100) / 100.0) wi = Math.Floor(caps[i] * 100) / 100.0;
                result[funds[i].code] = wi; roundedSum += wi; if (wi > 0) lastIdx = i;
            }
            double diff = Math.Round(100.0 - roundedSum, 2);
            if (Math.Abs(diff) > 0.001)
            {
                // 尾差只在未达上限的基金之间按剩余空间分配，保证合计精确 100 且不越单只上限
                for (int pass = 0; pass < 4 && Math.Abs(diff) > 0.001; pass++)
                {
                    for (int i = 0; i < cnt && Math.Abs(diff) > 0.001; i++)
                    {
                        string ck = funds[i].code;
                        double capR = Math.Floor(caps[i] * 100) / 100.0;
                        double cur = result[ck];
                        if (diff > 0)
                        {
                            double add = Math.Min(diff, Math.Max(0, capR - cur));
                            if (add > 0) { result[ck] = Math.Round(cur + add, 2); diff = Math.Round(100.0 - SumDict(result, funds), 2); }
                        }
                        else
                        {
                            double sub = Math.Min(-diff, Math.Max(0, cur));
                            if (sub > 0) { result[ck] = Math.Round(cur - sub, 2); diff = Math.Round(100.0 - SumDict(result, funds), 2); }
                        }
                    }
                }
            }
            double finalSum = SumDict(result, funds);
            if (Math.Abs(finalSum - 100.0) > 0.05)
            {
                message = "受单只上限约束，舍入后的建议权重合计 " + finalSum.ToString("0.##", CultureInfo.InvariantCulture) + "%，无法安全对齐 100%；请增加持仓基金或提高单只上限";
                return null;
            }
            message = "已按 策略得分÷年化波动率 生成建议权重（参考档位权益比例 " + (eqRatio * 100).ToString("F0", CultureInfo.InvariantCulture) + "% 套核心/卫星单只上限；可用K线 " + validCnt + "/" + cnt + " 只，缺失按0处理）；尚未保存，确认后点「保存规则」生效";
            return result;
        }

        static double SumDict(Dictionary<string, double> d, List<PortfolioFund> fs)
        {
            double s = 0;
            foreach (PortfolioFund f in fs) { double v; if (d.TryGetValue(f.code, out v)) s += v; }
            return s;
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
