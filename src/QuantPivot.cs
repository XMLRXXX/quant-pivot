using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("枢机 QuantPivot")]
[assembly: System.Reflection.AssemblyProduct("枢机 QuantPivot")]
[assembly: System.Reflection.AssemblyDescription("A股/美股/基金盯盘与量化辅助桌面看板")]
[assembly: System.Reflection.AssemblyVersion("4.3.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("4.3.0.0")]

namespace QuantPivot
{
    static class NativeMethods
    {
        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    }

    static class J
    {
        public static Dictionary<string, object> D(object o) { return o as Dictionary<string, object>; }
        public static IList L(object o) { return o as IList; }

        public static double N(object o)
        {
            if (o == null) return double.NaN;
            if (o is double) return (double)o;
            if (o is int) return (int)o;
            if (o is long) return (long)o;
            if (o is decimal) return (double)(decimal)o;
            if (o is float) return (float)o;
            double v;
            string t = Convert.ToString(o, CultureInfo.InvariantCulture);
            if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            return double.NaN;
        }

        public static string S(object o)
        {
            return o == null ? "" : Convert.ToString(o, CultureInfo.InvariantCulture);
        }

        public static double F(Dictionary<string, object> d, string key)
        {
            if (d == null) return double.NaN;
            object v;
            if (!d.TryGetValue(key, out v)) return double.NaN;
            return N(v);
        }

        public static string FS(Dictionary<string, object> d, string key)
        {
            if (d == null) return "";
            object v;
            if (!d.TryGetValue(key, out v)) return "";
            return S(v);
        }
    }

    static class Api
    {
        static readonly JavaScriptSerializer Serializer = CreateSerializer();

        static Api()
        {
            try
            {
                // .NET Framework 4.0 默认只开 TLS1.0，东财 push2ex 等主机要求 TLS1.2
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)768 | SecurityProtocolType.Tls;
                ServicePointManager.DefaultConnectionLimit = 16;
                ServicePointManager.Expect100Continue = false;
            }
            catch { }
        }

        static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer s = new JavaScriptSerializer();
            s.MaxJsonLength = 64 * 1024 * 1024;
            return s;
        }

        public static string GetText(string url, Encoding enc, string referer)
        {
            Exception last = null;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                    req.Timeout = 12000;
                    req.ReadWriteTimeout = 12000;
                    req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/122.0 Safari/537.36";
                    if (!string.IsNullOrEmpty(referer)) req.Referer = referer;
                    req.KeepAlive = false;
                    req.Accept = "*/*";
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (Stream st = resp.GetResponseStream())
                    using (StreamReader rd = new StreamReader(st, enc))
                        return rd.ReadToEnd();
                }
                catch (Exception ex)
                {
                    last = ex;
                    Thread.Sleep(300);
                }
            }
            throw last;
        }

        public static Dictionary<string, object> GetJson(string url)
        {
            string txt = GetText(url, Encoding.UTF8, "https://quote.eastmoney.com/");
            return Serializer.Deserialize<Dictionary<string, object>>(txt);
        }

        public static Dictionary<string, object> ParseJson(string txt)
        {
            return Serializer.Deserialize<Dictionary<string, object>>(txt);
        }

        public static string Serialize(object o)
        {
            return Serializer.Serialize(o);
        }

        public static T Deserialize<T>(string json)
        {
            return Serializer.Deserialize<T>(json);
        }

        public static object DeserializeAny(string json)
        {
            return Serializer.DeserializeObject(json);
        }
    }

    class HoldingConfig
    {
        public string code { get; set; }
        public string name { get; set; }
        public string group { get; set; }
        public double amount { get; set; }
        public double holdingProfit { get; set; }
        public double yesterdayPnl { get; set; }
        public string etfCode { get; set; }
        public string lookthroughCode { get; set; }
        public string etfName { get; set; }
        public string indexName { get; set; }
        public string valuationType { get; set; }
        public string valuationBoard { get; set; }
        public string valuationName { get; set; }
        public string proxyCode { get; set; }
        public string proxyLabel { get; set; }
        public string fundType { get; set; }
        public string shareClass { get; set; }
        public bool qdii { get; set; }
        public double buyFeeRate { get; set; }
        public double redeemLt7 { get; set; }
        public double redeemLt30 { get; set; }
        public double redeemLt180 { get; set; }
        public double redeemGe180 { get; set; }
        public double minBuyAmount { get; set; }
        public double maxDailyBuy { get; set; }
        public double minRedeemAmount { get; set; }
        public int lockDays { get; set; }
        public int confirmDays { get; set; }
        public bool purchasePaused { get; set; }
        public bool redeemPaused { get; set; }
        public bool exchangeTraded { get; set; }
        public double salesServiceRate { get; set; }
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

        public HoldingConfig()
        {
            code = ""; name = ""; group = ""; etfCode = ""; lookthroughCode = ""; etfName = ""; indexName = "";
            valuationType = ""; valuationBoard = ""; valuationName = ""; proxyCode = ""; proxyLabel = "";
            fundType = "other"; shareClass = ""; qdii = false;
            buyFeeRate = -1; redeemLt7 = -1; redeemLt30 = -1; redeemLt180 = -1; redeemGe180 = -1;
            minBuyAmount = 0; maxDailyBuy = 0; minRedeemAmount = 0; lockDays = 0; confirmDays = 0;
            purchasePaused = false; redeemPaused = false; exchangeTraded = false; salesServiceRate = -1;
            feeAuto = false; feeSourceNote = ""; annLimit = false; annApproxLimit = false;
            annUpdatedAt = ""; annDate = ""; annTitle = ""; annCode = ""; annNote = ""; giantRedemptionDate = "";
        }
    }

    class AppConfig
    {
        public int newsBias { get; set; }
        public string newsNote { get; set; }
        public double targetAmount { get; set; }
        public int refreshSec { get; set; }
        public bool soundEnabled { get; set; }
        public bool alertCut { get; set; }
        public bool alertAdd { get; set; }
        public bool alert1445 { get; set; }
        public bool alertBand { get; set; }
        public bool alertFund { get; set; }
        public double fundAlertPct { get; set; }
        public string holdingsBaseDate { get; set; }
        public List<HoldingConfig> holdings { get; set; }
        public List<string> customHolidays { get; set; }
        public string theme { get; set; }

        public AppConfig()
        {
            newsBias = -5;
            newsNote = "";
            targetAmount = 13000;
            refreshSec = 30;
            soundEnabled = true;
            alertCut = true;
            alertAdd = true;
            alert1445 = true;
            alertBand = true;
            alertFund = true;
            fundAlertPct = 3.0;
            holdingsBaseDate = "2026-12-30";
            holdings = new List<HoldingConfig>();
            customHolidays = new List<string>();
            theme = "system";
        }
    }

    // 通用持仓规则：估值方式、板块关键词、常见指数代理均按持仓自身名称/跟踪指数推断，不绑定任何具体基金代码。
    static class HoldingRules
    {
        public static string BoardKeyFromText(string text)
        {
            string s = text ?? "";
            if (Regex.IsMatch(s, "纳斯达克|纳指|NASDAQ", RegexOptions.IgnoreCase)) return "ndx";
            if (Regex.IsMatch(s, "黄金|贵金属")) return "gold";
            if (Regex.IsMatch(s, "稀有金属|小金属|稀土")) return "rare";
            if (Regex.IsMatch(s, "电网|电力设备|智能电网")) return "grid";
            if (Regex.IsMatch(s, "化工")) return "chem";
            if (Regex.IsMatch(s, "电子|半导体|芯片")) return "elec";
            if (Regex.IsMatch(s, "科技|人工智能|算力|软件|通信|传媒")) return "tech";
            if (Regex.IsMatch(s, "有色|工业金属|基本金属|铜|铝")) return "metal";
            return "";
        }

        public static string NormalizeBoardKey(string key)
        {
            string k = (key ?? "").Trim().ToLowerInvariant();
            if (k == "grid" || k == "metal" || k == "gold" || k == "rare" || k == "elec" || k == "chem" || k == "tech" || k == "ndx") return k;
            if (k.Contains("电网") || k.Contains("电力设备")) return "grid";
            if (k.Contains("稀有") || k.Contains("小金属") || k.Contains("稀土")) return "rare";
            if (k.Contains("黄金") || k.Contains("贵金属")) return "gold";
            if (k.Contains("纳指") || k.Contains("纳斯达克")) return "ndx";
            if (k.Contains("电子")) return "elec";
            if (k.Contains("化工")) return "chem";
            if (k.Contains("科技")) return "tech";
            if (k.Contains("有色")) return "metal";
            return "";
        }

        public static string BoardKey(HoldingConfig h)
        {
            if (h == null) return "";
            string vt = (h.valuationType ?? "").Trim().ToLowerInvariant();
            if (vt == "none") return "none";
            if (vt == "ndx") return "ndx";
            if (vt == "board")
            {
                string bk = NormalizeBoardKey(h.valuationBoard);
                if (bk.Length > 0) return bk;
                string bk2 = BoardKeyFromText((h.valuationName ?? "") + " " + (h.name ?? "") + " " + (h.indexName ?? "") + " " + (h.etfName ?? "") + " " + (h.group ?? ""));
                if (bk2.Length > 0) return bk2;
            }
            string text = (h.name ?? "") + " " + (h.indexName ?? "") + " " + (h.etfName ?? "") + " " + (h.group ?? "") + " " + (h.valuationName ?? "");
            string key = BoardKeyFromText(text);
            if (key.Length > 0) return key;
            if (!string.IsNullOrEmpty((h.etfCode ?? "").Trim())) return "etf";
            return "";
        }

        public static string BoardName(string key)
        {
            switch (key)
            {
                case "grid": return "电网设备";
                case "metal": return "有色均值";
                case "gold": return "贵金属";
                case "rare": return "小金属";
                case "ndx": return "纳指100";
                case "elec": return "电子均值";
                case "chem": return "化工均值";
                case "tech": return "科技均值";
                case "etf": return "场内ETF";
                case "none": return "不估值";
                default: return "板块估算";
            }
        }

        public static double BoardEstimate(string key, double grid, double metal, double gold, double rare, double ndxPct, double elec, double chem, double tech)
        {
            switch (key)
            {
                case "grid": return grid;
                case "metal": return metal;
                case "gold": return gold;
                case "rare": return rare;
                case "ndx": return ndxPct;
                case "elec": return elec;
                case "chem": return chem;
                case "tech": return tech;
                default: return double.NaN;
            }
        }

        public static bool IsNdxName(string text)
        {
            return Regex.IsMatch(text ?? "", "纳斯达克|纳指|NASDAQ", RegexOptions.IgnoreCase);
        }

        // 常见指数/主题 → 场内 ETF 代理（与 Android 同口径，仅按名称/跟踪指数匹配）
        // 注意：能用基金代码精确映射的基金（KnownFundProxies）优先，禁止让“红利/有色/黄金”等泛化词把不同指数配错。
        static readonly string[][] KnownFundProxies = new string[][]
        {
            new string[] { "012643", "515080", "515080 中证红利ETF（代理）" },
            new string[] { "004433", "512400", "512400 有色金属ETF（代理）" }
        };

        static readonly string[][] ProxyHints = new string[][]
        {
            new string[] { "纳斯达克100|纳指100|NASDAQ\\s*100", "513100", "513100 纳指ETF（代理）" },
            new string[] { "纳斯达克|纳指", "513100", "513100 纳指ETF（代理）" },
            new string[] { "标普500|标普", "513500", "513500 标普500ETF（代理）" },
            new string[] { "沪深300", "510300", "510300 沪深300ETF（代理）" },
            new string[] { "中证500", "510500", "510500 中证500ETF（代理）" },
            new string[] { "中证1000", "512100", "512100 中证1000ETF（代理）" },
            new string[] { "创业板", "159915", "159915 创业板ETF（代理）" },
            new string[] { "科创50", "588000", "588000 科创50ETF（代理）" },
            new string[] { "中证红利", "515080", "515080 中证红利ETF（代理）" },
            new string[] { "上证红利", "510880", "510880 上证红利ETF（代理）" },
            new string[] { "稀有金属|小金属|稀土", "159608", "159608 稀有金属ETF（代理）" },
            new string[] { "有色金属|有色", "159876", "159876 有色ETF（代理）" },
            new string[] { "黄金股|黄金产业", "159562", "159562 黄金股ETF（代理）" },
            new string[] { "黄金(?!股)|贵金属", "518880", "518880 黄金ETF（代理）" },
            new string[] { "电网|电力设备", "562720", "562720 电网设备ETF（代理）" },
            new string[] { "电子|半导体|芯片", "515260", "515260 电子ETF（代理）" },
            new string[] { "化工", "516120", "516120 化工ETF（代理）" },
            new string[] { "白酒", "512690", "512690 酒ETF（代理）" },
            new string[] { "食品饮料|消费", "159928", "159928 消费ETF（代理）" },
            new string[] { "证券|券商", "512000", "512000 券商ETF（代理）" },
            new string[] { "医药|医疗", "512010", "512010 医药ETF（代理）" },
            new string[] { "军工|国防", "512660", "512660 军工ETF（代理）" },
            new string[] { "光伏", "515790", "515790 光伏ETF（代理）" },
            new string[] { "新能源车|新能车|新能源汽车", "515030", "515030 新能源车ETF（代理）" }
        };

        public static bool TryKnownFundProxy(string fundCode, out string code, out string label)
        {
            code = ""; label = "";
            string fc = (fundCode ?? "").Trim();
            if (fc.Length == 0) return false;
            foreach (string[] p in KnownFundProxies)
            {
                if (p[0] == fc) { code = p[1]; label = p[2]; return true; }
            }
            return false;
        }

        public static bool TryProxyHint(string text, out string code, out string label)
        {
            code = ""; label = "";
            string s = text ?? "";
            foreach (string[] p in ProxyHints)
            {
                if (Regex.IsMatch(s, p[0], RegexOptions.IgnoreCase)) { code = p[1]; label = p[2]; return true; }
            }
            return false;
        }
    }

    static class FundCatalog
    {
        // 新用户默认空账本：不再内置任何个人持仓；用户可在设置/手机同步中自行添加。
        public static List<HoldingConfig> DefaultHoldings()
        {
            return new List<HoldingConfig>();
        }

        public static void Normalize(HoldingConfig h)
        {
            if (h == null) return;
            h.code = (h.code ?? "").Trim();
            h.name = (h.name ?? "").Trim();
            h.group = (h.group ?? "").Trim();
            h.etfCode = (h.etfCode ?? "").Trim();
            h.lookthroughCode = (h.lookthroughCode ?? "").Trim();
            h.etfName = (h.etfName ?? "").Trim();
            h.indexName = (h.indexName ?? "").Trim();
            h.valuationType = (h.valuationType ?? "").Trim();
            h.valuationBoard = (h.valuationBoard ?? "").Trim();
            h.valuationName = (h.valuationName ?? "").Trim();
            h.proxyCode = (h.proxyCode ?? "").Trim();
            h.proxyLabel = (h.proxyLabel ?? "").Trim();
        }
    }

    static class ConfigStore
    {
        public static string ConfigPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json"); }
        }

        public static AppConfig Load()
        {
            AppConfig cfg = null;
            bool existed = File.Exists(ConfigPath);
            try
            {
                if (existed)
                    cfg = Api.Deserialize<AppConfig>(File.ReadAllText(ConfigPath, Encoding.UTF8));
            }
            catch { cfg = null; }
            if (cfg == null) cfg = new AppConfig();
            if (cfg.newsBias < -15) cfg.newsBias = -15;
            if (cfg.newsBias > 15) cfg.newsBias = 15;
            if (cfg.targetAmount <= 0) cfg.targetAmount = 10000;
            if (cfg.refreshSec < 15) cfg.refreshSec = 15;
            if (cfg.refreshSec > 300) cfg.refreshSec = 300;
            if (cfg.fundAlertPct <= 0) cfg.fundAlertPct = 3.0;
            if (string.IsNullOrEmpty(cfg.theme)) cfg.theme = "system";
            if (cfg.theme != "light" && cfg.theme != "dark") cfg.theme = "system";
            if (cfg.holdings == null) cfg.holdings = new List<HoldingConfig>();
            if (cfg.customHolidays == null) cfg.customHolidays = new List<string>();
            cfg.customHolidays = SanitizeHolidayList(cfg.customHolidays);
            QpTradeCalendar.SetExtraClosed(cfg.customHolidays);
            foreach (HoldingConfig h in cfg.holdings) FundCatalog.Normalize(h);
            return cfg;
        }

        public static List<string> SanitizeHolidayList(List<string> src)
        {
            List<string> outp = new List<string>();
            if (src == null) return outp;
            foreach (string raw in src)
            {
                DateTime d;
                string x = (raw ?? "").Trim();
                if (!DateTime.TryParseExact(x, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) continue;
                string k = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                if (!outp.Contains(k)) outp.Add(k);
                if (outp.Count >= 120) break;
            }
            return outp;
        }

        static string Q(string s)
        {
            if (s == null) return "\"\"";
            StringBuilder sb = new StringBuilder();
            sb.Append('"');
            foreach (char c in s)
            {
                if (c == '\\') sb.Append("\\\\");
                else if (c == '"') sb.Append("\\\"");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\t') sb.Append("\\t");
                else sb.Append(c);
            }
            sb.Append('"');
            return sb.ToString();
        }

        static string B(bool v) { return v ? "true" : "false"; }
        static string D(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "0";
            return v.ToString("0.##", CultureInfo.InvariantCulture);
        }

        public static void Save(AppConfig cfg)
        {
            if (cfg == null) return;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"newsBias\": " + cfg.newsBias + ",");
            sb.AppendLine("  \"newsNote\": " + Q(cfg.newsNote ?? "") + ",");
            sb.AppendLine("  \"targetAmount\": " + D(cfg.targetAmount) + ",");
            sb.AppendLine("  \"refreshSec\": " + cfg.refreshSec + ",");
            sb.AppendLine("  \"soundEnabled\": " + B(cfg.soundEnabled) + ",");
            sb.AppendLine("  \"alertCut\": " + B(cfg.alertCut) + ",");
            sb.AppendLine("  \"alertAdd\": " + B(cfg.alertAdd) + ",");
            sb.AppendLine("  \"alert1445\": " + B(cfg.alert1445) + ",");
            sb.AppendLine("  \"alertBand\": " + B(cfg.alertBand) + ",");
            sb.AppendLine("  \"alertFund\": " + B(cfg.alertFund) + ",");
            sb.AppendLine("  \"fundAlertPct\": " + D(cfg.fundAlertPct) + ",");
            sb.AppendLine("  \"holdingsBaseDate\": " + Q(cfg.holdingsBaseDate ?? "") + ",");
            sb.AppendLine("  \"theme\": " + Q(string.IsNullOrEmpty(cfg.theme) ? "system" : cfg.theme) + ",");
            sb.Append("  \"customHolidays\": [");
            if (cfg.customHolidays != null)
            {
                for (int i = 0; i < cfg.customHolidays.Count; i++)
                {
                    if (i > 0) sb.Append(", ");
                    sb.Append(Q(cfg.customHolidays[i] ?? ""));
                }
            }
            sb.AppendLine("],");
            sb.AppendLine("  \"holdings\": [");
            for (int i = 0; i < cfg.holdings.Count; i++)
            {
                HoldingConfig h = cfg.holdings[i];
                sb.AppendLine("    {");
                sb.AppendLine("      \"code\": " + Q(h.code) + ",");
                sb.AppendLine("      \"name\": " + Q(h.name) + ",");
                sb.AppendLine("      \"group\": " + Q(h.group) + ",");
                sb.AppendLine("      \"amount\": " + D(h.amount) + ",");
                sb.AppendLine("      \"holdingProfit\": " + D(h.holdingProfit) + ",");
                sb.AppendLine("      \"yesterdayPnl\": " + D(h.yesterdayPnl) + ",");
                sb.AppendLine("      \"etfCode\": " + Q(h.etfCode ?? "") + ",");
                sb.AppendLine("      \"lookthroughCode\": " + Q(h.lookthroughCode ?? "") + ",");
                sb.AppendLine("      \"etfName\": " + Q(h.etfName ?? "") + ",");
                sb.AppendLine("      \"indexName\": " + Q(h.indexName ?? ""));
                sb.AppendLine("    }" + (i < cfg.holdings.Count - 1 ? "," : ""));
            }
            sb.AppendLine("  ]");
            sb.AppendLine("}");
            string dir = Path.GetDirectoryName(ConfigPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(ConfigPath, sb.ToString(), new UTF8Encoding(false));
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "QuantPivot";

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    if (key == null) return false;
                    return key.GetValue(RunName) != null;
                }
            }
            catch { return false; }
        }

        public static void SetAutoStart(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (key == null) return;
                    if (enabled)
                    {
                        string exe = Application.ExecutablePath;
                        key.SetValue(RunName, "\"" + exe + "\"");
                    }
                    else if (key.GetValue(RunName) != null)
                    {
                        key.DeleteValue(RunName, false);
                    }
                }
            }
            catch { }
        }
    }

    class HoldingItem
    {
        public string code { get; set; }
        public string name { get; set; }
        public double weight { get; set; }
    }

    class HoldingsEntry
    {
        public string reportDate { get; set; }
        public string fetchedDate { get; set; }
        public List<HoldingItem> items { get; set; }
        public HoldingsEntry() { reportDate = ""; fetchedDate = ""; items = new List<HoldingItem>(); }
    }

    class ThsResult
    {
        public bool ok;
        public string kind;
        public string message;
        public Dictionary<string, object> data;

        public static ThsResult Fail(string kind, string message)
        {
            ThsResult r = new ThsResult();
            r.ok = false;
            r.kind = kind;
            r.message = message ?? "";
            return r;
        }
    }

    static class ThsKeyStore
    {
        const string EnvName = "HITHINK_FINANCE_API_KEY";

        public static string KeyPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ths.key"); }
        }

        public static string GetApiKey()
        {
            try
            {
                if (File.Exists(KeyPath))
                {
                    string b64 = File.ReadAllText(KeyPath, Encoding.UTF8).Trim();
                    if (b64.Length > 0)
                    {
                        byte[] enc = Convert.FromBase64String(b64);
                        byte[] raw = ProtectedData.Unprotect(enc, null, DataProtectionScope.CurrentUser);
                        string k = Encoding.UTF8.GetString(raw).Trim();
                        if (k.Length > 0) return k;
                    }
                }
            }
            catch { }
            try
            {
                string env = Environment.GetEnvironmentVariable(EnvName);
                if (!string.IsNullOrEmpty(env)) return env.Trim();
            }
            catch { }
            return "";
        }

        public static string GetSource()
        {
            try { if (File.Exists(KeyPath) && File.ReadAllText(KeyPath, Encoding.UTF8).Trim().Length > 0) return "本机加密保存"; }
            catch { }
            try { if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(EnvName))) return "环境变量 " + EnvName; }
            catch { }
            return "未配置";
        }

        public static bool HasKey()
        {
            return GetApiKey().Length > 0;
        }

        public static string KeyStamp()
        {
            try
            {
                if (File.Exists(KeyPath)) return File.GetLastWriteTimeUtc(KeyPath).Ticks.ToString();
            }
            catch { }
            return "env";
        }

        public static void SaveApiKey(string key)
        {
            key = (key ?? "").Trim();
            if (key.Length == 0)
            {
                ClearApiKey();
                return;
            }
            byte[] raw = Encoding.UTF8.GetBytes(key);
            byte[] enc = ProtectedData.Protect(raw, null, DataProtectionScope.CurrentUser);
            File.WriteAllText(KeyPath, Convert.ToBase64String(enc), Encoding.UTF8);
        }

        public static void ClearApiKey()
        {
            try { if (File.Exists(KeyPath)) File.Delete(KeyPath); } catch { }
        }
    }

    static class ThsApi
    {
        public const string BaseUrl = "https://fuyao.aicubes.cn";

        static string ShortMsg(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\r", " ").Replace("\n", " ").Trim();
            if (s.Length > 120) s = s.Substring(0, 120);
            return s;
        }

        public static ThsResult Get(string pathAndQuery, string apiKey, int timeoutMs)
        {
            if (string.IsNullOrEmpty(apiKey)) return ThsResult.Fail("nokey", "未配置 API Key");
            string body = "";
            int status = 0;
            string netErr = "";
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(BaseUrl + pathAndQuery);
                req.Method = "GET";
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.UserAgent = "QuantPivot/2.0 Windows";
                req.Accept = "application/json";
                req.KeepAlive = false;
                req.Headers.Add("X-api-key", apiKey);
                try
                {
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (Stream st = resp.GetResponseStream())
                    using (StreamReader rd = new StreamReader(st, Encoding.UTF8))
                    {
                        status = (int)resp.StatusCode;
                        body = rd.ReadToEnd();
                    }
                }
                catch (WebException wex)
                {
                    HttpWebResponse resp = wex.Response as HttpWebResponse;
                    if (resp != null)
                    {
                        try
                        {
                            using (Stream st = resp.GetResponseStream())
                            using (StreamReader rd = new StreamReader(st, Encoding.UTF8))
                            {
                                status = (int)resp.StatusCode;
                                body = rd.ReadToEnd();
                            }
                        }
                        catch { netErr = wex.Message; }
                        finally { try { resp.Close(); } catch { } }
                    }
                    else netErr = wex.Message;
                }
            }
            catch (Exception ex)
            {
                netErr = ex.Message;
            }

            if (body.Length == 0)
                return ThsResult.Fail("network", ShortMsg(netErr.Length > 0 ? netErr : ("HTTP " + status)));

            Dictionary<string, object> env = null;
            try { env = Api.ParseJson(body); }
            catch { return ThsResult.Fail("network", "返回非 JSON（HTTP " + status + "）"); }
            if (env == null) return ThsResult.Fail("network", "返回为空（HTTP " + status + "）");

            double codeD = J.F(env, "code");
            int code = double.IsNaN(codeD) ? -1 : (int)Math.Round(codeD);
            string msg = J.FS(env, "message");
            if ((status == 200 || status == 0) && code == 0)
            {
                ThsResult ok = new ThsResult();
                ok.ok = true;
                ok.kind = "ok";
                ok.message = msg;
                ok.data = J.D(env["data"]);
                return ok;
            }

            string low = (msg ?? "").ToLowerInvariant();
            if (status == 429 || code == 4001)
            {
                if (low.Contains("daily")) return ThsResult.Fail("daily", ShortMsg(msg.Length > 0 ? msg : "daily_limited"));
                return ThsResult.Fail("rate", ShortMsg(msg.Length > 0 ? msg : "rate_limited"));
            }
            if (status == 401 || status == 403 || code == 2001 || code == 2003 || code == 2004)
                return ThsResult.Fail("auth", ShortMsg(msg.Length > 0 ? msg : ("code " + code)));
            return ThsResult.Fail("error", ShortMsg((msg.Length > 0 ? msg : "错误") + " (code " + code + (status > 0 ? ", HTTP " + status : "") + ")"));
        }
    }

    class IndexRow
    {
        public string code { get; set; }
        public string name { get; set; }
        public double price { get; set; }
        public double pct { get; set; }
        public double amount { get; set; }
        public double up { get; set; }
        public double down { get; set; }
    }

    class BoardRow
    {
        public string name { get; set; }
        public double pct { get; set; }
    }

    class FundRow
    {
        public string code { get; set; }
        public string name { get; set; }
        public string basis { get; set; }
        public double pct { get; set; }
        public double nav { get; set; }
        public double navPct { get; set; }
        public string navDate { get; set; }
        public double amount { get; set; }
        public double holdingProfit { get; set; }
        public double yesterdayPnl { get; set; }
        public string group { get; set; }
        public string etfCode { get; set; }
        public string lookthroughCode { get; set; }
        public string etfName { get; set; }
        public string indexName { get; set; }
        public double pierceWeight { get; set; }
        public string quoteKind { get; set; }

        public FundRow()
        {
            code = ""; name = ""; basis = ""; pct = double.NaN;
            nav = double.NaN; navPct = double.NaN; navDate = "";
            amount = 0; holdingProfit = 0; yesterdayPnl = 0; group = "";
            etfCode = ""; lookthroughCode = ""; etfName = ""; indexName = "";
            pierceWeight = 0; quoteKind = "";
        }
    }

    class FundNav
    {
        public double nav;
        public double pct;
        public string date;
    }

    class KRow
    {
        public string date;
        public double open, close, high, low, amount;
    }

    class QuoteSnapshot
    {
        public string time { get; set; }
        public string tradeDate { get; set; }
        public string phase { get; set; }
        public bool tradingDay { get; set; }
        public List<IndexRow> indices { get; set; }
        public double up { get; set; }
        public double down { get; set; }
        public double zt { get; set; }
        public double dt { get; set; }
        public double amount { get; set; }
        public double estAmount { get; set; }
        public double avg5Amount { get; set; }
        public double mainFlow { get; set; }
        public double shPrice { get; set; }
        public double shPct { get; set; }
        public double hs300Price { get; set; }
        public double hs300Pct { get; set; }
        public double prevLow { get; set; }
        public double ma20 { get; set; }
        public double hsMa20 { get; set; }
        public double ma60 { get; set; }
        public double hsMa60 { get; set; }
        public double ma20Prev5 { get; set; }
        public double hsMa20Prev5 { get; set; }
        public double scoreCoverage { get; set; }
        public double ndxPct { get; set; }
        public List<BoardRow> indTop { get; set; }
        public List<BoardRow> indBot { get; set; }
        public List<BoardRow> conTop { get; set; }
        public List<BoardRow> conBot { get; set; }
        public string boardSource { get; set; }
        public double pctGrid { get; set; }
        public double pctMetal { get; set; }
        public double pctGold { get; set; }
        public double pctNdx { get; set; }
        public List<FundRow> funds { get; set; }
        public int scTrend { get; set; }
        public int scVol { get; set; }
        public int scBreadth { get; set; }
        public int scMood { get; set; }
        public int scLines { get; set; }
        public int scNews { get; set; }
        public int scTotal { get; set; }
        public string band { get; set; }
        public double targetAmount { get; set; }
        public string warnings { get; set; }
        public string thsStatus { get; set; }
        public string thsDetail { get; set; }
        public int dataComplete { get; set; }
        public string dataMissing { get; set; }
        public string sourceSummary { get; set; }
        public double fundsTotal { get; set; }
        public double fundsTodayPnl { get; set; }
        public double fundsProfit { get; set; }
        public double fundsYesterdayPnl { get; set; }
        public string holdingsBaseDate { get; set; }
        // v3.7 数据层：schema 版本 / 采集时间 / 原始与标准化快照来源矩阵 / 质量报告
        public string schemaVersion { get; set; }
        public string fetchedAt { get; set; }
        public string snapshotSource { get; set; }
        public List<QpSourceTrace> dataSources { get; set; }
        public QpQualityReport quality { get; set; }

        public QuoteSnapshot()
        {
            time = "";
            tradeDate = "";
            phase = "";
            band = "";
            boardSource = "";
            warnings = "";
            thsStatus = "未配置";
            thsDetail = "";
            dataComplete = 5;
            dataMissing = "";
            sourceSummary = "";
            fundsTotal = 0; fundsTodayPnl = 0; fundsProfit = 0; fundsYesterdayPnl = 0;
            holdingsBaseDate = "";
            schemaVersion = "";
            fetchedAt = "";
            snapshotSource = "";
            dataSources = new List<QpSourceTrace>();
            quality = null;
            indices = new List<IndexRow>();
            indTop = new List<BoardRow>();
            indBot = new List<BoardRow>();
            conTop = new List<BoardRow>();
            conBot = new List<BoardRow>();
            funds = new List<FundRow>();
            up = 0; down = 0; zt = double.NaN; dt = double.NaN;
            amount = 0; estAmount = 0; avg5Amount = double.NaN; mainFlow = double.NaN;
            shPrice = double.NaN; shPct = double.NaN; hs300Price = double.NaN; hs300Pct = double.NaN;
            prevLow = double.NaN; ma20 = double.NaN; hsMa20 = double.NaN; ma60 = double.NaN; hsMa60 = double.NaN; ma20Prev5 = double.NaN; hsMa20Prev5 = double.NaN; scoreCoverage = 0; ndxPct = double.NaN;
            pctGrid = double.NaN; pctMetal = double.NaN; pctGold = double.NaN; pctNdx = double.NaN;
            scTotal = -1;
            targetAmount = 13000;
        }
    }

class Collector
    {
        const string UrlBase = "https://push2.eastmoney.com/api/qt/ulist.np/get?fltt=2&invt=2&fields=f2,f3,f4,f6,f12,f14,f104,f105,f106,f62&secids=";
        const string IndexSecids = "1.000001,0.399001,0.399006,1.000300,1.000688,0.899050";
        const string BoardSecids = "90.BK0457,90.BK1027,90.BK1287,90.BK1015,90.BK0732,90.BK1036,90.BK0459,90.BK1037,90.BK1038,90.BK1019,90.BK0538,90.BK0471,90.BK1237,90.BK0737,90.BK0448";
        const string UrlNdx = "https://push2.eastmoney.com/api/qt/stock/get?secid=100.NDX&fltt=2&invt=2&fields=f43,f58,f170";
        const string PoolBase = "https://push2ex.eastmoney.com/getTopic";
        const string PoolQuery = "?ut=7eea3edcaed734bea9cbfc24409ed989&dpt=wz.ztzt&Pageindex=0&pagesize=1&sort=";
        const string KlineBase = "https://push2his.eastmoney.com/api/qt/stock/kline/get?klt=101&fqt=1&lmt=30&end=20500101&fields1=f1,f2,f3,f4,f5,f6&fields2=f51,f52,f53,f54,f55,f56,f57,f58,f59,f60,f61&secid=";
        const string FlowBase = "https://push2.eastmoney.com/api/qt/stock/fflow/kline/get?lmt=0&klt=1&fields1=f1,f2,f3,f7&fields2=f51,f52,f53,f54,f55,f56,f57,f58,f59,f60,f61,f62,f63,f64,f65&secid=";
        const string ThsIndexCodes = "000001.SH,399001.SZ,399006.SZ,000300.SH,000688.SH,899050.BJ,399106.SZ";
        const string ThsKlineCodes = "000001.SH,399001.SZ,000300.SH";

        // ---- caches ----
        DateTime degradedUntil = DateTime.MinValue;
        QuoteSnapshot lastGood;
        string lastFetchDay = "";
        bool holdingsLoaded = false;
        Dictionary<string, HoldingsEntry> holdingsCache = new Dictionary<string, HoldingsEntry>();
        DateTime holdingsFailUntil = DateTime.MinValue;
        DateTime lookthroughAt = DateTime.MinValue;

        DateTime thsCooldownUntil = DateTime.MinValue;
        string thsLastKind = "";
        string thsLastMessage = "";
        string thsKeySeen = "";
        string thsKeyStamp = "";
        DateTime thsCalendarAt = DateTime.MinValue;
        string thsCalendarDay = "";
        HashSet<string> thsTradingDays = new HashSet<string>();
        DateTime thsNavAt = DateTime.MinValue;
        string thsNavDay = "";
        Dictionary<string, FundNav> thsNavCache = new Dictionary<string, FundNav>();

        DateTime klineAt = DateTime.MinValue;
        string klineDay = "";
        string klineSrc = "";
        bool klineCloseOk = false;
        List<KRow> shK, szK, hsK;

        DateTime poolAt = DateTime.MinValue;
        string poolDay = "";
        string poolSourceUsed = "";
        double ztCache = double.NaN, dtCache = double.NaN;
        string fbDay = "";
        double fbUpCache = double.NaN, fbDownCache = double.NaN, fbZtCache = double.NaN, fbDtCache = double.NaN;

        DateTime flowAt = DateTime.MinValue;
        double mainFlowCache = double.NaN;

        DateTime ndxAt = DateTime.MinValue;
        double ndxCache = double.NaN;

        DateTime rankAt = DateTime.MinValue;
        string rankDay = "";
        List<BoardRow> indTopCache = new List<BoardRow>(), indBotCache = new List<BoardRow>();
        List<BoardRow> conTopCache = new List<BoardRow>(), conBotCache = new List<BoardRow>();
        string boardSourceCache = "";
        List<BoardRow> sinaIndAll = new List<BoardRow>(), sinaConAll = new List<BoardRow>();

        public bool Degraded { get { return degradedUntil > DateTime.Now; } }

        static string Short(string s)
        {
            if (s == null) return "";
            s = s.Replace("\r", " ").Replace("\n", " ");
            if (s.Length > 40) s = s.Substring(0, 40);
            return s;
        }

        static QuoteSnapshot Clone(QuoteSnapshot s)
        {
            return Api.Deserialize<QuoteSnapshot>(Api.Serialize(s));
        }

        static double P(Dictionary<string, double> bp, string code)
        {
            double v;
            if (bp != null && bp.TryGetValue(code, out v)) return v;
            return double.NaN;
        }

        static double Mean(params double[] vals)
        {
            double sum = 0; int n = 0;
            foreach (double v in vals)
            {
                if (!double.IsNaN(v)) { sum += v; n++; }
            }
            return n > 0 ? sum / n : double.NaN;
        }

        public QuoteSnapshot Fetch(AppConfig cfg)
        {
            if (cfg == null) cfg = new AppConfig();
            int newsBias = cfg.newsBias;
            double targetAmount = cfg.targetAmount;
            DateTime now = DateTime.Now;
            string todayStr = now.ToString("yyyy-MM-dd");
            if (lastFetchDay != todayStr)
            {
                lastGood = null;
                lastFetchDay = todayStr;
            }
            QuoteSnapshot s = new QuoteSnapshot();
            s.targetAmount = targetAmount;
            s.holdingsBaseDate = cfg.holdingsBaseDate ?? "";
            s.time = now.ToString("HH:mm:ss");
            StringBuilder warns = new StringBuilder();

            // ---------- 0. 同花顺金融数据 API：Key 状态、交易日历 ----------
            string thsKey = ThsKeyStore.GetApiKey();
            string thsStamp = ThsKeyStore.KeyStamp();
            if (thsKey.Length > 0 && (thsKey != thsKeySeen || thsStamp != thsKeyStamp))
            {
                thsKeySeen = thsKey;
                thsKeyStamp = thsStamp;
                thsCooldownUntil = DateTime.MinValue;
                thsLastKind = "";
                thsLastMessage = "";
                thsCalendarDay = "";
                thsCalendarAt = DateTime.MinValue;
                thsNavDay = "";
                thsNavAt = DateTime.MinValue;
                thsNavCache.Clear();
            }
            string thsState = thsKey.Length == 0 ? "未配置" : (now < thsCooldownUntil ? ThsKindLabel(thsLastKind) : "待校验");
            string thsDetail = "";
            if (thsKey.Length > 0 && now >= thsCooldownUntil && (thsCalendarDay != todayStr || thsCalendarAt == DateTime.MinValue))
            {
                ThsResult cal = ThsGet(thsKey, "/api/a-share/calendar/trading-days", now, 5000);
                if (cal.ok)
                {
                    HashSet<string> days = new HashSet<string>();
                    IList items = J.L(cal.data == null ? null : cal.data["item"]);
                    if (items != null)
                    {
                        foreach (object o in items)
                        {
                            string d = J.FS(J.D(o), "date");
                            if (d.Length == 8) days.Add(d);
                        }
                    }
                    if (days.Count > 0)
                    {
                        thsTradingDays = days;
                        thsCalendarDay = todayStr;
                        thsCalendarAt = now;
                        thsState = "正常";
                        QpDataCalendar.SaveThsDays(days, todayStr);
                    }
                    else
                    {
                        thsState = "异常";
                        thsDetail = "交易日历为空";
                    }
                }
                else
                {
                    thsState = ThsKindLabel(cal.kind);
                    thsDetail = cal.message;
                }
            }

            // ---------- 1. 核心行情（指数 + 板块 一次 ulist） ----------
            Dictionary<string, double> bp = new Dictionary<string, double>();
            double shF62 = double.NaN, szF62 = double.NaN;
            bool coreOk = false;
            bool wasDegraded = degradedUntil > now;   // 降级窗口内不再去碰东财，等窗口到期再试
            if (!wasDegraded)
            {
                try
                {
                    Dictionary<string, object> j = Api.GetJson(UrlBase + IndexSecids + "," + BoardSecids);
                    Dictionary<string, object> data = J.D(j["data"]);
                    IList diff = J.L(data["diff"]);
                    foreach (object o in diff)
                    {
                        Dictionary<string, object> d = J.D(o);
                        string code = J.FS(d, "f12");
                        string name = J.FS(d, "f14").Replace(" ", "");
                        if (name.Length == 0) continue;
                        if (code.StartsWith("BK"))
                        {
                            bp[code] = J.F(d, "f3");
                            continue;
                        }
                        IndexRow r = new IndexRow();
                        r.code = code;
                        r.name = name;
                        r.price = J.F(d, "f2");
                        r.pct = J.F(d, "f3");
                        r.amount = J.F(d, "f6") / 1e8;
                        r.up = J.F(d, "f104");
                        r.down = J.F(d, "f105");
                        s.indices.Add(r);
                        if (code == "000001") shF62 = J.F(d, "f62");
                        if (code == "399001") szF62 = J.F(d, "f62");
                    }
                    coreOk = s.indices.Count > 0;
                }
                catch (Exception ex) { warns.Append("行情:" + Short(ex.Message) + "; "); }
            }

            // 同花顺指数快照：既做影子校验，也在东财失败时兜底
            List<IndexRow> thsIndices = null;
            bool thsIndexOk = false;
            if (thsKey.Length > 0 && now >= thsCooldownUntil)
            {
                ThsResult ir = ThsGet(thsKey, "/api/a-share-index/prices/snapshot?thscodes=" + Uri.EscapeDataString(ThsIndexCodes), now, 5000);
                if (ir.ok)
                {
                    thsIndices = ParseThsIndices(ir.data);
                    if (thsIndices.Count >= 6)
                    {
                        thsIndexOk = true;
                        thsState = "正常";
                        int nDisp = 0;
                        foreach (IndexRow ti in thsIndices) { if (ti.code != "399106") nDisp++; }
                        thsDetail = "指数" + nDisp + "项";
                    }
                    else
                    {
                        thsState = "异常";
                        thsDetail = "指数返回不足";
                    }
                }
                else
                {
                    thsState = ThsKindLabel(ir.kind);
                    thsDetail = ir.message;
                }
            }

            bool degraded = !coreOk;
            bool thsFallbackUsed = false;
            bool tencentFallbackUsed = false;
            string indexUsed = "东方财富指数";
            if (degraded)
            {
                if (!wasDegraded) degradedUntil = now.AddSeconds(90);
                // 腾讯指数兜底：稳定提供上证/深成/创业板/沪深300/科创50/北证50 与两市成交额
                if (TryTencentIndices(s))
                {
                    tencentFallbackUsed = true;
                    indexUsed = "腾讯行情";
                    thsDetail = "指数=腾讯兜底";
                }
                else if (thsIndexOk && thsKey.Length > 0)
                {
                    // 同花顺兜底指数（6个展示指数 + 深证综指算两市成交额）
                    List<IndexRow> display = new List<IndexRow>();
                    double shAmt = 0, szCompAmt = 0, szIdxAmt = 0;
                    foreach (IndexRow r in thsIndices)
                    {
                        if (r.code == "399106") { szCompAmt = r.amount; continue; }
                        if (r.code == "399001") szIdxAmt = r.amount;
                        if (r.code == "399001" || r.code == "399006" || r.code == "000688" || r.code == "899050" || r.code == "000300" || r.code == "000001")
                            display.Add(r);
                    }
                    if (display.Count >= 3)
                    {
                        s.indices = display;
                        foreach (IndexRow r in display)
                        {
                            if (r.code == "000001") { s.shPrice = r.price; s.shPct = r.pct; shAmt = r.amount; }
                            else if (r.code == "000300") { s.hs300Price = r.price; s.hs300Pct = r.pct; }
                        }
                        if (shAmt > 0 && szCompAmt > 0) s.amount = shAmt + szCompAmt;
                        else if (shAmt > 0 && szIdxAmt > 0) s.amount = shAmt + szIdxAmt;
                        thsFallbackUsed = true;
                        indexUsed = "同花顺行情";
                        thsDetail = "指数兜底";
                    }
                }
                if (!thsFallbackUsed && !tencentFallbackUsed)
                {
                    bool sinaOk = TrySinaIndices(s);
                    if (!sinaOk)
                    {
                        if (lastGood != null)
                        {
                            QuoteSnapshot c = Clone(lastGood);
                            c.warnings = "行情接口限流/异常（自动重试），当前显示 " + lastGood.time + " 的快照";
                            c.thsStatus = thsState;
                            c.thsDetail = thsDetail;
                            c.quality = null;   // 回退到旧快照时强制 DataGate 按原始告警重新判定
                            return c;
                        }
                        s.phase = "无数据";
                        s.warnings = warns.ToString();
                        s.thsStatus = thsState;
                        s.thsDetail = thsDetail;
                        QpDataQuality.FinalizeSnapshot(s, now, "无数据", "", "");
                        return s;
                    }
                    indexUsed = "新浪行情";
                }
                if (lastGood != null && (lastGood.tradeDate == todayStr || lastGood.tradeDate == s.tradeDate))
                {
                    s.up = lastGood.up;
                    s.down = lastGood.down;
                }
                if (s.tradeDate.Length == 0 && now.DayOfWeek != DayOfWeek.Saturday && now.DayOfWeek != DayOfWeek.Sunday) s.tradeDate = todayStr;
            }
            else
            {
                degradedUntil = DateTime.MinValue;
                foreach (IndexRow r in s.indices)
                {
                    if (r.code == "000001") { s.shPrice = r.price; s.shPct = r.pct; s.up += r.up; s.down += r.down; s.amount += r.amount; }
                    else if (r.code == "399001") { s.up += r.up; s.down += r.down; s.amount += r.amount; }
                    else if (r.code == "000300") { s.hs300Price = r.price; s.hs300Pct = r.pct; }
                }
                if (thsIndexOk) WriteThsCompare(s, thsIndices, todayStr);
            }

            // ---------- 2. 主力净流入：ulist f62 优先，否则 fflow（缓存 120s） ----------
            if (!double.IsNaN(shF62) && !double.IsNaN(szF62))
            {
                s.mainFlow = (shF62 + szF62) / 1e8;
            }
            else
            {
                if (!degraded && (double.IsNaN(mainFlowCache) || (now - flowAt).TotalSeconds > 120))
                {
                    try
                    {
                        double a = FetchMainFlow("1.000001");
                        Thread.Sleep(100);
                        double b = FetchMainFlow("0.399001");
                        mainFlowCache = (a + b) / 1e8;
                        flowAt = now;
                    }
                    catch (Exception ex) { warns.Append("资金流:" + Short(ex.Message) + "; "); }
                }
                s.mainFlow = mainFlowCache;
            }

            // ---------- 3. K线缓存：开盘后每天取一次，15:00 后补取一次收盘 ----------
            bool morningOk = now.TimeOfDay >= new TimeSpan(9, 35, 0);
            bool afterClose = now.TimeOfDay >= new TimeSpan(15, 1, 0);
            bool needK = false;
            if (shK == null || shK.Count < 21 || hsK == null || hsK.Count < 21) needK = true;
            if (morningOk && klineDay != todayStr) needK = true;
            if (afterClose && !klineCloseOk) needK = true;
            if (!degraded && (klineSrc == "sina" || klineSrc == "ths")) needK = true;   // 东财恢复后补一次正式K线（带成交额）
            if (needK && (now - klineAt).TotalSeconds >= 60)
            {
                klineAt = now;
                bool kOk = false;
                if (!degraded)
                {
                    try
                    {
                        shK = FetchKline("1.000001");
                        Thread.Sleep(120);
                        szK = FetchKline("0.399001");
                        Thread.Sleep(120);
                        hsK = FetchKline("1.000300");
                        klineSrc = "em";
                        klineDay = todayStr;
                        if (afterClose) klineCloseOk = true;
                        kOk = true;
                    }
                    catch (Exception ex) { warns.Append("K线:" + Short(ex.Message) + "; "); }
                }
                if (!kOk && thsKey.Length > 0 && now >= thsCooldownUntil)
                {
                    try
                    {
                        List<KRow> tsh, tsz, ths;
                        if (FetchThsKlineBatch(thsKey, now, out tsh, out tsz, out ths))
                        {
                            shK = tsh; szK = tsz; hsK = ths;
                            klineSrc = "ths";
                            klineDay = todayStr;
                            if (afterClose) klineCloseOk = true;
                            kOk = true;
                        }
                    }
                    catch (Exception ex) { warns.Append("同花顺K:" + Short(ex.Message) + "; "); }
                }
                if (!kOk)
                {
                    try
                    {
                        shK = FetchSinaKline("sh000001");
                        Thread.Sleep(120);
                        szK = FetchSinaKline("sz399001");
                        Thread.Sleep(120);
                        hsK = FetchSinaKline("sh000300");
                        klineSrc = "sina";
                        klineDay = todayStr;
                        if (afterClose) klineCloseOk = true;
                        kOk = true;
                    }
                    catch (Exception ex) { warns.Append("新浪K:" + Short(ex.Message) + "; "); }
                }
                if (!kOk)
                {
                    try
                    {
                        List<KRow> tsh, tsz, ths;
                        if (TushareStore.LoadFallbackKlines(out tsh, out tsz, out ths))
                        {
                            shK = tsh; szK = tsz; hsK = ths;
                            klineSrc = "tushare";
                            klineDay = todayStr;
                            if (afterClose) klineCloseOk = true;
                            kOk = true;
                            warns.Append("K线:Tushare缓存; ");
                        }
                    }
                    catch (Exception ex) { warns.Append("Tushare K:" + Short(ex.Message) + "; "); }
                }
            }

            int refIdx = -1;
            if (shK != null && shK.Count >= 21)
            {
                refIdx = shK.Count - 1;
                if (shK[refIdx].date == todayStr && now.TimeOfDay < new TimeSpan(9, 30, 0) && refIdx >= 21) refIdx = refIdx - 1;
                s.tradeDate = shK[refIdx].date;
                s.prevLow = shK[refIdx - 1].low;
                double sum = 0;
                for (int i = refIdx - 19; i <= refIdx; i++) sum += shK[i].close;
                s.ma20 = sum / 20.0;
                if (refIdx >= 59)
                {
                    double s60 = 0;
                    for (int i = refIdx - 59; i <= refIdx; i++) s60 += shK[i].close;
                    s.ma60 = s60 / 60.0;
                }
                if (refIdx >= 24)
                {
                    double s20p = 0;
                    for (int i = refIdx - 24; i <= refIdx - 5; i++) s20p += shK[i].close;
                    s.ma20Prev5 = s20p / 20.0;
                }
            }
            else if (shK != null && shK.Count > 0)
            {
                s.tradeDate = shK[shK.Count - 1].date;
            }

            if (hsK != null && hsK.Count >= 20)
            {
                int hi = hsK.Count - 1;
                if (hsK[hi].date == todayStr && now.TimeOfDay < new TimeSpan(9, 30, 0) && hi >= 20) hi = hi - 1;
                double sum = 0;
                for (int i = hi - 19; i <= hi; i++) sum += hsK[i].close;
                s.hsMa20 = sum / 20.0;
                if (hi >= 59)
                {
                    double h60 = 0;
                    for (int i = hi - 59; i <= hi; i++) h60 += hsK[i].close;
                    s.hsMa60 = h60 / 60.0;
                }
                if (hi >= 24)
                {
                    double h20p = 0;
                    for (int i = hi - 24; i <= hi - 5; i++) h20p += hsK[i].close;
                    s.hsMa20Prev5 = h20p / 20.0;
                }
            }

            if ((klineSrc == "em" || klineSrc == "ths" || klineSrc == "tushare") && shK != null && szK != null && shK.Count >= 7 && szK.Count >= 7 && refIdx >= 6)
            {
                Dictionary<string, double> szAmt = new Dictionary<string, double>();
                foreach (KRow r in szK) szAmt[r.date] = r.amount;
                double tot = 0; int cnt = 0;
                for (int i = refIdx - 5; i <= refIdx - 1; i++)
                {
                    double a;
                    if (szAmt.TryGetValue(shK[i].date, out a)) { tot += (shK[i].amount + a) / 1e8; cnt++; }
                }
                if (cnt > 0) s.avg5Amount = tot / cnt;
            }

            if (thsTradingDays.Count > 0)
            {
                s.tradingDay = thsTradingDays.Contains(now.ToString("yyyyMMdd"));
                if (s.tradingDay && now.TimeOfDay >= new TimeSpan(9, 30, 0)) s.tradeDate = todayStr;
            }
            else
            {
                s.tradingDay = (s.tradeDate == todayStr);
            }
            string phase = PhaseOf(now);
            if (!s.tradingDay && phase == "交易中") phase = "休市";
            if (!s.tradingDay && phase == "已收盘") phase = "休市";
            s.phase = phase;

            // ---------- 4. 涨停/跌停池 + 涨跌分布（缓存 120s；push2ex 可用，弥补 ulist 限流） ----------
            if (s.tradeDate.Length == 10)
            {
                bool needPool = poolDay != s.tradeDate || (now - poolAt).TotalSeconds > 120 || fbDay != s.tradeDate;
                if (needPool)
                {
                    string dp = s.tradeDate.Replace("-", "");
                    double z = double.NaN, d = double.NaN;
                    bool ok1 = false, ok2 = false, fbOk = false;
                    try
                    {
                        Dictionary<string, object> j = Api.GetJson(PoolBase + "ZTPool" + PoolQuery + "fbt%3Aasc&date=" + dp);
                        z = J.F(J.D(j["data"]), "tc");
                        ok1 = !double.IsNaN(z);
                    }
                    catch (Exception ex) { warns.Append("涨停池:" + Short(ex.Message) + "; "); }
                    Thread.Sleep(80);
                    try
                    {
                        Dictionary<string, object> j = Api.GetJson(PoolBase + "DTPool" + PoolQuery + "fund%3Aasc&date=" + dp);
                        d = J.F(J.D(j["data"]), "tc");
                        ok2 = !double.IsNaN(d);
                    }
                    catch (Exception ex) { warns.Append("跌停池:" + Short(ex.Message) + "; "); }
                    Thread.Sleep(80);
                    try
                    {
                        Dictionary<string, object> j = Api.GetJson(PoolBase + "ZDFenBu?ut=7eea3edcaed734bea9cbfc24409ed989&dpt=wz.ztzt&date=" + dp);
                        IList arr = J.L(J.D(j["data"])["fenbu"]);
                        if (arr != null && arr.Count > 0)
                        {
                            double up = 0, down = 0, fz = double.NaN, fd = double.NaN;
                            foreach (object o in arr)
                            {
                                Dictionary<string, object> dct = J.D(o);
                                if (dct == null) continue;
                                foreach (KeyValuePair<string, object> kv in dct)
                                {
                                    int k;
                                    if (!int.TryParse(kv.Key, out k)) continue;
                                    double cnt = J.F(dct, kv.Key);
                                    if (double.IsNaN(cnt)) continue;
                                    if (k > 0) up += cnt;
                                    else if (k < 0) down += cnt;
                                    if (k == 11) fz = cnt;
                                    if (k == -11) fd = cnt;
                                }
                            }
                            if (up + down > 0)
                            {
                                fbUpCache = up; fbDownCache = down; fbZtCache = fz; fbDtCache = fd;
                                fbDay = s.tradeDate; fbOk = true;
                            }
                        }
                    }
                    catch (Exception ex) { warns.Append("涨跌分布:" + Short(ex.Message) + "; "); }
                    if (ok1) ztCache = z;
                    if (ok2) dtCache = d;
                    if ((ok1 || fbOk) && (ok2 || fbOk))
                    {
                        if (ok1 && ok2) { poolAt = now; poolDay = s.tradeDate; poolSourceUsed = "东方财富涨跌停池"; }
                        else if (fbOk) poolSourceUsed = "东财涨跌分布(兜底)";
                        else poolSourceUsed = "东方财富(部分)";
                    }
                }
                s.zt = ztCache;
                s.dt = dtCache;
                if (fbDay == s.tradeDate)
                {
                    s.up = fbUpCache;
                    s.down = fbDownCache;
                    if (double.IsNaN(s.zt)) s.zt = fbZtCache;
                    if (double.IsNaN(s.dt)) s.dt = fbDtCache;
                }
            }

            // ---------- 5. 纳指100（新浪 gb_ndx，缓存 300s；东财 100.NDX 实际返回的是纳斯达克综合，已弃用） ----------
            if (double.IsNaN(ndxCache) || (now - ndxAt).TotalSeconds > 300)
            {
                try
                {
                    double v = FetchNdxPctSina();
                    if (!double.IsNaN(v)) { ndxCache = v; ndxAt = now; }
                }
                catch (Exception ex) { warns.Append("纳指:" + Short(ex.Message) + "; "); }
            }
            s.ndxPct = ndxCache;

            // ---------- 6. 四条线 & 11只基金估算 ----------
            s.pctGrid = P(bp, "BK0457");
            s.pctMetal = Mean(P(bp, "BK1027"), P(bp, "BK1287"), P(bp, "BK1015"));
            s.pctGold = P(bp, "BK0732");
            s.pctNdx = s.ndxPct;
            s.funds = BuildFundsFromConfig(cfg, s.pctGrid, s.pctMetal, s.pctGold, P(bp, "BK1027"), s.ndxPct,
                Mean(P(bp, "BK1036"), P(bp, "BK0459"), P(bp, "BK1037"), P(bp, "BK1038")),
                Mean(P(bp, "BK1019"), P(bp, "BK0538"), P(bp, "BK0471")),
                Mean(P(bp, "BK1036"), P(bp, "BK1237"), P(bp, "BK0737"), P(bp, "BK0448")));
            if (thsKey.Length > 0 && now >= thsCooldownUntil && now.TimeOfDay >= new TimeSpan(19, 30, 0)
                && (thsNavDay != todayStr || thsNavAt == DateTime.MinValue))
            {
                ThsResult navRes = FetchThsNav(thsKey, now, s.funds);
                if (navRes.ok) { thsNavDay = todayStr; thsNavAt = now; }
                else
                {
                    thsState = ThsKindLabel(navRes.kind);
                    thsDetail = navRes.message;
                }
            }
            // ---------- 7. 行业/概念榜（缓存 300s；东财优先，新浪兜底） ----------
            if (rankAt == DateTime.MinValue || rankDay != todayStr || (now - rankAt).TotalSeconds > 300)
            {
                List<BoardRow> it = new List<BoardRow>(), ib = new List<BoardRow>();
                List<BoardRow> ct = new List<BoardRow>(), cb = new List<BoardRow>();
                string src = "";
                bool em1 = !degraded && TryEastmoneyBoards("m:90+t:2", it, ib);
                if (em1)
                {
                    Thread.Sleep(100);
                    bool em2 = TryEastmoneyBoards("m:90+t:3", ct, cb);
                    if (em2) src = "东财";
                }
                if (src.Length == 0)
                {
                    try
                    {
                        Thread.Sleep(100);
                        SinaRank(out it, out ib, out ct, out cb);
                        src = "新浪";
                    }
                    catch (Exception ex)
                    {
                        warns.Append("板块榜:" + Short(ex.Message) + "; ");
                    }
                }
                if (src.Length > 0)
                {
                    indTopCache = it; indBotCache = ib; conTopCache = ct; conBotCache = cb; boardSourceCache = src;
                    rankAt = now; rankDay = todayStr;
                }
            }
            s.indTop = indTopCache; s.indBot = indBotCache; s.conTop = conTopCache; s.conBot = conBotCache;
            s.boardSource = boardSourceCache;

            if (degraded)
            {
                // 东财板块行情取不到：先用新浪行业/概念做近似映射，再不行就沿用上一份快照
                bool mapped = TrySinaSectorFallback(s, cfg);
                if (!mapped && lastGood != null)
                {
                    s.pctGrid = lastGood.pctGrid;
                    s.pctMetal = lastGood.pctMetal;
                    s.pctGold = lastGood.pctGold;
                    s.pctNdx = lastGood.pctNdx;
                    s.funds = BuildFundsFromConfig(cfg, s.pctGrid, s.pctMetal, s.pctGold, s.pctMetal, s.pctNdx, double.NaN, double.NaN, double.NaN);
                }
            }
            // 销售平台持仓：优先按前十大持仓股票实时加权；覆盖率不足用对应场内 ETF；QDII 用纳指100
            ApplyLookthrough(s, cfg, now, warns);
            ApplyThsNav(s);

            // ---------- 8. 量能预估 & 打分卡 v2 ----------
            double est = s.amount;
            if (s.tradingDay)
            {
                int el = ElapsedTradingMinutes(now);
                if (el >= 240) est = s.amount;
                else if (el > 0) est = s.amount * 240.0 / el;
                else est = s.amount;   // 开盘前显示上一交易日实际成交额，不显示 0
            }
            s.estAmount = est;

            int missingCount = 0;
            List<string> missingNames = new List<string>();
            double availWeight = 0, earned = 0;
            // 五维连续评分（0–1 连续分，按可用权重归一）；缺失维度不送中间分，只压低覆盖率
            double trendEarned = 0, volEarned = 0, breadthEarned = 0, moodEarned = 0, linesEarned = 0;
            if (!double.IsNaN(s.ma20) && !double.IsNaN(s.hsMa20) && !double.IsNaN(s.shPrice) && !double.IsNaN(s.hs300Price) && s.ma20 > 0 && s.hsMa20 > 0)
            {
                availWeight += 25.0;
                double shAbove = s.shPrice > s.ma20 ? 0.5 : 0.0;
                double shSlope = (!double.IsNaN(s.ma20Prev5) && s.ma20 >= s.ma20Prev5 * 0.998) ? 0.25 : 0.0;
                double shExt = Math.Max(0.0, Math.Min(0.25, ((s.shPrice / s.ma20 - 1.0) / 0.03) * 0.25));
                double hsAbove = s.hs300Price > s.hsMa20 ? 0.5 : 0.0;
                double hsSlope = (!double.IsNaN(s.hsMa20Prev5) && s.hsMa20 >= s.hsMa20Prev5 * 0.998) ? 0.25 : 0.0;
                double hsExt = Math.Max(0.0, Math.Min(0.25, ((s.hs300Price / s.hsMa20 - 1.0) / 0.03) * 0.25));
                double shScore = Math.Max(0.0, Math.Min(1.0, shAbove + shSlope + shExt));
                double hsScore = Math.Max(0.0, Math.Min(1.0, hsAbove + hsSlope + hsExt));
                trendEarned = (shScore + hsScore) / 2.0 * 25.0;
                earned += trendEarned;
            }
            else { missingCount++; missingNames.Add("趋势"); }

            bool volOk = false; double volRatio = 0;
            if (!double.IsNaN(s.avg5Amount) && s.avg5Amount > 0 && est > 0) { volRatio = est / s.avg5Amount; volOk = true; }
            else if (est > 0 && s.targetAmount > 0) { volRatio = est / s.targetAmount; volOk = true; }
            if (volOk)
            {
                availWeight += 25.0;
                double volNorm = Math.Max(0.0, Math.Min(1.0, (volRatio - 0.90) / 0.20));
                volEarned = volNorm * 25.0;
                earned += volEarned;
            }
            else { missingCount++; missingNames.Add("量能"); }

            double totB = s.up + s.down;
            double upRatio = totB > 0 ? s.up / totB : double.NaN;
            if (!double.IsNaN(upRatio))
            {
                availWeight += 20.0;
                double bNorm = Math.Max(0.0, Math.Min(1.0, (upRatio - 0.30) / 0.40));
                breadthEarned = bNorm * 20.0;
                earned += breadthEarned;
            }
            else { missingCount++; missingNames.Add("赚钱"); }

            if (!double.IsNaN(s.zt) && !double.IsNaN(s.dt))
            {
                availWeight += 15.0;
                double ztNorm = Math.Max(0.0, Math.Min(1.0, s.zt / 60.0));
                double dtNorm = 1.0 - Math.Max(0.0, Math.Min(1.0, s.dt / 20.0));
                moodEarned = (0.60 * ztNorm + 0.40 * dtNorm) * 15.0;
                earned += moodEarned;
            }
            else { missingCount++; missingNames.Add("情绪"); }

            int validLines = 0, upLines = 0; double magSum = 0;
            if (!double.IsNaN(s.pctGrid)) { validLines++; if (s.pctGrid > 0) upLines++; magSum += Math.Max(-2.0, Math.Min(2.0, s.pctGrid)); }
            if (!double.IsNaN(s.pctMetal)) { validLines++; if (s.pctMetal > 0) upLines++; magSum += Math.Max(-2.0, Math.Min(2.0, s.pctMetal)); }
            if (!double.IsNaN(s.pctGold)) { validLines++; if (s.pctGold > 0) upLines++; magSum += Math.Max(-2.0, Math.Min(2.0, s.pctGold)); }
            if (!double.IsNaN(s.pctNdx)) { validLines++; if (s.pctNdx > 0) upLines++; magSum += Math.Max(-2.0, Math.Min(2.0, s.pctNdx)); }
            if (validLines > 0)
            {
                double wLines = 15.0 * validLines / 4.0;
                availWeight += wLines;
                double upFrac = upLines / (double)validLines;
                double avgMag = (magSum / validLines) / 2.0; // -1..1
                double magNorm = Math.Max(0.0, Math.Min(1.0, avgMag * 0.5 + 0.5));
                double linesNorm = Math.Max(0.0, Math.Min(1.0, 0.60 * upFrac + 0.40 * magNorm));
                linesEarned = linesNorm * wLines;
                earned += linesEarned;
            }
            if (validLines < 4) { missingCount++; missingNames.Add("四线"); }

            double coveragePct = Math.Max(0.0, Math.Min(100.0, availWeight / 85.0 * 100.0));
            double baseScore = availWeight > 0 ? earned / availWeight * 100.0 : 0.0;
            double totalScore = Math.Max(0.0, Math.Min(100.0, baseScore + newsBias));
            int trend = (int)Math.Round(trendEarned, MidpointRounding.AwayFromZero);
            int vol = (int)Math.Round(volEarned, MidpointRounding.AwayFromZero);
            int breadth = (int)Math.Round(breadthEarned, MidpointRounding.AwayFromZero);
            int mood = (int)Math.Round(moodEarned, MidpointRounding.AwayFromZero);
            int lines = (int)Math.Round(linesEarned, MidpointRounding.AwayFromZero);
            s.scTrend = trend; s.scVol = vol; s.scBreadth = breadth; s.scMood = mood; s.scLines = lines; s.scNews = newsBias;
            s.scoreCoverage = Math.Round(coveragePct, 1);
            s.scTotal = (int)Math.Round(totalScore, MidpointRounding.AwayFromZero);
            // 趋势总闸：沪深300收盘<MA60 且 MA20 下行 → 档位最高中性；评分<50 → 防守
            bool trendGateBlock = false;
            if (!double.IsNaN(s.hs300Price) && !double.IsNaN(s.hsMa60) && !double.IsNaN(s.hsMa20) && !double.IsNaN(s.hsMa20Prev5))
            {
                bool below60 = s.hs300Price < s.hsMa60;
                bool ma20Down = s.hsMa20 < s.hsMa20Prev5 * 0.998;
                trendGateBlock = below60 && ma20Down;
            }
            string rawBandScore = totalScore >= 70.0 ? "进攻" : (totalScore >= 50.0 ? "中性" : "防守");
            if (trendGateBlock && rawBandScore == "进攻") rawBandScore = "中性";
            if (coveragePct < 60.0 && rawBandScore == "进攻") rawBandScore = "中性";
            if (coveragePct < 40.0 || totalScore < 50.0) rawBandScore = "防守";
            s.band = rawBandScore;
            s.dataComplete = Math.Max(0, 5 - missingCount);
            s.dataMissing = string.Join("、", missingNames.ToArray());

            if (degraded)
            {
                s.sourceSummary = tencentFallbackUsed ? "腾讯/新浪" : (thsFallbackUsed ? "同花顺/新浪" : "新浪实时/新浪行业");
                s.warnings = tencentFallbackUsed ? "东财限流：指数=腾讯兜底，板块=新浪行业映射(近似)" : (thsFallbackUsed ? "东财限流：指数=同花顺，板块=新浪行业映射(近似)" : "东财限流：指数=新浪实时，板块=新浪行业映射(近似)");
            }
            else
            {
                s.sourceSummary = "东财/新浪";
                s.warnings = warns.ToString();
            }
            s.thsStatus = thsState;
            s.thsDetail = thsDetail;
            QpPitStore.SaveRaw(s, now);
            QpDataQuality.FinalizeSnapshot(s, now, indexUsed, klineSrc, poolSourceUsed);
            lastGood = Clone(s);
            return s;
        }

        public void ResetThsState()
        {
            thsKeySeen = "";
            thsCooldownUntil = DateTime.MinValue;
            thsLastKind = "";
            thsLastMessage = "";
            thsCalendarDay = "";
            thsCalendarAt = DateTime.MinValue;
            thsNavDay = "";
            thsNavAt = DateTime.MinValue;
            thsNavCache.Clear();
        }

        ThsResult ThsGet(string key, string pathAndQuery, DateTime now, int timeoutMs)
        {
            if (key.Length == 0) return ThsResult.Fail("nokey", "未配置 API Key");
            if (now < thsCooldownUntil)
                return ThsResult.Fail(thsLastKind.Length > 0 ? thsLastKind : "rate", thsLastMessage);
            ThsResult r = ThsApi.Get(pathAndQuery, key, timeoutMs);
            if (!r.ok)
            {
                if (r.kind == "rate") thsCooldownUntil = now.AddSeconds(60);
                else if (r.kind == "daily") thsCooldownUntil = now.Date.AddDays(1).AddMinutes(5);
                else if (r.kind == "auth") thsCooldownUntil = now.AddMinutes(10);
                else thsCooldownUntil = now.AddSeconds(30);
                thsLastKind = r.kind;
                thsLastMessage = r.message;
            }
            else
            {
                thsLastKind = "";
                thsLastMessage = "";
            }
            return r;
        }

        static string ThsKindLabel(string kind)
        {
            if (kind == "nokey") return "未配置";
            if (kind == "rate") return "限流";
            if (kind == "daily") return "额度用完";
            if (kind == "auth") return "Key无效";
            if (kind == "cooldown") return "冷却";
            if (kind == "network") return "网络异常";
            return "异常";
        }

        static long ToUnixMsBjt(DateTime localBjt)
        {
            DateTime utc = DateTime.SpecifyKind(localBjt, DateTimeKind.Utc).AddHours(-8);
            return (long)(utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        }

        static string DateFromMsBjt(double ms)
        {
            if (double.IsNaN(ms) || ms <= 0) return "";
            DateTime utc = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(ms);
            return utc.AddHours(8).ToString("yyyy-MM-dd");
        }

        static List<IndexRow> ParseThsIndices(Dictionary<string, object> data)
        {
            List<IndexRow> list = new List<IndexRow>();
            if (data == null) return list;
            Dictionary<string, IndexRow> map = new Dictionary<string, IndexRow>();
            IList items = J.L(data["item"]);
            if (items == null) return list;
            foreach (object o in items)
            {
                Dictionary<string, object> d = J.D(o);
                string full = J.FS(d, "thscode").ToUpperInvariant();
                int dot = full.IndexOf('.');
                // 同花顺对部分指数返回内部 ticker（如 1A0001/1B0300），统一从 thscode 取六位代码
                string code = dot > 0 ? full.Substring(0, dot) : J.FS(d, "ticker");
                string name = code;
                if (full == "000001.SH") name = "上证指数";
                else if (full == "399001.SZ") name = "深证成指";
                else if (full == "399006.SZ") name = "创业板指";
                else if (full == "000300.SH") name = "沪深300";
                else if (full == "000688.SH") name = "科创50";
                else if (full == "899050.BJ") name = "北证50";
                else if (full == "399106.SZ") name = "深证综指";
                IndexRow r = new IndexRow();
                r.code = code;
                r.name = name;
                r.price = J.F(d, "last_price");
                r.pct = J.F(d, "price_change_ratio_pct");
                r.amount = J.F(d, "turnover") / 1e8;
                map[code] = r;
            }
            string[] order = new string[] { "000001", "399001", "399006", "000300", "000688", "899050", "399106" };
            foreach (string c in order)
            {
                IndexRow r;
                if (map.TryGetValue(c, out r)) list.Add(r);
            }
            return list;
        }

        void WriteThsCompare(QuoteSnapshot s, List<IndexRow> ths, string todayStr)
        {
            try
            {
                Directory.CreateDirectory(Path.Combine(Store.DataRoot, todayStr));
                string path = Path.Combine(Path.Combine(Store.DataRoot, todayStr), "ths_compare.csv");
                bool isNew = !File.Exists(path);
                StringBuilder sb = new StringBuilder();
                if (isNew) sb.AppendLine("time,code,em_price,ths_price,price_diff,em_pct,ths_pct,pct_diff,em_amt_yi,ths_amt_yi,amt_diff_yi");
                Dictionary<string, IndexRow> em = new Dictionary<string, IndexRow>();
                foreach (IndexRow r in s.indices) em[r.code] = r;
                foreach (IndexRow t in ths)
                {
                    IndexRow e;
                    if (!em.TryGetValue(t.code, out e)) continue;
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "{0},{1},{2:0.####},{3:0.####},{4:0.####},{5:0.####},{6:0.####},{7:0.####},{8:0.##},{9:0.##},{10:0.##}",
                        s.time, t.code, e.price, t.price, t.price - e.price, e.pct, t.pct, t.pct - e.pct,
                        e.amount, t.amount, t.amount - e.amount));
                }
                File.AppendAllText(path, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        bool FetchThsKlineBatch(string key, DateTime now, out List<KRow> sh, out List<KRow> sz, out List<KRow> hs)
        {
            sh = null; sz = null; hs = null;
            long startMs = ToUnixMsBjt(now.Date.AddDays(-70));
            long endMs = ToUnixMsBjt(now.Date.AddDays(1));
            string url = "/api/a-share-index/prices/historical-batch?thscodes=" + Uri.EscapeDataString(ThsKlineCodes)
                + "&interval=1d&start=" + startMs + "&end=" + endMs;
            ThsResult r = ThsGet(key, url, now, 8000);
            if (!r.ok) return false;
            if (r.data == null) return false;
            IList groups = J.L(r.data["item"]);
            if (groups == null) return false;
            foreach (object go in groups)
            {
                Dictionary<string, object> g = J.D(go);
                string code = J.FS(g, "thscode").ToUpperInvariant();
                IList items = J.L(g["item"]);
                List<KRow> rows = new List<KRow>();
                if (items != null)
                {
                    foreach (object o in items)
                    {
                        Dictionary<string, object> d = J.D(o);
                        KRow k = new KRow();
                        k.date = DateFromMsBjt(J.F(d, "date_ms"));
                        k.open = J.F(d, "open_price");
                        k.high = J.F(d, "high_price");
                        k.low = J.F(d, "low_price");
                        k.close = J.F(d, "close_price");
                        k.amount = J.F(d, "turnover");
                        if (k.date.Length == 10 && !double.IsNaN(k.close)) rows.Add(k);
                    }
                }
                rows.Sort(delegate(KRow a, KRow b) { return string.CompareOrdinal(a.date, b.date); });
                if (code == "000001.SH") sh = rows;
                else if (code == "399001.SZ") sz = rows;
                else if (code == "000300.SH") hs = rows;
            }
            return sh != null && sh.Count > 0 && sz != null && sz.Count > 0 && hs != null && hs.Count > 0;
        }

        ThsResult FetchThsNav(string key, DateTime now, List<FundRow> funds)
        {
            if (funds == null || funds.Count == 0) return ThsResult.Fail("error", "无基金");
            StringBuilder sb = new StringBuilder();
            foreach (FundRow f in funds)
            {
                if (sb.Length > 0) sb.Append(",");
                sb.Append(f.code.IndexOf('.') > 0 ? f.code : f.code + ".OF");
            }
            ThsResult r = ThsGet(key, "/api/fund/performance/nav-snapshot?thscodes=" + Uri.EscapeDataString(sb.ToString()), now, 8000);
            if (!r.ok) return r;
            if (r.data == null) return ThsResult.Fail("error", "净值返回为空");
            IList items = J.L(r.data["item"]);
            if (items == null) return ThsResult.Fail("error", "净值无数据");
            int n = 0;
            foreach (object o in items)
            {
                Dictionary<string, object> d = J.D(o);
                string full = J.FS(d, "thscode");
                int dot = full.IndexOf('.');
                string code = dot > 0 ? full.Substring(0, dot) : full;
                double nav = J.F(d, "unit_nav");
                if (double.IsNaN(nav)) continue;
                FundNav fn = new FundNav();
                fn.nav = nav;
                fn.pct = J.F(d, "chg_pct");
                fn.date = DateFromMsBjt(J.F(d, "nav_date"));
                thsNavCache[code] = fn;
                n++;
            }
            if (n == 0) return ThsResult.Fail("error", "净值无有效行");
            return r;
        }

        void ApplyThsNav(QuoteSnapshot s)
        {
            if (s == null || s.funds == null) return;
            foreach (FundRow f in s.funds)
            {
                if (f == null || string.IsNullOrEmpty(f.code)) continue;
                FundNav fn;
                if (thsNavCache.TryGetValue(f.code, out fn))
                {
                    f.nav = fn.nav;
                    f.navPct = fn.pct;
                    f.navDate = fn.date;
                }
            }
        }

        static bool TryTencentIndices(QuoteSnapshot s)
        {
            try
            {
                string txt = Api.GetText("https://qt.gtimg.cn/q=sh000001,sz399001,sz399006,sh000300,sh000688,bj899050", Encoding.GetEncoding("gbk"), "https://gu.qq.com/");
                string[][] map = new string[][]
                {
                    new string[]{"sh000001", "000001", "上证指数"},
                    new string[]{"sz399001", "399001", "深证成指"},
                    new string[]{"sz399006", "399006", "创业板指"},
                    new string[]{"sh000300", "000300", "沪深300"},
                    new string[]{"sh000688", "000688", "科创50"},
                    new string[]{"bj899050", "899050", "北证50"}
                };
                List<IndexRow> list = new List<IndexRow>();
                foreach (string[] m in map)
                {
                    string body = MarketQuoteService.ExtractQuoted(txt, "v_" + m[0] + "=");
                    if (body.Length == 0) continue;
                    string[] f = body.Split('~');
                    if (f.Length < 38) continue;
                    double price, pct;
                    if (!double.TryParse(f[3].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out price)) continue;
                    if (!double.TryParse(f[32].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out pct)) continue;
                    IndexRow r = new IndexRow();
                    r.code = m[1]; r.name = m[2]; r.price = price; r.pct = pct;
                    double amtWan;
                    if (double.TryParse(f[37].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out amtWan)) r.amount = amtWan / 10000.0; // 万元→亿元
                    list.Add(r);
                }
                if (list.Count < 3) return false;
                s.indices = list;
                double shAmt = 0, szAmt = 0;
                foreach (IndexRow r in list)
                {
                    if (r.code == "000001") { s.shPrice = r.price; s.shPct = r.pct; shAmt = r.amount; }
                    else if (r.code == "399001") { szAmt = r.amount; }
                    else if (r.code == "000300") { s.hs300Price = r.price; s.hs300Pct = r.pct; }
                }
                double totalAmt = shAmt + szAmt;
                if (totalAmt > 0) s.amount = totalAmt;
                return true;
            }
            catch { return false; }
        }

        static bool TrySinaIndices(QuoteSnapshot s)
        {
            try
            {
                string txt = Api.GetText("https://hq.sinajs.cn/list=s_sh000001,s_sz399001,s_sz399006,s_sh000300,s_sh000688,s_bj899050", Encoding.GetEncoding("gbk"), "https://finance.sina.com.cn/");
                Dictionary<string, string> raw = new Dictionary<string, string>();
                foreach (string ln in txt.Split('\n'))
                {
                    int a = ln.IndexOf("hq_str_", StringComparison.Ordinal);
                    if (a < 0) continue;
                    int eq = ln.IndexOf('=', a);
                    if (eq < 0) continue;
                    string key = ln.Substring(a + 7, eq - a - 7).Trim();
                    string val = ln.Substring(eq + 1).Trim().Trim('"', ';', '\r');
                    raw[key] = val;
                }
                string[][] map = new string[][]
                {
                    new string[]{"s_sh000001", "000001", "上证指数"},
                    new string[]{"s_sz399001", "399001", "深证成指"},
                    new string[]{"s_sz399006", "399006", "创业板指"},
                    new string[]{"s_sh000300", "000300", "沪深300"},
                    new string[]{"s_sh000688", "000688", "科创50"},
                    new string[]{"s_bj899050", "899050", "北证50"}
                };
                List<IndexRow> list = new List<IndexRow>();
                foreach (string[] m in map)
                {
                    string v;
                    if (!raw.TryGetValue(m[0], out v)) continue;
                    string[] p = v.Split(',');
                    if (p.Length < 4) continue;
                    double price, pct;
                    if (!double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out price)) continue;
                    if (!double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out pct)) continue;
                    IndexRow r = new IndexRow();
                    r.code = m[1]; r.name = m[2]; r.price = price; r.pct = pct;
                    double amt = 0;
                    if (p.Length > 5) double.TryParse(p[5], NumberStyles.Float, CultureInfo.InvariantCulture, out amt);
                    r.amount = (m[1] == "899050") ? amt / 1e8 : amt / 10000.0;   // 北证单位是元，其余是万元
                    list.Add(r);
                }
                if (list.Count < 3) return false;
                s.indices = list;
                foreach (IndexRow r in list)
                {
                    if (r.code == "000001") { s.shPrice = r.price; s.shPct = r.pct; s.amount += r.amount; }
                    else if (r.code == "399001") { s.amount += r.amount; }
                    else if (r.code == "000300") { s.hs300Price = r.price; s.hs300Pct = r.pct; }
                }
                return true;
            }
            catch { return false; }
        }

        static string PhaseOf(DateTime now)
        {
            if (now.DayOfWeek == DayOfWeek.Saturday || now.DayOfWeek == DayOfWeek.Sunday) return "休市";
            double m = now.Hour * 60 + now.Minute + now.Second / 60.0;
            if (m < 9 * 60 + 15) return "未开盘";
            if (m < 9 * 60 + 30) return "集合竞价";
            if (m < 11 * 60 + 30) return "交易中";
            if (m < 13 * 60) return "午间休市";
            if (m < 15 * 60) return "交易中";
            return "已收盘";
        }

        static int ElapsedTradingMinutes(DateTime now)
        {
            double m = now.Hour * 60 + now.Minute + now.Second / 60.0;
            if (m < 9 * 60 + 30) return 0;
            if (m <= 11 * 60 + 30) return (int)(m - (9 * 60 + 30));
            if (m < 13 * 60) return 120;
            if (m <= 15 * 60) return 120 + (int)(m - 13 * 60);
            return 240;
        }

        static List<FundRow> BuildFundsFromConfig(AppConfig cfg, double grid, double metal, double gold, double rare, double ndxPct, double elec, double chem, double tech)
        {
            List<FundRow> list = new List<FundRow>();
            if (cfg == null || cfg.holdings == null) return list;
            foreach (HoldingConfig h in cfg.holdings)
            {
                if (h == null || string.IsNullOrEmpty(h.code)) continue;
                FundRow f = new FundRow();
                f.code = h.code;
                f.name = h.name;
                f.group = h.group;
                f.amount = h.amount;
                f.holdingProfit = h.holdingProfit;
                f.yesterdayPnl = h.yesterdayPnl;
                f.etfCode = h.etfCode ?? "";
                f.lookthroughCode = h.lookthroughCode ?? "";
                f.etfName = h.etfName ?? "";
                f.indexName = h.indexName ?? "";
                string bk = HoldingRules.BoardKey(h);
                f.pct = HoldingRules.BoardEstimate(bk, grid, metal, gold, rare, ndxPct, elec, chem, tech);
                f.basis = HoldingRules.BoardName(bk);
                f.quoteKind = (bk == "ndx") ? "指数" : ((bk == "none") ? "不估值" : "板块估算");
                list.Add(f);
            }
            return list;
        }

        static string StockSymbol(string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            code = code.Trim();
            if (code.Length == 5) return "hk" + code;
            if (code.Length == 6)
            {
                char c = code[0];
                if (c == '6' || c == '9') return "sh" + code;
                if (c == '0' || c == '3') return "sz" + code;
                if (c == '4' || c == '8') return "bj" + code;
            }
            return "";
        }

        static string EtfSymbol(string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            code = code.Trim();
            if (code.Length != 6) return "";
            return (code[0] == '5') ? "sh" + code : "sz" + code;
        }

        void EnsureHoldingsCache(AppConfig cfg, DateTime now, StringBuilder warns)
        {
            string cachePath = Path.Combine(Store.DataRoot, "holdings_cache.json");
            if (!holdingsLoaded)
            {
                holdingsLoaded = true;
                try
                {
                    if (File.Exists(cachePath))
                    {
                        Dictionary<string, HoldingsEntry> c = Api.Deserialize<Dictionary<string, HoldingsEntry>>(File.ReadAllText(cachePath, Encoding.UTF8));
                        if (c != null) holdingsCache = c;
                    }
                }
                catch { holdingsCache = new Dictionary<string, HoldingsEntry>(); }
            }
            string today = now.ToString("yyyy-MM-dd");
            List<string> need = new List<string>();
            if (cfg != null && cfg.holdings != null)
            {
                foreach (HoldingConfig h in cfg.holdings)
                {
                    if (h == null || string.IsNullOrEmpty(h.lookthroughCode)) continue;
                    if (!need.Contains(h.lookthroughCode)) need.Add(h.lookthroughCode);
                }
            }
            bool changed = false;
            try
            {
                foreach (string code in need)
                {
                    HoldingsEntry e;
                    bool fresh = holdingsCache.TryGetValue(code, out e) && e != null && e.fetchedDate == today && e.items != null && e.items.Count > 0;
                    if (fresh) continue;
                    if (now < holdingsFailUntil) continue;
                    HoldingsEntry ne = null;
                    try { ne = FetchFundHoldingsFromWeb(code, now.Year, now.Month); } catch { }
                    if (ne == null && now.Year > 2025)
                    {
                        try { ne = FetchFundHoldingsFromWeb(code, now.Year - 1, 12); } catch { }
                    }
                    if (ne != null && ne.items != null && ne.items.Count > 0)
                    {
                        ne.fetchedDate = today;
                        holdingsCache[code] = ne;
                        changed = true;
                    }
                    else
                    {
                        if (warns != null) warns.Append("持仓" + code + "待重试; ");
                        holdingsFailUntil = now.AddMinutes(30);
                        break;
                    }
                    Thread.Sleep(1100);
                }
            }
            finally
            {
                if (changed)
                {
                    try
                    {
                        Directory.CreateDirectory(Store.DataRoot);
                        File.WriteAllText(cachePath, Api.Serialize(holdingsCache), new UTF8Encoding(false));
                    }
                    catch { }
                }
            }
        }

        static string ExtractJsContent(string txt)
        {
            Match m = Regex.Match(txt ?? "", "content:\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.Singleline);
            if (!m.Success) return "";
            string raw = m.Groups[1].Value;
            try { raw = Regex.Unescape(raw); }
            catch { raw = raw.Replace("\\\"", "\"").Replace("\\/", "/").Replace("\\r", "").Replace("\\n", ""); }
            return raw;
        }

        static HoldingsEntry FetchFundHoldingsFromWeb(string code, int year, int month)
        {
            string url = "https://fundf10.eastmoney.com/FundArchivesDatas.aspx?type=jjcc&code=" + Uri.EscapeDataString(code)
                + "&topline=10&year=" + year + "&month=" + month;
            string txt = Api.GetText(url, Encoding.UTF8, "https://fundf10.eastmoney.com/ccmx_" + code + ".html");
            string html = ExtractJsContent(txt);
            if (html.Length == 0) return null;
            HoldingsEntry entry = new HoldingsEntry();
            Match dm = Regex.Match(html, "截止至：<font[^>]*>([^<]+)</font>");
            entry.reportDate = dm.Success ? dm.Groups[1].Value.Trim() : "";
            Match tm = Regex.Match(html, "<table[^>]*>(.*?)</table>", RegexOptions.Singleline);
            if (!tm.Success) return null;
            MatchCollection rows = Regex.Matches(tm.Groups[1].Value, "<tr[^>]*>(.*?)</tr>", RegexOptions.Singleline);
            for (int i = 1; i < rows.Count && entry.items.Count < 10; i++)
            {
                MatchCollection tds = Regex.Matches(rows[i].Groups[1].Value, "<td[^>]*>(.*?)</td>", RegexOptions.Singleline);
                if (tds.Count < 5) continue;
                List<string> cells = new List<string>();
                foreach (Match td in tds)
                {
                    string v = Regex.Replace(td.Groups[1].Value, "<[^>]+>", "");
                    v = v.Replace("&nbsp;", " ").Replace("&amp;", "&").Trim();
                    cells.Add(v);
                }
                if (cells.Count < 4) continue;
                Match cm = Regex.Match(cells[1], "\\d{5,6}");
                if (!cm.Success) continue;
                double weight = double.NaN;
                for (int k = cells.Count - 1; k >= 3; k--)
                {
                    string cell = cells[k].Trim();
                    if (cell.EndsWith("%"))
                    {
                        double w;
                        if (double.TryParse(cell.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out w)) { weight = w; break; }
                    }
                }
                if (double.IsNaN(weight) || weight <= 0) continue;
                HoldingItem it = new HoldingItem();
                it.code = cm.Value;
                it.name = cells[2].Replace(" ", "");
                it.weight = weight;
                entry.items.Add(it);
            }
            return entry.items.Count > 0 ? entry : null;
        }

        static Dictionary<string, double> FetchSinaQuotePcts(List<string> symbols)
        {
            Dictionary<string, double> map = new Dictionary<string, double>();
            if (symbols == null || symbols.Count == 0) return map;
            string url = "https://hq.sinajs.cn/list=" + string.Join(",", symbols.ToArray());
            string txt = Api.GetText(url, Encoding.GetEncoding("gbk"), "https://finance.sina.com.cn/");
            foreach (string line in txt.Split('\n'))
            {
                int a = line.IndexOf("hq_str_", StringComparison.Ordinal);
                if (a < 0) continue;
                int eq = line.IndexOf('=', a);
                if (eq < 0) continue;
                string key = line.Substring(a + 7, eq - a - 7).Trim();
                string val = line.Substring(eq + 1).Trim().Trim('"', ';', '\r');
                if (val.Length == 0) continue;
                string[] p = val.Split(',');
                if (key.StartsWith("hk", StringComparison.OrdinalIgnoreCase))
                {
                    if (p.Length > 8)
                    {
                        double pct;
                        if (double.TryParse(p[8], NumberStyles.Float, CultureInfo.InvariantCulture, out pct)) map[key] = pct;
                    }
                }
                else if (p.Length > 3)
                {
                    double prev, price;
                    if (double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out prev)
                        && double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out price)
                        && prev > 0 && price > 0)
                        map[key] = (price - prev) / prev * 100.0;
                }
            }
            return map;
        }

        void ApplyLookthrough(QuoteSnapshot s, AppConfig cfg, DateTime now, StringBuilder warns)
        {
            if (s == null || s.funds == null) return;
            try { EnsureHoldingsCache(cfg, now, warns); }
            catch (Exception ex) { if (warns != null) warns.Append("持仓:" + Short(ex.Message) + "; "); }

            HashSet<string> syms = new HashSet<string>();
            foreach (FundRow f in s.funds)
            {
                if (f == null) continue;
                if (string.IsNullOrEmpty(f.etfCode) && HoldingRules.IsNdxName((f.name ?? "") + " " + (f.indexName ?? "") + " " + (f.etfName ?? ""))) continue;
                HoldingsEntry e;
                if (!string.IsNullOrEmpty(f.lookthroughCode) && holdingsCache.TryGetValue(f.lookthroughCode, out e) && e != null && e.items != null)
                {
                    foreach (HoldingItem it in e.items)
                    {
                        string sym = StockSymbol(it.code);
                        if (sym.Length > 0) syms.Add(sym);
                    }
                }
                if (!string.IsNullOrEmpty(f.etfCode))
                {
                    string es = EtfSymbol(f.etfCode);
                    if (es.Length > 0) syms.Add(es);
                }
            }
            Dictionary<string, double> q = new Dictionary<string, double>();
            if (syms.Count > 0)
            {
                try { q = FetchSinaQuotePcts(new List<string>(syms)); }
                catch (Exception ex) { if (warns != null) warns.Append("穿透:" + Short(ex.Message) + "; "); }
            }

            foreach (FundRow f in s.funds)
            {
                if (f == null) continue;
                if (string.IsNullOrEmpty(f.etfCode) && HoldingRules.IsNdxName((f.name ?? "") + " " + (f.indexName ?? "") + " " + (f.etfName ?? "")))
                {
                    if (!double.IsNaN(s.ndxPct))
                    {
                        f.pct = s.ndxPct;
                        f.basis = "纳指100";
                        f.quoteKind = "指数";
                    }
                    continue;
                }
                bool applied = false;
                HoldingsEntry e;
                if (!string.IsNullOrEmpty(f.lookthroughCode) && holdingsCache.TryGetValue(f.lookthroughCode, out e) && e != null && e.items != null && e.items.Count > 0)
                {
                    double tw = 0, aw = 0, wp = 0;
                    foreach (HoldingItem it in e.items)
                    {
                        tw += it.weight;
                        double pct;
                        if (q.TryGetValue(StockSymbol(it.code), out pct) && !double.IsNaN(pct))
                        {
                            aw += it.weight;
                            wp += it.weight * pct;
                        }
                    }
                    if (tw >= 15.0 && aw >= tw * 0.65 && aw > 0)
                    {
                        f.pct = wp / aw;
                        f.pierceWeight = tw;
                        f.quoteKind = "股票穿透";
                        f.basis = "穿透" + tw.ToString("0", CultureInfo.InvariantCulture) + "%";
                        applied = true;
                    }
                }
                if (!applied && !string.IsNullOrEmpty(f.etfCode))
                {
                    double pct;
                    if (q.TryGetValue(EtfSymbol(f.etfCode), out pct) && !double.IsNaN(pct))
                    {
                        f.pct = pct;
                        f.pierceWeight = 0;
                        f.quoteKind = "场内ETF";
                        f.basis = "场内ETF";
                        applied = true;
                    }
                }
                if (!applied && string.IsNullOrEmpty(f.quoteKind)) f.quoteKind = "板块估算";
            }

            double total = 0, todayPnl = 0, profit = 0, yesterday = 0;
            foreach (FundRow f in s.funds)
            {
                if (f == null || f.amount <= 0) continue;
                total += f.amount;
                if (!double.IsNaN(f.pct) && !double.IsInfinity(f.pct)) todayPnl += f.amount * f.pct / 100.0;
                profit += f.holdingProfit;
                yesterday += f.yesterdayPnl;
            }
            s.fundsTotal = total;
            s.fundsTodayPnl = todayPnl;
            s.fundsProfit = profit;
            s.fundsYesterdayPnl = yesterday;
        }

        static List<KRow> FetchKline(string secid)
        {
            Dictionary<string, object> j = Api.GetJson(KlineBase + secid);
            List<KRow> list = new List<KRow>();
            Dictionary<string, object> data = J.D(j["data"]);
            IList kl = J.L(data["klines"]);
            foreach (object o in kl)
            {
                string line = Convert.ToString(o, CultureInfo.InvariantCulture);
                string[] p = line.Split(',');
                if (p.Length < 7) continue;
                KRow r = new KRow();
                r.date = p[0];
                r.open = double.Parse(p[1], CultureInfo.InvariantCulture);
                r.close = double.Parse(p[2], CultureInfo.InvariantCulture);
                r.high = double.Parse(p[3], CultureInfo.InvariantCulture);
                r.low = double.Parse(p[4], CultureInfo.InvariantCulture);
                r.amount = double.Parse(p[6], CultureInfo.InvariantCulture);
                list.Add(r);
            }
            return list;
        }

        static List<KRow> FetchSinaKline(string symbol)
        {
            string url = "https://money.finance.sina.com.cn/quotes_service/api/json_v2.php/CN_MarketData.getKLineData?symbol=" + symbol + "&scale=240&ma=no&datalen=30";
            string txt = Api.GetText(url, Encoding.UTF8, "https://finance.sina.com.cn/");
            object parsed = Api.DeserializeAny(txt);
            IList arr = parsed as IList;
            List<KRow> list = new List<KRow>();
            if (arr == null) throw new Exception("新浪K线格式异常");
            foreach (object o in arr)
            {
                Dictionary<string, object> d = o as Dictionary<string, object>;
                if (d == null) continue;
                KRow r = new KRow();
                r.date = J.FS(d, "day");
                r.open = J.F(d, "open");
                r.close = J.F(d, "close");
                r.high = J.F(d, "high");
                r.low = J.F(d, "low");
                r.amount = 0;   // 新浪日K不带成交额，5日均额改用东财数据
                if (r.date.Length >= 10 && !double.IsNaN(r.close)) list.Add(r);
            }
            if (list.Count == 0) throw new Exception("新浪K线为空");
            return list;
        }

        static double FetchMainFlow(string secid)
        {
            Dictionary<string, object> j = Api.GetJson(FlowBase + secid);
            Dictionary<string, object> data = J.D(j["data"]);
            IList kl = J.L(data["klines"]);
            if (kl == null || kl.Count == 0) throw new Exception("无资金流数据");
            string last = Convert.ToString(kl[kl.Count - 1], CultureInfo.InvariantCulture);
            string[] p = last.Split(',');
            if (p.Length < 2) throw new Exception("资金流格式异常");
            return double.Parse(p[1], CultureInfo.InvariantCulture);
        }

        static BoardRow MakeBoard(Dictionary<string, object> d)
        {
            BoardRow r = new BoardRow();
            r.name = J.FS(d, "f14");
            r.pct = J.F(d, "f3");
            return r;
        }

        static bool TryEastmoneyBoards(string fs, List<BoardRow> top, List<BoardRow> bot)
        {
            try
            {
                string u1 = "https://push2.eastmoney.com/api/qt/clist/get?pn=1&pz=5&po=1&np=1&fltt=2&invt=2&fid=f3&fs=" + fs + "&fields=f12,f14,f3";
                Dictionary<string, object> j = Api.GetJson(u1);
                Dictionary<string, object> data = J.D(j["data"]);
                if (data == null) return false;
                double total = J.F(data, "total");
                IList diff = J.L(data["diff"]);
                if (diff == null || diff.Count == 0) return false;
                foreach (object o in diff) top.Add(MakeBoard(J.D(o)));
                top.Sort(delegate(BoardRow a, BoardRow b) { return b.pct.CompareTo(a.pct); });
                if (top.Count > 5) top.RemoveRange(5, top.Count - 5);

                int pages = (int)Math.Ceiling(total / 5.0);
                if (pages > 1)
                {
                    string u2 = "https://push2.eastmoney.com/api/qt/clist/get?pn=" + pages + "&pz=5&po=1&np=1&fltt=2&invt=2&fid=f3&fs=" + fs + "&fields=f12,f14,f3";
                    Dictionary<string, object> j2 = Api.GetJson(u2);
                    Dictionary<string, object> data2 = J.D(j2["data"]);
                    IList diff2 = J.L(data2["diff"]);
                    if (diff2 == null || diff2.Count == 0) return false;
                    foreach (object o in diff2) bot.Add(MakeBoard(J.D(o)));
                }
                else
                {
                    bot.AddRange(top);
                }
                bot.Sort(delegate(BoardRow a, BoardRow b) { return a.pct.CompareTo(b.pct); });
                if (bot.Count > 5) bot.RemoveRange(5, bot.Count - 5);
                return true;
            }
            catch
            {
                top.Clear();
                bot.Clear();
                return false;
            }
        }

        static List<BoardRow> FetchSinaList(string url, string referer)
        {
            string txt = Api.GetText(url, Encoding.GetEncoding("gbk"), referer);
            int i = txt.IndexOf('{');
            int j = txt.LastIndexOf('}');
            if (i < 0 || j <= i) throw new Exception("新浪榜单格式异常");
            Dictionary<string, object> dict = Api.ParseJson(txt.Substring(i, j - i + 1));
            List<BoardRow> list = new List<BoardRow>();
            foreach (KeyValuePair<string, object> kv in dict)
            {
                string v = Convert.ToString(kv.Value, CultureInfo.InvariantCulture);
                string[] p = v.Split(',');
                if (p.Length < 6) continue;
                double pct;
                if (!double.TryParse(p[5], NumberStyles.Float, CultureInfo.InvariantCulture, out pct)) continue;
                BoardRow r = new BoardRow();
                r.name = p[1];
                r.pct = pct;
                list.Add(r);
            }
            return list;
        }

        void SinaRank(out List<BoardRow> indTop, out List<BoardRow> indBot, out List<BoardRow> conTop, out List<BoardRow> conBot)
        {
            List<BoardRow> ind = FetchSinaList("https://vip.stock.finance.sina.com.cn/q/view/newSinaHy.php", "https://finance.sina.com.cn/");
            List<BoardRow> con = FetchSinaList("https://vip.stock.finance.sina.com.cn/q/view/newFLJK.php?param=class", "https://finance.sina.com.cn/");
            sinaIndAll = ind;
            sinaConAll = con;
            indTop = SortTake(ind, true, 5);
            indBot = SortTake(ind, false, 5);
            conTop = SortTake(con, true, 5);
            conBot = SortTake(con, false, 5);
        }

        static double SinaGet(List<BoardRow> list, string name)
        {
            if (list == null) return double.NaN;
            foreach (BoardRow r in list)
            {
                if (r.name == name) return r.pct;
            }
            return double.NaN;
        }

        // 东财板块行情不可用时的近似映射（新浪行业 49 个 / 概念 172 个，口径粗，仅作方向参考）
        bool TrySinaSectorFallback(QuoteSnapshot s, AppConfig cfg)
        {
            if (sinaIndAll == null || sinaConAll == null || sinaIndAll.Count == 0 || sinaConAll.Count == 0) return false;
            double grid = SinaGet(sinaConAll, "智能电网");
            if (double.IsNaN(grid)) grid = SinaGet(sinaIndAll, "电力行业");
            double metal = SinaGet(sinaIndAll, "有色金属");
            double gold = SinaGet(sinaConAll, "黄金概念");
            double rare = SinaGet(sinaConAll, "稀缺资源");
            if (double.IsNaN(rare)) rare = metal;
            double elec = Mean(SinaGet(sinaIndAll, "电子器件"), SinaGet(sinaIndAll, "电子信息"));
            double chem = Mean(SinaGet(sinaIndAll, "化工行业"), SinaGet(sinaIndAll, "化纤行业"));
            double tech = Mean(SinaGet(sinaIndAll, "电子信息"), SinaGet(sinaIndAll, "电子器件"), SinaGet(sinaConAll, "国产软件"));
            if (double.IsNaN(grid) && double.IsNaN(metal) && double.IsNaN(gold)) return false;
            s.pctGrid = grid;
            s.pctMetal = metal;
            s.pctGold = gold;
            s.pctNdx = s.ndxPct;
            s.funds = BuildFundsFromConfig(cfg, grid, metal, gold, rare, s.ndxPct, elec, chem, tech);
            return true;
        }

        static double FetchNdxPctSina()
        {
            string txt = Api.GetText("https://hq.sinajs.cn/list=gb_ndx", Encoding.GetEncoding("gbk"), "https://finance.sina.com.cn/");
            int eq = txt.IndexOf('=');
            if (eq < 0) throw new Exception("新浪纳指格式异常");
            string val = txt.Substring(eq + 1).Trim().Trim('"', ';', '\r', '\n');
            string[] p = val.Split(',');
            if (p.Length < 3) throw new Exception("新浪纳指字段不足");
            double v;
            if (!double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) throw new Exception("新浪纳指涨跌幅解析失败");
            return v;
        }

        static List<BoardRow> SortTake(List<BoardRow> src, bool desc, int n)
        {
            List<BoardRow> c = new List<BoardRow>(src);
            c.Sort(delegate(BoardRow a, BoardRow b) { return desc ? b.pct.CompareTo(a.pct) : a.pct.CompareTo(b.pct); });
            if (c.Count > n) c.RemoveRange(n, c.Count - n);
            return c;
        }
    }
    static class Store
    {
        public static string DataRoot
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data"); }
        }

        static string DayDir(QuoteSnapshot s)
        {
            string d = string.IsNullOrEmpty(s.tradeDate) ? DateTime.Now.ToString("yyyy-MM-dd") : s.tradeDate;
            string p = Path.Combine(DataRoot, d);
            Directory.CreateDirectory(p);
            return p;
        }

        public static void SaveSnapshot(QuoteSnapshot s)
        {
            try
            {
                string dir = DayDir(s);
                string csv = Path.Combine(dir, "snapshots.csv");
                bool exists = File.Exists(csv);
                StringBuilder sb = new StringBuilder();
                if (!exists)
                    sb.AppendLine("time,sh,sh_pct,hs300,hs300_pct,up,down,zt,dt,amount_yi,est_yi,avg5_yi,mainflow_yi,score,trend,vol,breadth,mood,lines,news,band");
                sb.Append(s.time).Append(',')
                    .Append(F(s.shPrice, "F2")).Append(',')
                    .Append(F(s.shPct, "F2")).Append(',')
                    .Append(F(s.hs300Price, "F2")).Append(',')
                    .Append(F(s.hs300Pct, "F2")).Append(',')
                    .Append(s.up.ToString("F0", CultureInfo.InvariantCulture)).Append(',')
                    .Append(s.down.ToString("F0", CultureInfo.InvariantCulture)).Append(',')
                    .Append(F(s.zt, "F0")).Append(',')
                    .Append(F(s.dt, "F0")).Append(',')
                    .Append(F(s.amount, "F2")).Append(',')
                    .Append(F(s.estAmount, "F2")).Append(',')
                    .Append(F(s.avg5Amount, "F2")).Append(',')
                    .Append(F(s.mainFlow, "F2")).Append(',')
                    .Append(s.scTotal.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(s.scTrend.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(s.scVol.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(s.scBreadth.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(s.scMood.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(s.scLines.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(s.scNews.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(s.band).AppendLine();
                File.AppendAllText(csv, sb.ToString(), new UTF8Encoding(true));

                string json = Api.Serialize(s);
                json = Regex.Replace(json, @"(?<=[:,\[])\s*(?:NaN|-?Infinity)(?=\s*[,}\]])", "null");
                File.WriteAllText(Path.Combine(dir, "latest.json"), json, new UTF8Encoding(false));
                AppendSourceLog(s, dir);
                QpPitStore.SaveIndex(s, dir);
            }
            catch { }
        }

        static void AppendSourceLog(QuoteSnapshot s, string dir)
        {
            try
            {
                string path = Path.Combine(dir, "sources.log");
                StringBuilder sb = new StringBuilder();
                sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                sb.Append(" phase=").Append(s.phase);
                sb.Append(" src=").Append(s.sourceSummary);
                sb.Append(" complete=").Append(s.dataComplete).Append("/5");
                if (!string.IsNullOrEmpty(s.dataMissing)) sb.Append(" missing=").Append(s.dataMissing);
                sb.Append(" ths=").Append(s.thsStatus);
                if (!string.IsNullOrEmpty(s.thsDetail)) sb.Append("(").Append(s.thsDetail).Append(")");
                if (!string.IsNullOrEmpty(s.warnings)) sb.Append(" warn=").Append(s.warnings.Replace("\r", " ").Replace("\n", " "));
                sb.AppendLine();
                File.AppendAllText(path, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        static string F(double v, string fmt)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "";
            return v.ToString(fmt, CultureInfo.InvariantCulture);
        }

        public static void EnsureReview(QuoteSnapshot s)
        {
            try
            {
                if (s.phase != "已收盘") return;
                string dir = DayDir(s);
                string path = Path.Combine(dir, "review.md");
                // 每次收盘快照都覆盖写：限流降级时先写一份，数据完整后自动被正确版本覆盖

                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# " + s.tradeDate + " 收盘复盘（自动生成）");
                sb.AppendLine();
                sb.AppendLine("- 生成时间：" + s.time);
                sb.AppendLine("- 数据源：东财/新浪；同花顺：" + (string.IsNullOrEmpty(s.thsStatus) ? "未配置" : s.thsStatus) + (string.IsNullOrEmpty(s.thsDetail) ? "" : "（" + s.thsDetail + "）"));
                sb.Append("- 指数：");
                foreach (IndexRow r in s.indices)
                {
                    sb.Append(r.name + " " + F(r.price, "F2") + " " + F(r.pct, "F2") + "%｜");
                }
                sb.AppendLine();
                double tot = s.up + s.down;
                string breadthLine = tot > 0
                    ? ("涨 " + s.up.ToString("F0") + " / 跌 " + s.down.ToString("F0") + "（涨占比 " + (s.up / tot * 100).ToString("F1") + "%）")
                    : "涨跌家数 —";
                string ztTxt = double.IsNaN(s.zt) ? "—" : s.zt.ToString("F0");
                string dtTxt = double.IsNaN(s.dt) ? "—" : s.dt.ToString("F0");
                sb.AppendLine("- 涨跌：" + breadthLine + "｜涨停 " + ztTxt + " / 跌停 " + dtTxt + "（东财口径）");
                sb.AppendLine("- 成交：" + F(s.amount, "F0") + " 亿（前5日均 " + F(s.avg5Amount, "F0") + " 亿）｜主力净流入 " + F(s.mainFlow, "F1") + " 亿");
                sb.AppendLine("- 打分：" + s.scTotal + " · " + s.band + "档（评分覆盖 " + s.scoreCoverage.ToString("F0", CultureInfo.InvariantCulture) + "%；①趋势 " + s.scTrend + " ②量能 " + s.scVol + " ③赚钱 " + s.scBreadth + " ④情绪 " + s.scMood + " ⑤四线 " + s.scLines + " ⑥消息 " + s.scNews + "）");
                sb.AppendLine("- 触发线：减仓线(昨低) " + F(s.prevLow, "F2") + "｜加仓线(20日线) " + F(s.ma20, "F2") + "（需成交≥" + s.targetAmount.ToString("F0") + "亿）");
                sb.AppendLine();
                sb.AppendLine("## 行业（" + s.boardSource + "）");
                sb.AppendLine("- 前5：" + BoardLine(s.indTop));
                sb.AppendLine("- 后5：" + BoardLine(s.indBot));
                sb.AppendLine();
                sb.AppendLine("## 概念（" + s.boardSource + "）");
                sb.AppendLine("- 前5：" + BoardLine(s.conTop));
                sb.AppendLine("- 后5：" + BoardLine(s.conBot));
                sb.AppendLine();
                sb.AppendLine("## 四条线");
                sb.AppendLine("- 电网设备 " + F(s.pctGrid, "F2") + "%｜有色均值 " + F(s.pctMetal, "F2") + "%｜黄金 " + F(s.pctGold, "F2") + "%｜纳指100 " + F(s.pctNdx, "F2") + "%");
                sb.AppendLine();
                sb.AppendLine("## 持仓与穿透估算（盘前/盘中估算，非净值）");
                if (s.fundsTotal > 0)
                {
                    sb.AppendLine("- 持仓合计 " + F(s.fundsTotal, "F2") + " 元｜今日估算盈亏 " + (s.fundsTodayPnl >= 0 ? "+" : "") + F(s.fundsTodayPnl, "F2")
                        + " 元｜持有收益(基准) " + F(s.fundsProfit, "F2") + " 元｜昨日收益 " + F(s.fundsYesterdayPnl, "F2") + " 元");
                }
                foreach (FundRow f in s.funds)
                {
                    string line = "- " + f.name + " " + f.code + "：" + F(f.pct, "F2") + "%（" + f.basis + " · " + f.quoteKind + "）";
                    if (f.amount > 0)
                    {
                        double pnl = double.IsNaN(f.pct) ? double.NaN : f.amount * f.pct / 100.0;
                        line += "｜持仓 " + F(f.amount, "F2") + " 元，今日估 " + (pnl >= 0 ? "+" : "") + F(pnl, "F2") + " 元";
                    }
                    sb.AppendLine(line);
                }
                bool hasNav = false;
                foreach (FundRow f in s.funds) { if (!double.IsNaN(f.nav)) { hasNav = true; break; } }
                if (hasNav)
                {
                    sb.AppendLine();
                    sb.AppendLine("## 实际净值（同花顺，单位净值）");
                    foreach (FundRow f in s.funds)
                    {
                        if (double.IsNaN(f.nav)) continue;
                        sb.AppendLine("- " + f.name + " " + f.code + "：单位净值 " + f.nav.ToString("F4", CultureInfo.InvariantCulture)
                            + (double.IsNaN(f.navPct) ? "" : "，日涨幅 " + F(f.navPct, "F2") + "%")
                            + (string.IsNullOrEmpty(f.navDate) ? "" : "（" + f.navDate + "）"));
                    }
                }
                if (!string.IsNullOrEmpty(s.warnings)) sb.AppendLine().AppendLine("> 抓取警告：" + s.warnings);
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
            }
            catch { }
        }

        static string BoardLine(List<BoardRow> rows)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < rows.Count; i++)
            {
                if (i > 0) sb.Append(" · ");
                sb.Append(rows[i].name).Append(" ").Append(F(rows[i].pct, "F2")).Append("%");
            }
            return sb.ToString();
        }
    }

    class PanelForm : Form
    {
        public const float DesignW = 470f;
        public const float DesignH = 684f;
        const float Zoom = 0.65f;

        readonly Func<QuoteSnapshot> getSnapshot;
        readonly float dpiScale;
        readonly float scale;
        readonly Font fTitle, fBig, fBand, fBodyB, fBody, fSmall, fTiny, fLink;
        RectangleF refreshRect;
        RectangleF settingsRect;
        bool hotRefresh, hotSettings;

        public event EventHandler RefreshClicked;
        public event EventHandler SettingsClicked;

        static readonly Color BgColor = Color.FromArgb(243, 244, 247);
        static readonly Color CardColor = Color.White;
        static readonly Color CardBorder = Color.FromArgb(224, 226, 232);
        static readonly Color TextPrimary = Color.FromArgb(29, 29, 31);
        static readonly Color TextSecondary = Color.FromArgb(104, 107, 115);
        static readonly Color TextTertiary = Color.FromArgb(142, 145, 153);
        static readonly Color Accent = Color.FromArgb(10, 132, 255);
        static readonly Color AccentSoft = Color.FromArgb(232, 242, 255);
        static readonly Color RedColor = Color.FromArgb(210, 36, 36);
        static readonly Color GreenColor = Color.FromArgb(0, 132, 72);
        static readonly Color AmberColor = Color.FromArgb(172, 88, 0);

        public PanelForm(Func<QuoteSnapshot> snapshotProvider)
        {
            getSnapshot = snapshotProvider;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Text = "枢机";
            BackColor = BgColor;

            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) dpiScale = Math.Max(1f, g.DpiX / 96f);
            scale = dpiScale * Zoom;

            string family = "Microsoft YaHei UI";
            fTitle = new Font(family, 8.6f, FontStyle.Bold);
            fBig = new Font(family, 23.5f, FontStyle.Bold);
            fBand = new Font(family, 9.5f, FontStyle.Bold);
            fBodyB = new Font(family, 7.1f, FontStyle.Bold);
            fBody = new Font(family, 6.8f, FontStyle.Regular);
            fSmall = new Font(family, 5.9f, FontStyle.Regular);
            fTiny = new Font(family, 5.25f, FontStyle.Regular);
            fLink = new Font(family, 6.7f, FontStyle.Regular);

            ClientSize = new Size((int)Math.Round(DesignW * scale), (int)Math.Round(DesignH * scale));
        }

        public void ShowPanel()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - 16, wa.Bottom - Height - 16);
            Show();
            Activate();
            Invalidate();
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (!IsDisposed) Hide();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) Hide();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool hr = refreshRect.Contains(e.Location);
            bool hs = settingsRect.Contains(e.Location);
            if (hr != hotRefresh || hs != hotSettings)
            {
                hotRefresh = hr; hotSettings = hs;
                Cursor = (hr || hs) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (refreshRect.Contains(e.Location))
            {
                EventHandler h = RefreshClicked;
                if (h != null) h(this, EventArgs.Empty);
            }
            else if (settingsRect.Contains(e.Location))
            {
                EventHandler h = SettingsClicked;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Render(e.Graphics, getSnapshot());
        }

        // ---------- helpers ----------
        static readonly StringFormat Typo = StringFormat.GenericTypographic;

        static SizeF Measure(Graphics g, string text, Font f)
        {
            if (string.IsNullOrEmpty(text)) return new SizeF(0, 0);
            return g.MeasureString(text, f, new PointF(0, 0), Typo);
        }

        static void DrawT(Graphics g, string text, Font f, Color c, float x, float y)
        {
            using (SolidBrush b = new SolidBrush(c)) g.DrawString(text, f, b, x, y, Typo);
        }

        static void DrawTR(Graphics g, string text, Font f, Color c, float right, float y)
        {
            SizeF sz = Measure(g, text, f);
            DrawT(g, text, f, c, right - sz.Width, y);
        }

        static string F2(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "--";
            return v.ToString("F2");
        }

        static string F1(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "--";
            return v.ToString("F1");
        }

        static string F0(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "--";
            return v.ToString("F0");
        }

        static string Pct(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "--";
            return (v > 0 ? "+" : "") + v.ToString("F2") + "%";
        }

        static string Money(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "--";
            return (v > 0 ? "+" : "") + "¥" + v.ToString("F2");
        }

        static string Money0(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "--";
            return "¥" + v.ToString("F0");
        }

        static string SignedInt(int v)
        {
            return (v > 0 ? "+" : "") + v.ToString();
        }

        Color BandColor(string band)
        {
            if (band == "进攻") return RedColor;
            if (band == "中性") return AmberColor;
            if (band == "防守") return GreenColor;
            return TextTertiary;
        }

        public static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = radius * 2f;
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        void DrawCard(Graphics g, RectangleF r, float radius)
        {
            using (GraphicsPath path = RoundedRect(r, radius))
            using (SolidBrush fill = new SolidBrush(CardColor))
                g.FillPath(fill, path);
            using (GraphicsPath edge = RoundedRect(r, radius))
            using (Pen pen = new Pen(CardBorder, 1f))
                g.DrawPath(pen, edge);
        }

        float DrawLink(Graphics g, string text, RectangleF rect, bool hot, float k)
        {
            if (hot)
            {
                using (GraphicsPath rp = RoundedRect(rect, 6 * k))
                using (SolidBrush hb = new SolidBrush(AccentSoft))
                    g.FillPath(hb, rp);
            }
            DrawT(g, text, fLink, Accent, rect.X + 6 * k, rect.Y + 4 * k);
            return rect.X;
        }

        // ---------- main render ----------
        public void Render(Graphics g, QuoteSnapshot s)
        {
            if (s == null) s = new QuoteSnapshot();
            float k = scale;
            float w = ClientSize.Width;
            float h = ClientSize.Height;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            using (SolidBrush bg = new SolidBrush(BgColor)) g.FillRectangle(bg, 0, 0, w, h);

            // ----- header -----
            DrawT(g, "枢机", fTitle, TextPrimary, 14 * k, 6 * k);
            DrawT(g, "v1.1", fTiny, TextTertiary, 14 * k + Measure(g, "枢机", fTitle).Width + 3 * k, 9 * k);

            string refreshText = "⟳ 刷新";
            SizeF rs = Measure(g, refreshText, fLink);
            refreshRect = new RectangleF(w - rs.Width - 20 * k, 5 * k, rs.Width + 12 * k, 22 * k);
            string setText = "⚙ 设置";
            SizeF ss = Measure(g, setText, fLink);
            settingsRect = new RectangleF(refreshRect.X - ss.Width - 14 * k, 5 * k, ss.Width + 12 * k, 22 * k);
            DrawLink(g, setText, settingsRect, hotSettings, k);
            DrawLink(g, refreshText, refreshRect, hotRefresh, k);

            string rightInfo = (s.time ?? "") + " · " + (s.phase ?? "");
            DrawTR(g, rightInfo, fSmall, TextSecondary, settingsRect.X - 8 * k, 9 * k);

            // ----- score card -----
            DrawCard(g, new RectangleF(14 * k, 30 * k, 442 * k, 94 * k), 12 * k);
            Color bandColor = BandColor(s.band);
            if (s.scTotal < 0)
            {
                DrawT(g, "--", fBig, TextTertiary, 26 * k, 34 * k);
                DrawT(g, "等待数据", fBand, TextTertiary, 98 * k, 47 * k);
            }
            else
            {
                DrawT(g, s.scTotal.ToString(), fBig, bandColor, 26 * k, 34 * k);
                DrawT(g, s.band + "档", fBand, bandColor, 98 * k, 47 * k);
            }

            int complete = s.dataComplete <= 0 ? 5 : s.dataComplete;
            string compText = "完整度 " + complete + "/5 · 评分覆盖 " + s.scoreCoverage.ToString("F0", CultureInfo.InvariantCulture) + "%";
            if (!string.IsNullOrEmpty(s.dataMissing)) compText += " · 缺 " + s.dataMissing;
            DrawTR(g, compText, fTiny, (string.IsNullOrEmpty(s.dataMissing) && s.scoreCoverage >= 60) ? TextTertiary : AmberColor, 444 * k, 38 * k);

            string thsTag = "同花顺" + (string.IsNullOrEmpty(s.thsStatus) ? "未配置" : s.thsStatus);
            string srcLine = "源 " + (string.IsNullOrEmpty(s.sourceSummary) ? "东财/新浪" : s.sourceSummary) + " · " + thsTag;
            DrawTR(g, srcLine, fTiny, TextTertiary, 444 * k, 54 * k);

            string details = "①趋势 " + s.scTrend + "   ②量能 " + s.scVol + "   ③赚钱 " + s.scBreadth
                + "   ④情绪 " + s.scMood + "   ⑤四线 " + s.scLines + "   ⑥消息 " + SignedInt(s.scNews);
            DrawT(g, details, fSmall, TextSecondary, 26 * k, 100 * k);

            // ----- indices grid -----
            float gx = 14 * k, gy = 132 * k;
            float cw = 442 * k / 3f;
            for (int i = 0; i < s.indices.Count && i < 6; i++)
            {
                IndexRow r = s.indices[i];
                int col = i % 3, row = i / 3;
                float x = gx + col * cw;
                float y = gy + row * 40 * k;
                DrawT(g, r.name, fSmall, TextSecondary, x + 2 * k, y);
                Color c = r.pct > 0 ? RedColor : (r.pct < 0 ? GreenColor : TextPrimary);
                DrawT(g, F2(r.price) + "  " + Pct(r.pct), fBodyB, c, x + 2 * k, y + 14 * k);
            }

            // ----- breadth + volume card -----
            DrawCard(g, new RectangleF(14 * k, 216 * k, 442 * k, 56 * k), 12 * k);
            float bx = 26 * k;
            bool hasBreadth = (s.up + s.down) > 0;
            bx = Seg(g, bx, 222 * k, fBodyB, "涨", TextSecondary) + 3 * k;
            bx = Seg(g, bx, 222 * k, fBodyB, hasBreadth ? s.up.ToString("F0") : "--", RedColor) + 10 * k;
            bx = Seg(g, bx, 222 * k, fBodyB, "跌", TextSecondary) + 3 * k;
            bx = Seg(g, bx, 222 * k, fBodyB, hasBreadth ? s.down.ToString("F0") : "--", GreenColor) + 10 * k;
            bx = Seg(g, bx, 222 * k, fBodyB, "涨停", TextSecondary) + 3 * k;
            bx = Seg(g, bx, 222 * k, fBodyB, F0(s.zt), RedColor) + 10 * k;
            bx = Seg(g, bx, 222 * k, fBodyB, "跌停", TextSecondary) + 3 * k;
            bx = Seg(g, bx, 222 * k, fBodyB, F0(s.dt), GreenColor) + 10 * k;
            bx = Seg(g, bx, 222 * k, fBodyB, "主力", TextSecondary) + 3 * k;
            bx = Seg(g, bx, 222 * k, fBodyB, F1(s.mainFlow) + "亿", s.mainFlow < 0 ? GreenColor : RedColor);

            string volLine = "成交 " + (s.estAmount > 0 ? F1(s.estAmount) : F1(s.amount)) + " 亿"
                + (s.tradingDay && s.phase != "已收盘" && s.estAmount > 0 && s.amount > 0 ? "（实时 " + F1(s.amount) + " 亿）" : "")
                + " · 前5日均 " + F1(s.avg5Amount) + " 亿";
            DrawT(g, volLine, fSmall, TextSecondary, 26 * k, 246 * k);

            // ----- trigger card -----
            DrawCard(g, new RectangleF(14 * k, 276 * k, 442 * k, 64 * k), 12 * k);
            bool cutHit = !double.IsNaN(s.prevLow) && s.prevLow > 0 && s.shPrice > 0 && s.shPrice < s.prevLow;
            double distCut = (double.IsNaN(s.prevLow) || s.prevLow <= 0 || s.shPrice <= 0) ? double.NaN : (s.prevLow / s.shPrice - 1) * 100;
            string t1 = "减仓线 " + F2(s.prevLow) + "（昨低）  距今 " + (double.IsNaN(distCut) ? "--" : (distCut > 0 ? "+" : "") + distCut.ToString("F2") + "%")
                + (cutHit ? "  ·  已跌破 → 15:00 前复核" : "  ·  未触发");
            DrawT(g, t1, fSmall, cutHit ? RedColor : TextSecondary, 26 * k, 283 * k);

            bool addHit = !double.IsNaN(s.ma20) && s.shPrice > s.ma20 && s.estAmount >= s.targetAmount;
            double distAdd = (double.IsNaN(s.ma20) || s.ma20 <= 0 || s.shPrice <= 0) ? double.NaN : (s.ma20 / s.shPrice - 1) * 100;
            string t2 = "加仓线 " + F2(s.ma20) + "（20日线） 距今 " + (double.IsNaN(distAdd) ? "--" : (distAdd > 0 ? "+" : "") + distAdd.ToString("F2") + "%")
                + "  ·  需成交≥" + s.targetAmount.ToString("F0") + "亿" + (addHit ? "  已达标" : "");
            DrawT(g, t2, fSmall, addHit ? Accent : TextSecondary, 26 * k, 303 * k);

            // ----- sector card -----
            DrawCard(g, new RectangleF(14 * k, 344 * k, 442 * k, 96 * k), 12 * k);
            DrawT(g, "行业 / 概念榜", fSmall, TextSecondary, 26 * k, 349 * k);
            DrawTR(g, "源：" + s.boardSource, fTiny, TextTertiary, 444 * k, 351 * k);

            DrawBoardLine(g, "行业↑", s.indTop, true, 26 * k, 367 * k, 444 * k, k);
            DrawBoardLine(g, "行业↓", s.indBot, false, 26 * k, 387 * k, 444 * k, k);
            DrawBoardLine(g, "概念↑", s.conTop, true, 26 * k, 407 * k, 444 * k, k);
            DrawBoardLine(g, "概念↓", s.conBot, false, 26 * k, 424 * k, 444 * k, k);

            // ----- holdings card -----
            DrawCard(g, new RectangleF(14 * k, 444 * k, 442 * k, 198 * k), 12 * k);
            double totalAmt = 0, todayPnl = 0, profit = 0, yest = 0;
            foreach (FundRow ff in s.funds)
            {
                if (ff == null || ff.amount <= 0) continue;
                totalAmt += ff.amount;
                if (!double.IsNaN(ff.pct)) todayPnl += ff.amount * ff.pct / 100.0;
                profit += ff.holdingProfit;
                yest += ff.yesterdayPnl;
            }
            DrawT(g, "持仓穿透", fBodyB, TextPrimary, 26 * k, 450 * k);
            DrawT(g, "· " + s.funds.Count + "只", fSmall, TextTertiary, 78 * k, 451 * k);
            string totalText = totalAmt > 0 ? ("¥" + totalAmt.ToString("F2") + "  " + Money(todayPnl)) : "";
            DrawTR(g, totalText, fBodyB, todayPnl >= 0 ? RedColor : GreenColor, 444 * k, 450 * k);

            string subLeft = "前十大持仓穿透 / 场内ETF / 纳指";
            DrawT(g, subLeft, fTiny, TextTertiary, 26 * k, 467 * k);
            if (totalAmt > 0)
                DrawTR(g, "持有 " + Money0(profit) + " · 昨日 " + Money(yest), fTiny, TextTertiary, 444 * k, 467 * k);

            int half = (s.funds.Count + 1) / 2;
            for (int i = 0; i < s.funds.Count; i++)
            {
                int col = i < half ? 0 : 1;
                int row = i < half ? i : i - half;
                float cx = 26 * k + col * 211 * k;
                float cy = 484 * k + row * 21.5f * k;
                FundRow f = s.funds[i];
                if (f == null) continue;
                DrawT(g, f.name, fSmall, TextPrimary, cx, cy);
                Color c = double.IsNaN(f.pct) ? TextTertiary : (f.pct > 0 ? RedColor : (f.pct < 0 ? GreenColor : TextPrimary));
                DrawTR(g, Pct(f.pct), fBodyB, c, cx + 140 * k, cy - 1 * k);
                if (f.amount > 0) DrawTR(g, Money0(f.amount), fTiny, TextTertiary, cx + 202 * k, cy + 1 * k);
            }
            DrawT(g, "百分比为盘中估算；缩量/缺数据时按中性分并标注，非实际净值", fTiny, TextTertiary, 26 * k, 620 * k);

            // ----- footer -----
            if (!string.IsNullOrEmpty(s.warnings))
            {
                string foot = "⚠ " + s.warnings;
                if (foot.Length > 52) foot = foot.Substring(0, 52);
                DrawT(g, foot, fTiny, AmberColor, 26 * k, 650 * k);
            }
            else
            {
                string thsDetail = string.IsNullOrEmpty(s.thsDetail) ? "" : "（" + s.thsDetail + "）";
                DrawT(g, "更新 " + s.time + " · 源 " + (string.IsNullOrEmpty(s.sourceSummary) ? "东财/新浪" : s.sourceSummary) + " · " + thsTag + thsDetail, fTiny, TextTertiary, 26 * k, 650 * k);
            }
            DrawT(g, "右键托盘：设置 / 立即刷新 / 打开数据文件夹 / 退出", fTiny, TextTertiary, 26 * k, 666 * k);
            DrawTR(g, "数据缺失按中性处理", fTiny, TextTertiary, 444 * k, 666 * k);
        }

        float Seg(Graphics g, float x, float y, Font f, string text, Color c)
        {
            DrawT(g, text, f, c, x, y);
            return x + Measure(g, text, f).Width;
        }

        void DrawBoardLine(Graphics g, string label, List<BoardRow> rows, bool up, float x, float y, float right, float k)
        {
            Color cc = up ? RedColor : GreenColor;
            float lx = Seg(g, x, y, fSmall, label, TextSecondary) + 4 * k;
            if (rows == null || rows.Count == 0)
            {
                DrawT(g, "--", fSmall, TextTertiary, lx, y);
                return;
            }
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < rows.Count && i < 3; i++)
            {
                string piece = (i > 0 ? " · " : "") + rows[i].name + " " + Pct(rows[i].pct);
                if (lx + Measure(g, sb.ToString() + piece, fSmall).Width > right && i > 0) break;
                sb.Append(piece);
            }
            DrawT(g, sb.ToString(), fSmall, cc, lx, y);
        }

        public Bitmap RenderToBitmap(QuoteSnapshot s)
        {
            Bitmap bmp = new Bitmap(ClientSize.Width, ClientSize.Height);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                Render(g, s);
            }
            return bmp;
        }
    }

    class ThsSettingsForm : Form
    {
        readonly TextBox keyBox;
        readonly Label status;
        readonly Button testBtn;

        public ThsSettingsForm()
        {
            Text = "同花顺 API 设置";
            Font = new Font("Microsoft YaHei UI", 9f);
            ClientSize = new Size(470, 236);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;

            Label title = new Label();
            title.Text = "同花顺金融数据 API Key";
            title.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(18, 14);
            Controls.Add(title);

            Label hint = new Label();
            hint.Text = "仅保存在本机（Windows 当前用户加密），不会写入源码或日志。";
            hint.ForeColor = Color.FromArgb(100, 100, 100);
            hint.AutoSize = true;
            hint.Location = new Point(18, 42);
            Controls.Add(hint);

            keyBox = new TextBox();
            keyBox.Location = new Point(18, 68);
            keyBox.Width = 430;
            keyBox.UseSystemPasswordChar = true;
            Controls.Add(keyBox);

            Label src = new Label();
            src.Text = "当前来源：" + ThsKeyStore.GetSource() + "；留空保存表示清除本机保存的 Key。";
            src.ForeColor = Color.FromArgb(100, 100, 100);
            src.AutoSize = true;
            src.Location = new Point(18, 98);
            Controls.Add(src);

            LinkLabel link = new LinkLabel();
            link.Text = "打开 API Key 管理页：fuyao.aicubes.cn/admin/";
            link.AutoSize = true;
            link.Location = new Point(18, 122);
            link.LinkClicked += delegate
            {
                try { System.Diagnostics.Process.Start("https://fuyao.aicubes.cn/admin/"); }
                catch { }
            };
            Controls.Add(link);

            status = new Label();
            status.Text = "保存后自动启用：指数影子校验/兜底、交易日历、历史 K 线兜底、晚间基金净值。";
            status.ForeColor = Color.FromArgb(60, 60, 60);
            status.MaximumSize = new Size(434, 48);
            status.AutoSize = true;
            status.Location = new Point(18, 148);
            Controls.Add(status);

            testBtn = new Button();
            testBtn.Text = "保存并测试";
            testBtn.Location = new Point(180, 198);
            testBtn.Size = new Size(96, 26);
            testBtn.Click += delegate { SaveAndTest(); };
            Controls.Add(testBtn);

            Button clearBtn = new Button();
            clearBtn.Text = "清除 Key";
            clearBtn.Location = new Point(282, 198);
            clearBtn.Size = new Size(82, 26);
            clearBtn.Click += delegate
            {
                try
                {
                    ThsKeyStore.ClearApiKey();
                    keyBox.Text = "";
                    status.ForeColor = Color.FromArgb(180, 90, 0);
                    status.Text = "已清除本机保存的 Key。若设置了环境变量 HITHINK_FINANCE_API_KEY，仍会使用环境变量。";
                }
                catch (Exception ex) { status.Text = "清除失败：" + ex.Message; }
            };
            Controls.Add(clearBtn);

            Button cancelBtn = new Button();
            cancelBtn.Text = "取消";
            cancelBtn.Location = new Point(370, 198);
            cancelBtn.Size = new Size(78, 26);
            cancelBtn.DialogResult = DialogResult.Cancel;
            Controls.Add(cancelBtn);

            AcceptButton = testBtn;
            CancelButton = cancelBtn;
        }

        void SaveAndTest()
        {
            string k = keyBox.Text.Trim();
            try
            {
                ThsKeyStore.SaveApiKey(k);
            }
            catch (Exception ex)
            {
                status.ForeColor = Color.FromArgb(190, 40, 40);
                status.Text = "保存失败：" + ex.Message;
                return;
            }
            string effective = ThsKeyStore.GetApiKey();
            if (effective.Length == 0)
            {
                status.ForeColor = Color.FromArgb(190, 40, 40);
                status.Text = "未配置 Key：请粘贴 API Key，或设置环境变量 HITHINK_FINANCE_API_KEY。";
                return;
            }
            status.ForeColor = Color.FromArgb(60, 60, 60);
            status.Text = "正在测试连接…";
            testBtn.Enabled = false;
            Cursor = Cursors.WaitCursor;
            ThsResult r = ThsApi.Get("/api/a-share/calendar/trading-days", effective, 5000);
            Cursor = Cursors.Default;
            testBtn.Enabled = true;
            if (r.ok)
            {
                status.ForeColor = Color.FromArgb(20, 140, 60);
                status.Text = "连接成功，Key 可用。已启用同花顺校验与兜底。";
                DialogResult = DialogResult.OK;
                Close();
            }
            else
            {
                status.ForeColor = Color.FromArgb(190, 40, 40);
                status.Text = "连接失败（" + r.kind + "）：" + r.message;
            }
        }
    }

    class SettingsForm : Form
    {
        readonly AppConfig cfg;
        readonly TabControl tabs;
        readonly TrackBar biasTrack;
        readonly Label biasLabel;
        readonly TextBox noteBox;
        readonly NumericUpDown targetNum;
        readonly NumericUpDown refreshNum;
        readonly CheckBox soundCheck, cutCheck, addCheck, t1445Check, bandCheck, fundCheck, autoStartCheck;
        readonly NumericUpDown fundPctNum;
        readonly DataGridView grid;
        readonly Label totalLabel;
        readonly TextBox keyBox;
        readonly Label keyStatus;
        readonly Label keySourceLabel;

        public SettingsForm(int initialTab)
        {
            cfg = ConfigStore.Load();
            Text = "枢机 · 设置";
            Font = new Font("Microsoft YaHei UI", 9f);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(620, 600);
            BackColor = Color.White;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            ShowInTaskbar = true;

            tabs = new TabControl();
            tabs.Location = new Point(12, 12);
            tabs.Size = new Size(596, 520);
            tabs.Font = new Font("Microsoft YaHei UI", 9f);
            Controls.Add(tabs);

            // ---------------- 基本 ----------------
            TabPage page1 = new TabPage("基本");
            page1.BackColor = Color.White;
            tabs.TabPages.Add(page1);

            AddLabel(page1, "消息面偏置（-15 ~ +15）", 18, 20);
            biasTrack = new TrackBar();
            biasTrack.Minimum = -15;
            biasTrack.Maximum = 15;
            biasTrack.TickFrequency = 1;
            biasTrack.SmallChange = 1;
            biasTrack.LargeChange = 1;
            biasTrack.Value = Math.Max(-15, Math.Min(15, cfg.newsBias));
            biasTrack.Location = new Point(216, 13);
            biasTrack.Size = new Size(244, 34);
            biasTrack.ValueChanged += delegate { biasLabel.Text = Signed(biasTrack.Value); };
            page1.Controls.Add(biasTrack);
            biasLabel = new Label();
            biasLabel.AutoSize = true;
            biasLabel.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            biasLabel.Location = new Point(474, 20);
            biasLabel.Text = Signed(cfg.newsBias);
            page1.Controls.Add(biasLabel);

            AddLabel(page1, "消息面备注（只给人看）", 18, 58);
            noteBox = new TextBox();
            noteBox.Multiline = true;
            noteBox.ScrollBars = ScrollBars.Vertical;
            noteBox.Location = new Point(18, 80);
            noteBox.Size = new Size(484, 48);
            noteBox.Text = cfg.newsNote ?? "";
            page1.Controls.Add(noteBox);

            AddLabel(page1, "加仓成交额门槛（亿）", 18, 146);
            targetNum = new NumericUpDown();
            targetNum.Minimum = 1000; targetNum.Maximum = 50000; targetNum.Increment = 500;
            targetNum.DecimalPlaces = 0;
            targetNum.Location = new Point(216, 142);
            targetNum.Size = new Size(100, 26);
            targetNum.Value = (decimal)Math.Max(1000, Math.Min(50000, cfg.targetAmount));
            page1.Controls.Add(targetNum);

            AddLabel(page1, "刷新间隔", 360, 146);
            refreshNum = new NumericUpDown();
            refreshNum.Minimum = 15; refreshNum.Maximum = 300; refreshNum.Increment = 5;
            refreshNum.Location = new Point(438, 142);
            refreshNum.Size = new Size(58, 26);
            refreshNum.Value = (decimal)Math.Max(15, Math.Min(300, cfg.refreshSec));
            page1.Controls.Add(refreshNum);
            AddLabel(page1, "秒", 502, 146);
            AddLabel(page1, "14:40 后自动加密到 15 秒", 18, 174, 8f, Color.FromArgb(120, 120, 120));

            GroupBox alertBox = new GroupBox();
            alertBox.Text = "提醒";
            alertBox.Location = new Point(18, 200);
            alertBox.Size = new Size(560, 200);
            page1.Controls.Add(alertBox);
            cutCheck = AddCheck(alertBox, "上证跌破昨低（减仓线）", 16, 28, cfg.alertCut);
            addCheck = AddCheck(alertBox, "站上 20 日线且成交达标", 16, 56, cfg.alertAdd);
            t1445Check = AddCheck(alertBox, "14:45 复核提醒", 16, 84, cfg.alert1445);
            alertBox.Controls.Add(AddLabelOnly("基金估算异动阈值", 16, 114, 8.5f, Color.FromArgb(60, 60, 60)));
            fundCheck = new CheckBox();
            fundCheck.Text = "启用";
            fundCheck.AutoSize = true;
            fundCheck.Location = new Point(200, 111);
            fundCheck.Checked = cfg.alertFund;
            alertBox.Controls.Add(fundCheck);
            fundPctNum = new NumericUpDown();
            fundPctNum.Minimum = 0.5m; fundPctNum.Maximum = 20m; fundPctNum.Increment = 0.5m;
            fundPctNum.DecimalPlaces = 1;
            fundPctNum.Location = new Point(268, 108);
            fundPctNum.Size = new Size(62, 25);
            fundPctNum.Value = (decimal)Math.Max(0.5, Math.Min(20, cfg.fundAlertPct));
            alertBox.Controls.Add(fundPctNum);
            alertBox.Controls.Add(AddLabelOnly("%", 338, 114, 8.5f, Color.FromArgb(60, 60, 60)));

            bandCheck = AddCheck(alertBox, "档位切换（防守 / 中性 / 进攻）", 16, 142, cfg.alertBand);
            soundCheck = AddCheck(alertBox, "提醒时播放提示音", 16, 168, cfg.soundEnabled);

            autoStartCheck = new CheckBox();
            autoStartCheck.Text = "开机自启动（登录后只驻留托盘，不弹窗）";
            autoStartCheck.AutoSize = true;
            autoStartCheck.Location = new Point(18, 416);
            autoStartCheck.Checked = ConfigStore.IsAutoStartEnabled();
            page1.Controls.Add(autoStartCheck);
            AddLabel(page1, "设置保存在 dist\\config.json；同花顺 Key 单独加密保存。", 18, 448, 8f, Color.FromArgb(120, 120, 120));

            // ---------------- 持仓 ----------------
            TabPage page2 = new TabPage("持仓");
            page2.BackColor = Color.White;
            tabs.TabPages.Add(page2);
            AddLabel(page2, "基准日 " + (cfg.holdingsBaseDate ?? "") + " · 修改金额/收益后基准日自动更新为今天", 12, 12, 8.5f, Color.FromArgb(90, 90, 90));

            grid = new DataGridView();
            grid.Location = new Point(12, 38);
            grid.Size = new Size(568, 390);
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.RowHeadersVisible = false;
            grid.BackgroundColor = Color.White;
            grid.BorderStyle = BorderStyle.FixedSingle;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
            grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
            grid.RowTemplate.Height = 26;
            grid.ColumnHeadersHeight = 28;
            grid.Font = new Font("Microsoft YaHei UI", 8.5f);
            grid.ColumnHeadersDefaultCellStyle.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold);
            grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(245, 246, 249);
            grid.EnableHeadersVisualStyles = false;

            DataGridViewTextBoxColumn cName = new DataGridViewTextBoxColumn();
            cName.HeaderText = "基金"; cName.Name = "name"; cName.ReadOnly = true; cName.Width = 160;
            DataGridViewTextBoxColumn cAmount = new DataGridViewTextBoxColumn();
            cAmount.HeaderText = "持仓金额"; cAmount.Name = "amount"; cAmount.Width = 90;
            cAmount.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            cAmount.DefaultCellStyle.Format = "0.00";
            DataGridViewTextBoxColumn cProfit = new DataGridViewTextBoxColumn();
            cProfit.HeaderText = "持有收益"; cProfit.Name = "profit"; cProfit.Width = 90;
            cProfit.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            cProfit.DefaultCellStyle.Format = "0.00";
            DataGridViewTextBoxColumn cYest = new DataGridViewTextBoxColumn();
            cYest.HeaderText = "昨日收益"; cYest.Name = "yest"; cYest.Width = 88;
            cYest.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            cYest.DefaultCellStyle.Format = "0.00";
            DataGridViewTextBoxColumn cLook = new DataGridViewTextBoxColumn();
            cLook.HeaderText = "穿透"; cLook.Name = "look"; cLook.ReadOnly = true; cLook.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            grid.Columns.AddRange(new DataGridViewColumn[] { cName, cAmount, cProfit, cYest, cLook });

            foreach (HoldingConfig h in cfg.holdings)
            {
                string lookFull;
                string lookShort;
                string lookText = (h.name ?? "") + " " + (h.indexName ?? "") + " " + (h.etfName ?? "") + " " + (h.group ?? "");
                if (!string.IsNullOrEmpty(h.etfCode))
                {
                    lookFull = (h.etfName ?? "") + " " + h.etfCode + (h.lookthroughCode == h.etfCode ? "" : " / " + (h.lookthroughCode ?? ""));
                    lookShort = "ETF " + h.etfCode;
                }
                else if (HoldingRules.IsNdxName(lookText))
                {
                    lookFull = "纳斯达克100";
                    lookShort = "纳指100";
                }
                else if (!string.IsNullOrEmpty(h.lookthroughCode))
                {
                    lookFull = "前十大持仓 " + h.lookthroughCode;
                    lookShort = "持仓 " + h.lookthroughCode;
                }
                else
                {
                    lookFull = HoldingRules.BoardName(HoldingRules.BoardKey(h));
                    lookShort = lookFull;
                }
                int ri = grid.Rows.Add(h.name, h.amount, h.holdingProfit, h.yesterdayPnl, lookShort);
                grid.Rows[ri].Height = 26;
                grid.Rows[ri].Cells["name"].ToolTipText = h.name + " " + h.code + "（" + h.group + "）";
                grid.Rows[ri].Cells["look"].ToolTipText = lookFull;
            }
            grid.CellEndEdit += delegate { UpdateTotal(); };
            page2.Controls.Add(grid);

            totalLabel = new Label();
            totalLabel.AutoSize = true;
            totalLabel.Location = new Point(12, 440);
            totalLabel.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            page2.Controls.Add(totalLabel);
            UpdateTotal();

            // ---------------- 同花顺 API ----------------
            TabPage page3 = new TabPage("同花顺 API");
            page3.BackColor = Color.White;
            tabs.TabPages.Add(page3);
            AddLabel(page3, "同花顺金融数据 API Key", 18, 18, 10f, Color.Black, true);
            AddLabel(page3, "仅保存在本机（Windows 当前用户加密），不会写入源码或日志。", 18, 46, 8.5f, Color.FromArgb(100, 100, 100));

            keyBox = new TextBox();
            keyBox.Location = new Point(18, 74);
            keyBox.Width = 540;
            keyBox.UseSystemPasswordChar = true;
            page3.Controls.Add(keyBox);

            keySourceLabel = new Label();
            keySourceLabel.Text = "当前来源：" + ThsKeyStore.GetSource() + "；留空保存表示保持现状。";
            keySourceLabel.AutoSize = true;
            keySourceLabel.ForeColor = Color.FromArgb(100, 100, 100);
            keySourceLabel.Location = new Point(18, 106);
            page3.Controls.Add(keySourceLabel);

            LinkLabel link = new LinkLabel();
            link.Text = "打开 API Key 管理页：fuyao.aicubes.cn/admin/";
            link.AutoSize = true;
            link.Location = new Point(18, 130);
            link.LinkClicked += delegate
            {
                try { System.Diagnostics.Process.Start("https://fuyao.aicubes.cn/admin/"); }
                catch { }
            };
            page3.Controls.Add(link);

            keyStatus = new Label();
            keyStatus.Text = "保存并测试后可启用：指数校验/兜底、交易日历、K 线兜底、晚间净值。";
            keyStatus.ForeColor = Color.FromArgb(60, 60, 60);
            keyStatus.MaximumSize = new Size(540, 70);
            keyStatus.AutoSize = true;
            keyStatus.Location = new Point(18, 160);
            page3.Controls.Add(keyStatus);

            Button testKeyBtn = new Button();
            testKeyBtn.Text = "保存并测试";
            testKeyBtn.Location = new Point(18, 238);
            testKeyBtn.Size = new Size(104, 30);
            testKeyBtn.Click += delegate { SaveAndTestKey(); };
            page3.Controls.Add(testKeyBtn);

            Button clearKeyBtn = new Button();
            clearKeyBtn.Text = "清除 Key";
            clearKeyBtn.Location = new Point(132, 238);
            clearKeyBtn.Size = new Size(88, 30);
            clearKeyBtn.Click += delegate
            {
                try
                {
                    ThsKeyStore.ClearApiKey();
                    keyBox.Text = "";
                    keySourceLabel.Text = "当前来源：" + ThsKeyStore.GetSource();
                    keyStatus.ForeColor = Color.FromArgb(172, 88, 0);
                    keyStatus.Text = "已清除本机保存的 Key。若设置了环境变量 HITHINK_FINANCE_API_KEY，仍会使用环境变量。";
                }
                catch (Exception ex) { keyStatus.Text = "清除失败：" + ex.Message; }
            };
            page3.Controls.Add(clearKeyBtn);

            Button syncBtn = new Button();
            syncBtn.Text = "手机同步…";
            syncBtn.Location = new Point(18, 548);
            syncBtn.Size = new Size(112, 32);
            syncBtn.Click += delegate
            {
                using (PhoneSyncForm sf = new PhoneSyncForm())
                {
                    if (sf.ShowDialog(this) == DialogResult.OK)
                    {
                        DialogResult = DialogResult.OK;
                        Close();
                    }
                }
            };
            Controls.Add(syncBtn);

            Button saveBtn = new Button();
            saveBtn.Text = "保存";
            saveBtn.Location = new Point(414, 548);
            saveBtn.Size = new Size(88, 32);
            saveBtn.Click += delegate { SaveAll(); };
            Controls.Add(saveBtn);

            Button cancelBtn = new Button();
            cancelBtn.Text = "取消";
            cancelBtn.Location = new Point(510, 548);
            cancelBtn.Size = new Size(82, 32);
            cancelBtn.DialogResult = DialogResult.Cancel;
            Controls.Add(cancelBtn);

            AcceptButton = saveBtn;
            CancelButton = cancelBtn;
            tabs.SelectedIndex = Math.Max(0, Math.Min(tabs.TabPages.Count - 1, initialTab));
        }

        static string Signed(int v) { return (v > 0 ? "+" : "") + v.ToString(); }

        static Label AddLabel(Control parent, string text, int x, int y)
        {
            return AddLabel(parent, text, x, y, 9f, Color.FromArgb(60, 60, 60), false);
        }

        static Label AddLabel(Control parent, string text, int x, int y, float size, Color color)
        {
            return AddLabel(parent, text, x, y, size, color, false);
        }

        static Label AddLabel(Control parent, string text, int x, int y, float size, Color color, bool bold)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Font = new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
            l.ForeColor = color;
            l.Location = new Point(x, y);
            parent.Controls.Add(l);
            return l;
        }

        static Label AddLabelOnly(string text, int x, int y, float size, Color color)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Font = new Font("Microsoft YaHei UI", size);
            l.ForeColor = color;
            l.Location = new Point(x, y);
            return l;
        }

        static CheckBox AddCheck(Control parent, string text, int x, int y, bool value)
        {
            CheckBox cb = new CheckBox();
            cb.Text = text;
            cb.AutoSize = true;
            cb.Location = new Point(x, y);
            cb.Checked = value;
            parent.Controls.Add(cb);
            return cb;
        }

        static double ParseCell(object v)
        {
            if (v == null) return 0;
            string s = Convert.ToString(v, CultureInfo.InvariantCulture).Trim().Replace("¥", "").Replace(",", "");
            double d;
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.CurrentCulture, out d)) return d;
            return 0;
        }

        void UpdateTotal()
        {
            double amt = 0, profit = 0;
            foreach (DataGridViewRow r in grid.Rows)
            {
                amt += ParseCell(r.Cells["amount"].Value);
                profit += ParseCell(r.Cells["profit"].Value);
            }
            totalLabel.Text = "合计持仓 ¥" + amt.ToString("F2") + " · 持有收益 ¥" + profit.ToString("F2");
        }

        void SaveAndTestKey()
        {
            string k = keyBox.Text.Trim();
            try
            {
                if (k.Length > 0)
                {
                    ThsKeyStore.SaveApiKey(k);
                    keyBox.Text = "";
                }
            }
            catch (Exception ex)
            {
                keyStatus.ForeColor = Color.FromArgb(190, 40, 40);
                keyStatus.Text = "保存失败：" + ex.Message;
                return;
            }
            string effective = ThsKeyStore.GetApiKey();
            keySourceLabel.Text = "当前来源：" + ThsKeyStore.GetSource();
            if (effective.Length == 0)
            {
                keyStatus.ForeColor = Color.FromArgb(190, 40, 40);
                keyStatus.Text = "未配置 Key：请粘贴 API Key，或设置环境变量 HITHINK_FINANCE_API_KEY。";
                return;
            }
            keyStatus.ForeColor = Color.FromArgb(60, 60, 60);
            keyStatus.Text = "正在测试连接…";
            Cursor = Cursors.WaitCursor;
            ThsResult r = ThsApi.Get("/api/a-share/calendar/trading-days", effective, 5000);
            Cursor = Cursors.Default;
            if (r.ok)
            {
                keyStatus.ForeColor = Color.FromArgb(20, 140, 60);
                keyStatus.Text = "连接成功，Key 可用。已启用同花顺校验与兜底。";
            }
            else
            {
                keyStatus.ForeColor = Color.FromArgb(190, 40, 40);
                keyStatus.Text = "连接失败（" + r.kind + "）：" + r.message;
            }
        }

        void SaveAll()
        {
            try
            {
                cfg.newsBias = biasTrack.Value;
                cfg.newsNote = noteBox.Text.Trim();
                cfg.targetAmount = (double)targetNum.Value;
                cfg.refreshSec = (int)refreshNum.Value;
                cfg.soundEnabled = soundCheck.Checked;
                cfg.alertCut = cutCheck.Checked;
                cfg.alertAdd = addCheck.Checked;
                cfg.alert1445 = t1445Check.Checked;
                cfg.alertBand = bandCheck.Checked;
                cfg.alertFund = fundCheck.Checked;
                cfg.fundAlertPct = (double)fundPctNum.Value;

                bool holdingsChanged = false;
                for (int i = 0; i < grid.Rows.Count && i < cfg.holdings.Count; i++)
                {
                    HoldingConfig h = cfg.holdings[i];
                    double a = ParseCell(grid.Rows[i].Cells["amount"].Value);
                    double p = ParseCell(grid.Rows[i].Cells["profit"].Value);
                    double y = ParseCell(grid.Rows[i].Cells["yest"].Value);
                    if (Math.Abs(a - h.amount) > 0.0001 || Math.Abs(p - h.holdingProfit) > 0.0001 || Math.Abs(y - h.yesterdayPnl) > 0.0001)
                        holdingsChanged = true;
                    h.amount = a; h.holdingProfit = p; h.yesterdayPnl = y;
                }
                if (holdingsChanged) cfg.holdingsBaseDate = DateTime.Now.ToString("yyyy-MM-dd");
                ConfigStore.Save(cfg);
                ConfigStore.SetAutoStart(autoStartCheck.Checked);

                string k = keyBox.Text.Trim();
                if (k.Length > 0) ThsKeyStore.SaveApiKey(k);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "保存失败：" + ex.Message, "枢机", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    class MarketContext : ApplicationContext
    {
        readonly object gate = new object();
        QuoteSnapshot current;
        readonly NotifyIcon tray;
        readonly PanelForm panel;
        readonly ContextMenuStrip menu;
        readonly ToolStripMenuItem autoStartItem;
        readonly ManualResetEvent stopEvent = new ManualResetEvent(false);
        readonly AutoResetEvent wakeEvent = new AutoResetEvent(false);
        readonly Thread worker;
        string alertDay = "";
        string lastBand = "";
        readonly HashSet<string> alerted = new HashSet<string>();
        int currentBias = -5;
        double currentTarget = 13000;
        readonly Collector collector = new Collector();

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "QuantPivot";

        public MarketContext()
        {
            current = new QuoteSnapshot();
            current.time = "--:--:--";
            current.phase = "启动中";

            panel = new PanelForm(GetSnapshot);
            panel.RefreshClicked += delegate { wakeEvent.Set(); };
            panel.SettingsClicked += delegate { OpenSettings(0); };

            menu = new ContextMenuStrip();
            ToolStripMenuItem showItem = new ToolStripMenuItem("显示面板");
            showItem.Click += delegate { panel.ShowPanel(); };
            ToolStripMenuItem refreshItem = new ToolStripMenuItem("立即刷新");
            refreshItem.Click += delegate { wakeEvent.Set(); };
            ToolStripMenuItem openData = new ToolStripMenuItem("打开数据文件夹");
            openData.Click += delegate
            {
                try { Directory.CreateDirectory(Store.DataRoot); System.Diagnostics.Process.Start("explorer.exe", "\"" + Store.DataRoot + "\""); }
                catch { }
            };
            ToolStripMenuItem settingsItem = new ToolStripMenuItem("设置…");
            settingsItem.Click += delegate { OpenSettings(0); };
            ToolStripMenuItem thsItem = new ToolStripMenuItem("同花顺 API Key…");
            thsItem.Click += delegate { OpenSettings(2); };
            ToolStripMenuItem syncItem = new ToolStripMenuItem("手机同步…");
            syncItem.Click += delegate { OpenPhoneSync(); };
            autoStartItem = new ToolStripMenuItem("开机自启动");
            autoStartItem.Click += delegate
            {
                ConfigStore.SetAutoStart(!ConfigStore.IsAutoStartEnabled());
                wakeEvent.Set();
            };
            ToolStripMenuItem exitItem = new ToolStripMenuItem("退出");
            exitItem.Click += delegate { ExitApp(); };

            menu.Items.Add(showItem);
            menu.Items.Add(refreshItem);
            menu.Items.Add(openData);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(settingsItem);
            menu.Items.Add(syncItem);
            menu.Items.Add(thsItem);
            menu.Items.Add(autoStartItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);
            menu.Opening += delegate { autoStartItem.Checked = ConfigStore.IsAutoStartEnabled(); };

            tray = new NotifyIcon();
            tray.ContextMenuStrip = menu;
            tray.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    if (panel.Visible) panel.Hide(); else panel.ShowPanel();
                }
            };
            tray.BalloonTipClicked += delegate { panel.ShowPanel(); };
            tray.Icon = MakeTrayIcon(-1, "");
            tray.Text = "枢机";
            tray.Visible = true;

            worker = new Thread(WorkerLoop);
            worker.IsBackground = true;
            worker.Start();
        }

        QuoteSnapshot GetSnapshot()
        {
            lock (gate) return current;
        }

        void OpenSettings(int tab)
        {
            using (SettingsForm f = new SettingsForm(tab))
            {
                if (f.ShowDialog() == DialogResult.OK) wakeEvent.Set();
            }
        }

        void OpenPhoneSync()
        {
            using (PhoneSyncForm f = new PhoneSyncForm())
            {
                if (f.ShowDialog() == DialogResult.OK) wakeEvent.Set();
            }
        }

        void WorkerLoop()
        {
            while (!stopEvent.WaitOne(0))
            {
                try
                {
                    AppConfig cfg = ConfigStore.Load();
                    QuoteSnapshot snap = collector.Fetch(cfg);
                    lock (gate) current = snap;
                    try { Store.SaveSnapshot(snap); Store.EnsureReview(snap); }
                    catch { }
                    UpdateUi();
                    CheckAlerts(snap);
                }
                catch (Exception ex)
                {
                    lock (gate)
                    {
                        current.warnings = "抓取异常:" + ex.Message;
                    }
                    UpdateUi();
                }
                int wait = NextIntervalMs();
                WaitHandle.WaitAny(new WaitHandle[] { wakeEvent, stopEvent }, wait);
            }
        }

        int NextIntervalMs()
        {
            AppConfig cfg = ConfigStore.Load();
            DateTime now = DateTime.Now;
            if (now.DayOfWeek == DayOfWeek.Saturday || now.DayOfWeek == DayOfWeek.Sunday) return 300000;
            double m = now.Hour * 60 + now.Minute + now.Second / 60.0;
            bool morning = m >= 9 * 60 + 25 && m < 11 * 60 + 35;
            bool afternoon = m >= 12 * 60 + 55 && m < 15 * 60 + 5;
            if (morning || afternoon)
            {
                if (m >= 14 * 60 + 40 && m < 15 * 60) return 15000;
                return Math.Max(15, cfg.refreshSec) * 1000;
            }
            return 300000;
        }

        void UpdateUi()
        {
            try
            {
                if (panel.IsHandleCreated)
                {
                    panel.BeginInvoke(new Action(ApplyUi));
                }
                else
                {
                    ApplyUi();
                }
            }
            catch { }
        }

        void ApplyUi()
        {
            QuoteSnapshot s = GetSnapshot();
            Icon old = tray.Icon;
            tray.Icon = MakeTrayIcon(s.scTotal, s.band);
            if (old != null) { try { NativeMethods.DestroyIcon(old.Handle); } catch { } }
            tray.Text = BuildTrayText(s);
            panel.Invalidate();
        }

        string BuildTrayText(QuoteSnapshot s)
        {
            string t = "盯盘 " + F2(s.shPrice) + " " + Pct(s.shPct);
            if (s.scTotal >= 0) t += " " + s.scTotal + "分 " + s.band;
            if (s.funds != null && s.funds.Count > 0) t += " 持仓 " + Money2(s.fundsTodayPnl);
            if (t.Length > 62) t = t.Substring(0, 62);
            return t;
        }

        static string F2(double v) { return double.IsNaN(v) ? "--" : v.ToString("F2"); }
        static string Pct(double v) { return double.IsNaN(v) ? "--" : ((v > 0 ? "+" : "") + v.ToString("F2") + "%"); }
        static string Money2(double v) { return double.IsNaN(v) ? "--" : ((v > 0 ? "+" : "") + "¥" + v.ToString("F2")); }

        Icon MakeTrayIcon(int score, string band)
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    Color c;
                    if (score < 0) c = Color.FromArgb(142, 142, 147);
                    else if (band == "进攻") c = Color.FromArgb(215, 0, 21);
                    else if (band == "中性") c = Color.FromArgb(190, 110, 0);
                    else c = Color.FromArgb(0, 138, 60);
                    using (SolidBrush b = new SolidBrush(c))
                    {
                        using (GraphicsPath p = PanelForm.RoundedRect(new RectangleF(1, 1, 30, 30), 8))
                            g.FillPath(b, p);
                    }
                    string txt = score < 0 ? "…" : score.ToString();
                    float size = txt.Length >= 2 ? 14f : 18f;
                    using (Font f = new Font("Microsoft YaHei UI", size, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (SolidBrush tb = new SolidBrush(Color.White))
                    using (StringFormat sf = new StringFormat())
                    {
                        sf.Alignment = StringAlignment.Center;
                        sf.LineAlignment = StringAlignment.Center;
                        g.DrawString(txt, f, tb, new RectangleF(0, 0, 32, 32), sf);
                    }
                }
                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon tmp = Icon.FromHandle(hIcon))
                        return (Icon)tmp.Clone();
                }
                finally
                {
                    NativeMethods.DestroyIcon(hIcon);
                }
            }
        }

        void CheckAlerts(QuoteSnapshot s)
        {
            if (s == null || string.IsNullOrEmpty(s.tradeDate)) return;
            if (alertDay != s.tradeDate) { alertDay = s.tradeDate; alerted.Clear(); lastBand = ""; }
            if (s.phase != "交易中") return;
            AppConfig cfg = ConfigStore.Load();

            if (cfg.alertCut && !double.IsNaN(s.prevLow) && s.prevLow > 0 && s.shPrice > 0 && s.shPrice < s.prevLow && !alerted.Contains("cut"))
            {
                alerted.Add("cut");
                Balloon("【跌破减仓线】上证 " + F2(s.shPrice) + " 跌破昨低 " + F2(s.prevLow) + "（" + Pct(s.shPct) + "）。请在 15:00 前复核是否赎回。", ToolTipIcon.Warning);
            }
            if (cfg.alertAdd && !double.IsNaN(s.ma20) && s.ma20 > 0 && s.shPrice > s.ma20 && s.estAmount >= s.targetAmount && !alerted.Contains("add"))
            {
                alerted.Add("add");
                Balloon("【达加仓条件】上证 " + F2(s.shPrice) + " 上穿20日线 " + F2(s.ma20) + "，预估成交 " + s.estAmount.ToString("F0") + " 亿 ≥ " + s.targetAmount.ToString("F0") + " 亿。", ToolTipIcon.Info);
            }
            DateTime now = DateTime.Now;
            if (cfg.alert1445 && now.Hour == 14 && now.Minute >= 45 && !alerted.Contains("t1445"))
            {
                alerted.Add("t1445");
                Balloon("【14:45 复核提醒】上证 " + F2(s.shPrice) + " " + Pct(s.shPct) + "｜当前 " + s.scTotal + " 分 " + s.band + "档。请在 15:00 前决定是否提交。", ToolTipIcon.Info);
            }
            if (cfg.alertBand && lastBand.Length > 0 && lastBand != s.band && !alerted.Contains("band"))
            {
                alerted.Add("band");
                Balloon("【档位切换】" + lastBand + " → " + s.band + "（当前 " + s.scTotal + " 分）。上证 " + F2(s.shPrice) + " " + Pct(s.shPct) + "。", ToolTipIcon.Info);
            }
            if (!string.IsNullOrEmpty(s.band)) lastBand = s.band;

            if (cfg.alertFund && s.funds != null)
            {
                List<string> moved = new List<string>();
                foreach (FundRow f in s.funds)
                {
                    if (f == null || double.IsNaN(f.pct)) continue;
                    if (Math.Abs(f.pct) >= cfg.fundAlertPct)
                    {
                        moved.Add(f.name + " " + Pct(f.pct));
                        if (moved.Count >= 5) break;
                    }
                }
                if (moved.Count > 0 && !alerted.Contains("fund"))
                {
                    alerted.Add("fund");
                    Balloon("【基金估算异动】" + string.Join("、", moved.ToArray()) + "（盘中估算，非实际净值）。", ToolTipIcon.Info);
                }
            }
        }

        void Balloon(string text, ToolTipIcon icon)
        {
            try
            {
                if (text.Length > 250) text = text.Substring(0, 250);
                tray.ShowBalloonTip(8000, "枢机", text, icon);
                if (ConfigStore.Load().soundEnabled) System.Media.SystemSounds.Exclamation.Play();
            }
            catch { }
        }

        // ---------- config ----------
        static string ConfigPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json"); }
        }

        public static void LoadConfigValues(out int bias, out double target)
        {
            bias = 0; target = 13000;
            try
            {
                if (File.Exists(ConfigPath))
                {
                    Dictionary<string, object> d = Api.ParseJson(File.ReadAllText(ConfigPath, Encoding.UTF8));
                    double b = J.F(d, "newsBias");
                    if (!double.IsNaN(b)) bias = (int)Math.Round(b);
                    double t = J.F(d, "targetAmount");
                    if (!double.IsNaN(t) && t > 0) target = t;
                }
            }
            catch { }
        }

        void LoadConfig()
        {
            int b; double t;
            LoadConfigValues(out b, out t);
            currentBias = b;
            currentTarget = t;
        }

        // ---------- autostart ----------
        static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    if (key == null) return false;
                    return key.GetValue(RunName) != null;
                }
            }
            catch { return false; }
        }

        void ToggleAutoStart()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (key == null) return;
                    if (key.GetValue(RunName) != null)
                    {
                        key.DeleteValue(RunName, false);
                    }
                    else
                    {
                        string exe = Application.ExecutablePath;
                        key.SetValue(RunName, "\"" + exe + "\"");
                    }
                }
            }
            catch { }
        }

        void ExitApp()
        {
            stopEvent.Set();
            try { tray.Visible = false; tray.Dispose(); } catch { }
            try { panel.Dispose(); } catch { }
            try { worker.Join(1000); } catch { }
            ExitThread();
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            AppV2.Run(args);
        }

        static void LogError(Exception ex)
        {
            try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "QuantPivot.error.txt"), ex.ToString(), new UTF8Encoding(false)); }
            catch { }
        }

        class ShotSettingsForm : SettingsForm
        {
            public ShotSettingsForm(int tab) : base(tab) { }
            protected override bool ShowWithoutActivation { get { return true; } }
        }

        static void RunSettingsShot(string path, int tab)
        {
            try { NativeMethods.SetProcessDpiAwarenessContext(new IntPtr(-4)); }
            catch { try { NativeMethods.SetProcessDPIAware(); } catch { } }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (ShotSettingsForm f = new ShotSettingsForm(tab))
            {
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new Point(-32000, -32000);
                f.ShowInTaskbar = false;
                f.Show();
                Application.DoEvents();
                using (Bitmap bmp = new Bitmap(f.Width, f.Height))
                {
                    f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                    bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                }
                f.Close();
            }
        }

        static void RunDump(string path)
        {
            AppConfig cfg = ConfigStore.Load();
            QuoteSnapshot s = new Collector().Fetch(cfg);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=== QuantPivot dump " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ===");
            sb.AppendLine("phase=" + s.phase + " tradingDay=" + s.tradingDay + " tradeDate=" + s.tradeDate);
            sb.AppendLine("config: newsBias=" + cfg.newsBias + " targetAmount=" + cfg.targetAmount + " refreshSec=" + cfg.refreshSec + " holdingsBaseDate=" + cfg.holdingsBaseDate);
            sb.AppendLine("ths: status=" + s.thsStatus + " detail=" + s.thsDetail + " keySource=" + ThsKeyStore.GetSource());
            sb.AppendLine("data: complete=" + s.dataComplete + "/5 missing=" + s.dataMissing + " source=" + s.sourceSummary);
            sb.AppendLine("-- 指数 --");
            foreach (IndexRow r in s.indices)
                sb.AppendLine("  " + r.code + " " + r.name + " " + r.price.ToString("F2") + " " + r.pct.ToString("F2") + "% amt=" + r.amount.ToString("F1") + "亿 up=" + r.up + " down=" + r.down);
            sb.AppendLine("-- 广度/情绪 --");
            sb.AppendLine("  up=" + s.up + " down=" + s.down + " upRatio=" + ((s.up + s.down) > 0 ? (s.up / (s.up + s.down)).ToString("F3") : "n/a"));
            sb.AppendLine("  zt=" + s.zt + " dt=" + s.dt);
            sb.AppendLine("-- 量能/资金 --");
            sb.AppendLine("  amount=" + s.amount.ToString("F1") + "亿 est=" + s.estAmount.ToString("F1") + "亿 avg5=" + s.avg5Amount.ToString("F1") + "亿 mainFlow=" + s.mainFlow.ToString("F1") + "亿");
            sb.AppendLine("-- 关键位 --");
            sb.AppendLine("  sh=" + s.shPrice.ToString("F2") + " shPct=" + s.shPct.ToString("F2") + " prevLow=" + s.prevLow.ToString("F2") + " ma20=" + s.ma20.ToString("F2"));
            sb.AppendLine("  hs300=" + s.hs300Price.ToString("F2") + " hsMa20=" + s.hsMa20.ToString("F2") + " ndxPct=" + s.ndxPct.ToString("F2"));
            sb.AppendLine("-- 四条线 --");
            sb.AppendLine("  电网=" + s.pctGrid.ToString("F2") + " 有色均=" + s.pctMetal.ToString("F2") + " 黄金=" + s.pctGold.ToString("F2") + " 纳指=" + s.pctNdx.ToString("F2"));
            sb.AppendLine("-- 打分 --");
            sb.AppendLine("  total=" + s.scTotal + " band=" + s.band + " coverage=" + s.scoreCoverage.ToString("F1", CultureInfo.InvariantCulture) + "% | trend=" + s.scTrend + " vol=" + s.scVol + " breadth=" + s.scBreadth + " mood=" + s.scMood + " lines=" + s.scLines + " news=" + s.scNews);
            sb.AppendLine("-- 行业榜 (" + s.boardSource + ") --");
            sb.AppendLine("  top: " + Join(s.indTop));
            sb.AppendLine("  bot: " + Join(s.indBot));
            sb.AppendLine("-- 概念榜 --");
            sb.AppendLine("  top: " + Join(s.conTop));
            sb.AppendLine("  bot: " + Join(s.conBot));
            sb.AppendLine("-- 持仓与穿透估算 --");
            sb.AppendLine("  合计 amount=" + s.fundsTotal.ToString("F2") + " todayPnl=" + s.fundsTodayPnl.ToString("F2") + " profit=" + s.fundsProfit.ToString("F2") + " yesterday=" + s.fundsYesterdayPnl.ToString("F2") + " 基准日=" + s.holdingsBaseDate);
            foreach (FundRow f in s.funds)
                sb.AppendLine("  " + f.code + " " + f.name + " [" + f.group + "] " + f.pct.ToString("F2") + "% (" + f.basis + " · " + f.quoteKind + ", 穿透权重=" + f.pierceWeight.ToString("F1") + "%)"
                    + " 金额=" + f.amount.ToString("F2") + " 持有收益=" + f.holdingProfit.ToString("F2") + " 昨日=" + f.yesterdayPnl.ToString("F2")
                    + " etf=" + f.etfCode + " look=" + f.lookthroughCode
                    + (double.IsNaN(f.nav) ? "" : " | 净值 " + f.nav.ToString("F4") + " " + f.navDate));
            sb.AppendLine("-- warnings --");
            sb.AppendLine("  " + s.warnings);
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        static string Join(List<BoardRow> rows)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < rows.Count; i++)
            {
                if (i > 0) sb.Append(" | ");
                sb.Append(rows[i].name).Append(" ").Append(rows[i].pct.ToString("F2")).Append("%");
            }
            return sb.ToString();
        }

        static void RunShot(string path)
        {
            try { NativeMethods.SetProcessDpiAwarenessContext(new IntPtr(-4)); }
            catch { try { NativeMethods.SetProcessDPIAware(); } catch { } }
            Application.EnableVisualStyles();
            AppConfig cfg = ConfigStore.Load();
            QuoteSnapshot snap = new Collector().Fetch(cfg);
            using (PanelForm f = new PanelForm(delegate { return snap; }))
            using (Bitmap bmp = f.RenderToBitmap(snap))
            {
                bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        static void RunShotJson(string jsonPath, string pngPath)
        {
            try { NativeMethods.SetProcessDpiAwarenessContext(new IntPtr(-4)); }
            catch { try { NativeMethods.SetProcessDPIAware(); } catch { } }
            Application.EnableVisualStyles();
            string txt = File.ReadAllText(jsonPath, Encoding.UTF8);
            QuoteSnapshot snap = Api.Deserialize<QuoteSnapshot>(txt);
            using (PanelForm f = new PanelForm(delegate { return snap; }))
            using (Bitmap bmp = f.RenderToBitmap(snap))
            {
                bmp.Save(pngPath, System.Drawing.Imaging.ImageFormat.Png);
            }
        }
    }
}
