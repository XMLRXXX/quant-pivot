using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace QuantPivot
{
    // ======================= v3.7 数据层：来源注册表 / 清洗 / 质量报告 / 原始快照 / PIT 历史 =======================
    // 只负责数据的采集元信息、清洗口径和质量评分；不发起新的网络请求，不自动下单。

    class QpSourceSpec
    {
        public string id = "";
        public string name = "";
        public string kind = "";
        public string metrics = "";
        public int priority = 1;
        public int ttlSec = 120;
        public string fallback = "";
        // v4.2 能力声明：证据卡/路由审计只承认这里显式声明的字段、单位、复权口径、时区与限流。
        public string datasets = "";
        public string fields = "";
        public string unit = "";
        public string adjust = "";
        public string timezone = "Asia/Shanghai";
        public string rateLimit = "";
        public bool critical = true;
    }

    class QpSourceTrace
    {
        public string metric = "";
        public string primary = "";
        public string used = "";
        public bool fallback = false;
        public int ttlSec = 120;
        public string status = "PASS";
        public string note = "";
    }

    class QpQualityItem
    {
        public string metric = "";
        public string status = "PASS";
        public string source = "";
        public bool fallback = false;
        public int ttlSec = 120;
        public long ageSec = -1;
        public string message = "";
    }

    class QpQualityReport
    {
        public string schemaVersion = QpDataQuality.SchemaVersion;
        public string generatedAt = "";
        public string tradeDate = "";
        public string fetchedAt = "";
        public int score = 100;
        public string level = "PASS";          // PASS / WARN / FAIL
        public bool stale = false;
        public bool allowBuyExecutable = true;
        public bool allowSellExecutable = true;
        public string summary = "";
        public List<string> reasons = new List<string>();
        public List<string> cleanNotes = new List<string>();
        public List<QpQualityItem> items = new List<QpQualityItem>();
    }

    class QpPitRecord
    {
        public string date = "";
        public string tradeDate = "";
        public string fetchedAt = "";
        public string schemaVersion = "";
        public string source = "";
        public int qualityScore = 0;
        public string qualityLevel = "";
        public int dataComplete = 0;
        public int scTotal = -1;
        public string snapshotPath = "";
    }

    static class QpDataSourceRegistry
    {
        static List<QpSourceSpec> specs;

        public static List<QpSourceSpec> All
        {
            get
            {
                if (specs == null)
                {
                    specs = new List<QpSourceSpec>();
                    specs.Add(New("em_index", "东方财富指数", "index", "指数快照/涨跌家数/成交额", 1, 120, "腾讯行情 → 同花顺 → 新浪实时",
                        "指数快照;涨跌家数", "指数代码/名称/点位/涨跌幅/成交额;涨跌家数", "点/%;亿元", "不适用", "东财公开行情", "无显式限流；被限流时降级"));
                    specs.Add(New("tencent_index", "腾讯行情", "index", "指数兜底", 2, 120, "东财限流兜底",
                        "指数快照;涨跌家数", "指数/名称/点位/涨跌幅", "点/%", "不适用", "腾讯公开行情", "无显式限流"));
                    specs.Add(New("ths_index", "同花顺行情", "index", "指数与交易日历", 2, 120, "东财限流兜底",
                        "指数快照;涨跌家数", "指数/点位/涨跌幅;交易日历", "点/%", "不适用", "同花顺公开行情/需配置", "同花顺接口限流"));
                    specs.Add(New("sina_index", "新浪行情", "index", "指数兜底", 3, 120, "东财/腾讯/同花顺兜底",
                        "指数快照", "指数/点位/涨跌幅", "点/%", "不适用", "新浪公开行情", "无显式限流"));
                    specs.Add(New("em_kline", "东方财富K线", "kline", "MA20/5日均额", 1, 3600, "同花顺K线 → 新浪K线 → Tushare缓存",
                        "K线/趋势;5日均额", "日期/OHLC/成交量/成交额", "元/点", "日K前复权", "东财K线接口", "无显式限流；失败降级"));
                    specs.Add(New("ths_kline", "同花顺K线", "kline", "指数K线", 2, 3600, "东财K线兜底",
                        "K线/趋势", "日期/OHLC/成交量", "点", "日K前复权（以源为准）", "同花顺K线接口", "需配置/接口限流"));
                    specs.Add(New("sina_kline", "新浪K线", "kline", "指数K线", 3, 3600, "东财/同花顺兜底",
                        "K线/趋势", "日期/OHLC/成交量", "点", "不复权（备用源口径）", "新浪K线接口", "无显式限流"));
                    specs.Add(New("tushare_kline", "Tushare缓存", "kline", "指数K线离线兜底", 4, 3600, "本地缓存（不再请求）",
                        "K线/趋势", "日期/OHLC/成交额", "点/千元", "以缓存元数据为准", "本地缓存", "离线只读"));
                    specs.Add(New("em_pool", "东方财富涨跌停池", "breadth", "涨停/跌停/涨跌分布", 1, 120, "涨跌分布接口聚合",
                        "涨停跌停/情绪", "涨停家数/跌停家数", "家", "不适用", "东财行情接口", "无显式限流"));
                    specs.Add(New("em_flow", "东方财富资金流", "flow", "主力净流入", 1, 120, "无（可选指标）",
                        "主力资金流", "主力净流入", "亿元", "不适用", "东财资金流接口", "无显式限流；缺失不阻断"));
                    specs.Add(New("em_boards", "东方财富行业/概念", "boards", "板块涨跌与四线", 1, 300, "新浪行业/概念",
                        "行业/概念/四线", "板块名称/涨跌幅;四线涨跌幅", "%", "不适用", "东财行业/概念接口", "无显式限流；失败降级"));
                    specs.Add(New("sina_boards", "新浪行业/概念", "boards", "板块近似映射", 2, 300, "东财限流时近似映射",
                        "行业/概念/四线", "板块名称/涨跌幅（近似映射）", "%", "近似映射", "新浪行业/概念接口", "无显式限流"));
                    specs.Add(New("em_nav", "场外基金估值", "funds", "持仓穿透/ETF/净值", 1, 300, "持仓股票透视 → 对应ETF → 指数代理",
                        "持仓估值", "基金代码/名称/估算涨跌/净值/净值日/金额", "%/元", "基金净值（非复权）", "东财基金估值/持仓穿透", "无显式限流；失败降级"));
                    specs.Add(New("tushare_fund_nav", "Tushare 基金净值", "fund_nav", "第三净值核验/备用", 2, 86400, "可选；未配置 Token 显示 UNCONFIGURED",
                        "基金净值核验", "ts_code/nav_date/unit_nav/accum_nav", "元", "单位净值（不复权）", "Tushare fund_nav", "按积分/频次限流"));
                    specs.Add(New("tushare_fund_portfolio", "Tushare 基金季报持仓", "fund_portfolio", "季报前十大持仓", 2, 86400, "可选；未配置 Token 显示 UNCONFIGURED",
                        "基金季报持仓", "ann_date/end_date/symbol/mkweight", "%", "季报披露口径", "Tushare fund_portfolio", "按积分/频次限流"));
                }
                return specs;
            }
        }

        static QpSourceSpec New(string id, string name, string kind, string metrics, int priority, int ttl, string fallback,
            string datasets, string fields, string unit, string adjust, string timezone, string rateLimit)
        {
            QpSourceSpec s = new QpSourceSpec();
            s.id = id; s.name = name; s.kind = kind; s.metrics = metrics; s.priority = priority; s.ttlSec = ttl; s.fallback = fallback;
            s.datasets = datasets; s.fields = fields; s.unit = unit; s.adjust = adjust; s.timezone = timezone; s.rateLimit = rateLimit;
            s.critical = !(id == "tushare_fund_nav" || id == "tushare_fund_portfolio" || id == "em_flow");
            return s;
        }

        public static int TtlFor(string metric)
        {
            if (metric == "指数快照" || metric == "涨跌家数" || metric == "涨停跌停/情绪") return 120;
            if (metric == "主力资金流") return 120;
            if (metric == "K线/趋势" || metric == "5日均额") return 3600;
            if (metric == "行业/概念/四线" || metric == "持仓估值") return 300;
            return 120;
        }

        public static string TtlText(int sec)
        {
            if (sec >= 3600) return (sec / 3600) + "h";
            if (sec >= 60) return (sec / 60) + "m";
            return sec + "s";
        }
    }

    static class QpDataCalendar
    {
        static List<string> cached;
        static string cachePath
        {
            get { return Path.Combine(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data"), "calendar.json"); }
        }

        static void Ensure()
        {
            if (cached != null) return;
            cached = new List<string>();
            try
            {
                if (!File.Exists(cachePath)) return;
                Dictionary<string, object> root = Api.ParseJson(File.ReadAllText(cachePath, Encoding.UTF8));
                if (root == null) return;
                object v;
                if (!root.TryGetValue("days", out v)) return;
                System.Collections.IEnumerable en = v as System.Collections.IEnumerable;
                if (en == null) return;
                foreach (object o in en)
                {
                    string d = Convert.ToString(o, CultureInfo.InvariantCulture);
                    if (Regex.IsMatch(d, @"^\d{4}-\d{2}-\d{2}$") && !cached.Contains(d)) cached.Add(d);
                }
                cached.Sort();
            }
            catch { }
        }

        public static void ResetCache() { cached = null; }

        // 同花顺交易日历回传的是 yyyyMMdd，落盘统一为 yyyy-MM-dd，供桌面/离线共用。
        public static void SaveThsDays(HashSet<string> thsDays, string today)
        {
            try
            {
                Ensure();
                bool changed = false;
                if (thsDays != null)
                {
                    foreach (string raw in thsDays)
                    {
                        string s = (raw ?? "").Trim();
                        if (s.Length != 8) continue;
                        string d = s.Substring(0, 4) + "-" + s.Substring(4, 2) + "-" + s.Substring(6, 2);
                        if (!Regex.IsMatch(d, @"^\d{4}-\d{2}-\d{2}$") || cached.Contains(d)) continue;
                        cached.Add(d); changed = true;
                    }
                }
                if (!changed) return;
                cached.Sort();
                string dir = Path.GetDirectoryName(cachePath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                Dictionary<string, object> root = new Dictionary<string, object>();
                root["updatedAt"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                root["source"] = "同花顺交易日历";
                root["days"] = cached;
                File.WriteAllText(cachePath, Api.Serialize(root), new UTF8Encoding(false));
            }
            catch { }
        }

        public static bool HasYear(int year)
        {
            Ensure();
            string prefix = year.ToString("0000", CultureInfo.InvariantCulture) + "-";
            for (int i = 0; i < cached.Count; i++) if (cached[i].StartsWith(prefix, StringComparison.Ordinal)) return true;
            return false;
        }

        public static bool IsTradingDay(DateTime d)
        {
            if (d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday) return false;
            if (HasYear(d.Year)) return cached.Contains(d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            return true;
        }

        public static int Count()
        {
            Ensure();
            return cached.Count;
        }
    }

    static class QpPitStore
    {
        public static string DataRoot
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data"); }
        }

        public static string PitRoot
        {
            get { return Path.Combine(DataRoot, "pit"); }
        }

        public static string HistoryPath
        {
            get { return Path.Combine(PitRoot, "history.json"); }
        }

        static string CleanJson(string json)
        {
            return Regex.Replace(json ?? "", @"(?<=[:,\[])\s*(?:NaN|-?Infinity)(?=\s*[,}\]])", "null");
        }

        // 原始快照：采集完成、清洗前落盘；每 45 秒最多一份，每日保留最近 4 份，不参与业务计算。
        public static void SaveRaw(QuoteSnapshot s, DateTime now)
        {
            try
            {
                if (s == null) return;
                string day = string.IsNullOrEmpty(s.tradeDate) ? now.ToString("yyyy-MM-dd") : s.tradeDate;
                if (!Regex.IsMatch(day, @"^\d{4}-\d{2}-\d{2}$")) day = now.ToString("yyyy-MM-dd");
                string dir = Path.Combine(Path.Combine(DataRoot, "raw"), day);
                Directory.CreateDirectory(dir);
                string[] files = Directory.GetFiles(dir, "*.json");
                Array.Sort(files);
                if (files.Length > 0)
                {
                    DateTime last = File.GetLastWriteTime(files[files.Length - 1]);
                    if ((now - last).TotalSeconds < 45) return;
                }
                Dictionary<string, object> doc = new Dictionary<string, object>();
                doc["schemaVersion"] = "qp.raw.v1";
                doc["capturedAt"] = now.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);
                doc["tradeDate"] = s.tradeDate ?? "";
                doc["sourceSummary"] = s.sourceSummary ?? "";
                doc["payload"] = s;
                string path = Path.Combine(dir, now.ToString("HHmmss_fff", CultureInfo.InvariantCulture) + ".json");
                File.WriteAllText(path, CleanJson(Api.Serialize(doc)), new UTF8Encoding(false));
                files = Directory.GetFiles(dir, "*.json");
                Array.Sort(files);
                for (int i = 0; i < files.Length - 4; i++) { try { File.Delete(files[i]); } catch { } }
            }
            catch { }
        }

        public static List<QpPitRecord> LoadHistory()
        {
            List<QpPitRecord> list = new List<QpPitRecord>();
            try
            {
                if (!File.Exists(HistoryPath)) return list;
                string txt = File.ReadAllText(HistoryPath, Encoding.UTF8);
                if (string.IsNullOrEmpty(txt.Trim())) return list;
                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = 8 * 1024 * 1024;
                List<QpPitRecord> loaded = js.Deserialize<List<QpPitRecord>>(txt);
                if (loaded != null) list = loaded;
            }
            catch { }
            return list;
        }

        // 标准化 PIT 索引：按交易日记录当时最终快照的来源、质量分和 schema 版本。
        public static void SaveIndex(QuoteSnapshot s, string dayDir)
        {
            try
            {
                if (s == null || string.IsNullOrEmpty(s.tradeDate)) return;
                string day = s.tradeDate;
                if (!Regex.IsMatch(day, @"^\d{4}-\d{2}-\d{2}$")) return;
                List<QpPitRecord> list = LoadHistory();
                QpPitRecord rec = null;
                for (int i = 0; i < list.Count; i++) if (list[i] != null && list[i].date == day) { rec = list[i]; break; }
                if (rec == null) { rec = new QpPitRecord(); rec.date = day; list.Add(rec); }
                rec.tradeDate = s.tradeDate ?? "";
                rec.fetchedAt = s.fetchedAt ?? "";
                rec.schemaVersion = s.schemaVersion ?? "";
                rec.source = s.sourceSummary ?? "";
                rec.qualityScore = s.quality != null ? s.quality.score : 0;
                rec.qualityLevel = s.quality != null ? s.quality.level : "";
                rec.dataComplete = s.dataComplete;
                rec.scTotal = s.scTotal;
                rec.snapshotPath = "data/" + day + "/latest.json";
                list.Sort(delegate(QpPitRecord a, QpPitRecord b) { return string.CompareOrdinal(a.date ?? "", b.date ?? ""); });
                if (list.Count > 500) list.RemoveRange(0, list.Count - 500);
                if (!Directory.Exists(PitRoot)) Directory.CreateDirectory(PitRoot);
                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = 8 * 1024 * 1024;
                File.WriteAllText(HistoryPath, js.Serialize(list), new UTF8Encoding(false));
            }
            catch { }
        }

        // PIT 取数：只允许读取 <= asOf 的历史快照，且快照自身交易日不得晚于 asOf。
        public static QuoteSnapshot LoadAsOf(string asOfDate)
        {
            try
            {
                if (string.IsNullOrEmpty(asOfDate)) return null;
                List<QpPitRecord> list = LoadHistory();
                list.Sort(delegate(QpPitRecord a, QpPitRecord b) { return string.CompareOrdinal(b.date ?? "", a.date ?? ""); });
                foreach (QpPitRecord r in list)
                {
                    if (r == null || string.IsNullOrEmpty(r.date)) continue;
                    if (string.CompareOrdinal(r.date, asOfDate) > 0) continue;
                    string path = Path.Combine(Path.Combine(DataRoot, r.date), "latest.json");
                    QuoteSnapshot s = SnapshotJson.ParseFile(path);
                    if (s == null) continue;
                    if (!string.IsNullOrEmpty(s.tradeDate) && string.CompareOrdinal(s.tradeDate, asOfDate) > 0) continue;
                    return s;
                }
            }
            catch { }
            return null;
        }

        public static int RawCount()
        {
            try
            {
                string dir = Path.Combine(DataRoot, "raw");
                if (!Directory.Exists(dir)) return 0;
                int n = 0;
                foreach (string d in Directory.GetDirectories(dir)) n += Directory.GetFiles(d, "*.json").Length;
                return n;
            }
            catch { return 0; }
        }
    }

    static class QpDataQuality
    {
        public const string SchemaVersion = "qp.snapshot.v37";

        public static List<string> CleanSnapshot(QuoteSnapshot s, DateTime now)
        {
            List<string> notes = new List<string>();
            if (s == null) return notes;
            try
            {
                // 去重：指数按代码，板块按名称，基金按代码；重复项只保留第一条。
                if (s.indices != null)
                {
                    HashSet<string> seen = new HashSet<string>();
                    List<IndexRow> kept = new List<IndexRow>();
                    foreach (IndexRow r in s.indices)
                    {
                        if (r == null || string.IsNullOrEmpty(r.code)) continue;
                        if (!seen.Add(r.code)) { notes.Add("指数重复项已丢弃：" + r.code); continue; }
                        if (!double.IsNaN(r.pct) && Math.Abs(r.pct) > 50) { notes.Add("指数涨跌幅异常已置空：" + r.code); r.pct = double.NaN; }
                        kept.Add(r);
                    }
                    if (kept.Count != s.indices.Count) s.indices = kept;
                }
                DedupeBoards(s.indTop, "行业涨幅榜", notes);
                DedupeBoards(s.indBot, "行业跌幅榜", notes);
                DedupeBoards(s.conTop, "概念涨幅榜", notes);
                DedupeBoards(s.conBot, "概念跌幅榜", notes);
                if (s.funds != null)
                {
                    HashSet<string> seen = new HashSet<string>();
                    List<FundRow> kept = new List<FundRow>();
                    foreach (FundRow f in s.funds)
                    {
                        if (f == null || string.IsNullOrEmpty(f.code)) continue;
                        if (!seen.Add(f.code)) { notes.Add("基金重复项已丢弃：" + f.code); continue; }
                        if (!double.IsNaN(f.pct) && Math.Abs(f.pct) > 100) { notes.Add("基金估算涨幅异常已置空：" + f.code); f.pct = double.NaN; }
                        kept.Add(f);
                    }
                    if (kept.Count != s.funds.Count) s.funds = kept;
                }
                if (s.amount < 0) { s.amount = 0; notes.Add("成交额负数已归零"); }
                if (s.estAmount < 0) { s.estAmount = 0; notes.Add("预估成交额负数已归零"); }
                if (s.up < 0) { s.up = 0; notes.Add("上涨家数负数已归零"); }
                if (s.down < 0) { s.down = 0; notes.Add("下跌家数负数已归零"); }
                if (!double.IsNaN(s.zt) && s.zt < 0) { s.zt = double.NaN; notes.Add("涨停家数负数已置空"); }
                if (!double.IsNaN(s.dt) && s.dt < 0) { s.dt = double.NaN; notes.Add("跌停家数负数已置空"); }
                if (!double.IsNaN(s.shPrice) && s.shPrice <= 0) { s.shPrice = double.NaN; notes.Add("上证指数价格非正已置空"); }
                if (!double.IsNaN(s.hs300Price) && s.hs300Price <= 0) { s.hs300Price = double.NaN; notes.Add("沪深300价格非正已置空"); }
                if (s.scTotal > 100) { s.scTotal = 100; notes.Add("评分超过 100 已截断"); }
                if (!string.IsNullOrEmpty(s.time) && !Regex.IsMatch(s.time, @"^\d{2}:\d{2}(:\d{2})?$")) { notes.Add("快照时间格式异常：" + s.time); }

                string td = s.tradeDate ?? "";
                if (td.Length == 0)
                {
                    notes.Add("交易日缺失");
                }
                else if (!Regex.IsMatch(td, @"^\d{4}-\d{2}-\d{2}$"))
                {
                    notes.Add("交易日格式异常：" + td);
                }
                else
                {
                    DateTime date;
                    if (!DateTime.TryParseExact(td, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
                    {
                        notes.Add("交易日无效：" + td);
                    }
                    else
                    {
                        if (date.Date > now.Date) notes.Add("快照交易日 " + td + " 晚于当前日期（PIT 防未来数据）");
                        else if (!QpTradeCalendar.IsWeekday(date)) notes.Add("快照交易日 " + td + " 落在周末");
                        else if (QpDataCalendar.HasYear(date.Year) && !QpDataCalendar.IsTradingDay(date)) notes.Add("快照交易日 " + td + " 不在交易日历内");
                    }
                }
            }
            catch { }
            return notes;
        }

        static void DedupeBoards(List<BoardRow> list, string label, List<string> notes)
        {
            if (list == null) return;
            HashSet<string> seen = new HashSet<string>();
            List<BoardRow> kept = new List<BoardRow>();
            foreach (BoardRow b in list)
            {
                if (b == null || string.IsNullOrEmpty(b.name)) continue;
                if (!seen.Add(b.name)) { notes.Add(label + "重复项已丢弃：" + b.name); continue; }
                kept.Add(b);
            }
            if (kept.Count != list.Count) { list.Clear(); list.AddRange(kept); }
        }

        static QpSourceTrace Trace(string metric, string primary, string used, int ttl, string status, string note)
        {
            QpSourceTrace t = new QpSourceTrace();
            t.metric = metric; t.primary = primary; t.used = string.IsNullOrEmpty(used) ? "无" : used;
            t.ttlSec = ttl; t.status = status; t.note = note ?? "";
            t.fallback = !string.Equals(NormalizeSource(t.used), NormalizeSource(primary), StringComparison.Ordinal);
            return t;
        }

        static string NormalizeSource(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            if (name.IndexOf("东方财富") >= 0 || name.IndexOf("东财") >= 0) return "em";
            if (name.IndexOf("腾讯") >= 0) return "tencent";
            if (name.IndexOf("同花顺") >= 0) return "ths";
            if (name.IndexOf("新浪") >= 0) return "sina";
            if (name.IndexOf("Tushare") >= 0) return "tushare";
            return name;
        }

        public static QpQualityReport Build(QuoteSnapshot s, DateTime now, string indexUsed, string klineSrc, string poolUsed, List<string> cleanNotes)
        {
            QpQualityReport q = new QpQualityReport();
            q.generatedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            q.tradeDate = s.tradeDate ?? "";
            q.fetchedAt = s.fetchedAt ?? "";
            q.schemaVersion = SchemaVersion;
            q.cleanNotes = cleanNotes ?? new List<string>();
            if (s.indices == null) s.indices = new List<IndexRow>();
            if (s.funds == null) s.funds = new List<FundRow>();

            int score = 100;
            List<string> reasons = new List<string>();
            bool hardFail = false;

            // 1) 基础元数据 PIT / 交易日 / 陈旧校验
            string today = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            DateTime tdParsed = DateTime.MinValue;
            bool tdValid = !string.IsNullOrEmpty(q.tradeDate) && DateTime.TryParseExact(q.tradeDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out tdParsed);
            if (!tdValid)
            {
                hardFail = true; score -= 40; reasons.Add("交易日缺失或格式无效");
            }
            else
            {
                if (string.CompareOrdinal(q.tradeDate, today) > 0)
                {
                    hardFail = true; score -= 50; q.stale = true; reasons.Add("行情快照日期晚于当前日期，PIT 防未来数据校验失败");
                }
                else if (q.tradeDate != today)
                {
                    q.stale = true;
                    if (now.TimeOfDay >= new TimeSpan(14, 30, 0))
                    {
                        hardFail = true; score -= 30; reasons.Add("行情快照日期 " + q.tradeDate + " 不是今日 " + today + "，14:30 后未刷新按过期处理");
                    }
                    else
                    {
                        score -= 10; reasons.Add("盘前旧快照（" + q.tradeDate + "），仅预演");
                    }
                }
                if (!QpDataCalendar.IsTradingDay(tdParsed))
                {
                    if (QpDataCalendar.HasYear(tdParsed.Year)) { score -= 10; reasons.Add("快照交易日 " + q.tradeDate + " 不在交易日历内"); }
                }
            }

            // 2) 分项质量卡
            List<QpQualityItem> items = new List<QpQualityItem>();
            List<QpSourceTrace> traces = new List<QpSourceTrace>();

            string idxStatus = s.indices.Count >= 3 ? "PASS" : (s.indices.Count > 0 ? "WARN" : "FAIL");
            items.Add(Item("指数快照", idxStatus, indexUsed, idxStatus != "PASS", 120, "指数 " + s.indices.Count + " 项"));
            traces.Add(Trace("指数快照", "东方财富指数", indexUsed, 120, idxStatus, "指数 " + s.indices.Count + " 项"));
            if (idxStatus == "FAIL") { hardFail = true; score -= 30; reasons.Add("指数快照为空"); }
            else if (idxStatus == "WARN") { score -= 8; reasons.Add("指数数量不足"); }

            bool breadthOk = s.up + s.down > 0 && s.amount > 0;
            string breadthUsed = string.IsNullOrEmpty(indexUsed) || indexUsed == "无数据" ? "无" : indexUsed;
            items.Add(Item("涨跌家数", breadthOk ? "PASS" : "WARN", breadthUsed, breadthUsed != "东方财富", 120, breadthOk ? ("上涨 " + s.up.ToString("F0", CultureInfo.InvariantCulture) + " / 下跌 " + s.down.ToString("F0", CultureInfo.InvariantCulture)) : "涨跌家数或成交额缺失"));
            traces.Add(Trace("涨跌家数", "东方财富指数", breadthUsed, 120, breadthOk ? "PASS" : "WARN", "含成交额与涨跌统计"));
            if (!breadthOk) { score -= 10; reasons.Add("涨跌家数或成交额缺失"); }

            string kUsed = KlineSourceName(klineSrc);
            bool klineOk = !double.IsNaN(s.ma20) && !double.IsNaN(s.hsMa20);
            bool klineFallback = kUsed != "东方财富K线";
            items.Add(Item("K线/趋势", klineOk ? "PASS" : "WARN", kUsed, klineFallback, 3600, klineOk ? ("MA20 " + s.ma20.ToString("F2", CultureInfo.InvariantCulture) + " / " + s.hsMa20.ToString("F2", CultureInfo.InvariantCulture)) : "MA20 缺失"));
            traces.Add(Trace("K线/趋势", "东方财富K线", kUsed, 3600, klineOk ? "PASS" : "WARN", klineSrc == "" ? "未取到 K 线" : ("来源 " + klineSrc)));
            if (!klineOk) { score -= 12; reasons.Add("K线/趋势数据缺失"); }
            else if (klineFallback) { score -= 8; reasons.Add("K线使用兜底来源：" + kUsed); }

            bool poolOk = !double.IsNaN(s.zt) && !double.IsNaN(s.dt);
            string pUsed = string.IsNullOrEmpty(poolUsed) ? (poolOk ? "东方财富" : "无") : poolUsed;
            items.Add(Item("涨停跌停/情绪", poolOk ? "PASS" : "WARN", pUsed, NormalizeSource(pUsed) != "em", 120, poolOk ? ("涨停 " + s.zt.ToString("F0", CultureInfo.InvariantCulture) + " / 跌停 " + s.dt.ToString("F0", CultureInfo.InvariantCulture)) : "涨停/跌停池缺失"));
            traces.Add(Trace("涨停跌停/情绪", "东方财富涨跌停池", pUsed, 120, poolOk ? "PASS" : "WARN", "情绪评分依据"));
            if (!poolOk) { score -= 12; reasons.Add("涨停/跌停数据缺失"); }

            bool flowOk = !double.IsNaN(s.mainFlow);
            items.Add(Item("主力资金流", flowOk ? "PASS" : "WARN", flowOk ? "东方财富资金流" : "无", false, 120, flowOk ? "主力净流入可得" : "主力净流入缺失（非评分核心）"));
            traces.Add(Trace("主力资金流", "东方财富资金流", flowOk ? "东方财富资金流" : "无", 120, flowOk ? "PASS" : "WARN", "可选观察指标"));

            int lineN = 0;
            if (!double.IsNaN(s.pctGrid)) lineN++;
            if (!double.IsNaN(s.pctMetal)) lineN++;
            if (!double.IsNaN(s.pctGold)) lineN++;
            if (!double.IsNaN(s.pctNdx)) lineN++;
            string bUsed = string.IsNullOrEmpty(s.boardSource) ? (lineN >= 3 ? "东方财富" : "无") : (s.boardSource == "新浪" ? "新浪行业映射" : "东方财富行业/概念");
            if (s.warnings != null && s.warnings.IndexOf("东财限流", StringComparison.Ordinal) >= 0 && bUsed.IndexOf("新浪") >= 0) bUsed = "新浪行业映射(近似)";
            bool boardsOk = lineN >= 4;
            items.Add(Item("行业/概念/四线", boardsOk ? "PASS" : "WARN", bUsed, NormalizeSource(bUsed) != "em", 300, "四线可用 " + lineN + "/4"));
            traces.Add(Trace("行业/概念/四线", "东方财富行业/概念", bUsed, 300, boardsOk ? "PASS" : "WARN", "黄金/有色/纳指/网格"));
            if (!boardsOk) { score -= 10; reasons.Add("行业/概念四线仅 " + lineN + "/4"); }
            else if (NormalizeSource(bUsed) != "em") { score -= 8; reasons.Add("板块来源降级：" + bUsed); }

            bool fundsOk = s.funds != null && s.funds.Count > 0;
            string fUsed = fundsOk ? ((s.warnings != null && s.warnings.IndexOf("东财限流", StringComparison.Ordinal) >= 0) ? "新浪行业映射+持仓穿透" : "东财/持仓穿透") : "无";
            items.Add(Item("持仓估值", fundsOk ? "PASS" : "WARN", fUsed, NormalizeSource(fUsed) != "em", 300, "基金估算 " + (s.funds == null ? 0 : s.funds.Count) + " 只"));
            traces.Add(Trace("持仓估值", "东方财富行业/持仓穿透", fUsed, 300, fundsOk ? "PASS" : "WARN", "持仓列表穿透估算"));
            if (!fundsOk) { score -= 10; reasons.Add("持仓估值缺失"); }

            // 2.1) 双源核验（v4.1 P0）：新鲜冲突才触发质量 WARN；未核验不扣分、不阻断
            try
            {
                QpCrossCheckReport xr = QpCrossCheckService.LoadLatest();
                if (xr == null || xr.items == null || xr.items.Count == 0)
                {
                    items.Add(Item("双源核验", "UNVERIFIED", "交易所官方/新浪备源", false, 86400, "尚未核验（不阻断）"));
                }
                else
                {
                    bool xfresh = QpCrossCheckService.IsFresh(xr, now);
                    string xstatus = xr.warnCount > 0 ? (xfresh ? "WARN" : "UNVERIFIED") : (xr.passCount > 0 ? "PASS" : "UNVERIFIED");
                    string xmsg = xr.SummaryText() + (xfresh ? "" : "（报告已过期，不扣分）");
                    items.Add(Item("双源核验", xstatus, "交易所官方/新浪备源", xstatus == "WARN", 86400, xmsg));
                    string xrReason;
                    if (QpCrossCheckService.IsFreshWarn(xr, now, out xrReason))
                    {
                        score = Math.Max(0, score - 15);
                        reasons.Insert(0, xrReason);
                    }
                }
            }
            catch { }

            // 3) 完整度 / 告警 / 来源降级
            if (s.dataComplete <= 2) { hardFail = true; score -= 25; reasons.Add("核心数据完整度仅 " + s.dataComplete + "/5"); }
            else if (s.dataComplete < 5) { score -= 8; reasons.Add("数据完整度 " + s.dataComplete + "/5" + (string.IsNullOrEmpty(s.dataMissing) ? "" : "（缺 " + s.dataMissing + "）")); }
            if (!string.IsNullOrEmpty(s.warnings))
            {
                score -= 5;
                reasons.Add("告警：" + s.warnings.Replace("\r", " ").Replace("\n", "；"));
            }
            if (cleanNotes != null && cleanNotes.Count > 0)
            {
                foreach (string n in cleanNotes)
                {
                    if (!string.IsNullOrEmpty(n) && n.IndexOf("交易日", StringComparison.Ordinal) >= 0 && n.IndexOf("晚于当前日期", StringComparison.Ordinal) >= 0) continue;
                }
                if (score > 0) score = Math.Max(0, score - Math.Min(6, cleanNotes.Count));
            }
            if (score < 0) score = 0;
            if (score > 100) score = 100;

            // 4) 最终等级：质量分<60 或硬错误 => FAIL；<90 或有降级/告警 => WARN；否则 PASS
            string level = hardFail ? "FAIL" : ((score < 90 || reasons.Count > 0) ? "WARN" : "PASS");
            if (level == "WARN" && score < 60) level = "FAIL";

            q.score = score;
            q.level = level;
            q.allowBuyExecutable = level == "PASS";
            q.allowSellExecutable = level != "FAIL";
            q.items = items;
            q.reasons = reasons;
            q.summary = reasons.Count == 0 ? "质量分 " + score + "，数据源与时效检查通过" : ("质量分 " + score + "、" + level + "：" + string.Join("；", reasons.GetRange(0, Math.Min(2, reasons.Count)).ToArray()));
            s.dataSources = traces;
            return q;
        }

        static QpQualityItem Item(string metric, string status, string source, bool fallback, int ttl, string message)
        {
            QpQualityItem it = new QpQualityItem();
            it.metric = metric; it.status = status; it.source = string.IsNullOrEmpty(source) ? "无" : source;
            it.fallback = fallback; it.ttlSec = ttl; it.message = message ?? "";
            return it;
        }

        static string KlineSourceName(string klineSrc)
        {
            if (klineSrc == "em") return "东方财富K线";
            if (klineSrc == "ths") return "同花顺K线";
            if (klineSrc == "sina") return "新浪K线";
            if (klineSrc == "tushare") return "Tushare缓存";
            return "无";
        }

        public static void FinalizeSnapshot(QuoteSnapshot s, DateTime now, string indexUsed, string klineSrc, string poolUsed)
        {
            if (s == null) return;
            s.schemaVersion = SchemaVersion;
            s.fetchedAt = now.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);
            if (string.IsNullOrEmpty(s.snapshotSource)) s.snapshotSource = string.IsNullOrEmpty(indexUsed) ? "无" : indexUsed;
            List<string> notes = CleanSnapshot(s, now);
            s.quality = Build(s, now, indexUsed, klineSrc, poolUsed, notes);
            try { QpDataRoutingService.ObserveQuality(s.quality, now); } catch { }
        }
    }
}
