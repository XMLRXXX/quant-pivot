using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace QuantPivot
{
    // =====================================================================
    // v2.1 data layer: Tushare backup, public news feeds, yield, auction
    // /share-capital / ETF IOPV, unified cache & graceful degradation.
    // No runtime dependency on Python/AKShare/pytdx/BigQuant.
    // =====================================================================

    static class V21Time
    {
        public static long ToMs(DateTime local)
        {
            DateTime utc = local.Kind == DateTimeKind.Utc ? local : local.ToUniversalTime();
            return (long)(utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        }

        public static DateTime FromMs(long ms)
        {
            return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(ms).ToLocalTime();
        }

        public static DateTime ParseLocal(string s)
        {
            if (string.IsNullOrEmpty(s)) return DateTime.MinValue;
            s = s.Trim();
            if (s.Length > 19) s = s.Substring(0, 19);
            DateTime dt;
            string[] fmts = { "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-dd", "yyyy/MM/dd HH:mm:ss", "yyyy/MM/dd" };
            if (DateTime.TryParseExact(s, fmts, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) return dt;
            if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) return dt;
            return DateTime.MinValue;
        }

        public static string Display(long ts, DateTime now)
        {
            if (ts <= 0) return "";
            DateTime dt = FromMs(ts);
            if (dt.Year != now.Year) return dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            double days = Math.Abs((now.Date - dt.Date).TotalDays);
            if (days >= 60) return dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return dt.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
        }

        public static string Stamp(DateTime dt)
        {
            return dt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        }
    }

    static class HttpV21
    {
        public const string UA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/122.0 Safari/537.36";

        public static string Get(string url, Encoding enc, string referer, int timeoutMs)
        {
            Exception last = null;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                    req.Method = "GET";
                    req.Timeout = timeoutMs;
                    req.ReadWriteTimeout = timeoutMs;
                    req.UserAgent = UA;
                    if (!string.IsNullOrEmpty(referer)) req.Referer = referer;
                    req.KeepAlive = false;
                    req.Accept = "*/*";
                    req.CookieContainer = null;
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (Stream st = resp.GetResponseStream())
                    using (StreamReader rd = new StreamReader(st, enc))
                        return rd.ReadToEnd();
                }
                catch (Exception ex)
                {
                    last = ex;
                    Thread.Sleep(200);
                }
            }
            throw last;
        }

        public static string Post(string url, string body, string contentType, string referer, int timeoutMs)
        {
            Exception last = null;
            byte[] payload = Encoding.UTF8.GetBytes(body ?? "");
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                    req.Method = "POST";
                    req.Timeout = timeoutMs;
                    req.ReadWriteTimeout = timeoutMs;
                    req.UserAgent = UA;
                    if (!string.IsNullOrEmpty(referer)) req.Referer = referer;
                    req.KeepAlive = false;
                    req.Accept = "*/*";
                    req.ContentType = contentType;
                    req.ContentLength = payload.Length;
                    req.CookieContainer = null;
                    using (Stream rs = req.GetRequestStream()) rs.Write(payload, 0, payload.Length);
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (Stream st = resp.GetResponseStream())
                    using (StreamReader rd = new StreamReader(st, Encoding.UTF8))
                        return rd.ReadToEnd();
                }
                catch (WebException wex)
                {
                    last = wex;
                    HttpWebResponse resp = wex.Response as HttpWebResponse;
                    if (resp != null)
                    {
                        try
                        {
                            using (Stream st = resp.GetResponseStream())
                            using (StreamReader rd = new StreamReader(st, Encoding.UTF8))
                            {
                                string errBody = rd.ReadToEnd();
                                if (!string.IsNullOrEmpty(errBody)) return errBody;
                            }
                        }
                        catch { }
                    }
                    Thread.Sleep(200);
                }
                catch (Exception ex)
                {
                    last = ex;
                    Thread.Sleep(200);
                }
            }
            throw last;
        }
    }

    // ============================ Tushare ================================

    static class TushareKeyStore
    {
        const string EnvName = "TUSHARE_TOKEN";

        public static string KeyPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tushare.key"); }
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

        public static bool HasKey() { return GetApiKey().Length > 0; }

        public static void SaveApiKey(string key)
        {
            key = (key ?? "").Trim();
            if (key.Length == 0) { ClearApiKey(); return; }
            byte[] raw = Encoding.UTF8.GetBytes(key);
            byte[] enc = ProtectedData.Protect(raw, null, DataProtectionScope.CurrentUser);
            File.WriteAllText(KeyPath, Convert.ToBase64String(enc), Encoding.UTF8);
        }

        public static void ClearApiKey()
        {
            try { if (File.Exists(KeyPath)) File.Delete(KeyPath); } catch { }
        }
    }

    class TushareResult
    {
        public bool ok;
        public string code = "";
        public string msg = "";
        public string fieldsText = "";
        public List<string[]> rows = new List<string[]>();

        public string ErrorText
        {
            get
            {
                if (ok) return "";
                if (code == "40203") return "无接口权限（40203）";
                if (code == "40001") return "Token 无效（40001）";
                string m = (msg ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
                if (m.Length > 90) m = m.Substring(0, 90);
                if (m.IndexOf("频率") >= 0 || m.IndexOf("频繁") >= 0 || m.IndexOf("每分钟") >= 0)
                    return "调用频率超限：" + m;
                if (code.Length == 0) return m.Length > 0 ? m : "网络请求失败";
                return "接口错误 " + code + "：" + m;
            }
        }
    }

    static class TushareApi
    {
        public const string Endpoint = "https://api.tushare.pro";

        public static TushareResult Call(string apiName, string token, Dictionary<string, object> pars, string fields, int timeoutMs)
        {
            TushareResult r = new TushareResult();
            if (string.IsNullOrEmpty(token)) { r.msg = "未配置 Token"; return r; }
            try
            {
                Dictionary<string, object> body = new Dictionary<string, object>();
                body["api_name"] = apiName;
                body["token"] = token;
                body["params"] = pars ?? new Dictionary<string, object>();
                body["fields"] = fields ?? "";
                string txt = HttpV21.Post(Endpoint, Api.Serialize(body), "application/json; charset=utf-8", "", timeoutMs);
                Dictionary<string, object> root = Api.ParseJson(txt);
                r.code = J.S(root.ContainsKey("code") ? root["code"] : null);
                r.msg = J.S(root.ContainsKey("msg") ? root["msg"] : null);
                if (r.code != "0") return r;
                Dictionary<string, object> data = J.D(root.ContainsKey("data") ? root["data"] : null);
                if (data == null) { r.ok = true; return r; }
                IList fieldsList = J.L(data.ContainsKey("fields") ? data["fields"] : null);
                List<string> fnames = new List<string>();
                if (fieldsList != null) foreach (object f in fieldsList) fnames.Add(J.S(f));
                r.fieldsText = string.Join(",", fnames.ToArray());
                IList items = J.L(data.ContainsKey("items") ? data["items"] : null);
                if (items != null)
                {
                    foreach (object it in items)
                    {
                        IList row = it as IList;
                        if (row == null) continue;
                        string[] arr = new string[row.Count];
                        for (int i = 0; i < row.Count; i++) arr[i] = J.S(row[i]);
                        r.rows.Add(arr);
                    }
                }
                r.ok = true;
            }
            catch (Exception ex)
            {
                r.ok = false;
                r.code = "neterr";
                r.msg = ShortErr(ex);
            }
            return r;
        }

        static string ShortErr(Exception ex)
        {
            string m = ex == null ? "" : ex.Message;
            m = (m ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            if (m.Length > 80) m = m.Substring(0, 80);
            return m;
        }

        public static TushareResult Test(string token, out string message)
        {
            DateTime today = DateTime.Today;
            Dictionary<string, object> pars = new Dictionary<string, object>();
            pars["exchange"] = "SSE";
            pars["start_date"] = today.AddDays(-7).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            pars["end_date"] = today.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            TushareResult r = Call("trade_cal", token, pars, "cal_date,is_open", 10000);
            if (r.ok)
            {
                message = "连接成功，Token 可用（trade_cal · " + r.rows.Count + " 行）";
            }
            else
            {
                message = "连接失败：" + r.ErrorText;
            }
            return r;
        }
    }

    class TushareStatus
    {
        public bool configured { get; set; }
        public bool ok { get; set; }
        public string message { get; set; }
        public string updatedAt { get; set; }
        public string source { get; set; }
        public string lastCloseDay { get; set; }
        public int rows { get; set; }
        public TushareStatus() { configured = false; ok = false; message = "尚未刷新"; updatedAt = ""; source = ""; lastCloseDay = ""; rows = 0; }
    }

    class TushareKlineCache
    {
        public string ts_code { get; set; }
        public string updatedAt { get; set; }
        public List<KRow> rows { get; set; }
        public TushareKlineCache() { ts_code = ""; updatedAt = ""; rows = new List<KRow>(); }
    }

    class TushareBasicRow
    {
        public string date { get; set; }
        public double close { get; set; }
        public double pe { get; set; }
        public double pb { get; set; }
        public double totalShare { get; set; }
        public double floatShare { get; set; }
        public double totalMv { get; set; }
        public double circMv { get; set; }
        public TushareBasicRow() { date = ""; close = double.NaN; pe = double.NaN; pb = double.NaN; totalShare = double.NaN; floatShare = double.NaN; totalMv = double.NaN; circMv = double.NaN; }
    }

    class TushareBasicCache
    {
        public string code { get; set; }
        public string updatedAt { get; set; }
        public List<TushareBasicRow> rows { get; set; }
        public TushareBasicCache() { code = ""; updatedAt = ""; rows = new List<TushareBasicRow>(); }
    }

    static class TushareStore
    {
        public static string Dir
        {
            get { return Path.Combine(Store.DataRoot, "tushare"); }
        }
        static string StatusPath { get { return Path.Combine(Dir, "status.json"); } }

        public static TushareStatus LoadStatus()
        {
            TushareStatus st = null;
            try { if (File.Exists(StatusPath)) st = Api.Deserialize<TushareStatus>(File.ReadAllText(StatusPath, Encoding.UTF8)); }
            catch { }
            if (st == null) st = new TushareStatus();
            st.configured = TushareKeyStore.HasKey();
            st.source = TushareKeyStore.GetSource();
            if (!st.configured) { st.ok = false; st.message = "未配置 Token"; }
            return st;
        }

        public static void SaveStatus(TushareStatus st)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(StatusPath, Api.Serialize(st), new UTF8Encoding(false));
            }
            catch { }
        }

        public static void ClearStatus()
        {
            try { if (File.Exists(StatusPath)) File.Delete(StatusPath); } catch { }
        }

        static string IndexPath(string tsCode) { return Path.Combine(Dir, "index_" + tsCode + ".json"); }
        static string DailyPath(string tsCode) { return Path.Combine(Dir, "daily_" + tsCode + ".json"); }
        static string BasicPath(string code) { return Path.Combine(Dir, "basic_" + code + ".json"); }

        public static TushareKlineCache LoadKlineCache(string tsCode)
        {
            try
            {
                string p = IndexPath(tsCode);
                if (!File.Exists(p)) p = DailyPath(tsCode);
                if (!File.Exists(p)) return null;
                TushareKlineCache c = Api.Deserialize<TushareKlineCache>(File.ReadAllText(p, Encoding.UTF8));
                if (c == null || c.rows == null || c.rows.Count == 0) return null;
                return c;
            }
            catch { return null; }
        }

        public static TushareBasicCache LoadBasicCache(string code)
        {
            try
            {
                string p = BasicPath(code);
                if (!File.Exists(p)) return null;
                return Api.Deserialize<TushareBasicCache>(File.ReadAllText(p, Encoding.UTF8));
            }
            catch { return null; }
        }

        static void SaveKlineCache(string tsCode, bool isIndex, string updatedAt, List<KRow> rows)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                TushareKlineCache c = new TushareKlineCache();
                c.ts_code = tsCode; c.updatedAt = updatedAt; c.rows = rows;
                string p = isIndex ? IndexPath(tsCode) : DailyPath(tsCode);
                File.WriteAllText(p, Api.Serialize(c), new UTF8Encoding(false));
            }
            catch { }
        }

        public static List<KRow> ParseKlineRows(TushareResult r)
        {
            List<KRow> rows = new List<KRow>();
            if (r == null || !r.ok) return rows;
            string[] f = r.fieldsText.Split(',');
            Dictionary<string, int> idx = new Dictionary<string, int>();
            for (int i = 0; i < f.Length; i++) idx[f[i].Trim()] = i;
            int iDate, iOpen, iHigh, iLow, iClose, iAmount;
            idx.TryGetValue("trade_date", out iDate); idx.TryGetValue("open", out iOpen); idx.TryGetValue("high", out iHigh);
            idx.TryGetValue("low", out iLow); idx.TryGetValue("close", out iClose); idx.TryGetValue("amount", out iAmount);
            foreach (string[] row in r.rows)
            {
                if (iDate >= row.Length) continue;
                KRow k = new KRow();
                string d = row[iDate].Trim();
                if (d.Length == 8) d = d.Substring(0, 4) + "-" + d.Substring(4, 2) + "-" + d.Substring(6, 2);
                k.date = d;
                k.open = Cell(row, iOpen); k.high = Cell(row, iHigh); k.low = Cell(row, iLow); k.close = Cell(row, iClose);
                double amt = Cell(row, iAmount);
                // Tushare index_daily/daily amount is in thousand CNY; KRow uses CNY.
                k.amount = double.IsNaN(amt) ? 0 : amt * 1000.0;
                if (k.close > 0 && k.open > 0 && k.date.Length == 10) rows.Add(k);
            }
            rows.Sort(delegate(KRow a, KRow b) { return string.CompareOrdinal(a.date, b.date); });
            return rows;
        }

        static double Cell(string[] row, int i)
        {
            if (i < 0 || i >= row.Length) return double.NaN;
            double v;
            if (double.TryParse(row[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            return double.NaN;
        }

        static string ToTsCode(string code)
        {
            code = (code ?? "").Trim();
            if (code.IndexOf('.') >= 0) return code;
            if (code.Length != 6) return code;
            if (code[0] == '6' || code[0] == '9' || code[0] == '5') return code + ".SH";
            if (code[0] == '0' || code[0] == '3' || code[0] == '1' || code[0] == '2') return code + ".SZ";
            return code + ".SH";
        }

        public static TushareStatus RefreshIfDue(List<string> stockCodes, bool force)
        {
            TushareStatus st = LoadStatus();
            string token = TushareKeyStore.GetApiKey();
            st.configured = token.Length > 0;
            st.source = TushareKeyStore.GetSource();
            DateTime now = DateTime.Now;
            string today = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            string stamp = V21Time.Stamp(now);
            if (token.Length == 0)
            {
                st.ok = false; st.message = "未配置 Token"; st.updatedAt = stamp;
                SaveStatus(st);
                return st;
            }
            bool afterClose = now.TimeOfDay >= new TimeSpan(15, 5, 0);
            bool first = string.IsNullOrEmpty(st.updatedAt);
            bool closeDue = afterClose && st.lastCloseDay != today;
            bool due = force || first || closeDue;
            if (!due) return st;

            List<string> errs = new List<string>();
            HashSet<string> denied = new HashSet<string>();
            int okApis = 0, totalRows = 0;

            // 1) trade calendar (cached 14 days; useful as trading-day backup)
            if (!denied.Contains("trade_cal"))
            {
                Dictionary<string, object> p = new Dictionary<string, object>();
                p["exchange"] = "SSE";
                p["start_date"] = now.AddDays(-14).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                p["end_date"] = now.AddDays(7).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                TushareResult r = TushareApi.Call("trade_cal", token, p, "exchange,cal_date,is_open,pretrade_date", 9000);
                if (r.ok) { okApis++; totalRows += r.rows.Count; }
                else
                {
                    if (r.code == "40203") denied.Add("trade_cal");
                    errs.Add("交易日历 " + r.ErrorText);
                }
            }

            // 2) index_daily: Shanghai / Shenzhen / CSI300 close backup
            string[] indexCodes = { "000001.SH", "399001.SZ", "000300.SH" };
            if (!denied.Contains("index_daily"))
            {
                foreach (string tsCode in indexCodes)
                {
                    Dictionary<string, object> p = new Dictionary<string, object>();
                    p["ts_code"] = tsCode;
                    p["start_date"] = now.AddDays(-70).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                    p["end_date"] = now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                    TushareResult r = TushareApi.Call("index_daily", token, p, "ts_code,trade_date,open,high,low,close,pre_close,change,pct_chg,vol,amount", 9000);
                    if (r.ok)
                    {
                        List<KRow> rows = ParseKlineRows(r);
                        if (rows.Count > 0) { SaveKlineCache(tsCode, true, stamp, rows); okApis++; totalRows += rows.Count; }
                        else errs.Add("指数日线 " + tsCode + " 返回为空");
                    }
                    else
                    {
                        if (r.code == "40203") denied.Add("index_daily");
                        errs.Add("指数日线 " + r.ErrorText);
                        if (denied.Contains("index_daily")) break;
                    }
                }
            }

            // 3) daily: stock close backup for up to 3 holding stocks
            List<string> stockList = new List<string>();
            if (stockCodes != null)
            {
                foreach (string c in stockCodes)
                {
                    string code = (c ?? "").Trim();
                    if (code.Length != 6 || stockList.Contains(code)) continue;
                    stockList.Add(code);
                    if (stockList.Count >= 3) break;
                }
            }
            if (!denied.Contains("daily"))
            {
                foreach (string code in stockList)
                {
                    string tsCode = ToTsCode(code);
                    Dictionary<string, object> p = new Dictionary<string, object>();
                    p["ts_code"] = tsCode;
                    p["start_date"] = now.AddDays(-30).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                    p["end_date"] = now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                    TushareResult r = TushareApi.Call("daily", token, p, "ts_code,trade_date,open,high,low,close,pre_close,change,pct_chg,vol,amount", 9000);
                    if (r.ok)
                    {
                        List<KRow> rows = ParseKlineRows(r);
                        if (rows.Count > 0) { SaveKlineCache(tsCode, false, stamp, rows); okApis++; totalRows += rows.Count; }
                    }
                    else
                    {
                        if (r.code == "40203") denied.Add("daily");
                        errs.Add("个股日线 " + r.ErrorText);
                        if (denied.Contains("daily")) break;
                    }
                }
            }

            // 4) daily_basic: share capital / valuation backup for up to 2 stocks
            if (!denied.Contains("daily_basic"))
            {
                int n = 0;
                foreach (string code in stockList)
                {
                    if (n >= 2) break;
                    string tsCode = ToTsCode(code);
                    Dictionary<string, object> p = new Dictionary<string, object>();
                    p["ts_code"] = tsCode;
                    p["start_date"] = now.AddDays(-20).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                    p["end_date"] = now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                    TushareResult r = TushareApi.Call("daily_basic", token, p, "ts_code,trade_date,close,turnover_rate,volume_ratio,pe,pb,total_share,float_share,total_mv,circ_mv", 9000);
                    if (r.ok && r.rows.Count > 0)
                    {
                        TushareBasicCache bc = new TushareBasicCache();
                        bc.code = code; bc.updatedAt = stamp;
                        string[] fs = r.fieldsText.Split(',');
                        Dictionary<string, int> idx = new Dictionary<string, int>();
                        for (int i = 0; i < fs.Length; i++) idx[fs[i].Trim()] = i;
                        for (int ri = r.rows.Count - 1; ri >= 0 && bc.rows.Count < 5; ri--)
                        {
                            string[] row = r.rows[ri];
                            TushareBasicRow br = new TushareBasicRow();
                            br.date = GetCell(row, idx, "trade_date");
                            if (br.date.Length == 8) br.date = br.date.Substring(0, 4) + "-" + br.date.Substring(4, 2) + "-" + br.date.Substring(6, 2);
                            br.close = NumCell(row, idx, "close"); br.pe = NumCell(row, idx, "pe"); br.pb = NumCell(row, idx, "pb");
                            double ts = NumCell(row, idx, "total_share"), fsr = NumCell(row, idx, "float_share");
                            double tmv = NumCell(row, idx, "total_mv"), cmv = NumCell(row, idx, "circ_mv");
                            // 万股 -> 股; 万元 -> 亿元
                            br.totalShare = double.IsNaN(ts) ? double.NaN : ts * 10000.0;
                            br.floatShare = double.IsNaN(fsr) ? double.NaN : fsr * 10000.0;
                            br.totalMv = double.IsNaN(tmv) ? double.NaN : tmv / 10000.0;
                            br.circMv = double.IsNaN(cmv) ? double.NaN : cmv / 10000.0;
                            bc.rows.Add(br);
                        }
                        if (bc.rows.Count > 0)
                        {
                            try
                            {
                                Directory.CreateDirectory(Dir);
                                File.WriteAllText(BasicPath(code), Api.Serialize(bc), new UTF8Encoding(false));
                                okApis++; totalRows += bc.rows.Count;
                            }
                            catch { }
                        }
                    }
                    else if (!r.ok)
                    {
                        if (r.code == "40203") denied.Add("daily_basic");
                        errs.Add("每日指标 " + r.ErrorText);
                        if (denied.Contains("daily_basic")) break;
                    }
                    n++;
                }
            }

            st.ok = okApis > 0;
            st.rows = totalRows;
            st.updatedAt = stamp;
            if (afterClose) st.lastCloseDay = today;
            st.source = TushareKeyStore.GetSource();
            if (st.ok)
                st.message = "正常 · " + okApis + " 个接口 / " + totalRows + " 行" + (errs.Count > 0 ? " · 部分失败：" + errs[0] : "");
            else
                st.message = (errs.Count > 0 ? errs[0] : "接口无返回");
            if (st.message.Length > 140) st.message = st.message.Substring(0, 140);
            SaveStatus(st);
            return st;
        }

        static string GetCell(string[] row, Dictionary<string, int> idx, string key)
        {
            int i;
            if (!idx.TryGetValue(key, out i) || i < 0 || i >= row.Length) return "";
            return row[i] ?? "";
        }

        static double NumCell(string[] row, Dictionary<string, int> idx, string key)
        {
            string t = GetCell(row, idx, key);
            double v;
            if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            return double.NaN;
        }

        // Cached Tushare index dailies used by Collector only when all live K-line sources fail.
        public static bool LoadFallbackKlines(out List<KRow> sh, out List<KRow> sz, out List<KRow> hs)
        {
            sh = null; sz = null; hs = null;
            try
            {
                TushareKlineCache a = LoadKlineCache("000001.SH");
                TushareKlineCache b = LoadKlineCache("399001.SZ");
                TushareKlineCache c = LoadKlineCache("000300.SH");
                if (a == null || c == null || a.rows.Count < 21 || c.rows.Count < 21) return false;
                DateTime last;
                if (!DateTime.TryParse(a.rows[a.rows.Count - 1].date, out last)) return false;
                if ((DateTime.Today - last.Date).TotalDays > 20) return false;
                sh = a.rows; sz = b == null ? null : b.rows; hs = c.rows;
                return true;
            }
            catch { return false; }
        }
    }

    // ============================ News Feed =============================

    class NewsItem
    {
        public string id { get; set; }
        public string module { get; set; }
        public string title { get; set; }
        public string summary { get; set; }
        public string source { get; set; }
        public string time { get; set; }
        public string url { get; set; }
        public string related { get; set; }
        public long ts { get; set; }
        public NewsItem() { id = ""; module = ""; title = ""; summary = ""; source = ""; time = ""; url = ""; related = ""; ts = 0; }
    }

    class ModuleCache
    {
        public string module { get; set; }
        public bool ok { get; set; }
        public string source { get; set; }
        public string message { get; set; }
        public string updatedAt { get; set; }
        public List<NewsItem> items { get; set; }
        public ModuleCache() { module = ""; ok = false; source = ""; message = "尚未加载"; updatedAt = ""; items = new List<NewsItem>(); }
    }

    class YieldCache
    {
        public bool ok { get; set; }
        public string message { get; set; }
        public string source { get; set; }
        public string updatedAt { get; set; }
        public string date { get; set; }
        public double y2 { get; set; }
        public double y5 { get; set; }
        public double y10 { get; set; }
        public double y30 { get; set; }
        public double spread { get; set; }
        public YieldCache() { ok = false; message = "尚未加载"; source = ""; updatedAt = ""; date = ""; y2 = double.NaN; y5 = double.NaN; y10 = double.NaN; y30 = double.NaN; spread = double.NaN; }
        public bool HasData { get { return !double.IsNaN(y10); } }
    }

    class StockExtra
    {
        public string code { get; set; }
        public string name { get; set; }
        public string market { get; set; }
        public string kind { get; set; }
        public double price { get; set; }
        public double prevClose { get; set; }
        public double open { get; set; }
        public double pct { get; set; }
        public double amount { get; set; }
        public double totalShares { get; set; }
        public double floatShares { get; set; }
        public double totalMv { get; set; }
        public double floatMv { get; set; }
        public double iopv { get; set; }
        public double iopvPct { get; set; }
        public string quoteTime { get; set; }
        public StockExtra()
        {
            code = ""; name = ""; market = ""; kind = "";
            price = double.NaN; prevClose = double.NaN; open = double.NaN; pct = double.NaN; amount = double.NaN;
            totalShares = double.NaN; floatShares = double.NaN; totalMv = double.NaN; floatMv = double.NaN;
            iopv = double.NaN; iopvPct = double.NaN; quoteTime = "";
        }
    }

    class ExtrasCache
    {
        public bool ok { get; set; }
        public string source { get; set; }
        public string message { get; set; }
        public string updatedAt { get; set; }
        public List<StockExtra> stocks { get; set; }
        public List<StockExtra> etfs { get; set; }
        public ExtrasCache() { ok = false; source = ""; message = "尚未加载"; updatedAt = ""; stocks = new List<StockExtra>(); etfs = new List<StockExtra>(); }
    }

    class IntelContext
    {
        public List<string> StockCodes = new List<string>();
        public Dictionary<string, string> StockNames = new Dictionary<string, string>();
        public List<string> EtfCodes = new List<string>();
        public List<string> Concepts = new List<string>();
    }

    class IntelSnapshot
    {
        public Dictionary<string, ModuleCache> Modules = new Dictionary<string, ModuleCache>();
        public List<NewsItem> Items = new List<NewsItem>();
        public YieldCache Yield = new YieldCache();
        public ExtrasCache Extras = new ExtrasCache();
        public List<StockExtra> Stocks = new List<StockExtra>();
        public List<StockExtra> Etfs = new List<StockExtra>();
        public TushareStatus Tushare = new TushareStatus();
        public DateTime builtAt = DateTime.MinValue;

        public ModuleCache GetModule(string key)
        {
            ModuleCache m;
            if (Modules.TryGetValue(key, out m) && m != null) return m;
            return new ModuleCache();
        }

        public void RebuildItems()
        {
            List<NewsItem> all = new List<NewsItem>();
            HashSet<string> seen = new HashSet<string>();
            string[] keys = { "news", "ann", "policy", "report", "qa" };
            foreach (string k in keys)
            {
                ModuleCache m = GetModule(k);
                if (m.items == null) continue;
                foreach (NewsItem it in m.items)
                {
                    if (it == null || string.IsNullOrEmpty(it.title)) continue;
                    string id = k + "|" + (it.id ?? it.title);
                    if (!seen.Add(id)) continue;
                    if (string.IsNullOrEmpty(it.module)) it.module = k;
                    all.Add(it);
                }
            }
            all.Sort(delegate(NewsItem a, NewsItem b)
            {
                int c = b.ts.CompareTo(a.ts);
                if (c != 0) return c;
                return string.CompareOrdinal(a.title ?? "", b.title ?? "");
            });
            if (all.Count > 120) all.RemoveRange(120, all.Count - 120);
            Items = all;
        }
    }

    static class NewsCacheStore
    {
        public static string Dir
        {
            get { return Path.Combine(Store.DataRoot, "news"); }
        }

        public static T Load<T>(string name) where T : class
        {
            try
            {
                string p = Path.Combine(Dir, name + ".json");
                if (!File.Exists(p)) return null;
                return Api.Deserialize<T>(File.ReadAllText(p, Encoding.UTF8));
            }
            catch { return null; }
        }

        public static void Save(string name, object o)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(Path.Combine(Dir, name + ".json"), Api.Serialize(o), new UTF8Encoding(false));
            }
            catch { }
        }
    }

    static class NewsParsers
    {
        public static string CleanText(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = Regex.Replace(s, "<[^>]+>", " ");
            s = WebUtility.HtmlDecode(s);
            s = s.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Replace("\u00a0", " ");
            s = Regex.Replace(s, "\\s+", " ").Trim();
            return s;
        }

        public static string Truncate(string s, int max)
        {
            s = s ?? "";
            if (s.Length <= max) return s;
            return s.Substring(0, Math.Max(0, max - 1)) + "…";
        }

        static void SplitHeadline(string text, out string title, out string summary)
        {
            text = CleanText(text);
            title = Truncate(text, 40);
            summary = text;
            if (text.Length == 0) { title = ""; summary = ""; return; }
            if (text[0] == '【')
            {
                int e = text.IndexOf('】');
                if (e > 2 && e < 70)
                {
                    title = text.Substring(1, e - 1).Trim();
                    string rest = text.Substring(e + 1).Trim();
                    summary = rest.Length > 0 ? rest : text;
                    return;
                }
            }
            int cut = text.IndexOfAny(new char[] { '。', '！', '？', '；' });
            if (cut >= 10 && cut <= 46)
            {
                title = text.Substring(0, cut + 1);
                summary = text;
            }
        }

        static long TsFromDate(DateTime dt)
        {
            if (dt == DateTime.MinValue) return 0;
            return V21Time.ToMs(dt);
        }

        static string MakeId(string module, string raw)
        {
            raw = (raw ?? "").Trim();
            if (raw.Length == 0) raw = Guid.NewGuid().ToString("N");
            if (raw.Length > 80) raw = raw.Substring(0, 80);
            return raw;
        }

        public static List<NewsItem> ParseAnnouncements(string json)
        {
            List<NewsItem> res = new List<NewsItem>();
            Dictionary<string, object> root = Api.ParseJson(json);
            Dictionary<string, object> data = J.D(root.ContainsKey("data") ? root["data"] : null);
            IList list = J.L(data != null && data.ContainsKey("list") ? data["list"] : null);
            if (list == null) return res;
            DateTime now = DateTime.Now;
            foreach (object o in list)
            {
                Dictionary<string, object> d = J.D(o);
                if (d == null) continue;
                string title = CleanText(J.FS(d, "title"));
                if (title.Length == 0) continue;
                string art = J.FS(d, "art_code").Trim();
                string code = "", name = "";
                IList codes = J.L(d.ContainsKey("codes") ? d["codes"] : null);
                if (codes != null && codes.Count > 0)
                {
                    Dictionary<string, object> c0 = J.D(codes[0]);
                    code = J.FS(c0, "stock_code").Trim();
                    name = CleanText(J.FS(c0, "short_name"));
                }
                string col = "";
                IList cols = J.L(d.ContainsKey("columns") ? d["columns"] : null);
                if (cols != null && cols.Count > 0)
                {
                    Dictionary<string, object> c0 = J.D(cols[0]);
                    col = CleanText(J.FS(c0, "column_name"));
                }
                DateTime dt = V21Time.ParseLocal(J.FS(d, "display_time"));
                if (dt == DateTime.MinValue) dt = V21Time.ParseLocal(J.FS(d, "notice_date"));
                NewsItem it = new NewsItem();
                it.id = MakeId("ann", art.Length > 0 ? art : title);
                it.module = "ann";
                it.title = title;
                it.summary = (name.Length > 0 ? name + " (" + code + ")" : "A股公告") + (col.Length > 0 ? " · " + col : "");
                it.source = "东方财富 公告";
                it.ts = TsFromDate(dt);
                it.time = V21Time.Display(it.ts, now);
                it.url = code.Length > 0 && art.Length > 0 ? "https://data.eastmoney.com/notices/detail/" + code + "/" + art + ".html" : "https://data.eastmoney.com/notices/";
                it.related = name;
                res.Add(it);
            }
            return res;
        }

        public static List<NewsItem> ParseEastmoneyFastNews(string json)
        {
            List<NewsItem> res = new List<NewsItem>();
            Dictionary<string, object> root = Api.ParseJson(json);
            Dictionary<string, object> data = J.D(root.ContainsKey("data") ? root["data"] : null);
            IList list = J.L(data != null && data.ContainsKey("fastNewsList") ? data["fastNewsList"] : null);
            if (list == null) return res;
            DateTime now = DateTime.Now;
            foreach (object o in list)
            {
                Dictionary<string, object> d = J.D(o);
                if (d == null) continue;
                string title = CleanText(J.FS(d, "title"));
                string summary = CleanText(J.FS(d, "summary"));
                if (title.Length == 0) { title = Truncate(summary, 42); }
                if (title.Length == 0) continue;
                if (summary.StartsWith("【"))
                {
                    int e = summary.IndexOf('】');
                    if (e > 2 && e < 80) summary = summary.Substring(e + 1).Trim();
                }
                string code = J.FS(d, "code").Trim();
                DateTime dt = V21Time.ParseLocal(J.FS(d, "showTime"));
                NewsItem it = new NewsItem();
                it.id = MakeId("news", code.Length > 0 ? code : title);
                it.module = "news";
                it.title = title;
                it.summary = summary.Length > 0 ? Truncate(summary, 160) : title;
                it.source = "东方财富 快讯";
                it.ts = TsFromDate(dt);
                it.time = V21Time.Display(it.ts, now);
                it.url = code.Length > 0 ? "https://finance.eastmoney.com/a/" + code + ".html" : "https://kuaixun.eastmoney.com/";
                res.Add(it);
            }
            return res;
        }

        public static List<NewsItem> ParseSinaLive(string json)
        {
            List<NewsItem> res = new List<NewsItem>();
            Dictionary<string, object> root = Api.ParseJson(json);
            Dictionary<string, object> result = J.D(root.ContainsKey("result") ? root["result"] : null);
            Dictionary<string, object> data = J.D(result != null && result.ContainsKey("data") ? result["data"] : null);
            Dictionary<string, object> feed = J.D(data != null && data.ContainsKey("feed") ? data["feed"] : null);
            IList list = J.L(feed != null && feed.ContainsKey("list") ? feed["list"] : null);
            if (list == null) return res;
            DateTime now = DateTime.Now;
            foreach (object o in list)
            {
                Dictionary<string, object> d = J.D(o);
                if (d == null) continue;
                string text = CleanText(J.FS(d, "rich_text"));
                if (text.Length == 0) continue;
                string title, summary;
                SplitHeadline(text, out title, out summary);
                if (title.Length == 0) continue;
                string url = J.FS(d, "docurl").Trim();
                string ext = J.FS(d, "ext");
                if (url.Length == 0 && ext.Length > 0)
                {
                    Match m = Regex.Match(ext, "\"docurl\":\"([^\"]+)\"");
                    if (m.Success) url = m.Groups[1].Value.Replace("\\/", "/");
                }
                if (url.Length == 0) url = "https://finance.sina.com.cn/7x24/";
                DateTime dt = V21Time.ParseLocal(J.FS(d, "create_time"));
                NewsItem it = new NewsItem();
                it.id = MakeId("news", "sina" + J.FS(d, "id"));
                it.module = "news";
                it.title = title;
                it.summary = summary.Length > 0 ? Truncate(summary, 160) : title;
                it.source = "新浪财经 7×24";
                it.ts = TsFromDate(dt);
                it.time = V21Time.Display(it.ts, now);
                it.url = url;
                res.Add(it);
            }
            return res;
        }

        public static List<NewsItem> ParseGovPolicy(string json)
        {
            List<NewsItem> res = new List<NewsItem>();
            object raw = Api.DeserializeAny(json);
            IList arr = raw as IList;
            if (arr == null) return res;
            DateTime now = DateTime.Now;
            foreach (object o in arr)
            {
                Dictionary<string, object> d = J.D(o);
                if (d == null) continue;
                string title = CleanText(J.FS(d, "TITLE"));
                string url = J.FS(d, "URL").Trim();
                if (title.Length == 0 || url.Length == 0) continue;
                DateTime dt = V21Time.ParseLocal(J.FS(d, "DOCRELPUBTIME"));
                NewsItem it = new NewsItem();
                it.id = MakeId("policy", "gov" + url);
                it.module = "policy";
                it.title = title;
                it.summary = "中国政府网 · 最新政策文件";
                it.source = "中国政府网";
                it.ts = TsFromDate(dt);
                it.time = V21Time.Display(it.ts, now);
                it.url = url;
                res.Add(it);
            }
            return res;
        }

        public static string ExtractPbcYearPage(string indexHtml)
        {
            MatchCollection ms = Regex.Matches(indexHtml ?? "", "<a[^>]+href=['\"]([^'\"]+)['\"][^>]*>([\\s\\S]*?)</a>");
            foreach (Match m in ms)
            {
                string text = CleanText(m.Groups[2].Value);
                if (Regex.IsMatch(text, "^20\\d{2}年货币政策执行报告$"))
                    return AbsolutePbc(m.Groups[1].Value);
            }
            return "";
        }

        static string AbsolutePbc(string href)
        {
            href = (href ?? "").Trim();
            if (href.StartsWith("http")) return href;
            if (href.StartsWith("/")) return "http://www.pbc.gov.cn" + href;
            return "http://www.pbc.gov.cn/" + href;
        }

        public static List<NewsItem> ParsePbcReports(string yearHtml)
        {
            List<NewsItem> res = new List<NewsItem>();
            string html = yearHtml ?? "";
            MatchCollection ms = Regex.Matches(html, "<a[^>]+href=['\"]([^'\"]+)['\"][^>]*>([\\s\\S]*?)</a>");
            DateTime now = DateTime.Now;
            foreach (Match m in ms)
            {
                string text = CleanText(m.Groups[2].Value);
                if (text.IndexOf("货币政策执行报告") < 0 || text.IndexOf("季度") < 0) continue;
                string href = AbsolutePbc(m.Groups[1].Value);
                string after = html.Substring(m.Index + m.Length, Math.Min(320, html.Length - (m.Index + m.Length)));
                Match dm = Regex.Match(after, "(20\\d{2}-\\d{2}-\\d{2})");
                DateTime dt = DateTime.MinValue;
                if (dm.Success) dt = V21Time.ParseLocal(dm.Groups[1].Value);
                string display;
                if (dt != DateTime.MinValue) display = dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                else
                {
                    Match ym = Regex.Match(text, "(20\\d{2})年(.)季度");
                    if (ym.Success)
                    {
                        int y = int.Parse(ym.Groups[1].Value, CultureInfo.InvariantCulture);
                        string q = ym.Groups[2].Value;
                        int mon = q == "一" ? 1 : (q == "二" ? 4 : (q == "三" ? 7 : 10));
                        dt = new DateTime(y, mon, 1);
                        display = y + "年" + q + "季度";
                    }
                    else { display = "中国人民银行"; dt = new DateTime(now.Year, 1, 1); }
                }
                NewsItem it = new NewsItem();
                it.id = MakeId("policy", "pbc" + href);
                it.module = "policy";
                it.title = text;
                it.summary = "中国人民银行 · 货币政策执行报告";
                it.source = "中国人民银行";
                it.ts = TsFromDate(dt);
                it.time = display;
                it.url = href;
                res.Add(it);
            }
            return res;
        }

        public static YieldCache ParseYield(string json, out string err)
        {
            err = "";
            YieldCache y = new YieldCache();
            try
            {
                Dictionary<string, object> root = Api.ParseJson(json);
                Dictionary<string, object> result = J.D(root.ContainsKey("result") ? root["result"] : null);
                IList list = J.L(result != null && result.ContainsKey("data") ? result["data"] : null);
                if (list == null || list.Count == 0) { err = "返回为空"; return y; }
                Dictionary<string, object> row = J.D(list[0]);
                y.date = J.FS(row, "SOLAR_DATE");
                if (y.date.Length > 10) y.date = y.date.Substring(0, 10);
                y.y2 = J.F(row, "EMM00588704");
                y.y5 = J.F(row, "EMM00166462");
                y.y10 = J.F(row, "EMM00166466");
                y.y30 = J.F(row, "EMM00166469");
                y.spread = J.F(row, "EMM01276014");
                if (double.IsNaN(y.y10)) { err = "10年期字段为空"; return y; }
                if (double.IsNaN(y.spread) && !double.IsNaN(y.y10) && !double.IsNaN(y.y2)) y.spread = y.y10 - y.y2;
                y.ok = true;
                y.source = "中债国债收益率曲线 · 东方财富";
                y.updatedAt = V21Time.Stamp(DateTime.Now);
            }
            catch (Exception ex) { err = NewsCenter.ShortErr(ex); }
            return y;
        }

        public static List<NewsItem> ParseReports(string json)
        {
            List<NewsItem> res = new List<NewsItem>();
            Dictionary<string, object> root = Api.ParseJson(json);
            IList list = J.L(root.ContainsKey("data") ? root["data"] : null);
            if (list == null) return res;
            DateTime now = DateTime.Now;
            foreach (object o in list)
            {
                Dictionary<string, object> d = J.D(o);
                if (d == null) continue;
                string title = CleanText(J.FS(d, "title"));
                if (title.Length == 0) continue;
                string stock = CleanText(J.FS(d, "stockName"));
                string code = J.FS(d, "stockCode").Trim();
                string org = CleanText(J.FS(d, "orgSName"));
                string rating = CleanText(J.FS(d, "emRatingName"));
                string researcher = CleanText(J.FS(d, "researcher"));
                string info = J.FS(d, "infoCode").Trim();
                DateTime dt = V21Time.ParseLocal(J.FS(d, "publishDate"));
                NewsItem it = new NewsItem();
                it.id = MakeId("report", info.Length > 0 ? info : stock + title);
                it.module = "report";
                it.title = stock.Length > 0 && title.IndexOf(stock) < 0 ? stock + "：" + title : title;
                string sm = org;
                if (rating.Length > 0) sm += (sm.Length > 0 ? " · " : "") + rating;
                if (researcher.Length > 0) sm += (sm.Length > 0 ? " · " : "") + researcher;
                it.summary = sm.Length > 0 ? sm : "券商研究报告";
                it.source = "东方财富 研报";
                it.ts = TsFromDate(dt);
                it.time = V21Time.Display(it.ts, now);
                it.url = info.Length > 0 ? "https://data.eastmoney.com/report/zw_stock.jshtml?infocode=" + info : "https://data.eastmoney.com/report/";
                it.related = stock;
                res.Add(it);
            }
            return res;
        }

        public static List<NewsItem> ParseQa(string json)
        {
            List<NewsItem> res = new List<NewsItem>();
            Dictionary<string, object> root = Api.ParseJson(json);
            IList list = J.L(root.ContainsKey("results") ? root["results"] : null);
            if (list == null) return res;
            DateTime now = DateTime.Now;
            foreach (object o in list)
            {
                Dictionary<string, object> d = J.D(o);
                if (d == null) continue;
                string company = CleanText(J.FS(d, "companyShortName"));
                string code = J.FS(d, "stockCode").Trim();
                string text = CleanText(J.FS(d, "mainContent"));
                if (text.Length == 0) continue;
                string pub = J.FS(d, "pubDate");
                long ms = 0;
                long.TryParse(pub, out ms);
                DateTime dt = ms > 0 ? V21Time.FromMs(ms) : V21Time.ParseLocal(J.FS(d, "packageDate"));
                NewsItem it = new NewsItem();
                it.id = MakeId("qa", J.FS(d, "indexId"));
                it.module = "qa";
                it.title = (company.Length > 0 ? company + "：" : "") + Truncate(text, 44);
                it.summary = Truncate(text, 160);
                it.source = "深交所互动易";
                it.ts = TsFromDate(dt);
                it.time = V21Time.Display(it.ts, now);
                it.url = code.Length > 0 ? "https://irm.cninfo.com.cn/ircs/company?stockCode=" + code : "https://irm.cninfo.com.cn/";
                it.related = company;
                res.Add(it);
            }
            return res;
        }

        static double Fld(string[] f, int i)
        {
            if (f == null || i < 0 || i >= f.Length) return double.NaN;
            double v;
            if (double.TryParse(f[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            return double.NaN;
        }

        static string FmtQuoteTime(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length < 12) return "";
            return s.Substring(4, 2) + "-" + s.Substring(6, 2) + " " + s.Substring(8, 2) + ":" + s.Substring(10, 2);
        }

        public static ExtrasCache ParseTencentBatch(string text, out string err)
        {
            err = "";
            ExtrasCache ec = new ExtrasCache();
            ec.stocks = new List<StockExtra>();
            ec.etfs = new List<StockExtra>();
            if (string.IsNullOrEmpty(text)) { err = "返回为空"; return ec; }
            MatchCollection ms = Regex.Matches(text, "v_([a-z]{2})(\\d{6})=\"([^\"]*)\"");
            if (ms.Count == 0) { err = "无法解析行情"; return ec; }
            foreach (Match m in ms)
            {
                string market = m.Groups[1].Value;
                string code = m.Groups[2].Value;
                string[] f = m.Groups[3].Value.Split('~');
                if (f.Length < 46) continue;
                StockExtra e = new StockExtra();
                e.market = market; e.code = code; e.name = f.Length > 1 ? CleanText(f[1]) : code;
                e.price = Fld(f, 3); e.prevClose = Fld(f, 4); e.open = Fld(f, 5); e.pct = Fld(f, 32);
                e.amount = Fld(f, 37);
                if (double.IsNaN(e.pct) && e.price > 0 && e.prevClose > 0) e.pct = (e.price / e.prevClose - 1.0) * 100.0;
                e.floatShares = Fld(f, 72); e.totalShares = Fld(f, 73);
                e.floatMv = Fld(f, 44); e.totalMv = Fld(f, 45);
                e.iopv = Fld(f, 78); e.iopvPct = Fld(f, 77);
                e.quoteTime = FmtQuoteTime(f.Length > 30 ? f[30] : "");
                string kind = f.Length > 61 ? f[61] : "";
                bool isEtf = kind.IndexOf("ETF", StringComparison.OrdinalIgnoreCase) >= 0 || code.StartsWith("5") || code.StartsWith("1");
                if (isEtf)
                {
                    e.kind = "etf";
                    if (double.IsNaN(e.iopvPct) && e.iopv > 0 && e.price > 0) e.iopvPct = (e.price / e.iopv - 1.0) * 100.0;
                    ec.etfs.Add(e);
                }
                else
                {
                    e.kind = "stock";
                    ec.stocks.Add(e);
                }
            }
            ec.ok = ec.stocks.Count > 0 || ec.etfs.Count > 0;
            if (!ec.ok) err = "行情为空";
            ec.source = "腾讯行情";
            ec.updatedAt = V21Time.Stamp(DateTime.Now);
            return ec;
        }
    }

    static class IntelContextBuilder
    {
        public static IntelContext Build()
        {
            IntelContext ctx = new IntelContext();
            ctx.Concepts.AddRange(new string[] { "电网", "特高压", "有色", "稀土", "稀有金属", "黄金", "贵金属", "电子", "半导体", "芯片", "化工", "纳指", "纳斯达克", "美联储", "央行", "降准", "降息", "LPR", "MLF", "国债", "关税", "出口", "PMI", "CPI" });
            HashSet<string> seenStock = new HashSet<string>();
            HashSet<string> seenEtf = new HashSet<string>();
            try
            {
                List<WatchItem> wl = WatchStore.Load();
                foreach (WatchItem w in wl)
                {
                    if (w != null && w.kind == "stock" && w.code != null && w.code.Length == 6 && seenStock.Add(w.code))
                    {
                        ctx.StockCodes.Add(w.code);
                        ctx.StockNames[w.code] = w.name ?? w.code;
                    }
                }
            }
            catch { }
            HashSet<string> fundCodes = new HashSet<string>();
            try
            {
                AppConfig cfg = ConfigStore.Load();
                PortfolioData data = PortfolioStore.LoadOrMigrate(cfg);
                PortfolioState st = PortfolioStore.BuildState(data);
                foreach (PortfolioFund f in st.ActiveFunds)
                {
                    if (f == null) continue;
                    if (!string.IsNullOrEmpty(f.code)) fundCodes.Add(f.code);
                    string etf = (f.etfCode ?? "").Trim();
                    if (etf.Length == 6 && seenEtf.Add(etf)) ctx.EtfCodes.Add(etf);
                }
            }
            catch { }
            try
            {
                string path = Path.Combine(Store.DataRoot, "holdings_cache.json");
                if (File.Exists(path))
                {
                    Dictionary<string, HoldingsEntry> hc = Api.Deserialize<Dictionary<string, HoldingsEntry>>(File.ReadAllText(path, Encoding.UTF8));
                    if (hc != null)
                    {
                        foreach (KeyValuePair<string, HoldingsEntry> kv in hc)
                        {
                            string key = kv.Key ?? "";
                            if (key.Length == 6 && (key.StartsWith("5") || (key.StartsWith("1") && !fundCodes.Contains(key))))
                            {
                                if (seenEtf.Add(key)) ctx.EtfCodes.Add(key);
                            }
                            if (kv.Value == null || kv.Value.items == null) continue;
                            foreach (HoldingItem hi in kv.Value.items)
                            {
                                if (hi == null) continue;
                                string c = (hi.code ?? "").Trim();
                                if (c.Length != 6) continue;
                                if (c[0] != '0' && c[0] != '3' && c[0] != '6' && c[0] != '8') continue;
                                if (seenStock.Add(c))
                                {
                                    ctx.StockCodes.Add(c);
                                    ctx.StockNames[c] = string.IsNullOrEmpty(hi.name) ? c : hi.name;
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            return ctx;
        }
    }

    static class NewsCenter
    {
        public static string ShortErr(Exception ex)
        {
            string m = ex == null ? "" : (ex.Message ?? "");
            if (ex is WebException && ex.Message.IndexOf("404") >= 0) m = "源站返回 404";
            m = m.Replace("\r", " ").Replace("\n", " ").Trim();
            if (m.Length > 70) m = m.Substring(0, 70);
            return m;
        }

        static string ModuleName(string mod)
        {
            if (mod == "ann") return "公告";
            if (mod == "news") return "快讯";
            if (mod == "policy") return "政策/央行";
            if (mod == "report") return "研报";
            if (mod == "qa") return "董秘问答";
            return mod;
        }

        static bool Fresh(string updatedAt, TimeSpan ttl, DateTime now)
        {
            DateTime dt = V21Time.ParseLocal(updatedAt);
            if (dt == DateTime.MinValue) return false;
            return (now - dt) < ttl;
        }

        public static int TtlSeconds(string module, DateTime now)
        {
            if (module == "news") return 180;
            if (module == "ann") return 600;
            if (module == "report") return 1800;
            if (module == "qa") return 1800;
            if (module == "policy") return 14400;
            if (module == "yield") return 1800;
            if (module == "extras") return IsTradingWindow(now) ? 60 : 300;
            return 600;
        }

        static bool IsTradingWindow(DateTime now)
        {
            if (now.DayOfWeek == DayOfWeek.Saturday || now.DayOfWeek == DayOfWeek.Sunday) return false;
            TimeSpan t = now.TimeOfDay;
            return t >= new TimeSpan(9, 10, 0) && t <= new TimeSpan(15, 5, 0);
        }

        public static IntelSnapshot LoadCached()
        {
            IntelSnapshot s = new IntelSnapshot();
            string[] mods = { "ann", "news", "policy", "report", "qa" };
            foreach (string k in mods)
            {
                ModuleCache m = NewsCacheStore.Load<ModuleCache>(k);
                if (m == null) { m = new ModuleCache(); m.module = k; }
                if (m.items == null) m.items = new List<NewsItem>();
                s.Modules[k] = m;
            }
            YieldCache y = NewsCacheStore.Load<YieldCache>("yield");
            s.Yield = y ?? new YieldCache();
            ExtrasCache ex = NewsCacheStore.Load<ExtrasCache>("extras");
            s.Extras = ex ?? new ExtrasCache();
            s.Stocks = s.Extras.stocks ?? new List<StockExtra>();
            s.Etfs = s.Extras.etfs ?? new List<StockExtra>();
            s.Tushare = TushareStore.LoadStatus();
            s.RebuildItems();
            DateTime latest = DateTime.MinValue;
            foreach (string k in mods)
            {
                DateTime dt = V21Time.ParseLocal(s.GetModule(k).updatedAt);
                if (dt > latest) latest = dt;
            }
            s.builtAt = latest;
            return s;
        }

        static List<NewsItem> FetchModule(string mod, IntelContext ctx, out string source, out string err)
        {
            source = ""; err = "";
            if (mod == "ann")
            {
                List<string> codes = new List<string>();
                if (ctx != null) foreach (string c in ctx.StockCodes) { if (codes.Count < 12) codes.Add(c); }
                string url = "https://np-anotice-stock.eastmoney.com/api/security/ann?sr=-1&page_size=30&page_index=1&ann_type=A&client_source=web";
                if (codes.Count > 0) url += "&stock_list=" + Uri.EscapeDataString(string.Join(",", codes.ToArray()));
                string txt = HttpV21.Get(url, Encoding.UTF8, "https://data.eastmoney.com/", 9000);
                List<NewsItem> items = NewsParsers.ParseAnnouncements(txt);
                if (items.Count == 0) throw new Exception("返回为空");
                source = "东方财富 公告";
                return items;
            }
            if (mod == "news")
            {
                string em = "https://np-listapi.eastmoney.com/comm/web/getFastNewsList?client=web&biz=web_724&fastColumn=102&sortEnd=&pageSize=40&req_trace=" + DateTime.Now.Ticks.ToString(CultureInfo.InvariantCulture);
                string err1 = "";
                try
                {
                    string txt = HttpV21.Get(em, Encoding.UTF8, "https://kuaixun.eastmoney.com/", 8000);
                    List<NewsItem> items = NewsParsers.ParseEastmoneyFastNews(txt);
                    if (items.Count > 0) { source = "东方财富 快讯"; return items; }
                    err1 = "东方财富快讯为空";
                }
                catch (Exception ex1) { err1 = ShortErr(ex1); }
                string sina = "https://zhibo.sina.com.cn/api/zhibo/feed?page=1&page_size=40&zhibo_id=152&tag_id=0&direction=0";
                try
                {
                    string txt2 = HttpV21.Get(sina, Encoding.UTF8, "https://finance.sina.com.cn/", 8000);
                    List<NewsItem> items2 = NewsParsers.ParseSinaLive(txt2);
                    if (items2.Count > 0) { source = "新浪财经 7×24"; return items2; }
                    err = "东方财富：" + err1 + "；新浪：返回为空";
                    return new List<NewsItem>();
                }
                catch (Exception ex2)
                {
                    err = "东方财富：" + err1 + "；新浪：" + ShortErr(ex2);
                    return new List<NewsItem>();
                }
            }
            if (mod == "policy")
            {
                List<NewsItem> all = new List<NewsItem>();
                List<string> srcs = new List<string>();
                List<string> errs = new List<string>();
                try
                {
                    string gov = HttpV21.Get("https://www.gov.cn/zhengce/zuixin/ZUIXINZHENGCE.json", Encoding.UTF8, "https://www.gov.cn/zhengce/zuixin/", 9000);
                    List<NewsItem> g = NewsParsers.ParseGovPolicy(gov);
                    if (g.Count > 0) { for (int i = 0; i < g.Count && i < 16; i++) all.Add(g[i]); srcs.Add("中国政府网"); }
                    else errs.Add("中国政府网返回为空");
                }
                catch (Exception ex) { errs.Add("中国政府网：" + ShortErr(ex)); }
                try
                {
                    string idx = HttpV21.Get("http://www.pbc.gov.cn/zhengcehuobisi/125207/125227/125957/index.html", Encoding.UTF8, "http://www.pbc.gov.cn/", 9000);
                    string yearUrl = NewsParsers.ExtractPbcYearPage(idx);
                    if (yearUrl.Length > 0)
                    {
                        string yh = HttpV21.Get(yearUrl, Encoding.UTF8, "http://www.pbc.gov.cn/", 9000);
                        List<NewsItem> pbc = NewsParsers.ParsePbcReports(yh);
                        if (pbc.Count > 0)
                        {
                            for (int i = 0; i < pbc.Count && i < 10; i++) all.Add(pbc[i]);
                            srcs.Add("中国人民银行");
                        }
                        else errs.Add("央行报告为空");
                    }
                    else errs.Add("央行年度页面未找到");
                }
                catch (Exception ex) { errs.Add("中国人民银行：" + ShortErr(ex)); }
                source = string.Join(" + ", srcs.ToArray());
                if (all.Count == 0)
                {
                    err = errs.Count > 0 ? string.Join("；", errs.ToArray()) : "返回为空";
                    return new List<NewsItem>();
                }
                return all;
            }
            if (mod == "report")
            {
                DateTime today = DateTime.Today;
                string beg = today.AddDays(-120).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                string end = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                string url = "https://reportapi.eastmoney.com/report/list?industryCode=*&pageSize=40&industry=*&rating=&ratingChange=&beginTime=" + beg + "&endTime=" + end + "&pageNo=1&fields=&qType=0&orgCode=&code=&rcode=&p=1&pageNum=1";
                string txt = HttpV21.Get(url, Encoding.UTF8, "https://data.eastmoney.com/", 9000);
                List<NewsItem> items = NewsParsers.ParseReports(txt);
                if (items.Count == 0) throw new Exception("返回为空");
                HashSet<string> mine = new HashSet<string>();
                if (ctx != null) foreach (string c in ctx.StockCodes) mine.Add(c);
                // Keep all latest reports (holdings-related ones are prioritised after fetch, where names are available).
                source = "东方财富 研报";
                return items;
            }
            if (mod == "qa")
            {
                string[] kws = { "回购", "分红" };
                List<NewsItem> items = new List<NewsItem>();
                string lastErr = "";
                foreach (string kw in kws)
                {
                    try
                    {
                        string body = "pageNo=1&pageSize=50&searchTypes=1&market=&keyWord=" + Uri.EscapeDataString(kw);
                        string txt = HttpV21.Post("https://irm.cninfo.com.cn/newircs/index/search", body, "application/x-www-form-urlencoded; charset=utf-8", "https://irm.cninfo.com.cn/", 9000);
                        List<NewsItem> part = NewsParsers.ParseQa(txt);
                        foreach (NewsItem it in part) { bool dup = false; foreach (NewsItem x in items) if (x.id == it.id) { dup = true; break; } if (!dup) items.Add(it); }
                        if (items.Count > 0) break;
                    }
                    catch (Exception ex) { lastErr = ShortErr(ex); }
                }
                if (items.Count == 0) throw new Exception(lastErr.Length > 0 ? lastErr : "返回为空");
                HashSet<string> mine = new HashSet<string>();
                if (ctx != null) foreach (string c in ctx.StockCodes) mine.Add(c);
                List<NewsItem> rel = new List<NewsItem>(), other = new List<NewsItem>();
                foreach (NewsItem it in items)
                {
                    bool hit = false;
                    if (it.related != null && it.related.Length > 0)
                    {
                        foreach (string code in mine) { string nm; if (ctx.StockNames.TryGetValue(code, out nm) && it.related == nm) { hit = true; break; } }
                    }
                    if (hit) rel.Add(it); else other.Add(it);
                }
                List<NewsItem> final = new List<NewsItem>();
                for (int i = 0; i < rel.Count && final.Count < 10; i++) final.Add(rel[i]);
                for (int i = 0; i < other.Count && final.Count < 24; i++) final.Add(other[i]);
                source = "深交所互动易";
                return final;
            }
            err = "未知模块";
            return new List<NewsItem>();
        }

        static void ApplyRelated(List<NewsItem> items, IntelContext ctx)
        {
            if (items == null || ctx == null) return;
            foreach (NewsItem it in items)
            {
                if (it == null) continue;
                if (!string.IsNullOrEmpty(it.related)) continue;
                string text = (it.title ?? "") + " " + (it.summary ?? "");
                List<string> hits = new List<string>();
                foreach (KeyValuePair<string, string> kv in ctx.StockNames)
                {
                    if (!string.IsNullOrEmpty(kv.Value) && text.IndexOf(kv.Value, StringComparison.Ordinal) >= 0)
                    {
                        if (!hits.Contains(kv.Value)) hits.Add(kv.Value);
                        if (hits.Count >= 2) break;
                    }
                }
                if (hits.Count == 0)
                {
                    foreach (string kw in ctx.Concepts)
                    {
                        if (text.IndexOf(kw, StringComparison.Ordinal) >= 0)
                        {
                            if (!hits.Contains(kw)) hits.Add(kw);
                            if (hits.Count >= 2) break;
                        }
                    }
                }
                if (hits.Count > 0) it.related = string.Join(" / ", hits.ToArray());
            }
        }

        static List<NewsItem> SortReportsPreferHoldings(List<NewsItem> items, IntelContext ctx)
        {
            HashSet<string> names = new HashSet<string>();
            if (ctx != null) foreach (KeyValuePair<string, string> kv in ctx.StockNames) if (!string.IsNullOrEmpty(kv.Value)) names.Add(kv.Value);
            List<NewsItem> rel = new List<NewsItem>(), other = new List<NewsItem>();
            foreach (NewsItem it in items)
            {
                bool hit = false;
                if (!string.IsNullOrEmpty(it.related) && names.Contains(it.related)) hit = true;
                if (hit) rel.Add(it); else other.Add(it);
            }
            List<NewsItem> final = new List<NewsItem>();
            for (int i = 0; i < rel.Count && final.Count < 14; i++) final.Add(rel[i]);
            for (int i = 0; i < other.Count && final.Count < 30; i++) final.Add(other[i]);
            return final;
        }

        static ExtrasCache FetchExtras(IntelContext ctx, ExtrasCache old, out string err)
        {
            err = "";
            List<string> symbols = new List<string>();
            List<string> stockCodes = new List<string>();
            List<string> etfCodes = new List<string>();
            if (ctx != null)
            {
                foreach (string c in ctx.StockCodes) { if (stockCodes.Count >= 5) break; stockCodes.Add(c); symbols.Add(ToTencentSymbol(c)); }
                foreach (string c in ctx.EtfCodes) { if (etfCodes.Count >= 7) break; etfCodes.Add(c); symbols.Add(ToTencentSymbol(c)); }
            }
            if (symbols.Count == 0) { err = "无股票/ETF 代码"; return null; }
            string url = "https://qt.gtimg.cn/q=" + string.Join(",", symbols.ToArray());
            try
            {
                string txt = HttpV21.Get(url, Encoding.GetEncoding("gb18030"), "https://gu.qq.com/", 8000);
                string pe;
                ExtrasCache ec = NewsParsers.ParseTencentBatch(txt, out pe);
                if (!ec.ok) { err = pe.Length > 0 ? pe : "返回为空"; return null; }
                List<StockExtra> stocks = new List<StockExtra>();
                List<StockExtra> etfs = new List<StockExtra>();
                foreach (string c in stockCodes) foreach (StockExtra e in ec.stocks) if (e.code == c && e.kind == "stock") { stocks.Add(e); break; }
                foreach (string c in etfCodes) foreach (StockExtra e in ec.etfs) if (e.code == c && e.kind == "etf") { etfs.Add(e); break; }
                ec.stocks = stocks; ec.etfs = etfs;
                ec.ok = stocks.Count > 0 || etfs.Count > 0;
                if (!ec.ok) { err = "解析后无匹配标的"; return null; }
                return ec;
            }
            catch (Exception ex) { err = ShortErr(ex); return null; }
        }

        static string ToTencentSymbol(string code)
        {
            code = (code ?? "").Trim();
            if (code.Length != 6) return code;
            if (code[0] == '6' || code[0] == '9' || code[0] == '5') return "sh" + code;
            return "sz" + code;
        }

        static YieldCache FetchYield()
        {
            string url = "https://datacenter-web.eastmoney.com/api/data/v1/get?reportName=RPTA_WEB_TREASURYYIELD&columns=ALL&sortColumns=SOLAR_DATE&sortTypes=-1&pageSize=3&pageNumber=1";
            string txt = HttpV21.Get(url, Encoding.UTF8, "https://data.eastmoney.com/", 9000);
            string err;
            YieldCache y = NewsParsers.ParseYield(txt, out err);
            if (!y.ok && err.Length > 0) throw new Exception(err);
            return y;
        }

        public static IntelSnapshot RefreshAll(AppConfig cfg, IntelContext ctx, bool force)
        {
            DateTime now = DateTime.Now;
            IntelSnapshot s = LoadCached();
            string[] mods = { "ann", "news", "policy", "report", "qa" };
            foreach (string mod in mods)
            {
                ModuleCache old = s.GetModule(mod);
                bool fresh = !force && old.ok && Fresh(old.updatedAt, TimeSpan.FromSeconds(TtlSeconds(mod, now)), now);
                if (fresh) continue;
                ModuleCache mc = new ModuleCache();
                mc.module = mod;
                mc.updatedAt = V21Time.Stamp(now);
                mc.source = old.source;
                mc.items = new List<NewsItem>();
                string src, err;
                List<NewsItem> items = FetchModule(mod, ctx, out src, out err);
                if (items != null && items.Count > 0)
                {
                    if (mod == "report") items = SortReportsPreferHoldings(items, ctx);
                    ApplyRelated(items, ctx);
                    mc.ok = true; mc.source = src.Length > 0 ? src : old.source; mc.message = "";
                    mc.items = items;
                }
                else
                {
                    mc.ok = false;
                    mc.message = err.Length > 0 ? err : "刷新失败";
                    mc.items = old.items ?? new List<NewsItem>();
                    mc.source = !string.IsNullOrEmpty(old.source) ? old.source : src;
                }
                s.Modules[mod] = mc;
                NewsCacheStore.Save(mod, mc);
            }

            // yield
            bool yieldFresh = !force && s.Yield != null && s.Yield.ok && Fresh(s.Yield.updatedAt, TimeSpan.FromSeconds(TtlSeconds("yield", now)), now);
            if (!yieldFresh)
            {
                YieldCache oldY = s.Yield ?? new YieldCache();
                try
                {
                    YieldCache ny = FetchYield();
                    ny.ok = true; ny.message = "";
                    s.Yield = ny;
                }
                catch (Exception ex)
                {
                    YieldCache fail = new YieldCache();
                    if (oldY.HasData) { fail.y2 = oldY.y2; fail.y5 = oldY.y5; fail.y10 = oldY.y10; fail.y30 = oldY.y30; fail.spread = oldY.spread; fail.date = oldY.date; fail.source = oldY.source; }
                    fail.ok = false; fail.message = ShortErr(ex); fail.updatedAt = V21Time.Stamp(now);
                    s.Yield = fail;
                }
                NewsCacheStore.Save("yield", s.Yield);
            }

            // extras (auction/open snapshot, share capital, ETF IOPV)
            bool extrasFresh = !force && s.Extras != null && s.Extras.ok && Fresh(s.Extras.updatedAt, TimeSpan.FromSeconds(TtlSeconds("extras", now)), now);
            if (!extrasFresh)
            {
                ExtrasCache oldE = s.Extras ?? new ExtrasCache();
                string err;
                ExtrasCache ne = FetchExtras(ctx, oldE, out err);
                if (ne != null)
                {
                    ne.ok = true; ne.message = "";
                    s.Extras = ne;
                }
                else
                {
                    ExtrasCache fail = new ExtrasCache();
                    fail.ok = false; fail.message = err.Length > 0 ? err : "行情刷新失败";
                    fail.updatedAt = V21Time.Stamp(now);
                    fail.source = oldE.source;
                    fail.stocks = oldE.stocks ?? new List<StockExtra>();
                    fail.etfs = oldE.etfs ?? new List<StockExtra>();
                    s.Extras = fail;
                }
                NewsCacheStore.Save("extras", s.Extras);
            }
            s.Stocks = s.Extras.stocks ?? new List<StockExtra>();
            s.Etfs = s.Extras.etfs ?? new List<StockExtra>();
            s.Tushare = TushareStore.LoadStatus();
            s.RebuildItems();
            s.builtAt = now;
            return s;
        }
    }

    static class NewsCli
    {
        public static void RefreshAndDump(string path)
        {
            StringBuilder sb = new StringBuilder();
            try
            {
                AppConfig cfg = ConfigStore.Load();
                IntelContext ctx = IntelContextBuilder.Build();
                IntelSnapshot s = NewsCenter.RefreshAll(cfg, ctx, true);
                TushareStatus ts = TushareStore.RefreshIfDue(ctx.StockCodes, false);
                s.Tushare = ts;
                sb.AppendLine("builtAt=" + V21Time.Stamp(s.builtAt));
                sb.AppendLine("stocks=" + string.Join(",", ctx.StockCodes.ToArray()));
                sb.AppendLine("etfs=" + string.Join(",", ctx.EtfCodes.ToArray()));
                foreach (string k in new string[] { "ann", "news", "policy", "report", "qa" })
                {
                    ModuleCache m = s.GetModule(k);
                    sb.AppendLine("module." + k + " ok=" + m.ok + " n=" + m.items.Count + " source=" + m.source + " updated=" + m.updatedAt + " msg=" + m.message);
                    for (int i = 0; i < m.items.Count && i < 3; i++)
                    {
                        NewsItem it = m.items[i];
                        sb.AppendLine("  [" + it.time + "] " + it.title + " | " + it.related + " | " + it.url);
                    }
                }
                sb.AppendLine("yield ok=" + s.Yield.ok + " date=" + s.Yield.date + " 2y=" + s.Yield.y2 + " 5y=" + s.Yield.y5 + " 10y=" + s.Yield.y10 + " 30y=" + s.Yield.y30 + " spread=" + s.Yield.spread + " msg=" + s.Yield.message);
                sb.AppendLine("extras ok=" + s.Extras.ok + " stocks=" + s.Stocks.Count + " etfs=" + s.Etfs.Count + " msg=" + s.Extras.message + " updated=" + s.Extras.updatedAt);
                foreach (StockExtra e in s.Stocks) sb.AppendLine("  stock " + e.code + " " + e.name + " open=" + e.open + " pct=" + e.pct + " totalShares=" + e.totalShares + " totalMv=" + e.totalMv);
                foreach (StockExtra e in s.Etfs) sb.AppendLine("  etf " + e.code + " " + e.name + " price=" + e.price + " iopv=" + e.iopv + " prem=" + e.iopvPct);
                sb.AppendLine("tushare configured=" + ts.configured + " ok=" + ts.ok + " rows=" + ts.rows + " msg=" + ts.message);
            }
            catch (Exception ex)
            {
                sb.AppendLine("ERROR " + ex.ToString());
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }
    }
}
