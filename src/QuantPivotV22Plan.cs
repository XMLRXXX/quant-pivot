using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace QuantPivot
{
    // ======================= v2.2 exact plan / rules =======================

    class PlanTarget
    {
        public string code { get; set; }
        public double weight { get; set; }
        public PlanTarget() { code = ""; }
    }

    class PlanConfig
    {
        public double cash { get; set; }
        public double band { get; set; }          // 再平衡权重偏离带宽（百分点）
        public double minDiff { get; set; }       // 单只最小差额（元）
        public double minTrade { get; set; }      // 单笔最低金额（元）
        public int maxOrders { get; set; }        // 单日最多可执行笔数
        public bool enableShortTerm { get; set; }
        public int feeGuardDays { get; set; }     // C类/未识别份额持有保护天数
        public double attackRatio { get; set; }
        public double neutralRatio { get; set; }
        public double defenseRatio { get; set; }
        public List<PlanTarget> targets { get; set; }
        public bool isDefault { get; set; }

        public PlanConfig()
        {
            cash = 0;
            band = 3.0;
            minDiff = 200;
            minTrade = 100;
            maxOrders = 4;
            enableShortTerm = true;
            feeGuardDays = 7;
            attackRatio = 1.00;
            neutralRatio = 0.85;
            defenseRatio = 0.70;
            targets = new List<PlanTarget>();
            isDefault = true;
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
        public string status = "ok";      // ok / locked
        public string lockReason = "";
        public double feeRate = double.NaN;
        public double holdingDays = double.NaN;
        public bool _checked;
    }

    class PlanResult
    {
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
        public PlanResult() { orders = new List<PlanOrder>(); notices = new List<string>(); lookthrough = new List<LookStock>(); }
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

        public static double DefaultWeight(string code, bool hasDefault)
        {
            double w;
            if (hasDefault && DefaultWeights.TryGetValue(code, out w)) return w;
            return 0;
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
            if (cfg.targets == null) { cfg.targets = new List<PlanTarget>(); changed = true; }
            if (cfg.minTrade <= 0) cfg.minTrade = 100;
            if (cfg.maxOrders <= 0) cfg.maxOrders = 4;
            if (cfg.feeGuardDays < 0) cfg.feeGuardDays = 7;
            if (cfg.attackRatio <= 0) cfg.attackRatio = 1.0;
            if (cfg.neutralRatio <= 0) cfg.neutralRatio = 0.85;
            if (cfg.defenseRatio <= 0) cfg.defenseRatio = 0.70;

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
                        if (!loaded)
                        {
                            // 只有不存在 plan.json 时才套用默认模板；已有配置时新基金默认 0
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

        public static HashSet<string> LoadChecked(string date)
        {
            try
            {
                string p = Path.Combine(StateDir, "state.json");
                if (!File.Exists(p)) return new HashSet<string>();
                PlanCheckedState st = Api.Deserialize<PlanCheckedState>(File.ReadAllText(p, Encoding.UTF8));
                if (st == null || st.date != date || st.checkedIds == null) return new HashSet<string>();
                HashSet<string> set = new HashSet<string>();
                foreach (string id in st.checkedIds) set.Add(id);
                return set;
            }
            catch { return new HashSet<string>(); }
        }

        public static void SaveChecked(string date, HashSet<string> ids)
        {
            try
            {
                Directory.CreateDirectory(StateDir);
                PlanCheckedState st = new PlanCheckedState();
                st.date = date;
                st.checkedIds = new List<string>(ids);
                File.WriteAllText(Path.Combine(StateDir, "state.json"), Api.Serialize(st), new UTF8Encoding(false));
            }
            catch { }
        }

        public static void SaveResult(PlanResult r)
        {
            try
            {
                if (r == null || string.IsNullOrEmpty(r.date)) return;
                Directory.CreateDirectory(StateDir);
                File.WriteAllText(Path.Combine(StateDir, "result-" + r.date + ".json"), Api.Serialize(r), new UTF8Encoding(false));
            }
            catch { }
        }
    }

    class PlanCheckedState
    {
        public string date { get; set; }
        public List<string> checkedIds { get; set; }
        public PlanCheckedState() { date = ""; checkedIds = new List<string>(); }
    }

    static class PlanEngine
    {
        static decimal Money2(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return 0m;
            return decimal.Round((decimal)v, 2, MidpointRounding.AwayFromZero);
        }

        static string M(decimal v)
        {
            return "¥" + v.ToString("N2", CultureInfo.InvariantCulture);
        }

        public static decimal GetCash(PlanConfig cfg)
        {
            return Money2(cfg == null ? 0 : cfg.cash);
        }

        static string ShareClass(PortfolioFund f)
        {
            string n = (f == null ? "" : (f.name ?? "")).Trim();
            if (n.EndsWith("A", StringComparison.OrdinalIgnoreCase)) return "A";
            if (n.EndsWith("C", StringComparison.OrdinalIgnoreCase)) return "C";
            return "C";
        }

        static bool IsQdii(PortfolioFund f)
        {
            if (f == null) return false;
            string all = (f.name ?? "") + " " + (f.indexName ?? "");
            return f.code == "016452" || all.IndexOf("QDII", StringComparison.OrdinalIgnoreCase) >= 0 || all.IndexOf("纳斯达克") >= 0 || all.IndexOf("纳指") >= 0;
        }

        class Lot { public DateTime date; public decimal amount; }

        // 按流水 FIFO 计算可卖份额：opening + buy - sell，按持有天数判断是否免赎回费
        static decimal EligibleSell(PortfolioData data, PortfolioState st, PortfolioFund f, DateTime asOf, int guardDays, out double heldDays, out decimal totalHeld)
        {
            heldDays = double.NaN; totalHeld = 0m;
            FundPosition pos = PortfolioStore.GetPosition(st, f.code);
            decimal current = Money2(pos == null ? 0 : pos.amount);
            if (current <= 0) return 0m;
            List<Lot> lots = new List<Lot>();
            DateTime openDate = DateTime.Today;
            try { if (!string.IsNullOrEmpty(data.openingDate)) openDate = DateTime.ParseExact(data.openingDate, "yyyy-MM-dd", CultureInfo.InvariantCulture); } catch { }
            if (data.openings != null)
            {
                foreach (OpeningPosition o in data.openings)
                {
                    if (o == null || o.code != f.code) continue;
                    DateTime d = openDate;
                    try { if (!string.IsNullOrEmpty(o.date)) d = DateTime.ParseExact(o.date, "yyyy-MM-dd", CultureInfo.InvariantCulture); } catch { }
                    decimal a = Money2(o.amount);
                    if (a > 0) lots.Add(new Lot { date = d, amount = a });
                }
            }
            List<TradeRecord> trades = new List<TradeRecord>();
            if (data.trades != null) foreach (TradeRecord t in data.trades) if (t != null && t.code == f.code) trades.Add(t);
            trades.Sort(delegate(TradeRecord a, TradeRecord b)
            {
                int c = string.CompareOrdinal(a.date ?? "", b.date ?? "");
                if (c != 0) return c;
                return a.createdAt.CompareTo(b.createdAt);
            });
            foreach (TradeRecord t in trades)
            {
                DateTime d = asOf;
                try { if (!string.IsNullOrEmpty(t.date)) d = DateTime.ParseExact(t.date, "yyyy-MM-dd", CultureInfo.InvariantCulture); } catch { }
                decimal a = Money2(t.amount);
                if (t.type == "buy" || t.type == "dividend")
                {
                    if (a > 0) lots.Add(new Lot { date = d, amount = a });
                }
                else if (t.type == "sell")
                {
                    decimal remain = a;
                    for (int i = 0; i < lots.Count && remain > 0; i++)
                    {
                        decimal take = Math.Min(lots[i].amount, remain);
                        lots[i].amount -= take; remain -= take;
                    }
                }
            }
            decimal sum = 0m;
            foreach (Lot l in lots) sum += l.amount;
            // 校准/分红导致的差额归入最早一笔（持有期最长），避免凭空冻结
            if (Math.Abs(sum - current) > 0.01m)
            {
                decimal diff = current - sum;
                if (lots.Count == 0) lots.Add(new Lot { date = openDate, amount = current });
                else { lots[0].amount += diff; if (lots[0].amount < 0) lots[0].amount = 0; }
            }
            decimal eligible = 0m;
            double ageSum = 0; decimal ageW = 0;
            foreach (Lot l in lots)
            {
                if (l.amount <= 0) continue;
                double age = (asOf.Date - l.date.Date).TotalDays;
                if (age < 0) age = 0;
                ageSum += age * (double)l.amount; ageW += l.amount;
                totalHeld += l.amount;
                if (guardDays <= 0 || age >= guardDays) eligible += l.amount;
            }
            if (ageW > 0) heldDays = ageSum / (double)ageW;
            if (eligible > current) eligible = current;
            return eligible;
        }

        public static PlanResult Build(PlanConfig cfg, PortfolioState st, PortfolioData data, string band, Dictionary<string, KlineSeries> series, DateTime now, bool qdiiWindowOverride)
        {
            PlanResult r = new PlanResult();
            if (cfg == null) cfg = new PlanConfig();
            r.date = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            r.generatedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            if (st == null || st.ActiveFunds.Count == 0) { r.ok = false; r.error = "暂无持仓，无法生成操作单"; return r; }
            string b = band ?? "";
            if (b.IndexOf("进攻") >= 0) r.band = "进攻";
            else if (b.IndexOf("防守") >= 0) r.band = "防守";
            else r.band = "中性";
            r.targetRatio = r.band == "进攻" ? cfg.attackRatio : (r.band == "防守" ? cfg.defenseRatio : cfg.neutralRatio);
            if (r.targetRatio <= 0 || r.targetRatio > 1.2) r.targetRatio = 0.85;
            decimal cash = GetCash(cfg);
            r.cash = (double)cash;
            double totalAssets = st.TotalAmount + (double)cash;
            r.totalAssets = totalAssets;
            if (totalAssets <= 0.01) { r.ok = false; r.error = "总资产为0，无法计算目标金额"; return r; }
            double targetEquity = Math.Round(totalAssets * r.targetRatio, 2);
            r.targetEquity = targetEquity;
            r.bandReason = "档位=" + r.band + " · 目标权益比例 " + (r.targetRatio * 100).ToString("F0", CultureInfo.InvariantCulture) + "%（进攻100% / 中性85% / 防守70%）";

            Dictionary<string, PlanOrder> sells = new Dictionary<string, PlanOrder>();
            List<PlanOrder> buys = new List<PlanOrder>();
            List<KeyValuePair<PortfolioFund, double>> buyWants = new List<KeyValuePair<PortfolioFund, double>>();
            bool isFriday = now.DayOfWeek == DayOfWeek.Friday;
            bool inQdiiWindow = qdiiWindowOverride || (isFriday && now.TimeOfDay >= new TimeSpan(14, 30, 0) && now.TimeOfDay <= new TimeSpan(15, 0, 0));

            foreach (PortfolioFund f in st.ActiveFunds)
            {
                if (f == null || string.IsNullOrEmpty(f.code)) continue;
                FundPosition pos = PortfolioStore.GetPosition(st, f.code);
                double cur = pos == null ? 0 : pos.amount;
                double w = PlanStore.WeightOf(cfg, f.code);
                double targetAmt = Math.Round(targetEquity * w / 100.0, 2);
                double diff = targetAmt - cur;
                double curW = cur / totalAssets * 100.0;
                double targetW = targetAmt / totalAssets * 100.0;
                double wDiff = diff / totalAssets * 100.0;
                bool qdii = IsQdii(f);
                if (qdii && !inQdiiWindow)
                {
                    r.notices.Add(f.code + " " + f.name + "：QDII 仅在周五 14:30–15:00 窗口处理，今日只列周度观察（T+2 确认）");
                    continue;
                }
                // 1) 再平衡卖单
                if (diff < 0 && Math.Abs(diff) >= cfg.minDiff && Math.Abs(wDiff) >= cfg.band)
                {
                    decimal amt = Money2(Math.Min(-diff, cur));
                    if (amt >= Money2(cfg.minTrade))
                    {
                        PlanOrder o = new PlanOrder();
                        o.code = f.code; o.name = f.name; o.side = "sell"; o.type = "rebalance";
                        o.amount = amt; o.currentAmount = cur; o.targetAmount = targetAmt;
                        o.currentWeight = curW; o.targetWeight = w;
                        o.reason = "再平衡：当前 " + curW.ToString("F1", CultureInfo.InvariantCulture) + "% → 目标 " + w.ToString("F1", CultureInfo.InvariantCulture) + "%，超配 " + Math.Abs(wDiff).ToString("F1", CultureInfo.InvariantCulture) + " 个百分点（≥带宽 " + cfg.band.ToString("F1", CultureInfo.InvariantCulture) + "%）";
                        o.detail = "目标金额 " + M(Money2(targetAmt)) + " · 当前 " + M(Money2(cur)) + " · 差额 " + M(Money2(diff));
                        sells[f.code] = o;
                    }
                }
                // 2) 目标买入（先收集，后面按现金分配）
                if (diff > 0 && diff >= cfg.minDiff && Math.Abs(wDiff) >= cfg.band)
                    buyWants.Add(new KeyValuePair<PortfolioFund, double>(f, diff));

                // 3) 短线信号（QDII 不做日内，只周度；A/C 均按趋势波段规则）
                if (cfg.enableShortTerm && !qdii && series != null && series.ContainsKey(f.code))
                {
                    KlineSeries ks = series[f.code];
                    if (ks != null && ks.ok && ks.bars != null && ks.bars.Count >= 20)
                    {
                        TechSnapshot t = Quant.Analyze(ks.bars, null);
                        if (t.ok && (t.action == "止损减仓" || t.action == "止盈减仓"))
                        {
                            decimal stAmt = Money2(cur * 0.5);
                            if (stAmt >= Money2(cfg.minTrade) && cur >= 1)
                            {
                                PlanOrder o;
                                bool had = sells.TryGetValue(f.code, out o);
                                if (!had || stAmt > o.amount)
                                {
                                    PlanOrder no = new PlanOrder();
                                    no.code = f.code; no.name = f.name; no.side = "sell"; no.type = "short";
                                    no.amount = stAmt; no.currentAmount = cur; no.targetAmount = targetAmt;
                                    no.currentWeight = curW; no.targetWeight = w;
                                    no.reason = "短线" + t.action + "（卖50%）：" + t.summary + "；代理K线 " + ks.code + " · " + t.signals[0];
                                    no.detail = "触发规则：跌破MA20且MACD走弱 → 卖50%；次日未收回再卖剩余50%。当前 " + M(Money2(cur)) + "，卖50%=" + M(stAmt);
                                    sells[f.code] = no;
                                }
                            }
                        }
                        else if (t.ok && t.action == "观察" && cur <= 0.005)
                        {
                            // 无持仓且趋势未确认，不生成买单，仅在提示里说明
                        }
                    }
                }
            }

            // 买单按差额从大到小分配现有现金（卖出回款到账前不计入当日可用现金）
            buyWants.Sort(delegate(KeyValuePair<PortfolioFund, double> x, KeyValuePair<PortfolioFund, double> y) { return y.Value.CompareTo(x.Value); });
            decimal cashLeft = cash;
            foreach (KeyValuePair<PortfolioFund, double> kv in buyWants)
            {
                PortfolioFund f = kv.Key;
                double want = kv.Value;
                decimal need = Money2(want);
                if (cashLeft < Money2(cfg.minTrade))
                {
                    r.notices.Add("可用现金不足：跳过 " + f.code + " " + f.name + " 目标买入 " + M(need) + "（剩余现金 " + M(cashLeft) + "；卖出回款到账前不可用）");
                    continue;
                }
                decimal amt = Math.Min(need, cashLeft);
                if (amt < Money2(cfg.minTrade))
                {
                    r.notices.Add("可用现金不足：跳过 " + f.code + " " + f.name + " 目标买入 " + M(need) + "（剩余现金 " + M(cashLeft) + "）");
                    continue;
                }
                FundPosition pos = PortfolioStore.GetPosition(st, f.code);
                double cur = pos == null ? 0 : pos.amount;
                double w = PlanStore.WeightOf(cfg, f.code);
                PlanOrder o = new PlanOrder();
                o.code = f.code; o.name = f.name; o.side = "buy"; o.type = "rebalance";
                o.amount = amt; o.currentAmount = cur; o.targetAmount = Math.Round(targetEquity * w / 100.0, 2);
                o.currentWeight = cur / totalAssets * 100.0; o.targetWeight = w;
                o.reason = "再平衡：当前 " + o.currentWeight.ToString("F1", CultureInfo.InvariantCulture) + "% → 目标 " + w.ToString("F1", CultureInfo.InvariantCulture) + "%，低配 " + ((o.targetAmount - cur) / totalAssets * 100.0).ToString("F1", CultureInfo.InvariantCulture) + " 个百分点";
                o.detail = "目标金额 " + M(Money2(o.targetAmount)) + " · 当前 " + M(Money2(cur)) + " · 本次买入 " + M(amt) + "（可用现金 " + M(cashLeft) + "）";
                o.feeNote = "场外基金买入费率以支付宝为准";
                buys.Add(o);
                cashLeft -= amt;
            }

            // 卖单最终校验：份额上限、持有期保护、费用提示
            List<PlanOrder> allSells = new List<PlanOrder>();
            foreach (PlanOrder o in sells.Values)
            {
                PortfolioFund f = PortfolioStore.FindFund(data, o.code);
                if (f == null) continue;
                string cls = ShareClass(f);
                int guard = cls == "A" ? 0 : cfg.feeGuardDays;
                double heldDays; decimal totalHeld;
                decimal eligible = EligibleSell(data, st, f, now, guard, out heldDays, out totalHeld);
                if (o.amount > Money2((double)totalHeld)) o.amount = Money2((double)totalHeld);
                if (o.amount < Money2(cfg.minTrade)) continue;
                o.holdingDays = heldDays;
                if (guard > 0)
                {
                    if (eligible < Money2(cfg.minTrade))
                    {
                        o.status = "locked";
                        o.feeRate = 0.015;
                        decimal fee = Money2((double)o.amount * 0.015);
                        o.lockReason = "持有约 " + (double.IsNaN(heldDays) ? 0 : Math.Round(heldDays)).ToString("F0", CultureInfo.InvariantCulture) + " 天 < " + guard + " 天，C类赎回费预计 1.50%（约 " + M(fee) + "）";
                        o.feeNote = "未满 " + guard + " 天：预计赎回费约 " + M(fee) + "（1.5%，以支付宝为准）；已冻结，不自动列入执行";
                    }
                    else
                    {
                        if (o.amount > eligible)
                        {
                            r.notices.Add(o.code + " " + o.name + "：仅 " + M(eligible) + " 持有满 " + guard + " 天，卖出金额已按可卖份额下调");
                            o.amount = eligible;
                        }
                        o.feeRate = 0;
                        o.feeNote = "持有满 " + guard + " 天，预计赎回费 ¥0.00（以支付宝为准）";
                    }
                }
                else
                {
                    o.feeNote = IsQdii(f) ? "QDII 赎回 T+2 确认，费率以支付宝为准" : "A类赎回费按持有期分档，以支付宝为准";
                }
                allSells.Add(o);
            }

            // 合并 + 按优先级排序：风控/止盈卖 > 再平衡卖 > 买
            List<PlanOrder> ok = new List<PlanOrder>();
            List<PlanOrder> locked = new List<PlanOrder>();
            foreach (PlanOrder o in allSells) { if (o.status == "ok") ok.Add(o); else locked.Add(o); }
            foreach (PlanOrder o in buys) ok.Add(o);
            ok.Sort(delegate(PlanOrder x, PlanOrder y)
            {
                int pa = x.side == "sell" ? (x.type == "short" ? 0 : 1) : 2;
                int pb = y.side == "sell" ? (y.type == "short" ? 0 : 1) : 2;
                if (pa != pb) return pa.CompareTo(pb);
                return y.amount.CompareTo(x.amount);
            });
            if (ok.Count > cfg.maxOrders)
            {
                for (int i = cfg.maxOrders; i < ok.Count; i++)
                    r.notices.Add("超过单日最多 " + cfg.maxOrders + " 笔限制：" + (ok[i].side == "sell" ? "卖出 " : "买入 ") + ok[i].code + " " + ok[i].name + " " + M(ok[i].amount) + " 未列入今日可执行单");
                ok.RemoveRange(cfg.maxOrders, ok.Count - cfg.maxOrders);
            }
            locked.Sort(delegate(PlanOrder x, PlanOrder y) { return y.amount.CompareTo(x.amount); });
            foreach (PlanOrder o in ok) { o.id = r.date + "|" + o.side + "|" + o.code + "|" + o.type; r.orders.Add(o); }
            foreach (PlanOrder o in locked) { o.id = r.date + "|" + o.side + "|" + o.code + "|" + o.type; r.orders.Add(o); }

            // 汇总
            decimal buySum = 0, sellSum = 0; int exec = 0, lockedCnt = 0;
            foreach (PlanOrder o in r.orders)
            {
                if (o.status == "locked") { lockedCnt++; continue; }
                if (o.side == "buy") buySum += o.amount; else sellSum += o.amount;
                exec++;
            }
            r.buyTotal = (double)buySum; r.sellTotal = (double)sellSum; r.executableCount = exec; r.lockedCount = lockedCnt;
            if (r.orders.Count == 0)
                r.notices.Add("今日无可执行/待确认订单：未触发再平衡带宽或短线信号；如需交易请结合规则与个人判断");
            if (r.lockedCount > 0)
                r.notices.Add("有 " + r.lockedCount + " 笔卖单因持有未满 " + cfg.feeGuardDays + " 天被冻结：避免 1.5% 惩罚性赎回费，可等持有期满后再执行");
            return r;
        }
    }

    static class PlanService
    {
        public static PlanResult BuildNow(PlanConfig cfg, PortfolioData data, PortfolioState st, QuoteSnapshot snap, bool forceFetch)
        {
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
            string band = snap == null ? "中性" : snap.band;
            string reason = snap == null ? "无行情快照，默认中性档 85%" : ("总览评分 " + snap.scTotal + " 分 → " + (string.IsNullOrEmpty(snap.band) ? "中性" : snap.band) + "档（目标权益 " + ((snap.band == "进攻" ? cfg.attackRatio : (snap.band == "防守" ? cfg.defenseRatio : cfg.neutralRatio)) * 100).ToString("F0", CultureInfo.InvariantCulture) + "%）");
            PlanResult r = PlanEngine.Build(cfg, st, data, band, series, DateTime.Now, false);
            r.bandReason = r.bandReason + " · " + reason;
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
            if (string.IsNullOrEmpty(when)) when = r.date + " " + r.generatedAt;
            else if (!when.StartsWith(r.date)) when = r.date + " " + when;
            sb.AppendLine("枢机 QuantPivot v2.3 · 今日操作单（" + when + "）");
            sb.AppendLine("档位：" + r.band + " · 目标权益 " + (r.targetRatio * 100).ToString("F0", CultureInfo.InvariantCulture) + "% · 依据：" + r.bandReason);
            sb.AppendLine("总资产 ¥" + r.totalAssets.ToString("N2", CultureInfo.InvariantCulture) + " · 现金 ¥" + r.cash.ToString("N2", CultureInfo.InvariantCulture) + " · 目标权益 ¥" + r.targetEquity.ToString("N2", CultureInfo.InvariantCulture));
            sb.AppendLine("可执行 " + r.executableCount + " 笔（买 ¥" + r.buyTotal.ToString("N2", CultureInfo.InvariantCulture) + " / 卖 ¥" + r.sellTotal.ToString("N2", CultureInfo.InvariantCulture) + "） · 冻结 " + r.lockedCount + " 笔");
            sb.AppendLine("说明：场外基金 15:00 截止；14:30 前为预演，14:30–14:45 决策，14:45–14:50 重算，14:50–15:00 最后确认；15:00 后订单仅供下一交易日预排。卖出回款到账前不计入当日可用现金。");
            sb.AppendLine();
            if (r.orders.Count == 0) sb.AppendLine("（无订单）");
            foreach (PlanOrder o in r.orders)
            {
                string tag = o.status == "locked" ? "【冻结】" : "";
                sb.AppendLine(tag + (o.side == "sell" ? "卖出 " : "买入 ") + o.code + " " + o.name + "  ¥" + o.amount.ToString("N2", CultureInfo.InvariantCulture));
                sb.AppendLine("  当前 " + o.currentWeight.ToString("F1", CultureInfo.InvariantCulture) + "% → 目标 " + o.targetWeight.ToString("F1", CultureInfo.InvariantCulture) + "%｜" + o.reason);
                if (!string.IsNullOrEmpty(o.detail)) sb.AppendLine("  " + o.detail);
                if (!string.IsNullOrEmpty(o.feeNote)) sb.AppendLine("  费用/确认：" + o.feeNote);
                if (o.status == "locked" && !string.IsNullOrEmpty(o.lockReason)) sb.AppendLine("  冻结原因：" + o.lockReason);
            }
            if (r.notices.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("提示与约束：");
                foreach (string n in r.notices) sb.AppendLine(" · " + n);
            }
            sb.AppendLine();
            sb.AppendLine("免责声明：以上由规则引擎按您设定的目标模板与短线纪律生成，不构成投资建议；历史回测不代表未来，交易请在支付宝由本人确认，不自动下单。");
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
