using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace QuantPivot
{
    // ======================= v4.2 第一批：验证与复盘 2.0（策略守护 + 错题本） =======================
    // 只读研究：多段 walk-forward、0.6×中位+0.4×最差稳健分、最小交易数 fail-closed、
    // 参数漂移、冠军邻域高原、健康/观察/退役三态；退役只标记不删除、不自动调权。

    class QpStrategyParams
    {
        public int a;
        public int b;
        public bool macd;
    }

    class QpStrategySegResult
    {
        public double retPct = double.NaN;
        public double maxDrawdownPct = double.NaN;
        public int trades;
    }

    class QpStrategyGuardRow
    {
        public string strategy = "";
        public string state = "观察";
        public string reason = "";
        public string paramsText = "";
        public string drift = "";
        public string neighborhood = "";
        public int folds;
        public int trades;
        public double robustScore = double.NaN;
        public double medianScore = double.NaN;
        public double worstScore = double.NaN;
        public double avgIs = double.NaN;
        public double avgOos = double.NaN;
        public double degradation = double.NaN;
        public double plateau = double.NaN;
        public List<string> foldDetails = new List<string>();
    }

    class QpStrategyGuardReport
    {
        public string schemaVersion = "qp.strategyguard.v1";
        public string generatedAt = "";
        public int bars;
        public string rangeStart = "";
        public string rangeEnd = "";
        public string source = "";
        public int minTrades = 4;
        public string summary = "";
        public List<QpStrategyGuardRow> items = new List<QpStrategyGuardRow>();
        public List<string> notes = new List<string>();
    }

    static class QpStrategyGuardService
    {
        const double FeeRate = 0.0025; // 双边各 0.25%，保守费用
        const int MinTrades = 4;

        static string F(double v, int digits)
        {
            return double.IsNaN(v) || double.IsInfinity(v) ? "—" : v.ToString("F" + digits, CultureInfo.InvariantCulture);
        }

        static string P(double v)
        {
            return double.IsNaN(v) || double.IsInfinity(v) ? "—" : (v >= 0 ? "+" : "") + v.ToString("F2", CultureInfo.InvariantCulture) + "%";
        }

        static string ParamText(string strategy, QpStrategyParams p)
        {
            if (p == null) return "—";
            if (strategy == "20日突破") return "回看" + p.a + "日 / 退出MA" + p.b;
            if (strategy == "回踩均线") return "趋势MA" + p.a + " / 回踩MA" + p.b;
            return "慢线MA" + p.a + (p.macd ? " / MACD过滤开" : " / MACD过滤关");
        }

        static bool SameParams(QpStrategyParams x, QpStrategyParams y)
        {
            if (x == null || y == null) return false;
            return x.a == y.a && x.b == y.b && x.macd == y.macd;
        }

        static List<QpStrategyParams> Grid(string strategy)
        {
            List<QpStrategyParams> g = new List<QpStrategyParams>();
            if (strategy == "20日突破")
            {
                int[] lb = new int[] { 15, 20, 25, 30 };
                int[] ex = new int[] { 5, 10, 15 };
                foreach (int a in lb) foreach (int b in ex) { QpStrategyParams p = new QpStrategyParams(); p.a = a; p.b = b; p.macd = false; g.Add(p); }
            }
            else if (strategy == "回踩均线")
            {
                int[] tr = new int[] { 20, 30, 40 };
                int[] pu = new int[] { 5, 10, 15 };
                foreach (int a in tr) foreach (int b in pu) { QpStrategyParams p = new QpStrategyParams(); p.a = a; p.b = b; p.macd = false; g.Add(p); }
            }
            else
            {
                int[] sl = new int[] { 15, 20, 25, 30 };
                bool[] mc = new bool[] { true, false };
                foreach (int a in sl) foreach (bool m in mc) { QpStrategyParams p = new QpStrategyParams(); p.a = a; p.b = 0; p.macd = m; g.Add(p); }
            }
            return g;
        }

        static double[] Closes(List<Bar> bars)
        {
            double[] c = new double[bars.Count];
            for (int i = 0; i < bars.Count; i++) c[i] = bars[i] == null ? 0 : bars[i].close;
            return c;
        }

        // 在 [start,end) 上按“昨日收盘信号、今日收盘成交”执行，指标只使用 <= 信号日的数据，避免未来函数。
        static QpStrategySegResult RunSegment(List<Bar> bars, int start, int end, string strategy, QpStrategyParams p, int lookback, out double[] closes)
        {
            QpStrategySegResult r = new QpStrategySegResult();
            closes = null;
            if (bars == null || bars.Count == 0 || start < 0 || end > bars.Count || end - start < 2) return r;
            closes = Closes(bars);
            double[] slow = strategy == "20日突破" ? null : Quant.SMA(closes, Math.Max(2, p.a));
            double[] fast = strategy == "回踩均线" ? Quant.SMA(closes, Math.Max(2, p.b)) : (strategy == "20日突破" ? Quant.SMA(closes, Math.Max(2, p.b)) : null);
            double[] dif = null, dea = null, hist = null;
            if (strategy == "趋势波段" && p.macd) Quant.MACD(bars, out dif, out dea, out hist);
            double cash = 1.0, shares = 0.0; int trades = 0;
            List<double> eq = new List<double>();
            int from = Math.Max(start, 61);
            for (int i = 0; i < end; i++)
            {
                if (i >= from)
                {
                    int j = i - 1;
                    bool buy = false, sell = false;
                    if (strategy == "20日突破")
                    {
                        if (j - lookback >= 0)
                        {
                            double hh = double.MinValue;
                            for (int x = j - lookback; x < j; x++) if (bars[x].high > hh) hh = bars[x].high;
                            buy = closes[j] > hh;
                            sell = fast != null && closes[j] < fast[j];
                        }
                    }
                    else if (strategy == "回踩均线")
                    {
                        if (slow != null && fast != null)
                        {
                            buy = closes[j] > slow[j] && bars[j].low <= fast[j] * 1.005 && closes[j] >= fast[j];
                            sell = closes[j] < slow[j];
                        }
                    }
                    else
                    {
                        if (slow != null)
                        {
                            bool mOk = !p.macd || (hist != null && hist[j] > 0);
                            bool mPrevOk = !p.macd || (hist != null && hist[j - 1] > 0);
                            bool wasOk = j - 1 >= 0 && closes[j - 1] > slow[j - 1] && mPrevOk;
                            buy = closes[j] > slow[j] && mOk && !wasOk;
                            sell = closes[j] < slow[j] || (p.macd && hist != null && hist[j] < 0);
                        }
                    }
                    if (shares <= 0 && buy && closes[i] > 0)
                    {
                        double net = cash * (1.0 - FeeRate);
                        shares = net / closes[i]; cash = 0; trades++;
                    }
                    else if (shares > 0 && sell && closes[i] > 0)
                    {
                        cash = shares * closes[i] * (1.0 - FeeRate); shares = 0; trades++;
                    }
                }
                double val = shares > 0 ? shares * closes[i] : cash;
                eq.Add(val);
            }
            if (eq.Count == 0) return r;
            r.retPct = (eq[eq.Count - 1] - 1.0) * 100.0;
            r.maxDrawdownPct = Quant.MaxDrawdown(eq) * 100.0;
            r.trades = trades;
            return r;
        }

        static double Median(List<double> values)
        {
            if (values == null || values.Count == 0) return double.NaN;
            List<double> a = new List<double>(values);
            a.Sort();
            int n = a.Count;
            return n % 2 == 1 ? a[n / 2] : (a[n / 2 - 1] + a[n / 2]) / 2.0;
        }

        static QpStrategyGuardRow EvalOne(List<Bar> bars, string strategy, DateTime now, out List<string> notes)
        {
            notes = new List<string>();
            QpStrategyGuardRow row = new QpStrategyGuardRow();
            row.strategy = strategy;
            List<QpStrategyParams> grid = Grid(strategy);
            int n = bars == null ? 0 : bars.Count;
            if (n < 240)
            {
                row.state = "观察"; row.reason = "K线不足 " + n + " 根（需≥240）；fail-closed，仅观察";
                return row;
            }
            int testLen = Math.Max(20, n / 8);
            int cap = Math.Max(20, (n - 160) / 4);
            if (testLen > cap) testLen = cap;
            if (testLen < 20) { row.state = "观察"; row.reason = "可切分样本不足；fail-closed，仅观察"; return row; }
            int folds = 4;
            row.folds = folds;
            List<double> oosReturns = new List<double>();
            double sumIs = 0, sumOos = 0;
            int totalTrades = 0;
            QpStrategyParams lastChamp = null; QpStrategyParams prevChamp = null;
            int driftCount = 0;
            List<int> driftFolds = new List<int>();
            for (int fi = 0; fi < folds; fi++)
            {
                int testEnd = n - (folds - 1 - fi) * testLen;
                int testStart = testEnd - testLen;
                if (testStart < 60) { notes.Add("fold" + (fi + 1) + " 样本不足，跳过"); continue; }
                QpStrategyParams best = null; double bestRet = double.MinValue, bestDd = double.MaxValue; int bestTrades = 0;
                foreach (QpStrategyParams p in grid)
                {
                    int lb = strategy == "20日突破" ? p.a : 20;
                    double[] cl;
                    QpStrategySegResult tr = RunSegment(bars, 0, testStart, strategy, p, lb, out cl);
                    if (double.IsNaN(tr.retPct)) continue;
                    bool better = tr.retPct > bestRet + 0.01 || (Math.Abs(tr.retPct - bestRet) <= 0.01 && tr.maxDrawdownPct < bestDd);
                    if (best == null || better) { best = p; bestRet = tr.retPct; bestDd = tr.maxDrawdownPct; bestTrades = tr.trades; }
                }
                if (best == null) continue;
                int blb = strategy == "20日突破" ? best.a : 20;
                double[] dummy;
                QpStrategySegResult oos = RunSegment(bars, testStart, testEnd, strategy, best, blb, out dummy);
                if (double.IsNaN(oos.retPct)) continue;
                oosReturns.Add(oos.retPct); sumIs += bestRet; sumOos += oos.retPct; totalTrades += oos.trades;
                if (prevChamp != null && !SameParams(prevChamp, best)) { driftCount++; driftFolds.Add(fi + 1); }
                prevChamp = best; lastChamp = best;
                row.foldDetails.Add("fold" + (fi + 1) + " 训练[" + (testStart > 0 ? 0 : 0) + "," + testStart + ")→测试[" + testStart + "," + testEnd + ") 冠军 " + ParamText(strategy, best)
                    + " · 样本内 " + P(bestRet) + " · 样本外 " + P(oos.retPct) + " · 测试交易 " + oos.trades);
            }
            if (oosReturns.Count == 0 || lastChamp == null)
            {
                row.state = "观察"; row.reason = "无有效 walk-forward 分段；fail-closed，仅观察";
                return row;
            }
            row.trades = totalTrades;
            row.avgIs = sumIs / oosReturns.Count; row.avgOos = sumOos / oosReturns.Count;
            row.degradation = row.avgOos - row.avgIs;
            row.medianScore = Median(oosReturns);
            row.worstScore = double.MaxValue;
            foreach (double v in oosReturns) if (v < row.worstScore) row.worstScore = v;
            row.robustScore = 0.6 * row.medianScore + 0.4 * row.worstScore;
            row.paramsText = ParamText(strategy, lastChamp);
            if (driftCount == 0) row.drift = "冠军参数稳定（无漂移）";
            else
            {
                List<string> ds = new List<string>();
                foreach (int df in driftFolds) ds.Add("fold" + df);
                row.drift = "参数漂移 " + driftCount + " 次（" + string.Join("、", ds.ToArray()) + "）；仅记录，不自动调参";
            }

            // 冠军邻域高原：在最后一个 fold 的训练段上，看冠军相邻参数中有多少仍保持正收益且≥冠军 70%。
            int lastTestEnd = n - (folds - 1 - 0) * testLen; // 只为计算最后一个训练窗口（fold N 的 testStart = n - testLen）
            int lastTestStart = n - testLen;
            double champScore = double.NaN; int neighTotal = 0, neighGood = 0;
            if (lastTestStart >= 60)
            {
                int lb0 = strategy == "20日突破" ? lastChamp.a : 20;
                double[] cl0;
                champScore = RunSegment(bars, 0, lastTestStart, strategy, lastChamp, lb0, out cl0).retPct;
                foreach (QpStrategyParams q in grid)
                {
                    if (SameParams(q, lastChamp)) continue;
                    neighTotal++;
                    int lb = strategy == "20日突破" ? q.a : 20;
                    double[] cl;
                    double r = RunSegment(bars, 0, lastTestStart, strategy, q, lb, out cl).retPct;
                    if (!double.IsNaN(r) && r > 0 && !double.IsNaN(champScore) && r >= champScore * 0.7) neighGood++;
                }
            }
            row.plateau = neighTotal > 0 ? (double)neighGood / neighTotal : double.NaN;
            row.neighborhood = neighTotal > 0 ? ("邻域高原 " + (row.plateau * 100.0).ToString("F0", CultureInfo.InvariantCulture) + "%（" + neighGood + "/" + neighTotal + " 个邻居≥冠军70%）") : "邻域样本不足";

            if (totalTrades < MinTrades)
            {
                row.state = "观察";
                row.reason = "样本不足：OOS 交易 " + totalTrades + " < " + MinTrades + "（fail-closed，不升级健康）";
            }
            else if (row.robustScore < -4.0 || row.worstScore < -10.0 || row.degradation < -12.0)
            {
                row.state = "退役";
                row.reason = "稳健分 " + P(row.robustScore) + " / 最差段 " + P(row.worstScore) + " / 退化 " + P(row.degradation) + " 触发退役阈值（只标记，不删除、不自动调权）";
            }
            else if (row.robustScore > 0 && row.degradation >= -6.0 && row.worstScore >= -6.0 && (row.plateau >= 0.5 || totalTrades >= 8))
            {
                row.state = "健康";
                row.reason = "稳健分为正、样本外退化可控、交易数≥" + MinTrades;
            }
            else
            {
                row.state = "观察";
                row.reason = "稳健性/退化/高原/交易数尚未同时达标，继续观察";
            }
            return row;
        }

        public static QpStrategyGuardReport EvaluateAll(List<Bar> bars, DateTime now, string source)
        {
            QpStrategyGuardReport r = new QpStrategyGuardReport();
            r.generatedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            r.bars = bars == null ? 0 : bars.Count;
            r.source = source ?? "";
            r.minTrades = MinTrades;
            if (bars != null && bars.Count > 0)
            {
                r.rangeStart = bars[0].date ?? "";
                r.rangeEnd = bars[bars.Count - 1].date ?? "";
            }
            string[] strategies = new string[] { "趋势波段", "20日突破", "回踩均线" };
            foreach (string s in strategies)
            {
                List<string> notes;
                QpStrategyGuardRow row = EvalOne(bars, s, now, out notes);
                r.items.Add(row);
                foreach (string n in notes) r.notes.Add(s + "：" + n);
            }
            int healthy = 0, watch = 0, retired = 0;
            foreach (QpStrategyGuardRow row in r.items)
            {
                if (row.state == "健康") healthy++;
                else if (row.state == "退役") retired++;
                else watch++;
            }
            r.summary = "策略守护：" + healthy + " 健康 / " + watch + " 观察 / " + retired + " 退役 · 样本 " + r.bars + " 根 K 线";
            return r;
        }

        public static string BuildText(QpStrategyGuardReport r)
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("枢机 · 验证与复盘 2.0（v4.2）");
            if (r == null) { b.AppendLine("尚未评估"); return b.ToString(); }
            b.AppendLine("生成时间：" + r.generatedAt);
            b.AppendLine("样本：" + r.source + " · " + r.bars + " 根（" + (string.IsNullOrEmpty(r.rangeStart) ? "—" : r.rangeStart) + " ~ " + (string.IsNullOrEmpty(r.rangeEnd) ? "—" : r.rangeEnd) + "）");
            b.AppendLine("方法：4 段滚动/锚定 walk-forward（前段选参→后段样本外），0.6×中位 + 0.4×最差稳健分；最小交易数 " + r.minTrades + "，不足按 fail-closed 仅观察。");
            b.AppendLine("说明：研究用规则镜像，只做稳健性体检；不自动改策略、不调权重、不删除退役策略、不生成交易信号。");
            b.AppendLine();
            b.AppendLine("【一、策略守护（健康 / 观察 / 退役）】");
            if (r.items == null || r.items.Count == 0) b.AppendLine("  无评估结果");
            else
            {
                foreach (QpStrategyGuardRow row in r.items)
                {
                    if (row == null) continue;
                    b.AppendLine("● " + row.strategy + "：[" + row.state + "] " + row.reason);
                    b.AppendLine("  参数：" + (string.IsNullOrEmpty(row.paramsText) ? "—" : row.paramsText) + "　OOS 交易：" + row.trades + "　" + row.drift);
                    b.AppendLine("  稳健分：" + P(row.robustScore) + "（中位 " + P(row.medianScore) + " · 最差 " + P(row.worstScore) + "）　样本内均值 " + P(row.avgIs) + " → 样本外均值 " + P(row.avgOos) + "（退化 " + P(row.degradation) + "）");
                    b.AppendLine("  " + row.neighborhood);
                    if (row.foldDetails != null)
                        foreach (string fd in row.foldDetails) b.AppendLine("    · " + fd);
                }
            }
            if (r.notes != null && r.notes.Count > 0)
            {
                b.AppendLine();
                b.AppendLine("分段备注：");
                foreach (string n in r.notes) b.AppendLine("  · " + n);
            }
            return b.ToString();
        }
    }

    class QpMistakeRecord
    {
        public string date = "";
        public string code = "";
        public string name = "";
        public string side = "";
        public string type = "";
        public string strategyType = "";
        public string stopKind = "";
        public string gate = "";
        public string blockReason = "";
        public string reasonTag = "";
        public double amount;
        public bool executed;
        public bool shadow;
        public string actualTradeDate = "";
        public double actualAmount;
        public string actualNote = "";
        public double ret20Pct = double.NaN;
        public double outcome20Pct = double.NaN;
        public bool evaluated;
        public bool effective;
        public string outcomeText = "待观察";
    }

    class QpMistakeStat
    {
        public string tag = "";
        public int total;
        public int executed;
        public int evaluated;
        public int wins;
        public double winRate = double.NaN;
        public double avgOutcomePct = double.NaN;
        public string verdict = "";
    }

    class QpMistakeBookReport
    {
        public string schemaVersion = "qp.mistakebook.v1";
        public string generatedAt = "";
        public int ledgerRecords;
        public int selectedRecords;
        public int executedOrders;
        public int matchedTrades;
        public int shadowOrders;
        public int evaluated;
        public string summary = "";
        public List<QpMistakeRecord> records = new List<QpMistakeRecord>();
        public List<QpMistakeStat> stats = new List<QpMistakeStat>();
        public List<string> notes = new List<string>();
    }

    static class QpReviewBookService
    {
        public static string Dir { get { return Path.Combine(Store.DataRoot, "reviewbook"); } }
        public static string LatestPath { get { return Path.Combine(Dir, "latest.json"); } }
        public static string LatestTextPath { get { return Path.Combine(Dir, "latest.txt"); } }

        static string F(double v, int digits)
        {
            return double.IsNaN(v) || double.IsInfinity(v) ? "—" : v.ToString("F" + digits, CultureInfo.InvariantCulture);
        }

        static string P(double v)
        {
            return double.IsNaN(v) || double.IsInfinity(v) ? "—" : (v >= 0 ? "+" : "") + v.ToString("F2", CultureInfo.InvariantCulture) + "%";
        }

        static int FindBaseIndex(KlineSeries ks, string date)
        {
            if (ks == null || ks.bars == null) return -1;
            for (int i = 0; i < ks.bars.Count; i++) if (string.CompareOrdinal(ks.bars[i].date ?? "", date ?? "") >= 0) return i;
            return -1;
        }

        static double ForwardReturn(KlineSeries ks, string date, int horizon)
        {
            int i = FindBaseIndex(ks, date);
            if (i < 0 || i + horizon >= ks.bars.Count) return double.NaN;
            double b = ks.bars[i].close, e = ks.bars[i + horizon].close;
            if (b <= 0 || e <= 0) return double.NaN;
            return (e / b - 1.0) * 100.0;
        }

        static string Classify(PlanOrder o)
        {
            if (o == null) return "未知";
            if (o.side == "sell")
            {
                string k = (o.stopKind ?? "").ToLowerInvariant();
                if (k == "takeprofit") return "卖出·止盈";
                if (k == "trailing") return "卖出·移动止盈";
                if (k == "timestop") return "卖出·时间止损";
                if (k == "atrstop" || k == "stop") return "卖出·止损";
                return "卖出·再平衡";
            }
            if (o.type == "short") return "买入·短线";
            string role = QpStopMatrix.NormalizeRole(o.strategyType);
            if (role == "core") return "买入·核心补仓";
            if (role == "value") return "买入·价值补仓";
            return "买入·趋势/再平衡";
        }

        static KlineSeries SeriesFor(PortfolioData pf, string code, Dictionary<string, KlineSeries> cache)
        {
            KlineSeries ks;
            if (cache.TryGetValue(code, out ks)) return ks;
            ks = null;
            try
            {
                PortfolioFund f = pf == null ? null : PortfolioStore.FindFund(pf, code);
                if (f != null)
                {
                    string m, c, label;
                    if (KlineService.ResolveFundProxy(f, out m, out c, out label)) ks = KlineService.LoadCached(m, c, "day");
                }
            }
            catch { ks = null; }
            cache[code] = ks;
            return ks;
        }

        public static QpMistakeBookReport Build(PortfolioData pf, DateTime now, bool save)
        {
            return BuildFrom(pf, QpPlanLedger.LoadRecords(), now, save);
        }

        public static QpMistakeBookReport BuildFrom(PortfolioData pf, List<QpLedgerRecord> all, DateTime now, bool save)
        {
            QpMistakeBookReport r = new QpMistakeBookReport();
            r.generatedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            if (all == null) all = new List<QpLedgerRecord>();
            r.ledgerRecords = all.Count;
            Dictionary<string, QpLedgerRecord> latest = new Dictionary<string, QpLedgerRecord>();
            foreach (QpLedgerRecord rec in all)
            {
                if (rec == null || string.IsNullOrEmpty(rec.date)) continue;
                QpLedgerRecord old;
                if (!latest.TryGetValue(rec.date, out old) || rec.revision >= old.revision) latest[rec.date] = rec;
            }
            List<QpLedgerRecord> recs = new List<QpLedgerRecord>(latest.Values);
            recs.Sort(delegate(QpLedgerRecord a, QpLedgerRecord b) { return string.CompareOrdinal(a.date ?? "", b.date ?? ""); });
            r.selectedRecords = recs.Count;
            if (r.selectedRecords == 0)
            {
                r.summary = "错题本：暂无操作单修订账本（0 笔）；样本不足，仅观察";
                if (save) Save(r, BuildText(r));
                return r;
            }

            HashSet<TradeRecord> used = new HashSet<TradeRecord>();
            List<TradeRecord> planTrades = new List<TradeRecord>();
            if (pf != null && pf.trades != null)
            {
                foreach (TradeRecord t in pf.trades)
                    if (t != null && !string.IsNullOrEmpty(t.note) && t.note.IndexOf("计划", StringComparison.Ordinal) >= 0) planTrades.Add(t);
            }
            Dictionary<string, KlineSeries> cache = new Dictionary<string, KlineSeries>();

            foreach (QpLedgerRecord rec in recs)
            {
                if (rec.orders != null)
                {
                    foreach (PlanOrder o in rec.orders)
                    {
                        if (o == null || o.status != "ok") continue;
                        QpMistakeRecord m = new QpMistakeRecord();
                        m.date = rec.date ?? ""; m.code = o.code ?? ""; m.name = o.name ?? "";
                        m.side = o.side ?? ""; m.type = o.type ?? ""; m.strategyType = o.strategyType ?? ""; m.stopKind = o.stopKind ?? "";
                        m.amount = (double)o.amount; m.reasonTag = Classify(o);
                        TradeRecord match = null;
                        foreach (TradeRecord t in planTrades)
                        {
                            if (used.Contains(t) || t.code != m.code || t.date != m.date) continue;
                            string tt = PortfolioStore.NormalizeTradeType(t.type);
                            bool sideOk = (m.side == "buy" && tt == "buy") || (m.side == "sell" && tt == "sell");
                            if (!sideOk) continue;
                            match = t; break;
                        }
                        if (match != null)
                        {
                            used.Add(match); m.executed = true; m.actualTradeDate = match.date ?? ""; m.actualAmount = match.amount; m.actualNote = match.note ?? "";
                            r.matchedTrades++;
                        }
                        r.executedOrders++;
                        KlineSeries ks = SeriesFor(pf, m.code, cache);
                        double ret20 = ForwardReturn(ks, m.date, 20);
                        m.ret20Pct = ret20;
                        if (!double.IsNaN(ret20))
                        {
                            double sign = m.side == "sell" ? -1.0 : 1.0;
                            m.outcome20Pct = sign * ret20 - 0.30; // 保守扣 0.30% 双边费用/滑点
                            m.evaluated = true; m.effective = m.outcome20Pct > 0;
                            string eff = m.side == "sell" ? "避损/减亏" : "盈利";
                            m.outcomeText = (m.effective ? ("有效（20日" + eff + " " + P(m.outcome20Pct) + "）") : ("无效（20日 " + P(m.outcome20Pct) + "）"));
                            if (!m.executed) m.outcomeText = "未回填实际成交；" + (m.evaluated ? ("参考20日 " + P(m.outcome20Pct)) : "待观察");
                        }
                        else m.outcomeText = m.executed ? "待观察（缺20日缓存K线）" : "未回填实际成交（待观察）";
                        r.records.Add(m);
                        if (m.evaluated) r.evaluated++;
                    }
                }
                if (rec.blockedOrders != null)
                {
                    foreach (PlanOrder o in rec.blockedOrders)
                    {
                        if (o == null || o.side != "buy") continue;
                        QpMistakeRecord m = new QpMistakeRecord();
                        m.date = rec.date ?? ""; m.code = o.code ?? ""; m.name = o.name ?? "";
                        m.side = o.side ?? ""; m.type = o.type ?? ""; m.strategyType = o.strategyType ?? ""; m.stopKind = o.stopKind ?? "";
                        m.gate = o.gate ?? ""; m.blockReason = o.blockReason ?? ""; m.amount = (double)o.amount;
                        m.shadow = true; m.executed = false; m.reasonTag = "拦截·" + (string.IsNullOrEmpty(m.gate) ? "GATE" : m.gate);
                        KlineSeries ks = SeriesFor(pf, m.code, cache);
                        double ret20 = ForwardReturn(ks, m.date, 20);
                        m.ret20Pct = ret20; m.outcome20Pct = ret20;
                        if (!double.IsNaN(ret20))
                        {
                            m.evaluated = true; m.effective = ret20 <= 2.0;
                            m.outcomeText = ret20 > 2.0 ? ("拦截后20日 " + P(ret20) + "（疑似误拦，仅观察）") : ("拦截有效（20日 " + P(ret20) + "）");
                            r.evaluated++;
                        }
                        else m.outcomeText = "待观察（缺20日缓存K线）";
                        r.shadowOrders++;
                        r.records.Add(m);
                    }
                }
            }

            // 按原因标签汇总（仅统计有20日结果的记录；未回填或样本不足只观察）
            Dictionary<string, QpMistakeStat> map = new Dictionary<string, QpMistakeStat>();
            foreach (QpMistakeRecord m in r.records)
            {
                QpMistakeStat st;
                if (!map.TryGetValue(m.reasonTag, out st)) { st = new QpMistakeStat(); st.tag = m.reasonTag; map[m.reasonTag] = st; }
                st.total++;
                if (m.executed) st.executed++;
                if (!m.evaluated) continue;
                st.evaluated++;
                if (m.effective) st.wins++;
                st.avgOutcomePct += double.IsNaN(m.outcome20Pct) ? 0 : m.outcome20Pct;
            }
            foreach (QpMistakeStat st in map.Values)
            {
                if (st.evaluated > 0)
                {
                    st.winRate = (double)st.wins / st.evaluated;
                    st.avgOutcomePct /= st.evaluated;
                }
                if (st.evaluated < 5) st.verdict = "样本不足（仅观察）";
                else if (st.winRate >= 0.55) st.verdict = "偏有效";
                else if (st.winRate <= 0.40) st.verdict = "需复盘（考虑收紧/复核）";
                else st.verdict = "中性观察";
                r.stats.Add(st);
            }
            r.stats.Sort(delegate(QpMistakeStat a, QpMistakeStat b)
            {
                int c = b.evaluated.CompareTo(a.evaluated);
                if (c != 0) return c;
                return string.CompareOrdinal(a.tag, b.tag);
            });
            r.summary = "错题本：账本 " + r.ledgerRecords + " 条 → 按日取最新 " + r.selectedRecords + " 个交易日；计划单 " + r.executedOrders + " 笔（匹配计划备注流水 " + r.matchedTrades + " 笔），拦截影子 " + r.shadowOrders + " 笔，可评估 " + r.evaluated + " 笔";
            if (r.matchedTrades < r.executedOrders) r.notes.Add("部分计划单未在流水备注中找到「计划」标记的成交；未回填实际成交的按参考结果标注，不伪造已执行。");
            if (r.evaluated < 5) r.notes.Add("可评估样本 <5 笔：所有标签只观察，不自动调权、不改规则。");
            r.notes.Add("口径：实际交易按同日期、同基金、同方向且备注含「计划」的流水匹配（操作单页「已执行」会带出计划前缀备注）；20日结果使用本地缓存代理K线，净结果保守扣 0.30%。");
            if (save) Save(r, BuildText(r));
            return r;
        }

        static void Save(QpMistakeBookReport r, string text)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                string json = Api.Serialize(r);
                json = Regex.Replace(json, @"(?<=[:,\[])\s*(?:NaN|-?Infinity)(?=\s*[,}\]])", "null");
                string tmp = LatestPath + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(LatestPath)) File.Delete(LatestPath);
                File.Move(tmp, LatestPath);
                File.WriteAllText(LatestTextPath, text, new UTF8Encoding(false));
            }
            catch { }
        }

        public static string BuildText(QpMistakeBookReport r)
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("【二、错题本（操作单 → 实际结果回填）】");
            if (r == null) { b.AppendLine("  尚未生成"); return b.ToString(); }
            b.AppendLine("  " + r.summary);
            if (r.stats != null && r.stats.Count > 0)
            {
                b.AppendLine("  按原因标签汇总（只读；样本不足只观察，不自动调权）：");
                foreach (QpMistakeStat st in r.stats)
                {
                    if (st == null) continue;
                    b.AppendLine("  · " + st.tag + "：评估 " + st.evaluated + " · 有效 " + st.wins + "（胜率 " + (double.IsNaN(st.winRate) ? "—" : (st.winRate * 100).ToString("F0", CultureInfo.InvariantCulture) + "%") + "）· 平均20日 " + P(st.avgOutcomePct) + " · " + st.verdict);
                }
            }
            if (r.records != null && r.records.Count > 0)
            {
                b.AppendLine("  最近记录（最多 12 条）：");
                int start = Math.Max(0, r.records.Count - 12);
                for (int i = start; i < r.records.Count; i++)
                {
                    QpMistakeRecord m = r.records[i];
                    if (m == null) continue;
                    b.AppendLine("  · " + m.date + " " + m.code + " " + m.name + " " + (m.side == "buy" ? "买入" : "卖出") + " ¥" + m.amount.ToString("N2", CultureInfo.InvariantCulture)
                        + " · " + m.reasonTag + " · " + (m.shadow ? "拦截影子" : (m.executed ? "已回填实际成交" : "未回填成交")) + " · " + m.outcomeText);
                    if (!string.IsNullOrEmpty(m.actualNote)) b.AppendLine("      实际流水备注：" + m.actualNote);
                }
            }
            if (r.notes != null) foreach (string n in r.notes) b.AppendLine("  注：" + n);
            return b.ToString();
        }
    }

    static class QpV42CenterService
    {
        static string D(double v, int digits)
        {
            return double.IsNaN(v) || double.IsInfinity(v) ? "—" : v.ToString("F" + digits, CultureInfo.InvariantCulture);
        }

        static List<Bar> LoadBenchBars(out string source)
        {
            source = "本地缓存 sh000300";
            KlineSeries ks = null;
            try { ks = KlineService.LoadCached("sh", "000300", "day"); } catch { }
            if (ks != null && ks.ok && ks.bars != null && ks.bars.Count >= 240) return ks.bars;
            try
            {
                KlineSeries ks2 = QpFactorResearchService.LoadDayBars("sh", "000300");
                if (ks2 != null && ks2.bars != null && ks2.bars.Count >= 240) { source = "因子研究缓存 sh000300"; return ks2.bars; }
                if (ks2 != null && ks2.bars != null && ks2.bars.Count > (ks == null || ks.bars == null ? 0 : ks.bars.Count)) { source = "因子研究缓存 sh000300"; return ks2.bars; }
            }
            catch { }
            if (ks != null && ks.bars != null) return ks.bars;
            return new List<Bar>();
        }

        public static string BuildCenterText(AppConfig cfg, QuoteSnapshot snap, PortfolioState st, PortfolioData pf, PlanConfig pcfg, PlanResult pr)
        {
            DateTime now = DateTime.Now;
            StringBuilder b = new StringBuilder();
            b.AppendLine("枢机 · 证据卡与验证（v4.2）");
            b.AppendLine("生成时间：" + now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            b.AppendLine("定位：只读聚合与研究报告；不改真实账本、不改操作单、不改风控权重、不自动交易。");
            b.AppendLine();
            b.AppendLine("【一、今日订单证据卡 3.0】");
            List<QpEvidenceCard> cards = QpEvidenceService.BuildTodayCards(pr, cfg, snap, st, pf, pcfg, now, true);
            if (pr == null) b.AppendLine("  操作单尚未生成");
            else if (cards.Count == 0) b.AppendLine("  今日无可执行操作单；未通过区 " + (pr.blockedOrders == null ? 0 : pr.blockedOrders.Count) + " 笔");
            else
            {
                foreach (QpEvidenceCard c in cards)
                {
                    if (c == null) continue;
                    b.AppendLine("  " + (c.side == "buy" ? "买入" : "卖出") + " " + c.code + " " + c.name + " ¥" + c.amount.ToString("N2", CultureInfo.InvariantCulture)
                        + " · " + (c.evidenceComplete ? "证据齐全" : "证据不全") + " · " + c.qualityLevel + " " + c.qualityScore + " 分 · 计划SHA " + (c.planFingerprint.Length >= 12 ? c.planFingerprint.Substring(0, 12) : c.planFingerprint));
                    b.AppendLine("    结论：" + c.verdict);
                    if (!string.IsNullOrEmpty(c.snapshots)) b.AppendLine("    快照：" + c.snapshots);
                    if (c.riskItems.Count > 0) b.AppendLine("    风险：" + string.Join("；", c.riskItems.ToArray()));
                    if (c.missingItems.Count > 0) b.AppendLine("    缺失：" + string.Join("；", c.missingItems.ToArray()));
                    b.AppendLine("    证据文件：data\\evidence\\cards\\" + c.tradeDate + "\\" + c.cardId + ".json");
                }
                if (pr.blockedOrders != null && pr.blockedOrders.Count > 0)
                    b.AppendLine("  未通过区：" + pr.blockedOrders.Count + " 笔（未通过闸门，不生成执行证据卡；详见操作页与数据质量中心）");
            }
            b.AppendLine();
            b.AppendLine("【一之二、推荐基金证据（非操作单）】");
            QpRecommendEvidenceDoc rd = QpEvidenceService.BuildRecommendEvidence(snap, now, true);
            if (rd == null || rd.items == null || rd.items.Count == 0) b.AppendLine("  " + (rd == null ? "无推荐证据" : rd.note));
            else
            {
                foreach (QpRecommendEvidence e in rd.items)
                {
                    if (e == null) continue;
                    b.AppendLine("  " + e.code + " " + e.name + " · " + e.horizon + " · 分 " + D(e.score, 1) + " · " + e.action + " · 质量 " + (string.IsNullOrEmpty(e.qualityLevel) ? "—" : e.qualityLevel) + " " + e.qualityScore + " · " + e.verdict);
                    if (!string.IsNullOrEmpty(e.reason)) b.AppendLine("    理由：" + e.reason + (string.IsNullOrEmpty(e.riskNote) ? "" : "；风险：" + e.riskNote));
                }
                b.AppendLine("  " + rd.note);
                b.AppendLine("  证据文件：data\\evidence\\recommend-latest.json");
            }
            b.AppendLine();
            b.AppendLine("【二、策略守护（健康 / 观察 / 退役）】");
            string src;
            List<Bar> bars = LoadBenchBars(out src);
            QpStrategyGuardReport sg = QpStrategyGuardService.EvaluateAll(bars, now, src);
            b.AppendLine("  " + sg.summary);
            b.AppendLine("  方法：4 段 walk-forward，0.6×中位 + 0.4×最差；最小交易数 " + sg.minTrades + "（不足 fail-closed 仅观察）；退役只标记不删除、不自动调权。");
            foreach (QpStrategyGuardRow row in sg.items)
            {
                if (row == null) continue;
                b.AppendLine("  ● " + row.strategy + "：[" + row.state + "] " + row.reason);
                b.AppendLine("    稳健分 " + (double.IsNaN(row.robustScore) ? "—" : (row.robustScore >= 0 ? "+" : "") + D(row.robustScore, 2) + "%") + "（中位 " + (double.IsNaN(row.medianScore) ? "—" : D(row.medianScore, 2) + "%") + " · 最差 " + (double.IsNaN(row.worstScore) ? "—" : D(row.worstScore, 2) + "%") + "）· 退化 " + (double.IsNaN(row.degradation) ? "—" : D(row.degradation, 2) + "%") + " · OOS交易 " + row.trades);
                if (!string.IsNullOrEmpty(row.paramsText)) b.AppendLine("    " + row.paramsText + " · " + row.drift + " · " + row.neighborhood);
            }
            if (sg.notes != null && sg.notes.Count > 0) foreach (string n in sg.notes) b.AppendLine("  备注：" + n);
            b.AppendLine();
            QpMistakeBookReport mb = QpReviewBookService.Build(pf, now, true);
            b.AppendLine(QpReviewBookService.BuildText(mb).TrimEnd());
            b.AppendLine();
            b.AppendLine("口径与边界：证据卡只引用当时可见数据与闸门结果；策略守护为研究镜像回测，不生成操作信号；错题本不自动修改规则或权重。");
            return b.ToString();
        }
    }
}
