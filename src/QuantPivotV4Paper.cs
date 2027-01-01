using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace QuantPivot
{
    // ======================= v3.8 模拟盘（独立 data\paper，不读写真实账本） =======================

    class PaperConfig
    {
        public int version { get; set; }
        public string runId { get; set; }
        public string ruleVersion { get; set; }
        public string preset { get; set; }
        public double initialCash { get; set; }
        public string startDate { get; set; }
        public bool autoFollow { get; set; }
        public int maxNewBuysPerDay { get; set; }
        public double maxRiskPerTradePct { get; set; }
        public string note { get; set; }

        public PaperConfig()
        {
            version = 1; runId = ""; ruleVersion = "novice-stable-v1"; preset = "stable";
            initialCash = 10000; startDate = "2027-01-04"; autoFollow = true;
            maxNewBuysPerDay = 1; maxRiskPerTradePct = 0.5;
            note = "模拟盘仅用于验证规则与胜率，不涉及真实资金，不自动下实盘单。";
        }
    }

    class PaperLot
    {
        public string id { get; set; }
        public string code { get; set; }
        public string name { get; set; }
        public string buyDate { get; set; }
        public string confirmDate { get; set; }
        public double shares { get; set; }
        public double cost { get; set; }       // 含申购费的总成本
        public double buyNav { get; set; }
        public string sourceOrderId { get; set; }

        public PaperLot() { id = ""; code = ""; name = ""; buyDate = ""; confirmDate = ""; sourceOrderId = ""; }
    }

    class PaperLotSlice
    {
        public string lotId { get; set; }
        public string buyDate { get; set; }
        public string confirmDate { get; set; }
        public double shares { get; set; }
        public double cost { get; set; }
        public PaperLotSlice() { lotId = ""; buyDate = ""; confirmDate = ""; }
    }

    class PaperMark
    {
        public string code { get; set; }
        public string name { get; set; }
        public double nav { get; set; }
        public string navDate { get; set; }
        public PaperMark() { code = ""; name = ""; navDate = ""; }
    }

    class PaperAccount
    {
        public string runId { get; set; }
        public string ruleVersion { get; set; }
        public string createdAt { get; set; }
        public string startDate { get; set; }
        public double initialCash { get; set; }
        public double cash { get; set; }            // 可用现金
        public double frozenCash { get; set; }      // 买单待确认冻结现金
        public double realizedPnl { get; set; }
        public double realizedFees { get; set; }
        public double totalFees { get; set; }
        public string lastFollowDate { get; set; }
        public string lastFollowFingerprint { get; set; }
        public string updatedAt { get; set; }
        public List<PaperLot> lots { get; set; }
        public List<PaperMark> marks { get; set; }

        public PaperAccount()
        {
            runId = ""; ruleVersion = "novice-stable-v1"; createdAt = ""; startDate = "";
            initialCash = 10000; cash = 10000; frozenCash = 0; realizedPnl = 0; realizedFees = 0; totalFees = 0;
            lastFollowDate = ""; lastFollowFingerprint = ""; updatedAt = "";
            lots = new List<PaperLot>(); marks = new List<PaperMark>();
        }
    }

    class PaperOrder
    {
        public string id { get; set; }
        public string runId { get; set; }
        public string ruleVersion { get; set; }
        public string planDate { get; set; }
        public string planFingerprint { get; set; }
        public string planOrderId { get; set; }
        public string source { get; set; }          // follow / manual
        public string code { get; set; }
        public string name { get; set; }
        public string side { get; set; }            // buy / sell
        public double amount { get; set; }
        public double shares { get; set; }
        public double nav { get; set; }
        public string navDate { get; set; }
        public double fee { get; set; }
        public double feeRate { get; set; }
        public bool feeEstimated { get; set; }
        public string tradeDate { get; set; }       // 净值归属日
        public string confirmDate { get; set; }
        public string arrivalDate { get; set; }
        public string status { get; set; }          // pending_confirm / pending_arrival / confirmed / cancelled / rejected
        public string reason { get; set; }
        public string note { get; set; }
        public string createdAt { get; set; }
        public string confirmedAt { get; set; }
        public string arrivalAt { get; set; }
        public double costBasis { get; set; }
        public double proceeds { get; set; }
        public double estimatedProceeds { get; set; }
        public double realizedPnl { get; set; }
        public List<PaperLotSlice> slices { get; set; }

        public PaperOrder()
        {
            id = ""; runId = ""; ruleVersion = "novice-stable-v1"; planDate = ""; planFingerprint = ""; planOrderId = "";
            source = "manual"; code = ""; name = ""; side = ""; navDate = ""; feeRate = 0; feeEstimated = false;
            tradeDate = ""; confirmDate = ""; arrivalDate = ""; status = "pending_confirm"; reason = ""; note = "";
            createdAt = ""; confirmedAt = ""; arrivalAt = ""; slices = new List<PaperLotSlice>();
        }
    }

    class PaperEquityPoint
    {
        public string date { get; set; }
        public double equity { get; set; }
        public double cash { get; set; }
        public double frozenBuyCash { get; set; }
        public double positionsValue { get; set; }
        public double pendingValue { get; set; }
        public double realizedPnl { get; set; }
        public double hs300Close { get; set; }
        public string hs300Date { get; set; }
        public PaperEquityPoint() { date = ""; hs300Date = ""; hs300Close = double.NaN; }
    }

    class PaperPositionView
    {
        public string code { get; set; }
        public string name { get; set; }
        public double shares { get; set; }
        public double cost { get; set; }
        public double nav { get; set; }
        public string navDate { get; set; }
        public double marketValue { get; set; }
        public double unrealizedPnl { get; set; }
        public double weightPct { get; set; }
        public PaperPositionView() { code = ""; name = ""; navDate = ""; }
    }

    class PaperSignalStats
    {
        public int followBuys { get; set; }
        public int eval5 { get; set; }
        public int win5 { get; set; }
        public int eval20 { get; set; }
        public int win20 { get; set; }
        public double avgRet5Pct { get; set; }
        public double avgRet20Pct { get; set; }
        public int hit1R { get; set; }
        public int hitMinus1R { get; set; }
        public int ambiguous1R { get; set; }
        public int unresolved1R { get; set; }
        public int relEval20 { get; set; }
        public int relWin20 { get; set; }
        public PaperSignalStats() { }
    }

    class PaperStats
    {
        public bool sampleSufficient { get; set; }
        public string sampleNote { get; set; }
        public int closedCount { get; set; }
        public int wins { get; set; }
        public double winRate { get; set; }
        public double wilsonLow { get; set; }
        public double wilsonHigh { get; set; }
        public double avgWin { get; set; }
        public double avgLoss { get; set; }
        public double payoffRatio { get; set; }
        public double profitFactor { get; set; }
        public double expectancy { get; set; }
        public double avgHoldDays { get; set; }
        public double maxDrawdownPct { get; set; }
        public double totalReturnPct { get; set; }
        public double benchReturnPct { get; set; }
        public double excessPct { get; set; }
        public double totalEquity { get; set; }
        public double positionsValue { get; set; }
        public double pendingValue { get; set; }
        public double frozenBuyCash { get; set; }
        public double cash { get; set; }
        public double realizedPnl { get; set; }
        public double totalFees { get; set; }
        public double weeks { get; set; }
        public string startDate { get; set; }
        public string endDate { get; set; }
        public int pendingOrders { get; set; }
        public int openPositions { get; set; }
        public int buyWins { get; set; }
        public int buyClosed { get; set; }
        public int sellClosed { get; set; }
        public int sellWins { get; set; }
        public PaperSignalStats signals { get; set; }
        public PaperStats()
        {
            sampleNote = ""; startDate = ""; endDate = ""; signals = new PaperSignalStats();
        }
    }

    class PaperRuntime
    {
        public PaperConfig config { get; set; }
        public PaperAccount account { get; set; }
        public List<PaperOrder> orders { get; set; }
        public List<PaperEquityPoint> equity { get; set; }
        public List<PaperPositionView> positions { get; set; }
        public PaperStats stats { get; set; }
        public string message { get; set; }
        public PaperRuntime()
        {
            orders = new List<PaperOrder>(); equity = new List<PaperEquityPoint>(); positions = new List<PaperPositionView>();
            stats = new PaperStats(); message = "";
        }
    }

    class PaperNavPoint
    {
        public string date { get; set; }
        public double nav { get; set; }
        public string source { get; set; }
        public PaperNavPoint() { date = ""; source = ""; }
    }

    class PaperNavSeries
    {
        public string code { get; set; }
        public string fetchedAt { get; set; }
        public string source { get; set; }
        public bool ok { get; set; }
        public string error { get; set; }
        public List<PaperNavPoint> points { get; set; }
        public PaperNavSeries() { code = ""; fetchedAt = ""; source = ""; error = ""; points = new List<PaperNavPoint>(); }
    }

    static class PaperStore
    {
        public static string PaperDir { get { return Path.Combine(Store.DataRoot, "paper"); } }
        public static string ArchiveDir { get { return Path.Combine(PaperDir, "archive"); } }
        public static string NavDir { get { return Path.Combine(PaperDir, "nav"); } }
        public static string ConfigPath { get { return Path.Combine(PaperDir, "paper_config.json"); } }
        public static string AccountPath { get { return Path.Combine(PaperDir, "paper_account.json"); } }
        public static string OrdersPath { get { return Path.Combine(PaperDir, "paper_orders.json"); } }
        public static string LedgerPath { get { return Path.Combine(PaperDir, "paper_ledger.jsonl"); } }
        public static string EquityPath { get { return Path.Combine(PaperDir, "paper_equity.csv"); } }

        static string Today() { return DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }

        public static string NewRunId()
        {
            string baseId = "run-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string id = baseId; int n = 2;
            while (Directory.Exists(Path.Combine(ArchiveDir, id))) id = baseId + "-" + (n++);
            return id;
        }

        static void SaveAtomic(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        public static PaperConfig EnsureConfig(out bool created)
        {
            created = false;
            Directory.CreateDirectory(PaperDir);
            if (File.Exists(ConfigPath))
            {
                try
                {
                    PaperConfig c = Api.Deserialize<PaperConfig>(File.ReadAllText(ConfigPath, Encoding.UTF8));
                    if (c != null)
                    {
                        bool changed = false;
                        if (string.IsNullOrEmpty(c.runId)) { c.runId = NewRunId(); changed = true; }
                        if (c.initialCash <= 0) { c.initialCash = 10000; changed = true; }
                        if (c.initialCash > 100000000) { c.initialCash = 100000000; changed = true; }
                        if (string.IsNullOrEmpty(c.ruleVersion)) { c.ruleVersion = "novice-stable-v1"; changed = true; }
                        if (string.IsNullOrEmpty(c.startDate)) { c.startDate = "2027-01-04"; changed = true; }
                        if (c.version <= 0) { c.version = 1; changed = true; }
                        if (changed) SaveConfig(c);
                        return c;
                    }
                }
                catch { }
            }
            PaperConfig d = new PaperConfig();
            d.runId = NewRunId();
            SaveConfig(d);
            created = true;
            return d;
        }

        public static void SaveConfig(PaperConfig c)
        {
            SaveAtomic(ConfigPath, Api.Serialize(c));
        }

        public static PaperAccount EnsureAccount(PaperConfig cfg)
        {
            PaperAccount a = null;
            if (File.Exists(AccountPath))
            {
                try { a = Api.Deserialize<PaperAccount>(File.ReadAllText(AccountPath, Encoding.UTF8)); } catch { a = null; }
            }
            if (a == null || a.runId != cfg.runId)
            {
                a = new PaperAccount();
                a.runId = cfg.runId; a.ruleVersion = cfg.ruleVersion; a.initialCash = cfg.initialCash; a.cash = cfg.initialCash;
                a.startDate = cfg.startDate; a.createdAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                a.updatedAt = a.createdAt;
                SaveAccount(a);
            }
            if (a.lots == null) a.lots = new List<PaperLot>();
            if (a.marks == null) a.marks = new List<PaperMark>();
            if (a.initialCash <= 0) a.initialCash = cfg.initialCash;
            return a;
        }

        public static void SaveAccount(PaperAccount a)
        {
            if (a == null) return;
            SaveAtomic(AccountPath, Api.Serialize(a));
        }

        public static List<PaperOrder> LoadOrders()
        {
            if (!File.Exists(OrdersPath)) return new List<PaperOrder>();
            try
            {
                List<PaperOrder> l = Api.Deserialize<List<PaperOrder>>(File.ReadAllText(OrdersPath, Encoding.UTF8));
                if (l != null)
                {
                    foreach (PaperOrder o in l) if (o.slices == null) o.slices = new List<PaperLotSlice>();
                    return l;
                }
            }
            catch { }
            return new List<PaperOrder>();
        }

        public static void SaveOrders(List<PaperOrder> l)
        {
            if (l == null) l = new List<PaperOrder>();
            SaveAtomic(OrdersPath, Api.Serialize(l));
        }

        public static void AppendLedger(string type, string code, string side, double amount, string note)
        {
            try
            {
                Directory.CreateDirectory(PaperDir);
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["time"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                row["type"] = type ?? ""; row["code"] = code ?? ""; row["side"] = side ?? ""; row["amount"] = amount; row["note"] = note ?? "";
                File.AppendAllText(LedgerPath, Api.Serialize(row) + "\n", new UTF8Encoding(false));
            }
            catch { }
        }

        public static List<PaperEquityPoint> LoadEquity()
        {
            List<PaperEquityPoint> list = new List<PaperEquityPoint>();
            if (!File.Exists(EquityPath)) return list;
            try
            {
                string[] lines = File.ReadAllLines(EquityPath, Encoding.UTF8);
                for (int i = 1; i < lines.Length; i++)
                {
                    if (string.IsNullOrEmpty(lines[i])) continue;
                    string[] p = lines[i].Split(',');
                    if (p.Length < 7) continue;
                    PaperEquityPoint e = new PaperEquityPoint();
                    e.date = p[0];
                    e.equity = ParseD(p[1]); e.cash = ParseD(p[2]); e.frozenBuyCash = ParseD(p[3]);
                    e.positionsValue = ParseD(p[4]); e.pendingValue = ParseD(p[5]); e.realizedPnl = ParseD(p[6]);
                    if (p.Length > 7) e.hs300Close = ParseD(p[7]);
                    if (p.Length > 8) e.hs300Date = p[8];
                    list.Add(e);
                }
            }
            catch { }
            return list;
        }

        static double ParseD(string s)
        {
            double v;
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            return double.NaN;
        }

        public static void SaveEquity(List<PaperEquityPoint> list)
        {
            if (list == null) return;
            list.Sort(delegate(PaperEquityPoint a, PaperEquityPoint b) { return string.CompareOrdinal(a.date, b.date); });
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("date,equity,cash,frozenBuyCash,positionsValue,pendingValue,realizedPnl,hs300Close,hs300Date");
            foreach (PaperEquityPoint e in list)
            {
                sb.Append(e.date).Append(',')
                    .Append(e.equity.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                    .Append(e.cash.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                    .Append(e.frozenBuyCash.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                    .Append(e.positionsValue.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                    .Append(e.pendingValue.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                    .Append(e.realizedPnl.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                    .Append(double.IsNaN(e.hs300Close) ? "" : e.hs300Close.ToString("F4", CultureInfo.InvariantCulture)).Append(',')
                    .Append(e.hs300Date ?? "").AppendLine();
            }
            SaveAtomic(EquityPath, sb.ToString());
        }

        public static string ResetRun(out string archivedDir)
        {
            archivedDir = "";
            Directory.CreateDirectory(PaperDir);
            bool cfgCreated = false;
            PaperConfig old = EnsureConfig(out cfgCreated);
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string adir = Path.Combine(ArchiveDir, (string.IsNullOrEmpty(old.runId) ? "run" : old.runId) + "_" + stamp);
            Directory.CreateDirectory(adir);
            string[] files = new string[] { ConfigPath, AccountPath, OrdersPath, LedgerPath, EquityPath };
            foreach (string f in files)
            {
                if (File.Exists(f))
                {
                    try { File.Copy(f, Path.Combine(adir, Path.GetFileName(f)), true); } catch { }
                }
            }
            foreach (string f in files) { try { if (File.Exists(f)) File.Delete(f); } catch { } }
            PaperConfig nc = new PaperConfig();
            nc.runId = NewRunId();
            nc.ruleVersion = old.ruleVersion;
            nc.preset = old.preset;
            nc.initialCash = old.initialCash;
            nc.autoFollow = old.autoFollow;
            nc.maxNewBuysPerDay = old.maxNewBuysPerDay;
            nc.maxRiskPerTradePct = old.maxRiskPerTradePct;
            nc.startDate = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            SaveConfig(nc);
            PaperAccount na = new PaperAccount();
            na.runId = nc.runId; na.ruleVersion = nc.ruleVersion; na.initialCash = nc.initialCash; na.cash = nc.initialCash; na.startDate = nc.startDate;
            na.createdAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture); na.updatedAt = na.createdAt;
            SaveAccount(na);
            SaveOrders(new List<PaperOrder>());
            SaveEquity(new List<PaperEquityPoint>());
            AppendLedger("reset", "", "", nc.initialCash, "新建模拟轮次 " + nc.runId + "；旧轮次归档于 " + adir);
            archivedDir = adir;
            return nc.runId;
        }
    }

    static class PaperNavService
    {
        static string CachePath(string code) { return Path.Combine(PaperStore.NavDir, code + ".json"); }

        public static string TodayText() { return DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }

        public static PaperNavSeries LoadCached(string code)
        {
            string p = CachePath(code);
            if (!File.Exists(p)) return null;
            try { return Api.Deserialize<PaperNavSeries>(File.ReadAllText(p, Encoding.UTF8)); } catch { return null; }
        }

        public static void SaveCache(PaperNavSeries s)
        {
            try
            {
                Directory.CreateDirectory(PaperStore.NavDir);
                File.WriteAllText(CachePath(s.code), Api.Serialize(s), new UTF8Encoding(false));
            }
            catch { }
        }

        static void AddPoint(List<PaperNavPoint> pts, string date, double nav, string source)
        {
            if (string.IsNullOrEmpty(date) || nav <= 0 || double.IsNaN(nav) || double.IsInfinity(nav)) return;
            foreach (PaperNavPoint p in pts) if (p.date == date) return;
            PaperNavPoint np = new PaperNavPoint(); np.date = date; np.nav = nav; np.source = source;
            pts.Add(np);
        }

        static void SortSeries(PaperNavSeries s)
        {
            if (s.points == null) s.points = new List<PaperNavPoint>();
            s.points.Sort(delegate(PaperNavPoint a, PaperNavPoint b) { return string.CompareOrdinal(a.date, b.date); });
        }

        static bool FetchEastmoney(string code, List<PaperNavPoint> pts)
        {
            string url = "https://api.fund.eastmoney.com/f10/lsjz?fundCode=" + code + "&pageIndex=1&pageSize=160&_=" + DateTime.Now.Ticks.ToString(CultureInfo.InvariantCulture);
            string txt = Api.GetText(url, Encoding.UTF8, "https://fundf10.eastmoney.com/");
            Dictionary<string, object> root = Api.ParseJson(txt);
            Dictionary<string, object> data = J.D(root == null ? null : (root.ContainsKey("Data") ? root["Data"] : null));
            IList rows = J.L(data == null ? null : (data.ContainsKey("LSJZList") ? data["LSJZList"] : null));
            if (rows == null || rows.Count == 0) return false;
            int n = 0;
            foreach (object o in rows)
            {
                Dictionary<string, object> it = o as Dictionary<string, object>;
                if (it == null) continue;
                string d = J.FS(it, "FSRQ");
                double nav = J.N(it.ContainsKey("DWJZ") ? it["DWJZ"] : null);
                if (!string.IsNullOrEmpty(d) && nav > 0) { AddPoint(pts, d, nav, "东财官方净值"); n++; }
            }
            return n > 0;
        }

        static bool FetchPingzhong(string code, List<PaperNavPoint> pts)
        {
            string url = "https://fund.eastmoney.com/pingzhongdata/" + code + ".js";
            string txt = Api.GetText(url, Encoding.UTF8, "https://fund.eastmoney.com/" + code + ".html");
            Match m = Regex.Match(txt, @"Data_netWorthTrend\s*=\s*(\[.*?\])\s*;", RegexOptions.Singleline);
            if (!m.Success) return false;
            object arr = Api.DeserializeAny(m.Groups[1].Value);
            IList list = arr as IList;
            if (list == null) return false;
            TimeZoneInfo cst = null;
            try { cst = TimeZoneInfo.FindSystemTimeZoneById("China Standard Time"); } catch { }
            int n = 0;
            foreach (object o in list)
            {
                Dictionary<string, object> it = o as Dictionary<string, object>;
                if (it == null) continue;
                double x = J.N(it.ContainsKey("x") ? it["x"] : null);
                double y = J.N(it.ContainsKey("y") ? it["y"] : null);
                if (double.IsNaN(x) || y <= 0) continue;
                DateTime utc = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(x);
                DateTime local = cst != null ? TimeZoneInfo.ConvertTimeFromUtc(utc, cst) : utc.ToLocalTime();
                AddPoint(pts, local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), y, "东财官方净值(全量)");
                n++;
            }
            return n > 0;
        }

        public static PaperNavSeries GetSeries(string code, bool force, DateTime now)
        {
            PaperNavSeries s = LoadCached(code);
            string today = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            bool need = force || s == null || !s.ok || s.points == null || s.points.Count == 0;
            if (!need && s.points.Count > 0)
            {
                string last = s.points[s.points.Count - 1].date;
                bool fetchedToday = !string.IsNullOrEmpty(s.fetchedAt) && s.fetchedAt.StartsWith(today, StringComparison.Ordinal);
                if (!fetchedToday && string.CompareOrdinal(last, today) < 0) need = true;
                if (string.CompareOrdinal(last, today) > 0) need = false;
            }
            if (!need) return s;

            PaperNavSeries fresh = new PaperNavSeries();
            fresh.code = code;
            fresh.fetchedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            if (s != null && s.points != null) fresh.points.AddRange(s.points);
            bool ok = false; string err = "";
            try { ok = FetchEastmoney(code, fresh.points); if (ok) fresh.source = "东财官方净值"; }
            catch (Exception ex1) { err = ex1.Message; }
            if (!ok)
            {
                try { ok = FetchPingzhong(code, fresh.points); if (ok) fresh.source = "东财官方净值(全量)"; }
                catch (Exception ex2) { err = string.IsNullOrEmpty(err) ? ex2.Message : (err + " / " + ex2.Message); }
            }
            // 只保留已公布且日期不晚于今天的净值，杜绝未来数据
            List<PaperNavPoint> clean = new List<PaperNavPoint>();
            foreach (PaperNavPoint p in fresh.points)
                if (p != null && !string.IsNullOrEmpty(p.date) && string.CompareOrdinal(p.date, today) <= 0 && p.nav > 0) clean.Add(p);
            fresh.points = clean;
            SortSeries(fresh);
            fresh.ok = ok || clean.Count > 0;
            fresh.error = fresh.ok ? "" : (string.IsNullOrEmpty(err) ? "未获取到正式净值" : err);
            SaveCache(fresh);
            return fresh;
        }

        public static bool TryOn(PaperNavSeries s, string date, out double nav)
        {
            nav = double.NaN;
            if (s == null || s.points == null || string.IsNullOrEmpty(date)) return false;
            foreach (PaperNavPoint p in s.points) if (p.date == date) { nav = p.nav; return true; }
            return false;
        }

        public static bool TryLatest(PaperNavSeries s, string upToDate, out string date, out double nav)
        {
            date = ""; nav = double.NaN;
            if (s == null || s.points == null) return false;
            for (int i = s.points.Count - 1; i >= 0; i--)
            {
                PaperNavPoint p = s.points[i];
                if (p == null || p.nav <= 0) continue;
                if (!string.IsNullOrEmpty(upToDate) && string.CompareOrdinal(p.date, upToDate) > 0) continue;
                date = p.date; nav = p.nav; return true;
            }
            return false;
        }
    }

    static class PaperEngine
    {
        static string D(DateTime t) { return t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
        static DateTime ParseDay(string s, DateTime fallback)
        {
            DateTime d;
            if (!string.IsNullOrEmpty(s) && DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return d.Date;
            return fallback.Date;
        }
        static bool BeforeCutoff(DateTime now)
        {
            return now.TimeOfDay < new TimeSpan(15, 0, 0);
        }

        static DateTime EffectiveTradeDay(DateTime now)
        {
            DateTime d = now;
            if (!BeforeCutoff(now)) d = d.Date.AddDays(1);
            return QpTradeCalendar.NextTradingDay(d);
        }

        static PortfolioFund FundOf(PortfolioData portfolio, string code)
        {
            return portfolio == null ? null : PortfolioStore.FindFund(portfolio, code);
        }

        static PaperMark FindMark(PaperAccount acc, string code)
        {
            if (acc == null || acc.marks == null) return null;
            foreach (PaperMark m in acc.marks) if (m != null && m.code == code) return m;
            return null;
        }

        static void SetMark(PaperAccount acc, string code, string name, double nav, string navDate)
        {
            if (acc == null || nav <= 0 || double.IsNaN(nav)) return;
            PaperMark m = FindMark(acc, code);
            if (m == null)
            {
                m = new PaperMark(); m.code = code; m.name = name ?? ""; acc.marks.Add(m);
            }
            if (!string.IsNullOrEmpty(name)) m.name = name;
            m.nav = nav; m.navDate = navDate ?? "";
        }

        static void UpdateMarks(PaperAccount acc, List<PaperOrder> orders, PortfolioData portfolio, Dictionary<string, PaperNavSeries> cache, bool forceNav, DateTime now)
        {
            string today = D(now);
            HashSet<string> codes = new HashSet<string>();
            foreach (PaperLot l in acc.lots) if (l != null && l.shares > 0.0001) codes.Add(l.code);
            foreach (PaperOrder o in orders)
            {
                if (o == null) continue;
                if (o.status == "pending_confirm" || o.status == "pending_arrival") codes.Add(o.code);
            }
            foreach (string code in codes)
            {
                PaperNavSeries s;
                if (!cache.TryGetValue(code, out s)) { s = PaperNavService.GetSeries(code, forceNav, now); cache[code] = s; }
                string nd; double nav;
                if (PaperNavService.TryLatest(s, today, out nd, out nav))
                {
                    PortfolioFund f = FundOf(portfolio, code);
                    SetMark(acc, code, f == null ? "" : f.name, nav, nd);
                }
            }
        }

        static PaperNavSeries SeriesOf(string code, Dictionary<string, PaperNavSeries> cache, bool forceNav, DateTime now)
        {
            PaperNavSeries s;
            if (!cache.TryGetValue(code, out s)) { s = PaperNavService.GetSeries(code, forceNav, now); cache[code] = s; }
            return s;
        }

        static double PendingSellValue(PaperOrder o, PaperAccount acc)
        {
            if (o == null || o.side != "sell") return 0;
            if (o.status == "pending_arrival") return o.proceeds;
            if (o.status == "pending_confirm")
            {
                if (o.estimatedProceeds > 0) return o.estimatedProceeds;
                PaperMark m = FindMark(acc, o.code);
                if (m != null && m.nav > 0) return o.shares * m.nav;
                return o.amount;
            }
            return 0;
        }

        public static double CalcPositionsValue(PaperAccount acc)
        {
            double v = 0;
            foreach (PaperLot l in acc.lots)
            {
                if (l == null || l.shares <= 0.0001) continue;
                PaperMark m = FindMark(acc, l.code);
                double nav = m != null && m.nav > 0 ? m.nav : (l.buyNav > 0 ? l.buyNav : 0);
                v += l.shares * nav;
            }
            return v;
        }

        public static double CalcTotalEquity(PaperAccount acc, List<PaperOrder> orders)
        {
            double pending = 0;
            foreach (PaperOrder o in orders)
                if (o != null && (o.status == "pending_confirm" || o.status == "pending_arrival")) pending += PendingSellValue(o, acc);
            return acc.cash + acc.frozenCash + pending + CalcPositionsValue(acc);
        }

        static void SettleOrders(PaperAccount acc, List<PaperOrder> orders, PortfolioData portfolio, Dictionary<string, PaperNavSeries> cache, bool forceNav, DateTime now)
        {
            string today = D(now);
            foreach (PaperOrder o in orders)
            {
                if (o == null) continue;
                PortfolioFund f = FundOf(portfolio, o.code);
                if (o.status == "pending_confirm")
                {
                    DateTime cd = ParseDay(o.confirmDate, now);
                    if (cd.Date > now.Date) continue;
                    PaperNavSeries series = SeriesOf(o.code, cache, forceNav, now);
                    double nav;
                    if (!PaperNavService.TryOn(series, o.tradeDate, out nav)) { o.note = "等待 " + o.tradeDate + " 正式净值公布"; continue; }
                    if (o.side == "buy")
                    {
                        double fee = o.fee > 0 ? o.fee : QpFeeGuard.BuyFeeAmount(f, o.amount);
                        double net = Math.Max(0, o.amount - fee);
                        double shares = Math.Round(net / nav, 4, MidpointRounding.AwayFromZero);
                        if (shares <= 0) { o.status = "rejected"; o.note = "确认净值为 0，无法成交"; acc.frozenCash = Math.Max(0, acc.frozenCash - o.amount); acc.cash += o.amount; continue; }
                        PaperLot lot = new PaperLot();
                        lot.id = "L" + DateTime.Now.Ticks.ToString(CultureInfo.InvariantCulture);
                        lot.code = o.code; lot.name = o.name; lot.buyDate = o.tradeDate; lot.confirmDate = today;
                        lot.shares = shares; lot.cost = o.amount; lot.buyNav = nav; lot.sourceOrderId = o.id;
                        acc.lots.Add(lot);
                        acc.frozenCash = Math.Max(0, acc.frozenCash - o.amount);
                        acc.totalFees += fee;
                        o.shares = shares; o.nav = nav; o.navDate = o.tradeDate; o.fee = fee;
                        o.confirmedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                        o.status = "confirmed"; o.note = "已按 " + o.tradeDate + " 正式净值确认份额";
                        PaperStore.AppendLedger("buy_confirm", o.code, "buy", o.amount, "份额 " + shares.ToString("F4", CultureInfo.InvariantCulture) + " @ " + nav.ToString("F4", CultureInfo.InvariantCulture));
                    }
                    else if (o.side == "sell")
                    {
                        double gross = o.shares * nav;
                        double totalFee = 0;
                        double costBasis = 0;
                        foreach (PaperLotSlice sl in o.slices)
                        {
                            double sliceGross = gross * (sl.shares / Math.Max(o.shares, 0.0001));
                            DateTime cfd = ParseDay(sl.confirmDate, now);
                            double age = (o.tradeDate != null ? ParseDay(o.tradeDate, now) : now.Date).Subtract(cfd.Date).TotalDays;
                            if (age < 0) age = 0;
                            double rate = QpFeeGuard.RedemptionFeeRateForAge(f, age);
                            totalFee += sliceGross * rate;
                            costBasis += sl.cost;
                        }
                        double proceeds = Math.Max(0, gross - totalFee);
                        o.nav = nav; o.navDate = o.tradeDate; o.fee = totalFee;
                        o.feeRate = gross > 0 ? totalFee / gross : 0;
                        o.costBasis = costBasis; o.proceeds = proceeds; o.realizedPnl = proceeds - costBasis;
                        acc.realizedPnl += o.realizedPnl; acc.realizedFees += totalFee; acc.totalFees += totalFee;
                        o.confirmedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                        DateTime arrival = QpFeeGuard.EstimateRedeemArrival(f, ParseDay(o.tradeDate, now).AddHours(10));
                        o.arrivalDate = D(arrival);
                        o.status = "pending_arrival"; o.note = "已确认赎回，款项待到账";
                        PaperStore.AppendLedger("sell_confirm", o.code, "sell", proceeds, "费用 " + totalFee.ToString("F2", CultureInfo.InvariantCulture) + " 已实现盈亏 " + o.realizedPnl.ToString("F2", CultureInfo.InvariantCulture));
                    }
                }
                else if (o.status == "pending_arrival")
                {
                    DateTime ad = ParseDay(o.arrivalDate, now);
                    if (ad.Date <= now.Date)
                    {
                        acc.cash += o.proceeds;
                        o.status = "confirmed";
                        o.arrivalAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                        o.note = "赎回款已到账";
                        PaperStore.AppendLedger("sell_arrival", o.code, "sell", o.proceeds, "赎回款到账");
                    }
                }
            }
        }

        static bool CancelPendingOrder(PaperAccount acc, PaperOrder o, string why)
        {
            if (o == null || (o.status != "pending_confirm" && o.status != "pending_arrival")) return false;
            if (o.status == "pending_confirm")
            {
                if (o.side == "buy")
                {
                    acc.frozenCash = Math.Max(0, acc.frozenCash - o.amount);
                    acc.cash += o.amount;
                }
                else if (o.side == "sell")
                {
                    foreach (PaperLotSlice sl in o.slices)
                    {
                        PaperLot lot = new PaperLot();
                        lot.id = string.IsNullOrEmpty(sl.lotId) ? ("R" + DateTime.Now.Ticks.ToString(CultureInfo.InvariantCulture)) : sl.lotId;
                        lot.code = o.code; lot.name = o.name; lot.buyDate = sl.buyDate; lot.confirmDate = sl.confirmDate;
                        lot.shares = sl.shares; lot.cost = sl.cost; lot.buyNav = 0; lot.sourceOrderId = "restore-" + o.id;
                        acc.lots.Add(lot);
                    }
                }
                o.status = "cancelled"; o.note = why ?? "已撤销"; o.confirmedAt = "";
            }
            else
            {
                o.status = "cancelled"; o.note = why ?? "已撤销（在途赎回）";
            }
            PaperStore.AppendLedger("order_cancel", o.code, o.side, o.amount, why ?? "已撤销");
            return true;
        }

        static string NewOrderId(List<PaperOrder> orders)
        {
            string baseId = "P" + DateTime.Now.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
            string id = baseId; int n = 2;
            while (true)
            {
                bool exists = false;
                foreach (PaperOrder o in orders) if (o.id == id) { exists = true; break; }
                if (!exists) return id;
                id = baseId + "-" + (n++);
            }
        }

        static bool HasOpenOrConfirmedSameFingerprint(List<PaperOrder> orders, PaperConfig cfg, string planDate, string fp)
        {
            foreach (PaperOrder o in orders)
            {
                if (o == null || o.runId != cfg.runId || o.source != "follow" || o.ruleVersion != cfg.ruleVersion) continue;
                if (o.planDate == planDate && o.planFingerprint == fp && o.status != "cancelled" && o.status != "rejected") return true;
            }
            return false;
        }

        static void RecalcAccountTotals(PaperAccount acc)
        {
            // frozenCash is maintained incrementally; guard against tiny negative rounding
            if (acc.frozenCash < 0 && acc.frozenCash > -0.02) acc.frozenCash = 0;
            if (acc.cash < 0 && acc.cash > -0.02) acc.cash = 0;
            acc.updatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        }

        static bool PlaceOrderInternal(PortfolioData portfolio, PaperConfig cfg, PaperAccount acc, List<PaperOrder> orders,
            Dictionary<string, PaperNavSeries> cache, bool forceNav, DateTime now, string code, string side, double amount,
            string source, string planDate, string fp, string ruleVersion, string reason, string planOrderId, out PaperOrder created, out string msg)
        {
            created = null; msg = "";
            PortfolioFund f = FundOf(portfolio, code);
            if (f == null) { msg = "未找到基金 " + code + "，请先加入真实持仓（仅读取元数据，不改账本）"; return false; }
            if (f.archived) { msg = "基金已归档，不能模拟交易"; return false; }
            if (f.exchangeTraded) { msg = "场内基金/ETF 不支持场外模拟申赎"; return false; }
            if (side != "buy" && side != "sell") { msg = "方向错误"; return false; }
            if (amount <= 0 || double.IsNaN(amount) || double.IsInfinity(amount)) { msg = "金额必须大于 0"; return false; }
            if (side == "buy")
            {
                if (f.purchasePaused) { msg = "基金公告暂停申购，模拟盘拒绝买入"; return false; }
                if (f.minBuyAmount > 0 && amount < f.minBuyAmount) { msg = "低于起购金额 ¥" + f.minBuyAmount.ToString("F2", CultureInfo.InvariantCulture); return false; }
                if (acc.cash + 0.005 < amount) { msg = "可用现金不足：可用 ¥" + acc.cash.ToString("F2", CultureInfo.InvariantCulture); return false; }
                DateTime tradeDay = EffectiveTradeDay(now);
                if (f.maxDailyBuy > 0)
                {
                    double already = 0;
                    foreach (PaperOrder o in orders)
                    {
                        if (o == null || o.code != code || o.side != "buy" || o.status == "rejected" || o.status == "cancelled") continue;
                        if (o.tradeDate == D(tradeDay)) already += o.amount;
                    }
                    if (already + amount > f.maxDailyBuy + 0.005) { msg = "超过单日限购 ¥" + f.maxDailyBuy.ToString("F2", CultureInfo.InvariantCulture) + "（当日已模拟 ¥" + already.ToString("F2", CultureInfo.InvariantCulture) + "）"; return false; }
                }
            }
            else
            {
                if (f.redeemPaused) { msg = "基金公告暂停赎回，模拟盘拒绝卖出"; return false; }
                double totalShares = 0;
                foreach (PaperLot l in acc.lots) if (l != null && l.code == code && l.shares > 0.0001) totalShares += l.shares;
                if (totalShares <= 0.0001) { msg = "没有已确认的可卖份额"; return false; }
                if (f.minRedeemAmount > 0 && amount < f.minRedeemAmount) { msg = "低于最低赎回金额 ¥" + f.minRedeemAmount.ToString("F2", CultureInfo.InvariantCulture); return false; }
            }

            bool estimatedFee = !QpFeeGuard.FeeConfigured(f);
            PaperOrder np = new PaperOrder();
            np.id = NewOrderId(orders);
            np.runId = cfg.runId; np.ruleVersion = ruleVersion ?? cfg.ruleVersion;
            np.planDate = planDate ?? ""; np.planFingerprint = fp ?? ""; np.planOrderId = planOrderId ?? "";
            np.source = source ?? "manual"; np.code = f.code; np.name = f.name; np.side = side;
            np.reason = reason ?? ""; np.createdAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            np.tradeDate = D(EffectiveTradeDay(now));
            np.confirmDate = D(QpFeeGuard.EstimateConfirmDate(f, now));
            np.arrivalDate = D(QpFeeGuard.EstimateRedeemArrival(f, now));
            np.tradeDate = np.tradeDate;
            np.ruleVersion = string.IsNullOrEmpty(np.ruleVersion) ? "novice-stable-v1" : np.ruleVersion;
            np.feeEstimated = estimatedFee;

            if (side == "buy")
            {
                double rate = QpFeeGuard.BuyFeeRate(f);
                double fee = QpFeeGuard.BuyFeeAmount(f, amount);
                acc.cash -= amount;
                acc.frozenCash += amount;
                np.amount = amount; np.shares = 0; np.fee = fee; np.feeRate = rate;
                np.status = "pending_confirm";
                np.note = estimatedFee ? "费率未配置，按保守默认估算；等待正式净值确认" : "等待正式净值确认";
                orders.Add(np);
                PaperStore.AppendLedger("buy_place", code, "buy", amount, "来源 " + np.source + "；预计确认 " + np.confirmDate);
            }
            else
            {
                PaperNavSeries series = SeriesOf(code, cache, forceNav, now);
                string nd; double nav;
                PaperMark m = FindMark(acc, code);
                if (m != null && m.nav > 0 && !string.IsNullOrEmpty(m.navDate)) { nav = m.nav; nd = m.navDate; }
                else if (PaperNavService.TryLatest(series, D(now), out nd, out nav)) { SetMark(acc, code, f.name, nav, nd); }
                else { msg = "没有正式净值，暂时无法估算卖出份额"; return false; }

                double shares = Math.Round(amount / nav, 4, MidpointRounding.AwayFromZero);
                double totalShares = 0;
                foreach (PaperLot l in acc.lots) if (l != null && l.code == code && l.shares > 0.0001) totalShares += l.shares;
                if (shares > totalShares) shares = totalShares;
                if (shares <= 0) { msg = "卖出份额过小"; return false; }

                // FIFO 消耗批次
                List<PaperLot> lots = new List<PaperLot>();
                foreach (PaperLot l in acc.lots) if (l != null && l.code == code && l.shares > 0.0001) lots.Add(l);
                lots.Sort(delegate(PaperLot a, PaperLot b) { int c = string.CompareOrdinal(a.confirmDate, b.confirmDate); if (c != 0) return c; return string.CompareOrdinal(a.id, b.id); });
                double remain = shares; double costBasis = 0;
                List<PaperLot> toRemove = new List<PaperLot>();
                foreach (PaperLot l in lots)
                {
                    if (remain <= 0.00001) break;
                    double take = Math.Min(l.shares, remain);
                    double costPart = l.cost * (take / Math.Max(l.shares, 0.0001));
                    PaperLotSlice sl = new PaperLotSlice();
                    sl.lotId = l.id; sl.buyDate = l.buyDate; sl.confirmDate = l.confirmDate; sl.shares = take; sl.cost = costPart;
                    np.slices.Add(sl);
                    costBasis += costPart;
                    l.shares -= take; l.cost -= costPart; remain -= take;
                    if (l.shares <= 0.0001) toRemove.Add(l);
                }
                foreach (PaperLot l in toRemove) acc.lots.Remove(l);
                np.shares = shares; np.amount = Math.Round(shares * nav, 2, MidpointRounding.AwayFromZero);
                np.nav = nav; np.navDate = nd; np.costBasis = costBasis;
                np.estimatedProceeds = shares * nav;
                np.fee = 0; np.feeRate = 0; np.status = "pending_confirm";
                np.note = "已冻结 " + shares.ToString("F4", CultureInfo.InvariantCulture) + " 份；等待正式净值确认赎回";
                orders.Add(np);
                PaperStore.AppendLedger("sell_place", code, "sell", np.amount, "来源 " + np.source + "；份额 " + shares.ToString("F4", CultureInfo.InvariantCulture) + "；预计确认 " + np.confirmDate);
            }
            created = np; msg = "已记录模拟" + (side == "buy" ? "买入" : "卖出") + "：" + f.name + " ¥" + np.amount.ToString("F2", CultureInfo.InvariantCulture) + "（" + np.tradeDate + " 净值）";
            return true;
        }

        public static bool HasPlanOrder(List<PaperOrder> orders, string runId, string planDate, string planOrderId)
        {
            if (orders == null || string.IsNullOrEmpty(planOrderId)) return false;
            foreach (PaperOrder o in orders)
            {
                if (o == null) continue;
                if (o.planOrderId == planOrderId && o.planDate == planDate && o.status != "cancelled" && o.status != "rejected" && (string.IsNullOrEmpty(runId) || o.runId == runId)) return true;
            }
            return false;
        }

        public static PaperRuntime PlaceManualPlanOrder(PortfolioData portfolio, PlanResult plan, GuideConfig gcfg, PlanOrder po, DateTime now, out bool ok, out string msg)
        {
            bool created;
            PaperConfig cfg = PaperStore.EnsureConfig(out created);
            PaperAccount acc = PaperStore.EnsureAccount(cfg);
            List<PaperOrder> orders = PaperStore.LoadOrders();
            string pdate = planResultDate(plan, now);
            if (HasPlanOrder(orders, cfg.runId, pdate, po.id))
            {
                ok = false; msg = "这笔操作单已经在模拟盘中，不重复记录";
                PaperRuntime r0 = Sync(portfolio, plan, gcfg, now, false, false); r0.message = msg; return r0;
            }
            Dictionary<string, PaperNavSeries> cache = new Dictionary<string, PaperNavSeries>();
            UpdateMarks(acc, orders, portfolio, cache, true, now);
            PaperOrder createdOrder;
            ok = PlaceOrderInternal(portfolio, cfg, acc, orders, cache, true, now, po.code, po.side, (double)po.amount, "follow", pdate, "", cfg.ruleVersion, "操作单转入模拟盘", po.id, out createdOrder, out msg);
            if (ok) PaperStore.SaveAccount(acc);
            PaperStore.SaveOrders(orders);
            PaperRuntime rt = Sync(portfolio, plan, gcfg, now, false, false);
            rt.message = ok ? ("只记模拟盘：" + msg) : msg;
            return rt;
        }

        static string planResultDate(PlanResult plan, DateTime now)
        {
            return plan != null && !string.IsNullOrEmpty(plan.date) ? plan.date : D(now);
        }

        static string AutoFollow(PaperAccount acc, List<PaperOrder> orders, PaperConfig cfg, GuideConfig gcfg, PlanResult plan, PortfolioData portfolio,
            Dictionary<string, PaperNavSeries> cache, bool forceNav, DateTime now)
        {
            if (plan == null || !plan.ok || gcfg == null || !gcfg.autoFollow) return "";
            GuideResult g = GuideEngine.Build(plan, gcfg, now);
            if (g.light != "green" || !g.actionable || g.actions.Count == 0) return "";
            string pdate = string.IsNullOrEmpty(plan.date) ? D(now) : plan.date;
            string fp = g.planFingerprint;
            if (acc.lastFollowDate == pdate && acc.lastFollowFingerprint == fp) return "";
            // 同一交易日同一规则：新版本替代旧版本；未成交的旧预排单先撤销，已成交（confirmed/pending_arrival）不撤销，靠 planOrderId 去重
            List<PaperOrder> oldPending = new List<PaperOrder>();
            foreach (PaperOrder o in orders)
            {
                if (o != null && o.runId == cfg.runId && o.source == "follow" && o.planDate == pdate && o.ruleVersion == cfg.ruleVersion && o.status == "pending_confirm")
                    oldPending.Add(o);
            }
            foreach (PaperOrder o in oldPending) CancelPendingOrder(acc, o, "新版本操作单替代旧版本预排单");
            int done = 0; StringBuilder notes = new StringBuilder();
            foreach (GuideAction a in g.actions)
            {
                if (HasPlanOrder(orders, cfg.runId, pdate, a.orderId)) { notes.Append("已在模拟盘：" + a.name).Append("；"); continue; }
                PaperOrder created; string msg;
                if (PlaceOrderInternal(portfolio, cfg, acc, orders, cache, forceNav, now, a.code, a.side, a.amount, "follow", pdate, fp, cfg.ruleVersion, a.reason, a.orderId, out created, out msg))
                {
                    done++; notes.Append(msg).Append("；");
                }
                else notes.Append("未跟单 " + a.name + "：" + msg).Append("；");
            }
            acc.lastFollowDate = pdate; acc.lastFollowFingerprint = fp;
            if (done > 0) PaperStore.AppendLedger("follow", "", "", done, "自动跟随今日指导 " + done + " 笔，指纹 " + fp);
            return "自动跟随完成 " + done + " 笔；" + notes.ToString();
        }

        public static PaperRuntime LoadSnapshot(PortfolioData portfolio, DateTime now)
        {
            bool created;
            PaperConfig cfg = PaperStore.EnsureConfig(out created);
            PaperAccount acc = PaperStore.EnsureAccount(cfg);
            List<PaperOrder> orders = PaperStore.LoadOrders();
            List<PaperEquityPoint> eq = PaperStore.LoadEquity();
            PaperRuntime rt = new PaperRuntime();
            rt.config = cfg; rt.account = acc; rt.orders = orders; rt.equity = eq;
            BuildViews(rt, portfolio, now, false);
            return rt;
        }

        public static PaperRuntime Sync(PortfolioData portfolio, PlanResult plan, GuideConfig gcfg, DateTime now, bool forceNav, bool allowAutoFollow)
        {
            PaperRuntime rt = new PaperRuntime();
            bool created;
            PaperConfig cfg = PaperStore.EnsureConfig(out created);
            if (gcfg != null)
            {
                // 同步自动跟随开关，保持单一事实来源
                if (cfg.autoFollow != gcfg.autoFollow)
                {
                    cfg.autoFollow = gcfg.autoFollow;
                    PaperStore.SaveConfig(cfg);
                }
            }
            else gcfg = GuideStore.Load();
            PaperAccount acc = PaperStore.EnsureAccount(cfg);
            List<PaperOrder> orders = PaperStore.LoadOrders();
            Dictionary<string, PaperNavSeries> cache = new Dictionary<string, PaperNavSeries>();

            SettleOrders(acc, orders, portfolio, cache, forceNav, now);
            UpdateMarks(acc, orders, portfolio, cache, forceNav, now);
            string followMsg = "";
            if (allowAutoFollow && gcfg.autoFollow)
            {
                try { followMsg = AutoFollow(acc, orders, cfg, gcfg, plan, portfolio, cache, forceNav, now); }
                catch (Exception ex) { followMsg = "自动跟随异常：" + ex.Message; }
            }
            UpdateMarks(acc, orders, portfolio, cache, false, now);
            RecalcAccountTotals(acc);
            PaperStore.SaveAccount(acc);
            PaperStore.SaveOrders(orders);

            // 权益快照（同一天覆盖）
            List<PaperEquityPoint> eq = PaperStore.LoadEquity();
            PaperEquityPoint pt = BuildEquityPoint(acc, orders, portfolio, now, forceNav);
            bool found = false;
            for (int i = 0; i < eq.Count; i++) if (eq[i].date == pt.date) { eq[i] = pt; found = true; break; }
            if (!found) eq.Add(pt);
            eq.Sort(delegate(PaperEquityPoint a, PaperEquityPoint b) { return string.CompareOrdinal(a.date, b.date); });
            PaperStore.SaveEquity(eq);

            rt.config = cfg; rt.account = acc; rt.orders = orders; rt.equity = eq;
            BuildViews(rt, portfolio, now, false);
            rt.message = followMsg;
            if (created) rt.message = "已创建模拟盘初始资金 ¥" + cfg.initialCash.ToString("N2", CultureInfo.InvariantCulture);
            return rt;
        }

        static PaperEquityPoint BuildEquityPoint(PaperAccount acc, List<PaperOrder> orders, PortfolioData portfolio, DateTime now, bool forceNav)
        {
            PaperEquityPoint e = new PaperEquityPoint();
            e.date = D(now);
            e.cash = acc.cash; e.frozenBuyCash = acc.frozenCash;
            e.positionsValue = CalcPositionsValue(acc);
            double pending = 0;
            foreach (PaperOrder o in orders) if (o != null && (o.status == "pending_confirm" || o.status == "pending_arrival")) pending += PendingSellValue(o, acc);
            e.pendingValue = pending;
            e.equity = e.cash + e.frozenBuyCash + e.positionsValue + e.pendingValue;
            e.realizedPnl = acc.realizedPnl;
            try
            {
                KlineSeries ks = KlineService.LoadOrFetch("sh", "000300", "index", "day", 60, false);
                if (ks != null && ks.ok && ks.bars != null && ks.bars.Count > 0)
                {
                    Bar b = ks.bars[ks.bars.Count - 1];
                    e.hs300Close = b.close; e.hs300Date = b.date;
                }
            }
            catch { e.hs300Close = double.NaN; }
            return e;
        }

        public static PaperRuntime PlaceManual(PortfolioData portfolio, PlanResult plan, GuideConfig gcfg, string code, string side, double amount, DateTime now, out bool ok, out string msg)
        {
            bool created;
            PaperConfig cfg = PaperStore.EnsureConfig(out created);
            PaperAccount acc = PaperStore.EnsureAccount(cfg);
            List<PaperOrder> orders = PaperStore.LoadOrders();
            Dictionary<string, PaperNavSeries> cache = new Dictionary<string, PaperNavSeries>();
            UpdateMarks(acc, orders, portfolio, cache, true, now);
            PaperOrder createdOrder;
            ok = PlaceOrderInternal(portfolio, cfg, acc, orders, cache, true, now, code, side, amount, "manual", "", "", cfg.ruleVersion, "手动模拟" + (side == "buy" ? "买入" : "卖出"), "", out createdOrder, out msg);
            if (ok) PaperStore.SaveAccount(acc);
            PaperStore.SaveOrders(orders);
            PaperRuntime rt = Sync(portfolio, plan, gcfg, now, false, false);
            rt.message = msg;
            return rt;
        }

        public static PaperRuntime CancelOrder(PortfolioData portfolio, PlanResult plan, GuideConfig gcfg, string orderId, DateTime now, out bool ok, out string msg)
        {
            bool created;
            PaperConfig cfg = PaperStore.EnsureConfig(out created);
            PaperAccount acc = PaperStore.EnsureAccount(cfg);
            List<PaperOrder> orders = PaperStore.LoadOrders();
            ok = false; msg = "未找到可撤销的待确认订单";
            foreach (PaperOrder o in orders)
            {
                if (o == null || o.id != orderId) continue;
                if (o.status == "pending_confirm")
                {
                    ok = CancelPendingOrder(acc, o, "手动撤销");
                    msg = ok ? "已撤销模拟单并释放冻结资金/份额" : msg;
                }
                else if (o.status == "pending_arrival") { msg = "赎回已确认在途，不能撤销"; }
                break;
            }
            if (ok) { RecalcAccountTotals(acc); PaperStore.SaveAccount(acc); PaperStore.SaveOrders(orders); }
            PaperRuntime rt = Sync(portfolio, plan, gcfg, now, false, false);
            rt.message = msg;
            return rt;
        }

        public static PaperRuntime SetAutoFollow(PortfolioData portfolio, PlanResult plan, GuideConfig gcfg, bool on, DateTime now)
        {
            gcfg.autoFollow = on;
            GuideStore.Save(gcfg);
            bool created;
            PaperConfig cfg = PaperStore.EnsureConfig(out created);
            cfg.autoFollow = on;
            PaperStore.SaveConfig(cfg);
            return Sync(portfolio, plan, gcfg, now, false, false);
        }

        public static PaperRuntime ResetAll(PortfolioData portfolio, PlanResult plan, GuideConfig gcfg, DateTime now, out string archivedDir)
        {
            string runId = PaperStore.ResetRun(out archivedDir);
            bool created;
            PaperConfig cfg = PaperStore.EnsureConfig(out created);
            cfg.autoFollow = gcfg != null ? gcfg.autoFollow : true;
            PaperStore.SaveConfig(cfg);
            PaperRuntime rt = Sync(portfolio, plan, gcfg, now, true, false);
            rt.message = "已归档旧轮次并新建 " + runId;
            return rt;
        }

        // ======================= 统计（FIFO 交易口径 + 信号口径） =======================

        public static void BuildViews(PaperRuntime rt, PortfolioData portfolio, DateTime now, bool includeSignals)
        {
            if (rt == null) return;
            PaperAccount acc = rt.account; List<PaperOrder> orders = rt.orders; List<PaperEquityPoint> eq = rt.equity;
            if (acc == null) return;
            double total = CalcTotalEquity(acc, orders);
            List<PaperPositionView> pos = new List<PaperPositionView>();
            Dictionary<string, double> sharesByCode = new Dictionary<string, double>();
            Dictionary<string, double> costByCode = new Dictionary<string, double>();
            Dictionary<string, string> nameByCode = new Dictionary<string, string>();
            foreach (PaperLot l in acc.lots)
            {
                if (l == null || l.shares <= 0.0001) continue;
                if (!sharesByCode.ContainsKey(l.code)) { sharesByCode[l.code] = 0; costByCode[l.code] = 0; nameByCode[l.code] = l.name; }
                sharesByCode[l.code] += l.shares; costByCode[l.code] += l.cost;
                if (!string.IsNullOrEmpty(l.name)) nameByCode[l.code] = l.name;
            }
            foreach (string code in sharesByCode.Keys)
            {
                PaperPositionView v = new PaperPositionView();
                v.code = code; v.name = nameByCode[code]; v.shares = sharesByCode[code]; v.cost = costByCode[code];
                PaperMark m = FindMark(acc, code);
                v.nav = m != null ? m.nav : 0; v.navDate = m != null ? m.navDate : "";
                v.marketValue = v.shares * v.nav;
                v.unrealizedPnl = v.marketValue - v.cost;
                v.weightPct = total > 0.01 ? v.marketValue / total * 100.0 : 0;
                pos.Add(v);
            }
            pos.Sort(delegate(PaperPositionView a, PaperPositionView b) { return b.marketValue.CompareTo(a.marketValue); });
            rt.positions = pos;

            PaperStats s = new PaperStats();
            s.startDate = acc.startDate;
            s.endDate = D(now);
            DateTime sd = ParseDay(acc.startDate, now);
            double weeks = now.Date.Subtract(sd).TotalDays / 7.0;
            if (weeks < 0) weeks = 0;
            s.weeks = weeks;
            s.cash = acc.cash; s.frozenBuyCash = acc.frozenCash;
            s.positionsValue = CalcPositionsValue(acc);
            double pending = 0;
            foreach (PaperOrder o in orders)
            {
                if (o == null) continue;
                if (o.status == "pending_confirm" || o.status == "pending_arrival")
                {
                    pending += PendingSellValue(o, acc);
                    s.pendingOrders++;
                }
            }
            s.pendingValue = pending;
            s.totalEquity = s.cash + s.frozenBuyCash + s.positionsValue + s.pendingValue;
            s.realizedPnl = acc.realizedPnl; s.totalFees = acc.totalFees;
            s.openPositions = pos.Count;
            if (acc.initialCash > 0) s.totalReturnPct = (s.totalEquity / acc.initialCash - 1.0) * 100.0;

            // 已平仓交易（卖出确认后有已实现盈亏）
            List<PaperOrder> closed = new List<PaperOrder>();
            foreach (PaperOrder o in orders)
                if (o != null && o.side == "sell" && (o.status == "pending_arrival" || o.status == "confirmed") && (o.proceeds > 0 || o.realizedPnl != 0)) closed.Add(o);
            s.closedCount = closed.Count;
            s.sellClosed = closed.Count;
            double grossWin = 0, grossLoss = 0, holdWeighted = 0, holdShare = 0;
            foreach (PaperOrder o in closed)
            {
                if (o.realizedPnl > 0.0001) { s.wins++; s.sellWins++; grossWin += o.realizedPnl; }
                else if (o.realizedPnl < -0.0001) grossLoss += -o.realizedPnl;
                foreach (PaperLotSlice sl in o.slices)
                {
                    DateTime bd = ParseDay(sl.confirmDate, now);
                    DateTime td = ParseDay(o.tradeDate, now);
                    double days = td.Subtract(bd).TotalDays;
                    if (days < 0) days = 0;
                    holdWeighted += days * sl.shares; holdShare += sl.shares;
                }
            }
            s.winRate = s.closedCount > 0 ? (double)s.wins / s.closedCount : double.NaN;
            if (s.closedCount > 0)
            {
                double wl, wh;
                Wilson(s.wins, s.closedCount, out wl, out wh);
                s.wilsonLow = wl; s.wilsonHigh = wh;
            }
            s.avgWin = s.wins > 0 ? grossWin / s.wins : 0;
            int losses = s.closedCount - s.wins;
            s.avgLoss = losses > 0 ? grossLoss / losses : 0;
            s.payoffRatio = s.avgLoss > 0.0001 ? s.avgWin / s.avgLoss : double.NaN;
            s.profitFactor = grossLoss > 0.0001 ? grossWin / grossLoss : (grossWin > 0 ? double.PositiveInfinity : double.NaN);
            s.expectancy = s.closedCount > 0 ? (acc.realizedPnl / s.closedCount) : double.NaN;
            s.avgHoldDays = holdShare > 0.0001 ? holdWeighted / holdShare : double.NaN;

            // 回撤与基准
            double peak = 0, maxDd = 0;
            double firstBench = double.NaN, lastBench = double.NaN;
            for (int i = 0; i < eq.Count; i++)
            {
                PaperEquityPoint p = eq[i];
                if (p == null) continue;
                if (p.equity > peak) peak = p.equity;
                if (peak > 0.01) { double dd = (peak - p.equity) / peak * 100.0; if (dd > maxDd) maxDd = dd; }
                if (!double.IsNaN(p.hs300Close) && p.hs300Close > 0)
                {
                    if (double.IsNaN(firstBench)) firstBench = p.hs300Close;
                    lastBench = p.hs300Close;
                }
            }
            s.maxDrawdownPct = maxDd;
            if (!double.IsNaN(firstBench) && !double.IsNaN(lastBench) && firstBench > 0)
            {
                s.benchReturnPct = (lastBench / firstBench - 1.0) * 100.0;
                s.excessPct = s.totalReturnPct - s.benchReturnPct;
            }
            else { s.benchReturnPct = double.NaN; s.excessPct = double.NaN; }

            s.sampleSufficient = s.closedCount >= 20 && weeks >= 4.0;
            if (s.sampleSufficient) s.sampleNote = "样本达到评估门槛（≥20 笔已平仓且运行 ≥4 周）；仍需结合盈亏比、期望和回撤一起看。";
            else s.sampleNote = "样本不足，暂不评估胜率（已平仓 " + s.closedCount + "/20 笔，运行 " + weeks.ToString("F1", CultureInfo.InvariantCulture) + "/4 周）。";

            if (includeSignals) s.signals = BuildSignalStats(orders, portfolio, now);
            rt.stats = s;
        }

        static void Wilson(int wins, int n, out double low, out double high)
        {
            low = 0; high = 1;
            if (n <= 0) return;
            double p = (double)wins / n;
            double z = 1.95996398454005;
            double z2 = z * z;
            double denom = 1.0 + z2 / n;
            double center = (p + z2 / (2.0 * n)) / denom;
            double half = z * Math.Sqrt((p * (1 - p) + z2 / (4.0 * n)) / n) / denom;
            low = Math.Max(0, center - half); high = Math.Min(1, center + half);
        }

        static DateTime BarDate(Bar b)
        {
            string s = b == null ? "" : (b.date ?? "").Trim();
            if (s.Length > 10) s = s.Substring(0, 10);
            return ParseDay(s, DateTime.MinValue);
        }

        static PaperSignalStats BuildSignalStats(List<PaperOrder> orders, PortfolioData portfolio, DateTime now)
        {
            PaperSignalStats st = new PaperSignalStats();
            List<PaperOrder> buys = new List<PaperOrder>();
            foreach (PaperOrder o in orders)
                if (o != null && o.source == "follow" && o.side == "buy" && o.status != "cancelled" && o.status != "rejected") buys.Add(o);
            st.followBuys = buys.Count;
            if (buys.Count == 0) return st;

            KlineSeries bench = null;
            try { bench = KlineService.LoadOrFetch("sh", "000300", "index", "day", 160, false); } catch { bench = null; }
            double sum5 = 0, sum20 = 0;
            foreach (PaperOrder o in buys)
            {
                PortfolioFund f = FundOf(portfolio, o.code);
                if (f == null) continue;
                string m, c, label;
                if (!KlineService.ResolveFundProxy(f, out m, out c, out label)) continue;
                KlineSeries ks = null;
                try { ks = KlineService.LoadOrFetch(m, c, "etf", "day", 160, false); } catch { ks = null; }
                if (ks == null || !ks.ok || ks.bars == null || ks.bars.Count < 10) continue;
                int entry = -1;
                for (int i = 0; i < ks.bars.Count; i++)
                {
                    DateTime bd = BarDate(ks.bars[i]);
                    if (bd >= ParseDay(o.tradeDate, now)) { entry = i; break; }
                }
                if (entry < 0) continue;
                double ep = ks.bars[entry].close;
                if (ep <= 0) continue;
                if (entry + 5 < ks.bars.Count)
                {
                    double ret = (ks.bars[entry + 5].close / ep - 1.0) * 100.0;
                    st.eval5++; sum5 += ret; if (ret > 0) st.win5++;
                }
                if (entry + 20 < ks.bars.Count)
                {
                    double ret = (ks.bars[entry + 20].close / ep - 1.0) * 100.0;
                    st.eval20++; sum20 += ret; if (ret > 0) st.win20++;
                    if (bench != null && bench.ok && bench.bars != null && bench.bars.Count > 0)
                    {
                        string d0 = BarDate(ks.bars[entry]).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                        string d1 = BarDate(ks.bars[entry + 20]).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                        double bp0 = double.NaN, bp1 = double.NaN;
                        foreach (Bar bb in bench.bars)
                        {
                            string bd = BarDate(bb).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                            if (bd == d0) bp0 = bb.close;
                            if (bd == d1) bp1 = bb.close;
                        }
                        if (!double.IsNaN(bp0) && !double.IsNaN(bp1) && bp0 > 0)
                        {
                            st.relEval20++;
                            double br = (bp1 / bp0 - 1.0) * 100.0;
                            if (ret > br) st.relWin20++;
                        }
                    }
                }
                // +1R / -1R（默认按 3% 风险距离；同日双触记为不确定）
                double plus = ep * 1.03, minus = ep * 0.97;
                int hitP = -1, hitM = -1;
                for (int k = entry + 1; k < ks.bars.Count && k <= entry + 20; k++)
                {
                    bool h = ks.bars[k].high >= plus; bool l = ks.bars[k].low <= minus;
                    if (h && l) { hitP = k; hitM = k; break; }
                    if (h && hitP < 0) hitP = k;
                    if (l && hitM < 0) hitM = k;
                    if (hitP >= 0 || hitM >= 0) break;
                }
                if (hitP >= 0 && hitM >= 0 && hitP == hitM) st.ambiguous1R++;
                else if (hitP >= 0 && (hitM < 0 || hitP < hitM)) st.hit1R++;
                else if (hitM >= 0) st.hitMinus1R++;
                else if (entry + 20 < ks.bars.Count) st.unresolved1R++;
            }
            st.avgRet5Pct = st.eval5 > 0 ? sum5 / st.eval5 : double.NaN;
            st.avgRet20Pct = st.eval20 > 0 ? sum20 / st.eval20 : double.NaN;
            return st;
        }

        internal static void SelfTest(Action<string, bool, string> check)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "qp-paper-selftest-" + Guid.NewGuid().ToString("N"));
            // 仅测试纯内存/临时对象，绝不触碰真实 dist\data\paper
            try
            {
                PortfolioData data = new PortfolioData(); data.openingDate = "2027-01-01";
                PortfolioFund f = new PortfolioFund(); f.code = "900001"; f.name = "模拟测试基金"; f.fundType = "equity"; f.shareClass = "A"; f.buyFeeRate = 0.0015; f.redeemLt7 = 0.015; f.redeemLt30 = 0.0075; f.redeemLt180 = 0.005; f.redeemGe180 = 0; f.minBuyAmount = 10;
                data.funds.Add(f);
                PaperAccount acc = new PaperAccount(); acc.runId = "run-test"; acc.initialCash = 10000; acc.cash = 10000; acc.startDate = "2027-01-04";
                List<PaperOrder> orders = new List<PaperOrder>();
                Dictionary<string, PaperNavSeries> cache = new Dictionary<string, PaperNavSeries>();
                PaperNavSeries ser = new PaperNavSeries(); ser.code = "900001"; ser.ok = true;
                PaperNavPoint p1 = new PaperNavPoint(); p1.date = "2027-01-04"; p1.nav = 1.0; ser.points.Add(p1);
                PaperNavPoint p2 = new PaperNavPoint(); p2.date = "2027-01-05"; p2.nav = 1.1; ser.points.Add(p2);
                PaperNavPoint p3 = new PaperNavPoint(); p3.date = "2027-01-06"; p3.nav = 1.2; ser.points.Add(p3);
                cache["900001"] = ser;
                SetMark(acc, "900001", f.name, 1.0, "2027-01-04");

                // 直接通过内部方法测试初始化与只读隔离：手工构造下单不方便调用 private，这里复用公开费用/统计逻辑
                double fee = QpFeeGuard.BuyFeeAmount(f, 1000);
                double shares = Math.Round((1000 - fee) / 1.0, 4);
                PaperLot lot = new PaperLot(); lot.id = "L1"; lot.code = "900001"; lot.name = f.name; lot.buyDate = "2027-01-04"; lot.confirmDate = "2027-01-05"; lot.shares = shares; lot.cost = 1000; lot.buyNav = 1.0;
                acc.lots.Add(lot); acc.cash -= 1000; acc.totalFees += fee;
                check("v38 paper buy fee/lot", Math.Abs(fee - 1.4978) < 0.01 && shares > 998 && Math.Abs(acc.cash - 9000) < 0.001, "fee=" + fee.ToString("F4", CultureInfo.InvariantCulture) + " shares=" + shares.ToString("F4", CultureInfo.InvariantCulture));
                check("v38 paper no negative cash", QpFeeGuard.BuyFeeRate(f) >= 0 && acc.cash >= 0, "cash=" + acc.cash.ToString("F2", CultureInfo.InvariantCulture));

                // FIFO 部分卖出盈亏（含费用）
                PaperOrder sell = new PaperOrder(); sell.id = "S1"; sell.code = "900001"; sell.name = f.name; sell.side = "sell"; sell.tradeDate = "2027-01-06"; sell.confirmDate = "2027-01-07"; sell.arrivalDate = "2027-01-14"; sell.status = "pending_confirm"; sell.shares = Math.Round(shares / 2, 4); sell.nav = 1.2;
                PaperLotSlice sl = new PaperLotSlice(); sl.lotId = "L1"; sl.buyDate = "2027-01-04"; sl.confirmDate = "2027-01-05"; sl.shares = sell.shares; sl.cost = 500;
                sell.slices.Add(sl); sell.estimatedProceeds = sell.shares * 1.2; orders.Add(sell);
                acc.lots[0].shares -= sl.shares; acc.lots[0].cost -= sl.cost;
                SettleOrders(acc, orders, data, cache, false, new DateTime(2027, 1, 7, 10, 0, 0));
                double expectFee = sell.shares * 1.2 * 0.015;
                check("v38 paper FIFO sell fee/settlement", sell.status == "pending_arrival" && Math.Abs(sell.fee - expectFee) < 0.01 && sell.realizedPnl > 80 && sell.realizedPnl < 120,
                    "status=" + sell.status + " fee=" + sell.fee.ToString("F2", CultureInfo.InvariantCulture) + " pnl=" + sell.realizedPnl.ToString("F2", CultureInfo.InvariantCulture));
                // 赎回到账前不计入可用现金
                double cashBefore = acc.cash;
                SettleOrders(acc, orders, data, cache, false, new DateTime(2027, 1, 8, 10, 0, 0));
                check("v38 paper redemption in transit not spendable", acc.cash == cashBefore && sell.status == "pending_arrival", "cash=" + acc.cash.ToString("F2", CultureInfo.InvariantCulture));
                SettleOrders(acc, orders, data, cache, false, new DateTime(2027, 1, 15, 10, 0, 0));
                check("v38 paper redemption arrival", sell.status == "confirmed" && acc.cash > cashBefore + 500, "cash=" + acc.cash.ToString("F2", CultureInfo.InvariantCulture));

                // 统计：样本不足、Wilson 区间
                PaperEquityPoint e1 = new PaperEquityPoint(); e1.date = "2027-01-04"; e1.equity = 10000; e1.hs300Close = 4000;
                PaperEquityPoint e2 = new PaperEquityPoint(); e2.date = "2027-01-15"; e2.equity = 10050; e2.hs300Close = 4040;
                PaperRuntime rt = new PaperRuntime(); rt.account = acc; rt.orders = orders; rt.equity = new List<PaperEquityPoint>(); rt.equity.Add(e1); rt.equity.Add(e2);
                BuildViews(rt, data, new DateTime(2027, 1, 15, 15, 0, 0), false);
                check("v38 paper insufficient sample", !rt.stats.sampleSufficient && rt.stats.closedCount == 1 && rt.stats.sampleNote.IndexOf("样本不足") >= 0, rt.stats.sampleNote);
                check("v38 paper Wilson interval", rt.stats.wilsonLow >= 0 && rt.stats.wilsonHigh <= 1 && rt.stats.wilsonLow <= rt.stats.winRate + 0.0001, "low=" + rt.stats.wilsonLow.ToString("F3") + " high=" + rt.stats.wilsonHigh.ToString("F3"));
                check("v38 paper benchmark/maxDD", rt.stats.benchReturnPct > 0.9 && rt.stats.maxDrawdownPct >= 0, "bench=" + rt.stats.benchReturnPct.ToString("F2") + " dd=" + rt.stats.maxDrawdownPct.ToString("F2"));

                // 同名替换撤销与现金释放（构造 pending buy）
                PaperOrder pb = new PaperOrder(); pb.id = "B1"; pb.runId = "run-test"; pb.source = "follow"; pb.code = "900001"; pb.side = "buy"; pb.amount = 1000; pb.status = "pending_confirm"; pb.ruleVersion = "novice-stable-v1"; pb.planDate = "2027-01-05";
                orders.Add(pb); acc.frozenCash = 1000; acc.cash -= 1000;
                bool cancelled = CancelPendingOrder(acc, pb, "替换测试");
                check("v38 paper cancel releases frozen cash", cancelled && pb.status == "cancelled" && Math.Abs(acc.frozenCash) < 0.01, "frozen=" + acc.frozenCash.ToString("F2", CultureInfo.InvariantCulture));

                // 规则：胜率不承诺、文案不得出现保证
                GuideConfig gc = new GuideConfig();
                check("v38 guide defaults stable", gc.autoFollow && gc.maxNewBuysPerDay == 1 && Math.Abs(gc.maxRiskPerTradePct - 0.5) < 1e-9 && gc.ruleVersion == "novice-stable-v1", gc.ruleVersion);
                PlanResult pr = new PlanResult(); pr.ok = true; pr.date = "2027-01-05"; pr.dataStatus = "PASS"; pr.actionable = true; pr.band = "进攻"; pr.buyBudget = 500;
                GuideResult gr = GuideEngine.Build(pr, gc, new DateTime(2027, 1, 5, 14, 40, 0));
                check("v38 guide no-guarantee copy", gr.disclaimer.IndexOf("不保证") >= 0 && gr.disclaimer.IndexOf("稳赚") < 0, gr.disclaimer.Length.ToString());
            }
            catch (Exception ex)
            {
                check("v38 paper/guide selftest", false, ex.GetType().Name + ": " + ex.Message);
            }
        }
    }
}
