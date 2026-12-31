using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace QuantPivot
{
    // ======================= Portfolio ledger =======================

    class PortfolioFund
    {
        public string code { get; set; }
        public string name { get; set; }
        public string group { get; set; }
        public string etfCode { get; set; }
        public string lookthroughCode { get; set; }
        public string etfName { get; set; }
        public string indexName { get; set; }
        public bool archived { get; set; }
        public string addedDate { get; set; }
        public string valuationType { get; set; }
        public string valuationBoard { get; set; }
        public string valuationName { get; set; }
        public string proxyCode { get; set; }
        public string proxyLabel { get; set; }
        // 基金级交易规则元数据（不依赖名称猜测；未知费率用 -1 表示未配置）
        public string fundType { get; set; }      // equity/index/hybrid/bond/money/qdii/fof/etf/stock/other
        public string shareClass { get; set; }    // A/C/E/I/空
        public bool qdii { get; set; }
        public double buyFeeRate { get; set; }    // 小数，如 0.0012；-1=未配置
        public double redeemLt7 { get; set; }
        public double redeemLt30 { get; set; }
        public double redeemLt180 { get; set; }
        public double redeemGe180 { get; set; }
        public double minBuyAmount { get; set; }
        public double maxDailyBuy { get; set; }   // 0=不限
        public double minRedeemAmount { get; set; } // 原份额/金额门槛（按金额近似）
        public int lockDays { get; set; }
        public int confirmDays { get; set; }      // 申赎确认 T+N；0=自动（QDII=2，其余=1）
        public bool purchasePaused { get; set; }
        public bool redeemPaused { get; set; }
        public bool exchangeTraded { get; set; }
        public double salesServiceRate { get; set; } // 年费率，-1=未配置
        public bool feeAuto { get; set; }
        public string feeSourceNote { get; set; }
        public bool annLimit { get; set; }
        public bool annApproxLimit { get; set; }
        public string annUpdatedAt { get; set; }
        public string annDate { get; set; }
        public string annTitle { get; set; }
        public string annCode { get; set; }
        public string annNote { get; set; }
        public string giantRedemptionDate { get; set; }

        public PortfolioFund()
        {
            code = ""; name = ""; group = "其他"; etfCode = ""; lookthroughCode = ""; etfName = ""; indexName = ""; addedDate = "";
            valuationType = ""; valuationBoard = ""; valuationName = ""; proxyCode = ""; proxyLabel = "";
            fundType = "other"; shareClass = ""; qdii = false;
            buyFeeRate = -1; redeemLt7 = -1; redeemLt30 = -1; redeemLt180 = -1; redeemGe180 = -1;
            minBuyAmount = 0; maxDailyBuy = 0; minRedeemAmount = 0; lockDays = 0; confirmDays = 0;
            purchasePaused = false; redeemPaused = false; exchangeTraded = false; salesServiceRate = -1;
            feeAuto = false; feeSourceNote = ""; annLimit = false; annApproxLimit = false;
            annUpdatedAt = ""; annDate = ""; annTitle = ""; annCode = ""; annNote = ""; giantRedemptionDate = "";
        }
    }

    class OpeningPosition
    {
        public string code { get; set; }
        public double amount { get; set; }
        public double holdingProfit { get; set; }
        public double yesterdayPnl { get; set; }
        public string date { get; set; }
        public string note { get; set; }
        public bool snapshot { get; set; } // true = 期初建账快照（date 是快照日，不是实际买入日）
        public OpeningPosition() { code = ""; date = ""; note = ""; }
    }

    class TradeRecord
    {
        public string id { get; set; }
        public string date { get; set; }
        public string code { get; set; }
        public string type { get; set; }   // buy, sell, dividend, calibrate
        public double amount { get; set; }
        public double profit { get; set; } // calibrate: new holdingProfit
        public double? yesterdayPnl { get; set; } // calibrate 可选：同时校准昨日收益
        public string confirmDate { get; set; }   // 实际/预计确认日（持有天数从确认日起算）
        public string status { get; set; }        // confirmed/pending/failed/cancelled（空=confirmed）
        public double fee { get; set; }
        public string note { get; set; }
        public long createdAt { get; set; }
        public TradeRecord() { id = ""; date = ""; code = ""; type = "buy"; note = ""; confirmDate = ""; status = "confirmed"; fee = 0; }
    }

    class PortfolioData
    {
        public int version { get; set; }
        public string openingDate { get; set; }
        public List<PortfolioFund> funds { get; set; }
        public List<OpeningPosition> openings { get; set; }
        public List<TradeRecord> trades { get; set; }
        public PortfolioData()
        {
            version = 2;
            openingDate = "";
            funds = new List<PortfolioFund>();
            openings = new List<OpeningPosition>();
            trades = new List<TradeRecord>();
        }
    }

    class FundPosition
    {
        public string code;
        public double amount;
        public double holdingProfit;
        public double yesterdayPnl;
    }

    class PortfolioState
    {
        public List<PortfolioFund> AllFunds = new List<PortfolioFund>();
        public List<PortfolioFund> ActiveFunds = new List<PortfolioFund>();
        public List<PortfolioFund> ArchivedFunds = new List<PortfolioFund>();
        public List<HoldingConfig> ActiveHoldings = new List<HoldingConfig>();
        public Dictionary<string, FundPosition> Positions = new Dictionary<string, FundPosition>();
        public double TotalAmount;
        public double TotalProfit;
        public double TotalYesterday;
    }

    static class PortfolioStore
    {
        public static string PortfolioPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "portfolio.json"); }
        }

        public static PortfolioData LoadOrMigrate(AppConfig cfg)
        {
            PortfolioData data = null;
            if (File.Exists(PortfolioPath))
            {
                try { data = Api.Deserialize<PortfolioData>(File.ReadAllText(PortfolioPath, Encoding.UTF8)); }
                catch { data = null; }
            }
            if (data == null)
            {
                data = new PortfolioData();
                data.version = 2;
                string baseDate = (cfg != null && !string.IsNullOrEmpty(cfg.holdingsBaseDate)) ? cfg.holdingsBaseDate : DateTime.Now.ToString("yyyy-MM-dd");
                data.openingDate = baseDate;
                if (cfg != null && cfg.holdings != null)
                {
                    foreach (HoldingConfig h in cfg.holdings)
                    {
                        if (h == null || string.IsNullOrEmpty(h.code)) continue;
                        PortfolioFund f = new PortfolioFund();
                        f.code = h.code; f.name = h.name; f.group = string.IsNullOrEmpty(h.group) ? "其他" : h.group;
                        f.etfCode = h.etfCode ?? ""; f.lookthroughCode = h.lookthroughCode ?? "";
                        f.etfName = h.etfName ?? ""; f.indexName = h.indexName ?? "";
                        f.archived = false; f.addedDate = baseDate;
                        CopyMeta(h, f);
                        data.funds.Add(f);
                        OpeningPosition op = new OpeningPosition();
                        op.code = h.code; op.amount = h.amount; op.holdingProfit = h.holdingProfit;
                        op.yesterdayPnl = h.yesterdayPnl; op.date = baseDate; op.note = "期初快照（销售平台）"; op.snapshot = true;
                        data.openings.Add(op);
                    }
                }
                Save(data);
            }
            Normalize(data);
            return data;
        }

        static void CopyMeta(HoldingConfig h, PortfolioFund f)
        {
            if (h == null || f == null) return;
            f.fundType = h.fundType; f.shareClass = h.shareClass; f.qdii = h.qdii;
            f.buyFeeRate = h.buyFeeRate; f.redeemLt7 = h.redeemLt7; f.redeemLt30 = h.redeemLt30;
            f.redeemLt180 = h.redeemLt180; f.redeemGe180 = h.redeemGe180;
            f.minBuyAmount = h.minBuyAmount; f.maxDailyBuy = h.maxDailyBuy; f.minRedeemAmount = h.minRedeemAmount;
            f.lockDays = h.lockDays; f.confirmDays = h.confirmDays;
            f.purchasePaused = h.purchasePaused; f.redeemPaused = h.redeemPaused; f.exchangeTraded = h.exchangeTraded;
            f.salesServiceRate = h.salesServiceRate;
            f.feeAuto = h.feeAuto; f.feeSourceNote = h.feeSourceNote ?? "";
            f.annLimit = h.annLimit; f.annApproxLimit = h.annApproxLimit; f.annUpdatedAt = h.annUpdatedAt ?? "";
            f.annDate = h.annDate ?? ""; f.annTitle = h.annTitle ?? ""; f.annCode = h.annCode ?? ""; f.annNote = h.annNote ?? ""; f.giantRedemptionDate = h.giantRedemptionDate ?? "";
        }

        public static string NormalizeTradeType(string type)
        {
            string raw = (type ?? "").Trim().ToLowerInvariant().Replace(" ", "").Replace("_", "").Replace("-", "");
            if (raw.Length == 0) return "buy";
            switch (raw)
            {
                case "buy":
                case "subscribe":
                case "purchase":
                case "买入":
                case "申购":
                case "加仓":
                    return "buy";
                case "sell":
                case "redeem":
                case "redemption":
                case "卖出":
                case "赎回":
                case "减仓":
                    return "sell";
                case "dividend":
                case "reinvest":
                case "分红":
                case "红利再投":
                    return "dividend";
                case "cashdividend":
                case "cash":
                case "现金分红":
                    return "cashdividend";
                case "calibrate":
                case "calibration":
                case "校准":
                case "修正":
                    return "calibrate";
                default:
                    return raw; // 未知类型保留，不自动当买入
            }
        }

        static void Normalize(PortfolioData data)
        {
            if (data == null) return;
            if (data.version <= 0) data.version = 2;
            if (data.openingDate == null) data.openingDate = DateTime.Now.ToString("yyyy-MM-dd");
            if (data.funds == null) data.funds = new List<PortfolioFund>();
            if (data.openings == null) data.openings = new List<OpeningPosition>();
            if (data.trades == null) data.trades = new List<TradeRecord>();
            foreach (PortfolioFund f in data.funds)
            {
                if (f == null) continue;
                if (f.code == null) f.code = "";
                if (f.name == null) f.name = "";
                if (string.IsNullOrEmpty(f.group)) f.group = "其他";
                if (f.etfCode == null) f.etfCode = "";
                if (f.lookthroughCode == null) f.lookthroughCode = "";
                if (f.etfName == null) f.etfName = "";
                if (f.indexName == null) f.indexName = "";
                if (f.addedDate == null) f.addedDate = data.openingDate;
                if (f.valuationType == null) f.valuationType = "";
                if (f.valuationBoard == null) f.valuationBoard = "";
                if (f.valuationName == null) f.valuationName = "";
                if (f.proxyCode == null) f.proxyCode = "";
                if (f.proxyLabel == null) f.proxyLabel = "";
                if (f.fundType == null || f.fundType.Length == 0) f.fundType = "other";
                if (f.shareClass == null) f.shareClass = "";
                if (f.fundType == "other" && f.shareClass.Length == 0) AutoMeta(f, "");
                if (double.IsNaN(f.buyFeeRate)) f.buyFeeRate = -1;
                if (double.IsNaN(f.redeemLt7)) f.redeemLt7 = -1;
                if (double.IsNaN(f.redeemLt30)) f.redeemLt30 = -1;
                if (double.IsNaN(f.redeemLt180)) f.redeemLt180 = -1;
                if (double.IsNaN(f.redeemGe180)) f.redeemGe180 = -1;
                if (double.IsNaN(f.salesServiceRate)) f.salesServiceRate = -1;
                if (f.minBuyAmount < 0) f.minBuyAmount = 0;
                if (f.maxDailyBuy < 0) f.maxDailyBuy = 0;
                if (f.minRedeemAmount < 0) f.minRedeemAmount = 0;
                if (f.lockDays < 0) f.lockDays = 0;
                if (f.confirmDays < 0) f.confirmDays = 0;
                if (f.feeSourceNote == null) f.feeSourceNote = "";
                if (f.annUpdatedAt == null) f.annUpdatedAt = "";
                if (f.annDate == null) f.annDate = "";
                if (f.annTitle == null) f.annTitle = "";
                if (f.annCode == null) f.annCode = "";
                if (f.annNote == null) f.annNote = "";
                if (f.giantRedemptionDate == null) f.giantRedemptionDate = "";
                // 存量基金费率自动补全：只补五档全未配置的，不覆盖手工值
                QpFeeGuard.AutoFillFundFees(f);
            }
            foreach (OpeningPosition op in data.openings)
            {
                if (op == null) continue;
                if (op.code == null) op.code = "";
                if (op.date == null) op.date = "";
                if (op.note == null) op.note = "";
                // 兼容旧账本：来自销售平台的期初快照从未记录真实买入日，date 只是建账基准日
                if (!string.IsNullOrEmpty(op.note) && op.note.IndexOf("期初快照", StringComparison.Ordinal) >= 0) op.snapshot = true;
            }
            foreach (TradeRecord t in data.trades)
            {
                if (t == null) continue;
                if (t.id == null) t.id = Guid.NewGuid().ToString("N");
                t.type = NormalizeTradeType(t.type);
                if (t.date == null) t.date = DateTime.Now.ToString("yyyy-MM-dd");
                if (t.confirmDate == null) t.confirmDate = "";
                if (string.IsNullOrEmpty(t.status)) t.status = "confirmed";
                if (t.note == null) t.note = "";
            }
        }

        public static void Save(PortfolioData data)
        {
            try
            {
                string dir = Path.GetDirectoryName(PortfolioPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(PortfolioPath, Api.Serialize(data), new UTF8Encoding(false));
            }
            catch { }
        }

        public static PortfolioFund FindFund(PortfolioData data, string code)
        {
            if (data == null || data.funds == null || string.IsNullOrEmpty(code)) return null;
            foreach (PortfolioFund f in data.funds) if (f != null && f.code == code) return f;
            return null;
        }

        public static FundPosition GetPosition(PortfolioState st, string code)
        {
            if (st == null || st.Positions == null || string.IsNullOrEmpty(code)) return null;
            FundPosition p;
            if (st.Positions.TryGetValue(code, out p)) return p;
            return null;
        }

        public static PortfolioState BuildState(PortfolioData data)
        {
            PortfolioState st = new PortfolioState();
            if (data == null) return st;
            Normalize(data);
            st.AllFunds = new List<PortfolioFund>(data.funds);

            Dictionary<string, FundPosition> openingMap = new Dictionary<string, FundPosition>();
            foreach (OpeningPosition op in data.openings)
            {
                if (op == null || string.IsNullOrEmpty(op.code)) continue;
                FundPosition p;
                if (!openingMap.TryGetValue(op.code, out p)) { p = new FundPosition(); p.code = op.code; openingMap[op.code] = p; }
                // 同一基金允许多条期初记录：与 Android 一致累加，不能由最后一条覆盖
                p.amount += op.amount;
                p.holdingProfit += op.holdingProfit;
                p.yesterdayPnl += op.yesterdayPnl;
            }
            foreach (PortfolioFund f in data.funds)
            {
                if (f == null || string.IsNullOrEmpty(f.code)) continue;
                FundPosition p = new FundPosition();
                p.code = f.code;
                FundPosition op;
                if (openingMap.TryGetValue(f.code, out op) && op != null)
                {
                    p.amount = op.amount;
                    p.holdingProfit = op.holdingProfit;
                    p.yesterdayPnl = op.yesterdayPnl;
                }
                st.Positions[f.code] = p;
            }

            List<TradeRecord> trades = new List<TradeRecord>();
            foreach (TradeRecord t in data.trades) if (t != null && !string.IsNullOrEmpty(t.code)) trades.Add(t);
            trades.Sort(delegate(TradeRecord a, TradeRecord b)
            {
                int c = string.CompareOrdinal(a.date ?? "", b.date ?? "");
                if (c != 0) return c;
                int c2 = a.createdAt.CompareTo(b.createdAt);
                if (c2 != 0) return c2;
                return string.CompareOrdinal(a.id ?? "", b.id ?? "");
            });
            foreach (TradeRecord t in trades)
            {
                FundPosition p;
                if (!st.Positions.TryGetValue(t.code, out p))
                {
                    p = new FundPosition();
                    p.code = t.code;
                    st.Positions[t.code] = p;
                }
                string type = NormalizeTradeType(t.type);
                string status = string.IsNullOrEmpty(t.status) ? "confirmed" : t.status.Trim().ToLowerInvariant();
                if (status != "confirmed") continue; // 仅已确认流水计入持仓；待确认/已撤单/失败均不计入
                double amt = t.amount;
                if (double.IsNaN(amt) || double.IsInfinity(amt)) amt = 0;
                if (type == "buy")
                {
                    p.amount += Math.Max(0, amt);
                }
                else if (type == "dividend")
                {
                    p.amount += amt; // 红利再投（增加份额金额）
                    if (p.amount < 0) p.amount = 0;
                }
                else if (type == "cashdividend")
                {
                    p.amount -= Math.Max(0, amt); // 现金分红转出持仓价值（不计入持仓，另计现金）
                    if (p.amount < 0) p.amount = 0;
                }
                else if (type == "sell")
                {
                    double old = p.amount;
                    if (old > 0)
                    {
                        double sold = Math.Min(old, Math.Max(0, amt));
                        double neu = old - sold;
                        if (neu <= 0.005) { p.amount = 0; p.holdingProfit = 0; }
                        else
                        {
                            p.holdingProfit = p.holdingProfit * (neu / old);
                            p.amount = neu;
                        }
                    }
                    else p.amount = 0;
                }
                else if (type == "calibrate")
                {
                    p.amount = Math.Max(0, amt);
                    p.holdingProfit = (double.IsNaN(t.profit) || double.IsInfinity(t.profit)) ? 0 : t.profit;
                    p.yesterdayPnl = t.yesterdayPnl.HasValue && !double.IsNaN(t.yesterdayPnl.Value) && !double.IsInfinity(t.yesterdayPnl.Value) ? t.yesterdayPnl.Value : 0;
                }
            }

            foreach (PortfolioFund f in data.funds)
            {
                if (f == null || string.IsNullOrEmpty(f.code)) continue;
                FundPosition p;
                if (!st.Positions.TryGetValue(f.code, out p)) continue;
                if (p.amount <= 0.005) { p.amount = 0; p.holdingProfit = 0; p.yesterdayPnl = 0; }
                bool active = !f.archived && p.amount > 0.005;
                if (active)
                {
                    st.ActiveFunds.Add(f);
                    HoldingConfig h = new HoldingConfig();
                    h.code = f.code; h.name = f.name; h.group = f.group;
                    h.amount = p.amount; h.holdingProfit = p.holdingProfit; h.yesterdayPnl = p.yesterdayPnl;
                    h.etfCode = f.etfCode ?? ""; h.lookthroughCode = f.lookthroughCode ?? "";
                    h.etfName = f.etfName ?? ""; h.indexName = f.indexName ?? "";
                    h.valuationType = f.valuationType ?? ""; h.valuationBoard = f.valuationBoard ?? "";
                    h.valuationName = f.valuationName ?? ""; h.proxyCode = f.proxyCode ?? ""; h.proxyLabel = f.proxyLabel ?? "";
                    h.fundType = f.fundType ?? "other"; h.shareClass = f.shareClass ?? ""; h.qdii = f.qdii;
                    h.buyFeeRate = f.buyFeeRate; h.redeemLt7 = f.redeemLt7; h.redeemLt30 = f.redeemLt30;
                    h.redeemLt180 = f.redeemLt180; h.redeemGe180 = f.redeemGe180;
                    h.minBuyAmount = f.minBuyAmount; h.maxDailyBuy = f.maxDailyBuy; h.minRedeemAmount = f.minRedeemAmount;
                    h.lockDays = f.lockDays; h.confirmDays = f.confirmDays;
                    h.purchasePaused = f.purchasePaused; h.redeemPaused = f.redeemPaused; h.exchangeTraded = f.exchangeTraded;
                    h.salesServiceRate = f.salesServiceRate;
                    h.feeAuto = f.feeAuto; h.feeSourceNote = f.feeSourceNote ?? "";
                    h.annLimit = f.annLimit; h.annApproxLimit = f.annApproxLimit; h.annUpdatedAt = f.annUpdatedAt ?? "";
                    h.annDate = f.annDate ?? ""; h.annTitle = f.annTitle ?? ""; h.annCode = f.annCode ?? ""; h.annNote = f.annNote ?? ""; h.giantRedemptionDate = f.giantRedemptionDate ?? "";
                    st.ActiveHoldings.Add(h);
                    st.TotalAmount += p.amount;
                    st.TotalProfit += p.holdingProfit;
                    st.TotalYesterday += p.yesterdayPnl;
                }
                else
                {
                    st.ArchivedFunds.Add(f);
                }
            }
            return st;
        }

        public static void SyncConfig(PortfolioData data, AppConfig cfg, PortfolioState st)
        {
            if (cfg == null || st == null) return;
            List<HoldingConfig> list = new List<HoldingConfig>();
            foreach (HoldingConfig h in st.ActiveHoldings)
            {
                HoldingConfig c = new HoldingConfig();
                c.code = h.code; c.name = h.name; c.group = h.group;
                c.amount = h.amount; c.holdingProfit = h.holdingProfit; c.yesterdayPnl = h.yesterdayPnl;
                c.etfCode = h.etfCode; c.lookthroughCode = h.lookthroughCode; c.etfName = h.etfName; c.indexName = h.indexName;
                c.valuationType = h.valuationType; c.valuationBoard = h.valuationBoard; c.valuationName = h.valuationName;
                c.proxyCode = h.proxyCode; c.proxyLabel = h.proxyLabel;
                c.fundType = h.fundType; c.shareClass = h.shareClass; c.qdii = h.qdii;
                c.buyFeeRate = h.buyFeeRate; c.redeemLt7 = h.redeemLt7; c.redeemLt30 = h.redeemLt30;
                c.redeemLt180 = h.redeemLt180; c.redeemGe180 = h.redeemGe180;
                c.minBuyAmount = h.minBuyAmount; c.maxDailyBuy = h.maxDailyBuy; c.minRedeemAmount = h.minRedeemAmount;
                c.lockDays = h.lockDays; c.confirmDays = h.confirmDays;
                c.purchasePaused = h.purchasePaused; c.redeemPaused = h.redeemPaused; c.exchangeTraded = h.exchangeTraded;
                c.salesServiceRate = h.salesServiceRate;
                c.feeAuto = h.feeAuto; c.feeSourceNote = h.feeSourceNote ?? "";
                c.annLimit = h.annLimit; c.annApproxLimit = h.annApproxLimit; c.annUpdatedAt = h.annUpdatedAt ?? "";
                c.annDate = h.annDate ?? ""; c.annTitle = h.annTitle ?? ""; c.annCode = h.annCode ?? ""; c.annNote = h.annNote ?? ""; c.giantRedemptionDate = h.giantRedemptionDate ?? "";
                list.Add(c);
            }
            cfg.holdings = list;
            if (data != null && !string.IsNullOrEmpty(data.openingDate)) cfg.holdingsBaseDate = data.openingDate;
        }

        public static void AutoMeta(PortfolioFund f, string kind)
        {
            if (f == null) return;
            string nm = (f.name ?? "") + " " + (f.indexName ?? "") + " " + (f.etfName ?? "");
            if (string.IsNullOrEmpty(f.shareClass))
            {
                string n = (f.name ?? "").Trim();
                if (n.EndsWith("A", StringComparison.OrdinalIgnoreCase) || n.IndexOf("A类", StringComparison.Ordinal) >= 0) f.shareClass = "A";
                else if (n.EndsWith("C", StringComparison.OrdinalIgnoreCase) || n.IndexOf("C类", StringComparison.Ordinal) >= 0) f.shareClass = "C";
                else if (n.EndsWith("E", StringComparison.OrdinalIgnoreCase) || n.IndexOf("E类", StringComparison.Ordinal) >= 0) f.shareClass = "E";
                else if (n.EndsWith("I", StringComparison.OrdinalIgnoreCase) || n.IndexOf("I类", StringComparison.Ordinal) >= 0) f.shareClass = "I";
            }
            if (kind == "etf") { f.fundType = "etf"; f.exchangeTraded = true; return; }
            if (string.IsNullOrEmpty(f.fundType) || f.fundType == "other")
            {
                if (nm.IndexOf("QDII", StringComparison.OrdinalIgnoreCase) >= 0 || nm.IndexOf("纳斯达克", StringComparison.Ordinal) >= 0 || nm.IndexOf("纳指", StringComparison.Ordinal) >= 0
                    || nm.IndexOf("标普", StringComparison.Ordinal) >= 0 || nm.IndexOf("全球", StringComparison.Ordinal) >= 0 || nm.IndexOf("海外", StringComparison.Ordinal) >= 0) f.fundType = "qdii";
                else if (nm.IndexOf("货币", StringComparison.Ordinal) >= 0) f.fundType = "money";
                else if (nm.IndexOf("债券", StringComparison.Ordinal) >= 0 || nm.IndexOf("债", StringComparison.Ordinal) >= 0) f.fundType = "bond";
                else if (nm.IndexOf("FOF", StringComparison.OrdinalIgnoreCase) >= 0) f.fundType = "fof";
                else if (nm.IndexOf("指数", StringComparison.Ordinal) >= 0 || nm.IndexOf("沪深300", StringComparison.Ordinal) >= 0 || nm.IndexOf("中证", StringComparison.Ordinal) >= 0) f.fundType = "index";
                else if (nm.IndexOf("混合", StringComparison.Ordinal) >= 0) f.fundType = "hybrid";
                else if (nm.IndexOf("股票", StringComparison.Ordinal) >= 0) f.fundType = "equity";
            }
            if (f.fundType == "qdii") f.qdii = true;
        }

        public static void EnsureFund(PortfolioData data, string code, string name, string kind)
        {
            PortfolioFund f = FindFund(data, code);
            if (f != null) { if (string.IsNullOrEmpty(f.name) && !string.IsNullOrEmpty(name)) f.name = name; return; }
            f = new PortfolioFund();
            f.code = code; f.name = string.IsNullOrEmpty(name) ? code : name;
            f.group = "其他";
            f.addedDate = DateTime.Now.ToString("yyyy-MM-dd");
            if (kind == "etf")
            {
                f.etfCode = code; f.lookthroughCode = code; f.etfName = f.name;
            }
            else if (kind == "fund")
            {
                f.lookthroughCode = code;
            }
            AutoMeta(f, kind);
            data.funds.Add(f);
        }

        public static void AddOpening(PortfolioData data, string code, double amount, double profit, double yesterday, string date, string note)
        {
            if (FindFund(data, code) == null) return;
            OpeningPosition op = new OpeningPosition();
            op.code = code; op.amount = amount; op.holdingProfit = profit; op.yesterdayPnl = yesterday;
            op.date = string.IsNullOrEmpty(date) ? DateTime.Now.ToString("yyyy-MM-dd") : date;
            op.note = note ?? "";
            data.openings.Add(op);
        }

        public static TradeRecord AddTrade(PortfolioData data, string code, string type, double amount, double profit, string date, string note)
        {
            TradeRecord t = new TradeRecord();
            t.id = Guid.NewGuid().ToString("N");
            t.code = code; t.type = NormalizeTradeType(type); t.amount = amount; t.profit = profit;
            t.date = string.IsNullOrEmpty(date) ? DateTime.Now.ToString("yyyy-MM-dd") : date;
            t.note = note ?? "";
            long stamp = DateTime.Now.Ticks;
            if (data != null && data.trades != null)
            {
                foreach (TradeRecord old in data.trades)
                {
                    if (old != null && old.createdAt >= stamp) stamp = old.createdAt + 1;
                }
            }
            t.createdAt = stamp;
            data.trades.Add(t);
            return t;
        }

        public static TradeRecord FindTrade(PortfolioData data, string id)
        {
            if (data == null || string.IsNullOrEmpty(id)) return null;
            foreach (TradeRecord t in data.trades) if (t != null && t.id == id) return t;
            return null;
        }

        // 待确认的卖出/现金分红占用持仓额度（尚未计入持仓，但不能重复卖出）
        public static double PendingOutReserved(PortfolioData data, string code, string excludeId)
        {
            if (data == null || data.trades == null || string.IsNullOrEmpty(code)) return 0;
            double sum = 0;
            foreach (TradeRecord t in data.trades)
            {
                if (t == null || t.code != code) continue;
                if (excludeId != null && t.id == excludeId) continue;
                string st = string.IsNullOrEmpty(t.status) ? "confirmed" : t.status.Trim().ToLowerInvariant();
                if (st != "pending") continue;
                string ty = NormalizeTradeType(t.type);
                if (ty == "sell" || ty == "cashdividend") sum += Math.Max(0, t.amount);
            }
            return sum;
        }
    }

    class WatchItem
    {
        public string code { get; set; }
        public string name { get; set; }
        public string market { get; set; }
        public string kind { get; set; }
        public string typeLabel { get; set; }
        public WatchItem() { code = ""; name = ""; market = ""; kind = ""; typeLabel = ""; }
    }

    static class WatchStore
    {
        public static string WatchPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "watchlist.json"); }
        }

        public static List<WatchItem> Load()
        {
            try
            {
                if (File.Exists(WatchPath))
                {
                    List<WatchItem> list = Api.Deserialize<List<WatchItem>>(File.ReadAllText(WatchPath, Encoding.UTF8));
                    if (list != null)
                    {
                        List<WatchItem> clean = new List<WatchItem>();
                        foreach (WatchItem w in list) if (w != null && !string.IsNullOrEmpty(w.code)) clean.Add(w);
                        return clean;
                    }
                }
            }
            catch { }
            return new List<WatchItem>();
        }

        public static void Save(List<WatchItem> list)
        {
            try { File.WriteAllText(WatchPath, Api.Serialize(list ?? new List<WatchItem>()), new UTF8Encoding(false)); }
            catch { }
        }
    }

    // ======================= Search & quotes =======================

    class SearchItem
    {
        public string code { get; set; }
        public string name { get; set; }
        public string market { get; set; }   // sh / sz / jj
        public string kind { get; set; }     // stock / etf / index / fund
        public string typeLabel { get; set; }
        public SearchItem() { code = ""; name = ""; market = ""; kind = ""; typeLabel = ""; }
        public string FullCode { get { return market + code; } }
    }

    class QuoteDetail
    {
        public bool ok;
        public string error;
        public string code = "";
        public string name = "";
        public string market = "";
        public string kind = "";
        public string source = "";
        public double price = double.NaN;
        public double prevClose = double.NaN;
        public double open = double.NaN;
        public double high = double.NaN;
        public double low = double.NaN;
        public double pct = double.NaN;
        public double change = double.NaN;
        public double volume = double.NaN;   // 手
        public double amount = double.NaN;   // 元
        public string timeText = "";
        public string dateText = "";
        public string statusText = "";
        public bool isFund;
        public double nav = double.NaN;
        public string navDate = "";
    }

    static class MarketQuoteService
    {
        static double ParseDouble(string s)
        {
            double v;
            if (double.TryParse((s ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            return double.NaN;
        }

        static string DecodeUnicodeEscapes(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return Regex.Replace(s, @"\\u([0-9a-fA-F]{4})", delegate(Match m)
            {
                try { return ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString(); }
                catch { return m.Value; }
            });
        }

        public static string ExtractQuoted(string txt, string prefix)
        {
            if (string.IsNullOrEmpty(txt)) return "";
            int a = txt.IndexOf(prefix, StringComparison.Ordinal);
            if (a < 0) return "";
            int q1 = txt.IndexOf('"', a + prefix.Length);
            if (q1 < 0) return "";
            int q2 = txt.LastIndexOf('"');
            if (q2 <= q1) return "";
            return txt.Substring(q1 + 1, q2 - q1 - 1);
        }

        public static string NormalizeUsCode(string raw)
        {
            raw = (raw ?? "").Trim().ToLowerInvariant();
            if (raw.StartsWith(".")) raw = raw.Substring(1);
            int dot = raw.IndexOf('.');
            if (dot > 0) raw = raw.Substring(0, dot);
            string up = raw.ToUpperInvariant();
            if (up == "INX") return "SPX";
            return up;
        }

        public static string TencentSymbol(string market, string code)
        {
            market = (market ?? "").ToLowerInvariant();
            code = (code ?? "").Trim().ToUpperInvariant();
            if (market == "us")
            {
                if (code == "DJI") return "us.DJI";
                if (code == "SPX") return "usINX";
                return "us" + code;
            }
            return market + code;
        }

        static void AppendSmartbox(string txt, List<SearchItem> list, HashSet<string> seen, int maxTotal, bool usOnly, string keyword)
        {
            string body = ExtractQuoted(txt, "v_hint=");
            if (body.Length == 0 || body == "N") return;
            body = DecodeUnicodeEscapes(body);
            foreach (string raw in body.Split('^'))
            {
                if (list.Count >= maxTotal) break;
                string[] p = raw.Split('~');
                if (p.Length < 5) continue;
                string market = (p[0] ?? "").Trim().ToLowerInvariant();
                string rawCode = (p[1] ?? "").Trim();
                string name = (p[2] ?? "").Trim();
                string rawType = (p[4] ?? "").Trim().ToUpperInvariant();
                string code = rawCode, kind = null, label = "";
                if (market == "us")
                {
                    if (rawType == "ZS") { kind = "index"; label = "美股指数"; code = NormalizeUsCode(rawCode); }
                    else if (rawType == "GP")
                    {
                        string lowName = name.ToLowerInvariant();
                        bool leveraged = lowName.IndexOf("etf") >= 0 || lowName.IndexOf("期权收益") >= 0 || name.IndexOf("做多") >= 0 || name.IndexOf("做空") >= 0 || name.IndexOf("倍做") >= 0;
                        string kw = (keyword ?? "").ToLowerInvariant();
                        bool wants = kw.IndexOf("etf") >= 0 || kw.IndexOf("基金") >= 0 || kw.IndexOf("杠杆") >= 0 || kw.IndexOf("做多") >= 0 || kw.IndexOf("做空") >= 0 || kw.IndexOf("倍") >= 0 || kw.IndexOf("期权") >= 0;
                        if (leveraged && !wants) continue;
                        kind = "stock"; label = "美股"; code = NormalizeUsCode(rawCode);
                    }
                }
                else if (usOnly) continue;
                else if (market == "jj")
                {
                    kind = "fund";
                    label = rawType == "QDII" ? "QDII 基金" : "场外基金";
                }
                else if (market == "sh" || market == "sz" || market == "bj")
                {
                    if (rawType == "GP-A") { kind = "stock"; label = market == "bj" ? "北交所" : "A股"; }
                    else if (rawType == "ETF") { kind = "etf"; label = "ETF"; }
                    else if (rawType == "LOF") { kind = "etf"; label = "LOF"; }
                    else if (rawType == "ZS") { kind = "index"; label = "指数"; }
                }
                if (kind == null || code.Length == 0) continue;
                string key = market + "|" + code;
                if (seen.Contains(key)) continue;
                seen.Add(key);
                SearchItem it = new SearchItem();
                it.code = code; it.name = name; it.market = market; it.kind = kind; it.typeLabel = label;
                list.Add(it);
            }
        }

        public static List<SearchItem> Search(string keyword)
        {
            List<SearchItem> list = new List<SearchItem>();
            keyword = (keyword ?? "").Trim();
            if (keyword.Length == 0) return list;
            HashSet<string> seen = new HashSet<string>();
            // 美股优先查询：中文名如“苹果/英伟达/纳斯达克”先命中美股，再补充 A 股/基金结果
            try
            {
                string usUrl = "https://smartbox.gtimg.cn/s3/?q=" + Uri.EscapeDataString(keyword) + "&t=us";
                string usTxt = Api.GetText(usUrl, Encoding.UTF8, "https://gu.qq.com/");
                AppendSmartbox(usTxt, list, seen, 8, true, keyword);
            }
            catch { }
            try
            {
                string url = "https://smartbox.gtimg.cn/s3/?q=" + Uri.EscapeDataString(keyword) + "&t=all";
                string txt = Api.GetText(url, Encoding.UTF8, "https://gu.qq.com/");
                AppendSmartbox(txt, list, seen, 20, false, keyword);
            }
            catch { }
            if (list.Count > 0) return list;

            // Fallback: Eastmoney suggest (stocks / ETFs only)
            try
            {
                string url = "https://searchapi.eastmoney.com/api/suggest/get?input=" + Uri.EscapeDataString(keyword)
                    + "&type=14&token=D43BF722C8E33BDC906FB84D85E326E8";
                Dictionary<string, object> root = Api.GetJson(url);
                Dictionary<string, object> table = J.D(root == null ? null : root["QuotationCodeTable"]);
                IList arr = table == null ? null : J.L(table["Data"]);
                if (arr != null)
                {
                    foreach (object o in arr)
                    {
                        Dictionary<string, object> d = J.D(o);
                        if (d == null) continue;
                        string code = J.FS(d, "Code");
                        string name = J.FS(d, "Name");
                        string qid = J.FS(d, "QuoteID");
                        string stype = J.FS(d, "SecurityTypeName");
                        if (code.Length != 6 || qid.Length < 8) continue;
                        string market = qid.StartsWith("1.") ? "sh" : (qid.StartsWith("0.") ? "sz" : "");
                        if (market.Length == 0) continue;
                        string kind = "stock", label = "A股";
                        if (stype.IndexOf("ETF", StringComparison.OrdinalIgnoreCase) >= 0) { kind = "etf"; label = "ETF"; }
                        else if (stype.IndexOf("指数", StringComparison.Ordinal) >= 0) { kind = "index"; label = "指数"; }
                        string key = market + "|" + code;
                        if (seen.Contains(key)) continue;
                        seen.Add(key);
                        SearchItem it = new SearchItem();
                        it.code = code; it.name = name; it.market = market; it.kind = kind; it.typeLabel = label;
                        list.Add(it);
                    }
                }
            }
            catch { }
            return list;
        }

        public static QuoteDetail FetchQuote(string market, string code, string kind)
        {
            QuoteDetail q = new QuoteDetail();
            q.market = market ?? ""; q.code = code ?? ""; q.kind = kind ?? "";
            market = q.market.ToLowerInvariant();
            if (market == "jj")
            {
                return FetchFund(code);
            }
            if (market == "us")
            {
                try
                {
                    string sym = TencentSymbol("us", code);
                    string txt = Api.GetText("https://qt.gtimg.cn/q=" + sym, Encoding.GetEncoding("gbk"), "https://gu.qq.com/");
                    string body = ExtractQuoted(txt, "v_" + sym + "=");
                    if (body.Length > 0)
                    {
                        string[] f = body.Split('~');
                        if (f.Length > 37)
                        {
                            q.ok = true; q.source = "腾讯美股";
                            q.name = f[1].Trim(); q.code = code.ToUpperInvariant(); q.market = "us";
                            q.price = ParseDouble(f[3]); q.prevClose = ParseDouble(f[4]); q.open = ParseDouble(f[5]);
                            q.volume = ParseDouble(f[6]);
                            string rawTime = f[30].Trim();
                            DateTime dt;
                            if (DateTime.TryParseExact(rawTime, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                            {
                                q.dateText = dt.ToString("yyyy-MM-dd");
                                q.timeText = dt.ToString("yyyy-MM-dd HH:mm:ss");
                                q.statusText = "美东时间";
                            }
                            else
                            {
                                q.timeText = rawTime; q.statusText = "美东行情";
                            }
                            q.change = ParseDouble(f[31]); q.pct = ParseDouble(f[32]);
                            q.high = ParseDouble(f[33]); q.low = ParseDouble(f[34]);
                            q.amount = ParseDouble(f[37]);
                            if (q.price <= 0 && !double.IsNaN(q.prevClose)) q.price = q.prevClose;
                            return q;
                        }
                    }
                }
                catch { }
                q.ok = false; q.error = "未获取到美股行情";
                return q;
            }
            try
            {
                string url = "https://qt.gtimg.cn/q=" + market + code;
                string txt = Api.GetText(url, Encoding.GetEncoding("gbk"), "https://gu.qq.com/");
                string body = ExtractQuoted(txt, "v_" + market + code + "=");
                if (body.Length > 0)
                {
                    string[] f = body.Split('~');
                    if (f.Length > 37)
                    {
                        q.ok = true; q.source = "腾讯行情";
                        q.name = f[1].Trim(); q.code = f[2].Trim(); q.market = market;
                        q.price = ParseDouble(f[3]); q.prevClose = ParseDouble(f[4]); q.open = ParseDouble(f[5]);
                        q.volume = ParseDouble(f[6]);
                        string rawTime = f[30].Trim();
                        DateTime dt;
                        if (DateTime.TryParseExact(rawTime, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                        {
                            q.dateText = dt.ToString("yyyy-MM-dd");
                            q.timeText = dt.ToString("yyyy-MM-dd HH:mm:ss");
                            q.statusText = dt.Date < DateTime.Today ? "截至收盘" : "行情时间";
                        }
                        else
                        {
                            q.timeText = rawTime; q.statusText = "行情时间";
                        }
                        q.change = ParseDouble(f[31]); q.pct = ParseDouble(f[32]);
                        q.high = ParseDouble(f[33]); q.low = ParseDouble(f[34]);
                        double amountWan = ParseDouble(f[37]);
                        if (!double.IsNaN(amountWan)) q.amount = amountWan * 10000.0;
                        if (q.price <= 0 && !double.IsNaN(q.prevClose)) q.price = q.prevClose;
                        return q;
                    }
                }
            }
            catch { }
            return FetchQuoteSina(q);
        }

        static QuoteDetail FetchQuoteSina(QuoteDetail q)
        {
            try
            {
                string symbol = q.market + q.code;
                string txt = Api.GetText("https://hq.sinajs.cn/list=" + symbol, Encoding.GetEncoding("gbk"), "https://finance.sina.com.cn/");
                string body = ExtractQuoted(txt, "hq_str_" + symbol + "=");
                if (body.Length == 0) { q.ok = false; q.error = "未获取到行情"; return q; }
                string[] p = body.Split(',');
                if (p.Length < 32) { q.ok = false; q.error = "行情字段不足"; return q; }
                q.ok = true; q.source = "新浪行情";
                q.name = p[0].Trim();
                q.open = ParseDouble(p[1]); q.prevClose = ParseDouble(p[2]); q.price = ParseDouble(p[3]);
                q.high = ParseDouble(p[4]); q.low = ParseDouble(p[5]);
                double vol = ParseDouble(p[8]); q.volume = double.IsNaN(vol) ? double.NaN : vol / 100.0;
                q.amount = ParseDouble(p[9]);
                q.dateText = p[30].Trim(); q.timeText = p[30].Trim() + " " + p[31].Trim();
                q.statusText = q.dateText != DateTime.Today.ToString("yyyy-MM-dd") ? "截至收盘" : "行情时间";
                if (!double.IsNaN(q.price) && !double.IsNaN(q.prevClose) && q.prevClose > 0)
                {
                    q.change = q.price - q.prevClose;
                    q.pct = (q.price / q.prevClose - 1) * 100.0;
                }
                return q;
            }
            catch (Exception ex)
            {
                q.ok = false; q.error = ex.Message;
                return q;
            }
        }

        static QuoteDetail FetchFund(string code)
        {
            QuoteDetail q = new QuoteDetail();
            q.market = "jj"; q.code = code; q.kind = "fund"; q.isFund = true;
            try
            {
                string txt = Api.GetText("https://qt.gtimg.cn/q=jj" + code, Encoding.GetEncoding("gbk"), "https://gu.qq.com/");
                string body = ExtractQuoted(txt, "v_jj" + code + "=");
                if (body.Length == 0) { q.ok = false; q.error = "未获取到基金净值"; return q; }
                string[] f = body.Split('~');
                if (f.Length < 9) { q.ok = false; q.error = "基金字段不足"; return q; }
                q.ok = true; q.source = "腾讯基金";
                q.name = f[1].Trim(); q.nav = ParseDouble(f[5]);
                q.pct = ParseDouble(f[7]); q.navDate = f[8].Trim();
                q.price = q.nav; q.dateText = q.navDate;
                q.timeText = q.navDate;
                q.statusText = "最新净值";
                if (!double.IsNaN(q.pct) && !double.IsNaN(q.nav))
                {
                    q.prevClose = q.nav / (1 + q.pct / 100.0);
                    q.change = q.nav - q.prevClose;
                }
                return q;
            }
            catch (Exception ex)
            {
                q.ok = false; q.error = ex.Message;
                return q;
            }
        }
    }

    // ======================= History & review =======================

    class HistoryPoint
    {
        public string date = "";
        public string phase = "";
        public int score = -1;
        public string band = "";
        public double shPct = double.NaN;
        public double estAmount = double.NaN;
        public double up = double.NaN, down = double.NaN;
        public double fundsTotal = double.NaN;
        public double fundsTodayPnl = double.NaN;
        public double fundsProfit = double.NaN;
        public int complete = 5;
        public string source = "";
    }

    static class SnapshotJson
    {
        static double StrongD(Dictionary<string, object> d, string key)
        {
            double v = J.F(d, key);
            return v;
        }

        static int IntOr(Dictionary<string, object> d, string key, int def)
        {
            double v = J.F(d, key);
            if (double.IsNaN(v) || double.IsInfinity(v)) return def;
            return (int)Math.Round(v);
        }

        public static QuoteSnapshot ParseFile(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                string txt = File.ReadAllText(path, Encoding.UTF8);
                Dictionary<string, object> root = Api.ParseJson(txt);
                if (root == null) return null;
                QuoteSnapshot s = new QuoteSnapshot();
                s.time = J.FS(root, "time");
                s.tradeDate = J.FS(root, "tradeDate");
                s.phase = J.FS(root, "phase");
                double td = J.F(root, "tradingDay");
                s.tradingDay = td > 0.5;
                object tdRaw;
                if (root.TryGetValue("tradingDay", out tdRaw))
                {
                    if (tdRaw is bool) s.tradingDay = (bool)tdRaw;
                    else if (tdRaw != null) { string tds = Convert.ToString(tdRaw, CultureInfo.InvariantCulture).Trim().ToLowerInvariant(); s.tradingDay = (tds == "true" || tds == "1"); }
                }
                s.up = StrongD(root, "up"); s.down = StrongD(root, "down");
                s.zt = StrongD(root, "zt"); s.dt = StrongD(root, "dt");
                s.amount = StrongD(root, "amount"); s.estAmount = StrongD(root, "estAmount");
                s.avg5Amount = StrongD(root, "avg5Amount"); s.mainFlow = StrongD(root, "mainFlow");
                s.shPrice = StrongD(root, "shPrice"); s.shPct = StrongD(root, "shPct");
                s.hs300Price = StrongD(root, "hs300Price"); s.hs300Pct = StrongD(root, "hs300Pct");
                s.prevLow = StrongD(root, "prevLow"); s.ma20 = StrongD(root, "ma20"); s.hsMa20 = StrongD(root, "hsMa20");
                s.ndxPct = StrongD(root, "ndxPct");
                s.pctGrid = StrongD(root, "pctGrid"); s.pctMetal = StrongD(root, "pctMetal");
                s.pctGold = StrongD(root, "pctGold"); s.pctNdx = StrongD(root, "pctNdx");
                s.scTrend = IntOr(root, "scTrend", 0); s.scVol = IntOr(root, "scVol", 0);
                s.scBreadth = IntOr(root, "scBreadth", 0); s.scMood = IntOr(root, "scMood", 0);
                s.scLines = IntOr(root, "scLines", 0); s.scNews = IntOr(root, "scNews", 0);
                s.scTotal = IntOr(root, "scTotal", -1);
                s.band = J.FS(root, "band");
                s.targetAmount = StrongD(root, "targetAmount"); if (double.IsNaN(s.targetAmount)) s.targetAmount = 13000;
                s.warnings = J.FS(root, "warnings");
                s.thsStatus = J.FS(root, "thsStatus"); if (s.thsStatus.Length == 0) s.thsStatus = "未配置";
                s.thsDetail = J.FS(root, "thsDetail");
                s.dataComplete = IntOr(root, "dataComplete", 5);
                s.dataMissing = J.FS(root, "dataMissing");
                s.sourceSummary = J.FS(root, "sourceSummary");
                s.boardSource = J.FS(root, "boardSource");
                s.fundsTotal = StrongD(root, "fundsTotal"); s.fundsTodayPnl = StrongD(root, "fundsTodayPnl");
                s.fundsProfit = StrongD(root, "fundsProfit"); s.fundsYesterdayPnl = StrongD(root, "fundsYesterdayPnl");
                s.holdingsBaseDate = J.FS(root, "holdingsBaseDate");
                s.schemaVersion = J.FS(root, "schemaVersion");
                s.fetchedAt = J.FS(root, "fetchedAt");
                s.snapshotSource = J.FS(root, "snapshotSource");
                try
                {
                    object qRaw;
                    if (root.TryGetValue("quality", out qRaw) && qRaw != null)
                        s.quality = Api.Deserialize<QpQualityReport>(Api.Serialize(qRaw));
                    object dsRaw;
                    if (root.TryGetValue("dataSources", out dsRaw) && dsRaw != null)
                    {
                        List<QpSourceTrace> dss = Api.Deserialize<List<QpSourceTrace>>(Api.Serialize(dsRaw));
                        if (dss != null) s.dataSources = dss;
                    }
                }
                catch { }

                IList idx = J.L(root.ContainsKey("indices") ? root["indices"] : null);
                if (idx != null)
                {
                    foreach (object o in idx)
                    {
                        Dictionary<string, object> d = J.D(o);
                        if (d == null) continue;
                        IndexRow r = new IndexRow();
                        r.code = J.FS(d, "code"); r.name = J.FS(d, "name");
                        r.price = J.F(d, "price"); r.pct = J.F(d, "pct"); r.amount = J.F(d, "amount");
                        r.up = J.F(d, "up"); r.down = J.F(d, "down");
                        s.indices.Add(r);
                    }
                }
                s.indTop = ParseBoards(root, "indTop"); s.indBot = ParseBoards(root, "indBot");
                s.conTop = ParseBoards(root, "conTop"); s.conBot = ParseBoards(root, "conBot");

                IList funds = J.L(root.ContainsKey("funds") ? root["funds"] : null);
                if (funds != null)
                {
                    foreach (object o in funds)
                    {
                        Dictionary<string, object> d = J.D(o);
                        if (d == null) continue;
                        FundRow f = new FundRow();
                        f.code = J.FS(d, "code"); f.name = J.FS(d, "name"); f.basis = J.FS(d, "basis");
                        f.pct = J.F(d, "pct"); f.nav = J.F(d, "nav"); f.navPct = J.F(d, "navPct");
                        f.navDate = J.FS(d, "navDate");
                        f.amount = J.F(d, "amount"); f.holdingProfit = J.F(d, "holdingProfit");
                        f.yesterdayPnl = J.F(d, "yesterdayPnl"); f.group = J.FS(d, "group");
                        f.etfCode = J.FS(d, "etfCode"); f.lookthroughCode = J.FS(d, "lookthroughCode");
                        f.etfName = J.FS(d, "etfName"); f.indexName = J.FS(d, "indexName");
                        f.pierceWeight = J.F(d, "pierceWeight"); f.quoteKind = J.FS(d, "quoteKind");
                        s.funds.Add(f);
                    }
                }
                return s;
            }
            catch { return null; }
        }

        static List<BoardRow> ParseBoards(Dictionary<string, object> root, string key)
        {
            List<BoardRow> list = new List<BoardRow>();
            IList arr = J.L(root.ContainsKey(key) ? root[key] : null);
            if (arr != null)
            {
                foreach (object o in arr)
                {
                    Dictionary<string, object> d = J.D(o);
                    if (d == null) continue;
                    BoardRow b = new BoardRow();
                    b.name = J.FS(d, "name"); b.pct = J.F(d, "pct");
                    list.Add(b);
                }
            }
            return list;
        }
    }

    static class HistoryStore
    {
        static string DataRoot { get { return Store.DataRoot; } }

        public static List<string> ListDates()
        {
            List<string> dates = new List<string>();
            try
            {
                if (!Directory.Exists(DataRoot)) return dates;
                foreach (string dir in Directory.GetDirectories(DataRoot))
                {
                    string name = Path.GetFileName(dir);
                    if (!Regex.IsMatch(name, @"^\d{4}-\d{2}-\d{2}$")) continue;
                    if (File.Exists(Path.Combine(dir, "latest.json"))) dates.Add(name);
                }
                dates.Sort(delegate(string a, string b) { return string.CompareOrdinal(b, a); });
            }
            catch { }
            return dates;
        }

        public static QuoteSnapshot LoadDate(string date)
        {
            if (string.IsNullOrEmpty(date)) return null;
            return SnapshotJson.ParseFile(Path.Combine(Path.Combine(DataRoot, date), "latest.json"));
        }

        public static QuoteSnapshot LoadLatest()
        {
            try
            {
                if (!Directory.Exists(DataRoot)) return null;
                string best = null; DateTime bestAt = DateTime.MinValue;
                foreach (string dir in Directory.GetDirectories(DataRoot))
                {
                    string name = Path.GetFileName(dir);
                    if (!Regex.IsMatch(name, @"^\d{4}-\d{2}-\d{2}$")) continue;
                    string f = Path.Combine(dir, "latest.json");
                    if (!File.Exists(f)) continue;
                    DateTime t = File.GetLastWriteTime(f);
                    if (best == null || t > bestAt) { best = f; bestAt = t; }
                }
                return best == null ? null : SnapshotJson.ParseFile(best);
            }
            catch { return null; }
        }

        public static List<HistoryPoint> LoadPoints()
        {
            List<HistoryPoint> list = new List<HistoryPoint>();
            foreach (string date in ListDates())
            {
                QuoteSnapshot s = LoadDate(date);
                if (s == null) continue;
                HistoryPoint p = new HistoryPoint();
                p.date = date; p.phase = s.phase; p.score = s.scTotal; p.band = s.band;
                p.shPct = s.shPct; p.estAmount = s.estAmount;
                p.up = s.up; p.down = s.down;
                p.fundsTotal = s.fundsTotal; p.fundsTodayPnl = s.fundsTodayPnl; p.fundsProfit = s.fundsProfit;
                p.complete = s.dataComplete; p.source = s.sourceSummary;
                list.Add(p);
            }
            list.Sort(delegate(HistoryPoint a, HistoryPoint b) { return string.CompareOrdinal(a.date, b.date); });
            return list;
        }

        public static List<double> LoadRecentShSeries(int max)
        {
            List<double> vals = new List<double>();
            try
            {
                List<string> dates = ListDates();
                dates.Sort(delegate(string a, string b) { return string.CompareOrdinal(a, b); });
                double last = double.NaN;
                foreach (string d in dates)
                {
                    string csv = Path.Combine(Path.Combine(DataRoot, d), "snapshots.csv");
                    if (!File.Exists(csv)) continue;
                    string[] lines = File.ReadAllLines(csv, Encoding.UTF8);
                    for (int i = 1; i < lines.Length; i++)
                    {
                        string[] p = lines[i].Split(',');
                        if (p.Length < 3) continue;
                        double v;
                        if (!double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v) || v <= 0) continue;
                        if (!double.IsNaN(last) && Math.Abs(v - last) < 0.01) continue;
                        vals.Add(v); last = v;
                    }
                }
                if (vals.Count > max) vals.RemoveRange(0, vals.Count - max);
            }
            catch { }
            return vals;
        }

        public static List<string> LoadSourceLog(string date)
        {
            List<string> lines = new List<string>();
            try
            {
                string path = Path.Combine(Path.Combine(DataRoot, date), "sources.log");
                if (File.Exists(path))
                {
                    string[] all = File.ReadAllLines(path, Encoding.UTF8);
                    for (int i = Math.Max(0, all.Length - 8); i < all.Length; i++) if (all[i].Trim().Length > 0) lines.Add(all[i]);
                }
            }
            catch { }
            return lines;
        }
    }
}
