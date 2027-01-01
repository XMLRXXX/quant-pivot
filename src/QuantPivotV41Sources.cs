using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace QuantPivot
{
    // v4.1 P2：官方数据源扩展与候选因子（中债完整曲线、中证指数、巨潮公告、Tushare 基金净值/季报持仓）
    class QpP2SourceItem
    {
        public string id = "";
        public string name = "";
        public string category = "";
        public string status = "WARN"; // OK / UNCONFIGURED / SKIP / WARN
        public string updatedAt = "";
        public string factorId = "";
        public string valueText = "";
        public string detail = "";
    }

    class QpP2SourceReport
    {
        public string schemaVersion = "qp.p2sources.v1";
        public string generatedAt = "";
        public List<QpP2SourceItem> items = new List<QpP2SourceItem>();
    }

    class QpBondPoint
    {
        public double tenor;
        public double yieldPct;
    }

    class QpChinaBondCurve
    {
        public string date = "";
        public string generatedAt = "";
        public string source = "中债国债收益率曲线（官方）";
        public string curveName = "";
        public string curveId = "";
        public List<QpBondPoint> points = new List<QpBondPoint>();
    }

    static class QpP2SourceService
    {
        public static string Dir { get { return Path.Combine(Store.DataRoot, "p2"); } }
        static string LatestPath { get { return Path.Combine(Dir, "sources_latest.json"); } }
        static string CurveLatestPath { get { return Path.Combine(Dir, "chinabond_curve.json"); } }
        static string CurveHistoryDir { get { return Path.Combine(Dir, "chinabond"); } }
        static string CsIndexPath { get { return Path.Combine(Dir, "csindex_latest.json"); } }

        static string D(double v, int digits)
        {
            return double.IsNaN(v) || double.IsInfinity(v) ? "—" : v.ToString("F" + digits, CultureInfo.InvariantCulture);
        }

        static bool Finite(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }

        static string CleanErr(string s)
        {
            s = (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            if (s.Length > 160) s = s.Substring(0, 160);
            return s;
        }

        static string HttpGet(string url, string referer, int timeoutMs)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/122.0 Safari/537.36";
            if (!string.IsNullOrEmpty(referer)) req.Referer = referer;
            req.Accept = "*/*";
            req.KeepAlive = false;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream st = resp.GetResponseStream())
            using (StreamReader rd = new StreamReader(st, Encoding.UTF8))
                return rd.ReadToEnd();
        }

        static string HttpPostEmpty(string url, string referer, CookieContainer cookies, int timeoutMs)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/122.0 Safari/537.36";
            req.Referer = referer;
            req.Accept = "*/*";
            req.ContentLength = 0;
            req.KeepAlive = false;
            req.CookieContainer = cookies;
            req.Headers["X-Requested-With"] = "XMLHttpRequest";
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream st = resp.GetResponseStream())
            using (StreamReader rd = new StreamReader(st, Encoding.UTF8))
                return rd.ReadToEnd();
        }

        public static bool ParseChinaBondYields(string html, out List<QpBondPoint> points)
        {
            points = new List<QpBondPoint>();
            if (string.IsNullOrEmpty(html)) return false;
            MatchCollection ms = Regex.Matches(html, @"<td>\s*([0-9.]+)\s*y\s*</td>\s*<td>\s*(-?[0-9.]+)\s*</td>");
            HashSet<string> seen = new HashSet<string>();
            foreach (Match m in ms)
            {
                double tenor, val;
                if (!double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out tenor)) continue;
                if (!double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out val)) continue;
                string key = tenor.ToString("F4", CultureInfo.InvariantCulture);
                if (!seen.Add(key)) continue;
                QpBondPoint p = new QpBondPoint(); p.tenor = tenor; p.yieldPct = val;
                points.Add(p);
            }
            points.Sort(delegate(QpBondPoint a, QpBondPoint b) { return a.tenor.CompareTo(b.tenor); });
            return points.Count > 0;
        }

        static double BondValue(QpChinaBondCurve c, double tenor)
        {
            if (c == null || c.points == null) return double.NaN;
            double best = double.NaN, bestDist = double.MaxValue;
            foreach (QpBondPoint p in c.points)
            {
                if (p == null) continue;
                double dist = Math.Abs(p.tenor - tenor);
                if (dist < bestDist) { bestDist = dist; best = p.yieldPct; }
            }
            return bestDist <= 0.03 ? best : double.NaN;
        }

        static bool FetchChinaBond(out QpChinaBondCurve curve, out string err)
        {
            curve = null; err = "";
            const string baseUrl = "https://yield.chinabond.com.cn";
            const string landing = baseUrl + "/cbweb-mn/yield_main?locale=zh_CN";
            try
            {
                CookieContainer cookies = new CookieContainer();
                HttpWebRequest land = (HttpWebRequest)WebRequest.Create(landing);
                land.Timeout = 10000; land.ReadWriteTimeout = 10000;
                land.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
                land.Referer = landing; land.KeepAlive = false;
                land.CookieContainer = cookies;
                using (HttpWebResponse lr = (HttpWebResponse)land.GetResponse())
                using (Stream ls = lr.GetResponseStream())
                using (StreamReader lrd = new StreamReader(ls, Encoding.UTF8)) lrd.ReadToEnd();

                string treeTxt = HttpPostEmpty(baseUrl + "/cbweb-mn/yc/queryTree?locale=zh_CN", landing, cookies, 12000);
                object treeObj = Api.DeserializeAny(treeTxt);
                IList tree = treeObj as IList;
                string curveId = "", curveName = "";
                if (tree != null)
                {
                    foreach (object o in tree)
                    {
                        Dictionary<string, object> d = o as Dictionary<string, object>;
                        if (d == null) continue;
                        string nm = J.FS(d, "name");
                        string isParent = J.FS(d, "isParent");
                        if (nm == "中债国债收益率曲线" && string.Equals(isParent, "false", StringComparison.OrdinalIgnoreCase))
                        {
                            curveId = J.FS(d, "id"); curveName = nm; break;
                        }
                    }
                }
                if (string.IsNullOrEmpty(curveId)) { err = "中债曲线目录未找到「中债国债收益率曲线」"; return false; }

                DateTime now = DateTime.Now;
                for (int back = 0; back <= 12; back++)
                {
                    DateTime day = now.Date.AddDays(-back);
                    string workTime = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    string url = baseUrl + "/cbweb-mn/yc/ycDetail?ycDefIds=" + Uri.EscapeDataString(curveId)
                        + "&zblx=txy&workTime=" + workTime
                        + "&dxbj=0&qxlx=&yqqxN=N&yqqxK=K&wrjxCBFlag=0&locale=zh_CN";
                    string html;
                    try { html = HttpPostEmpty(url, landing, cookies, 12000); }
                    catch { continue; }
                    List<QpBondPoint> pts;
                    if (ParseChinaBondYields(html, out pts) && pts.Count >= 5)
                    {
                        QpChinaBondCurve c = new QpChinaBondCurve();
                        c.date = workTime; c.generatedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                        c.curveId = curveId; c.curveName = curveName; c.points = pts;
                        curve = c;
                        return true;
                    }
                }
                err = "中债国债收益率曲线：近 12 日未取到有效数据";
            }
            catch (Exception ex) { err = "中债官方：" + CleanErr(ex.Message); }
            return false;
        }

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

        static QpChinaBondCurve LoadCachedCurve(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                return Api.Deserialize<QpChinaBondCurve>(File.ReadAllText(path, Encoding.UTF8));
            }
            catch { return null; }
        }

        static QpChinaBondCurve LoadPrevCurve(string beforeDate)
        {
            try
            {
                if (!Directory.Exists(CurveHistoryDir)) return null;
                string[] files = Directory.GetFiles(CurveHistoryDir, "*.json");
                Array.Sort(files, StringComparer.Ordinal);
                for (int i = files.Length - 1; i >= 0; i--)
                {
                    string name = Path.GetFileNameWithoutExtension(files[i]);
                    if (string.CompareOrdinal(name, beforeDate) >= 0) continue;
                    QpChinaBondCurve c = LoadCachedCurve(files[i]);
                    if (c != null && c.points != null && c.points.Count > 0) return c;
                }
            }
            catch { }
            return null;
        }

        public static bool ParseCsIndexPerf(string txt, out string date, out double close, out double pct, out double peg)
        {
            date = ""; close = double.NaN; pct = double.NaN; peg = double.NaN;
            try
            {
                Dictionary<string, object> root = Api.ParseJson(txt);
                IList data = J.L(root == null ? null : (root.ContainsKey("data") ? root["data"] : null));
                if (data == null || data.Count == 0) return false;
                Dictionary<string, object> row = data[data.Count - 1] as Dictionary<string, object>;
                if (row == null) return false;
                string td = J.FS(row, "tradeDate").Trim();
                if (td.Length == 8 && td.IndexOf('-') < 0) td = td.Substring(0, 4) + "-" + td.Substring(4, 2) + "-" + td.Substring(6, 2);
                date = td;
                close = J.N(row.ContainsKey("close") ? row["close"] : null);
                pct = J.N(row.ContainsKey("changePct") ? row["changePct"] : null);
                peg = J.N(row.ContainsKey("peg") ? row["peg"] : null);
                return !string.IsNullOrEmpty(date) && close > 0;
            }
            catch { return false; }
        }

        static bool FetchCsIndex(out string date, out double close, out double pct, out double peg, out string err)
        {
            date = ""; close = double.NaN; pct = double.NaN; peg = double.NaN; err = "";
            try
            {
                DateTime today = DateTime.Today;
                string from = today.AddDays(-20).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                string to = today.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                string url = "https://www.csindex.com.cn/csindex-home/perf/index-perf?indexCode=000300&startDate=" + from + "&endDate=" + to;
                string txt = HttpGet(url, "https://www.csindex.com.cn/", 10000);
                if (ParseCsIndexPerf(txt, out date, out close, out pct, out peg)) return true;
                err = "中证指数 000300 近 20 日无数据";
            }
            catch (Exception ex) { err = "中证指数官方：" + CleanErr(ex.Message); }
            return false;
        }

        public static bool ParseCninfoTotal(string txt, out int total, out string firstTitle)
        {
            total = -1; firstTitle = "";
            try
            {
                Dictionary<string, object> root = Api.ParseJson(txt);
                if (root == null) return false;
                double t = J.N(root.ContainsKey("totalAnnouncement") ? root["totalAnnouncement"] : null);
                if (double.IsNaN(t)) return false;
                total = (int)Math.Round(t);
                IList anns = J.L(root.ContainsKey("announcements") ? root["announcements"] : null);
                if (anns != null && anns.Count > 0)
                {
                    Dictionary<string, object> a = anns[0] as Dictionary<string, object>;
                    if (a != null) firstTitle = J.FS(a, "announcementTitle");
                }
                return true;
            }
            catch { return false; }
        }

        static string GuessOrgId(string code)
        {
            code = code ?? "";
            if (code.StartsWith("6")) return "gssh0" + code;
            if (code.StartsWith("8") || code.StartsWith("4")) return "gsbj0" + code;
            return "gssz0" + code;
        }

        static bool FetchCninfoForStock(string code, string name, DateTime today, out int total, out string err)
        {
            total = -1; err = "";
            try
            {
                string from = today.AddDays(-30).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                string to = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                string body = "pageNum=1&pageSize=30&column=szse&tabName=fulltext&plate=&stock="
                    + Uri.EscapeDataString(code + "," + GuessOrgId(code))
                    + "&searchkey=&secid=&category=&trade=&seDate=" + Uri.EscapeDataString(from + "~" + to)
                    + "&sortName=&sortType=&isHLtitle=true";
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create("https://www.cninfo.com.cn/new/hisAnnouncement/query");
                req.Method = "POST";
                req.Timeout = 10000; req.ReadWriteTimeout = 10000;
                req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/122.0 Safari/537.36";
                req.Referer = "https://www.cninfo.com.cn/new/disclosure";
                req.ContentType = "application/x-www-form-urlencoded; charset=UTF-8";
                req.Accept = "*/*";
                req.Headers["Origin"] = "https://www.cninfo.com.cn";
                req.Headers["X-Requested-With"] = "XMLHttpRequest";
                byte[] bytes = Encoding.UTF8.GetBytes(body);
                req.ContentLength = bytes.Length;
                using (Stream rs = req.GetRequestStream()) rs.Write(bytes, 0, bytes.Length);
                string txt;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream st = resp.GetResponseStream())
                using (StreamReader rd = new StreamReader(st, Encoding.UTF8))
                    txt = rd.ReadToEnd();
                string firstTitle;
                if (ParseCninfoTotal(txt, out total, out firstTitle)) return true;
                err = "巨潮返回无法解析";
            }
            catch (Exception ex) { err = "巨潮公告：" + CleanErr(ex.Message); }
            return false;
        }

        static int FindField(string[] fields, string name)
        {
            if (fields == null) return -1;
            for (int i = 0; i < fields.Length; i++) if (string.Equals(fields[i], name, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        static string FieldAt(string[] row, int idx)
        {
            if (row == null || idx < 0 || idx >= row.Length) return "";
            return row[idx] ?? "";
        }

        static double NumAt(string[] row, int idx)
        {
            double v;
            string s = FieldAt(row, idx).Trim();
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            return double.NaN;
        }

        public static bool ParseTushareFundNav(TushareResult r, out string navDate, out double unitNav)
        {
            navDate = ""; unitNav = double.NaN;
            if (r == null || !r.ok || r.rows == null || r.rows.Count == 0) return false;
            string[] fields = (r.fieldsText ?? "").Split(',');
            int idDate = FindField(fields, "nav_date");
            int idNav = FindField(fields, "unit_nav");
            if (idDate < 0 || idNav < 0) return false;
            string bestDate = "";
            double bestNav = double.NaN;
            foreach (string[] row in r.rows)
            {
                string dt = FieldAt(row, idDate).Trim();
                double v = NumAt(row, idNav);
                if (dt.Length == 8) dt = dt.Substring(0, 4) + "-" + dt.Substring(4, 2) + "-" + dt.Substring(6, 2);
                if (!string.IsNullOrEmpty(dt) && v > 0 && string.CompareOrdinal(dt, bestDate) >= 0) { bestDate = dt; bestNav = v; }
            }
            if (bestDate == "") return false;
            navDate = bestDate; unitNav = bestNav;
            return true;
        }

        public static bool ParseTushareFundPortfolio(TushareResult r, out string endDate, out double top10WeightPct, out int rows)
        {
            endDate = ""; top10WeightPct = double.NaN; rows = 0;
            if (r == null || !r.ok || r.rows == null || r.rows.Count == 0) return false;
            string[] fields = (r.fieldsText ?? "").Split(',');
            int idEnd = FindField(fields, "end_date");
            int idWeight = FindField(fields, "mkweight");
            int idSymbol = FindField(fields, "symbol");
            if (idEnd < 0 || idWeight < 0) return false;
            string latest = "";
            foreach (string[] row in r.rows)
            {
                string d = FieldAt(row, idEnd).Trim();
                if (d.Length == 8) d = d.Substring(0, 4) + "-" + d.Substring(4, 2) + "-" + d.Substring(6, 2);
                if (string.CompareOrdinal(d, latest) > 0) latest = d;
            }
            if (latest == "") return false;
            List<double> weights = new List<double>();
            HashSet<string> seenSym = new HashSet<string>();
            foreach (string[] row in r.rows)
            {
                string d = FieldAt(row, idEnd).Trim();
                if (d.Length == 8) d = d.Substring(0, 4) + "-" + d.Substring(4, 2) + "-" + d.Substring(6, 2);
                if (d != latest) continue;
                string sym = FieldAt(row, idSymbol);
                if (!string.IsNullOrEmpty(sym) && !seenSym.Add(sym)) continue;
                double w = NumAt(row, idWeight);
                if (Finite(w) && w >= 0) weights.Add(w);
            }
            if (weights.Count == 0) return false;
            weights.Sort(delegate(double a, double b) { return b.CompareTo(a); });
            double sum = 0; int n = Math.Min(10, weights.Count);
            for (int i = 0; i < n; i++) sum += weights[i];
            endDate = latest; top10WeightPct = sum; rows = n;
            return true;
        }

        static QpP2SourceItem BuildChinaBondItem(DateTime now)
        {
            QpP2SourceItem it = new QpP2SourceItem();
            it.id = "chinabond"; it.name = "中债国债收益率曲线（官方）"; it.category = "利率曲线";
            it.updatedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            QpChinaBondCurve c; string err;
            if (!FetchChinaBond(out c, out err))
            {
                QpChinaBondCurve cached = LoadCachedCurve(CurveLatestPath);
                if (cached != null && cached.points != null && cached.points.Count > 0)
                {
                    c = cached;
                    it.status = "WARN";
                    it.detail = "本次刷新失败，使用缓存（" + CleanErr(err) + "）";
                }
                else
                {
                    it.status = "WARN";
                    it.detail = CleanErr(err);
                    return it;
                }
            }
            else
            {
                it.status = "OK";
                QpChinaBondCurve prev = LoadPrevCurve(c.date);
                double y10 = BondValue(c, 10.0), y2 = BondValue(c, 2.0), y30 = BondValue(c, 30.0);
                double p10 = prev != null ? BondValue(prev, 10.0) : double.NaN;
                double chgBp = (Finite(y10) && Finite(p10)) ? (y10 - p10) * 100.0 : double.NaN;
                WriteAtomic(CurveLatestPath, SafeJson(c));
                WriteAtomic(Path.Combine(CurveHistoryDir, c.date + ".json"), SafeJson(c));
                it.detail = "曲线日期 " + c.date + " · 2Y " + D(y2, 4) + "% · 10Y " + D(y10, 4) + "% · 30Y " + D(y30, 4) + "%"
                    + (Finite(chgBp) ? (" · 10Y日变动 " + (chgBp >= 0 ? "+" : "") + D(chgBp, 1) + "BP") : " · 10Y日变动 —（无上一交易日缓存）")
                    + " · 共 " + c.points.Count + " 个期限点";
            }
            double b10 = BondValue(c, 10.0), b2 = BondValue(c, 2.0);
            double spreadBp = (Finite(b10) && Finite(b2)) ? (b10 - b2) * 100.0 : double.NaN;
            QpChinaBondCurve prevCurve = LoadPrevCurve(c.date);
            double prev10 = prevCurve != null ? BondValue(prevCurve, 10.0) : double.NaN;
            double changeBp = (Finite(b10) && Finite(prev10)) ? (b10 - prev10) * 100.0 : double.NaN;
            it.valueText = "10Y " + D(b10, 4) + "% · 10Y-2Y " + D(spreadBp, 1) + "BP" + (Finite(changeBp) ? (" · 10Y日变动 " + (changeBp >= 0 ? "+" : "") + D(changeBp, 1) + "BP") : "");
            it.factorId = "cand_yc_10y / cand_yc_spread_10_2 / cand_yc_10y_chg";
            return it;
        }

        static QpP2SourceItem BuildCsIndexItem(DateTime now)
        {
            QpP2SourceItem it = new QpP2SourceItem();
            it.id = "csindex"; it.name = "中证指数官方行情（沪深300）"; it.category = "指数官方/估值字段";
            it.updatedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            it.factorId = "cand_csi_peg";
            string date, err; double close, pct, peg;
            if (!FetchCsIndex(out date, out close, out pct, out peg, out err))
            {
                string oldTxt = "";
                try { if (File.Exists(CsIndexPath)) oldTxt = File.ReadAllText(CsIndexPath, Encoding.UTF8); } catch { }
                it.status = "WARN";
                it.detail = CleanErr(err) + (oldTxt.Length > 0 ? "（有旧缓存）" : "");
                it.valueText = "—";
                return it;
            }
            it.status = "OK";
            it.valueText = "沪深300 " + date + " 收 " + D(close, 2) + "（" + (pct >= 0 ? "+" : "") + D(pct, 2) + "%）· peg字段 " + D(peg, 2);
            it.detail = "中证指数官网 index-perf；返回字段含 close/changePct/peg，其中 peg 原样保留，口径以中证指数为准，仅作候选估值观察，不参与评分。";
            Dictionary<string, object> cache = new Dictionary<string, object>();
            cache["date"] = date; cache["close"] = close; cache["changePct"] = pct; cache["peg"] = peg;
            WriteAtomic(CsIndexPath, SafeJson(cache));
            return it;
        }

        static QpP2SourceItem BuildCninfoItem(PortfolioState st, PlanResult pr, DateTime now)
        {
            QpP2SourceItem it = new QpP2SourceItem();
            it.id = "cninfo"; it.name = "巨潮资讯公告"; it.category = "公告/事件";
            it.updatedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            it.factorId = "cand_cninfo_ann30";
            List<string> codes = new List<string>(), names = new List<string>();
            if (pr != null && pr.lookthrough != null)
            {
                foreach (LookStock lk in pr.lookthrough)
                {
                    if (lk == null || string.IsNullOrEmpty(lk.code) || codes.Count >= 3) continue;
                    if (codes.Contains(lk.code)) continue;
                    codes.Add(lk.code); names.Add(lk.name ?? "");
                }
            }
            string noteFallback = "";
            if (codes.Count == 0)
            {
                codes.Add("000001"); names.Add("平安银行");
                noteFallback = "无穿透个股，回退样例 000001";
            }
            int total = 0, okN = 0;
            List<string> parts = new List<string>();
            string lastErr = "";
            for (int i = 0; i < codes.Count; i++)
            {
                int n; string err;
                if (FetchCninfoForStock(codes[i], names[i], now.Date, out n, out err))
                {
                    total += Math.Max(0, n); okN++;
                    parts.Add(codes[i] + " " + (names[i] ?? "") + " " + n + " 条");
                }
                else lastErr = err;
            }
            if (okN == 0)
            {
                it.status = "WARN";
                it.valueText = "—";
                it.detail = CleanErr(lastErr);
                return it;
            }
            it.status = okN == codes.Count ? "OK" : "WARN";
            it.valueText = "近30日公告 " + total + " 条";
            it.detail = string.Join("；", parts.ToArray()) + (noteFallback.Length > 0 ? "；" + noteFallback : "") + (okN < codes.Count ? "；部分失败：" + CleanErr(lastErr) : "");
            return it;
        }

        static QpP2SourceItem BuildTushareItem(PortfolioState st, DateTime now)
        {
            QpP2SourceItem it = new QpP2SourceItem();
            it.id = "tushare"; it.name = "Tushare 基金净值/季报持仓（可选）"; it.category = "基金官方披露";
            it.updatedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            it.factorId = "cand_fund_top10";
            if (!TushareKeyStore.HasKey())
            {
                it.status = "UNCONFIGURED";
                it.valueText = "未配置 Token";
                it.detail = "可选数据源；配置 Tushare Token 后可补充基金净值与基金季报持仓（fund_portfolio 需对应接口权限）。";
                return it;
            }
            PortfolioFund pick = null;
            if (st != null && st.ActiveFunds != null)
            {
                foreach (PortfolioFund f in st.ActiveFunds)
                {
                    if (f != null && !f.exchangeTraded && !string.IsNullOrEmpty(f.code)) { pick = f; break; }
                }
            }
            if (pick == null)
            {
                it.status = "SKIP";
                it.valueText = "无持仓场外基金";
                it.detail = "跳过 Tushare 基金净值/季报持仓探测。";
                return it;
            }
            string token = TushareKeyStore.GetApiKey();
            string tsCode = pick.code + ".OF";
            string start = now.Date.AddDays(-45).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            string end = now.Date.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            Dictionary<string, object> navPars = new Dictionary<string, object>();
            navPars["ts_code"] = tsCode; navPars["start_date"] = start; navPars["end_date"] = end;
            navPars["limit"] = 10;
            TushareResult navR = TushareApi.Call("fund_nav", token, navPars, "ts_code,nav_date,unit_nav,accum_nav", 9000);
            string navDate; double nav;
            bool navOk = ParseTushareFundNav(navR, out navDate, out nav);
            Dictionary<string, object> pfPars = new Dictionary<string, object>();
            pfPars["ts_code"] = tsCode;
            pfPars["limit"] = 60;
            TushareResult pfR = TushareApi.Call("fund_portfolio", token, pfPars, "ts_code,ann_date,end_date,symbol,mkweight", 9000);
            string endDate; double top10; int rowsN;
            bool pfOk = ParseTushareFundPortfolio(pfR, out endDate, out top10, out rowsN);

            List<string> parts = new List<string>();
            if (navOk) parts.Add("基金净值 " + navDate + " " + D(nav, 4) + "（" + pick.code + "）");
            else parts.Add("基金净值不可用：" + (navR.ok ? "返回空" : navR.ErrorText));
            if (pfOk) parts.Add("季报持仓 " + endDate + " 前" + rowsN + "大占净值 " + D(top10, 2) + "%");
            else parts.Add("季报持仓不可用：" + (pfR.ok ? "返回空" : pfR.ErrorText));
            it.valueText = (navOk || pfOk) ? (pfOk ? ("前" + rowsN + "大持仓 " + D(top10, 2) + "% · " + navDate) : ("净值 " + navDate + " " + D(nav, 4))) : "—";
            it.detail = string.Join("；", parts.ToArray());
            it.status = (navOk || pfOk) ? "OK" : "WARN";
            try
            {
                QpSourceHealthStore.Record("tushare_fund_nav", "基金净值核验", navOk, double.NaN, navOk ? 1 : 0, navDate, "", navOk ? "" : (navR.ok ? "返回空" : navR.ErrorText), now);
                QpSourceHealthStore.Record("tushare_fund_portfolio", "基金季报持仓", pfOk, double.NaN, rowsN, endDate, "", pfOk ? "" : (pfR.ok ? "返回空" : pfR.ErrorText), now);
            }
            catch { }
            return it;
        }

        public static QpP2SourceReport ProbeAll(PortfolioState st, PlanResult pr)
        {
            DateTime now = DateTime.Now;
            QpP2SourceReport r = new QpP2SourceReport();
            r.generatedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            try { r.items.Add(BuildChinaBondItem(now)); }
            catch (Exception ex) { r.items.Add(FailItem("chinabond", "中债国债收益率曲线（官方）", "利率曲线", "cand_yc_10y", ex, now)); }
            try { r.items.Add(BuildCsIndexItem(now)); }
            catch (Exception ex) { r.items.Add(FailItem("csindex", "中证指数官方行情（沪深300）", "指数官方/估值字段", "cand_csi_peg", ex, now)); }
            try { r.items.Add(BuildCninfoItem(st, pr, now)); }
            catch (Exception ex) { r.items.Add(FailItem("cninfo", "巨潮资讯公告", "公告/事件", "cand_cninfo_ann30", ex, now)); }
            try { r.items.Add(BuildTushareItem(st, now)); }
            catch (Exception ex) { r.items.Add(FailItem("tushare", "Tushare 基金净值/季报持仓（可选）", "基金官方披露", "cand_fund_top10", ex, now)); }
            // v4.2：Tushare fund_nav 升级为第三净值核验/备用；结果独立落盘，不改变质量分与闸门。
            try { QuoteSnapshot latest = QpSnapshotDigestService.LoadLatestSnapshot(now); QpTushareFundService.VerifyAndSave(st, latest); } catch { }
            return r;
        }

        static QpP2SourceItem FailItem(string id, string name, string cat, string factorId, Exception ex, DateTime now)
        {
            QpP2SourceItem it = new QpP2SourceItem();
            it.id = id; it.name = name; it.category = cat; it.factorId = factorId;
            it.status = "WARN"; it.updatedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            it.valueText = "—"; it.detail = "异常：" + CleanErr(ex == null ? "" : ex.Message);
            return it;
        }

        public static QpP2SourceReport ProbeAndSave(PortfolioState st, PlanResult pr)
        {
            QpP2SourceReport r = ProbeAll(st, pr);
            Save(r);
            return r;
        }

        public static void Save(QpP2SourceReport r)
        {
            if (r == null) return;
            WriteAtomic(LatestPath, SafeJson(r));
        }

        public static QpP2SourceReport LoadLatest()
        {
            try
            {
                if (!File.Exists(LatestPath)) return null;
                return Api.Deserialize<QpP2SourceReport>(File.ReadAllText(LatestPath, Encoding.UTF8));
            }
            catch { return null; }
        }

        public static bool IsDue(DateTime now)
        {
            QpP2SourceReport r = LoadLatest();
            if (r == null) return true;
            DateTime t;
            if (string.IsNullOrEmpty(r.generatedAt) || !DateTime.TryParseExact(r.generatedAt, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return true;
            return t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) != now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        public static string BuildReport(QpP2SourceReport r)
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("枢机 · 官方数据源与候选因子（P2）");
            if (r == null)
            {
                b.AppendLine("尚未刷新。点击「刷新官方源」立即探测；或在 20:00 后随自动任务运行。");
                b.AppendLine("说明：P2 新源只补充研究/观察因子，均登记到因子台账；不会自动修改评分权重或下单。");
                return b.ToString();
            }
            b.AppendLine("生成时间：" + (string.IsNullOrEmpty(r.generatedAt) ? "—" : r.generatedAt));
            b.AppendLine("原则：候选因子只入台账观察，不改评分权重；Tushare 为可选，未配置或权限不足时不影响主流程。");
            b.AppendLine();
            if (r.items != null)
            {
                foreach (QpP2SourceItem it in r.items)
                {
                    if (it == null) continue;
                    b.AppendLine("[" + it.status + "] " + it.name + "（" + it.category + "）");
                    b.AppendLine("  因子 ID：" + (string.IsNullOrEmpty(it.factorId) ? "—" : it.factorId));
                    b.AppendLine("  当前值：" + (string.IsNullOrEmpty(it.valueText) ? "—" : it.valueText));
                    b.AppendLine("  说明：" + (string.IsNullOrEmpty(it.detail) ? "—" : it.detail));
                }
            }
            b.AppendLine();
            b.AppendLine("缓存位置：data\\p2\\（sources_latest.json / chinabond_curve.json / csindex_latest.json）");
            return b.ToString();
        }
    }
}
