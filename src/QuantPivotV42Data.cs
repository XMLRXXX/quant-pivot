using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace QuantPivot
{
    // ======================= v4.2 第一批：数据源能力路由 / 体检 2.0 / 快照指纹 / Tushare 净值核验 =======================

    class QpProviderHealth
    {
        public string provider = "";
        public string dataset = "";
        public string status = "UNKNOWN"; // UNKNOWN / OK / FAIL / CIRCUIT_OPEN / UNCONFIGURED
        public string lastSuccess = "";
        public string lastFailure = "";
        public int failStreak = 0;
        public int okCount = 0;
        public int failCount = 0;
        public string circuitUntil = "";
        public double latencyMs = double.NaN;
        public string lastError = "";
        public int lastRows = 0;
        public string lastRange = "";
        public string lastSha256 = "";
    }

    class QpSourceHealthDoc
    {
        public string schemaVersion = "qp.sourcehealth.v1";
        public string updatedAt = "";
        public List<QpProviderHealth> items = new List<QpProviderHealth>();
    }

    static class QpSourceHealthStore
    {
        static readonly object Gate = new object();

        public static string Dir { get { return Path.Combine(Store.DataRoot, "sources"); } }
        public static string HealthPath { get { return Path.Combine(Dir, "health.json"); } }

        static string SafeJson(object o)
        {
            string json = Api.Serialize(o);
            return Regex.Replace(json, @"(?<=[:,\[])\s*(?:NaN|-?Infinity)(?=\s*[,}\]])", "null");
        }

        static void WriteAtomic(string path, string content)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, content, new UTF8Encoding(false));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch { }
        }

        public static QpSourceHealthDoc Load()
        {
            lock (Gate)
            {
                QpSourceHealthDoc doc = null;
                try
                {
                    if (File.Exists(HealthPath))
                        doc = Api.Deserialize<QpSourceHealthDoc>(File.ReadAllText(HealthPath, Encoding.UTF8));
                }
                catch { doc = null; }
                if (doc == null) doc = new QpSourceHealthDoc();
                if (doc.items == null) doc.items = new List<QpProviderHealth>();
                return doc;
            }
        }

        public static void Save(QpSourceHealthDoc doc)
        {
            lock (Gate)
            {
                if (doc == null) return;
                doc.updatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                WriteAtomic(HealthPath, SafeJson(doc));
            }
        }

        static QpProviderHealth Find(QpSourceHealthDoc doc, string provider, string dataset)
        {
            foreach (QpProviderHealth h in doc.items)
            {
                if (h == null) continue;
                if (h.provider == provider && h.dataset == dataset) return h;
            }
            return null;
        }

        public static QpProviderHealth Get(string provider, string dataset)
        {
            QpSourceHealthDoc doc = Load();
            QpProviderHealth h = Find(doc, provider, dataset);
            return h;
        }

        public static void Record(string provider, string dataset, bool ok, double latencyMs, int rows, string range, string sha256, string error, DateTime now)
        {
            if (string.IsNullOrEmpty(provider) || string.IsNullOrEmpty(dataset)) return;
            lock (Gate)
            {
                QpSourceHealthDoc doc = Load();
                QpProviderHealth h = Find(doc, provider, dataset);
                if (h == null)
                {
                    h = new QpProviderHealth();
                    h.provider = provider; h.dataset = dataset;
                    doc.items.Add(h);
                }
                string ts = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                h.latencyMs = latencyMs;
                h.lastRows = rows;
                h.lastRange = range ?? "";
                if (!string.IsNullOrEmpty(sha256)) h.lastSha256 = sha256;
                if (ok)
                {
                    h.status = "OK"; h.lastSuccess = ts; h.failStreak = 0; h.okCount++; h.circuitUntil = ""; h.lastError = "";
                }
                else
                {
                    h.lastFailure = ts; h.failCount++; h.failStreak++;
                    string e = (error ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
                    if (e.Length > 160) e = e.Substring(0, 160);
                    h.lastError = e;
                    if (h.failStreak >= 3)
                    {
                        h.status = "CIRCUIT_OPEN";
                        h.circuitUntil = now.AddMinutes(5).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                    }
                    else h.status = "FAIL";
                }
                doc.updatedAt = ts;
                WriteAtomic(HealthPath, SafeJson(doc));
            }
        }

        public static bool IsCircuitOpen(QpProviderHealth h, DateTime now)
        {
            if (h == null || h.status != "CIRCUIT_OPEN" || string.IsNullOrEmpty(h.circuitUntil)) return false;
            DateTime until;
            if (!DateTime.TryParseExact(h.circuitUntil, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out until)) return false;
            return until > now;
        }

        public static void Clear(string provider, string dataset)
        {
            lock (Gate)
            {
                QpSourceHealthDoc doc = Load();
                for (int i = doc.items.Count - 1; i >= 0; i--)
                    if (doc.items[i] != null && doc.items[i].provider == provider && doc.items[i].dataset == dataset) doc.items.RemoveAt(i);
                Save(doc);
            }
        }
    }

    class QpRouteHop
    {
        public string providerId = "";
        public string providerName = "";
        public int priority = 1;
        public string state = "UNKNOWN"; // OK / DEGRADED / FAIL / CIRCUIT_OPEN / UNKNOWN / UNCONFIGURED
        public string reason = "";
        public string lastSuccess = "";
        public string circuitUntil = "";
        public string lastGood = "";
    }

    class QpDataRoute
    {
        public string dataset = "";
        public bool declared = false;
        public bool failClosed = true;
        public string note = "";
        public List<QpRouteHop> hops = new List<QpRouteHop>();
    }

    static class QpDataRoutingService
    {
        // 数据集 -> 有序来源链。未登记的数据集一律 fail-closed（不允许悄悄进入证据卡/执行解释）。
        static readonly string[][] RouteTable = new string[][]
        {
            new string[] { "指数快照", "em_index", "tencent_index", "ths_index", "sina_index" },
            new string[] { "涨跌家数", "em_index", "tencent_index", "ths_index" },
            new string[] { "K线/趋势", "em_kline", "ths_kline", "sina_kline", "tushare_kline" },
            new string[] { "涨停跌停/情绪", "em_pool" },
            new string[] { "主力资金流", "em_flow" },
            new string[] { "行业/概念/四线", "em_boards", "sina_boards" },
            new string[] { "持仓估值", "em_nav" },
            new string[] { "基金净值核验", "tushare_fund_nav" },
            new string[] { "基金季报持仓", "tushare_fund_portfolio" }
        };

        public static QpSourceSpec SpecById(string id)
        {
            foreach (QpSourceSpec s in QpDataSourceRegistry.All) if (s != null && s.id == id) return s;
            return null;
        }

        public static int IndexOfSpec(string[] ids, string id)
        {
            if (ids == null) return -1;
            for (int i = 0; i < ids.Length; i++) if (ids[i] == id) return i;
            return -1;
        }

        public static List<string> Datasets()
        {
            List<string> list = new List<string>();
            foreach (string[] row in RouteTable) list.Add(row[0]);
            return list;
        }

        public static QpDataRoute RouteFor(string dataset, DateTime now)
        {
            QpDataRoute r = new QpDataRoute();
            r.dataset = dataset ?? "";
            string[] ids = null;
            foreach (string[] row in RouteTable) if (row[0] == dataset) { ids = row; break; }
            if (ids == null)
            {
                r.declared = false; r.failClosed = true; r.note = "未声明的数据集：证据卡/路由审计按 fail-closed 处理，不视为可用。";
                return r;
            }
            r.declared = true; r.failClosed = false;
            QpSourceHealthDoc doc = QpSourceHealthStore.Load();
            for (int i = 1; i < ids.Length; i++)
            {
                QpSourceSpec sp = SpecById(ids[i]);
                QpRouteHop h = new QpRouteHop();
                h.providerId = ids[i];
                h.providerName = sp == null ? ids[i] : sp.name;
                h.priority = sp == null ? i : sp.priority;
                QpProviderHealth ph = null;
                foreach (QpProviderHealth x in doc.items)
                    if (x != null && x.provider == ids[i] && x.dataset == dataset) { ph = x; break; }
                if (ids[i] == "tushare_fund_nav" || ids[i] == "tushare_fund_portfolio")
                {
                    if (!TushareKeyStore.HasKey()) { h.state = "UNCONFIGURED"; h.reason = "未配置 Tushare Token（可选源，不阻断）"; }
                    else if (ph == null) { h.state = "UNKNOWN"; h.reason = "已配置 Token，尚未运行核验"; }
                    else if (QpSourceHealthStore.IsCircuitOpen(ph, now)) { h.state = "CIRCUIT_OPEN"; h.reason = "连续失败熔断至 " + ph.circuitUntil; h.circuitUntil = ph.circuitUntil; }
                    else if (ph.status == "OK") { h.state = "OK"; h.reason = "最近成功 " + ph.lastSuccess; h.lastSuccess = ph.lastSuccess; }
                    else { h.state = "FAIL"; h.reason = string.IsNullOrEmpty(ph.lastError) ? "最近失败" : ph.lastError; }
                    h.lastGood = LastGoodText(ph);
                    r.hops.Add(h);
                    continue;
                }
                if (ph == null) { h.state = "UNKNOWN"; h.reason = "尚无运行记录（未验证）"; }
                else if (QpSourceHealthStore.IsCircuitOpen(ph, now)) { h.state = "CIRCUIT_OPEN"; h.reason = "连续失败熔断至 " + ph.circuitUntil; h.circuitUntil = ph.circuitUntil; }
                else if (ph.status == "OK") { h.state = i == 1 ? "OK" : "DEGRADED"; h.reason = "最近成功 " + ph.lastSuccess; h.lastSuccess = ph.lastSuccess; }
                else { h.state = "FAIL"; h.reason = string.IsNullOrEmpty(ph.lastError) ? "最近失败" : ph.lastError; }
                h.lastGood = LastGoodText(ph);
                r.hops.Add(h);
            }
            r.note = r.hops.Count == 0 ? "无可路由来源（fail-closed）" : "按声明优先级取首个可用来源；熔断/未验证来源不进入证据链。";
            return r;
        }

        static string LastGoodText(QpProviderHealth ph)
        {
            if (ph == null || string.IsNullOrEmpty(ph.lastSuccess)) return "";
            string x = "last-good " + ph.lastSuccess;
            if (ph.lastRows > 0) x += " · " + ph.lastRows + " 行";
            if (!string.IsNullOrEmpty(ph.lastRange)) x += " · " + ph.lastRange;
            if (!string.IsNullOrEmpty(ph.lastSha256)) x += " · SHA " + QpSnapshotDigestService.Short(ph.lastSha256);
            return x;
        }

        public static List<QpDataRoute> BuildRoutes(DateTime now)
        {
            List<QpDataRoute> list = new List<QpDataRoute>();
            foreach (string[] row in RouteTable) list.Add(RouteFor(row[0], now));
            return list;
        }

        // 把一次快照质量报告映射为各来源的运行时健康（成功/降级/失败），用于体检 2.0 的最近成功/失败与熔断。
        public static void ObserveQuality(QpQualityReport q, DateTime now)
        {
            if (q == null || q.items == null) return;
            foreach (QpQualityItem it in q.items)
            {
                if (it == null || it.metric == "双源核验") continue;
                QpDataRoute route = RouteFor(it.metric, now);
                if (!route.declared || route.hops.Count == 0) continue;
                string primary = route.hops[0].providerId;
                bool usedNone = string.IsNullOrEmpty(it.source) || it.source == "无";
                if (usedNone || it.status == "FAIL")
                {
                    QpSourceHealthStore.Record(primary, it.metric, false, double.NaN, 0, "", "", "快照分项：" + it.message, now);
                    continue;
                }
                string usedId = ResolveUsedProvider(route, it.source);
                bool primaryUsed = usedId == primary;
                if (primaryUsed)
                {
                    QpSourceHealthStore.Record(primary, it.metric, it.status != "FAIL", double.NaN, 0, q.tradeDate, "", it.status == "PASS" ? "" : it.message, now);
                }
                else
                {
                    QpSourceHealthStore.Record(primary, it.metric, false, double.NaN, 0, "", "", "已降级至 " + it.source, now);
                    if (!string.IsNullOrEmpty(usedId))
                        QpSourceHealthStore.Record(usedId, it.metric, true, double.NaN, 0, q.tradeDate, "", "降级来源（" + it.message + "）", now);
                }
            }
        }

        static string ResolveUsedProvider(QpDataRoute route, string used)
        {
            string u = used ?? "";
            foreach (QpRouteHop h in route.hops)
            {
                QpSourceSpec sp = SpecById(h.providerId);
                if (sp == null) continue;
                if (u.IndexOf(sp.name, StringComparison.Ordinal) >= 0) return sp.id;
            }
            if (u.IndexOf("东财", StringComparison.Ordinal) >= 0 || u.IndexOf("东方财富", StringComparison.Ordinal) >= 0)
            {
                foreach (QpRouteHop h in route.hops) if (h.providerId.StartsWith("em_", StringComparison.Ordinal)) return h.providerId;
            }
            if (u.IndexOf("新浪", StringComparison.Ordinal) >= 0)
            {
                foreach (QpRouteHop h in route.hops) if (h.providerId.StartsWith("sina_", StringComparison.Ordinal)) return h.providerId;
            }
            if (u.IndexOf("腾讯", StringComparison.Ordinal) >= 0)
            {
                foreach (QpRouteHop h in route.hops) if (h.providerId.StartsWith("tencent_", StringComparison.Ordinal)) return h.providerId;
            }
            if (u.IndexOf("同花顺", StringComparison.Ordinal) >= 0)
            {
                foreach (QpRouteHop h in route.hops) if (h.providerId.StartsWith("ths_", StringComparison.Ordinal)) return h.providerId;
            }
            if (u.IndexOf("Tushare", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                foreach (QpRouteHop h in route.hops) if (h.providerId.StartsWith("tushare_", StringComparison.Ordinal)) return h.providerId;
            }
            return "";
        }
    }

    class QpSnapshotDigest
    {
        public string dataset = "";
        public int rows = 0;
        public string rangeStart = "";
        public string rangeEnd = "";
        public string sha256 = "";
        public string generatedAt = "";
        public string source = "";
        public string note = "";
    }

    class QpSnapshotDigestSet
    {
        public string schemaVersion = "qp.digest.v1";
        public string generatedAt = "";
        public string tradeDate = "";
        public string fetchedAt = "";
        public List<QpSnapshotDigest> items = new List<QpSnapshotDigest>();
    }

    static class QpSnapshotDigestService
    {
        public static string Dir { get { return Path.Combine(Store.DataRoot, "evidence", "snapshots"); } }
        public static string LatestPath { get { return Path.Combine(Dir, "latest.json"); } }

        static string F(double v, int digits)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "NaN";
            return v.ToString("F" + digits, CultureInfo.InvariantCulture);
        }

        public static string Sha256(string text)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] bytes = Encoding.UTF8.GetBytes(text ?? "");
                byte[] hash = sha.ComputeHash(bytes);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        static string Clean(string s)
        {
            return (s ?? "").Replace("|", "/").Replace("\r", " ").Replace("\n", " ").Trim();
        }

        static QpSnapshotDigest Make(string dataset, List<string> rows, string rangeStart, string rangeEnd, string source, string note, string generatedAt)
        {
            QpSnapshotDigest d = new QpSnapshotDigest();
            d.dataset = dataset; d.rows = rows.Count; d.rangeStart = rangeStart ?? ""; d.rangeEnd = rangeEnd ?? "";
            d.source = source ?? ""; d.note = note ?? ""; d.generatedAt = generatedAt ?? "";
            rows.Sort(StringComparer.Ordinal);
            d.sha256 = Sha256(string.Join("\n", rows.ToArray()));
            return d;
        }

        public static QpSnapshotDigestSet Build(QuoteSnapshot s, DateTime now)
        {
            QpSnapshotDigestSet set = new QpSnapshotDigestSet();
            set.generatedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            if (s == null) return set;
            set.tradeDate = s.tradeDate ?? "";
            set.fetchedAt = s.fetchedAt ?? "";
            string td = s.tradeDate ?? "";

            if (s.indices != null)
            {
                List<string> rows = new List<string>();
                foreach (IndexRow r in s.indices)
                {
                    if (r == null) continue;
                    rows.Add(Clean(r.code) + "|" + Clean(r.name) + "|" + F(r.price, 4) + "|" + F(r.pct, 4) + "|" + F(r.amount, 2));
                }
                set.items.Add(Make("指数快照", rows, td, td, s.sourceSummary ?? "", "指数行数=" + rows.Count, set.generatedAt));
            }

            if (s.funds != null)
            {
                List<string> rows = new List<string>();
                foreach (FundRow f in s.funds)
                {
                    if (f == null) continue;
                    rows.Add(Clean(f.code) + "|" + Clean(f.name) + "|" + Clean(f.basis) + "|" + F(f.pct, 4) + "|" + F(f.nav, 4) + "|" + F(f.navPct, 4) + "|" + Clean(f.navDate) + "|" + F(f.amount, 2));
                }
                set.items.Add(Make("持仓估值", rows, td, td, s.sourceSummary ?? "", "基金估算行数=" + rows.Count, set.generatedAt));
            }

            {
                List<string> rows = new List<string>();
                AppendBoardRows(rows, "行业涨幅", s.indTop);
                AppendBoardRows(rows, "行业跌幅", s.indBot);
                AppendBoardRows(rows, "概念涨幅", s.conTop);
                AppendBoardRows(rows, "概念跌幅", s.conBot);
                set.items.Add(Make("行业/概念/四线", rows, td, td, s.boardSource ?? "", "板块行数=" + rows.Count + "；四线 " + F(s.pctGrid, 3) + "/" + F(s.pctMetal, 3) + "/" + F(s.pctGold, 3) + "/" + F(s.pctNdx, 3), set.generatedAt));
            }

            {
                List<string> rows = new List<string>();
                rows.Add("tradeDate=" + Clean(s.tradeDate));
                rows.Add("time=" + Clean(s.time));
                rows.Add("up=" + F(s.up, 0) + ";down=" + F(s.down, 0) + ";zt=" + F(s.zt, 0) + ";dt=" + F(s.dt, 0));
                rows.Add("amount=" + F(s.amount, 2) + ";est=" + F(s.estAmount, 2) + ";avg5=" + F(s.avg5Amount, 2) + ";flow=" + F(s.mainFlow, 2));
                rows.Add("sh=" + F(s.shPrice, 4) + ";shPct=" + F(s.shPct, 4) + ";hs300=" + F(s.hs300Price, 4) + ";hs300Pct=" + F(s.hs300Pct, 4));
                rows.Add("ma20=" + F(s.ma20, 4) + ";hsMa20=" + F(s.hsMa20, 4) + ";ma60=" + F(s.ma60, 4) + ";hsMa60=" + F(s.hsMa60, 4));
                rows.Add("score=" + s.scTotal.ToString(CultureInfo.InvariantCulture) + ";band=" + Clean(s.band) + ";complete=" + s.dataComplete.ToString(CultureInfo.InvariantCulture));
                set.items.Add(Make("市场汇总", rows, td, td, string.IsNullOrEmpty(s.snapshotSource) ? (s.sourceSummary ?? "") : s.snapshotSource, "行情汇总字段", set.generatedAt));
            }
            return set;
        }

        static void AppendBoardRows(List<string> rows, string prefix, List<BoardRow> list)
        {
            if (list == null) return;
            foreach (BoardRow b in list) if (b != null) rows.Add(prefix + "|" + Clean(b.name) + "|" + F(b.pct, 4));
        }

        public static void SaveLatest(QpSnapshotDigestSet set)
        {
            if (set == null) return;
            try
            {
                Directory.CreateDirectory(Dir);
                string json = Api.Serialize(set);
                json = Regex.Replace(json, @"(?<=[:,\[])\s*(?:NaN|-?Infinity)(?=\s*[,}\]])", "null");
                string tmp = LatestPath + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(LatestPath)) File.Delete(LatestPath);
                File.Move(tmp, LatestPath);
            }
            catch { }
        }

        public static QpSnapshotDigestSet LoadLatest()
        {
            try
            {
                if (!File.Exists(LatestPath)) return null;
                return Api.Deserialize<QpSnapshotDigestSet>(File.ReadAllText(LatestPath, Encoding.UTF8));
            }
            catch { return null; }
        }

        // 只读取最近一个交易日目录下的 latest.json，用于 Tushare 第三净值核验；不写盘、不改快照。
        public static QuoteSnapshot LoadLatestSnapshot(DateTime now)
        {
            try
            {
                string today = Path.Combine(Store.DataRoot, now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "latest.json");
                if (File.Exists(today))
                    return Api.Deserialize<QuoteSnapshot>(File.ReadAllText(today, Encoding.UTF8));
                if (!Directory.Exists(Store.DataRoot)) return null;
                string best = "";
                foreach (string dir in Directory.GetDirectories(Store.DataRoot))
                {
                    string nm = Path.GetFileName(dir);
                    if (nm.Length != 10 || nm[4] != '-' || nm[7] != '-') continue;
                    if (string.CompareOrdinal(nm, today) > 0) continue; // 不读取未来日期
                    if (File.Exists(Path.Combine(dir, "latest.json")) && string.CompareOrdinal(nm, best) > 0) best = nm;
                }
                if (best.Length == 0) return null;
                return Api.Deserialize<QuoteSnapshot>(File.ReadAllText(Path.Combine(Store.DataRoot, best, "latest.json"), Encoding.UTF8));
            }
            catch { return null; }
        }

        public static string Short(string sha)
        {
            if (string.IsNullOrEmpty(sha)) return "—";
            return sha.Length <= 12 ? sha : sha.Substring(0, 12);
        }

        public static string FindDigestText(QpSnapshotDigestSet set, string dataset)
        {
            if (set == null || set.items == null) return "缺失";
            foreach (QpSnapshotDigest d in set.items)
                if (d != null && d.dataset == dataset) return d.rows + " 行 · " + (string.IsNullOrEmpty(d.rangeStart) ? "—" : d.rangeStart) + " · SHA256 " + Short(d.sha256);
            return "缺失";
        }
    }

    class QpTushareNavCheck
    {
        public string code = "";
        public string name = "";
        public string status = "UNCONFIGURED"; // PASS / WARN / OK / WARN
        public string navDate = "";
        public double nav = double.NaN;
        public string snapshotDate = "";
        public double snapshotNav = double.NaN;
        public string note = "";
        public string cacheFile = "";
    }

    class QpTushareVerifyReport
    {
        public string schemaVersion = "qp.tushareverify.v1";
        public string generatedAt = "";
        public string status = "UNCONFIGURED";
        public string summary = "";
        public List<QpTushareNavCheck> items = new List<QpTushareNavCheck>();
    }

    // Tushare fund_nav / fund_portfolio 从“候选探测”升级为第三净值核验/备用：
    // - fund_nav 作为场外基金净值的第三观察来源，和当前快照净值比对；结果缓存供离线降级/证据卡引用。
    // - 未配置 Token、权限不足或无快照可对比时标 UNCONFIGURED/OK，不阻断主流程、不改质量分与闸门。
    static class QpTushareFundService
    {
        public static string Dir { get { return Path.Combine(Store.DataRoot, "p2"); } }
        public static string VerifyPath { get { return Path.Combine(Dir, "tushare_fund_verify.json"); } }
        public static string NavCacheDir { get { return Path.Combine(Dir, "tushare_nav"); } }

        static void WriteAtomic(string path, string content)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, content, new UTF8Encoding(false));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch { }
        }

        static string SafeJson(object o)
        {
            string json = Api.Serialize(o);
            return Regex.Replace(json, @"(?<=[:,\[])\s*(?:NaN|-?Infinity)(?=\s*[,}\]])", "null");
        }

        public static QpTushareVerifyReport Verify(PortfolioState st, QuoteSnapshot snap, DateTime now)
        {
            QpTushareVerifyReport r = new QpTushareVerifyReport();
            r.generatedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            if (!TushareKeyStore.HasKey())
            {
                r.status = "UNCONFIGURED";
                r.summary = "未配置 Tushare Token：第三净值核验/备用未启用（可选，不阻断）";
                return r;
            }
            List<PortfolioFund> picks = new List<PortfolioFund>();
            if (st != null && st.ActiveFunds != null)
            {
                foreach (PortfolioFund f in st.ActiveFunds)
                {
                    if (f == null || f.exchangeTraded || string.IsNullOrEmpty(f.code)) continue;
                    picks.Add(f);
                    if (picks.Count >= 5) break;
                }
            }
            if (picks.Count == 0)
            {
                r.status = "SKIP";
                r.summary = "无持仓场外基金，跳过 Tushare 净值核验";
                return r;
            }
            string token = TushareKeyStore.GetApiKey();
            int pass = 0, warn = 0, ok = 0;
            foreach (PortfolioFund f in picks)
            {
                QpTushareNavCheck c = new QpTushareNavCheck();
                c.code = f.code; c.name = f.name ?? "";
                Dictionary<string, object> pars = new Dictionary<string, object>();
                string tsCode = f.code + ".OF";
                pars["ts_code"] = tsCode;
                pars["start_date"] = now.Date.AddDays(-45).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                pars["end_date"] = now.Date.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                pars["limit"] = 10;
                TushareResult tr = TushareApi.Call("fund_nav", token, pars, "ts_code,nav_date,unit_nav,accum_nav", 9000);
                string nd = ""; double nav = double.NaN;
                bool navOk = QpP2SourceService.ParseTushareFundNav(tr, out nd, out nav);
                if (!navOk)
                {
                    c.status = "WARN";
                    c.note = "fund_nav 不可用：" + (tr.ok ? "返回空/无字段" : tr.ErrorText);
                    warn++; r.items.Add(c);
                    QpSourceHealthStore.Record("tushare_fund_nav", "基金净值核验", false, double.NaN, 0, "", "", c.note, now);
                    continue;
                }
                c.navDate = nd; c.nav = nav;
                try
                {
                    Dictionary<string, object> cache = new Dictionary<string, object>();
                    cache["code"] = f.code; cache["ts_code"] = tsCode; cache["navDate"] = nd; cache["unit_nav"] = nav;
                    cache["generatedAt"] = r.generatedAt;
                    string file = Path.Combine(NavCacheDir, f.code + ".json");
                    WriteAtomic(file, SafeJson(cache));
                    c.cacheFile = "data/p2/tushare_nav/" + f.code + ".json";
                }
                catch { }
                FundRow row = null;
                if (snap != null && snap.funds != null)
                    foreach (FundRow fr in snap.funds) if (fr != null && fr.code == f.code) { row = fr; break; }
                if (row == null || double.IsNaN(row.nav) || row.nav <= 0)
                {
                    c.status = "OK";
                    c.note = "已缓存第三净值 " + nd + " " + nav.ToString("F4", CultureInfo.InvariantCulture) + "（当前快照无该基金净值，未比对；仅备用）";
                    ok++;
                }
                else
                {
                    c.snapshotDate = row.navDate ?? ""; c.snapshotNav = row.nav;
                    double diff = Math.Abs(row.nav - nav);
                    double tol = Math.Max(0.0002, Math.Abs(row.nav) * 0.0005);
                    if (!string.IsNullOrEmpty(row.navDate) && !string.IsNullOrEmpty(nd) && row.navDate != nd)
                    {
                        c.status = "OK";
                        c.note = "快照净值日 " + row.navDate + " 与第三源 " + nd + " 不同日（不判冲突，已缓存备用）";
                        ok++;
                    }
                    else if (diff <= tol)
                    {
                        c.status = "PASS";
                        c.note = "第三源净值一致（" + nd + " " + nav.ToString("F4", CultureInfo.InvariantCulture) + "，差 " + diff.ToString("F4", CultureInfo.InvariantCulture) + "）";
                        pass++;
                    }
                    else
                    {
                        c.status = "WARN";
                        c.note = "第三源净值不一致：快照 " + row.nav.ToString("F4", CultureInfo.InvariantCulture) + " vs Tushare " + nav.ToString("F4", CultureInfo.InvariantCulture) + "（差 " + diff.ToString("F4", CultureInfo.InvariantCulture) + "）";
                        warn++;
                    }
                }
                r.items.Add(c);
                string sha = QpSnapshotDigestService.Sha256(f.code + "|" + nd + "|" + nav.ToString("F6", CultureInfo.InvariantCulture));
                QpSourceHealthStore.Record("tushare_fund_nav", "基金净值核验", true, double.NaN, 1, nd, sha, "", now);
            }
            r.status = warn > 0 ? "WARN" : "OK";
            r.summary = "第三净值核验：" + picks.Count + " 只 · 一致 " + pass + " · 差异 " + warn + " · 仅缓存备用 " + ok + "（不自动改质量分/闸门）";
            return r;
        }

        public static QpTushareVerifyReport VerifyAndSave(PortfolioState st, QuoteSnapshot snap)
        {
            DateTime now = DateTime.Now;
            QpTushareVerifyReport r = Verify(st, snap, now);
            WriteAtomic(VerifyPath, SafeJson(r));
            return r;
        }

        public static QpTushareVerifyReport LoadLatest()
        {
            try
            {
                if (!File.Exists(VerifyPath)) return null;
                return Api.Deserialize<QpTushareVerifyReport>(File.ReadAllText(VerifyPath, Encoding.UTF8));
            }
            catch { return null; }
        }

        public static string SummaryText()
        {
            QpTushareVerifyReport r = LoadLatest();
            if (r == null) return "第三净值核验：尚未运行（未配置 Token 时自动跳过，不阻断）";
            return (string.IsNullOrEmpty(r.summary) ? r.status : r.summary) + (string.IsNullOrEmpty(r.generatedAt) ? "" : " · " + r.generatedAt);
        }

        public static string PortfolioDetailText()
        {
            try
            {
                QpP2SourceReport p = QpP2SourceService.LoadLatest();
                if (p == null || p.items == null) return "季报持仓：尚未探测";
                foreach (QpP2SourceItem it in p.items)
                    if (it != null && it.id == "tushare") return "Tushare 探测：" + it.status + " · " + (it.detail ?? "");
                return "季报持仓：尚未探测";
            }
            catch { return "季报持仓：读取失败"; }
        }
    }
}
