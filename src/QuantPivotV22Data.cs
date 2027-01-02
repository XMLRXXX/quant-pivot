using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace QuantPivot
{
    // ======================= v2.2 K-line data =======================

    class Bar
    {
        public string date;
        public double open, high, low, close, volume, amount, pct;
        public Bar() { date = ""; open = high = low = close = volume = amount = pct = double.NaN; }
    }

    class KlineSeries
    {
        public bool ok;
        public string error = "";
        public string market = "";
        public string code = "";
        public string name = "";
        public string period = "day";
        public string source = "";
        public List<Bar> bars = new List<Bar>();
        public long fetchedAt;
        public int requestedCount;
        // v3.8.1 数据校验与缓存版本：旧缓存会被拒绝并重新拉取，避免错配/旧格式继续显示
        public string schemaVersion = "";
        public string adjust = "qfq";
        public string fetchedAtText = "";
        public bool validated = false;
        public string qualityLevel = "PASS";
        public string qualityNote = "";
        public KlineSeries() { bars = new List<Bar>(); }
    }

    static class KlineService
    {
        public const string SchemaVersion = "qp.kline.v3";
        public const int MaxHistoryBars = 640;
        public const int MaxMinuteBars = 320;

        public static string Dir
        {
            get { return Path.Combine(Store.DataRoot, "kline"); }
        }

        public static bool IsIntradayPeriod(string period)
        {
            return period == "min" || period == "m1" || period == "m5" || period == "m15" || period == "m30" || period == "m60";
        }

        public static bool IsSupportedPeriod(string period)
        {
            return period == "min" || period == "m1" || period == "m5" || period == "m15" || period == "m30" || period == "m60"
                || period == "day" || period == "week" || period == "month";
        }

        public static int DefaultCount(string period)
        {
            if (period == "min" || IsIntradayPeriod(period)) return MaxMinuteBars;
            return MaxHistoryBars;
        }

        public static bool IsTradingTime(DateTime now)
        {
            try { if (!QpDataCalendar.IsTradingDay(now)) return false; } catch { }
            TimeSpan t = now.TimeOfDay;
            return (t >= new TimeSpan(9, 15, 0) && t <= new TimeSpan(11, 30, 0))
                || (t >= new TimeSpan(13, 0, 0) && t <= new TimeSpan(15, 0, 30));
        }

        public static string PeriodLabel(string period)
        {
            if (period == "min") return "分时";
            if (period == "m1") return "1分";
            if (period == "m5") return "5分";
            if (period == "m15") return "15分";
            if (period == "m30") return "30分";
            if (period == "m60") return "60分";
            if (period == "week") return "周K";
            if (period == "month") return "月K";
            return "日K";
        }

        public static string MarketForCode(string code)
        {
            code = code ?? "";
            if (code.StartsWith("5") || code.StartsWith("6") || code.StartsWith("9")) return "sh";
            if (code.StartsWith("0") || code.StartsWith("1") || code.StartsWith("2") || code.StartsWith("3")) return "sz";
            return "sh";
        }

        // 场外基金没有交易所K线，映射到对应场内ETF/指数代理（明确标注代理）
        public static bool ResolveFundProxy(PortfolioFund f, out string market, out string code, out string label)
        {
            market = ""; code = ""; label = "";
            if (f == null) return false;
            string pc = (f.proxyCode ?? "").Trim();
            if (pc.Length == 6)
            {
                code = pc; market = MarketForCode(code);
                label = (string.IsNullOrEmpty(f.proxyLabel) ? (code + " 代理K线") : f.proxyLabel);
                return true;
            }
            // 精确基金代码映射优先：避免泛化关键词/误录 etfCode 把不同指数配错（如 012643→515080，而不是 510880）
            string fixedCode, fixedLabel;
            if (HoldingRules.TryKnownFundProxy(f.code, out fixedCode, out fixedLabel))
            {
                code = fixedCode; market = MarketForCode(code); label = fixedLabel;
                return true;
            }
            if (!string.IsNullOrEmpty(f.etfCode))
            {
                code = f.etfCode.Trim();
                market = MarketForCode(code);
                label = code + " " + (string.IsNullOrEmpty(f.etfName) ? "对应ETF" : f.etfName);
                return true;
            }
            string hintCode, hintLabel;
            string text = (f.name ?? "") + " " + (f.indexName ?? "") + " " + (f.etfName ?? "") + " " + (f.group ?? "");
            if (HoldingRules.TryProxyHint(text, out hintCode, out hintLabel))
            {
                code = hintCode; market = MarketForCode(code); label = hintLabel;
                return true;
            }
            return false;
        }

        static int TtlSeconds(string period)
        {
            DateTime now = QpClock.Now;
            bool trading = IsTradingTime(now);
            if (trading && IsIntradayPeriod(period)) return 3;
            if (trading) return 180;
            return 6 * 3600;
        }

        public static KlineSeries LoadCached(string market, string code, string period)
        {
            return LoadCache(market, code, period);
        }

        public static KlineSeries LoadOrFetch(string market, string code, string kind, string period, int count, bool force)
        {
            market = (market ?? "").ToLowerInvariant();
            period = string.IsNullOrEmpty(period) ? "day" : period;
            KlineSeries cached = LoadCache(market, code, period);
            long nowUnix = UnixNow();
            if (!force && cached != null && cached.ok && cached.bars.Count > 0 && cached.requestedCount >= count && nowUnix - cached.fetchedAt < TtlSeconds(period))
                return cached;
            KlineSeries s = Fetch(market, code, kind, period, count);
            if (s.ok && s.bars.Count > 0)
            {
                SaveCache(s);
                return s;
            }
            if (cached != null && cached.ok && cached.bars.Count > 0)
            {
                cached.error = "实时刷新失败，显示缓存：" + (s.error ?? "");
                cached.qualityLevel = "WARN";
                cached.qualityNote = string.IsNullOrEmpty(s.error) ? "实时刷新失败，使用缓存" : ("实时刷新失败：" + s.error);
                return cached;
            }
            return s;
        }

        public static KlineSeries Fetch(string market, string code, string kind, string period, int count)
        {
            KlineSeries s = new KlineSeries();
            s.market = market ?? ""; s.code = code ?? ""; s.period = period ?? "day";
            s.schemaVersion = SchemaVersion;
            if (count <= 0) count = DefaultCount(s.period);
            if (IsIntradayPeriod(s.period) && count > MaxMinuteBars) count = MaxMinuteBars;
            if (!IsIntradayPeriod(s.period) && count > MaxHistoryBars) count = MaxHistoryBars;
            s.requestedCount = count;
            if (s.market == "us")
            {
                try { return ValidateSeries(FetchSinaUs(s, count)); }
                catch (Exception ex)
                {
                    KlineSeries fail = new KlineSeries();
                    fail.market = s.market; fail.code = s.code; fail.period = s.period;
                    fail.schemaVersion = SchemaVersion;
                    fail.ok = false; fail.error = "新浪美股K线：" + ex.Message;
                    return fail;
                }
            }
            if (IsIntradayPeriod(s.period))
            {
                try { s = FetchTencentMinute(s, count); }
                catch (Exception ex) { s = NewFailed(s, ex.Message); }
                if (s.ok && s.bars.Count > 0) return ValidateSeries(s);
                // 分钟线降级：新浪只支持 5/15/30/60 分钟，不支持 1 分钟与分时
                if (s.period != "m1" && s.period != "min")
                {
                    try
                    {
                        KlineSeries s2 = FetchSina(s, count);
                        if (s2.ok && s2.bars.Count > 0) { s2.qualityLevel = "WARN"; s2.qualityNote = "备用源（新浪，不复权）"; return ValidateSeries(s2); }
                    }
                    catch (Exception ex2) { s.error = (s.error ?? "") + " / 新浪：" + ex2.Message; }
                }
                if (string.IsNullOrEmpty(s.error)) s.error = "无K线数据";
                return s;
            }
            try { s = FetchTencent(s, count); }
            catch (Exception ex) { s = NewFailed(s, ex.Message); }
            if (s.ok && s.bars.Count > 0) return ValidateSeries(s);
            if (period == "day")
            {
                try
                {
                    KlineSeries s2 = FetchSina(s, count);
                    if (s2.ok && s2.bars.Count > 0) { s2.qualityLevel = "WARN"; s2.qualityNote = "备用源（新浪，不复权）"; return ValidateSeries(s2); }
                }
                catch (Exception ex2) { s.error = (s.error ?? "") + " / 新浪：" + ex2.Message; }
            }
            if (string.IsNullOrEmpty(s.error)) s.error = "无K线数据";
            return s;
        }

        static KlineSeries NewFailed(KlineSeries src, string err)
        {
            KlineSeries f = new KlineSeries();
            f.market = src.market; f.code = src.code; f.period = src.period;
            f.schemaVersion = SchemaVersion; f.ok = false; f.error = err ?? "";
            return f;
        }

        static bool HasNonPositivePrices(KlineSeries r)
        {
            if (r == null || !r.ok || r.bars == null) return false;
            foreach (Bar b in r.bars)
            {
                if (b == null) continue;
                if (b.open <= 0 || b.close <= 0 || b.high <= 0 || b.low <= 0 || double.IsNaN(b.open) || double.IsNaN(b.close) || double.IsNaN(b.high) || double.IsNaN(b.low)) return true;
            }
            return false;
        }

        static int MonthlyGapCount(List<Bar> bars)
        {
            if (bars == null || bars.Count < 2) return 0;
            string first = bars[0].date ?? "", last = bars[bars.Count - 1].date ?? "";
            DateTime d1, d2;
            if (first.Length < 7 || last.Length < 7) return 0;
            if (!DateTime.TryParseExact(first.Substring(0, 7) + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d1)) return 0;
            if (!DateTime.TryParseExact(last.Substring(0, 7) + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d2)) return 0;
            int expected = (d2.Year - d1.Year) * 12 + (d2.Month - d1.Month) + 1;
            if (expected <= bars.Count) return 0;
            return expected - bars.Count;
        }

        static KlineSeries FetchTencent(KlineSeries s, int count)
        {
            KlineSeries r = FetchTencentAdj(s, count, "qfq");
            // 长期高分红 ETF 的减法前复权在早期月份会出现负价（如 510880 月线 2008-2009）；
            // 不展示负价/不自行改数：自动切换腾讯不复权并明确标 WARN（若源本身缺月份也一并标注）。
            if (r != null && r.ok && HasNonPositivePrices(r))
            {
                KlineSeries bsrc = new KlineSeries();
                bsrc.market = s.market; bsrc.code = s.code; bsrc.period = s.period; bsrc.requestedCount = s.requestedCount; bsrc.schemaVersion = SchemaVersion;
                KlineSeries b = FetchTencentAdj(bsrc, count, "bfq");
                if (b != null && b.ok && !HasNonPositivePrices(b) && b.bars != null && b.bars.Count > 0)
                {
                    int gap = s.period == "month" ? MonthlyGapCount(b.bars) : 0;
                    b.qualityLevel = "WARN";
                    b.qualityNote = "前复权负价，已切不复权" + (gap > 0 ? "（源缺" + gap + "个月）" : "");
                    return b;
                }
            }
            return r;
        }

        static KlineSeries FetchTencentAdj(KlineSeries s, int count, string adj)
        {
            string sym = s.market + s.code;
            string url = "https://web.ifzq.gtimg.cn/appstock/app/fqkline/get?param=" + sym + "," + s.period + ",,," + count + "," + adj;
            string arrKey = adj + s.period;
            string txt = Api.GetText(url, Encoding.UTF8, "https://gu.qq.com/");
            Dictionary<string, object> root = Api.ParseJson(txt);
            Dictionary<string, object> data = J.D(root == null ? null : root["data"]);
            Dictionary<string, object> symObj = J.D(data == null ? null : data[sym]);
            if (symObj == null) { s.ok = false; s.error = "腾讯K线无数据"; return s; }
            IList arr = null;
            if (symObj.ContainsKey(arrKey)) arr = J.L(symObj[arrKey]);
            if (arr == null && symObj.ContainsKey(s.period)) arr = J.L(symObj[s.period]);
            if (arr == null && symObj.ContainsKey("qfqday")) arr = J.L(symObj["qfqday"]);
            if (arr == null && symObj.ContainsKey("day")) arr = J.L(symObj["day"]);
            if (arr == null && s.period == "week" && symObj.ContainsKey("qfqweek")) arr = J.L(symObj["qfqweek"]);
            if (arr == null && s.period == "month" && symObj.ContainsKey("qfqmonth")) arr = J.L(symObj["qfqmonth"]);
            if (arr == null || arr.Count == 0) { s.ok = false; s.error = "腾讯K线为空"; return s; }
            List<Bar> bars = new List<Bar>();
            HashSet<string> seen = new HashSet<string>();
            foreach (object o in arr)
            {
                IList row = o as IList;
                if (row == null || row.Count < 6) continue;
                Bar b = new Bar();
                b.date = Convert.ToString(row[0], CultureInfo.InvariantCulture);
                b.open = ParseD(row[1], double.NaN);
                b.close = ParseD(row[2], double.NaN);
                b.high = ParseD(row[3], double.NaN);
                b.low = ParseD(row[4], double.NaN);
                b.volume = ParseD(row[5], 0);
                b.amount = row.Count > 6 ? ParseD(row[6], 0) : 0;
                if (double.IsNaN(b.open) || double.IsNaN(b.close) || double.IsNaN(b.high) || double.IsNaN(b.low)) continue;
                if (seen.Contains(b.date)) continue;
                seen.Add(b.date);
                bars.Add(b);
            }
            bars.Sort(delegate(Bar a, Bar b) { return string.CompareOrdinal(a.date, b.date); });
            for (int i = 0; i < bars.Count; i++)
            {
                if (i == 0) bars[i].pct = double.NaN;
                else if (bars[i - 1].close > 0) bars[i].pct = (bars[i].close / bars[i - 1].close - 1) * 100.0;
                if (bars[i].amount <= 0 && bars[i].volume > 0) bars[i].amount = bars[i].volume * bars[i].close * 100.0;
            }
            s.bars = bars; s.ok = bars.Count > 0; s.source = "腾讯K线"; s.adjust = adj == "hfq" ? "后复权" : (adj == "qfq" ? "前复权" : "不复权"); s.fetchedAt = UnixNow(); s.fetchedAtText = QpClock.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture); s.schemaVersion = SchemaVersion; s.error = "";
            return s;
        }

        // 分钟K线/分时：腾讯 mkline 支持 m1/m5/m15/m30/m60，单次最多 320 根
        static KlineSeries FetchTencentMinute(KlineSeries s, int count)
        {
            string apiPeriod = s.period == "min" ? "m1" : s.period;
            string sym = s.market + s.code;
            string url = "https://ifzq.gtimg.cn/appstock/app/kline/mkline?param=" + sym + "," + apiPeriod + ",," + count;
            string txt = Api.GetText(url, Encoding.UTF8, "https://gu.qq.com/");
            Dictionary<string, object> root = Api.ParseJson(txt);
            Dictionary<string, object> data = J.D(root == null ? null : root["data"]);
            Dictionary<string, object> symObj = J.D(data == null ? null : data[sym]);
            if (symObj == null) { s.ok = false; s.error = "腾讯分钟K线无数据"; return s; }
            IList arr = symObj.ContainsKey(apiPeriod) ? J.L(symObj[apiPeriod]) : null;
            if (arr == null || arr.Count == 0) { s.ok = false; s.error = "腾讯分钟K线为空"; return s; }
            List<Bar> bars = new List<Bar>();
            HashSet<string> seen = new HashSet<string>();
            foreach (object o in arr)
            {
                IList row = o as IList;
                if (row == null || row.Count < 6) continue;
                string rawDate = Convert.ToString(row[0], CultureInfo.InvariantCulture);
                if (rawDate.Length < 12) continue;
                Bar b = new Bar();
                b.date = rawDate.Substring(0, 4) + "-" + rawDate.Substring(4, 2) + "-" + rawDate.Substring(6, 2) + " " + rawDate.Substring(8, 2) + ":" + rawDate.Substring(10, 2);
                b.open = ParseD(row[1], double.NaN);
                b.close = ParseD(row[2], double.NaN);
                b.high = ParseD(row[3], double.NaN);
                b.low = ParseD(row[4], double.NaN);
                b.volume = ParseD(row[5], 0);
                b.amount = row.Count > 7 ? ParseD(row[7], 0) : 0;
                if (double.IsNaN(b.open) || double.IsNaN(b.close) || double.IsNaN(b.high) || double.IsNaN(b.low)) continue;
                if (seen.Contains(b.date)) continue;
                seen.Add(b.date);
                bars.Add(b);
            }
            bars.Sort(delegate(Bar a, Bar b) { return string.CompareOrdinal(a.date, b.date); });
            // 分时图只保留最新交易日、且只取 09:30-15:00 标准交易时段
            if (s.period == "min" && bars.Count > 0)
            {
                string lastDay = bars[bars.Count - 1].date.Substring(0, 10);
                List<Bar> day = new List<Bar>();
                foreach (Bar b in bars)
                {
                    if (!b.date.StartsWith(lastDay, StringComparison.Ordinal)) continue;
                    string hm = b.date.Length >= 16 ? b.date.Substring(11, 5) : "";
                    if (string.CompareOrdinal(hm, "09:30") < 0 || string.CompareOrdinal(hm, "15:00") > 0) continue;
                    if (string.CompareOrdinal(hm, "11:30") > 0 && string.CompareOrdinal(hm, "13:00") < 0) continue;
                    day.Add(b);
                }
                bars = day;
            }
            for (int i = 0; i < bars.Count; i++)
            {
                if (i == 0) bars[i].pct = double.NaN;
                else if (bars[i - 1].close > 0) bars[i].pct = (bars[i].close / bars[i - 1].close - 1) * 100.0;
            }
            s.bars = bars; s.ok = bars.Count > 0; s.source = "腾讯分钟K线"; s.adjust = "不复权"; s.fetchedAt = UnixNow(); s.fetchedAtText = QpClock.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture); s.schemaVersion = SchemaVersion; s.error = bars.Count > 0 ? "" : "腾讯分钟K线无有效数据";
            return s;
        }

        static KlineSeries FetchSina(KlineSeries s, int count)
        {
            KlineSeries r = new KlineSeries();
            r.market = s.market; r.code = s.code; r.period = s.period;
            r.schemaVersion = SchemaVersion;
            string sym = s.market + s.code;
            string scale = s.period == "m5" ? "5" : (s.period == "m15" ? "15" : (s.period == "m30" ? "30" : (s.period == "m60" ? "60" : "240")));
            if (s.period == "min" || s.period == "m1") { r.ok = false; r.error = "新浪不支持1分钟K线"; return r; }
            string url = "https://money.finance.sina.com.cn/quotes_service/api/json_v2.php/CN_MarketData.getKLineData?symbol=" + sym + "&scale=" + scale + "&ma=no&datalen=" + count;
            string txt = Api.GetText(url, Encoding.UTF8, "https://finance.sina.com.cn/");
            object parsed = Api.DeserializeAny(txt);
            IList arr = parsed as IList;
            if (arr == null || arr.Count == 0) { r.ok = false; r.error = "新浪K线为空"; return r; }
            List<Bar> bars = new List<Bar>();
            HashSet<string> seen = new HashSet<string>();
            foreach (object o in arr)
            {
                Dictionary<string, object> d = o as Dictionary<string, object>;
                if (d == null) continue;
                Bar b = new Bar();
                b.date = J.FS(d, "day");
                if (IsIntradayPeriod(s.period) && b.date.Length >= 16) b.date = b.date.Substring(0, 16);
                else if (b.date.Length > 10) b.date = b.date.Substring(0, 10);
                b.open = J.F(d, "open"); b.high = J.F(d, "high"); b.low = J.F(d, "low"); b.close = J.F(d, "close");
                b.volume = J.F(d, "volume"); b.amount = 0;
                if (string.IsNullOrEmpty(b.date) || double.IsNaN(b.close)) continue;
                if (seen.Contains(b.date)) continue;
                seen.Add(b.date);
                bars.Add(b);
            }
            bars.Sort(delegate(Bar a, Bar b) { return string.CompareOrdinal(a.date, b.date); });
            for (int i = 0; i < bars.Count; i++)
            {
                if (i == 0) bars[i].pct = double.NaN;
                else if (bars[i - 1].close > 0) bars[i].pct = (bars[i].close / bars[i - 1].close - 1) * 100.0;
            }
            r.bars = bars; r.ok = bars.Count > 0; r.source = "新浪K线"; r.adjust = "不复权"; r.fetchedAt = UnixNow(); r.fetchedAtText = QpClock.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture); r.error = "";
            return r;
        }

        static KlineSeries FetchSinaUs(KlineSeries s, int count)
        {
            KlineSeries r = new KlineSeries();
            r.market = "us"; r.code = s.code; r.period = s.period;
            if (IsIntradayPeriod(s.period)) { r.schemaVersion = SchemaVersion; r.ok = false; r.error = "美股暂无分钟K线，请切换日K/周K/月K"; return r; }
            string c = (s.code ?? "").ToUpperInvariant();
            string sym = c == "NDX" ? ".NDX" : (c == "SPX" ? ".INX" : (c == "DJI" ? ".DJI" : (c == "IXIC" ? ".IXIC" : c)));
            string varName = "_" + c.Replace(".", "");
            string url = "https://stock.finance.sina.com.cn/usstock/api/jsonp_v2.php/var%20" + varName + "/US_MinKService.getDailyK?symbol=" + Uri.EscapeDataString(sym) + "&___qn=3";
            string txt = Api.GetText(url, Encoding.UTF8, "https://finance.sina.com.cn/");
            int l = txt.IndexOf('['); int h = txt.LastIndexOf(']');
            if (l < 0 || h <= l) { r.ok = false; r.error = "新浪美股K线为空"; return r; }
            object parsed = Api.DeserializeAny(txt.Substring(l, h - l + 1));
            IList arr = parsed as IList;
            if (arr == null || arr.Count == 0) { r.ok = false; r.error = "新浪美股K线为空"; return r; }
            List<Bar> daily = new List<Bar>();
            foreach (object o in arr)
            {
                Dictionary<string, object> d = o as Dictionary<string, object>;
                if (d == null) continue;
                Bar b = new Bar();
                b.date = J.FS(d, "d");
                b.open = J.F(d, "o"); b.high = J.F(d, "h"); b.low = J.F(d, "l"); b.close = J.F(d, "c");
                b.volume = J.F(d, "v"); b.amount = double.NaN;
                if (b.date.Length < 10 || double.IsNaN(b.close) || double.IsNaN(b.open)) continue;
                b.date = b.date.Substring(0, 10);
                daily.Add(b);
            }
            if (daily.Count == 0) { r.ok = false; r.error = "新浪美股K线为空"; return r; }
            daily.Sort(delegate(Bar a, Bar b) { return string.CompareOrdinal(a.date, b.date); });
            List<Bar> bars = new List<Bar>();
            if (s.period == "day")
            {
                int from = Math.Max(0, daily.Count - count);
                for (int i = from; i < daily.Count; i++) bars.Add(daily[i]);
            }
            else
            {
                Dictionary<string, Bar> groups = new Dictionary<string, Bar>();
                List<string> order = new List<string>();
                foreach (Bar b in daily)
                {
                    DateTime dt;
                    if (!DateTime.TryParseExact(b.date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) continue;
                    string key = s.period == "month" ? dt.ToString("yyyy-MM") : (dt.Year.ToString("0000") + "-W" + System.Globalization.CultureInfo.InvariantCulture.Calendar.GetWeekOfYear(dt, System.Globalization.CalendarWeekRule.FirstFourDayWeek, DayOfWeek.Monday).ToString("00"));
                    Bar g;
                    if (!groups.TryGetValue(key, out g))
                    {
                        g = new Bar();
                        g.date = b.date; g.open = b.open; g.high = b.high; g.low = b.low; g.close = b.close; g.volume = b.volume;
                        groups[key] = g; order.Add(key);
                    }
                    else
                    {
                        g.date = b.date;
                        g.high = Math.Max(g.high, b.high);
                        g.low = Math.Min(g.low, b.low);
                        g.close = b.close;
                        g.volume += b.volume;
                    }
                }
                int from = Math.Max(0, order.Count - count);
                for (int i = from; i < order.Count; i++) bars.Add(groups[order[i]]);
            }
            for (int i = 0; i < bars.Count; i++)
            {
                if (i == 0) bars[i].pct = double.NaN;
                else if (bars[i - 1].close > 0) bars[i].pct = (bars[i].close / bars[i - 1].close - 1) * 100.0;
            }
            r.bars = bars; r.ok = bars.Count > 0; r.source = "新浪美股K线"; r.adjust = "不复权"; r.fetchedAt = UnixNow(); r.fetchedAtText = QpClock.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture); r.schemaVersion = SchemaVersion; r.error = "";
            return r;
        }

        static double ParseD(object o, double fallback)
        {
            double v;
            string t = Convert.ToString(o, CultureInfo.InvariantCulture);
            if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            return fallback;
        }

        static long UnixNow()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }

        public static string CachePath(string market, string code, string period)
        {
            return Path.Combine(Dir, (market + "_" + code + "_" + period + ".json").ToLowerInvariant());
        }

        static KlineSeries LoadCache(string market, string code, string period)
        {
            try
            {
                string p = CachePath(market, code, period);
                if (!File.Exists(p)) return null;
                KlineSeries s = Api.Deserialize<KlineSeries>(File.ReadAllText(p, Encoding.UTF8));
                if (s == null || !s.ok || s.bars == null || s.bars.Count == 0) return null;
                if (s.schemaVersion != SchemaVersion) return null;
                if (!string.Equals(s.period, period, StringComparison.OrdinalIgnoreCase)) return null;
                ValidateSeries(s);
                if (!s.ok) return null;
                return s;
            }
            catch { return null; }
        }

        static void SaveCache(KlineSeries s)
        {
            try
            {
                if (s == null || !s.ok || s.bars == null || s.bars.Count == 0) return;
                Directory.CreateDirectory(Dir);
                File.WriteAllText(CachePath(s.market, s.code, s.period), Api.Serialize(s), new UTF8Encoding(false));
            }
            catch { }
        }

        public static KlineSeries ValidateSeries(KlineSeries s)
        {
            if (s == null)
            {
                KlineSeries e = new KlineSeries();
                e.ok = false; e.error = "K线数据为空"; e.validated = true; e.qualityLevel = "FAIL"; e.qualityNote = "数据校验失败：无数据";
                return e;
            }
            s.schemaVersion = SchemaVersion;
            if (s.bars == null) s.bars = new List<Bar>();
            if (!s.ok || s.bars.Count == 0)
            {
                s.ok = false;
                s.validated = true; s.qualityLevel = "FAIL";
                s.qualityNote = "数据校验失败：无有效K线";
                if (string.IsNullOrEmpty(s.error)) s.error = "无K线数据";
                return s;
            }
            int ohlcBad = 0, priceBad = 0, unsorted = 0, dup = 0, future = 0;
            string badSample = "";
            DateTime today = QpClock.Today;
            for (int i = 0; i < s.bars.Count; i++)
            {
                Bar b = s.bars[i];
                if (b == null || string.IsNullOrEmpty(b.date)) { ohlcBad++; continue; }
                if (i > 0 && s.bars[i - 1] != null && !string.IsNullOrEmpty(s.bars[i - 1].date))
                {
                    int cmp = string.CompareOrdinal(b.date, s.bars[i - 1].date);
                    if (cmp < 0) unsorted++;
                    else if (cmp == 0) dup++;
                }
                double[] vals = new double[] { b.open, b.high, b.low, b.close };
                bool nonPos = false;
                foreach (double v in vals) if (double.IsNaN(v) || double.IsInfinity(v) || v <= 0) nonPos = true;
                if (nonPos) { priceBad++; if (badSample.Length == 0) badSample = b.date; continue; }
                double hi = Math.Max(b.open, b.close);
                double lo = Math.Min(b.open, b.close);
                if (b.high < b.low - 1e-6 || b.high < hi - 1e-6 || b.low > lo + 1e-6)
                {
                    ohlcBad++;
                    if (badSample.Length == 0) badSample = b.date;
                }
                DateTime dt;
                if (b.date.Length >= 10 && DateTime.TryParseExact(b.date.Substring(0, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                {
                    if (dt.Date > today.AddDays(1)) future++;
                }
            }
            bool fail = ohlcBad > 0 || priceBad > 0 || unsorted > 0 || dup > 0 || future > 0;
            s.validated = true;
            if (fail)
            {
                string why = "数据校验失败：";
                if (ohlcBad > 0) why += "OHLC异常" + ohlcBad + "根；";
                if (priceBad > 0) why += "价格非法" + priceBad + "根；";
                if (unsorted > 0) why += "日期乱序" + unsorted + "处；";
                if (dup > 0) why += "日期重复" + dup + "处；";
                if (future > 0) why += "未来日期" + future + "处；";
                if (badSample.Length > 0) why += "样本 " + badSample + "；";
                s.ok = false;
                s.error = why.TrimEnd('；');
                s.qualityLevel = "FAIL";
                s.qualityNote = s.error;
                return s;
            }
            bool hadWarn = s.qualityLevel == "WARN";
            string keepNote = s.qualityNote ?? "";
            s.qualityLevel = hadWarn ? "WARN" : "PASS";
            s.qualityNote = hadWarn && keepNote.Length > 0 ? keepNote : ("已校验 " + s.bars.Count + " 根 · " + s.source);
            if (string.IsNullOrEmpty(s.fetchedAtText)) s.fetchedAtText = s.fetchedAt > 0 ? QpClock.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) : "";
            return s;
        }
    }

    // ======================= quote extension: valuation / turnover =======================

    class StockProfile
    {
        public bool ok;
        public double pe = double.NaN, pb = double.NaN, turnover = double.NaN, volRatio = double.NaN;
        public double totalMv = double.NaN, floatMv = double.NaN; // 亿元
        public double high52 = double.NaN, low52 = double.NaN, limitUp = double.NaN, limitDown = double.NaN, amplitude = double.NaN;
        public string source = "";
    }

    static class StockProfileService
    {
        class Entry { public StockProfile p; public DateTime at; }
        static readonly Dictionary<string, Entry> cache = new Dictionary<string, Entry>();
        static readonly object sync = new object();

        static double D(string[] f, int i)
        {
            double v;
            if (f == null || i < 0 || i >= f.Length) return double.NaN;
            if (double.TryParse((f[i] ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            return double.NaN;
        }

        public static StockProfile Fetch(string market, string code, string kind)
        {
            string key = market + code;
            lock (sync)
            {
                Entry e;
                if (cache.TryGetValue(key, out e) && (QpClock.Now - e.at).TotalSeconds < 90) return e.p;
            }
            StockProfile p = new StockProfile();
            p.source = "腾讯行情";
            if (market == "jj") { p.ok = false; return p; }
            try
            {
                string url = "https://qt.gtimg.cn/q=" + MarketQuoteService.TencentSymbol(market, code);
                string txt = Api.GetText(url, Encoding.GetEncoding("gbk"), "https://gu.qq.com/");
                int a = txt.IndexOf("=\"");
                if (a >= 0)
                {
                    int b = txt.IndexOf('"', a + 2);
                    if (b > a)
                    {
                        string[] f = txt.Substring(a + 2, b - a - 2).Split('~');
                        if (f.Length > 50)
                        {
                            if (market == "us")
                            {
                                p.turnover = D(f, 38); p.pe = D(f, 39); p.amplitude = D(f, 43);
                                p.floatMv = D(f, 44); p.totalMv = D(f, 45);
                                p.high52 = D(f, 48); p.low52 = D(f, 49);
                                p.source = "腾讯美股";
                                p.ok = true;
                            }
                            else
                            {
                                p.turnover = D(f, 38); p.pe = D(f, 39); p.amplitude = D(f, 43);
                                p.floatMv = D(f, 44); p.totalMv = D(f, 45); p.pb = D(f, 46);
                                p.limitUp = D(f, 47); p.limitDown = D(f, 48); p.volRatio = D(f, 49);
                                if (f.Length > 66) { p.high52 = D(f, 65); p.low52 = D(f, 66); }
                                if (double.IsNaN(p.high52) && f.Length > 84) p.high52 = D(f, 84);
                                p.ok = true;
                            }
                        }
                    }
                }
            }
            catch { p.ok = false; }
            lock (sync) { cache[key] = new Entry { p = p, at = QpClock.Now }; }
            return p;
        }
    }

    // ======================= macro strip =======================

    class MacroQuote
    {
        public string name = "";
        public double price = double.NaN, pct = double.NaN;
        public string text = "";
    }

    static class MacroService
    {
        static List<MacroQuote> cached = new List<MacroQuote>();
        static DateTime cachedAt = DateTime.MinValue;
        static readonly object sync = new object();

        public static List<MacroQuote> Fetch()
        {
            lock (sync)
            {
                if ((QpClock.Now - cachedAt).TotalSeconds < 90 && cached.Count > 0) return new List<MacroQuote>(cached);
            }
            List<MacroQuote> list = new List<MacroQuote>();
            try
            {
                string url = "https://qt.gtimg.cn/q=usNDX,usINX,us.DJI,hf_GC,hf_CAD";
                string txt = Api.GetText(url, Encoding.GetEncoding("gbk"), "https://gu.qq.com/");
                foreach (string raw in txt.Split(';'))
                {
                    string line = raw.Trim();
                    if (line.Length == 0) continue;
                    int eq = line.IndexOf('='); if (eq < 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    if (key.StartsWith("v_")) key = key.Substring(2);
                    int a = line.IndexOf('"'); int b = line.LastIndexOf('"');
                    if (a < 0 || b <= a) continue;
                    string body = line.Substring(a + 1, b - a - 1);
                    string[] f = body.Split('~');
                    MacroQuote m = new MacroQuote();
                    if (key.StartsWith("us"))
                    {
                        if (f.Length < 33) continue;
                        m.name = key == "usNDX" ? "纳指100" : ((key == "usINX" || key == "usSPX") ? "标普500" : (key == "us.DJI" ? "道琼斯" : key));
                        m.price = D(f, 3); m.pct = D(f, 32);
                        m.text = m.price.ToString("N0", CultureInfo.InvariantCulture);
                    }
                    else if (key.StartsWith("hf_"))
                    {
                        string[] p = body.Split(',');
                        if (p.Length < 2) continue;
                        m.name = key == "hf_GC" ? "COMEX黄金" : (key == "hf_CAD" ? "COMEX铜" : (key == "hf_CL" ? "NYMEX原油" : key));
                        m.price = D(p, 0); m.pct = D(p, 1);
                        m.text = m.price.ToString("N2", CultureInfo.InvariantCulture);
                    }
                    if (string.IsNullOrEmpty(m.name) || double.IsNaN(m.price)) continue;
                    list.Add(m);
                }
            }
            catch { }
            if (list.Count > 0)
            {
                lock (sync) { cached = new List<MacroQuote>(list); cachedAt = QpClock.Now; }
            }
            return list;
        }

        static double D(string[] f, int i)
        {
            double v;
            if (f == null || i < 0 || i >= f.Length) return double.NaN;
            if (double.TryParse((f[i] ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            return double.NaN;
        }
    }

    // ======================= US market snapshot =======================

    class UsQuote
    {
        public string code = "", symbol = "", name = "", kind = "stock";
        public double price = double.NaN, pct = double.NaN, change = double.NaN;
        public string timeText = "";
        public bool ok;
    }

    static class UsMarketService
    {
        static List<UsQuote> cached = new List<UsQuote>();
        static DateTime cachedAt = DateTime.MinValue;
        static readonly object sync = new object();
        public static readonly string[] Codes = { "NDX", "SPX", "DJI", "NVDA", "AAPL", "TSLA", "MSFT" };

        public static string NameOf(string code)
        {
            switch ((code ?? "").ToUpperInvariant())
            {
                case "NDX": return "纳斯达克100";
                case "SPX": return "标普500";
                case "DJI": return "道琼斯";
                case "NVDA": return "英伟达";
                case "AAPL": return "苹果";
                case "TSLA": return "特斯拉";
                case "MSFT": return "微软";
                case "IXIC": return "纳斯达克";
                default: return code;
            }
        }

        public static string KindOf(string code)
        {
            string c = (code ?? "").ToUpperInvariant();
            return (c == "NDX" || c == "SPX" || c == "DJI" || c == "IXIC") ? "index" : "stock";
        }

        public static string LabelOf(string code)
        {
            return KindOf(code) == "index" ? "美股指数" : "美股";
        }

        public static List<UsQuote> Fetch(bool force)
        {
            lock (sync)
            {
                if (!force && cached.Count > 0 && (QpClock.Now - cachedAt).TotalSeconds < 60) return new List<UsQuote>(cached);
            }
            List<UsQuote> list = new List<UsQuote>();
            try
            {
                string url = "https://qt.gtimg.cn/q=usNDX,usINX,us.DJI,usNVDA,usAAPL,usTSLA,usMSFT";
                string txt = Api.GetText(url, Encoding.GetEncoding("gbk"), "https://gu.qq.com/");
                Dictionary<string, UsQuote> map = new Dictionary<string, UsQuote>();
                foreach (string raw in txt.Split(';'))
                {
                    string line = raw.Trim();
                    if (line.Length == 0) continue;
                    int eq = line.IndexOf('='); if (eq < 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    if (key.StartsWith("v_")) key = key.Substring(2);
                    int a = line.IndexOf('"'); int b = line.LastIndexOf('"');
                    if (a < 0 || b <= a) continue;
                    string[] f = line.Substring(a + 1, b - a - 1).Split('~');
                    if (f.Length < 33) continue;
                    string code = key == "usINX" ? "SPX" : (key == "us.DJI" ? "DJI" : (key.StartsWith("us") ? key.Substring(2).ToUpperInvariant() : key.ToUpperInvariant()));
                    UsQuote u = new UsQuote();
                    u.code = code; u.symbol = key; u.name = NameOf(code); u.kind = KindOf(code);
                    u.price = D(f, 3); u.pct = D(f, 32); u.change = D(f, 31);
                    u.timeText = f.Length > 30 ? f[30].Trim() : "";
                    u.ok = !double.IsNaN(u.price) && u.price > 0;
                    if (u.name == code && f.Length > 1 && f[1].Trim().Length > 0) u.name = f[1].Trim();
                    map[code] = u;
                }
                foreach (string c in Codes)
                {
                    UsQuote u;
                    if (map.TryGetValue(c, out u)) list.Add(u);
                }
            }
            catch { }
            if (list.Count > 0)
            {
                lock (sync) { cached = new List<UsQuote>(list); cachedAt = QpClock.Now; }
            }
            return list;
        }

        static double D(string[] f, int i)
        {
            double v;
            if (f == null || i < 0 || i >= f.Length) return double.NaN;
            if (double.TryParse((f[i] ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            return double.NaN;
        }
    }

    // ======================= indicators & quant engine =======================

    class SignalPoint
    {
        public int index;
        public string kind; // B / S
        public string reason = "";
    }

    class TechSnapshot
    {
        public bool ok;
        public int bars;
        public string error = "";
        public double close = double.NaN, ma5 = double.NaN, ma10 = double.NaN, ma20 = double.NaN, ma60 = double.NaN;
        public double rsi14 = double.NaN, macdDif = double.NaN, macdDea = double.NaN, macdHist = double.NaN;
        public double kdjK = double.NaN, kdjD = double.NaN, kdjJ = double.NaN;
        public double bollUp = double.NaN, bollMid = double.NaN, bollLow = double.NaN;
        public double atr14 = double.NaN, atrPct = double.NaN, volRatio = double.NaN, obvTrend = double.NaN;
        public double high20 = double.NaN, low20 = double.NaN, drawFromHigh20 = double.NaN;
        public double rs20 = double.NaN; // 相对沪深300的20日超额(%)
        public int score = 50;
        public string rating = "—";
        public string action = "观察";
        public string summary = "";
        public List<string> signals = new List<string>();
    }

    class RiskSummary
    {
        public bool ok;
        public string error = "";
        public int days;
        public double annVol = double.NaN, maxDrawdown = double.NaN, annReturn = double.NaN, sharpe = double.NaN;
        public double concentration = double.NaN, top5 = double.NaN, overlapExposure = double.NaN;
        public List<double> equity = new List<double>();
    }

    class BacktestFeeModel
    {
        public string mode = "simple"; // simple=双边固定费率；fund=场外基金申购费+按持有天分档赎回费
        public double feeRate = 0.0025, buyFeeRate = 0.0015;
        public double redeemLt7 = 0.015, redeemLt30 = 0.01, redeemLt180 = 0.005, redeemGe180 = 0;
    }

    class BacktestResult
    {
        public bool ok;
        public string error = "";
        public string strategy = "";
        public string name = "";
        public int days, trades, closedTrades;
        public double totalReturn = double.NaN, annReturn = double.NaN, maxDrawdown = double.NaN, sharpe = double.NaN, winRate = double.NaN;
        public double benchReturn = double.NaN, benchMaxDrawdown = double.NaN;
        // v3.6 防过拟合：固定参数、前后分段样本外检验（不做参数寻优）
        public bool hasOos;
        public int splitDay;
        public double isReturn = double.NaN, oosReturn = double.NaN, isBenchReturn = double.NaN, oosBenchReturn = double.NaN, isMaxDrawdown = double.NaN, oosMaxDrawdown = double.NaN;
        public List<double> equity = new List<double>();
        public List<double> bench = new List<double>();
        // 费用模型与累计费用（占初始本金 1.0 的百分比）
        public string feeMode = "simple";
        public double feeRate = 0.0025, buyFeeRate = 0.0015, redeemLt7 = 0.015, redeemLt30 = 0.01, redeemLt180 = 0.005, redeemGe180 = 0;
        public double totalFeePct, buyFeePct, sellFeePct;
        // v4.4 策略体检扩展：风险调整指标、盈亏比、最长回本、滚动 1 年超额胜率
        public double sortino = double.NaN, calmar = double.NaN, profitLossRatio = double.NaN;
        public int longestDrawdownDays = 0;
        public int rolling1yWindows = 0;
        public double rolling1yExcessWinRate = double.NaN;
        public string tuningNote = "";
    }

    // v4.4 参数邻域回测口径（默认值与 v3.6 固定参数一致；仅用于过拟合与参数高原体检）
    class BacktestTuning
    {
        public int maShortDays = 10;
        public int maLongDays = 20;
        public int breakoutDays = 20;
        public double thresholdScale = 1.0; // 1.0 = 默认：突破前高 0.10% 缓冲、回踩 MA 1.005 容忍度
        public BacktestTuning() { }
        public BacktestTuning Clone()
        {
            BacktestTuning t = new BacktestTuning();
            t.maShortDays = maShortDays; t.maLongDays = maLongDays; t.breakoutDays = breakoutDays; t.thresholdScale = thresholdScale;
            return t;
        }
    }

    class ScanSignal
    {
        public string market = "", code = "", name = "", typeLabel = "";
        public int score = 50;
        public string rating = "—";
        public string action = "观察";
        public double price = double.NaN;
        public string reason = "";
        public bool ok;
    }

    static class Quant
    {
        public static double Last(double[] a)
        {
            if (a == null) return double.NaN;
            for (int i = a.Length - 1; i >= 0; i--) if (!double.IsNaN(a[i])) return a[i];
            return double.NaN;
        }

        public static double[] SMA(double[] src, int n)
        {
            double[] r = new double[src.Length];
            for (int i = 0; i < r.Length; i++) r[i] = double.NaN;
            if (n <= 0) return r;
            double sum = 0;
            for (int i = 0; i < src.Length; i++)
            {
                sum += src[i];
                if (i >= n) sum -= src[i - n];
                if (i >= n - 1) r[i] = sum / n;
            }
            return r;
        }

        public static double[] EMA(double[] src, int n)
        {
            double[] r = new double[src.Length];
            for (int i = 0; i < r.Length; i++) r[i] = double.NaN;
            if (src.Length == 0) return r;
            double k = 2.0 / (n + 1.0);
            r[0] = src[0];
            for (int i = 1; i < src.Length; i++) r[i] = src[i] * k + r[i - 1] * (1 - k);
            return r;
        }

        public static double[] Closes(List<Bar> bars)
        {
            double[] c = new double[bars == null ? 0 : bars.Count];
            for (int i = 0; i < c.Length; i++) c[i] = bars[i].close;
            return c;
        }

        public static void MACD(List<Bar> bars, out double[] dif, out double[] dea, out double[] hist)
        {
            double[] c = Closes(bars);
            double[] e12 = EMA(c, 12), e26 = EMA(c, 26);
            dif = new double[c.Length];
            for (int i = 0; i < c.Length; i++) dif[i] = e12[i] - e26[i];
            dea = EMA(dif, 9);
            hist = new double[c.Length];
            for (int i = 0; i < c.Length; i++) hist[i] = (dif[i] - dea[i]) * 2.0;
        }

        public static double[] RSI(List<Bar> bars, int n)
        {
            int len = bars == null ? 0 : bars.Count;
            double[] r = new double[len];
            for (int i = 0; i < len; i++) r[i] = double.NaN;
            if (len <= n) return r;
            double gain = 0, loss = 0;
            for (int i = 1; i <= n; i++)
            {
                double ch = bars[i].close - bars[i - 1].close;
                if (ch > 0) gain += ch; else loss -= ch;
            }
            double ag = gain / n, al = loss / n;
            r[n] = al <= 1e-12 ? 100 : 100 - 100 / (1 + ag / al);
            for (int i = n + 1; i < len; i++)
            {
                double ch = bars[i].close - bars[i - 1].close;
                double g = ch > 0 ? ch : 0, l = ch < 0 ? -ch : 0;
                ag = (ag * (n - 1) + g) / n;
                al = (al * (n - 1) + l) / n;
                r[i] = al <= 1e-12 ? 100 : 100 - 100 / (1 + ag / al);
            }
            return r;
        }

        public static void KDJ(List<Bar> bars, out double[] k, out double[] d, out double[] j)
        {
            int len = bars == null ? 0 : bars.Count;
            k = new double[len]; d = new double[len]; j = new double[len];
            double kv = 50, dv = 50;
            for (int i = 0; i < len; i++)
            {
                int s = Math.Max(0, i - 8);
                double hh = double.MinValue, ll = double.MaxValue;
                for (int x = s; x <= i; x++) { if (bars[x].high > hh) hh = bars[x].high; if (bars[x].low < ll) ll = bars[x].low; }
                double rsv = hh - ll > 1e-12 ? (bars[i].close - ll) / (hh - ll) * 100.0 : 50;
                if (i == 0) { kv = 50; dv = 50; }
                kv = kv * 2 / 3 + rsv / 3;
                dv = dv * 2 / 3 + kv / 3;
                k[i] = kv; d[i] = dv; j[i] = 3 * kv - 2 * dv;
            }
        }

        public static void BOLL(List<Bar> bars, out double[] up, out double[] mid, out double[] low)
        {
            int len = bars == null ? 0 : bars.Count;
            up = new double[len]; mid = new double[len]; low = new double[len];
            for (int i = 0; i < len; i++)
            {
                up[i] = mid[i] = low[i] = double.NaN;
                if (i < 19) continue;
                double sum = 0;
                for (int x = i - 19; x <= i; x++) sum += bars[x].close;
                double m = sum / 20.0, var = 0;
                for (int x = i - 19; x <= i; x++) { double df = bars[x].close - m; var += df * df; }
                double sd = Math.Sqrt(var / 20.0);
                mid[i] = m; up[i] = m + 2 * sd; low[i] = m - 2 * sd;
            }
        }

        public static double[] ATR(List<Bar> bars, int n)
        {
            int len = bars == null ? 0 : bars.Count;
            double[] r = new double[len];
            for (int i = 0; i < len; i++) r[i] = double.NaN;
            double sum = 0;
            for (int i = 0; i < len; i++)
            {
                double tr;
                if (i == 0) tr = bars[i].high - bars[i].low;
                else tr = Math.Max(bars[i].high - bars[i].low, Math.Max(Math.Abs(bars[i].high - bars[i - 1].close), Math.Abs(bars[i].low - bars[i - 1].close)));
                sum += tr;
                if (i >= n) sum -= (i - n == 0 ? bars[0].high - bars[0].low : Math.Max(bars[i - n].high - bars[i - n].low, Math.Max(Math.Abs(bars[i - n].high - bars[i - n - 1].close), Math.Abs(bars[i - n].low - bars[i - n - 1].close))));
                if (i >= n - 1) r[i] = sum / n;
            }
            return r;
        }

        public static double[] OBV(List<Bar> bars)
        {
            int len = bars == null ? 0 : bars.Count;
            double[] r = new double[len];
            double acc = 0;
            for (int i = 0; i < len; i++)
            {
                if (i > 0)
                {
                    if (bars[i].close > bars[i - 1].close) acc += bars[i].volume;
                    else if (bars[i].close < bars[i - 1].close) acc -= bars[i].volume;
                }
                r[i] = acc;
            }
            return r;
        }

        public static TechSnapshot Analyze(List<Bar> bars, List<Bar> bench)
        {
            TechSnapshot t = new TechSnapshot();
            if (bars == null || bars.Count < 20) { t.ok = false; t.error = "K线不足20根，无法计算指标"; return t; }
            t.ok = true; t.bars = bars.Count;
            int n = bars.Count;
            double[] c = Closes(bars);
            double[] ma5 = SMA(c, 5), ma10 = SMA(c, 10), ma20 = SMA(c, 20), ma60 = SMA(c, 60);
            t.close = c[n - 1]; t.ma5 = ma5[n - 1]; t.ma10 = ma10[n - 1]; t.ma20 = ma20[n - 1]; t.ma60 = ma60[n - 1];
            double[] dif, dea, hist; MACD(bars, out dif, out dea, out hist);
            t.macdDif = dif[n - 1]; t.macdDea = dea[n - 1]; t.macdHist = hist[n - 1];
            double[] rsi = RSI(bars, 14); t.rsi14 = rsi[n - 1];
            double[] k, d, j; KDJ(bars, out k, out d, out j);
            t.kdjK = k[n - 1]; t.kdjD = d[n - 1]; t.kdjJ = j[n - 1];
            double[] bu, bm, bl; BOLL(bars, out bu, out bm, out bl);
            t.bollUp = bu[n - 1]; t.bollMid = bm[n - 1]; t.bollLow = bl[n - 1];
            double[] atr = ATR(bars, 14); t.atr14 = atr[n - 1]; t.atrPct = c[n - 1] > 0 ? t.atr14 / c[n - 1] * 100 : double.NaN;
            double vsum = 0; int vcnt = 0;
            for (int i = Math.Max(0, n - 6); i < n - 1; i++) { if (bars[i].volume > 0) { vsum += bars[i].volume; vcnt++; } }
            t.volRatio = (vcnt > 0 && bars[n - 1].volume > 0) ? bars[n - 1].volume / (vsum / vcnt) : double.NaN;
            double[] obv = OBV(bars);
            t.obvTrend = n >= 6 ? obv[n - 1] - obv[n - 6] : 0;
            double hh = double.MinValue, ll = double.MaxValue;
            for (int i = Math.Max(0, n - 20); i < n; i++) { if (bars[i].high > hh) hh = bars[i].high; if (bars[i].low < ll) ll = bars[i].low; }
            t.high20 = hh; t.low20 = ll;
            t.drawFromHigh20 = hh > 0 ? (c[n - 1] / hh - 1) * 100 : double.NaN;
            if (bench != null && bench.Count >= 21 && n >= 21)
            {
                double bNow = bench[bench.Count - 1].close, bPrev = bench[bench.Count - 21].close;
                if (bPrev > 0 && c[n - 21] > 0)
                    t.rs20 = (c[n - 1] / c[n - 21] - 1) * 100 - (bNow / bPrev - 1) * 100;
            }
            int sc = 50;
            if (c[n - 1] > ma20[n - 1]) sc += 10; else sc -= 8;
            if (ma5[n - 1] > ma20[n - 1]) sc += 6;
            if (!double.IsNaN(ma60[n - 1])) { if (ma20[n - 1] > ma60[n - 1]) sc += 6; else sc -= 4; }
            if (hist[n - 1] > 0) sc += 8; else sc -= 6;
            if (dif[n - 1] > dea[n - 1]) sc += 4;
            if (!double.IsNaN(t.rsi14))
            {
                if (t.rsi14 >= 45 && t.rsi14 <= 70) sc += 6;
                else if (t.rsi14 > 75) sc -= 8;
                else if (t.rsi14 < 30) sc += 4;
            }
            if (k[n - 1] > d[n - 1]) sc += 4;
            if (!double.IsNaN(t.volRatio) && t.volRatio > 1.2) sc += 4;
            if (!double.IsNaN(t.bollMid) && c[n - 1] > t.bollMid) sc += 4;
            t.score = Math.Max(0, Math.Min(100, sc));
            t.rating = t.score >= 70 ? "偏多" : (t.score <= 40 ? "偏空" : "中性");

            t.action = "观察";
            double pctLast = bars[n - 1].pct;
            if (c[n - 1] < ma20[n - 1] && hist[n - 1] < 0)
            {
                t.action = "技术转弱";
                t.signals.Add("跌破MA20且MACD走弱");
                t.summary = "技术转弱：收盘 " + c[n - 1].ToString("F2", CultureInfo.InvariantCulture) + " < MA20 " + ma20[n - 1].ToString("F2", CultureInfo.InvariantCulture) + "，DIF " + dif[n - 1].ToString("F3", CultureInfo.InvariantCulture) + " < DEA " + dea[n - 1].ToString("F3", CultureInfo.InvariantCulture) + "（技术观察，是否减仓以操作单类型化止损为准）";
            }
            else if (!double.IsNaN(t.rsi14) && t.rsi14 > 75)
            {
                t.action = "过热提示"; t.signals.Add("RSI14 超买（>75）");
                t.summary = "RSI14 " + t.rsi14.ToString("F1", CultureInfo.InvariantCulture) + " 超买，短期偏热，不追高（技术观察，不构成止盈指令）";
            }
            else if (!double.IsNaN(t.drawFromHigh20) && t.drawFromHigh20 < -5 && c[n - 1] < ma10[n - 1])
            {
                t.action = "回撤提示"; t.signals.Add("较20日高点回撤>5%且跌破MA10");
                t.summary = "较20日高点回撤 " + t.drawFromHigh20.ToString("F1", CultureInfo.InvariantCulture) + "%，收盘跌破 MA10 " + ma10[n - 1].ToString("F2", CultureInfo.InvariantCulture) + "（技术观察，移动止盈以操作单矩阵为准）";
            }
            else if (c[n - 1] > ma20[n - 1] && hist[n - 1] > 0)
            {
                t.action = "趋势偏多"; t.signals.Add("站上MA20且MACD多头");
                t.summary = "趋势偏多：收盘 " + c[n - 1].ToString("F2", CultureInfo.InvariantCulture) + " > MA20 " + ma20[n - 1].ToString("F2", CultureInfo.InvariantCulture) + "，MACD 红柱（技术观察）";
            }
            else
            {
                t.action = "观察"; t.signals.Add("均线附近整理");
                t.summary = "多空信号不充分，等待趋势确认";
            }
            if (pctLast > 1 && !double.IsNaN(t.volRatio) && t.volRatio > 1.5) t.signals.Add("放量上攻");
            if (!double.IsNaN(t.bollUp) && c[n - 1] > t.bollUp) t.signals.Add("突破布林上轨");
            if (!double.IsNaN(t.bollLow) && c[n - 1] < t.bollLow) t.signals.Add("跌破布林下轨");
            return t;
        }

        public static List<SignalPoint> Markers(List<Bar> bars)
        {
            List<SignalPoint> pts = new List<SignalPoint>();
            if (bars == null || bars.Count < 25) return pts;
            double[] c = Closes(bars);
            double[] ma20 = SMA(c, 20);
            double[] dif, dea, hist;
            MACD(bars, out dif, out dea, out hist);
            for (int i = 21; i < bars.Count; i++)
            {
                bool prevUp = c[i - 1] > ma20[i - 1] && hist[i - 1] > 0;
                bool nowUp = c[i] > ma20[i] && hist[i] > 0;
                bool prevDn = c[i - 1] < ma20[i - 1] && hist[i - 1] < 0;
                bool nowDn = c[i] < ma20[i] && hist[i] < 0;
                if (!prevUp && nowUp)
                {
                    SignalPoint s = new SignalPoint(); s.index = i; s.kind = "B"; s.reason = "站上MA20+MACD翻红"; pts.Add(s);
                }
                else if (!prevDn && nowDn)
                {
                    SignalPoint s = new SignalPoint(); s.index = i; s.kind = "S"; s.reason = "跌破MA20+MACD走弱"; pts.Add(s);
                }
            }
            if (pts.Count > 8) pts.RemoveRange(0, pts.Count - 8);
            return pts;
        }

        public static double MaxDrawdown(List<double> eq)
        {
            if (eq == null || eq.Count == 0) return double.NaN;
            double peak = eq[0], mdd = 0;
            for (int i = 0; i < eq.Count; i++)
            {
                if (eq[i] > peak) peak = eq[i];
                if (peak > 0)
                {
                    double dd = eq[i] / peak - 1;
                    if (dd < mdd) mdd = dd;
                }
            }
            return mdd * 100.0;
        }
        static double MaxDrawdown(List<double> a, int from, int to)
        {
            if (a == null || from < 0 || to >= a.Count || from > to) return double.NaN;
            double peak = a[from], dd = 0;
            for (int i = from; i <= to; i++)
            {
                if (a[i] > peak) peak = a[i];
                if (peak > 0) { double d = (peak - a[i]) / peak * 100.0; if (d > dd) dd = d; }
            }
            return dd;
        }


        static double Std(double[] a)
        {
            if (a == null || a.Length < 2) return double.NaN;
            double mean = 0; for (int i = 0; i < a.Length; i++) mean += a[i]; mean /= a.Length;
            double var = 0; for (int i = 0; i < a.Length; i++) { double d = a[i] - mean; var += d * d; }
            return Math.Sqrt(var / (a.Length - 1));
        }

        public static RiskSummary PortfolioRisk(PortfolioState st, List<KeyValuePair<string, List<Bar>>> seriesByFund)
        {
            RiskSummary r = new RiskSummary();
            if (st == null || st.TotalAmount <= 0.01 || seriesByFund == null || seriesByFund.Count == 0) { r.ok = false; r.error = "暂无足够净值/代理K线数据"; return r; }
            Dictionary<string, double> retSum = new Dictionary<string, double>();
            Dictionary<string, int> retCnt = new Dictionary<string, int>();
            double maxW = 0, top5 = 0;
            List<double> ws = new List<double>();
            foreach (KeyValuePair<string, List<Bar>> kv in seriesByFund)
            {
                List<Bar> bars = kv.Value;
                if (bars == null || bars.Count < 25) continue;
                double w = 0;
                FundPosition fp = PortfolioStore.GetPosition(st, kv.Key);
                if (fp != null) w = fp.amount / st.TotalAmount;
                if (w <= 0) continue;
                ws.Add(w);
                if (w > maxW) maxW = w;
                // 按每只基金最近交易日对齐到末尾（简化组合合成）
                int start = Math.Max(1, bars.Count - 120);
                double baseRet = 0;
                for (int i = start; i < bars.Count; i++)
                {
                    if (bars[i - 1].close <= 0) continue;
                    double ret = bars[i].close / bars[i - 1].close - 1;
                    int idx = bars.Count - 1 - i; // 0 = latest
                    baseRet += w * ret;
                    double prev; int cnt;
                    if (retSum.TryGetValue("d" + idx, out prev)) { retSum["d" + idx] = prev + w * ret; retCnt["d" + idx] = retCnt["d" + idx] + 1; }
                    else { retSum["d" + idx] = w * ret; retCnt["d" + idx] = 1; }
                }
            }
            if (ws.Count < 2) { r.ok = false; r.error = "代理K线不足，无法计算组合风险"; return r; }
            ws.Sort(delegate(double a, double b) { return b.CompareTo(a); });
            for (int i = 0; i < ws.Count && i < 5; i++) top5 += ws[i];
            r.concentration = maxW * 100; r.top5 = top5 * 100;
            List<int> idxs = new List<int>();
            foreach (string k in retSum.Keys) idxs.Add(int.Parse(k.Substring(1), CultureInfo.InvariantCulture));
            idxs.Sort();
            List<double> rets = new List<double>();
            List<double> eq = new List<double>();
            double cur = 1.0;
            for (int i = 0; i < idxs.Count; i++)
            {
                int cnt = retCnt["d" + idxs[i]];
                double ret = retSum["d" + idxs[i]] / (cnt > 0 ? cnt : 1);
                rets.Add(ret); cur *= (1 + ret); eq.Add(cur);
            }
            if (eq.Count < 10) { r.ok = false; r.error = "有效交易日不足"; return r; }
            r.days = eq.Count; r.equity = eq;
            r.maxDrawdown = MaxDrawdown(eq);
            double[] ra = rets.ToArray();
            double sd = Std(ra);
            r.annVol = double.IsNaN(sd) ? double.NaN : sd * Math.Sqrt(252) * 100;
            r.annReturn = (Math.Pow(eq[eq.Count - 1], 252.0 / eq.Count) - 1) * 100;
            if (!double.IsNaN(r.annVol) && r.annVol > 0.01) r.sharpe = (r.annReturn - 1.5) / r.annVol;
            r.ok = true;
            return r;
        }

        static double NormalizeFeeRate(double v, double fallback)
        {
            if (double.IsNaN(v) || double.IsInfinity(v) || v < 0) return fallback;
            return v > 0.5 ? 0.5 : v;
        }

        static DateTime ParseBacktestDate(string s)
        {
            DateTime d;
            string t = (s ?? "").Trim();
            if (DateTime.TryParseExact(t, new string[] { "yyyy-MM-dd", "yyyyMMdd", "yyyy/MM/dd", "yyyy-M-d" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return d;
            if (DateTime.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return d;
            return DateTime.MinValue;
        }

        static double BacktestRedeemRate(int days, BacktestFeeModel cfg)
        {
            if (days < 0) days = 0;
            if (days < 7) return cfg.redeemLt7;
            if (days < 30) return cfg.redeemLt30;
            if (days < 180) return cfg.redeemLt180;
            return cfg.redeemGe180;
        }

        public static BacktestResult Backtest(List<Bar> bars, string strategy, double feeRate)
        {
            return Backtest(bars, strategy, feeRate, null);
        }

        public static BacktestResult Backtest(List<Bar> bars, string strategy, double feeRate, BacktestFeeModel feeModel)
        {
            return Backtest(bars, strategy, feeRate, feeModel, null);
        }

        public static BacktestResult Backtest(List<Bar> bars, string strategy, double feeRate, BacktestFeeModel feeModel, BacktestTuning tuning)
        {
            BacktestResult res = new BacktestResult();
            res.strategy = strategy ?? "趋势波段";
            if (bars == null || bars.Count < 40) { res.ok = false; res.error = "K线不足40根，无法回测"; return res; }
            BacktestTuning tn = tuning == null ? new BacktestTuning() : tuning.Clone();
            if (tn.maShortDays < 3) tn.maShortDays = 3;
            if (tn.maLongDays < 5) tn.maLongDays = 5;
            if (tn.maLongDays >= bars.Count) tn.maLongDays = Math.Max(5, bars.Count - 2);
            if (tn.maShortDays >= tn.maLongDays) tn.maShortDays = Math.Max(3, tn.maLongDays - 1);
            if (tn.breakoutDays < 5) tn.breakoutDays = 5;
            if (tn.breakoutDays >= bars.Count) tn.breakoutDays = Math.Max(5, bars.Count - 2);
            if (tn.thresholdScale <= 0) tn.thresholdScale = 1.0;
            int n = bars.Count;
            double[] c = Closes(bars);
            double[] ma10 = SMA(c, tn.maShortDays), ma20 = SMA(c, tn.maLongDays);
            double[] dif, dea, hist; MACD(bars, out dif, out dea, out hist);
            double[] rsi = RSI(bars, 14);
            if (double.IsNaN(feeRate) || feeRate < 0) feeRate = 0.0025;
            if (feeRate > 0.05) feeRate = 0.05;
            BacktestFeeModel cfg = feeModel ?? new BacktestFeeModel();
            cfg.mode = cfg.mode == "fund" ? "fund" : "simple";
            cfg.feeRate = feeRate;
            cfg.buyFeeRate = NormalizeFeeRate(cfg.buyFeeRate, 0.0015);
            cfg.redeemLt7 = NormalizeFeeRate(cfg.redeemLt7, 0.015);
            cfg.redeemLt30 = NormalizeFeeRate(cfg.redeemLt30, 0.01);
            cfg.redeemLt180 = NormalizeFeeRate(cfg.redeemLt180, 0.005);
            cfg.redeemGe180 = NormalizeFeeRate(cfg.redeemGe180, 0);
            double cash = 1.0, shares = 0, entry = 0, entryCost = 0;
            bool holding = false;
            DateTime entryDate = DateTime.MinValue; bool entryDateOk = false; int entryIndex = -1;
            double totalFee = 0, buyFeeTotal = 0, sellFeeTotal = 0;
            List<double> eq = new List<double>(); List<double> bh = new List<double>();
            List<double> tradeRet = new List<double>();
            int wins = 0, closed = 0;
            double startClose = c[0];
            for (int i = 0; i < n; i++)
            {
                DateTime barDate = ParseBacktestDate(bars[i].date); bool barDateOk = barDate != DateTime.MinValue;
                // T+1：今日使用昨日收盘信号，在今日收盘执行（避免未来函数）
                if (i >= Math.Max(tn.maLongDays, tn.breakoutDays) + 1)
                {
                    bool prevBuy = false, prevSell = false;
                    int p = i - 1;
                    if (res.strategy == "20日突破")
                    {
                        double hh = double.MinValue;
                        for (int x = p - tn.breakoutDays; x < p; x++) if (bars[x].high > hh) hh = bars[x].high;
                        prevBuy = c[p] > hh * (1.0 + 0.001 * tn.thresholdScale);
                        prevSell = c[p] < ma10[p];
                    }
                    else if (res.strategy == "回踩均线")
                    {
                        double tol = 1.0 + 0.005 * tn.thresholdScale;
                        prevBuy = c[p] > ma20[p] && bars[p].low <= ma10[p] * tol && c[p] >= ma10[p];
                        prevSell = c[p] < ma20[p];
                    }
                    else
                    {
                        prevBuy = c[p] > ma20[p] && hist[p] > 0 && !(c[p - 1] > ma20[p - 1] && hist[p - 1] > 0);
                        prevSell = c[p] < ma20[p] || hist[p] < 0;
                    }
                    if (!holding && prevBuy)
                    {
                        double before = cash, net, buyFee;
                        if (cfg.mode == "fund")
                        {
                            // 外扣法：净申购金额 = 申购金额 / (1 + 申购费率)
                            net = before / (1 + cfg.buyFeeRate);
                            buyFee = before - net;
                        }
                        else
                        {
                            buyFee = before * cfg.feeRate;
                            net = before - buyFee;
                        }
                        shares = net / c[i]; cash = 0; entry = c[i]; entryCost = before; holding = true;
                        entryDate = barDate; entryDateOk = barDateOk; entryIndex = i;
                        buyFeeTotal += buyFee; totalFee += buyFee; res.trades++;
                    }
                    else if (holding && prevSell && i > 0)
                    {
                        double gross = shares * c[i];
                        double sellFee;
                        if (cfg.mode == "fund")
                        {
                            int held = (entryDateOk && barDateOk) ? (int)Math.Floor((barDate - entryDate).TotalDays) : (entryIndex >= 0 ? i - entryIndex : 0);
                            sellFee = gross * BacktestRedeemRate(held, cfg);
                        }
                        else sellFee = gross * cfg.feeRate;
                        double proceeds = gross - sellFee;
                        if (proceeds > entryCost) wins++;
                        closed++; tradeRet.Add(entryCost > 0 ? (proceeds / entryCost - 1.0) * 100.0 : 0.0);
                        cash = proceeds; shares = 0; holding = false; res.trades++;
                        sellFeeTotal += sellFee; totalFee += sellFee;
                    }
                }
                double val = holding ? shares * c[i] : cash;
                eq.Add(val); bh.Add(c[i] / startClose);
            }
            res.days = n; res.totalReturn = (eq[n - 1] - 1) * 100;
            res.benchReturn = (bh[n - 1] - 1) * 100;
            res.annReturn = (Math.Pow(Math.Max(0.0001, eq[n - 1]), 252.0 / Math.Max(1, n - 21)) - 1) * 100;
            res.maxDrawdown = MaxDrawdown(eq); res.benchMaxDrawdown = MaxDrawdown(bh);
            List<double> rets = new List<double>();
            for (int i = 1; i < n; i++) if (eq[i - 1] > 0) rets.Add(eq[i] / eq[i - 1] - 1);
            double sd = Std(rets.ToArray());
            res.sharpe = (double.IsNaN(sd) || sd < 1e-9) ? double.NaN : (res.annReturn - 1.5) / (sd * Math.Sqrt(252) * 100);
            res.winRate = closed > 0 ? (double)wins / closed * 100 : double.NaN;
            res.closedTrades = closed;
            // v4.4 扩展指标：Sortino / Calmar / 盈亏比 / 最长回本 / 滚动 1 年超额胜率
            double excessMean = 0, downSq = 0; int excessN = 0;
            for (int i = 0; i < rets.Count; i++)
            {
                double ex = rets[i] - 0.015 / 252.0;
                excessMean += ex; excessN++;
                if (ex < 0) downSq += ex * ex;
            }
            double downDev = (excessN > 1 && downSq > 0) ? Math.Sqrt(downSq / excessN) * Math.Sqrt(252.0) : double.NaN;
            res.sortino = (excessN > 1 && !double.IsNaN(downDev) && downDev > 1e-12) ? ((excessMean / excessN) * 252.0) / downDev : double.NaN;
            double mddAbs = -res.maxDrawdown;
            res.calmar = (mddAbs > 1e-9) ? res.annReturn / mddAbs : double.NaN;
            double wSum = 0, lSum = 0; int wN = 0, lN = 0;
            for (int i = 0; i < tradeRet.Count; i++)
            {
                if (tradeRet[i] > 0) { wSum += tradeRet[i]; wN++; }
                else if (tradeRet[i] < 0) { lSum += -tradeRet[i]; lN++; }
            }
            res.profitLossRatio = (wN > 0 && lN > 0 && lSum > 1e-9) ? (wSum / wN) / (lSum / lN) : double.NaN;
            int peakIdx = 0, longest = 0;
            for (int i = 0; i < eq.Count; i++)
            {
                if (i == 0 || eq[i] >= eq[peakIdx]) { peakIdx = i; }
                else if (i - peakIdx > longest) longest = i - peakIdx;
            }
            res.longestDrawdownDays = longest;
            if (n > 252)
            {
                int win = 0, tot = 0;
                for (int i = 252; i < n; i++)
                {
                    double sr = eq[i] / Math.Max(1e-9, eq[i - 252]) - 1.0;
                    double br = bh[i] / Math.Max(1e-9, bh[i - 252]) - 1.0;
                    tot++; if (sr > br) win++;
                }
                res.rolling1yWindows = tot;
                res.rolling1yExcessWinRate = tot > 0 ? (double)win / tot * 100.0 : double.NaN;
            }
            res.tuningNote = "MA" + tn.maShortDays + "/" + tn.maLongDays + " · 突破" + tn.breakoutDays + "日 · 阈值×" + tn.thresholdScale.ToString("F2", CultureInfo.InvariantCulture);
            // 固定切分：前 70% 样本内、后 30% 样本外；策略参数从未针对任一段调优
            int split = (int)Math.Floor(n * 0.7);
            if (split < 25) split = 25;
            if (split > n - 8) split = n - 8;
            if (split > 0 && split < n)
            {
                res.hasOos = true; res.splitDay = split;
                res.isReturn = (eq[split - 1] - 1) * 100;
                res.isBenchReturn = (bh[split - 1] - 1) * 100;
                res.oosReturn = (eq[n - 1] / eq[split - 1] - 1) * 100;
                res.oosBenchReturn = (bh[n - 1] / bh[split - 1] - 1) * 100;
                res.isMaxDrawdown = MaxDrawdown(eq, 0, split - 1);
                res.oosMaxDrawdown = MaxDrawdown(eq, split - 1, n - 1);
            }
            res.equity = eq; res.bench = bh; res.ok = true;
            res.feeMode = cfg.mode; res.feeRate = cfg.feeRate; res.buyFeeRate = cfg.buyFeeRate;
            res.redeemLt7 = cfg.redeemLt7; res.redeemLt30 = cfg.redeemLt30; res.redeemLt180 = cfg.redeemLt180; res.redeemGe180 = cfg.redeemGe180;
            res.totalFeePct = totalFee * 100; res.buyFeePct = buyFeeTotal * 100; res.sellFeePct = sellFeeTotal * 100;
            return res;
        }

        public static List<ScanSignal> Scan(List<KeyValuePair<string, List<Bar>>> inputs, List<Bar> bench)
        {
            List<ScanSignal> list = new List<ScanSignal>();
            if (inputs == null) return list;
            foreach (KeyValuePair<string, List<Bar>> kv in inputs)
            {
                string[] parts = (kv.Key ?? "").Split('|');
                if (parts.Length < 4) continue;
                ScanSignal sig = new ScanSignal();
                sig.market = parts[0]; sig.code = parts[1]; sig.name = parts[2]; sig.typeLabel = parts[3];
                TechSnapshot t = Analyze(kv.Value, bench);
                sig.ok = t.ok;
                if (t.ok)
                {
                    sig.score = t.score; sig.rating = t.rating; sig.action = t.action;
                    sig.price = t.close; sig.reason = t.summary;
                }
                else sig.reason = t.error;
                list.Add(sig);
            }
            list.Sort(delegate(ScanSignal a, ScanSignal b) { return b.score.CompareTo(a.score); });
            return list;
        }
    }

    // ======================= look-through aggregation =======================

    class LookStock
    {
        public string code = "", name = "";
        public double exposure = double.NaN; // 占整个组合比例 %
        public int fundCount;
        public string funds = "";
    }

    static class LookthroughEngine
    {
        public static List<LookStock> Build(PortfolioState st, Dictionary<string, HoldingsEntry> cache, out double overlapExposure)
        {
            overlapExposure = 0;
            List<LookStock> list = new List<LookStock>();
            if (st == null || st.TotalAmount <= 0.01 || cache == null) return list;
            Dictionary<string, LookStock> map = new Dictionary<string, LookStock>();
            Dictionary<string, HashSet<string>> fundSets = new Dictionary<string, HashSet<string>>();
            foreach (PortfolioFund f in st.ActiveFunds)
            {
                FundPosition fp = PortfolioStore.GetPosition(st, f.code);
                if (fp == null || fp.amount <= 0.005) continue;
                string look = !string.IsNullOrEmpty(f.lookthroughCode) ? f.lookthroughCode : f.etfCode;
                HoldingsEntry he = null;
                if (!string.IsNullOrEmpty(look)) cache.TryGetValue(look, out he);
                if (he == null && !string.IsNullOrEmpty(f.code)) cache.TryGetValue(f.code, out he);
                if (he == null || he.items == null) continue;
                double fw = fp.amount / st.TotalAmount * 100.0;
                for (int i = 0; i < he.items.Count && i < 10; i++)
                {
                    HoldingItem it = he.items[i];
                    if (it == null || string.IsNullOrEmpty(it.code)) continue;
                    string key = it.code;
                    LookStock ls;
                    if (!map.TryGetValue(key, out ls))
                    {
                        ls = new LookStock(); ls.code = it.code; ls.name = it.name; ls.exposure = 0; ls.fundCount = 0;
                        map[key] = ls; list.Add(ls);
                        fundSets[key] = new HashSet<string>();
                    }
                    double ew = fw * it.weight / 100.0;
                    ls.exposure += ew;
                    if (fundSets[key].Add(f.code)) { ls.fundCount++; ls.funds += (ls.funds.Length > 0 ? "、" : "") + f.name; }
                }
            }
            list.Sort(delegate(LookStock a, LookStock b) { return b.exposure.CompareTo(a.exposure); });
            foreach (LookStock ls in list) if (ls.fundCount >= 2) overlapExposure += ls.exposure;
            return list;
        }
    }
}
