using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace QuantPivot
{
    // ======================= v3.0 non-held fund recommendation =======================
    // Discovers OTC funds from Eastmoney public fund search, fetches real NAV history,
    // scores short-term / long-term purely with quantitative rules. Read-only / no trading.

    class QpRecommendItem
    {
        public string code = "";
        public string name = "";
        public string company = "";
        public string theme = "";
        public string horizon = "短线"; // 短线 / 长线
        public double score;
        public string action = "观察"; // 关注 / 长线配置 / 观察 / 回避
        public double nav = double.NaN;
        public string navDate = "";
        public double d5 = double.NaN, d20 = double.NaN, d60 = double.NaN, d120 = double.NaN, d250 = double.NaN;
        public double maxDrawdown = double.NaN;
        public double volatility = double.NaN;
        public string purchaseStatus = "";
        public string reason = "";
        public string riskNote = "";
        public string updatedAt = "";
    }

    class QpRecommendResult
    {
        public string updatedAt = "";
        public string source = "";
        public List<QpRecommendItem> items = new List<QpRecommendItem>();
        public List<string> notes = new List<string>();
        public QpRecommendResult() { items = new List<QpRecommendItem>(); notes = new List<string>(); }
    }

    static class QpRecommendService
    {
        class Theme { public string keyword; public string label; public string horizon; public string kind; }

        static Theme[] Themes()
        {
            return new Theme[] {
                new Theme { keyword = "创业板ETF联接C", label = "创业板", horizon = "短线", kind = "equity" },
                new Theme { keyword = "半导体ETF联接C", label = "半导体", horizon = "短线", kind = "equity" },
                new Theme { keyword = "人工智能ETF联接C", label = "人工智能", horizon = "短线", kind = "equity" },
                new Theme { keyword = "有色金属ETF联接C", label = "有色金属", horizon = "短线", kind = "equity" },
                new Theme { keyword = "电网设备ETF联接C", label = "电网设备", horizon = "短线", kind = "equity" },
                new Theme { keyword = "黄金ETF联接C", label = "黄金", horizon = "短线", kind = "other" },
                new Theme { keyword = "沪深300ETF联接A", label = "沪深300", horizon = "长线", kind = "equity" },
                new Theme { keyword = "中证500ETF联接A", label = "中证500", horizon = "长线", kind = "equity" },
                new Theme { keyword = "广发纳指100ETF联接人民币A", label = "纳指100", horizon = "长线", kind = "qdii" },
                new Theme { keyword = "标普500ETF联接A", label = "标普500", horizon = "长线", kind = "qdii" },
                new Theme { keyword = "红利ETF联接A", label = "红利", horizon = "长线", kind = "equity" },
                new Theme { keyword = "债券ETF联接A", label = "中短债", horizon = "长线", kind = "bond" }
            };
        }

        public static string CachePath
        {
            get { return Path.Combine(Store.DataRoot, "recommend", "latest.json"); }
        }

        static Dictionary<string, object> AsDict(object o)
        {
            return o as Dictionary<string, object>;
        }

        static string Str(Dictionary<string, object> d, string key)
        {
            if (d == null) return "";
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return "";
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        static double ToD(object o)
        {
            if (o == null) return double.NaN;
            double v;
            if (o is double) return (double)o;
            if (double.TryParse(Convert.ToString(o, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            return double.NaN;
        }

        public static QpRecommendResult LoadCache()
        {
            try
            {
                if (!File.Exists(CachePath)) return null;
                return Api.Deserialize<QpRecommendResult>(File.ReadAllText(CachePath, Encoding.UTF8));
            }
            catch { return null; }
        }

        static bool CacheFresh(QpRecommendResult r, int maxAgeHours)
        {
            if (r == null || string.IsNullOrEmpty(r.updatedAt)) return false;
            DateTime t;
            if (!DateTime.TryParseExact(r.updatedAt, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return false;
            return Math.Abs((DateTime.Now - t).TotalHours) < maxAgeHours;
        }

        static void SaveCache(QpRecommendResult r)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(CachePath));
                string tmp = CachePath + ".tmp";
                File.WriteAllText(tmp, Api.Serialize(r), new UTF8Encoding(false));
                if (File.Exists(CachePath)) File.Delete(CachePath);
                File.Move(tmp, CachePath);
            }
            catch { }
        }

        public static QpRecommendResult TopMixed(QpRecommendResult all, int perHorizon)
        {
            QpRecommendResult r = new QpRecommendResult();
            if (all == null) return r;
            r.updatedAt = all.updatedAt; r.source = all.source; r.notes.AddRange(all.notes);
            List<QpRecommendItem> shortList = new List<QpRecommendItem>();
            List<QpRecommendItem> longList = new List<QpRecommendItem>();
            foreach (QpRecommendItem it in all.items) { if (it.horizon == "长线") longList.Add(it); else shortList.Add(it); }
            shortList.Sort(delegate(QpRecommendItem a, QpRecommendItem b) { return b.score.CompareTo(a.score); });
            longList.Sort(delegate(QpRecommendItem a, QpRecommendItem b) { return b.score.CompareTo(a.score); });
            for (int i = 0; i < shortList.Count && i < perHorizon; i++) r.items.Add(shortList[i]);
            for (int i = 0; i < longList.Count && i < perHorizon; i++) r.items.Add(longList[i]);
            return r;
        }

        static string FindCandidate(string keyword, string horizon, HashSet<string> held)
        {
            try
            {
                string url = "https://fundsuggest.eastmoney.com/FundSearch/api/FundSearchAPI.ashx?m=1&key=" + Uri.EscapeDataString(keyword);
                string txt = Api.GetText(url, Encoding.UTF8, "https://fund.eastmoney.com/");
                Dictionary<string, object> root = Api.ParseJson(txt);
                object datasObj;
                if (root == null || !root.TryGetValue("Datas", out datasObj) || datasObj == null) return "";
                IEnumerable en = datasObj as IEnumerable;
                if (en == null) return "";
                bool wantA = horizon == "长线" || keyword.EndsWith("A", StringComparison.OrdinalIgnoreCase);
                bool wantC = keyword.EndsWith("C", StringComparison.OrdinalIgnoreCase);
                string fallback = "";
                foreach (object item in en)
                {
                    Dictionary<string, object> d = AsDict(item);
                    if (d == null) continue;
                    string code = Str(d, "CODE").Trim();
                    string name = Str(d, "NAME").Trim();
                    if (code.Length != 6) continue;
                    char c0 = code[0];
                    if (c0 == '5' || c0 == '6' || c0 == '9') continue; // 场内ETF/LOF，不是场外申赎代码
                    if (held.Contains(code)) continue;
                    if (name.IndexOf("美元", StringComparison.Ordinal) >= 0) continue;
                    if (name.IndexOf("C类", StringComparison.Ordinal) >= 0) continue;
                    bool nameOk = name.IndexOf("联接") >= 0 || name.IndexOf("ETF") >= 0;
                    if (!nameOk) continue;
                    bool classOk = (wantC && (name.EndsWith("C", StringComparison.OrdinalIgnoreCase) || name.EndsWith("C)", StringComparison.OrdinalIgnoreCase) || name.IndexOf("C类", StringComparison.OrdinalIgnoreCase) >= 0))
                        || (wantA && (name.EndsWith("A", StringComparison.OrdinalIgnoreCase) || name.IndexOf("A)", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("A类", StringComparison.OrdinalIgnoreCase) >= 0));
                    if (classOk) return code + "|" + name;
                    if (fallback.Length == 0) fallback = code + "|" + name;
                }
                return fallback;
            }
            catch { return ""; }
        }

        static List<Bar> FetchNavBars(string code, out string purchaseStatus)
        {
            purchaseStatus = "";
            List<Bar> bars = new List<Bar>();
            try
            {
                // Eastmoney endpoint returns fixed 20 rows per page (pageSize is ignored); paginate up to 14 pages (~280 NAVs).
                List<Bar> tmp = new List<Bar>();
                for (int page = 1; page <= 14; page++)
                {
                    string url = "https://api.fund.eastmoney.com/f10/lsjz?fundCode=" + code + "&pageIndex=" + page + "&pageSize=20";
                    string txt = Api.GetText(url, Encoding.UTF8, "https://fundf10.eastmoney.com/");
                    Dictionary<string, object> root = Api.ParseJson(txt);
                    Dictionary<string, object> data = root == null || !root.ContainsKey("Data") ? null : AsDict(root["Data"]);
                    if (data == null) { if (purchaseStatus.Length == 0) purchaseStatus = "NODATA len=" + (txt == null ? -1 : txt.Length) + ":" + (txt == null ? "" : txt.Substring(0, Math.Min(50, txt.Length))); break; }
                    object listObj;
                    if (!data.TryGetValue("LSJZList", out listObj) || listObj == null) break;
                    IEnumerable en = listObj as IEnumerable;
                    if (en == null) break;
                    int pageCount = 0;
                    foreach (object item in en)
                    {
                        Dictionary<string, object> d = AsDict(item);
                        if (d == null) continue;
                        double nav = ToD(d.ContainsKey("DWJZ") ? d["DWJZ"] : null);
                        if (double.IsNaN(nav) || nav <= 0) continue;
                        Bar b = new Bar();
                        b.date = Str(d, "FSRQ").Trim();
                        b.close = nav; b.open = nav; b.high = nav; b.low = nav;
                        double pct = ToD(d.ContainsKey("JZZZL") ? d["JZZZL"] : null);
                        b.pct = double.IsNaN(pct) ? 0 : pct;
                        b.volume = 0;
                        tmp.Add(b);
                        pageCount++;
                        if (purchaseStatus.Length == 0) purchaseStatus = Str(d, "SGZT").Trim();
                    }
                    if (pageCount < 15) break;
                    Thread.Sleep(35);
                }
                tmp.Reverse();
                bars = tmp;
            }
            catch (Exception ex) { purchaseStatus = "ERR " + ex.Message; }
            return bars;
        }

        static double PeriodReturn(List<Bar> bars, int n)
        {
            if (bars == null || bars.Count <= n) return double.NaN;
            double a = bars[bars.Count - 1 - n].close, b = bars[bars.Count - 1].close;
            return a > 0 ? (b / a - 1.0) * 100.0 : double.NaN;
        }

        static double MaxDrawdownPct(List<Bar> bars, int lookback)
        {
            if (bars == null || bars.Count < 2) return double.NaN;
            int start = Math.Max(0, bars.Count - lookback);
            double peak = 0, maxDd = 0;
            for (int i = start; i < bars.Count; i++)
            {
                if (bars[i].close > peak) peak = bars[i].close;
                if (peak > 0) { double dd = (bars[i].close / peak - 1.0) * 100.0; if (dd < maxDd) maxDd = dd; }
            }
            return maxDd;
        }

        static double AnnualVolPct(List<Bar> bars, int lookback)
        {
            if (bars == null || bars.Count < 10) return double.NaN;
            int start = Math.Max(1, bars.Count - lookback);
            double sum = 0, sum2 = 0; int n = 0;
            for (int i = start; i < bars.Count; i++)
            {
                double prev = bars[i - 1].close, cur = bars[i].close;
                if (prev <= 0) continue;
                double r = cur / prev - 1.0;
                sum += r; sum2 += r * r; n++;
            }
            if (n < 5) return double.NaN;
            double mean = sum / n;
            double var = Math.Max(0, sum2 / n - mean * mean);
            return Math.Sqrt(var) * Math.Sqrt(250.0) * 100.0;
        }

        static double Clamp(double v, double lo, double hi) { return Math.Max(lo, Math.Min(hi, v)); }

        static QpRecommendItem BuildItem(string code, string name, string company, Theme th, List<Bar> bars, out string error)
        {
            error = "";
            if (bars == null || bars.Count < 60) { error = "净值历史不足60根"; return null; }
            TechSnapshot t = Quant.Analyze(bars, null);
            if (!t.ok) { error = t.error; return null; }
            double d5 = PeriodReturn(bars, 5), d20 = PeriodReturn(bars, 20), d60 = PeriodReturn(bars, 60), d120 = PeriodReturn(bars, 120), d250 = PeriodReturn(bars, 250);
            double dd = MaxDrawdownPct(bars, 120), vol = AnnualVolPct(bars, 120);
            double ma60Prev = double.NaN;
            if (bars.Count >= 65)
            {
                double s = 0; for (int i = bars.Count - 66; i < bars.Count - 6; i++) s += bars[i].close;
                ma60Prev = s / 60.0;
            }
            double shortScore = 30.0;
            shortScore += t.score * 0.40;                                   // 技术评分 0-40
            shortScore += Clamp(50.0 + (double.IsNaN(d20) ? 0 : d20) * 4.0, 0, 100) * 0.15; // 20日动量
            shortScore += t.close > t.ma20 ? 8 : 0;
            shortScore += (!double.IsNaN(t.ma60) && t.close > t.ma60) ? 7 : 0;
            shortScore += t.macdHist > 0 ? 6 : 0;
            shortScore += (!double.IsNaN(t.rsi14) && t.rsi14 >= 45 && t.rsi14 <= 70) ? 4 : 0;
            shortScore = Clamp(shortScore, 0, 100);
            if (t.action == "技术转弱" || t.action == "回撤提示") { shortScore = Math.Min(shortScore, 45); }
            if (!double.IsNaN(t.rsi14) && t.rsi14 > 78) { shortScore = Math.Min(shortScore, 58); }

            double longScore = 20.0;
            bool above60 = !double.IsNaN(t.ma60) && t.close > t.ma60;
            bool ma60Up = !double.IsNaN(ma60Prev) && t.ma60 >= ma60Prev * 0.998;
            if (above60) longScore += 15;
            if (ma60Up) longScore += 15;
            if (!double.IsNaN(d120) && d120 > 0) longScore += 15;
            if (!double.IsNaN(d250) && d250 > 0) longScore += 10;
            if (!double.IsNaN(dd))
            {
                if (dd >= -15) longScore += 10;
                else if (dd >= -25) longScore += 5;
            }
            if (!double.IsNaN(vol))
            {
                if (vol <= 15) longScore += 12;
                else if (vol <= 25) longScore += 8;
                else if (vol <= 35) longScore += 3;
            }
            if (!double.IsNaN(d120) && d120 > 0 && !double.IsNaN(vol) && vol > 0)
                longScore += Clamp(d120 / Math.Max(8.0, vol) * 6.0, 0, 10);
            if (th.kind == "bond") longScore += 4;
            longScore = Clamp(longScore, 0, 100);

            QpRecommendItem it = new QpRecommendItem();
            it.code = code; it.name = name; it.company = company; it.theme = th.label; it.horizon = th.horizon;
            it.nav = bars[bars.Count - 1].close; it.navDate = bars[bars.Count - 1].date;
            it.d5 = d5; it.d20 = d20; it.d60 = d60; it.d120 = d120; it.d250 = d250;
            it.maxDrawdown = dd; it.volatility = vol;
            it.updatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            if (th.horizon == "长线")
            {
                it.score = Math.Round(longScore, 1);
                if (longScore >= 68 && above60 && !double.IsNaN(d120) && d120 > 0) it.action = "长线配置";
                else if (longScore >= 52) it.action = "观察";
                else it.action = "回避";
            }
            else
            {
                it.score = Math.Round(shortScore, 1);
                bool trendOk = t.close > t.ma20 && t.macdHist > 0 && (double.IsNaN(t.rsi14) || t.rsi14 <= 75);
                if (shortScore >= 70 && trendOk) it.action = "关注";
                else if (shortScore >= 52) it.action = "观察";
                else it.action = "回避";
            }
            it.purchaseStatus = "";
            it.reason = (above60 ? "站上MA60" : "低于MA60") + " · " + (t.close > t.ma20 ? "站上MA20" : "低于MA20")
                + " · 20日" + PctText(d20) + " · 120日" + PctText(d120)
                + " · 回撤" + (double.IsNaN(dd) ? "—" : dd.ToString("F1", CultureInfo.InvariantCulture) + "%")
                + " · 波动" + (double.IsNaN(vol) ? "—" : vol.ToString("F0", CultureInfo.InvariantCulture) + "%");
            it.riskNote = th.horizon == "短线" ? "短线波段：仅观察分位/趋势，严守止损；不追高" : "长线配置：分批、控制单只≤25%与行业簇≤35%";
            it.riskNote = it.riskNote + "；非持仓推荐，软件不自动下单";
            return it;
        }

        static string PctText(double v)
        {
            if (double.IsNaN(v)) return "—";
            return (v >= 0 ? "+" : "") + v.ToString("F1", CultureInfo.InvariantCulture) + "%";
        }

        public static QpRecommendResult Refresh(PortfolioData data, bool force)
        {
            QpRecommendResult cached = LoadCache();
            if (!force && CacheFresh(cached, 6)) return cached;
            QpRecommendResult res = new QpRecommendResult();
            res.updatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            res.source = "东方财富公开基金搜索 + 基金历史净值；本地量化评分（短线趋势/长线配置）";
            HashSet<string> held = new HashSet<string>();
            if (data != null && data.funds != null)
                foreach (PortfolioFund f in data.funds) if (f != null && !string.IsNullOrEmpty(f.code)) held.Add(f.code);
            HashSet<string> seen = new HashSet<string>();
            foreach (Theme th in Themes())
            {
                try
                {
                    string cand = FindCandidate(th.keyword, th.horizon, held);
                    if (string.IsNullOrEmpty(cand)) { res.notes.Add(th.label + "：未找到场外联接基金"); continue; }
                    string[] parts = cand.Split('|');
                    if (parts.Length < 2) continue;
                    string code = parts[0], name = parts[1];
                    if (seen.Contains(code) || held.Contains(code)) continue;
                    seen.Add(code);
                    string status;
                    List<Bar> bars = FetchNavBars(code, out status);
                    string err;
                    QpRecommendItem it = BuildItem(code, name, "", th, bars, out err);
                    if (it == null) { res.notes.Add(th.label + " " + code + "：数据不足（" + err + "；bars=" + (bars == null ? 0 : bars.Count) + " " + status + "）"); continue; }
                    it.purchaseStatus = status;
                    if (!string.IsNullOrEmpty(status) && status.IndexOf("暂停", StringComparison.Ordinal) >= 0)
                    {
                        it.action = "回避";
                        it.reason = "当前申购状态：" + status + "｜" + it.reason;
                        it.score = Math.Min(it.score, 45);
                    }
                    else if (!string.IsNullOrEmpty(status)) it.riskNote = "申购状态：" + status + "｜" + it.riskNote;
                    res.items.Add(it);
                }
                catch (Exception ex) { res.notes.Add(th.label + "：" + ex.Message); }
            }
            if (res.items.Count == 0 && cached != null && cached.items != null && cached.items.Count > 0)
            {
                cached.notes.Add("本次网络刷新失败，沿用缓存数据（" + cached.updatedAt + "）");
                return cached;
            }
            res.notes.Add("数据来自公开接口，存在延迟；推荐仅为量化观察清单，不构成投资建议，交易请在销售平台本人确认");
            SaveCache(res);
            return res;
        }
    }
}
