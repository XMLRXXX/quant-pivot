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
    // v4.1 P0：双源交叉核验（腾讯/东财主源 vs 交易所官方/新浪备源）
    class QpCrossCheckItem
    {
        public string kind = "";          // index / etf / fund
        public string code = "";
        public string name = "";
        public string metric = "";        // 收盘价 / 单位净值
        public string tradeDate = "";
        public string primaryDate = "";
        public string secondaryDate = "";
        public string primarySource = "";
        public string secondarySource = "";
        public double primaryValue = double.NaN;
        public double secondaryValue = double.NaN;
        public double diff = double.NaN;
        public double diffPct = double.NaN;
        public string primaryText = "";
        public string secondaryText = "";
        public string diffText = "";
        public string status = "UNVERIFIED"; // PASS / WARN / UNVERIFIED
        public string note = "";
        public string updatedAt = "";
    }

    class QpCrossCheckReport
    {
        public string schemaVersion = "qp.crosscheck.v1";
        public string generatedAt = "";
        public string tradeDate = "";
        public int passCount = 0;
        public int warnCount = 0;
        public int unverifiedCount = 0;
        public List<QpCrossCheckItem> items = new List<QpCrossCheckItem>();
        public List<string> notes = new List<string>();

        public string SummaryText()
        {
            int total = items == null ? 0 : items.Count;
            if (total == 0) return "尚未核验";
            return "共 " + total + " 项：通过 " + passCount + " · 冲突 " + warnCount + " · 未核验 " + unverifiedCount;
        }
    }

    class QpOfficialQuote
    {
        public string date = "";
        public double close = double.NaN;
        public double pct = double.NaN;
        public string source = "";
    }

    static class QpCrossCheckService
    {
        const int TimeoutMs = 8000;
        const double PriceRelTol = 0.0005;   // 0.05%
        const double PriceAbsTol = 0.001;    // 1 tick
        const double NavAbsTol = 0.0001;

        static string CkDir { get { return Path.Combine(Store.DataRoot, "crosscheck"); } }
        static string LatestPath { get { return Path.Combine(CkDir, "latest.json"); } }

        public static string ReportDir { get { return CkDir; } }

        static string D(double v, int digits)
        {
            return double.IsNaN(v) || double.IsInfinity(v) ? "—" : v.ToString("F" + digits, CultureInfo.InvariantCulture);
        }

        static bool Finite(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }

        static string CleanErr(string s)
        {
            s = (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            if (s.Length > 120) s = s.Substring(0, 120);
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

        static string YmdToDash(string ymd)
        {
            ymd = (ymd ?? "").Trim();
            if (ymd.Length == 8 && ymd.IndexOf('-') < 0)
                return ymd.Substring(0, 4) + "-" + ymd.Substring(4, 2) + "-" + ymd.Substring(6, 2);
            return ymd;
        }

        public static bool ParseSseKline(string txt, out QpOfficialQuote q)
        {
            q = new QpOfficialQuote();
            try
            {
                Dictionary<string, object> root = Api.ParseJson(txt);
                IList rows = J.L(root == null ? null : (root.ContainsKey("kline") ? root["kline"] : null));
                if (rows == null || rows.Count == 0) return false;
                IList last = rows[rows.Count - 1] as IList;
                if (last == null || last.Count < 5) return false;
                q.date = YmdToDash(J.S(last[0]));
                q.close = J.N(last[4]);
                if (rows.Count >= 2)
                {
                    IList prev = rows[rows.Count - 2] as IList;
                    if (prev != null && prev.Count >= 5)
                    {
                        double pc = J.N(prev[4]);
                        if (pc > 0 && Finite(q.close)) q.pct = (q.close / pc - 1.0) * 100.0;
                    }
                }
                q.source = "上交所官方日K";
                return !string.IsNullOrEmpty(q.date) && q.close > 0;
            }
            catch { return false; }
        }

        public static bool ParseSzseHistory(string txt, out QpOfficialQuote q)
        {
            q = new QpOfficialQuote();
            try
            {
                Dictionary<string, object> root = Api.ParseJson(txt);
                Dictionary<string, object> data = J.D(root == null ? null : (root.ContainsKey("data") ? root["data"] : null));
                IList rows = J.L(data == null ? null : (data.ContainsKey("picupdata") ? data["picupdata"] : null));
                if (rows == null || rows.Count == 0) return false;
                IList last = rows[rows.Count - 1] as IList;
                if (last == null || last.Count < 7) return false;
                // 深交所字段顺序：date, open, close, low, high, change, pct, volume, amount
                q.date = YmdToDash(J.S(last[0]));
                q.close = J.N(last[2]);
                q.pct = J.N(last[6]);
                q.source = "深交所官方日K";
                return !string.IsNullOrEmpty(q.date) && q.close > 0;
            }
            catch { return false; }
        }

        static bool FetchSseQuote(string code, out QpOfficialQuote q, out string err)
        {
            q = null; err = "";
            try
            {
                string url = "http://yunhq.sse.com.cn:32041/v1/sh1/dayk/" + Uri.EscapeDataString(code) + "?begin=-10&end=-1&period=day";
                string txt = HttpGet(url, "http://www.sse.com.cn/", TimeoutMs);
                if (ParseSseKline(txt, out q)) return true;
                err = "上交所返回无法解析";
            }
            catch (Exception ex) { err = "上交所：" + CleanErr(ex.Message); }
            return false;
        }

        static bool FetchSzseQuote(string code, out QpOfficialQuote q, out string err)
        {
            q = null; err = "";
            try
            {
                string url = "https://www.szse.cn/api/market/ssjjhq/getHistoryData?cycleType=32&marketId=1&code=" + Uri.EscapeDataString(code);
                string txt = HttpGet(url, "https://www.szse.cn/", TimeoutMs);
                if (ParseSzseHistory(txt, out q)) return true;
                err = "深交所返回无法解析";
            }
            catch (Exception ex) { err = "深交所：" + CleanErr(ex.Message); }
            return false;
        }

        static bool FetchPrimaryKline(string market, string code, string kind, out QpOfficialQuote q, out string err)
        {
            q = null; err = "";
            try
            {
                KlineSeries ks = KlineService.Fetch(market, code, kind, "day", 8);
                if (ks == null || !ks.ok || ks.bars == null || ks.bars.Count == 0)
                {
                    err = "主源K线失败：" + (ks == null || string.IsNullOrEmpty(ks.error) ? "无数据" : ks.error);
                    return false;
                }
                Bar b = ks.bars[ks.bars.Count - 1];
                QpOfficialQuote o = new QpOfficialQuote();
                o.date = b.date ?? ""; o.close = b.close; o.pct = b.pct;
                bool degraded = !string.IsNullOrEmpty(ks.qualityNote) && ks.qualityNote.IndexOf("新浪", StringComparison.Ordinal) >= 0;
                o.source = degraded ? "新浪K线（主源降级）" : "腾讯K线（系统主源）";
                q = o;
                return !string.IsNullOrEmpty(o.date) && o.close > 0;
            }
            catch (Exception ex) { err = "主源异常：" + CleanErr(ex.Message); }
            return false;
        }

        public static void FillKlineComparison(QpCrossCheckItem it, QpOfficialQuote primary, QpOfficialQuote secondary, string primaryErr, string secondaryErr)
        {
            it.updatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            it.metric = "收盘价";
            if (primary != null)
            {
                it.primaryDate = primary.date; it.primaryValue = primary.close;
                it.primarySource = primary.source;
                it.primaryText = primary.date + " 收 " + D(primary.close, 3) + (Finite(primary.pct) ? "（" + (primary.pct >= 0 ? "+" : "") + D(primary.pct, 2) + "%）" : "");
            }
            else
            {
                it.primarySource = "主源获取失败";
                it.primaryText = string.IsNullOrEmpty(primaryErr) ? "—" : primaryErr;
            }
            if (secondary != null)
            {
                it.secondaryDate = secondary.date; it.secondaryValue = secondary.close;
                it.secondarySource = secondary.source;
                it.secondaryText = secondary.date + " 收 " + D(secondary.close, 3) + (Finite(secondary.pct) ? "（" + (secondary.pct >= 0 ? "+" : "") + D(secondary.pct, 2) + "%）" : "");
            }
            else
            {
                it.secondarySource = "备源获取失败/缺失";
                it.secondaryText = string.IsNullOrEmpty(secondaryErr) ? "备源无数据" : secondaryErr;
            }
            it.tradeDate = primary != null ? primary.date : (secondary != null ? secondary.date : "");
            if (primary == null || secondary == null)
            {
                it.status = "UNVERIFIED";
                it.note = primary == null ? (secondary == null ? "主备源均未取得数据" : "主源缺失，不判定冲突") : "备源缺失/延迟，不判定冲突";
                it.diffText = "—";
                return;
            }
            if (primary.date != secondary.date)
            {
                it.status = "UNVERIFIED";
                it.diffText = "—";
                it.note = "日期不一致（主 " + primary.date + " / 备 " + secondary.date + "），按未核验处理";
                return;
            }
            double diff = primary.close - secondary.close;
            double pct = primary.close != 0 ? Math.Abs(diff / primary.close) * 100.0 : double.NaN;
            it.diff = diff; it.diffPct = pct;
            it.diffText = (diff >= 0 ? "+" : "") + D(diff, 4) + "（" + D(pct, 3) + "%）";
            double tol = Math.Max(PriceAbsTol, Math.Abs(primary.close) * PriceRelTol);
            if (Math.Abs(diff) <= tol + 1e-9)
            {
                it.status = "PASS";
                it.note = "收盘一致（容差 max(0.05%, 0.001)）";
            }
            else
            {
                it.status = "WARN";
                it.note = "收盘价差异超过容差，保留主源原值并标 WARN";
            }
        }

        static QpCrossCheckItem BuildKlineItem(string kind, string market, string code, string name, string fundNote, out bool primaryOk, out bool secondaryOk)
        {
            QpCrossCheckItem it = new QpCrossCheckItem();
            it.kind = kind; it.code = market + code; it.name = name + (string.IsNullOrEmpty(fundNote) ? "" : "（" + fundNote + "）");
            QpOfficialQuote primary = null, secondary = null;
            string perr = "", serr = "";
            primaryOk = FetchPrimaryKline(market, code, kind == "index" ? "index" : "etf", out primary, out perr);
            if (market == "sh") secondaryOk = FetchSseQuote(code, out secondary, out serr);
            else secondaryOk = FetchSzseQuote(code, out secondary, out serr);
            FillKlineComparison(it, primary, secondary, perr, serr);
            return it;
        }

        static bool FetchEastmoneyNav(string code, out string date, out double nav, out string err)
        {
            date = ""; nav = double.NaN; err = "";
            try
            {
                string url = "https://api.fund.eastmoney.com/f10/lsjz?fundCode=" + Uri.EscapeDataString(code) + "&pageIndex=1&pageSize=5&_=" + DateTime.Now.Ticks.ToString(CultureInfo.InvariantCulture);
                string txt = HttpGet(url, "https://fundf10.eastmoney.com/", TimeoutMs);
                Dictionary<string, object> root = Api.ParseJson(txt);
                Dictionary<string, object> data = J.D(root == null ? null : (root.ContainsKey("Data") ? root["Data"] : null));
                IList rows = J.L(data == null ? null : (data.ContainsKey("LSJZList") ? data["LSJZList"] : null));
                if (rows == null) { err = "东财净值无数据"; return false; }
                foreach (object o in rows)
                {
                    Dictionary<string, object> d = o as Dictionary<string, object>;
                    if (d == null) continue;
                    string dt = J.FS(d, "FSRQ").Trim();
                    double v = J.N(d.ContainsKey("DWJZ") ? d["DWJZ"] : null);
                    if (!string.IsNullOrEmpty(dt) && v > 0 && !double.IsNaN(v)) { date = dt; nav = v; return true; }
                }
                err = "东财净值无有效行";
            }
            catch (Exception ex) { err = "东财净值：" + CleanErr(ex.Message); }
            return false;
        }

        public static bool ParseSinaNav(string txt, out string date, out double nav)
        {
            date = ""; nav = double.NaN;
            try
            {
                Dictionary<string, object> root = Api.ParseJson(txt);
                Dictionary<string, object> result = J.D(root == null ? null : (root.ContainsKey("result") ? root["result"] : null));
                Dictionary<string, object> data = J.D(result == null ? null : (result.ContainsKey("data") ? result["data"] : null));
                IList rows = J.L(data == null ? null : (data.ContainsKey("data") ? data["data"] : null));
                if (rows == null) return false;
                foreach (object o in rows)
                {
                    Dictionary<string, object> d = o as Dictionary<string, object>;
                    if (d == null) continue;
                    string rawDate = J.FS(d, "fbrq").Trim();
                    if (rawDate.Length >= 10) rawDate = rawDate.Substring(0, 10);
                    double v = J.N(d.ContainsKey("jjjz") ? d["jjjz"] : null);
                    if (!string.IsNullOrEmpty(rawDate) && v > 0 && !double.IsNaN(v)) { date = rawDate; nav = v; return true; }
                }
            }
            catch { }
            return false;
        }

        static bool FetchSinaNav(string code, DateTime today, out string date, out double nav, out string err)
        {
            date = ""; nav = double.NaN; err = "";
            try
            {
                string from = today.AddDays(-20).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                string to = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                string url = "https://stock.finance.sina.com.cn/fundInfo/api/openapi.php/CaihuiFundInfoService.getNav?symbol=" + Uri.EscapeDataString(code) + "&datefrom=" + from + "&dateto=" + to + "&page=1";
                string txt = HttpGet(url, "https://finance.sina.com.cn/", TimeoutMs);
                if (ParseSinaNav(txt, out date, out nav)) return true;
                err = "新浪净值无有效行";
            }
            catch (Exception ex) { err = "新浪净值：" + CleanErr(ex.Message); }
            return false;
        }

        public static void FillNavComparison(QpCrossCheckItem it, string pDate, double pNav, string sDate, double sNav, string pErr, string sErr)
        {
            it.updatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            it.metric = "单位净值";
            it.primaryDate = pDate ?? ""; it.secondaryDate = sDate ?? "";
            it.primaryValue = pNav; it.secondaryValue = sNav;
            it.primarySource = "东财官方净值";
            it.secondarySource = "新浪基金净值";
            it.primaryText = !string.IsNullOrEmpty(pDate) ? (pDate + " 单位净值 " + D(pNav, 4)) : (string.IsNullOrEmpty(pErr) ? "—" : pErr);
            it.secondaryText = !string.IsNullOrEmpty(sDate) ? (sDate + " 单位净值 " + D(sNav, 4)) : (string.IsNullOrEmpty(sErr) ? "—" : sErr);
            it.tradeDate = !string.IsNullOrEmpty(pDate) ? pDate : (sDate ?? "");
            if (string.IsNullOrEmpty(pDate) || string.IsNullOrEmpty(sDate))
            {
                it.status = "UNVERIFIED";
                it.diffText = "—";
                it.note = string.IsNullOrEmpty(pDate) ? "主源净值缺失，不判定冲突" : "备源净值缺失/延迟，不判定冲突";
                return;
            }
            if (pDate != sDate)
            {
                it.status = "UNVERIFIED";
                it.diffText = "—";
                it.note = "净值日期不一致（主 " + pDate + " / 备 " + sDate + "），按未核验处理";
                return;
            }
            double diff = Math.Abs(pNav - sNav);
            it.diff = pNav - sNav; it.diffPct = pNav > 0 ? diff / pNav * 100.0 : double.NaN;
            it.diffText = D(pNav - sNav, 4) + "（" + D(it.diffPct, 4) + "%）";
            if (diff <= NavAbsTol + 1e-9)
            {
                it.status = "PASS";
                it.note = "单位净值一致（容差 0.0001）";
            }
            else
            {
                it.status = "WARN";
                it.note = "单位净值差异超过 0.0001，保留主源原值并标 WARN";
            }
        }

        static QpCrossCheckItem BuildFundItem(string code, string name, string kindTag, DateTime now, out bool primaryOk, out bool secondaryOk)
        {
            QpCrossCheckItem it = new QpCrossCheckItem();
            it.kind = "fund"; it.code = code;
            it.name = (string.IsNullOrEmpty(kindTag) ? "" : kindTag + " · ") + (string.IsNullOrEmpty(name) ? code : name);
            string pd, sd, pe = "", se = "";
            double pn = double.NaN, sn = double.NaN;
            primaryOk = FetchEastmoneyNav(code, out pd, out pn, out pe);
            secondaryOk = FetchSinaNav(code, now, out sd, out sn, out se);
            FillNavComparison(it, pd, pn, sd, sn, pe, se);
            return it;
        }

        public static QpCrossCheckReport Run(PortfolioState st, bool includeRecommendations)
        {
            DateTime now = DateTime.Now;
            QpCrossCheckReport r = new QpCrossCheckReport();
            r.generatedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            r.notes.Add("核验字段：指数/ETF 收盘价（同一交易日差 ≤0.05% 或 0.001 为通过）；场外基金单位净值（同一净值日差 ≤0.0001 为通过）。");
            r.notes.Add("成交量/成交额因各源单位口径不同，不纳入硬比对；备源缺失或日期滞后按「未核验」处理，不阻断交易。");
            r.notes.Add("冲突项保留主源原值并在质量报告写 WARN：禁止可执行买单，卖出与风控不受影响。");

            // 1) 宽基指数
            string[][] idx = new string[][] {
                new string[] { "sh", "000001", "上证指数" },
                new string[] { "sz", "399001", "深证成指" },
                new string[] { "sz", "399006", "创业板指" },
                new string[] { "sh", "000300", "沪深300" }
            };
            for (int i = 0; i < idx.Length; i++)
            {
                bool a, b;
                QpCrossCheckItem it = BuildKlineItem("index", idx[i][0], idx[i][1], idx[i][2], "", out a, out b);
                r.items.Add(it);
            }

            // 2) 持仓代理 ETF（最多 6 个去重）
            HashSet<string> seenProxy = new HashSet<string>();
            int proxyN = 0; bool anyProxyPrimaryOk = false;
            if (st != null && st.ActiveFunds != null)
            {
                foreach (PortfolioFund f in st.ActiveFunds)
                {
                    if (f == null || proxyN >= 6) continue;
                    string market, code, label;
                    if (!KlineService.ResolveFundProxy(f, out market, out code, out label))
                    {
                        QpCrossCheckItem miss = new QpCrossCheckItem();
                        miss.kind = "etf"; miss.code = f.code ?? ""; miss.name = (f.name ?? "") + "（ETF代理）";
                        miss.metric = "收盘价"; miss.status = "UNVERIFIED";
                        miss.note = "未配置 ETF/代理，无法核验收盘价";
                        miss.primarySource = "—"; miss.secondarySource = "—";
                        miss.primaryText = "无代理"; miss.secondaryText = "无代理"; miss.diffText = "—";
                        miss.updatedAt = r.generatedAt;
                        r.items.Add(miss);
                        continue;
                    }
                    string key = market + code;
                    if (!seenProxy.Add(key)) continue;
                    bool a, b;
                    QpCrossCheckItem it = BuildKlineItem("etf", market, code, f.code + " " + (f.name ?? ""), "代理 " + label, out a, out b);
                    r.items.Add(it);
                    if (a) anyProxyPrimaryOk = true;
                    proxyN++;
                }
            }
            if (proxyN > 0 && !anyProxyPrimaryOk)
            {
                // 主源全部失败时不再继续花时间拉基金净值？
            }

            // 3) 持仓基金净值（最多 6 只去重）
            HashSet<string> seenFund = new HashSet<string>();
            int fundN = 0, fundFailStreak = 0;
            if (st != null && st.ActiveFunds != null)
            {
                foreach (PortfolioFund f in st.ActiveFunds)
                {
                    if (f == null || fundN >= 6) continue;
                    if (string.IsNullOrEmpty(f.code) || f.exchangeTraded) continue;
                    if (!seenFund.Add(f.code)) continue;
                    if (fundFailStreak >= 3)
                    {
                        QpCrossCheckItem skip = new QpCrossCheckItem();
                        skip.kind = "fund"; skip.code = f.code; skip.name = (f.name ?? "");
                        skip.metric = "单位净值"; skip.status = "UNVERIFIED";
                        skip.note = "连续 3 只基金双源获取失败，后续跳过（保持未核验）";
                        skip.primaryText = "—"; skip.secondaryText = "—"; skip.diffText = "—"; skip.updatedAt = r.generatedAt;
                        r.items.Add(skip);
                        continue;
                    }
                    bool a, b;
                    QpCrossCheckItem it = BuildFundItem(f.code, f.name, "持仓", now, out a, out b);
                    r.items.Add(it);
                    if (!a && !b) fundFailStreak++; else fundFailStreak = 0;
                    fundN++;
                }
            }

            // 4) 推荐候选净值（最多 6 只去重）
            if (includeRecommendations)
            {
                QpRecommendResult rec = null;
                try { rec = QpRecommendService.LoadCache(); } catch { }
                int recN = 0, recFailStreak = 0;
                if (rec != null && rec.items != null)
                {
                    foreach (QpRecommendItem it0 in rec.items)
                    {
                        if (it0 == null || recN >= 6) continue;
                        if (string.IsNullOrEmpty(it0.code) || !seenFund.Add(it0.code)) continue;
                        if (recFailStreak >= 3)
                        {
                            QpCrossCheckItem skip = new QpCrossCheckItem();
                            skip.kind = "fund"; skip.code = it0.code; skip.name = "推荐 · " + (it0.theme ?? "") + " " + (it0.name ?? "");
                            skip.metric = "单位净值"; skip.status = "UNVERIFIED";
                            skip.note = "连续 3 只基金双源获取失败，后续跳过（保持未核验）";
                            skip.primaryText = "—"; skip.secondaryText = "—"; skip.diffText = "—"; skip.updatedAt = r.generatedAt;
                            r.items.Add(skip);
                            recN++;
                            continue;
                        }
                        bool a, b;
                        QpCrossCheckItem it = BuildFundItem(it0.code, it0.name, "推荐·" + (it0.theme ?? ""), now, out a, out b);
                        r.items.Add(it);
                        if (!a && !b) recFailStreak++; else recFailStreak = 0;
                        recN++;
                    }
                }
            }

            // 5) 汇总
            string maxDate = "";
            r.passCount = 0; r.warnCount = 0; r.unverifiedCount = 0;
            foreach (QpCrossCheckItem it in r.items)
            {
                if (it == null) continue;
                if (it.status == "PASS") r.passCount++;
                else if (it.status == "WARN") r.warnCount++;
                else r.unverifiedCount++;
                if (!string.IsNullOrEmpty(it.tradeDate) && string.CompareOrdinal(it.tradeDate, maxDate) > 0) maxDate = it.tradeDate;
            }
            r.tradeDate = maxDate;
            if (r.items.Count == 0) r.notes.Add("无可核验条目（无指数/持仓/推荐数据）");
            return r;
        }

        static string SafeJson(object o)
        {
            string json = Api.Serialize(o);
            return Regex.Replace(json, @"(?<=[:,\[])\s*(?:NaN|-?Infinity)(?=\s*[,}\]])", "null");
        }

        public static string SaveReport(QpCrossCheckReport r)
        {
            try
            {
                if (r == null) return "";
                Directory.CreateDirectory(CkDir);
                string json = SafeJson(r);
                File.WriteAllText(LatestPath, json, new UTF8Encoding(false));
                string day = string.IsNullOrEmpty(r.tradeDate) ? DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : r.tradeDate;
                File.WriteAllText(Path.Combine(CkDir, day + ".json"), json, new UTF8Encoding(false));
                return LatestPath;
            }
            catch { return ""; }
        }

        public static QpCrossCheckReport RunAndSave(PortfolioState st, bool includeRecommendations)
        {
            QpCrossCheckReport r = Run(st, includeRecommendations);
            SaveReport(r);
            return r;
        }

        public static QpCrossCheckReport LoadLatest()
        {
            try
            {
                if (!File.Exists(LatestPath)) return null;
                return Api.Deserialize<QpCrossCheckReport>(File.ReadAllText(LatestPath, Encoding.UTF8));
            }
            catch { return null; }
        }

        static DateTime ParseTime(string s)
        {
            DateTime t;
            if (!string.IsNullOrEmpty(s) && DateTime.TryParseExact(s, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return t;
            return DateTime.MinValue;
        }

        public static bool IsFresh(QpCrossCheckReport r, DateTime now)
        {
            if (r == null) return false;
            DateTime t = ParseTime(r.generatedAt);
            if (t == DateTime.MinValue) return false;
            double ageH = (now - t).TotalHours;
            return ageH >= -0.1 && ageH <= 30.0;
        }

        public static bool IsFreshWarn(QpCrossCheckReport r, DateTime now, out string reason)
        {
            reason = "";
            if (!IsFresh(r, now) || r.warnCount <= 0) return false;
            string first = "";
            if (r.items != null)
            {
                foreach (QpCrossCheckItem it in r.items)
                {
                    if (it == null || it.status != "WARN") continue;
                    first = (it.name ?? "") + "（" + (it.code ?? "") + "）" + (string.IsNullOrEmpty(it.note) ? "" : "：" + it.note);
                    break;
                }
            }
            reason = "双源核验冲突 " + r.warnCount + " 项" + (first.Length > 0 ? "：" + first : "");
            return true;
        }

        public static bool IsDue(DateTime now)
        {
            QpCrossCheckReport r = LoadLatest();
            if (r == null) return true;
            DateTime t = ParseTime(r.generatedAt);
            if (t == DateTime.MinValue) return true;
            string today = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) != today) return true;
            if (now.TimeOfDay >= new TimeSpan(20, 0, 0) && t.TimeOfDay < new TimeSpan(20, 0, 0)) return true;
            return false;
        }

        static string briefCacheKey = "";
        static string briefCacheText = "";
        static DateTime briefCacheAt = DateTime.MinValue;

        public static string BriefText()
        {
            DateTime now = DateTime.Now;
            if (briefCacheText.Length > 0 && (now - briefCacheAt).TotalSeconds < 3.0) return briefCacheText;
            int fn = QpFactorRegistry.All().Count;
            QpCrossCheckReport r = LoadLatest();
            string txt;
            if (r == null || r.items == null || r.items.Count == 0)
                txt = "因子 " + fn + " 项 · 双源核验尚未运行";
            else
                txt = "因子 " + fn + " 项 · 核验 " + r.passCount + " / 冲突 " + r.warnCount + " / 未核验 " + r.unverifiedCount + (IsFresh(r, now) ? "" : "（已过期）");
            briefCacheText = txt; briefCacheAt = now; briefCacheKey = "";
            return txt;
        }

        public static string BuildReport(QpCrossCheckReport r)
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("枢机 · 双源核验（P0）");
            if (r == null)
            {
                b.AppendLine("尚无核验报告。点击「重新核验」或等待收盘后自动运行（15:15 / 20:00 后）。");
                return b.ToString();
            }
            b.AppendLine("生成时间：" + (string.IsNullOrEmpty(r.generatedAt) ? "—" : r.generatedAt) + "　参考交易日：" + (string.IsNullOrEmpty(r.tradeDate) ? "—" : r.tradeDate));
            b.AppendLine("结果：" + r.SummaryText());
            string dummyReason;
            bool freshWarn = IsFreshWarn(r, DateTime.Now, out dummyReason);
            b.AppendLine("质量联动：" + (freshWarn ? "存在新鲜冲突 → 质量报告记 WARN，禁止可执行买单（卖出不受影响）" : (IsFresh(r, DateTime.Now) ? "无新鲜冲突，不阻断" : "报告已过期，不触发质量扣分")));
            b.AppendLine();
            b.AppendLine("【核验明细】");
            if (r.items == null || r.items.Count == 0) b.AppendLine("  （无条目）");
            else
            {
                foreach (QpCrossCheckItem it in r.items)
                {
                    if (it == null) continue;
                    b.AppendLine("[" + it.status + "] " + (it.name ?? "") + "　" + (it.code ?? "") + " · " + (it.metric ?? ""));
                    b.AppendLine("  主源（" + (it.primarySource ?? "—") + "）：" + (string.IsNullOrEmpty(it.primaryText) ? "—" : it.primaryText));
                    b.AppendLine("  备源（" + (it.secondarySource ?? "—") + "）：" + (string.IsNullOrEmpty(it.secondaryText) ? "—" : it.secondaryText));
                    b.AppendLine("  差异：" + (string.IsNullOrEmpty(it.diffText) ? "—" : it.diffText) + "　" + (string.IsNullOrEmpty(it.note) ? "" : it.note));
                }
            }
            b.AppendLine();
            b.AppendLine("【口径说明】");
            foreach (string n in r.notes) if (!string.IsNullOrEmpty(n)) b.AppendLine("· " + n);
            return b.ToString();
        }
    }
}
