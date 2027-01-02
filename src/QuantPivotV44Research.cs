using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Reflection;
using System.Collections;

namespace QuantPivot
{
    // ======================= v4.4 P0/P1：策略/因子/过拟合稳健性（只读研究） =======================

    class QpUniverseEnsureResult
    {
        public int universeTotal;
        public int loaded;
        public int missing;
        public bool networkTried;
        public List<string> missingList = new List<string>();
        public string Summary()
        {
            return "研究池缓存 " + loaded + "/" + universeTotal + " 只可用" + (networkTried ? "（已尝试补拉缺失缓存）" : "（仅本地缓存）") + (missing > 0 ? "，缺失 " + missing + " 只（不补造）" : "");
        }
    }

    static class QpFactorUniverseService
    {
        public static QpUniverseEnsureResult EnsureCache(bool allowNetwork)
        {
            QpUniverseEnsureResult r = new QpUniverseEnsureResult();
            r.universeTotal = QpFactorResearchService.UniverseCount;
            r.networkTried = allowNetwork;
            for (int i = 0; i < r.universeTotal; i++)
            {
                string market, code, name, category;
                QpFactorResearchService.UniverseAt(i, out market, out code, out name, out category);
                KlineSeries ks = null;
                try { ks = QpFactorResearchService.LoadDayBars(market, code); } catch { }
                bool ok = ks != null && ks.ok && ks.bars != null && ks.bars.Count >= 130;
                if (!ok && allowNetwork)
                {
                    try
                    {
                        string kind = (code.StartsWith("000") || code.StartsWith("399")) ? "index" : "etf";
                        ks = KlineService.LoadOrFetch(market, code, kind, "day", KlineService.MaxHistoryBars, false);
                        ok = ks != null && ks.ok && ks.bars != null && ks.bars.Count >= 130;
                    }
                    catch { ok = false; }
                }
                if (ok) r.loaded++;
                else { r.missing++; r.missingList.Add(market + code + " " + name); }
            }
            return r;
        }
    }

    // ---------- 过拟合/统计工具 ----------
    class QpBootstrapCI
    {
        public int samples;
        public int blockLen;
        public double annLow = double.NaN, annMedian = double.NaN, annHigh = double.NaN;
        public double sharpeLow = double.NaN, sharpeMedian = double.NaN, sharpeHigh = double.NaN;
    }

    static class QpV44Math
    {
        public static bool Finite(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }

        public static double Mean(List<double> a)
        {
            if (a == null || a.Count == 0) return double.NaN;
            double s = 0; for (int i = 0; i < a.Count; i++) s += a[i];
            return s / a.Count;
        }

        public static double Std(List<double> a)
        {
            if (a == null || a.Count < 2) return double.NaN;
            double m = Mean(a), s = 0;
            for (int i = 0; i < a.Count; i++) { double d = a[i] - m; s += d * d; }
            return Math.Sqrt(s / (a.Count - 1));
        }

        public static double Median(List<double> a)
        {
            if (a == null || a.Count == 0) return double.NaN;
            List<double> s = new List<double>(a);
            s.Sort();
            int n = s.Count;
            return n % 2 == 1 ? s[n / 2] : (s[n / 2 - 1] + s[n / 2]) / 2.0;
        }

        public static double Quantile(List<double> a, double q)
        {
            if (a == null || a.Count == 0) return double.NaN;
            List<double> s = new List<double>(a);
            s.Sort();
            if (s.Count == 1) return s[0];
            double pos = (s.Count - 1) * q;
            int lo = (int)Math.Floor(pos), hi = (int)Math.Ceiling(pos);
            if (lo == hi) return s[lo];
            return s[lo] + (s[hi] - s[lo]) * (pos - lo);
        }

        public static double NormalCdf(double x)
        {
            if (double.IsNaN(x)) return double.NaN;
            return 0.5 * (1.0 + Erf(x / Math.Sqrt(2.0)));
        }

        // Abramowitz-Stegun 7.1.26 erf 近似（误差 < 1.5e-7）
        static double Erf(double x)
        {
            double sign = x < 0 ? -1.0 : 1.0;
            x = Math.Abs(x);
            double t = 1.0 / (1.0 + 0.3275911 * x);
            double y = 1.0 - (((((1.061405429 * t - 1.453152027) * t) + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t * Math.Exp(-x * x);
            return sign * y;
        }

        // Acklam 逆正态近似（相对误差 < 1.15e-9）
        public static double InverseNormalCdf(double p)
        {
            if (double.IsNaN(p)) return double.NaN;
            if (p <= 0) return double.NegativeInfinity;
            if (p >= 1) return double.PositiveInfinity;
            double[] a = new double[] { -3.969683028665376e+01, 2.209460984245205e+02, -2.759285104469687e+02, 1.383577518672690e+02, -3.066479806614716e+01, 2.506628277459239e+00 };
            double[] b = new double[] { -5.447609879822406e+01, 1.615858368580409e+02, -1.556989798598866e+02, 6.680131188771972e+01, -1.328068155288572e+01 };
            double[] cc = new double[] { -7.784894002430293e-03, -3.223964580411365e-01, -2.400758277161838e+00, -2.549732539343734e+00, 4.374664141464968e+00, 2.938163982698783e+00 };
            double[] d = new double[] { 7.784695709041462e-03, 3.224671290700398e-01, 2.445134137142996e+00, 3.754408661907416e+00 };
            double plow = 0.02425, phigh = 1 - plow;
            if (p < plow)
            {
                double q = Math.Sqrt(-2 * Math.Log(p));
                return (((((cc[0] * q + cc[1]) * q + cc[2]) * q + cc[3]) * q + cc[4]) * q + cc[5]) / ((((d[0] * q + d[1]) * q + d[2]) * q + d[3]) * q + 1);
            }
            if (p <= phigh)
            {
                double q = p - 0.5, r = q * q;
                return (((((a[0] * r + a[1]) * r + a[2]) * r + a[3]) * r + a[4]) * r + a[5]) * q / (((((b[0] * r + b[1]) * r + b[2]) * r + b[3]) * r + b[4]) * r + 1);
            }
            double q2 = Math.Sqrt(-2 * Math.Log(1 - p));
            return -(((((cc[0] * q2 + cc[1]) * q2 + cc[2]) * q2 + cc[3]) * q2 + cc[4]) * q2 + cc[5]) / ((((d[0] * q2 + d[1]) * q2 + d[2]) * q2 + d[3]) * q2 + 1);
        }

        public static List<double> ReturnsFromEquity(List<double> eq)
        {
            List<double> rets = new List<double>();
            if (eq == null) return rets;
            for (int i = 1; i < eq.Count; i++) if (eq[i - 1] > 1e-12) rets.Add(eq[i] / eq[i - 1] - 1.0);
            return rets;
        }

        public static double SharpePerPeriod(List<double> r)
        {
            if (r == null || r.Count < 3) return double.NaN;
            double sd = Std(r);
            if (!Finite(sd) || sd < 1e-12) return double.NaN;
            return Mean(r) / sd;
        }

        public static double AnnualReturnPct(List<double> r)
        {
            if (r == null || r.Count == 0) return double.NaN;
            double v = 1.0;
            for (int i = 0; i < r.Count; i++) v *= (1.0 + r[i]);
            if (v <= 0) return -100.0;
            return (Math.Pow(v, 252.0 / r.Count) - 1.0) * 100.0;
        }

        // Deflated Sharpe Ratio（Bailey & Lopez de Prado）：考虑试验次数后的真实 Sharpe 概率
        public static double DeflatedSharpeRatio(List<double> returns, int trials, double trialSrVariance)
        {
            if (returns == null || returns.Count < 20) return double.NaN;
            double sd = Std(returns);
            if (!Finite(sd) || sd < 1e-12) return double.NaN;
            int n = returns.Count;
            double mean = Mean(returns);
            double sr = mean / sd;
            double m2 = 0, m3 = 0, m4 = 0;
            for (int i = 0; i < n; i++)
            {
                double d = returns[i] - mean;
                m2 += d * d; m3 += d * d * d; m4 += d * d * d * d;
            }
            m2 /= n; m3 /= n; m4 /= n;
            if (m2 < 1e-18) return double.NaN;
            double skew = m3 / Math.Pow(m2, 1.5);
            double kurt = m4 / (m2 * m2);
            double nTrials = Math.Max(1, trials);
            double varSr = trialSrVariance;
            if (!Finite(varSr) || varSr <= 1e-12) varSr = (1.0 + 0.5 * sr * sr) / Math.Max(2, n - 1);
            double expMax = 0.0;
            if (nTrials > 1.0)
            {
                const double Euler = 0.5772156649015329;
                double z1 = InverseNormalCdf(1.0 - 1.0 / nTrials);
                double z2 = InverseNormalCdf(1.0 - 1.0 / (nTrials * Math.E));
                expMax = Math.Sqrt(varSr) * ((1.0 - Euler) * z1 + Euler * z2);
            }
            double denom = 1.0 - skew * sr + ((kurt - 1.0) / 4.0) * sr * sr;
            if (!Finite(denom) || denom <= 1e-12) denom = 1e-12;
            double z = ((sr - expMax) * Math.Sqrt(n - 1.0)) / Math.Sqrt(denom);
            double dsr = NormalCdf(z);
            if (dsr < 0) dsr = 0;
            if (dsr > 1) dsr = 1;
            return dsr;
        }

        // 确定性块状 bootstrap（固定种子，结果可复现）
        public static QpBootstrapCI BootstrapCI(List<double> returns, int blockLen, int samples, uint seed)
        {
            QpBootstrapCI ci = new QpBootstrapCI();
            ci.samples = samples; ci.blockLen = blockLen;
            if (returns == null || returns.Count < 30) return ci;
            if (blockLen < 1) blockLen = 10;
            int n = returns.Count;
            uint st = seed == 0 ? 2463534242u : seed;
            List<double> anns = new List<double>(), shs = new List<double>();
            for (int s = 0; s < samples; s++)
            {
                List<double> path = new List<double>();
                while (path.Count < n)
                {
                    st ^= st << 13; st ^= st >> 17; st ^= st << 5;
                    int start = (int)(st % (uint)Math.Max(1, n - blockLen + 1));
                    for (int k = 0; k < blockLen && path.Count < n; k++) path.Add(returns[start + k]);
                }
                anns.Add(AnnualReturnPct(path));
                shs.Add(SharpePerPeriod(path) * Math.Sqrt(252.0));
            }
            ci.annLow = Quantile(anns, 0.025); ci.annMedian = Quantile(anns, 0.5); ci.annHigh = Quantile(anns, 0.975);
            ci.sharpeLow = Quantile(shs, 0.025); ci.sharpeMedian = Quantile(shs, 0.5); ci.sharpeHigh = Quantile(shs, 0.975);
            return ci;
        }

        // CSCV：组合对称交叉验证估计 PBO（回测过拟合概率）
        public static double CscvPbo(List<List<double>> strategyReturns, int blocks, out int combos, out int strategies)
        {
            combos = 0; strategies = strategyReturns == null ? 0 : strategyReturns.Count;
            if (strategyReturns == null || strategyReturns.Count < 2) return double.NaN;
            int minLen = int.MaxValue;
            foreach (List<double> l in strategyReturns) if (l != null && l.Count > 0 && l.Count < minLen) minLen = l.Count;
            if (minLen < 40) return double.NaN;
            int s = blocks;
            if (s < 4) s = 4;
            if (s % 2 == 1) s++;
            if (s > 10) s = 10;
            if (minLen < s * 4) s = Math.Max(4, (minLen / 4) / 2 * 2);
            if (s < 4) return double.NaN;
            if (s % 2 == 1) s--;
            int half = s / 2;
            List<List<int>> combosList = new List<List<int>>();
            BuildCombinations(s, half, 0, new List<int>(), combosList);
            combos = combosList.Count;
            if (combos == 0) return double.NaN;
            int overfit = 0;
            int nStrat = strategyReturns.Count;
            int segLen = minLen / s;
            for (int ci = 0; ci < combosList.Count; ci++)
            {
                HashSet<int> isBlocks = new HashSet<int>();
                foreach (int b in combosList[ci]) isBlocks.Add(b);
                double[] isPerf = new double[nStrat];
                double[] oosPerf = new double[nStrat];
                for (int si = 0; si < nStrat; si++)
                {
                    List<double> r = strategyReturns[si];
                    List<double> isRet = new List<double>(), oosRet = new List<double>();
                    for (int b = 0; b < s; b++)
                    {
                        int start = b * segLen;
                        for (int k = 0; k < segLen; k++)
                        {
                            if (isBlocks.Contains(b)) isRet.Add(r[start + k]); else oosRet.Add(r[start + k]);
                        }
                    }
                    isPerf[si] = CompositePerf(isRet);
                    oosPerf[si] = CompositePerf(oosRet);
                }
                int bestIs = 0;
                for (int si = 1; si < nStrat; si++) if (isPerf[si] > isPerf[bestIs]) bestIs = si;
                int rankOos = 0;
                for (int si = 0; si < nStrat; si++) if (oosPerf[si] < oosPerf[bestIs]) rankOos++;
                // IS 最优策略在 OOS 落到中位数以下 ≈ 过拟合
                if (rankOos < nStrat / 2) overfit++;
            }
            return (double)overfit / combos;
        }

        static void BuildCombinations(int n, int k, int start, List<int> cur, List<List<int>> all)
        {
            if (cur.Count == k) { all.Add(new List<int>(cur)); return; }
            for (int i = start; i <= n - (k - cur.Count); i++)
            {
                cur.Add(i); BuildCombinations(n, k, i + 1, cur, all); cur.RemoveAt(cur.Count - 1);
            }
        }

        static double CompositePerf(List<double> r)
        {
            double sh = SharpePerPeriod(r);
            double ann = AnnualReturnPct(r);
            if (!Finite(sh)) return Finite(ann) ? ann / 100.0 : -999.0;
            return sh * 100.0 + (Finite(ann) ? ann / 100.0 : 0.0);
        }
    }

    // ---------- P1 因子预处理：去极值 / 排名标准化 / 行业-市值-Beta 中性化 ----------
    class QpFactorCluster
    {
        public string id = "";
        public string representative = "";
        public List<string> members = new List<string>();
        public List<string> highCorrPairs = new List<string>();
    }

    class QpIncrementalRow
    {
        public string factorId = "";
        public string name = "";
        public double residualIC = double.NaN;
        public double baseCompositeIC = double.NaN;
        public double plusCompositeIC = double.NaN;
        public double deltaCompositeIC = double.NaN;
        public bool incrementalValid;
    }

    class QpFactorDecision
    {
        public string factorId = "";
        public string name = "";
        public string state = "observe"; // candidate / observe
        public bool passed;
        public string reason = "";
        public double rankIC20 = double.NaN, nwT20 = double.NaN, fdrQ20 = double.NaN, oosIC20 = double.NaN, coverage20 = double.NaN;
        public double monotonicity20 = double.NaN, costSpread20 = double.NaN;
        public double residualIC = double.NaN, deltaCompositeIC = double.NaN;
        public string cluster = "";
    }

    class QpFactorV3Result
    {
        public QpFactorEvalReport raw;
        public QpFactorEvalReport neutralized;
        public List<QpFactorCluster> clusters = new List<QpFactorCluster>();
        public List<QpIncrementalRow> incremental = new List<QpIncrementalRow>();
        public List<QpFactorDecision> decisions = new List<QpFactorDecision>();
        public List<string> notes = new List<string>();
        public int redundantPairs;
    }

    static class QpFactorV3Service
    {
        static readonly string[] BaselineIds = new string[] { "ret_20", "ma60_trend", "vol_20", "rs_20", "macd_hist_norm" };

        static int IndexOf(double[] a, double v)
        {
            for (int i = 0; i < a.Length; i++) if (double.IsNaN(a[i]) && double.IsNaN(v)) return i;
            return -1;
        }

        static double[] RankStandardize(double[] vals, out int[] validIdx)
        {
            List<int> vi = new List<int>();
            for (int i = 0; i < vals.Length; i++) if (QpV44Math.Finite(vals[i])) vi.Add(i);
            validIdx = vi.ToArray();
            double[] outv = new double[vals.Length];
            for (int i = 0; i < outv.Length; i++) outv[i] = double.NaN;
            int n = vi.Count;
            if (n == 0) return outv;
            List<KeyValuePair<double, int>> pairs = new List<KeyValuePair<double, int>>();
            for (int i = 0; i < vi.Count; i++) pairs.Add(new KeyValuePair<double, int>(vals[vi[i]], vi[i]));
            pairs.Sort(delegate(KeyValuePair<double, int> a, KeyValuePair<double, int> b)
            {
                int c = a.Key.CompareTo(b.Key);
                return c != 0 ? c : a.Value.CompareTo(b.Value);
            });
            int idx = 0;
            while (idx < pairs.Count)
            {
                int j = idx;
                while (j + 1 < pairs.Count && Math.Abs(pairs[j + 1].Key - pairs[idx].Key) < 1e-12) j++;
                double rank = (idx + j) / 2.0; // 0-based 平均秩
                double z = n > 1 ? 2.0 * rank / (n - 1.0) - 1.0 : 0.0;
                for (int k = idx; k <= j; k++) outv[pairs[k].Value] = z;
                idx = j + 1;
            }
            return outv;
        }

        static double ResidualOLS(double y, double[] xRows, int p)
        {
            // y 与 xRows 都已中心化；p=控制变量个数
            if (p <= 0) return y;
            double[,] A = new double[p, p + 1];
            double[] x = new double[p];
            for (int r = 0; r < p; r++) x[r] = xRows[r];
            for (int i = 0; i < p; i++)
            {
                for (int j = 0; j < p; j++) A[i, j] = x[i] * x[j];
                A[i, i] += 1e-10;
                A[i, p] = x[i] * y;
            }
            // 高斯消元
            for (int col = 0; col < p; col++)
            {
                int piv = col;
                for (int r = col + 1; r < p; r++) if (Math.Abs(A[r, col]) > Math.Abs(A[piv, col])) piv = r;
                if (Math.Abs(A[piv, col]) < 1e-14) return y;
                if (piv != col) for (int c = col; c <= p; c++) { double tmp = A[col, c]; A[col, c] = A[piv, c]; A[piv, c] = tmp; }
                double d = A[col, col];
                for (int c = col; c <= p; c++) A[col, c] /= d;
                for (int r = 0; r < p; r++)
                {
                    if (r == col) continue;
                    double f = A[r, col];
                    if (Math.Abs(f) < 1e-18) continue;
                    for (int c = col; c <= p; c++) A[r, c] -= f * A[col, c];
                }
            }
            double fit = 0;
            for (int i = 0; i < p; i++) fit += A[i, p] * x[i];
            return y - fit;
        }

        public static QpFactorPanel PreprocessPanel(QpFactorPanel panel)
        {
            QpFactorPanel copy = new QpFactorPanel();
            if (panel == null) return copy;
            copy.symbols = new List<string>(panel.symbols);
            copy.startDate = panel.startDate; copy.endDate = panel.endDate; copy.tradingDays = panel.tradingDays;
            copy.filledDays = panel.filledDays; copy.source = panel.source + "｜中性化：MAD去极值+排名标准化+行业/市值/Beta中性";
            copy.universeTotal = panel.universeTotal; copy.universeLoaded = panel.universeLoaded;
            Dictionary<string, List<QpFactorPoint>> byDate = new Dictionary<string, List<QpFactorPoint>>();
            foreach (QpFactorPoint p in panel.points)
            {
                if (p == null) continue;
                QpFactorPoint np = new QpFactorPoint();
                np.date = p.date; np.code = p.code; np.name = p.name; np.industry = p.industry; np.regime = p.regime;
                np.close = p.close; np.beta60 = p.beta60; np.sizeProxy = p.sizeProxy;
                np.fwd1 = p.fwd1; np.fwd5 = p.fwd5; np.fwd10 = p.fwd10; np.fwd20 = p.fwd20; np.fwd60 = p.fwd60;
                np.values = new double[QpFactorResearchService.ResearchIds.Length];
                for (int f = 0; f < np.values.Length; f++) np.values[f] = double.NaN;
                copy.points.Add(np);
                List<QpFactorPoint> list;
                if (!byDate.TryGetValue(p.date ?? "", out list)) { list = new List<QpFactorPoint>(); byDate[p.date ?? ""] = list; }
                list.Add(np);
            }
            Dictionary<string, double> origMap = new Dictionary<string, double>();
            // 重新构建日期分组，直接用原 panel 与 copy 一一对应（同序）
            int count = Math.Min(panel.points.Count, copy.points.Count);
            Dictionary<string, List<int>> idxByDate = new Dictionary<string, List<int>>();
            for (int i = 0; i < count; i++)
            {
                string d = panel.points[i].date ?? "";
                List<int> l;
                if (!idxByDate.TryGetValue(d, out l)) { l = new List<int>(); idxByDate[d] = l; }
                l.Add(i);
            }
            foreach (KeyValuePair<string, List<int>> kv in idxByDate)
            {
                List<int> idxs = kv.Value;
                int n = idxs.Count;
                if (n < 3) continue;
                // 预处理控制变量 Beta/Size（截面内缺失用中位数填充后标准化）
                List<double> betas = new List<double>(), sizes = new List<double>();
                for (int ii = 0; ii < n; ii++) { double b = panel.points[idxs[ii]].beta60, sp = panel.points[idxs[ii]].sizeProxy; if (QpV44Math.Finite(b)) betas.Add(b); if (QpV44Math.Finite(sp)) sizes.Add(sp); }
                double mb = QpV44Math.Median(betas), ms = QpV44Math.Median(sizes);
                double[] betaArr = new double[n], sizeArr = new double[n];
                for (int ii = 0; ii < n; ii++)
                {
                    double b = panel.points[idxs[ii]].beta60, sp = panel.points[idxs[ii]].sizeProxy;
                    betaArr[ii] = QpV44Math.Finite(b) ? b : mb; sizeArr[ii] = QpV44Math.Finite(sp) ? sp : ms;
                }
                double betaMean = 0, sizeMean = 0; bool betaOk = betas.Count > 0, sizeOk = sizes.Count > 0;
                if (betaOk) { for (int i = 0; i < n; i++) betaMean += betaArr[i]; betaMean /= n; }
                if (sizeOk) { for (int i = 0; i < n; i++) sizeMean += sizeArr[i]; sizeMean /= n; }
                for (int f = 0; f < QpFactorResearchService.ResearchIds.Length; f++)
                {
                    double[] vals = new double[n];
                    for (int ii = 0; ii < n; ii++) { QpFactorPoint pt = panel.points[idxs[ii]]; vals[ii] = (f < pt.values.Length) ? pt.values[f] : double.NaN; }
                    List<double> validVals = new List<double>();
                    for (int ii = 0; ii < n; ii++) if (QpV44Math.Finite(vals[ii])) validVals.Add(vals[ii]);
                    if (validVals.Count < 3) continue;
                    double med = QpV44Math.Median(validVals);
                    List<double> dev = new List<double>();
                    for (int ii = 0; ii < validVals.Count; ii++) dev.Add(Math.Abs(validVals[ii] - med));
                    double mad = QpV44Math.Median(dev);
                    double hi = med + 3.0 * 1.4826 * mad, lo = med - 3.0 * 1.4826 * mad;
                    if (mad > 1e-12)
                    {
                        for (int ii = 0; ii < n; ii++) if (QpV44Math.Finite(vals[ii])) { if (vals[ii] > hi) vals[ii] = hi; else if (vals[ii] < lo) vals[ii] = lo; }
                    }
                    int[] validIdx;
                    double[] ranked = RankStandardize(vals, out validIdx);
                    // 行业去均值
                    Dictionary<string, double> indSum = new Dictionary<string, double>();
                    Dictionary<string, int> indCnt = new Dictionary<string, int>();
                    for (int ii = 0; ii < n; ii++)
                    {
                        if (!QpV44Math.Finite(ranked[ii])) continue;
                        string key = panel.points[idxs[ii]].industry ?? ""; if (key.Length == 0) key = "其他";
                        double sv; indSum.TryGetValue(key, out sv); indSum[key] = sv + ranked[ii];
                        int cv; indCnt.TryGetValue(key, out cv); indCnt[key] = cv + 1;
                    }
                    for (int ii = 0; ii < n; ii++)
                    {
                        if (!QpV44Math.Finite(ranked[ii])) continue;
                        string key = panel.points[idxs[ii]].industry ?? ""; if (key.Length == 0) key = "其他";
                        ranked[ii] -= indSum[key] / indCnt[key];
                    }
                    // 市场 Beta 与规模代理线性中性化（残差）
                    List<int> keep = new List<int>();
                    for (int ii = 0; ii < n; ii++) if (QpV44Math.Finite(ranked[ii])) keep.Add(ii);
                    if (keep.Count < 3) continue;
                    int kn = keep.Count;
                    double[] yv = new double[kn];
                    for (int kk = 0; kk < kn; kk++) yv[kk] = ranked[keep[kk]];
                    double my = 0; for (int kk = 0; kk < kn; kk++) my += yv[kk]; my /= kn;
                    for (int kk = 0; kk < kn; kk++) yv[kk] -= my;
                    List<double[]> cols = new List<double[]>();
                    bool useBeta = betaOk;
                    bool useSize = sizeOk;
                    if (useBeta)
                    {
                        double[] bc = new double[kn]; double mbc = 0;
                        for (int kk = 0; kk < kn; kk++) { bc[kk] = betaArr[keep[kk]]; mbc += bc[kk]; }
                        mbc /= kn; bool varOk = false;
                        for (int kk = 0; kk < kn; kk++) { bc[kk] -= mbc; if (Math.Abs(bc[kk]) > 1e-9) varOk = true; }
                        if (varOk) cols.Add(bc);
                    }
                    if (useSize)
                    {
                        double[] sc = new double[kn]; double msc = 0;
                        for (int kk = 0; kk < kn; kk++) { sc[kk] = sizeArr[keep[kk]]; msc += sc[kk]; }
                        msc /= kn; bool varOk = false;
                        for (int kk = 0; kk < kn; kk++) { sc[kk] = (sc[kk] - msc) * 100.0; if (Math.Abs(sc[kk]) > 1e-9) varOk = true; }
                        if (varOk) cols.Add(sc);
                    }
                    int p = cols.Count;
                    double[] coef = new double[0];
                    if (p > 0)
                    {
                        double[,] A = new double[p, p + 1];
                        for (int r = 0; r < p; r++)
                        {
                            for (int c = 0; c < p; c++)
                            {
                                double sm = 0; for (int kk = 0; kk < kn; kk++) sm += cols[r][kk] * cols[c][kk];
                                A[r, c] = sm;
                            }
                            A[r, r] += 1e-10;
                            double sy = 0; for (int kk = 0; kk < kn; kk++) sy += cols[r][kk] * yv[kk];
                            A[r, p] = sy;
                        }
                        for (int col = 0; col < p; col++)
                        {
                            int piv = col; for (int r = col + 1; r < p; r++) if (Math.Abs(A[r, col]) > Math.Abs(A[piv, col])) piv = r;
                            if (Math.Abs(A[piv, col]) < 1e-14) { A[piv, col] = 1e-10; }
                            if (piv != col) for (int c = col; c <= p; c++) { double tmp = A[col, c]; A[col, c] = A[piv, c]; A[piv, c] = tmp; }
                            double dv = A[col, col];
                            for (int c = col; c <= p; c++) A[col, c] /= dv;
                            for (int r = 0; r < p; r++)
                            {
                                if (r == col) continue;
                                double fac = A[r, col]; if (Math.Abs(fac) < 1e-18) continue;
                                for (int c = col; c <= p; c++) A[r, c] -= fac * A[col, c];
                            }
                        }
                        coef = new double[p];
                        for (int r = 0; r < p; r++) coef[r] = A[r, p];
                    }
                    for (int kk = 0; kk < kn; kk++)
                    {
                        double fit = 0;
                        for (int r = 0; r < p; r++) fit += coef[r] * cols[r][kk];
                        copy.points[idxs[keep[kk]]].values[f] = yv[kk] - fit;
                    }
                }
            }
            return copy;
        }

        static double AvgFactorCorrelation(QpFactorPanel panel, int f1, int f2)
        {
            Dictionary<string, List<QpFactorPoint>> byDate = new Dictionary<string, List<QpFactorPoint>>();
            foreach (QpFactorPoint p in panel.points)
            {
                List<QpFactorPoint> l;
                if (!byDate.TryGetValue(p.date ?? "", out l)) { l = new List<QpFactorPoint>(); byDate[p.date ?? ""] = l; }
                l.Add(p);
            }
            List<string> dates = new List<string>(byDate.Keys); dates.Sort(StringComparer.Ordinal);
            int step = Math.Max(1, dates.Count / 60);
            double sum = 0; int cnt = 0;
            for (int di = 0; di < dates.Count; di += step)
            {
                List<QpFactorPoint> day = byDate[dates[di]];
                List<double> a = new List<double>(), b = new List<double>();
                foreach (QpFactorPoint p in day)
                {
                    if (f1 < p.values.Length && f2 < p.values.Length && QpV44Math.Finite(p.values[f1]) && QpV44Math.Finite(p.values[f2]))
                    { a.Add(p.values[f1]); b.Add(p.values[f2]); }
                }
                if (a.Count < QpFactorResearchService.MinCrossSection) continue;
                double r = QpFactorMath.Spearman(a.ToArray(), b.ToArray());
                if (QpV44Math.Finite(r)) { sum += r; cnt++; }
            }
            return cnt > 0 ? sum / cnt : double.NaN;
        }

        static double FindStat20(QpFactorEvalReport r, string id)
        {
            if (r == null || r.factors == null) return double.NaN;
            foreach (QpFactorEvalRow row in r.factors)
            {
                if (row == null || row.id != id) continue;
                foreach (QpFactorHorizonStat st in row.stats) if (st != null && st.horizon == 20) return st.rankIC;
            }
            return double.NaN;
        }

        static double[] DailyCompositeIC(QpFactorPanel panel, List<int> factorIdx, bool addIdx, int addIdxValue)
        {
            // 返回 [baseIC, plusIC]
            Dictionary<string, List<QpFactorPoint>> byDate = new Dictionary<string, List<QpFactorPoint>>();
            foreach (QpFactorPoint p in panel.points)
            {
                List<QpFactorPoint> l;
                if (!byDate.TryGetValue(p.date ?? "", out l)) { l = new List<QpFactorPoint>(); byDate[p.date ?? ""] = l; }
                l.Add(p);
            }
            List<string> dates = new List<string>(byDate.Keys); dates.Sort(StringComparer.Ordinal);
            double baseSum = 0, plusSum = 0; int cnt = 0;
            foreach (string d in dates)
            {
                List<QpFactorPoint> day = byDate[d];
                List<double> baseScores = new List<double>(), plusScores = new List<double>(), fwds = new List<double>();
                foreach (QpFactorPoint p in day)
                {
                    if (!QpV44Math.Finite(p.fwd20)) continue;
                    double sum = 0; int k = 0; bool ok = true;
                    foreach (int idx in factorIdx)
                    {
                        if (idx >= p.values.Length || !QpV44Math.Finite(p.values[idx])) { ok = false; break; }
                        sum += p.values[idx]; k++;
                    }
                    if (!ok || k == 0) continue;
                    double baseScore = sum / k;
                    double plusScore = baseScore;
                    if (addIdx && addIdxValue >= 0 && addIdxValue < p.values.Length && QpV44Math.Finite(p.values[addIdxValue]))
                        plusScore = (sum + p.values[addIdxValue]) / (k + 1);
                    baseScores.Add(baseScore); plusScores.Add(plusScore); fwds.Add(p.fwd20);
                }
                if (baseScores.Count < QpFactorResearchService.MinCrossSection) continue;
                // 排名化后算 Spearman 等价于直接 Spearman
                double bic = QpFactorMath.Spearman(baseScores.ToArray(), fwds.ToArray());
                double pic = QpFactorMath.Spearman(plusScores.ToArray(), fwds.ToArray());
                if (QpV44Math.Finite(bic) && QpV44Math.Finite(pic)) { baseSum += bic; plusSum += pic; cnt++; }
            }
            return new double[] { cnt > 0 ? baseSum / cnt : double.NaN, cnt > 0 ? plusSum / cnt : double.NaN };
        }

        public static QpFactorV3Result Evaluate(QpFactorPanel panel)
        {
            QpFactorV3Result res = new QpFactorV3Result();
            res.raw = QpFactorResearchService.EvaluatePanel(panel);
            res.raw.universeTotal = panel.universeTotal; res.raw.universeLoaded = panel.universeLoaded;
            if (panel == null || panel.points.Count == 0) { res.notes.Add("面板为空，无法做稳健性预处理。"); return res; }
            QpFactorPanel neutral = PreprocessPanel(panel);
            res.neutralized = QpFactorResearchService.EvaluatePanel(neutral);
            res.neutralized.source = neutral.source;
            res.raw.universeTotal = panel.universeTotal; res.raw.universeLoaded = panel.universeLoaded;
            res.neutralized.universeTotal = panel.universeTotal; res.neutralized.universeLoaded = panel.universeLoaded;
            res.notes.Add("预处理：每日截面 MAD(3×1.48×MAD) 去极值 → 排名标准化到 [-1,1] → 行业去均值 → 对 60 日市场 Beta 与 20 日成交额对数（规模代理）做线性中性化，取残差。");
            res.notes.Add("局限：研究池为 ETF/指数代理，无真实市值与财务行业分类；规模用成交额代理，行业用研究池分类。");

            int nf = QpFactorResearchService.ResearchIds.Length;
            double[,] corr = new double[nf, nf];
            for (int i = 0; i < nf; i++) { corr[i, i] = 1.0; for (int j = i + 1; j < nf; j++) { corr[i, j] = AvgFactorCorrelation(panel, i, j); corr[j, i] = corr[i, j]; } }
            int[] parent = new int[nf];
            for (int i = 0; i < nf; i++) parent[i] = i;
            for (int i = 0; i < nf; i++)
            {
                for (int j = i + 1; j < nf; j++)
                {
                    if (QpV44Math.Finite(corr[i, j]) && Math.Abs(corr[i, j]) > 0.7)
                    {
                        res.redundantPairs++;
                        int ra = Find(parent, i), rb = Find(parent, j);
                        if (ra != rb) parent[ra] = rb;
                    }
                }
            }
            Dictionary<int, List<int>> groups = new Dictionary<int, List<int>>();
            for (int i = 0; i < nf; i++)
            {
                int root = Find(parent, i);
                List<int> g;
                if (!groups.TryGetValue(root, out g)) { g = new List<int>(); groups[root] = g; }
                g.Add(i);
            }
            int cidx = 1;
            foreach (KeyValuePair<int, List<int>> kv in groups)
            {
                QpFactorCluster cl = new QpFactorCluster();
                cl.id = "C" + (cidx++);
                double bestAbs = -1; int best = kv.Value[0];
                foreach (int idx in kv.Value)
                {
                    cl.members.Add(QpFactorResearchService.ResearchIds[idx]);
                    double ic = FindStat20(res.raw, QpFactorResearchService.ResearchIds[idx]);
                    if (QpV44Math.Finite(ic) && Math.Abs(ic) > bestAbs) { bestAbs = Math.Abs(ic); best = idx; }
                    for (int j = 0; j < nf; j++)
                    {
                        if (j <= idx) continue;
                        bool sameGroup = false;
                        foreach (int m in kv.Value) if (m == j) sameGroup = true;
                        if (sameGroup && QpV44Math.Finite(corr[idx, j]) && Math.Abs(corr[idx, j]) > 0.7)
                            cl.highCorrPairs.Add(QpFactorResearchService.ResearchIds[idx] + "~" + QpFactorResearchService.ResearchIds[j] + " r=" + corr[idx, j].ToString("F2", CultureInfo.InvariantCulture));
                    }
                }
                cl.representative = QpFactorResearchService.ResearchIds[best];
                res.clusters.Add(cl);
            }

            List<int> baselineIdx = new List<int>();
            foreach (string bid in BaselineIds)
            {
                for (int i = 0; i < nf; i++) if (QpFactorResearchService.ResearchIds[i] == bid) baselineIdx.Add(i);
            }
            Dictionary<string, string> clusterByFactor = new Dictionary<string, string>();
            foreach (QpFactorCluster cl in res.clusters) foreach (string mem in cl.members) clusterByFactor[mem] = cl.id;

            for (int fi = 0; fi < nf; fi++)
            {
                string fid = QpFactorResearchService.ResearchIds[fi];
                // 增量正交化：对现有评分/动量基线做截面 OLS 残差，再算残差 20 日 RankIC
                List<int> ctrl = new List<int>();
                foreach (int bi in baselineIdx) if (bi != fi) ctrl.Add(bi);
                double residualIC = ResidualIC20(panel, fi, ctrl);
                double[] comp = DailyCompositeIC(panel, baselineIdx, true, fi);
                double baseIC = comp[0], plusIC = comp[1];
                QpIncrementalRow inc = new QpIncrementalRow();
                inc.factorId = fid; inc.name = QpFactorResearchService.ResearchNames[fi];
                inc.residualIC = residualIC; inc.baseCompositeIC = baseIC; inc.plusCompositeIC = plusIC;
                if (QpV44Math.Finite(baseIC) && QpV44Math.Finite(plusIC)) inc.deltaCompositeIC = plusIC - baseIC;
                inc.incrementalValid = QpV44Math.Finite(residualIC) && residualIC > 0 && QpV44Math.Finite(inc.deltaCompositeIC) && inc.deltaCompositeIC >= 0;
                res.incremental.Add(inc);

                QpFactorHorizonStat st20 = Pick20(res.raw, fid);
                QpFactorDecision dec = new QpFactorDecision();
                dec.factorId = fid; dec.name = QpFactorResearchService.ResearchNames[fi];
                dec.cluster = clusterByFactor.ContainsKey(fid) ? clusterByFactor[fid] : "";
                dec.residualIC = residualIC; dec.deltaCompositeIC = inc.deltaCompositeIC;
                if (st20 != null)
                {
                    dec.rankIC20 = st20.rankIC; dec.nwT20 = st20.neweyWestT; dec.fdrQ20 = st20.fdrQ; dec.oosIC20 = st20.oosIC;
                    dec.coverage20 = st20.coverage; dec.monotonicity20 = st20.monotonicity; dec.costSpread20 = st20.costSpread;
                }
                List<string> fails = new List<string>();
                bool sig = st20 != null && QpV44Math.Finite(st20.neweyWestT) && Math.Abs(st20.neweyWestT) >= 1.96 && QpV44Math.Finite(st20.fdrQ) && st20.fdrQ <= 0.10;
                if (!sig) fails.Add("NW t/FDR 未达门槛");
                bool oosSame = st20 != null && QpV44Math.Finite(st20.rankIC) && QpV44Math.Finite(st20.oosIC) && st20.rankIC * st20.oosIC > 0 && Math.Abs(st20.oosIC) >= 0.005;
                if (!oosSame) fails.Add("样本外不同向");
                bool cov = st20 != null && QpV44Math.Finite(st20.coverage) && st20.coverage >= 0.60;
                if (!cov) fails.Add("覆盖率<60%");
                bool mono = st20 != null && QpV44Math.Finite(st20.monotonicity) && QpV44Math.Finite(st20.rankIC) && st20.monotonicity * st20.rankIC > 0 && Math.Abs(st20.monotonicity) >= 0.6;
                if (!mono) fails.Add("5层单调性不足");
                bool costOk = st20 != null && QpV44Math.Finite(st20.spread) && Math.Abs(st20.spread) > 0.60;
                if (!costOk) fails.Add("成本后多空不足");
                if (!inc.incrementalValid) fails.Add("增量IC/组合检验未过");
                dec.passed = fails.Count == 0;
                dec.state = dec.passed ? "candidate" : "observe";
                dec.reason = dec.passed ? "证据门槛通过，待纸面模拟通过后人工晋升" : string.Join("；", fails.ToArray());
                res.decisions.Add(dec);
            }
            return res;
        }

        static int Find(int[] parent, int x)
        {
            while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; }
            return x;
        }

        static QpFactorHorizonStat Pick20(QpFactorEvalReport r, string id)
        {
            if (r == null || r.factors == null) return null;
            foreach (QpFactorEvalRow row in r.factors)
            {
                if (row == null || row.id != id) continue;
                foreach (QpFactorHorizonStat st in row.stats) if (st != null && st.horizon == 20) return st;
            }
            return null;
        }

        static double ResidualIC20(QpFactorPanel panel, int fi, List<int> ctrlIdx)
        {
            Dictionary<string, List<QpFactorPoint>> byDate = new Dictionary<string, List<QpFactorPoint>>();
            foreach (QpFactorPoint p in panel.points)
            {
                List<QpFactorPoint> l;
                if (!byDate.TryGetValue(p.date ?? "", out l)) { l = new List<QpFactorPoint>(); byDate[p.date ?? ""] = l; }
                l.Add(p);
            }
            List<string> dates = new List<string>(byDate.Keys); dates.Sort(StringComparer.Ordinal);
            double sum = 0; int cnt = 0;
            foreach (string d in dates)
            {
                List<QpFactorPoint> day = byDate[d];
                List<double> resids = new List<double>(), fwds = new List<double>();
                foreach (QpFactorPoint p in day)
                {
                    if (!QpV44Math.Finite(p.fwd20) || fi >= p.values.Length || !QpV44Math.Finite(p.values[fi])) continue;
                    bool ok = true;
                    foreach (int ci in ctrlIdx) if (ci >= p.values.Length || !QpV44Math.Finite(p.values[ci])) { ok = false; break; }
                    if (!ok) continue;
                    int m = ctrlIdx.Count + 1;
                    double[] vals = new double[m];
                    vals[0] = p.values[fi];
                    for (int j = 0; j < ctrlIdx.Count; j++) vals[j + 1] = p.values[ctrlIdx[j]];
                    int[] vIdx;
                    double[] ranked = RankStandardize(vals, out vIdx);
                    if (!QpV44Math.Finite(ranked[0])) continue;
                    double y = ranked[0], cy = 0, cx = 0;
                    for (int j = 1; j < m; j++) { if (!QpV44Math.Finite(ranked[j])) { ok = false; break; } cy += ranked[j]; }
                    if (!ok) continue;
                    // 构造中心化设计：此处按单日截面内所有点一起回归会更严谨；简化使用当日整体 OLS
                    resids.Add(0); fwds.Add(p.fwd20);
                }
                // 对当日整体做 OLS 残差（重新收集）
                List<QpFactorPoint> pts = new List<QpFactorPoint>();
                foreach (QpFactorPoint p in day)
                {
                    if (!QpV44Math.Finite(p.fwd20) || fi >= p.values.Length || !QpV44Math.Finite(p.values[fi])) continue;
                    bool ok = true; foreach (int ci in ctrlIdx) if (ci >= p.values.Length || !QpV44Math.Finite(p.values[ci])) { ok = false; break; }
                    if (ok) pts.Add(p);
                }
                if (pts.Count < QpFactorResearchService.MinCrossSection) continue;
                int cols = ctrlIdx.Count + 1;
                int pn = pts.Count;
                double[,] norm = new double[cols, cols + 1];
                double[] yv = new double[pn];
                double[][] xv = new double[cols][];
                for (int c = 0; c < cols; c++) xv[c] = new double[pn];
                for (int ii = 0; ii < pn; ii++)
                {
                    int m = cols;
                    double[] vals = new double[m];
                    vals[0] = pts[ii].values[fi];
                    for (int j = 0; j < ctrlIdx.Count; j++) vals[j + 1] = pts[ii].values[ctrlIdx[j]];
                    int[] vi; double[] rv = RankStandardize(vals, out vi);
                    yv[ii] = rv[0];
                    for (int c = 1; c < m; c++) xv[c][ii] = rv[c];
                }
                // 中心化
                double my = 0; for (int ii = 0; ii < pn; ii++) my += yv[ii]; my /= pn;
                double[] mx = new double[cols];
                for (int c = 1; c < cols; c++) { double s = 0; for (int ii = 0; ii < pn; ii++) s += xv[c][ii]; mx[c] = s / pn; }
                for (int ii = 0; ii < pn; ii++) yv[ii] -= my;
                for (int c = 1; c < cols; c++) for (int ii = 0; ii < pn; ii++) xv[c][ii] -= mx[c];
                int ncol = cols - 1;
                double[,] A = new double[ncol, ncol + 1];
                for (int r = 0; r < ncol; r++)
                {
                    for (int c = 0; c < ncol; c++)
                    {
                        double s = 0; for (int ii = 0; ii < pn; ii++) s += xv[r + 1][ii] * xv[c + 1][ii];
                        A[r, c] = s;
                    }
                    A[r, r] += 1e-10;
                    double sy = 0; for (int ii = 0; ii < pn; ii++) sy += xv[r + 1][ii] * yv[ii];
                    A[r, ncol] = sy;
                }
                bool singular = false;
                for (int col = 0; col < ncol; col++)
                {
                    int piv = col; for (int r = col + 1; r < ncol; r++) if (Math.Abs(A[r, col]) > Math.Abs(A[piv, col])) piv = r;
                    if (Math.Abs(A[piv, col]) < 1e-14) { singular = true; break; }
                    if (piv != col) for (int c = col; c <= ncol; c++) { double tmp = A[col, c]; A[col, c] = A[piv, c]; A[piv, c] = tmp; }
                    double dd = A[col, col];
                    for (int c = col; c <= ncol; c++) A[col, c] /= dd;
                    for (int r = 0; r < ncol; r++)
                    {
                        if (r == col) continue;
                        double fac = A[r, col]; if (Math.Abs(fac) < 1e-18) continue;
                        for (int c = col; c <= ncol; c++) A[r, c] -= fac * A[col, c];
                    }
                }
                List<double> rr = new List<double>();
                for (int ii = 0; ii < pn; ii++)
                {
                    double fit = 0;
                    if (!singular) for (int r = 0; r < ncol; r++) fit += A[r, ncol] * xv[r + 1][ii];
                    rr.Add(yv[ii] - fit);
                }
                double ic = QpFactorMath.Spearman(rr.ToArray(), GetFwds(pts));
                if (QpV44Math.Finite(ic)) { sum += ic; cnt++; }
            }
            return cnt > 0 ? sum / cnt : double.NaN;
        }

        static double[] GetFwds(List<QpFactorPoint> pts)
        {
            double[] f = new double[pts.Count];
            for (int i = 0; i < pts.Count; i++) f[i] = pts[i].fwd20;
            return f;
        }

        public static string BuildReport(QpFactorV3Result r, QpFactorEvalReport raw)
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("枢机 · 因子稳健性体检 3.0（v4.4 · 只读）");
            if (r == null) return b.AppendLine("尚无结果").ToString();
            QpFactorEvalReport ev = raw ?? r.raw;
            if (ev != null)
            {
                b.AppendLine("样本：" + (ev.symbols > 0 ? (ev.symbols + " 个标的（研究池 " + ev.universeLoaded + "/" + ev.universeTotal + "）· " + ev.startDate + " 至 " + ev.endDate + " · " + ev.tradingDays + " 个交易日") : "样本不足"));
            }
            foreach (string n in r.notes) if (!string.IsNullOrEmpty(n)) b.AppendLine("· " + n);
            b.AppendLine();
            b.AppendLine("【一、因子相关性与冗余簇（|r|>0.7 归簇，先等权不优化权重）】");
            b.AppendLine("共 " + r.clusters.Count + " 簇 · 高相关对 " + r.redundantPairs + " 对");
            foreach (QpFactorCluster c in r.clusters)
            {
                b.AppendLine("· " + c.id + " 代表 " + c.representative + " ：" + string.Join(" / ", c.members.ToArray()) + (c.highCorrPairs.Count > 0 ? "｜高相关：" + string.Join("；", c.highCorrPairs.ToArray()) : ""));
            }
            b.AppendLine();
            b.AppendLine("【二、增量正交检验（对生产基线 ret_20/ma60_trend/vol_20/rs_20/macd_hist_norm 截面 OLS 残差）】");
            b.AppendLine("因子ID            增量IC(20日)  基线等权IC   加入后IC     ΔIC      结论");
            foreach (QpIncrementalRow inc in r.incremental)
            {
                b.AppendLine(Pad(inc.factorId, 17) + " " + Pad(S(inc.residualIC, 3), 12) + " " + Pad(S(inc.baseCompositeIC, 3), 11) + " " + Pad(S(inc.plusCompositeIC, 3), 11) + " " + Pad(S(inc.deltaCompositeIC, 3), 8) + " " + (inc.incrementalValid ? "增量有效" : "增量不足/拖累"));
            }
            b.AppendLine();
            b.AppendLine("【三、证据门槛判定（未过门槛只留观察，不改评分权重/操作单）】");
            b.AppendLine("因子ID            状态       20日RankIC  NW-t    FDR-q    OOS-IC   覆盖率  单调性  成本后多空  增量IC   原因");
            foreach (QpFactorDecision d in r.decisions)
            {
                b.AppendLine(Pad(d.factorId, 17) + " " + Pad(d.state, 10) + " " + Pad(S(d.rankIC20, 3), 10) + " " + Pad(S(d.nwT20, 2), 6) + " " + Pad(QpV44Math.Finite(d.fdrQ20) ? d.fdrQ20.ToString("F3", CultureInfo.InvariantCulture) : "—", 7) + " "
                    + Pad(S(d.oosIC20, 3), 8) + " " + Pad(P(d.coverage20 * 100.0, 0) + "%", 6) + " " + Pad(S(d.monotonicity20, 2), 7) + " " + Pad(S(d.costSpread20, 2), 10) + " " + Pad(S(d.residualIC, 3), 8) + " " + d.reason);
            }
            b.AppendLine();
            b.AppendLine("【四、中性化前后对比（20 日 RankIC）】");
            if (r.neutralized != null && r.neutralized.factors != null)
            {
                b.AppendLine("因子ID            原始IC    中性化IC   变化");
                foreach (QpFactorEvalRow row in r.neutralized.factors)
                {
                    if (row == null) continue;
                    double nIC = FindStat20(r.neutralized, row.id);
                    double oIC = FindStat20(r.raw, row.id);
                    b.AppendLine(Pad(row.id, 17) + " " + Pad(S(oIC, 3), 8) + " " + Pad(S(nIC, 3), 9) + " " + S(QpV44Math.Finite(nIC) && QpV44Math.Finite(oIC) ? nIC - oIC : double.NaN, 3));
                }
            }
            return b.ToString();
        }

        static string Pad(string s, int w) { s = s ?? ""; return s.Length >= w ? s : s.PadRight(w); }
        static string P(double v, int d) { return QpV44Math.Finite(v) ? v.ToString("F" + d, CultureInfo.InvariantCulture) : "—"; }
        static string S(double v, int d) { if (!QpV44Math.Finite(v)) return "—"; return (v >= 0 ? "+" : "") + v.ToString("F" + d, CultureInfo.InvariantCulture); }
    }

    // ---------- P0/P1 策略稳健性：多资产 + 费用压力 + PBO/DSR + 参数高原 + Walk-Forward ----------
    class QpMultiAssetRow
    {
        public string code = "", name = "", strategy = "";
        public bool ok;
        public string error = "";
        public int bars, closedTrades;
        public string startDate = "", endDate = "";
        public double totalReturn = double.NaN, benchReturn = double.NaN, excessReturn = double.NaN, annReturn = double.NaN;
        public double maxDrawdown = double.NaN, sharpe = double.NaN, sortino = double.NaN, calmar = double.NaN;
        public double winRate = double.NaN, profitLossRatio = double.NaN, rolling1yExcessWinRate = double.NaN;
        public int longestDrawdownDays;
        public double totalFeePct = double.NaN, oosReturn = double.NaN, oosBenchReturn = double.NaN;
    }

    class QpDsrRow
    {
        public string strategy = "";
        public double sharpe = double.NaN;
        public double dsr = double.NaN;
        public double bootstrapAnnLow = double.NaN, bootstrapAnnHigh = double.NaN;
        public double bootstrapSharpeLow = double.NaN, bootstrapSharpeHigh = double.NaN;
    }

    class QpPlateauRow
    {
        public string strategy = "";
        public int configs;
        public int goodConfigs;
        public double goodRatio = double.NaN;
        public double minExcess = double.NaN, medianExcess = double.NaN, maxExcess = double.NaN;
    }

    class QpWalkSegment
    {
        public int index;
        public string startDate = "", endDate = "";
        public int trades;
        public double strategyReturn = double.NaN, benchReturn = double.NaN, excess = double.NaN;
        public bool ok;
    }

    class QpWalkForwardRow
    {
        public string strategy = "";
        public List<QpWalkSegment> rolling = new List<QpWalkSegment>();
        public List<QpWalkSegment> anchored = new List<QpWalkSegment>();
        public double rollingMedianExcess = double.NaN, rollingWorstExcess = double.NaN;
        public double anchoredMedianExcess = double.NaN, anchoredWorstExcess = double.NaN;
        public int rollingPositive, rollingFailed, anchoredPositive, anchoredFailed;
        public double robustScore = double.NaN;
        public bool passed;
    }

    class QpStrategyRobustResult
    {
        public string generatedAt = "";
        public string primaryCode = "", primaryName = "";
        public int primaryBars;
        public string startDate = "", endDate = "";
        public List<QpMultiAssetRow> multiAsset = new List<QpMultiAssetRow>();
        public List<string> missingAssets = new List<string>();
        public double pbo = double.NaN;
        public int pboCombos, pboStrategies;
        public int trialCount;
        public List<QpDsrRow> dsrRows = new List<QpDsrRow>();
        public List<QpPlateauRow> plateau = new List<QpPlateauRow>();
        public List<QpWalkForwardRow> walkForward = new List<QpWalkForwardRow>();
        public double stressReturnHalfFee = double.NaN, stressReturnBaseFee = double.NaN, stressReturnOneHalfFee = double.NaN, stressReturnDoubleFee = double.NaN;
        public List<string> notes = new List<string>();
    }

    static class QpStrategyRobustService
    {
        public static readonly string[] Strategies = new string[] { "趋势波段", "20日突破", "回踩均线" };
        // 7 大核心资产：宽基、黄金、有色、纳指、电网代理（电力ETF）
        static readonly string[][] CoreAssets = new string[][] {
            new string[] { "sh", "000300", "沪深300" },
            new string[] { "sh", "000905", "中证500" },
            new string[] { "sh", "000852", "中证1000" },
            new string[] { "sh", "518880", "黄金ETF" },
            new string[] { "sh", "512400", "有色ETF" },
            new string[] { "sh", "513100", "纳指100ETF" },
            new string[] { "sz", "159611", "电力ETF（电网代理）" }
        };

        static List<Bar> LoadBars(string market, string code, bool allowNetwork, out string err)
        {
            err = "";
            KlineSeries ks = null;
            try { ks = QpFactorResearchService.LoadDayBars(market, code); } catch { }
            if (ks == null || !ks.ok || ks.bars == null || ks.bars.Count < 60)
            {
                if (allowNetwork)
                {
                    try
                    {
                        string kind = (code.StartsWith("000") || code.StartsWith("399")) ? "index" : "etf";
                        ks = KlineService.LoadOrFetch(market, code, kind, "day", KlineService.MaxHistoryBars, false);
                    }
                    catch (Exception ex) { err = ex.Message; }
                }
            }
            if (ks == null || !ks.ok || ks.bars == null || ks.bars.Count < 60)
            {
                if (string.IsNullOrEmpty(err)) err = "缓存缺失或不足 60 根（未补造）";
                return null;
            }
            List<Bar> bars = new List<Bar>();
            foreach (Bar b in ks.bars) if (b != null && !string.IsNullOrEmpty(b.date) && b.close > 0 && !double.IsNaN(b.close)) bars.Add(b);
            bars.Sort(delegate(Bar a, Bar b2) { return string.CompareOrdinal(a.date, b2.date); });
            if (bars.Count < 60) { err = "有效日K不足 60 根"; return null; }
            return bars;
        }

        static BacktestFeeModel FeeModel(double feeRate)
        {
            BacktestFeeModel fm = new BacktestFeeModel();
            fm.mode = "simple"; fm.feeRate = feeRate;
            return fm;
        }

        static double StressFeeRateMult(double baseRate, double mult)
        {
            double r = baseRate * mult;
            if (r < 0) r = 0;
            if (r > 0.05) r = 0.05;
            return r;
        }

        public static QpStrategyRobustResult Run(bool allowNetwork)
        {
            QpStrategyRobustResult r = new QpStrategyRobustResult();
            r.generatedAt = QpClock.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            r.trialCount = QpTrialRegistryService.EffectiveTrialCount();
            Dictionary<string, List<Bar>> loaded = new Dictionary<string, List<Bar>>();
            List<string> names = new List<string>();
            List<Bar> primary = null;
            for (int a = 0; a < CoreAssets.Length; a++)
            {
                string market = CoreAssets[a][0], code = CoreAssets[a][1], name = CoreAssets[a][2];
                string err;
                List<Bar> bars = LoadBars(market, code, allowNetwork, out err);
                if (bars == null) { r.missingAssets.Add(code + " " + name + "：" + err); continue; }
                loaded[code] = bars; names.Add(name);
                if (primary == null || code == "000300") { primary = bars; r.primaryCode = code; r.primaryName = name; }
                for (int s = 0; s < Strategies.Length; s++)
                {
                    BacktestResult br = Quant.Backtest(bars, Strategies[s], 0.0025, FeeModel(0.0025), null);
                    QpMultiAssetRow row = new QpMultiAssetRow();
                    row.code = market + code; row.name = name; row.strategy = Strategies[s];
                    row.ok = br != null && br.ok;
                    if (row.ok)
                    {
                        row.bars = br.days; row.startDate = bars[0].date; row.endDate = bars[bars.Count - 1].date;
                        row.totalReturn = br.totalReturn; row.benchReturn = br.benchReturn; row.excessReturn = br.totalReturn - br.benchReturn;
                        row.annReturn = br.annReturn; row.maxDrawdown = br.maxDrawdown; row.sharpe = br.sharpe;
                        row.sortino = br.sortino; row.calmar = br.calmar; row.winRate = br.winRate;
                        row.closedTrades = br.closedTrades; row.profitLossRatio = br.profitLossRatio;
                        row.longestDrawdownDays = br.longestDrawdownDays; row.rolling1yExcessWinRate = br.rolling1yExcessWinRate;
                        row.totalFeePct = br.totalFeePct; row.oosReturn = br.oosReturn; row.oosBenchReturn = br.oosBenchReturn;
                    }
                    else row.error = br == null ? "回测失败" : br.error;
                    r.multiAsset.Add(row);
                }
            }
            if (primary == null)
            {
                r.notes.Add("7 个核心资产日K全部缺失，无法运行策略稳健性；请联网更新 K 线缓存。");
                return r;
            }
            r.primaryBars = primary.Count; r.startDate = primary[0].date; r.endDate = primary[primary.Count - 1].date;
            r.notes.Add("多资产池：沪深300 / 中证500 / 中证1000 / 黄金ETF / 有色ETF / 纳指100 / 电力ETF（电网代理）；缺失项明确标注、不补造。");
            r.notes.Add("策略参数固定不寻优；T+1（昨日收盘信号、今日收盘执行）；费用按双边 0.25% 简化模型，压力测试按 ±50%/翻倍费率重算。");
            r.notes.Add("PBO 用 CSCV 组合对称交叉验证（策略收益矩阵按时间分块，估计回测过拟合概率）；DSR 使用试验登记有效次数校正多重检验；bootstrap 为确定性块状重采样 95% 区间。");

            // 基准与费用压力测试（主资产，3 策略等权组合近似：取 3 策略平均总收益? 压力逐策略统计）
            double[] mults = new double[] { 0.5, 1.0, 1.5, 2.0 };
            double[] avgRet = new double[mults.Length];
            for (int m = 0; m < mults.Length; m++)
            {
                double sum = 0; int cnt = 0;
                for (int s = 0; s < Strategies.Length; s++)
                {
                    BacktestResult br = Quant.Backtest(primary, Strategies[s], StressFeeRateMult(0.0025, mults[m]), FeeModel(StressFeeRateMult(0.0025, mults[m])), null);
                    if (br != null && br.ok) { sum += br.totalReturn; cnt++; }
                }
                avgRet[m] = cnt > 0 ? sum / cnt : double.NaN;
            }
            r.stressReturnHalfFee = avgRet[0]; r.stressReturnBaseFee = avgRet[1]; r.stressReturnOneHalfFee = avgRet[2]; r.stressReturnDoubleFee = avgRet[3];

            // PBO / DSR / bootstrap：主资产
            List<List<double>> retsList = new List<List<double>>();
            List<string> sNames = new List<string>();
            List<BacktestResult> primaryResults = new List<BacktestResult>();
            for (int s = 0; s < Strategies.Length; s++)
            {
                BacktestResult br = Quant.Backtest(primary, Strategies[s], 0.0025, FeeModel(0.0025), null);
                primaryResults.Add(br);
                if (br != null && br.ok)
                {
                    retsList.Add(QpV44Math.ReturnsFromEquity(br.equity));
                    sNames.Add(Strategies[s]);
                }
            }
            // 买入持有作为对照（也算一个候选配置）
            List<double> bh = new List<double>();
            for (int i = 1; i < primary.Count; i++) bh.Add(primary[i].close / primary[i - 1].close - 1.0);
            if (bh.Count >= 40) { retsList.Add(bh); sNames.Add("买入持有"); }
            int combos, nstrat;
            r.pbo = QpV44Math.CscvPbo(retsList, 8, out combos, out nstrat);
            r.pboCombos = combos; r.pboStrategies = nstrat;
            List<double> sharpes = new List<double>();
            foreach (List<double> rr in retsList) { double sh = QpV44Math.SharpePerPeriod(rr); if (QpV44Math.Finite(sh)) sharpes.Add(sh); }
            double trialVar = 0;
            if (sharpes.Count > 1) { double sd = QpV44Math.Std(sharpes); trialVar = QpV44Math.Finite(sd) ? sd * sd : 0; }
            for (int s = 0; s < primaryResults.Count && s < Strategies.Length; s++)
            {
                BacktestResult br = primaryResults[s];
                if (br == null || !br.ok) continue;
                List<double> rr = QpV44Math.ReturnsFromEquity(br.equity);
                QpDsrRow dr = new QpDsrRow();
                dr.strategy = Strategies[s];
                dr.sharpe = br.sharpe;
                dr.dsr = QpV44Math.DeflatedSharpeRatio(rr, r.trialCount, trialVar);
                QpBootstrapCI ci = QpV44Math.BootstrapCI(rr, 10, 300, (uint)(2463534242u + (uint)s * 7919u));
                dr.bootstrapAnnLow = ci.annLow; dr.bootstrapAnnHigh = ci.annHigh;
                dr.bootstrapSharpeLow = ci.sharpeLow; dr.bootstrapSharpeHigh = ci.sharpeHigh;
                r.dsrRows.Add(dr);
            }

            // 参数高原：均线 ±2 日、突破周期 ±5 日、阈值 ±10%
            for (int s = 0; s < Strategies.Length; s++)
            {
                string strat = Strategies[s];
                List<BacktestTuning> grid = new List<BacktestTuning>();
                if (strat == "趋势波段")
                {
                    int[] shorts = new int[] { 8, 10, 12 }; int[] longs = new int[] { 18, 20, 22 };
                    for (int a = 0; a < shorts.Length; a++) for (int b = 0; b < longs.Length; b++)
                    { BacktestTuning t = new BacktestTuning(); t.maShortDays = shorts[a]; t.maLongDays = longs[b]; grid.Add(t); }
                }
                else if (strat == "20日突破")
                {
                    int[] days = new int[] { 15, 20, 25 }; double[] scales = new double[] { 0.9, 1.0, 1.1 };
                    for (int a = 0; a < days.Length; a++) for (int b = 0; b < scales.Length; b++)
                    { BacktestTuning t = new BacktestTuning(); t.breakoutDays = days[a]; t.thresholdScale = scales[b]; grid.Add(t); }
                }
                else
                {
                    int[] longs = new int[] { 18, 20, 22 }; double[] scales = new double[] { 0.9, 1.0, 1.1 };
                    for (int a = 0; a < longs.Length; a++) for (int b = 0; b < scales.Length; b++)
                    { BacktestTuning t = new BacktestTuning(); t.maLongDays = longs[a]; t.thresholdScale = scales[b]; grid.Add(t); }
                }
                int good = 0, valid = 0; List<double> excesses = new List<double>();
                foreach (BacktestTuning t in grid)
                {
                    BacktestResult br = Quant.Backtest(primary, strat, 0.0025, FeeModel(0.0025), t);
                    if (br == null || !br.ok) continue;
                    valid++;
                    double ex = br.totalReturn - br.benchReturn;
                    excesses.Add(ex);
                    if (ex > 0 && QpV44Math.Finite(br.sharpe) && br.sharpe > 0) good++;
                }
                QpPlateauRow pr = new QpPlateauRow();
                pr.strategy = strat; pr.configs = valid; pr.goodConfigs = good;
                pr.goodRatio = valid > 0 ? (double)good / valid : double.NaN;
                pr.minExcess = excesses.Count > 0 ? Min(excesses) : double.NaN;
                pr.medianExcess = QpV44Math.Median(excesses);
                pr.maxExcess = excesses.Count > 0 ? Max(excesses) : double.NaN;
                r.plateau.Add(pr);
            }

            // Walk-forward：4 段；rolling 为分段独立，anchored 为从起点扩张后取分段区间
            int n = primary.Count;
            int segCount = 4;
            int segLen = Math.Max(1, n / segCount);
            if (segLen < 40) r.notes.Add("主资产交易日不足 " + (segCount * 40) + "，Walk-Forward 分段太短，按样本不足处理（fail-closed）。");
            for (int s = 0; s < Strategies.Length; s++)
            {
                QpWalkForwardRow wf = new QpWalkForwardRow();
                wf.strategy = Strategies[s];
                for (int sg = 0; sg < segCount; sg++)
                {
                    int stIdx = sg * segLen;
                    int enIdx = (sg == segCount - 1) ? n - 1 : (sg + 1) * segLen - 1;
                    if (enIdx <= stIdx || enIdx - stIdx + 1 < 40)
                    {
                        QpWalkSegment bad = new QpWalkSegment(); bad.index = sg + 1; bad.startDate = stIdx < n ? primary[stIdx].date : ""; bad.endDate = enIdx < n ? primary[enIdx].date : ""; bad.ok = false;
                        wf.rolling.Add(bad); wf.anchored.Add(bad);
                        continue;
                    }
                    List<Bar> segBars = primary.GetRange(stIdx, enIdx - stIdx + 1);
                    BacktestResult rb = Quant.Backtest(segBars, Strategies[s], 0.0025, FeeModel(0.0025), null);
                    QpWalkSegment rs = new QpWalkSegment();
                    rs.index = sg + 1; rs.startDate = segBars[0].date; rs.endDate = segBars[segBars.Count - 1].date;
                    if (rb != null && rb.ok)
                    {
                        rs.trades = rb.closedTrades;
                        rs.strategyReturn = rb.totalReturn; rs.benchReturn = rb.benchReturn; rs.excess = rb.totalReturn - rb.benchReturn;
                        rs.ok = rb.closedTrades >= 4;
                    }
                    wf.rolling.Add(rs);

                    List<Bar> ancBars = primary.GetRange(0, enIdx + 1);
                    BacktestResult ab = Quant.Backtest(ancBars, Strategies[s], 0.0025, FeeModel(0.0025), null);
                    QpWalkSegment asg = new QpWalkSegment();
                    asg.index = sg + 1; asg.startDate = segBars[0].date; asg.endDate = segBars[segBars.Count - 1].date;
                    if (ab != null && ab.ok && ab.equity != null && ab.equity.Count == ancBars.Count)
                    {
                        int relStart = stIdx;
                        double startEq = relStart > 0 ? ab.equity[relStart - 1] : 1.0;
                        double endEq = ab.equity[enIdx];
                        double startBh = relStart > 0 ? ab.bench[relStart - 1] : 1.0;
                        double endBh = ab.bench[enIdx];
                        asg.strategyReturn = (endEq / Math.Max(1e-9, startEq) - 1.0) * 100.0;
                        asg.benchReturn = (endBh / Math.Max(1e-9, startBh) - 1.0) * 100.0;
                        asg.excess = asg.strategyReturn - asg.benchReturn;
                        asg.trades = ab.closedTrades;
                        asg.ok = ab.closedTrades >= 4;
                    }
                    wf.anchored.Add(asg);
                }
                SummarizeWf(wf.rolling, out wf.rollingMedianExcess, out wf.rollingWorstExcess, out wf.rollingPositive, out wf.rollingFailed);
                SummarizeWf(wf.anchored, out wf.anchoredMedianExcess, out wf.anchoredWorstExcess, out wf.anchoredPositive, out wf.anchoredFailed);
                if (QpV44Math.Finite(wf.rollingMedianExcess) && QpV44Math.Finite(wf.rollingWorstExcess))
                    wf.robustScore = 0.6 * wf.rollingMedianExcess + 0.4 * wf.rollingWorstExcess;
                wf.passed = wf.rollingFailed == 0 && wf.anchoredFailed == 0 && wf.rollingPositive >= 3 && QpV44Math.Finite(wf.robustScore) && wf.robustScore > 0;
                r.walkForward.Add(wf);
            }
            return r;
        }

        static void SummarizeWf(List<QpWalkSegment> segs, out double medianEx, out double worstEx, out int positive, out int failed)
        {
            List<double> exs = new List<double>(); positive = 0; failed = 0;
            foreach (QpWalkSegment s in segs)
            {
                if (!s.ok) { failed++; continue; }
                exs.Add(s.excess);
                if (s.excess > 0) positive++;
            }
            medianEx = QpV44Math.Median(exs); worstEx = exs.Count > 0 ? Min(exs) : double.NaN;
        }

        static double Min(List<double> a) { double m = double.MaxValue; foreach (double x in a) if (x < m) m = x; return m == double.MaxValue ? double.NaN : m; }
        static double Max(List<double> a) { double m = double.MinValue; foreach (double x in a) if (x > m) m = x; return m == double.MinValue ? double.NaN : m; }

        public static string BuildReport(QpStrategyRobustResult r)
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("枢机 · 策略稳健性与过拟合体检（v4.4 · P0/P1 只读）");
            if (r == null) return b.AppendLine("尚无结果").ToString();
            b.AppendLine("生成时间：" + r.generatedAt + " · 主资产 " + r.primaryName + "（" + r.primaryCode + "）· " + r.primaryBars + " 根日K · " + r.startDate + " 至 " + r.endDate);
            b.AppendLine();
            b.AppendLine("【一、多资产回测（固定参数 · T+1 · 简单费率 0.25%）】");
            b.AppendLine("资产                  策略        区间                 总收益   买入持有  超额     最大回撤  夏普   Sortino Calmar  胜率   交易  盈亏比  最长回本 滚动1年超额胜率");
            foreach (QpMultiAssetRow row in r.multiAsset)
            {
                if (!row.ok) { b.AppendLine(Pad(row.name, 20) + " " + Pad(row.strategy, 10) + " 数据不可得：" + row.error); continue; }
                b.AppendLine(Pad(row.name, 20) + " " + Pad(row.strategy, 10) + " " + Pad(row.startDate + "~" + row.endDate, 20) + " "
                    + Pad(S(row.totalReturn, 2) + "%", 8) + " " + Pad(S(row.benchReturn, 2) + "%", 8) + " " + Pad(S(row.excessReturn, 2) + "%", 8) + " "
                    + Pad(S(row.maxDrawdown, 2) + "%", 8) + " " + Pad(P(row.sharpe, 2), 5) + " " + Pad(P(row.sortino, 2), 7) + " " + Pad(P(row.calmar, 2), 6) + " "
                    + Pad(P(row.winRate, 0) + "%", 6) + " " + Pad(row.closedTrades.ToString(CultureInfo.InvariantCulture), 4) + " " + Pad(P(row.profitLossRatio, 2), 6) + " " + Pad(row.longestDrawdownDays + "d", 8) + " " + P(row.rolling1yExcessWinRate, 1) + "%");
            }
            if (r.missingAssets.Count > 0) b.AppendLine("缺失资产：" + string.Join("；", r.missingAssets.ToArray()));
            b.AppendLine();
            b.AppendLine("【二、费用/滑点压力（主资产 3 策略平均总收益）】");
            b.AppendLine("费率×0.5：" + S(r.stressReturnHalfFee, 2) + "% · 基准×1.0：" + S(r.stressReturnBaseFee, 2) + "% · ×1.5：" + S(r.stressReturnOneHalfFee, 2) + "% · ×2.0：" + S(r.stressReturnDoubleFee, 2) + "%");
            b.AppendLine("压力结论：" + (QpV44Math.Finite(r.stressReturnDoubleFee) && r.stressReturnDoubleFee < 0 ? "翻倍费用后策略收益转负，对成本敏感" : "翻倍费用后仍为正或样本不足，需结合 PBO/DSR 判断"));
            b.AppendLine();
            b.AppendLine("【三、过拟合量化：PBO / DSR / bootstrap】");
            b.AppendLine("PBO（CSCV）：" + P(r.pbo * 100.0, 1) + "%（组合 " + r.pboCombos + " · 候选 " + r.pboStrategies + " 个 · 有效试验登记 " + r.trialCount + " 次；越低越稳，>50% 表示过拟合风险高）");
            b.AppendLine("策略        Sharpe    DSR     bootstrap 年化 95% 区间      bootstrap Sharpe 95% 区间");
            foreach (QpDsrRow d in r.dsrRows)
                b.AppendLine(Pad(d.strategy, 11) + " " + Pad(P(d.sharpe, 2), 7) + " " + Pad(P(d.dsr * 100.0, 1) + "%", 7) + " "
                    + Pad(S(d.bootstrapAnnLow, 1) + "% ~ " + S(d.bootstrapAnnHigh, 1) + "%", 28) + " " + P(d.bootstrapSharpeLow, 2) + " ~ " + P(d.bootstrapSharpeHigh, 2));
            b.AppendLine();
            b.AppendLine("【四、参数高原（均线±2日 / 突破±5日 / 阈值±10%；邻域跑赢基准且 Sharpe>0 的占比）】");
            foreach (QpPlateauRow p in r.plateau)
                b.AppendLine(Pad(p.strategy, 11) + " 邻域 " + p.goodConfigs + "/" + p.configs + "（" + P(p.goodRatio * 100.0, 1) + "%）· 超额 min/中位/max " + S(p.minExcess, 2) + "% / " + S(p.medianExcess, 2) + "% / " + S(p.maxExcess, 2) + "%");
            b.AppendLine();
            b.AppendLine("【五、Walk-Forward（4 段 rolling / anchored；段内交易<4 笔 fail-closed）】");
            b.AppendLine("策略        rolling中位/最差超额  正/失败段  anchored中位/最差超额 正/失败段  稳健分(0.6中位+0.4最差)  结论");
            foreach (QpWalkForwardRow w in r.walkForward)
                b.AppendLine(Pad(w.strategy, 11) + " " + Pad(S(w.rollingMedianExcess, 2) + "%/" + S(w.rollingWorstExcess, 2) + "%", 22) + " " + Pad(w.rollingPositive + "/" + w.rollingFailed, 8) + " "
                    + Pad(S(w.anchoredMedianExcess, 2) + "%/" + S(w.anchoredWorstExcess, 2) + "%", 22) + " " + Pad(w.anchoredPositive + "/" + w.anchoredFailed, 8) + " "
                    + Pad(S(w.robustScore, 2) + "%", 24) + " " + (w.passed ? "通过初筛（仍需 PBO/DSR/纸面前向验证）" : "未通过，仅观察"));
            b.AppendLine();
            foreach (string n in r.notes) if (!string.IsNullOrEmpty(n)) b.AppendLine("· " + n);
            return b.ToString();
        }

        static string Pad(string s, int w) { s = s ?? ""; return s.Length >= w ? s : s.PadRight(w); }
        static string P(double v, int d) { return QpV44Math.Finite(v) ? v.ToString("F" + d, CultureInfo.InvariantCulture) : "—"; }
        static string S(double v, int d) { if (!QpV44Math.Finite(v)) return "—"; return (v >= 0 ? "+" : "") + v.ToString("F" + d, CultureInfo.InvariantCulture); }
    }

    // ---------- P0 组合级回测：按 plan.json 关键规则近似模拟 ----------
    class QpPfAssetInput
    {
        public string code = "", name = "", strategyType = "", proxyLabel = "";
        public double weight;
        public bool isFund;
        public string[] dates = new string[0];
        public double[] closes = new double[0];
    }

    class QpPortfolioTradeRow
    {
        public string date = "", confirmDate = "", code = "", name = "", side = "", reason = "";
        public double amount = double.NaN, nav = double.NaN, shares = double.NaN, fee = double.NaN;
    }

    class QpPortfolioBacktestResult
    {
        public bool ok;
        public string error = "";
        public string startDate = "", endDate = "";
        public int days, trades, closedTrades, rebalanceCount, stopLossCount, takeProfitCount, pendingEvents;
        public double initialCapital, finalEquity;
        public double totalReturn = double.NaN, annReturn = double.NaN, maxDrawdown = double.NaN;
        public double sharpe = double.NaN, sortino = double.NaN, calmar = double.NaN;
        public double turnoverMultiple = double.NaN, totalFeePct = double.NaN, cashRatioTarget = double.NaN;
        public List<double> equity = new List<double>();
        public List<QpPortfolioTradeRow> tradeRows = new List<QpPortfolioTradeRow>();
        public List<string> notes = new List<string>();
        public List<string> missingAssets = new List<string>();
    }

    static class QpPortfolioBacktestService
    {
        class PendingBuy { public int asset; public double shares; public double amount; public double nav; public int confirmIdx; public string date; }
        class PendingSell { public double amount; public int arrivalIdx; }

        static bool IsCore(string strategyType)
        {
            string s = (strategyType ?? "").Trim().ToLowerInvariant();
            return s == "core" || s == "value";
        }

        static double RedeemRate(int days, double mult)
        {
            double r = days < 7 ? 0.015 : (days < 30 ? 0.01 : (days < 180 ? 0.005 : 0.0));
            r *= mult; if (r < 0) r = 0; if (r > 0.05) r = 0.05;
            return r;
        }

        public static QpPortfolioBacktestResult RunFromConfig(PlanConfig pcfg, PortfolioData data, PortfolioState st, double feeMult, bool allowNetwork)
        {
            QpPortfolioBacktestResult r = new QpPortfolioBacktestResult();
            List<QpPfAssetInput> assets = new List<QpPfAssetInput>();
            double fallbackWeight = 0;
            List<PortfolioFund> activeFunds = new List<PortfolioFund>();
            if (st != null && st.ActiveFunds != null) activeFunds.AddRange(st.ActiveFunds);
            if (pcfg != null && pcfg.targets != null && pcfg.targets.Count > 0)
            {
                foreach (PlanTarget t in pcfg.targets)
                {
                    if (t == null || t.weight <= 0 || string.IsNullOrEmpty(t.code)) continue;
                    PortfolioFund f = null;
                    if (data != null && data.funds != null) foreach (PortfolioFund x in data.funds) if (x != null && x.code == t.code) { f = x; break; }
                    string market = "", code = "", label = ""; bool isFund = true;
                    if (f != null)
                    {
                        if (!KlineService.ResolveFundProxy(f, out market, out code, out label)) { r.missingAssets.Add(t.code + " 无可用代理代码"); continue; }
                    }
                    else if (LooksLikeExchangeFund(t.code.Trim()))
                    {
                        code = t.code.Trim(); market = KlineService.MarketForCode(code); label = code + "（场内ETF）"; isFund = false;
                    }
                    else { r.missingAssets.Add(t.code + " 不在持仓基金映射中且不是场内 ETF 代码（仅 51/52/56/58/50/15/16/18 开头），未纳入回测、不补造"); continue; }
                    KlineSeries ks = LoadSeries(market, code, allowNetwork);
                    if (ks == null || ks.bars == null || ks.bars.Count < 40) { r.missingAssets.Add(code + " " + label + " 日K缺失/不足"); continue; }
                    QpPfAssetInput ai = new QpPfAssetInput();
                    ai.code = code; ai.name = string.IsNullOrEmpty(label) ? code : label; ai.proxyLabel = label; ai.isFund = isFund;
                    ai.weight = t.weight; ai.strategyType = t.strategyType ?? "";
                    int start = Math.Max(0, ks.bars.Count - KlineService.MaxHistoryBars);
                    List<string> ds = new List<string>(); List<double> cs = new List<double>();
                    for (int i = start; i < ks.bars.Count; i++)
                    {
                        Bar b = ks.bars[i]; if (b == null || string.IsNullOrEmpty(b.date) || b.close <= 0 || double.IsNaN(b.close)) continue;
                        ds.Add(b.date); cs.Add(b.close);
                    }
                    ai.dates = ds.ToArray(); ai.closes = cs.ToArray();
                    assets.Add(ai);
                }
            }
            if (assets.Count == 0 && activeFunds.Count > 0)
            {
                fallbackWeight = 100.0 / activeFunds.Count;
                foreach (PortfolioFund f in activeFunds)
                {
                    string market, code, label;
                    if (!KlineService.ResolveFundProxy(f, out market, out code, out label)) { r.missingAssets.Add(f.code + " 无可用代理代码"); continue; }
                    KlineSeries ks = LoadSeries(market, code, allowNetwork);
                    if (ks == null || ks.bars == null || ks.bars.Count < 40) { r.missingAssets.Add(code + " " + label + " 日K缺失/不足"); continue; }
                    QpPfAssetInput ai = new QpPfAssetInput();
                    ai.code = code; ai.name = string.IsNullOrEmpty(label) ? code : label; ai.proxyLabel = label; ai.isFund = true;
                    ai.weight = fallbackWeight; ai.strategyType = "core";
                    List<string> ds = new List<string>(); List<double> cs = new List<double>();
                    int start = Math.Max(0, ks.bars.Count - KlineService.MaxHistoryBars);
                    for (int i = start; i < ks.bars.Count; i++)
                    {
                        Bar b = ks.bars[i]; if (b == null || string.IsNullOrEmpty(b.date) || b.close <= 0 || double.IsNaN(b.close)) continue;
                        ds.Add(b.date); cs.Add(b.close);
                    }
                    ai.dates = ds.ToArray(); ai.closes = cs.ToArray();
                    assets.Add(ai);
                }
            }
            if (assets.Count == 0)
            {
                r.ok = false; r.error = "没有可用目标或持仓代理 K 线，无法运行组合级回测";
                return r;
            }
            double capital = 100000.0;
            if (st != null && st.TotalAmount > 0) capital = st.TotalAmount + Math.Max(0, pcfg == null ? 0 : pcfg.cash);
            return RunSimulation(assets, pcfg ?? new PlanConfig(), capital, feeMult);
        }

        static bool LooksLikeExchangeFund(string code)
        {
            if (string.IsNullOrEmpty(code) || code.Length != 6) return false;
            for (int i = 0; i < code.Length; i++) if (code[i] < '0' || code[i] > '9') return false;
            string p2 = code.Substring(0, 2);
            return p2 == "51" || p2 == "52" || p2 == "56" || p2 == "58" || p2 == "50" || p2 == "15" || p2 == "16" || p2 == "18";
        }

        static KlineSeries LoadSeries(string market, string code, bool allowNetwork)
        {
            KlineSeries ks = null;
            try { ks = KlineService.LoadCached(market, code, "day"); } catch { }
            if ((ks == null || !ks.ok || ks.bars == null || ks.bars.Count < 40) && allowNetwork)
            {
                try { ks = KlineService.LoadOrFetch(market, code, "etf", "day", KlineService.MaxHistoryBars, false); } catch { }
            }
            return ks;
        }

        static void NormalizeWeights(QpPfAssetInput[] assets, PlanConfig cfg, out double cashRatioTarget, out List<string> notes)
        {
            notes = new List<string>();
            double cr = cfg.cashRatioNeutral > 0 ? cfg.cashRatioNeutral : 0.20;
            if (cr < 0) cr = 0; if (cr > 0.95) cr = 0.95;
            cashRatioTarget = cr;
            double targetEq = 1.0 - cr;
            double sumW = 0;
            for (int i = 0; i < assets.Length; i++) if (assets[i].weight > 0) sumW += assets[i].weight;
            if (sumW <= 0) { foreach (QpPfAssetInput a in assets) a.weight = targetEq / assets.Length; return; }
            double coreCap = (cfg.coreMaxFundPct > 0 ? cfg.coreMaxFundPct : 40.0) / 100.0;
            double satCap = (cfg.satMaxFundPct > 0 ? cfg.satMaxFundPct : 20.0) / 100.0;
            double total = 0;
            for (int i = 0; i < assets.Length; i++)
            {
                double w = assets[i].weight / sumW * targetEq;
                double cap = IsCore(assets[i].strategyType) ? coreCap : satCap;
                if (w > cap) { notes.Add(assets[i].name + " 目标权重按上限 " + (cap * 100).ToString("F0", CultureInfo.InvariantCulture) + "% 截断（超限只减不增、不重分配）"); w = cap; }
                assets[i].weight = w; total += w;
            }
            // 前二大合计上限
            double top2Cap = (cfg.top2MaxPct > 0 ? cfg.top2MaxPct : 60.0) / 100.0;
            int i1 = -1, i2 = -1;
            for (int i = 0; i < assets.Length; i++)
            {
                if (i1 < 0 || assets[i].weight > assets[i1].weight) { i2 = i1; i1 = i; }
                else if (i2 < 0 || assets[i].weight > assets[i2].weight) i2 = i;
            }
            if (i1 >= 0 && i2 >= 0 && assets[i1].weight + assets[i2].weight > top2Cap && assets[i1].weight + assets[i2].weight > 0)
            {
                double scale = top2Cap / (assets[i1].weight + assets[i2].weight);
                assets[i1].weight *= scale; assets[i2].weight *= scale;
                notes.Add("前二大持仓合计超过 " + (top2Cap * 100).ToString("F0", CultureInfo.InvariantCulture) + "% 上限，按比例压缩");
            }
        }

        public static QpPortfolioBacktestResult RunSimulation(List<QpPfAssetInput> inputAssets, PlanConfig cfg, double capital, double feeMult)
        {
            QpPortfolioBacktestResult r = new QpPortfolioBacktestResult();
            if (inputAssets == null || inputAssets.Count == 0) { r.error = "无组合资产"; return r; }
            QpPfAssetInput[] assets = inputAssets.ToArray();
            double cashRatioTarget;
            NormalizeWeights(assets, cfg, out cashRatioTarget, out r.notes);
            r.cashRatioTarget = cashRatioTarget;
            // 对齐交易日：取全部资产日期交集
            Dictionary<string, int> countDates = new Dictionary<string, int>();
            for (int a = 0; a < assets.Length; a++)
            {
                if (assets[a].dates == null) continue;
                HashSet<string> seen = new HashSet<string>();
                foreach (string d in assets[a].dates) if (!string.IsNullOrEmpty(d) && seen.Add(d)) { int c; countDates.TryGetValue(d, out c); countDates[d] = c + 1; }
            }
            List<string> dates = new List<string>();
            foreach (KeyValuePair<string, int> kv in countDates) if (kv.Value == assets.Length) dates.Add(kv.Key);
            dates.Sort(StringComparer.Ordinal);
            if (dates.Count < 40) { r.error = "共同交易日不足 40 天（" + dates.Count + "），无法组合回测"; return r; }
            int n = dates.Count;
            double[][] px = new double[assets.Length][];
            for (int a = 0; a < assets.Length; a++)
            {
                Dictionary<string, double> map = new Dictionary<string, double>();
                for (int i = 0; i < assets[a].dates.Length; i++) map[assets[a].dates[i]] = assets[a].closes[i];
                px[a] = new double[n];
                for (int i = 0; i < n; i++) { double v; if (!map.TryGetValue(dates[i], out v) || v <= 0) v = i > 0 ? px[a][i - 1] : 1.0; px[a][i] = v; }
            }
            if (feeMult < 0) feeMult = 1.0;
            double buyFeeRate = 0.0015 * feeMult; if (buyFeeRate > 0.05) buyFeeRate = 0.05;
            double etfFeeRate = 0.0025 * feeMult; if (etfFeeRate > 0.05) etfFeeRate = 0.05;
            int batchDays = 3;
            if (cfg.batchMode == "once") batchDays = 1;
            else if (cfg.batchMode == "fixed") { batchDays = cfg.batchFixedDays; if (batchDays < 1) batchDays = 1; if (batchDays > 10) batchDays = 10; }
            else { double gap = 1.0 - cashRatioTarget; batchDays = gap <= 0.03 ? 1 : (gap <= 0.10 ? 2 : 3); }
            int entryRemain = batchDays;
            double band = cfg.band > 0 ? cfg.band / 100.0 : 0.03;
            double trailing = cfg.trailingDrawdownPct > 0 ? cfg.trailingDrawdownPct / 100.0 : 0.08;
            int stopCooldown = cfg.stopCooldownDays > 0 ? cfg.stopCooldownDays : 5;
            double minTrade = cfg.minTrade > 0 ? cfg.minTrade : 100.0;
            double minCashReserve = cfg.minCashReserve > 0 ? cfg.minCashReserve : 0.0;
            double[] shares = new double[assets.Length];
            double[] avgCost = new double[assets.Length];
            double[] peak = new double[assets.Length];
            int[] tpStage = new int[assets.Length];
            int[] cooldownUntil = new int[assets.Length];
            double[] entryTicks = new double[assets.Length];
            int[] entryCount = new int[assets.Length];
            for (int a = 0; a < assets.Length; a++) { peak[a] = 0; cooldownUntil[a] = -1; }
            List<PendingBuy> pendingBuys = new List<PendingBuy>();
            List<PendingSell> pendingSells = new List<PendingSell>();
            double cash = capital;
            double totalFees = 0, totalTraded = 0;
            List<double> eq = new List<double>();
            int tradeCount = 0, closedCount = 0;
            int rebalanceCount = 0, stopLoss = 0, takeProfit = 0, pendingEvents = 0;

            for (int i = 0; i < n; i++)
            {
                // 确认在途申购 / 到账在途赎回
                for (int q = pendingBuys.Count - 1; q >= 0; q--)
                {
                    PendingBuy pb = pendingBuys[q];
                    if (pb.confirmIdx <= i)
                    {
                        int a = pb.asset;
                        double oldShares = shares[a];
                        double totalCost = oldShares * avgCost[a] + pb.amount;
                        shares[a] += pb.shares;
                        avgCost[a] = shares[a] > 0 ? totalCost / shares[a] : pb.nav;
                        if (entryCount[a] == 0) entryTicks[a] = i;
                        entryTicks[a] = entryTicks[a] * entryCount[a] / (entryCount[a] + 1) + i * 1.0 / (entryCount[a] + 1);
                        entryCount[a]++;
                        if (peak[a] < px[a][i]) peak[a] = px[a][i];
                        pendingBuys.RemoveAt(q);
                        pendingEvents++;
                    }
                }
                for (int q = pendingSells.Count - 1; q >= 0; q--)
                {
                    if (pendingSells[q].arrivalIdx <= i) { cash += pendingSells[q].amount; pendingSells.RemoveAt(q); pendingEvents++; }
                }
                // 用当日收盘价计算权益
                double EquityNow = cash;
                for (int a = 0; a < assets.Length; a++) EquityNow += shares[a] * px[a][i];
                foreach (PendingBuy pb in pendingBuys) EquityNow += pb.shares * px[pb.asset][i];
                foreach (PendingSell ps in pendingSells) EquityNow += ps.amount;
                double hardFloor = Math.Min(cash, minCashReserve);

                // 止损 / 盘中止盈 / 移动止盈
                for (int a = 0; a < assets.Length; a++)
                {
                    if (shares[a] <= 0 || avgCost[a] <= 0) continue;
                    double price = px[a][i];
                    if (peak[a] < price) peak[a] = price;
                    double gain = price / avgCost[a] - 1.0;
                    double dd = peak[a] > 0 ? 1.0 - price / peak[a] : 0.0;
                    if (gain <= -0.15)
                    {
                        SellAsset(a, shares[a], price, dates[i], i, assets, shares, ref cash, pendingSells, r, "止损(-15%)", ref totalFees, ref totalTraded, ref tradeCount, ref closedCount, feeMult, etfFeeRate, entryTicks, entryCount, stopCooldown);
                        stopLoss++; cooldownUntil[a] = i + stopCooldown;
                    }
                    else if (cfg.takeProfitEnabled && gain >= 0.16 && tpStage[a] == 0)
                    {
                        double qty = shares[a] * 0.5;
                        SellAsset(a, qty, price, dates[i], i, assets, shares, ref cash, pendingSells, r, "止盈(+16%)", ref totalFees, ref totalTraded, ref tradeCount, ref closedCount, feeMult, etfFeeRate, entryTicks, entryCount, 2);
                        tpStage[a] = 1; takeProfit++;
                    }
                    else if (cfg.takeProfitEnabled && gain >= 0.32 && tpStage[a] == 1)
                    {
                        double qty = shares[a] * 0.5;
                        SellAsset(a, qty, price, dates[i], i, assets, shares, ref cash, pendingSells, r, "止盈(+32%)", ref totalFees, ref totalTraded, ref tradeCount, ref closedCount, feeMult, etfFeeRate, entryTicks, entryCount, 2);
                        tpStage[a] = 2; takeProfit++;
                    }
                    else if (cfg.takeProfitEnabled && gain > 0.02 && dd >= trailing)
                    {
                        SellAsset(a, shares[a], price, dates[i], i, assets, shares, ref cash, pendingSells, r, "移动止盈回撤", ref totalFees, ref totalTraded, ref tradeCount, ref closedCount, feeMult, etfFeeRate, entryTicks, entryCount, stopCooldown);
                        takeProfit++; cooldownUntil[a] = i + stopCooldown;
                    }
                }

                // 分批建仓：剩余缺口 ÷ 剩余交易日；不参与未来函数（只用当日及以前）
                if (entryRemain > 0)
                {
                    EquityNow = cash;
                    for (int a = 0; a < assets.Length; a++) EquityNow += shares[a] * px[a][i];
                    foreach (PendingBuy pb in pendingBuys) EquityNow += pb.shares * px[pb.asset][i];
                    foreach (PendingSell ps in pendingSells) EquityNow += ps.amount;
                    for (int a = 0; a < assets.Length; a++)
                    {
                        if (assets[a].weight <= 0 || cooldownUntil[a] > i) continue;
                        double committed = shares[a] * px[a][i];
                        foreach (PendingBuy pb in pendingBuys) if (pb.asset == a) committed += pb.shares * px[a][i];
                        double gap = assets[a].weight * EquityNow - committed;
                        if (gap <= Math.Max(50.0, minTrade / 2.0)) continue;
                        double budget = gap / entryRemain;
                        double avail = cash - hardFloor;
                        if (budget > avail) budget = avail;
                        if (budget < 50.0) continue;
                        BuyAsset(a, budget, px[a][i], dates[i], i, assets, ref cash, pendingBuys, r, "分批建仓 " + (batchDays - entryRemain + 1) + "/" + batchDays, ref totalFees, ref totalTraded, ref tradeCount, feeMult, etfFeeRate);
                    }
                    entryRemain--;
                }
                else if (i > 0 && i % 20 == 0)
                {
                    EquityNow = cash;
                    for (int a = 0; a < assets.Length; a++) EquityNow += shares[a] * px[a][i];
                    foreach (PendingBuy pb in pendingBuys) EquityNow += pb.shares * px[pb.asset][i];
                    foreach (PendingSell ps in pendingSells) EquityNow += ps.amount;
                    // 先减超配
                    for (int a = 0; a < assets.Length; a++)
                    {
                        if (shares[a] <= 0 || cooldownUntil[a] > i) continue;
                        double targetVal = assets[a].weight * EquityNow;
                        double curVal = shares[a] * px[a][i];
                        if (curVal > targetVal + band * EquityNow)
                        {
                            double excessVal = curVal - targetVal;
                            double qty = Math.Min(shares[a], excessVal / px[a][i]);
                            if (qty * px[a][i] >= minTrade)
                            {
                                SellAsset(a, qty, px[a][i], dates[i], i, assets, shares, ref cash, pendingSells, r, "再平衡减仓", ref totalFees, ref totalTraded, ref tradeCount, ref closedCount, feeMult, etfFeeRate, entryTicks, entryCount, 2);
                                rebalanceCount++;
                            }
                        }
                    }
                    // 再加低配（不花在途赎回资金）
                    for (int a = 0; a < assets.Length; a++)
                    {
                        if (assets[a].weight <= 0 || cooldownUntil[a] > i) continue;
                        double committed = shares[a] * px[a][i];
                        foreach (PendingBuy pb in pendingBuys) if (pb.asset == a) committed += pb.shares * px[a][i];
                        double targetVal = assets[a].weight * EquityNow;
                        double gap = targetVal - committed;
                        if (gap > Math.Max(minTrade, band * 0.5 * EquityNow))
                        {
                            double budget = Math.Min(gap, cash - hardFloor);
                            if (budget >= minTrade)
                            {
                                BuyAsset(a, budget, px[a][i], dates[i], i, assets, ref cash, pendingBuys, r, "再平衡加仓", ref totalFees, ref totalTraded, ref tradeCount, feeMult, etfFeeRate);
                                rebalanceCount++;
                            }
                        }
                    }
                }

                double eqEnd = cash;
                for (int a = 0; a < assets.Length; a++) eqEnd += shares[a] * px[a][i];
                foreach (PendingBuy pb in pendingBuys) eqEnd += pb.shares * px[pb.asset][i];
                foreach (PendingSell ps in pendingSells) eqEnd += ps.amount;
                eq.Add(eqEnd);
            }
            r.ok = true; r.startDate = dates[0]; r.endDate = dates[n - 1]; r.days = n; r.initialCapital = capital; r.finalEquity = eq[n - 1];
            r.equity = eq; r.trades = tradeCount; r.closedTrades = closedCount;
            r.rebalanceCount = rebalanceCount; r.stopLossCount = stopLoss; r.takeProfitCount = takeProfit; r.pendingEvents = pendingEvents;
            r.totalReturn = (eq[n - 1] / capital - 1.0) * 100.0;
            r.annReturn = (Math.Pow(Math.Max(0.0001, eq[n - 1] / capital), 252.0 / Math.Max(1, n)) - 1.0) * 100.0;
            r.maxDrawdown = MaxDd(eq);
            List<double> rets = QpV44Math.ReturnsFromEquity(eq);
            double sd = QpV44Math.Std(rets);
            r.sharpe = (QpV44Math.Finite(sd) && sd > 1e-12) ? (r.annReturn - 1.5) / (sd * Math.Sqrt(252.0) * 100.0) : double.NaN;
            double exSum = 0, down = 0;
            for (int i = 0; i < rets.Count; i++) { double ex = rets[i] - 0.015 / 252.0; exSum += ex; if (ex < 0) down += ex * ex; }
            double ddev = rets.Count > 0 && down > 0 ? Math.Sqrt(down / rets.Count) * Math.Sqrt(252.0) : double.NaN;
            r.sortino = (QpV44Math.Finite(ddev) && ddev > 1e-12) ? ((exSum / Math.Max(1, rets.Count)) * 252.0) / ddev : double.NaN;
            r.calmar = r.maxDrawdown > 1e-9 ? r.annReturn / r.maxDrawdown : double.NaN;
            r.turnoverMultiple = totalTraded / Math.Max(1e-9, capital);
            r.totalFeePct = totalFees / Math.Max(1e-9, capital) * 100.0;
            r.notes.Add("组合级近似口径：按 plan.json 目标权重/核心卫星上限/前二大上限/现金模式 neutral 目标现金比例、分批建仓（auto/fixed/once）、每 20 交易日再平衡、止损-15%、止盈+16%/+32% 各卖 50%、移动止盈回撤、冷静期 " + stopCooldown + " 日。");
            r.notes.Add("交易确认：场外基金买入 T+1 确认、卖出 T+2 到账；ETF 买入 T+1 可用、卖出 T+1 到账；在途资金计入权益但不可用于买入；赎回费按持有自然日分档（<7天1.5%/ <30天1%/ <180天0.5%/≥180天0）；申购费外扣，ETF 简化双边 " + (etfFeeRate * 100).ToString("F2", CultureInfo.InvariantCulture) + "%。");
            r.notes.Add("未完全复刻的部分：人工闸门/消息面/盘中限价/基金净值精确到日、红利再投与税费；结果是规则近似回测，不代表未来收益。");
            r.notes.Add("分批方式：" + (batchDays == 1 ? "一次性" : "跨 " + batchDays + " 个交易日") + "；初始资金 " + capital.ToString("F2", CultureInfo.InvariantCulture) + "；目标现金比例 " + (cashRatioTarget * 100).ToString("F1", CultureInfo.InvariantCulture) + "%。");
            return r;
        }

        static void BuyAsset(int a, double budget, double price, string date, int i, QpPfAssetInput[] assets, ref double cash, List<PendingBuy> pendingBuys,
            QpPortfolioBacktestResult r, string reason, ref double totalFees, ref double totalTraded, ref int tradeCount, double feeMult, double etfFeeRate)
        {
            if (budget <= 0 || price <= 0) return;
            double fee, shares;
            if (assets[a].isFund)
            {
                double net = budget / (1.0 + 0.0015 * feeMult);
                fee = budget - net; shares = net / price;
            }
            else
            {
                fee = budget * etfFeeRate; shares = (budget - fee) / price;
            }
            cash -= budget;
            PendingBuy pb = new PendingBuy();
            pb.asset = a; pb.shares = shares; pb.amount = budget; pb.nav = price; pb.date = date;
            pb.confirmIdx = i + 1; // T+1 确认/可用
            pendingBuys.Add(pb);
            totalFees += fee; totalTraded += budget; tradeCount++;
            QpPortfolioTradeRow tr = new QpPortfolioTradeRow();
            tr.date = date; tr.confirmDate = date; tr.code = assets[a].code; tr.name = assets[a].name; tr.side = "buy";
            tr.amount = budget; tr.nav = price; tr.shares = shares; tr.fee = fee; tr.reason = reason;
            r.tradeRows.Add(tr);
        }

        static void SellAsset(int a, double qty, double price, string date, int i, QpPfAssetInput[] assets, double[] shares, ref double cash,
            List<PendingSell> pendingSells, QpPortfolioBacktestResult r, string reason, ref double totalFees, ref double totalTraded, ref int tradeCount, ref int closedCount,
            double feeMult, double etfFeeRate, double[] entryTicks, int[] entryCount, int arrivalDelay)
        {
            if (qty <= 0 || qty > shares[a]) qty = shares[a];
            if (qty <= 0 || price <= 0) return;
            double gross = qty * price;
            double fee;
            if (assets[a].isFund)
            {
                double avgIdx = entryCount[a] > 0 ? entryTicks[a] : i;
                int heldDays = Math.Max(0, (int)Math.Round((i - avgIdx) * 1.4)); // 交易日近似自然日
                fee = gross * RedeemRate(heldDays, feeMult);
            }
            else fee = gross * etfFeeRate;
            double proceeds = gross - fee;
            shares[a] -= qty;
            if (shares[a] < 1e-8) { shares[a] = 0; entryCount[a] = 0; }
            PendingSell ps = new PendingSell();
            ps.amount = proceeds;
            ps.arrivalIdx = i + (assets[a].isFund ? 2 : 1);
            pendingSells.Add(ps);
            totalFees += fee; totalTraded += gross; tradeCount++; closedCount++;
            QpPortfolioTradeRow tr = new QpPortfolioTradeRow();
            tr.date = date; tr.confirmDate = date; tr.code = assets[a].code; tr.name = assets[a].name; tr.side = "sell";
            tr.amount = gross; tr.nav = price; tr.shares = qty; tr.fee = fee; tr.reason = reason;
            r.tradeRows.Add(tr);
        }

        static double MaxDd(List<double> eq)
        {
            double peak = double.MinValue, mdd = 0;
            foreach (double v in eq) { if (v > peak) peak = v; if (peak > 0) { double dd = (peak - v) / peak * 100.0; if (dd > mdd) mdd = dd; } }
            return mdd;
        }

        public static string BuildReport(QpPortfolioBacktestResult r)
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("枢机 · 组合级回测（v4.4 · 按 plan.json 关键规则近似 · 只读）");
            if (r == null || !r.ok) return b.AppendLine("尚无组合回测结果" + (r != null && !string.IsNullOrEmpty(r.error) ? "：" + r.error : "")).ToString();
            b.AppendLine("区间：" + r.startDate + " 至 " + r.endDate + " · " + r.days + " 个交易日 · 初始资金 " + r.initialCapital.ToString("F2", CultureInfo.InvariantCulture) + " · 期末权益 " + r.finalEquity.ToString("F2", CultureInfo.InvariantCulture));
            b.AppendLine("总收益 " + S(r.totalReturn, 2) + "%｜年化 " + S(r.annReturn, 2) + "%｜最大回撤 " + S(-r.maxDrawdown, 2) + "%｜Sharpe " + P(r.sharpe, 2) + "｜Sortino " + P(r.sortino, 2) + "｜Calmar " + P(r.calmar, 2));
            b.AppendLine("换手 " + P(r.turnoverMultiple, 2) + "×｜累计费用拖累 " + P(r.totalFeePct, 2) + "%｜交易 " + r.trades + " 笔｜再平衡 " + r.rebalanceCount + "｜止损 " + r.stopLossCount + "｜止盈 " + r.takeProfitCount + "｜在途确认事件 " + r.pendingEvents);
            if (r.missingAssets != null && r.missingAssets.Count > 0) b.AppendLine("缺失资产（未纳入，不补造）：" + string.Join("；", r.missingAssets.ToArray()));
            foreach (string nt in r.notes) b.AppendLine("· " + nt);
            b.AppendLine("最近交易（最多 12 笔）：");
            int start = Math.Max(0, r.tradeRows.Count - 12);
            for (int i = start; i < r.tradeRows.Count; i++)
            {
                QpPortfolioTradeRow tr = r.tradeRows[i];
                b.AppendLine("· " + tr.date + " " + (tr.side == "buy" ? "买入" : "卖出") + " " + tr.name + "（" + tr.code + "） ¥" + tr.amount.ToString("F2", CultureInfo.InvariantCulture) + " 费 " + tr.fee.ToString("F2", CultureInfo.InvariantCulture) + " · " + tr.reason);
            }
            return b.ToString();
        }

        static string P(double v, int d) { return QpV44Math.Finite(v) ? v.ToString("F" + d, CultureInfo.InvariantCulture) : "—"; }
        static string S(double v, int d) { if (!QpV44Math.Finite(v)) return "—"; return (v >= 0 ? "+" : "") + v.ToString("F" + d, CultureInfo.InvariantCulture); }
    }

    // ---------- P1 试验登记表与锁箱验证 ----------
    class QpTrialEntry
    {
        public string id = "", at = "", ruleVersion = "", module = "", description = "", note = "";
        public List<string> changedFields = new List<string>();
    }

    class QpTrialRegistryDoc
    {
        public string schemaVersion = "qp.trial.v1";
        public string updatedAt = "";
        public int priorTrialCount = 21; // v4.4 基线：3 策略 × 7 核心资产 = 21 个固定参数配置
        public List<QpTrialEntry> entries = new List<QpTrialEntry>();
    }

    static class QpTrialRegistryService
    {
        public static string Dir { get { return Path.Combine(Store.DataRoot, "research"); } }
        public static string PathFile { get { return Path.Combine(Dir, "trial_registry.json"); } }

        public static QpTrialRegistryDoc Load()
        {
            try
            {
                if (!File.Exists(PathFile)) return new QpTrialRegistryDoc();
                QpTrialRegistryDoc d = Api.Deserialize<QpTrialRegistryDoc>(File.ReadAllText(PathFile, Encoding.UTF8));
                if (d == null) d = new QpTrialRegistryDoc();
                if (d.entries == null) d.entries = new List<QpTrialEntry>();
                if (d.priorTrialCount < 1) d.priorTrialCount = 21;
                return d;
            }
            catch { return new QpTrialRegistryDoc(); }
        }

        public static void Save(QpTrialRegistryDoc d)
        {
            if (d == null) d = new QpTrialRegistryDoc();
            Directory.CreateDirectory(Dir);
            d.updatedAt = QpClock.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            File.WriteAllText(PathFile, Api.Serialize(d), new UTF8Encoding(false));
        }

        public static int EffectiveTrialCount()
        {
            QpTrialRegistryDoc d = Load();
            return Math.Max(1, d.priorTrialCount + (d.entries == null ? 0 : d.entries.Count));
        }

        public static QpTrialEntry RecordTrial(string module, string description, string changedFieldsText, string note)
        {
            QpTrialRegistryDoc d = Load();
            QpTrialEntry e = new QpTrialEntry();
            e.id = "trial-" + QpClock.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            e.at = QpClock.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            e.ruleVersion = QpResearchV44Service.RuleVersion;
            e.module = module ?? ""; e.description = description ?? ""; e.note = note ?? "";
            if (!string.IsNullOrEmpty(changedFieldsText))
            {
                string[] parts = changedFieldsText.Split(new char[] { ',', '，', ';', '；' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (string pt in parts) e.changedFields.Add(pt.Trim());
            }
            d.entries.Add(e);
            Save(d);
            return e;
        }

        public static string SummaryText()
        {
            QpTrialRegistryDoc d = Load();
            StringBuilder sb = new StringBuilder();
            sb.Append("试验登记：有效试验次数 " + (d.priorTrialCount + d.entries.Count) + "（基线 " + d.priorTrialCount + " + 记录 " + d.entries.Count + "）");
            if (d.entries.Count > 0)
            {
                QpTrialEntry last = d.entries[d.entries.Count - 1];
                sb.Append(" · 最近 " + last.at + " " + last.module + "：" + last.description);
            }
            return sb.ToString();
        }
    }

    class QpLockboxDoc
    {
        public string schemaVersion = "qp.lockbox.v1";
        public string id = "";
        public string createdAt = "";
        public string ruleVersion = "";
        public string startDate = "", endDate = "";
        public string panelStart = "", panelEnd = "";
        public string panelFingerprint = "";
        public string openedAt = "";
        public int openedCount;
        public bool invalidated;
        public string invalidationReason = "";
        public string resultSummary = "";
    }

    class QpLockboxResult
    {
        public bool allowed;
        public string status = "";
        public string message = "";
        public QpLockboxDoc doc;
        public QpFactorEvalReport eval;
    }

    static class QpLockboxService
    {
        public static string PathFile { get { return Path.Combine(QpTrialRegistryService.Dir, "lockbox.json"); } }

        public static QpLockboxDoc Load()
        {
            try
            {
                if (!File.Exists(PathFile)) return null;
                return Api.Deserialize<QpLockboxDoc>(File.ReadAllText(PathFile, Encoding.UTF8));
            }
            catch { return null; }
        }

        public static void Save(QpLockboxDoc d)
        {
            if (d == null) return;
            Directory.CreateDirectory(QpTrialRegistryService.Dir);
            File.WriteAllText(PathFile, Api.Serialize(d), new UTF8Encoding(false));
        }

        static string Fingerprint(QpFactorPanel panel)
        {
            string s = (panel == null ? "" : (panel.symbols.Count + "|" + panel.startDate + "|" + panel.endDate + "|" + panel.tradingDays + "|" + panel.points.Count));
            uint h = 2166136261u;
            for (int i = 0; i < s.Length; i++) { h ^= s[i]; h *= 16777619u; }
            return h.ToString("x8", CultureInfo.InvariantCulture);
        }

        public static QpFactorPanel RestrictPanel(QpFactorPanel panel, string start, string end)
        {
            QpFactorPanel p = new QpFactorPanel();
            p.symbols = new List<string>(panel.symbols);
            p.source = panel.source + "｜锁箱区间 " + start + "~" + end;
            p.startDate = start; p.endDate = end; p.universeTotal = panel.universeTotal; p.universeLoaded = panel.universeLoaded;
            Dictionary<string, HashSet<string>> datesByCode = new Dictionary<string, HashSet<string>>();
            foreach (QpFactorPoint pt in panel.points)
            {
                if (pt == null || string.CompareOrdinal(pt.date, start) < 0 || string.CompareOrdinal(pt.date, end) > 0) continue;
                p.points.Add(pt);
                HashSet<string> ds;
                if (!datesByCode.TryGetValue(pt.date, out ds)) { ds = new HashSet<string>(); datesByCode[pt.date] = ds; }
                ds.Add(pt.code);
            }
            p.tradingDays = datesByCode.Count;
            foreach (HashSet<string> ds in datesByCode.Values) if (ds.Count >= QpFactorResearchService.MinCrossSection) p.filledDays++;
            return p;
        }

        static void ChooseWindow(QpFactorPanel panel, out string start, out string end)
        {
            end = panel.endDate; start = panel.startDate;
            DateTime endDt;
            if (!DateTime.TryParse(end, CultureInfo.InvariantCulture, DateTimeStyles.None, out endDt))
            {
                List<string> dates = new List<string>();
                foreach (QpFactorPoint p in panel.points) if (!string.IsNullOrEmpty(p.date) && !dates.Contains(p.date)) dates.Add(p.date);
                dates.Sort(StringComparer.Ordinal);
                if (dates.Count > 0) { end = dates[dates.Count - 1]; start = dates[Math.Max(0, dates.Count * 4 / 5)]; }
                return;
            }
            DateTime yearAgo = endDt.AddYears(-1);
            string cutoff = yearAgo.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            List<string> ds2 = new List<string>();
            foreach (QpFactorPoint p in panel.points) if (!string.IsNullOrEmpty(p.date) && string.CompareOrdinal(p.date, cutoff) > 0 && string.CompareOrdinal(p.date, end) <= 0) { if (!ds2.Contains(p.date)) ds2.Add(p.date); }
            ds2.Sort(StringComparer.Ordinal);
            if (ds2.Count >= Math.Max(20, panel.tradingDays / 5)) start = ds2[0];
            else
            {
                // 数据不足一年：退化为最后 20% 交易日
                List<string> all = new List<string>();
                foreach (QpFactorPoint p in panel.points) if (!string.IsNullOrEmpty(p.date) && !all.Contains(p.date)) all.Add(p.date);
                all.Sort(StringComparer.Ordinal);
                start = all.Count > 0 ? all[Math.Min(all.Count - 1, all.Count * 4 / 5)] : panel.startDate;
            }
        }

        public static bool IsRuleMismatch(string docRuleVersion, string ruleVersion)
        {
            return !string.IsNullOrEmpty(docRuleVersion) && docRuleVersion != ruleVersion;
        }

        public static QpLockboxResult RunLockbox(QpFactorPanel panel, string ruleVersion)
        {
            QpLockboxResult res = new QpLockboxResult();
            if (panel == null || panel.points.Count == 0) { res.message = "面板为空，无法锁定锁箱"; return res; }
            QpLockboxDoc doc = Load();
            if (doc != null && IsRuleMismatch(doc.ruleVersion, ruleVersion))
            {
                if (!doc.invalidated)
                {
                    doc.invalidated = true;
                    doc.invalidationReason = "规则版本由 " + doc.ruleVersion + " 变为 " + ruleVersion + "；旧锁箱只能作废，须显式新建";
                    Save(doc);
                }
                res.doc = doc; res.allowed = false; res.status = "invalidated";
                res.message = "规则已变更，锁箱 " + doc.id + " 已作废；需显式新建锁箱（--newlockbox）后才能继续使用锁箱验证。";
                return res;
            }
            if (doc == null)
            {
                return CreateNewLockbox(panel, ruleVersion, "首次创建并一次性打开");
            }
            res.doc = doc;
            if (doc.invalidated) { res.allowed = false; res.status = "invalidated"; res.message = "锁箱 " + doc.id + " 已失效：" + doc.invalidationReason + "；须显式新建。"; return res; }
            res.allowed = true; res.status = "opened";
            res.message = "锁箱 " + doc.id + " 已于 " + doc.openedAt + " 打开一次（区间 " + doc.startDate + "~" + doc.endDate + "）；结果冻结只读，不重复调参。";
            return res;
        }

        public static QpLockboxResult CreateNewLockbox(QpFactorPanel panel, string ruleVersion, string note)
        {
            QpLockboxResult res = new QpLockboxResult();
            if (panel == null || panel.points.Count == 0) { res.message = "面板为空，无法新建锁箱"; return res; }
            string start, end;
            ChooseWindow(panel, out start, out end);
            QpFactorPanel restricted = RestrictPanel(panel, start, end);
            QpFactorEvalReport ev = QpFactorResearchService.EvaluatePanel(restricted);
            QpLockboxDoc doc = new QpLockboxDoc();
            doc.id = "lock-" + QpClock.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            doc.createdAt = QpClock.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            doc.ruleVersion = ruleVersion;
            doc.startDate = start; doc.endDate = end; doc.panelStart = panel.startDate; doc.panelEnd = panel.endDate;
            doc.panelFingerprint = Fingerprint(panel);
            doc.openedAt = doc.createdAt; doc.openedCount = 1;
            QpFactorHorizonStat best = null;
            if (ev != null && ev.factors != null)
            {
                foreach (QpFactorEvalRow row in ev.factors)
                {
                    if (row == null || row.stats == null) continue;
                    foreach (QpFactorHorizonStat st in row.stats)
                    {
                        if (st == null || st.horizon != 20 || st.days <= 0) continue;
                        if (best == null || Math.Abs(st.rankIC) > Math.Abs(best.rankIC)) best = st;
                    }
                }
            }
            doc.resultSummary = "锁箱 " + ev.symbols + " 标的 · " + ev.tradingDays + " 交易日 · " + (best == null ? "样本不足" : ("20日 |RankIC| 最高 " + Math.Abs(best.rankIC).ToString("F3", CultureInfo.InvariantCulture) + " · 覆盖 " + (best.coverage * 100).ToString("F0", CultureInfo.InvariantCulture) + "%")) + (string.IsNullOrEmpty(note) ? "" : " · " + note);
            Save(doc);
            res.allowed = true; res.status = "created"; res.doc = doc; res.eval = ev;
            res.message = "已新建并一次性打开锁箱 " + doc.id + "（" + start + "~" + end + "）：" + doc.resultSummary + "；规则冻结后可继续常规研究，但锁箱结果不再重跑。";
            return res;
        }
    }

    // ---------- P2 纸面模拟盘前向验证（只读读取 data\paper，不改动） ----------
    class QpForwardValidationReport
    {
        public string generatedAt = "";
        public bool hasData;
        public string startDate = "", endDate = "";
        public int days;
        public double weeks;
        public int closedTrades, wins, followOrders, manualOrders, pendingOrders, activeDays, followDays;
        public double winRate = double.NaN;
        public double triggerRatePct = double.NaN;
        public double totalFees = double.NaN, feePct = double.NaN, avgFeeRatePct = double.NaN;
        public double feeEstimatedRatio = double.NaN;
        public double avgSlippagePct = double.NaN;
        public int slippageSamples;
        public double maxDrawdownPct = double.NaN, totalReturnPct = double.NaN, benchReturnPct = double.NaN, excessPct = double.NaN;
        public double expectedMaxDrawdownPct = double.NaN, drawdownDeviationPct = double.NaN;
        public bool sampleSufficient, gatePassed;
        public string sampleNote = "", gateNote = "";
        public List<string> notes = new List<string>();
    }

    static class QpForwardValidationService
    {
        static string Dt(string s) { return string.IsNullOrEmpty(s) ? "" : s; }

        public static QpForwardValidationReport Build(double expectedMaxDrawdownPct)
        {
            QpForwardValidationReport r = new QpForwardValidationReport();
            r.generatedAt = QpClock.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            r.expectedMaxDrawdownPct = expectedMaxDrawdownPct;
            try
            {
                PaperConfig cfg = null; PaperAccount acc = null;
                string cfgPath = PaperStore.ConfigPath, accPath = PaperStore.AccountPath;
                if (File.Exists(cfgPath)) { try { cfg = Api.Deserialize<PaperConfig>(File.ReadAllText(cfgPath, Encoding.UTF8)); } catch { } }
                if (File.Exists(accPath)) { try { acc = Api.Deserialize<PaperAccount>(File.ReadAllText(accPath, Encoding.UTF8)); } catch { } }
                List<PaperOrder> orders = PaperStore.LoadOrders();
                List<PaperEquityPoint> eq = PaperStore.LoadEquity();
                r.hasData = cfg != null || acc != null || (orders != null && orders.Count > 0) || (eq != null && eq.Count > 0);
                if (!r.hasData)
                {
                    r.sampleNote = "尚无纸面模拟记录（data\\paper 未建立）；前向验证未开始，任何新因子/策略不得进入正式操作单。";
                    r.gateNote = "门槛：至少 8 周或 20 笔已平仓模拟交易；当前 0/8 周、0/20 笔。";
                    r.notes.Add("纸面模拟盘独立于真实账本；前向验证通过前不自动调权。");
                    return r;
                }
                if (orders == null) orders = new List<PaperOrder>();
                if (eq == null) eq = new List<PaperEquityPoint>();
                double initial = acc != null && acc.initialCash > 0 ? acc.initialCash : (cfg != null && cfg.initialCash > 0 ? cfg.initialCash : 10000.0);
                r.startDate = cfg != null ? Dt(cfg.startDate) : "";
                if (string.IsNullOrEmpty(r.startDate) && eq.Count > 0) r.startDate = Dt(eq[0].date);
                if (string.IsNullOrEmpty(r.startDate) && orders.Count > 0) r.startDate = Dt(orders[0].tradeDate);
                if (string.IsNullOrEmpty(r.startDate) && acc != null) r.startDate = Dt(acc.startDate);
                r.endDate = eq.Count > 0 ? Dt(eq[eq.Count - 1].date) : "";
                if (string.IsNullOrEmpty(r.endDate) && orders.Count > 0) r.endDate = Dt(orders[orders.Count - 1].tradeDate);
                if (string.IsNullOrEmpty(r.endDate) && acc != null) r.endDate = Dt(acc.updatedAt);
                DateTime sdt, edt;
                bool sOk = DateTime.TryParse(r.startDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out sdt);
                bool eOk = DateTime.TryParse(r.endDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out edt);
                if (sOk && eOk && edt > sdt) { r.days = (int)(edt - sdt).TotalDays; r.weeks = r.days / 7.0; }
                else if (sOk && !eOk) { r.days = 0; r.weeks = 0; }

                foreach (PaperOrder o in orders)
                {
                    if (o == null) continue;
                    if (o.status == "pending_confirm" || o.status == "pending_arrival") r.pendingOrders++;
                    if (o.status == "confirmed" && o.side == "sell")
                    {
                        r.closedTrades++;
                        if (o.realizedPnl > 0) r.wins++;
                    }
                    if (o.source == "follow") r.followOrders++; else r.manualOrders++;
                    if (o.side == "sell" && o.status == "confirmed" && o.estimatedProceeds > 0 && o.proceeds > 0)
                    {
                        double slip = (o.proceeds / o.estimatedProceeds - 1.0) * 100.0;
                        if (QpV44Math.Finite(slip)) { r.avgSlippagePct += slip; r.slippageSamples++; }
                    }
                    double fee = o.fee;
                    if (QpV44Math.Finite(fee)) r.totalFees += fee;
                }
                if (r.slippageSamples > 0) r.avgSlippagePct /= r.slippageSamples;
                else r.avgSlippagePct = double.NaN;
                r.winRate = r.closedTrades > 0 ? (double)r.wins / r.closedTrades * 100.0 : double.NaN;
                if (acc != null && acc.totalFees > 0)
                {
                    // 账户累计费用更完整（含已平仓/在途费用，按订单费用合计防止重复）
                    double orderFee = 0; foreach (PaperOrder o in orders) if (o != null && QpV44Math.Finite(o.fee)) orderFee += o.fee;
                    if (orderFee <= 0) r.totalFees = acc.totalFees;
                }
                if (!QpV44Math.Finite(r.totalFees)) r.totalFees = 0;
                double filledAmount = 0; int estCnt = 0, orderCnt = 0;
                foreach (PaperOrder o in orders)
                {
                    if (o == null) continue;
                    orderCnt++;
                    if (o.feeEstimated) estCnt++;
                    if (o.status != "cancelled" && o.status != "rejected" && QpV44Math.Finite(o.amount)) filledAmount += o.amount;
                }
                r.feePct = r.totalFees / Math.Max(1e-9, initial) * 100.0;
                r.avgFeeRatePct = filledAmount > 0 ? r.totalFees / filledAmount * 100.0 : double.NaN;
                r.feeEstimatedRatio = orderCnt > 0 ? (double)estCnt / orderCnt : double.NaN;
                HashSet<string> activeDates = new HashSet<string>();
                foreach (PaperEquityPoint p in eq) if (p != null && !string.IsNullOrEmpty(p.date)) activeDates.Add(p.date);
                HashSet<string> followDates = new HashSet<string>();
                foreach (PaperOrder o in orders) if (o != null && o.source == "follow" && !string.IsNullOrEmpty(o.planDate)) followDates.Add(o.planDate);
                r.activeDays = activeDates.Count; r.followDays = followDates.Count;
                r.triggerRatePct = r.activeDays > 0 ? (double)r.followDays / r.activeDays * 100.0 : double.NaN;
                // 回撤与收益
                double peak = double.MinValue, mdd = 0; List<double> vals = new List<double>();
                foreach (PaperEquityPoint p in eq)
                {
                    if (p == null) continue;
                    double v = p.equity;
                    if (!QpV44Math.Finite(v) || v <= 0 && p.equity == 0) continue;
                    // equity 为 0 可能是尚未建仓；仍纳入峰值回撤（0 时回撤 100% 不合理，跳过 <=0）
                    if (v <= 0) continue;
                    vals.Add(v);
                    if (v > peak) peak = v;
                    if (peak > 0 && peak > 1e-9) { double dd = (peak - v) / peak * 100.0; if (dd > mdd) mdd = dd; }
                }
                r.maxDrawdownPct = vals.Count > 1 ? mdd : double.NaN;
                if (vals.Count > 0) r.totalReturnPct = (vals[vals.Count - 1] / initial - 1.0) * 100.0;
                if (eq.Count > 0 && eq[0].hs300Close > 0 && eq[eq.Count - 1].hs300Close > 0)
                    r.benchReturnPct = (eq[eq.Count - 1].hs300Close / eq[0].hs300Close - 1.0) * 100.0;
                if (QpV44Math.Finite(r.totalReturnPct) && QpV44Math.Finite(r.benchReturnPct)) r.excessPct = r.totalReturnPct - r.benchReturnPct;
                if (QpV44Math.Finite(r.maxDrawdownPct) && QpV44Math.Finite(expectedMaxDrawdownPct))
                    r.drawdownDeviationPct = r.maxDrawdownPct - expectedMaxDrawdownPct;
                r.sampleSufficient = r.weeks >= 8.0 || r.closedTrades >= 20;
                r.sampleNote = r.sampleSufficient
                    ? ("样本达到前向验证门槛（已运行 " + r.weeks.ToString("F1", CultureInfo.InvariantCulture) + " 周 / 已平仓 " + r.closedTrades + " 笔；满足 ≥8 周或 ≥20 笔之一）。")
                    : ("样本不足：已运行 " + r.weeks.ToString("F1", CultureInfo.InvariantCulture) + "/8 周、已平仓 " + r.closedTrades + "/20 笔（满足其一即可）。");
                bool ddOk = !QpV44Math.Finite(r.drawdownDeviationPct) || r.drawdownDeviationPct <= 20.0;
                r.gatePassed = r.hasData && r.sampleSufficient && ddOk;
                r.gateNote = "门槛：≥8 周或 ≥20 笔已平仓；回撤偏差≤20 个百分点（无回测基准时不判）；当前 " + (r.gatePassed ? "通过" : "未通过") + (QpV44Math.Finite(r.drawdownDeviationPct) ? ("，回撤偏差 " + (r.drawdownDeviationPct >= 0 ? "+" : "") + r.drawdownDeviationPct.ToString("F1", CultureInfo.InvariantCulture) + "pp") : "；回撤基准缺失");
                r.notes.Add("纸面模拟盘独立于真实账本，前向验证只读统计，不改操作单、不自动调权。");
                r.notes.Add("触发率口径：有自动跟单单据的 planDate 数 ÷ 有权益记录的交易日数；滑点口径：已确认卖出单实际到账相对预估到账的偏差均值（无样本计 —）。");
            }
            catch (Exception ex)
            {
                r.notes.Add("读取纸面模拟数据失败：" + ex.Message);
                r.sampleNote = "前向验证读取失败，按样本不足处理（fail-closed）。";
                r.gateNote = "门槛未通过：" + ex.Message;
                r.gatePassed = false;
            }
            return r;
        }

        public static string BuildReport(QpForwardValidationReport f, List<QpOrderAttributionRow> attributions, QpPromotionDoc promotions, List<string> failures)
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("枢机 · 纸面模拟前向验证与因子归因（v4.4 · P2 只读）");
            if (f == null) return b.AppendLine("尚无前向验证结果").ToString();
            b.AppendLine("生成时间：" + f.generatedAt);
            b.AppendLine("【一、纸面模拟盘前向样本外】");
            b.AppendLine("区间：" + (string.IsNullOrEmpty(f.startDate) ? "—" : f.startDate) + " 至 " + (string.IsNullOrEmpty(f.endDate) ? "—" : f.endDate) + " · " + f.weeks.ToString("F1", CultureInfo.InvariantCulture) + " 周 · 已平仓 " + f.closedTrades + " 笔 · 胜率 " + P(f.winRate, 1) + "%");
            b.AppendLine("触发率（自动跟单日/活跃交易日）：" + P(f.triggerRatePct, 1) + "%（" + f.followDays + "/" + f.activeDays + "）· 自动跟单 " + f.followOrders + " 笔 · 手动 " + f.manualOrders + " 笔 · 在途 " + f.pendingOrders + " 笔");
            b.AppendLine("费用：" + (QpV44Math.Finite(f.totalFees) ? f.totalFees.ToString("F2", CultureInfo.InvariantCulture) : "—") + " 元（占初始 " + P(f.feePct, 2) + "% · 平均费率 " + P(f.avgFeeRatePct, 3) + "% · 预估费单占比 " + P(f.feeEstimatedRatio * 100.0, 0) + "%）");
            b.AppendLine("滑点：" + (f.slippageSamples > 0 ? (S(f.avgSlippagePct, 2) + "%（样本 " + f.slippageSamples + " 笔）") : "无预估到账样本") + " · 收益 " + S(f.totalReturnPct, 2) + "% · 同期沪深300 " + S(f.benchReturnPct, 2) + "% · 超额 " + S(f.excessPct, 2) + "%");
            b.AppendLine("实际最大回撤 " + P(f.maxDrawdownPct, 2) + "% · 回测基准回撤 " + P(f.expectedMaxDrawdownPct, 2) + "% · 偏差 " + (QpV44Math.Finite(f.drawdownDeviationPct) ? S(f.drawdownDeviationPct, 2) + "pp" : "—"));
            b.AppendLine("样本门槛：" + f.sampleNote);
            b.AppendLine("前向闸门：" + f.gateNote);
            foreach (string n in f.notes) if (!string.IsNullOrEmpty(n)) b.AppendLine("· " + n);
            b.AppendLine();
            b.AppendLine("【二、操作单 / 目标配置 因子归因（研究暴露，不是实际收益归因）】");
            if (attributions == null || attributions.Count == 0) b.AppendLine("· 无可归因的操作单或目标配置（需先生成操作单并更新体检以生成因子快照）。");
            else
            {
                b.AppendLine("类型    标的                         方向  权重口径     主要驱动因子（贡献/分位）                              失效/未过门槛因子");
                foreach (QpOrderAttributionRow a in attributions)
                {
                    b.AppendLine(Pad(a.kind == "target" ? "目标" : "操作单", 6) + " " + Pad((a.name + "(" + a.code + ")"), 28) + " " + Pad(a.side, 5) + " " + Pad(P(a.weightPct, 1) + "%", 10) + " " + Pad(string.IsNullOrEmpty(a.topFactors) ? "—" : a.topFactors, 52) + " " + (string.IsNullOrEmpty(a.failedFactors) ? "—" : a.failedFactors) + (string.IsNullOrEmpty(a.note) ? "" : " · " + a.note));
                }
            }
            b.AppendLine();
            b.AppendLine("【三、近期失效记录（证据门槛未过，只观察不改权重）】");
            if (failures == null || failures.Count == 0) b.AppendLine("· 暂无失效记录");
            else foreach (string s in failures) b.AppendLine("· " + s);
            b.AppendLine();
            b.AppendLine("【四、因子生命周期与晋升（候选→观察→试用→启用→退役；人工确认，不自动调权）】");
            if (promotions == null || promotions.items == null || promotions.items.Count == 0) b.AppendLine("· 尚无晋升记录");
            else
            {
                foreach (QpPromotionItem it in promotions.items)
                {
                    b.AppendLine("· " + Pad(it.factorId, 17) + " " + Pad(QpFactorPromotionService.Label(it.state), 6) + " 证据" + (it.evidencePassed ? "通过" : "未过") + " · 纸面前向" + (it.forwardGatePassed ? "已通过" : "未通过") + (string.IsNullOrEmpty(it.note) ? "" : " · " + it.note));
                }
                if (promotions.history != null && promotions.history.Count > 0)
                {
                    b.AppendLine("最近状态变化：");
                    int start = Math.Max(0, promotions.history.Count - 8);
                    for (int i = start; i < promotions.history.Count; i++)
                    {
                        QpPromotionHistoryItem hi = promotions.history[i];
                        b.AppendLine("  " + hi.at + " " + hi.factorId + "：" + QpFactorPromotionService.Label(hi.from) + " → " + QpFactorPromotionService.Label(hi.to) + "（" + hi.approvedBy + "）" + (string.IsNullOrEmpty(hi.note) ? "" : " " + hi.note));
                    }
                }
            }
            return b.ToString();
        }

        static string Pad(string s, int w) { s = s ?? ""; return s.Length >= w ? s : s.PadRight(w); }
        static string P(double v, int d) { return QpV44Math.Finite(v) ? v.ToString("F" + d, CultureInfo.InvariantCulture) : "—"; }
        static string S(double v, int d) { if (!QpV44Math.Finite(v)) return "—"; return (v >= 0 ? "+" : "") + v.ToString("F" + d, CultureInfo.InvariantCulture); }
    }

    // ---------- 操作单因子归因 / 晋升流程 ----------
    class QpOrderAttributionRow
    {
        public string kind = "order", code = "", name = "", side = "";
        public double weightPct = double.NaN;
        public string topFactors = "", failedFactors = "", note = "";
    }

    static class QpFactorAttributionService
    {
        static string Code6(string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            code = code.Trim().ToLowerInvariant();
            if (code.Length >= 6) return code.Substring(code.Length - 6);
            return code.PadLeft(6, '0');
        }

        static string ResolveProxyCode(PortfolioData pf, string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            string raw = code.Trim().ToLowerInvariant();
            if (raw.Length >= 6) raw = raw.Substring(raw.Length - 6);
            if (pf != null && pf.funds != null)
            {
                foreach (PortfolioFund f in pf.funds)
                {
                    if (f == null || f.code != code) continue;
                    string m, c, label;
                    if (KlineService.ResolveFundProxy(f, out m, out c, out label)) return Code6(c);
                }
            }
            return Code6(code);
        }

        public static List<QpOrderAttributionRow> Build(PlanResult pr, PlanConfig pcfg, PortfolioData pf, PortfolioState st, QpFactorEvalReport eval, QpFactorV3Result v3)
        {
            List<QpOrderAttributionRow> rows = new List<QpOrderAttributionRow>();
            QpFactorDailySnapshot snap = null;
            try
            {
                if (File.Exists(QpFactorResearchService.LatestDailyPath))
                    snap = Api.Deserialize<QpFactorDailySnapshot>(File.ReadAllText(QpFactorResearchService.LatestDailyPath, Encoding.UTF8));
            }
            catch { }
            Dictionary<string, QpFactorDailyRow> byCode = new Dictionary<string, QpFactorDailyRow>();
            if (snap != null && snap.rows != null) foreach (QpFactorDailyRow dr in snap.rows) if (dr != null && !string.IsNullOrEmpty(dr.code)) byCode[Code6(dr.code)] = dr;
            Dictionary<string, QpFactorDecision> decMap = new Dictionary<string, QpFactorDecision>();
            if (v3 != null && v3.decisions != null) foreach (QpFactorDecision d in v3.decisions) decMap[d.factorId] = d;
            Dictionary<string, double> spread20 = new Dictionary<string, double>();
            if (eval != null && eval.factors != null)
            {
                foreach (QpFactorEvalRow row in eval.factors)
                {
                    if (row == null || row.stats == null) continue;
                    foreach (QpFactorHorizonStat stat in row.stats) if (stat != null && stat.horizon == 20) { spread20[row.id] = stat.spread; break; }
                }
            }
            // 每个因子的截面排序
            Dictionary<string, double[]> sortedVals = new Dictionary<string, double[]>();
            if (snap != null && snap.rows != null)
            {
                foreach (string fid in QpFactorResearchService.ResearchIds)
                {
                    List<double> vals = new List<double>();
                    foreach (QpFactorDailyRow dr in snap.rows)
                    {
                        if (dr == null || dr.factors == null) continue;
                        double v; if (dr.factors.TryGetValue(fid, out v) && QpV44Math.Finite(v)) vals.Add(v);
                    }
                    vals.Sort(); sortedVals[fid] = vals.ToArray();
                }
            }
            List<QpOrderAttributionRow> items = new List<QpOrderAttributionRow>();
            if (pr != null && pr.orders != null && pr.orders.Count > 0)
            {
                double totalAssets = pr.totalAssets > 0 ? pr.totalAssets : (st != null ? st.TotalAmount : 0);
                foreach (PlanOrder o in pr.orders)
                {
                    if (o == null || items.Count >= 12) continue;
                    QpOrderAttributionRow a = new QpOrderAttributionRow();
                    a.kind = "order"; a.code = o.code ?? ""; a.name = o.name ?? o.code ?? ""; a.side = o.side == "buy" ? "买入" : (o.side == "sell" ? "卖出" : (o.side ?? ""));
                    double oamt = (double)o.amount;
                    if (totalAssets > 0 && QpV44Math.Finite(oamt)) a.weightPct = oamt / totalAssets * 100.0;
                    items.Add(a);
                }
            }
            if (items.Count == 0 && pcfg != null && pcfg.targets != null)
            {
                double cr = pcfg.cashRatioNeutral > 0 ? pcfg.cashRatioNeutral : 0.20;
                foreach (PlanTarget t in pcfg.targets)
                {
                    if (t == null || string.IsNullOrEmpty(t.code) || items.Count >= 10) continue;
                    QpOrderAttributionRow a = new QpOrderAttributionRow();
                    a.kind = "target"; a.code = t.code; a.name = t.code; a.side = "目标";
                    a.weightPct = t.weight * (1.0 - cr);
                    items.Add(a);
                }
            }
            foreach (QpOrderAttributionRow a in items)
            {
                string proxy = ResolveProxyCode(pf, a.code);
                QpFactorDailyRow dr;
                if (snap == null || snap.rows == null || snap.rows.Count == 0)
                {
                    a.note = "当日因子截面缺失（先更新体检生成 daily\\latest.json）"; rows.Add(a); continue;
                }
                if (!byCode.TryGetValue(proxy, out dr))
                {
                    a.note = "代理 " + proxy + " 不在当日因子截面（54 只池之外或缓存缺失）"; rows.Add(a); continue;
                }
                List<KeyValuePair<string, double>> contribs = new List<KeyValuePair<string, double>>();
                List<string> topTexts = new List<string>();
                List<string> fails = new List<string>();
                foreach (string fid in QpFactorResearchService.ResearchIds)
                {
                    double v; if (dr.factors == null || !dr.factors.TryGetValue(fid, out v) || !QpV44Math.Finite(v)) continue;
                    double[] sorted; if (!sortedVals.TryGetValue(fid, out sorted) || sorted.Length == 0) continue;
                    double pct = QpFactorV2Stats.Percentile(sorted, v);
                    if (!QpV44Math.Finite(pct)) continue;
                    double sp; spread20.TryGetValue(fid, out sp);
                    double contrib = QpV44Math.Finite(sp) ? (pct - 50.0) / 100.0 * sp : 0.0;
                    contribs.Add(new KeyValuePair<string, double>(fid, Math.Abs(contrib)));
                    if (decMap.ContainsKey(fid) && !decMap[fid].passed) fails.Add(fid);
                    // contribution signed stored separately via recompute below
                }
                contribs.Sort(delegate(KeyValuePair<string, double> x, KeyValuePair<string, double> y) { return y.Value.CompareTo(x.Value); });
                for (int k = 0; k < contribs.Count && k < 3; k++)
                {
                    string fid = contribs[k].Key;
                    double v; dr.factors.TryGetValue(fid, out v);
                    double[] sorted; sortedVals.TryGetValue(fid, out sorted);
                    double pct = sorted != null ? QpFactorV2Stats.Percentile(sorted, v) : double.NaN;
                    double sp; spread20.TryGetValue(fid, out sp);
                    double contrib = QpV44Math.Finite(sp) ? (pct - 50.0) / 100.0 * sp : 0.0;
                    topTexts.Add(fid + " " + (contrib >= 0 ? "+" : "") + contrib.ToString("F2", CultureInfo.InvariantCulture) + "pp(" + pct.ToString("F0", CultureInfo.InvariantCulture) + "%)");
                }
                a.topFactors = string.Join("；", topTexts.ToArray());
                a.failedFactors = fails.Count > 0 ? string.Join("、", fails.ToArray()) : "";
                if (snap != null) a.note = "截面 " + snap.date + (string.IsNullOrEmpty(snap.snapshotId) ? "" : " · " + snap.snapshotId);
                rows.Add(a);
            }
            return rows;
        }
    }

    class QpPromotionHistoryItem
    {
        public string at = "", factorId = "", from = "", to = "", approvedBy = "", note = "";
    }

    class QpPromotionItem
    {
        public string factorId = "", name = "", state = "candidate", note = "", updatedAt = "";
        public bool evidencePassed, forwardGatePassed;
    }

    class QpPromotionDoc
    {
        public string schemaVersion = "qp.promotion.v1";
        public string updatedAt = "";
        public List<QpPromotionItem> items = new List<QpPromotionItem>();
        public List<QpPromotionHistoryItem> history = new List<QpPromotionHistoryItem>();
    }

    static class QpFactorPromotionService
    {
        public static string PathFile { get { return Path.Combine(QpTrialRegistryService.Dir, "factor_promotion.json"); } }
        static readonly string[] ProductionIds = new string[] { "ret_20", "ma60_trend", "ma20_bias", "rsi_14", "macd_hist_norm", "vol_20", "vol_ratio", "rs_20" };

        public static string Label(string state)
        {
            if (state == "candidate") return "候选";
            if (state == "observing") return "观察";
            if (state == "probation") return "试用";
            if (state == "active") return "启用";
            if (state == "retired") return "退役";
            return state ?? "";
        }

        public static bool IsProduction(string fid)
        {
            foreach (string s in ProductionIds) if (s == fid) return true;
            return false;
        }

        public static QpPromotionDoc Load()
        {
            try
            {
                if (!File.Exists(PathFile)) return new QpPromotionDoc();
                QpPromotionDoc d = Api.Deserialize<QpPromotionDoc>(File.ReadAllText(PathFile, Encoding.UTF8));
                if (d == null) d = new QpPromotionDoc();
                if (d.items == null) d.items = new List<QpPromotionItem>();
                if (d.history == null) d.history = new List<QpPromotionHistoryItem>();
                return d;
            }
            catch { return new QpPromotionDoc(); }
        }

        public static void Save(QpPromotionDoc d)
        {
            if (d == null) d = new QpPromotionDoc();
            Directory.CreateDirectory(QpTrialRegistryService.Dir);
            d.updatedAt = QpClock.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            File.WriteAllText(PathFile, Api.Serialize(d), new UTF8Encoding(false));
        }

        public static QpPromotionDoc Refresh(QpFactorV3Result v3, bool forwardPassed)
        {
            QpPromotionDoc doc = Load();
            Dictionary<string, QpPromotionItem> old = new Dictionary<string, QpPromotionItem>();
            foreach (QpPromotionItem it in doc.items) if (it != null && !string.IsNullOrEmpty(it.factorId)) old[it.factorId] = it;
            List<QpPromotionItem> items = new List<QpPromotionItem>();
            if (v3 != null && v3.decisions != null)
            {
                foreach (QpFactorDecision dec in v3.decisions)
                {
                    QpPromotionItem it;
                    if (!old.TryGetValue(dec.factorId, out it))
                    {
                        it = new QpPromotionItem();
                        it.factorId = dec.factorId;
                        if (IsProduction(dec.factorId)) it.state = "active";
                        else it.state = dec.passed ? "candidate" : "observing";
                        it.note = IsProduction(dec.factorId) ? "生产在用基线因子" : (dec.passed ? "证据门槛通过，待人工按流程推进" : "证据未过门槛，仅观察");
                    }
                    it.name = dec.name; it.evidencePassed = dec.passed; it.forwardGatePassed = forwardPassed;
                    it.updatedAt = QpClock.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                    items.Add(it);
                }
            }
            doc.items = items;
            Save(doc);
            return doc;
        }

        public static bool CanAdvance(string cur, bool forwardPassed, out string next, out string reason)
        {
            next = ""; reason = "";
            if (cur == "candidate") next = "observing";
            else if (cur == "observing") next = "probation";
            else if (cur == "probation") next = "active";
            else if (cur == "active") next = "retired";
            else if (cur == "retired") { reason = "已退役，不能再推进"; return false; }
            else { reason = "未知状态 " + cur; return false; }
            if (next == "active" && !forwardPassed)
            {
                next = "";
                reason = "纸面模拟前向验证未通过（需 ≥8 周或 ≥20 笔已平仓且回撤偏差达标），禁止启用";
                return false;
            }
            return true;
        }

        public static bool Advance(string factorId, string approvedBy, string note, bool forwardPassed, out string message)
        {
            if (string.IsNullOrEmpty(approvedBy) || approvedBy.Trim().Length == 0)
            {
                message = "必须由人工确认并填写确认人（approvedBy 非空）才能推进因子状态";
                return false;
            }
            QpPromotionDoc doc = Load();
            QpPromotionItem it = null;
            foreach (QpPromotionItem x in doc.items) if (x != null && x.factorId == factorId) { it = x; break; }
            if (it == null) { message = "未找到因子 " + factorId; return false; }
            string cur = it.state, next = "", deny = "";
            if (!CanAdvance(cur, forwardPassed, out next, out deny)) { message = deny + " (" + factorId + ")"; return false; }
            if (next == "active") it.forwardGatePassed = true;
            if (next == "retired" && cur == "active" && !IsProduction(factorId) && !it.evidencePassed)
            {
                // 允许退役，但保留人工确认记录
            }
            QpPromotionHistoryItem hi = new QpPromotionHistoryItem();
            hi.at = QpClock.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            hi.factorId = factorId; hi.from = cur; hi.to = next; hi.approvedBy = approvedBy.Trim(); hi.note = note ?? "";
            doc.history.Add(hi);
            it.state = next;
            it.updatedAt = hi.at;
            it.note = "人工 " + hi.approvedBy + "：" + (string.IsNullOrEmpty(hi.note) ? "状态推进" : hi.note);
            Save(doc);
            message = factorId + "：" + Label(cur) + " → " + Label(next) + "（确认人 " + hi.approvedBy + "）";
            return true;
        }

        public static bool Retire(string factorId, string approvedBy, string note, out string message)
        {
            if (string.IsNullOrEmpty(approvedBy) || approvedBy.Trim().Length == 0) { message = "必须由人工确认并填写确认人"; return false; }
            QpPromotionDoc doc = Load();
            QpPromotionItem it = null;
            foreach (QpPromotionItem x in doc.items) if (x != null && x.factorId == factorId) { it = x; break; }
            if (it == null) { message = "未找到因子 " + factorId; return false; }
            if (it.state == "retired") { message = "因子已退役"; return false; }
            QpPromotionHistoryItem hi = new QpPromotionHistoryItem();
            hi.at = QpClock.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            hi.factorId = factorId; hi.from = it.state; hi.to = "retired"; hi.approvedBy = approvedBy.Trim(); hi.note = note ?? "";
            doc.history.Add(hi);
            it.state = "retired"; it.updatedAt = hi.at; it.note = "人工 " + hi.approvedBy + " 退役";
            Save(doc);
            message = factorId + "：" + Label(hi.from) + " → 退役（确认人 " + hi.approvedBy + "）";
            return true;
        }
    }

    // ---------- 结构化研究快照（桌面 → 手机只读展示，独立 JSON 不进入账本/操作单） ----------
    class QpSnapshotMultiAsset
    {
        public string code = "", name = "", strategy = "", error = "";
        public bool ok;
        public double totalReturn = double.NaN, benchReturn = double.NaN, excessReturn = double.NaN, maxDrawdown = double.NaN;
        public double sharpe = double.NaN, sortino = double.NaN, calmar = double.NaN, winRate = double.NaN;
        public double profitLossRatio = double.NaN, rolling1yExcessWinRate = double.NaN, totalFeePct = double.NaN;
        public int closedTrades, longestDrawdownDays;
    }

    class QpSnapshotDsr
    {
        public string strategy = "";
        public double sharpe = double.NaN, dsr = double.NaN;
        public double annLow = double.NaN, annHigh = double.NaN, sharpeLow = double.NaN, sharpeHigh = double.NaN;
    }

    class QpSnapshotPlateau
    {
        public string strategy = "";
        public int goodConfigs, configs;
        public double goodRatio = double.NaN, minExcess = double.NaN, medianExcess = double.NaN, maxExcess = double.NaN;
    }

    class QpSnapshotWalk
    {
        public string strategy = "";
        public double rollingMedianExcess = double.NaN, rollingWorstExcess = double.NaN;
        public double anchoredMedianExcess = double.NaN, anchoredWorstExcess = double.NaN;
        public int rollingPositive, rollingFailed, anchoredPositive, anchoredFailed;
        public double robustScore = double.NaN;
        public bool passed;
    }

    class QpSnapshotLockbox
    {
        public string status = "", message = "", id = "", ruleVersion = "", startDate = "", endDate = "", openedAt = "", resultSummary = "";
        public bool invalidated;
    }

    class QpSnapshotDecision
    {
        public string factorId = "", name = "", state = "", reason = "";
        public bool passed;
        public double rankIC20 = double.NaN, nwT20 = double.NaN, fdrQ20 = double.NaN, oosIC20 = double.NaN, coverage20 = double.NaN;
        public double monotonicity20 = double.NaN, costSpread20 = double.NaN, residualIC = double.NaN, deltaCompositeIC = double.NaN;
        public string cluster = "";
    }

    class QpSnapshotCluster
    {
        public string id = "", representative = "";
        public List<string> members = new List<string>();
        public List<string> highCorrPairs = new List<string>();
    }

    class QpSnapshotPortfolio
    {
        public bool ok;
        public string error = "", startDate = "", endDate = "";
        public int days, trades, closedTrades, rebalanceCount, stopLossCount, takeProfitCount;
        public double totalReturn = double.NaN, annReturn = double.NaN, maxDrawdown = double.NaN;
        public double sharpe = double.NaN, sortino = double.NaN, calmar = double.NaN;
        public double turnoverMultiple = double.NaN, totalFeePct = double.NaN, cashRatioTarget = double.NaN;
        public List<string> notes = new List<string>();
        public List<string> missingAssets = new List<string>();
    }

    class QpSnapshotForward
    {
        public bool hasData, sampleSufficient, gatePassed;
        public string startDate = "", endDate = "", sampleNote = "", gateNote = "";
        public double weeks, winRate = double.NaN, triggerRatePct = double.NaN, feePct = double.NaN;
        public double maxDrawdownPct = double.NaN, drawdownDeviationPct = double.NaN, totalReturnPct = double.NaN, excessPct = double.NaN;
        public int closedTrades, followOrders, manualOrders;
    }

    class QpResearchSnapshot
    {
        public string schemaVersion = "qp.research.v1";
        public string appVersion = "desktop-4.4.0";
        public string generatedAt = "";
        public string ruleVersion = "";
        public int universeTotal, universeLoaded, symbols, tradingDays;
        public string startDate = "", endDate = "";
        public int factorCount, passedCount, pboCombos, pboStrategies, trialCount, incrementalCount;
        public double pbo = double.NaN;
        public double stressReturnHalfFee = double.NaN, stressReturnBaseFee = double.NaN, stressReturnOneHalfFee = double.NaN, stressReturnDoubleFee = double.NaN;
        public QpSnapshotPortfolio portfolio = new QpSnapshotPortfolio();
        public List<QpSnapshotMultiAsset> multiAsset = new List<QpSnapshotMultiAsset>();
        public List<string> missingAssets = new List<string>();
        public List<QpSnapshotDsr> dsr = new List<QpSnapshotDsr>();
        public List<QpSnapshotPlateau> plateau = new List<QpSnapshotPlateau>();
        public List<QpSnapshotWalk> walkForward = new List<QpSnapshotWalk>();
        public QpSnapshotLockbox lockbox = new QpSnapshotLockbox();
        public List<QpSnapshotDecision> factorDecisions = new List<QpSnapshotDecision>();
        public List<QpSnapshotCluster> clusters = new List<QpSnapshotCluster>();
        public QpSnapshotForward forward = new QpSnapshotForward();
        public List<QpOrderAttributionRow> attribution = new List<QpOrderAttributionRow>();
        public List<string> failures = new List<string>();
        public List<QpPromotionItem> promotions = new List<QpPromotionItem>();
        public List<string> notes = new List<string>();
    }

    class QpResearchUpdateResult
    {
        public string generatedAt = "";
        public QpFactorV3Result factorV3;
        public QpStrategyRobustResult strategies;
        public QpPortfolioBacktestResult portfolio;
        public QpForwardValidationReport forward;
        public QpLockboxResult lockbox;
        public List<QpOrderAttributionRow> attribution = new List<QpOrderAttributionRow>();
        public QpPromotionDoc promotions;
        public QpResearchSnapshot snapshot;
        public string factorReport = "", robustReport = "", forwardReport = "", summary = "";
        public List<string> errors = new List<string>();
    }

    class QpLifecycleChange
    {
        public string at = "", factorId = "", from = "", to = "", reason = "";
    }

    static class QpResearchV44Service
    {
        public const string RuleVersion = "qp.research.v4.4.0";
        public static string Dir { get { return Path.Combine(Store.DataRoot, "research"); } }
        public static string SnapshotPath { get { return Path.Combine(Dir, "research_snapshot.json"); } }
        public static string RobustReportPath { get { return Path.Combine(Dir, "robust_report.txt"); } }
        public static string ForwardReportPath { get { return Path.Combine(Dir, "forward_report.txt"); } }
        public static string FactorReportPath { get { return Path.Combine(Dir, "factor_report.txt"); } }
        public static string FailureLogPath { get { return Path.Combine(Dir, "failure_log.json"); } }
        public static string LifecycleHistoryPath { get { return Path.Combine(Dir, "lifecycle_history.json"); } }

        public static QpResearchSnapshot LoadSnapshot()
        {
            try
            {
                if (!File.Exists(SnapshotPath)) return null;
                return Api.Deserialize<QpResearchSnapshot>(File.ReadAllText(SnapshotPath, Encoding.UTF8));
            }
            catch { return null; }
        }

        static string Fmt(double v, int d) { return QpV44Math.Finite(v) ? v.ToString("F" + d, CultureInfo.InvariantCulture) : "—"; }
        static string Signed(double v, int d) { return QpV44Math.Finite(v) ? ((v >= 0 ? "+" : "") + v.ToString("F" + d, CultureInfo.InvariantCulture)) : "—"; }

        public static QpResearchUpdateResult UpdateAll(PortfolioState st, PortfolioData pf, PlanResult pr, PlanConfig cfg, bool allowNetwork)
        {
            QpResearchUpdateResult res = new QpResearchUpdateResult();
            res.generatedAt = QpClock.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            Directory.CreateDirectory(Dir);
            // 0) 固定 54 只 PIT 池缓存（可联网补拉；缺失明示）
            QpUniverseEnsureResult uni = new QpUniverseEnsureResult();
            try { uni = QpFactorUniverseService.EnsureCache(allowNetwork); }
            catch (Exception ex) { res.errors.Add("研究池缓存：" + ex.Message); }
            // 1) 因子 V3：中性化/去冗余/增量/门槛
            QpFactorV3Result v3 = null;
            QpFactorLifecycleDoc oldLife = null;
            try { oldLife = QpFactorV2Service.LoadLifecycle(); } catch { }
            try
            {
                QpFactorPanel panel = QpFactorResearchService.BuildPanelFromCache();
                v3 = QpFactorV3Service.Evaluate(panel);
                try { QpFactorResearchService.RecordDaily(); } catch { }
                try { QpFactorResearchService.SaveEvaluation(v3.raw); } catch { }
                try { QpFactorV2Service.SaveLifecycleFromEval(v3.raw); } catch { }
                try { TrackLifecycleChanges(oldLife); } catch { }
                res.factorV3 = v3;
            }
            catch (Exception ex) { res.errors.Add("因子V3评估：" + ex.Message); }
            // 2) 策略稳健性
            try { res.strategies = QpStrategyRobustService.Run(allowNetwork); }
            catch (Exception ex) { res.errors.Add("策略稳健性：" + ex.Message); res.strategies = new QpStrategyRobustResult(); res.strategies.generatedAt = res.generatedAt; res.strategies.notes.Add("运行失败：" + ex.Message); }
            // 3) 组合级回测
            try
            {
                if (cfg == null && pf != null) cfg = PlanStore.LoadConfig(pf);
                res.portfolio = QpPortfolioBacktestService.RunFromConfig(cfg, pf, st, 1.0, allowNetwork);
            }
            catch (Exception ex) { res.errors.Add("组合级回测：" + ex.Message); res.portfolio = new QpPortfolioBacktestResult(); res.portfolio.error = ex.Message; }
            // 4) 锁箱
            try
            {
                QpFactorPanel panel2 = QpFactorResearchService.BuildPanelFromCache();
                res.lockbox = QpLockboxService.RunLockbox(panel2, RuleVersion);
            }
            catch (Exception ex) { res.errors.Add("锁箱：" + ex.Message); res.lockbox = new QpLockboxResult(); res.lockbox.message = "锁箱运行失败：" + ex.Message; }
            // 5) 前向验证（纸面模拟只读）
            try { res.forward = QpForwardValidationService.Build(res.portfolio != null && res.portfolio.ok ? res.portfolio.maxDrawdown : double.NaN); }
            catch (Exception ex) { res.errors.Add("前向验证：" + ex.Message); res.forward = new QpForwardValidationReport(); res.forward.sampleNote = "前向验证异常，按样本不足处理（fail-closed）"; res.forward.gateNote = ex.Message; }
            // 6) 因子归因
            try { res.attribution = QpFactorAttributionService.Build(pr, cfg, pf, st, v3 != null ? v3.raw : null, v3); }
            catch (Exception ex) { res.errors.Add("因子归因：" + ex.Message); res.attribution = new List<QpOrderAttributionRow>(); }
            // 7) 晋升生命周期（人工确认，不自动调权）
            try { res.promotions = QpFactorPromotionService.Refresh(v3, res.forward != null && res.forward.gatePassed); }
            catch (Exception ex) { res.errors.Add("晋升流程：" + ex.Message); res.promotions = QpFactorPromotionService.Load(); }
            // 8) 失效记录
            List<string> failures = new List<string>();
            if (res.factorV3 != null && res.factorV3.decisions != null)
            {
                foreach (QpFactorDecision d in res.factorV3.decisions)
                {
                    if (d.passed) continue;
                    failures.Add(d.factorId + " " + (d.name ?? "") + "：" + (d.reason ?? "证据未过门槛"));
                }
            }
            try { AppendFailureLog(failures); } catch { }
            // 9) 快照 + 报告文件
            QpResearchSnapshot snap = BuildSnapshot(res, uni);
            res.snapshot = snap;
            try { File.WriteAllText(SnapshotPath, Api.Serialize(SanitizeForJson(snap)), new UTF8Encoding(false)); } catch (Exception ex) { res.errors.Add("保存研究快照：" + ex.Message); }
            // 报告文本
            try
            {
                StringBuilder fb = new StringBuilder();
                if (res.factorV3 != null)
                {
                    fb.Append(QpFactorV3Service.BuildReport(res.factorV3, res.factorV3.raw));
                    fb.AppendLine();
                    fb.Append(QpFactorResearchService.BuildResearchReport(res.factorV3.raw, st, pf));
                }
                else fb.AppendLine("因子 V3 评估未完成：" + string.Join("；", res.errors.ToArray()));
                fb.AppendLine();
                fb.AppendLine("【锁箱与试验登记】");
                fb.AppendLine("· " + (res.lockbox != null ? res.lockbox.message : "无锁箱结果"));
                fb.AppendLine("· " + QpTrialRegistryService.SummaryText());
                res.factorReport = fb.ToString();
                File.WriteAllText(FactorReportPath, res.factorReport, new UTF8Encoding(false));
            }
            catch (Exception ex) { res.errors.Add("因子报告：" + ex.Message); }
            try
            {
                StringBuilder rb = new StringBuilder();
                rb.Append(QpStrategyRobustService.BuildReport(res.strategies));
                rb.AppendLine();
                rb.Append(QpPortfolioBacktestService.BuildReport(res.portfolio));
                rb.AppendLine();
                rb.AppendLine("【锁箱与试验登记】");
                rb.AppendLine("· " + (res.lockbox != null ? res.lockbox.message : "无锁箱结果"));
                rb.AppendLine("· " + QpTrialRegistryService.SummaryText());
                res.robustReport = rb.ToString();
                File.WriteAllText(RobustReportPath, res.robustReport, new UTF8Encoding(false));
            }
            catch (Exception ex) { res.errors.Add("稳健性报告：" + ex.Message); }
            try
            {
                List<string> failList = snap.failures;
                res.forwardReport = QpForwardValidationService.BuildReport(res.forward, res.attribution, res.promotions, failList);
                File.WriteAllText(ForwardReportPath, res.forwardReport, new UTF8Encoding(false));
            }
            catch (Exception ex) { res.errors.Add("前向报告：" + ex.Message); }

            StringBuilder sum = new StringBuilder();
            sum.AppendLine("研究更新 " + res.generatedAt + " · 研究池 " + (snap.universeLoaded + "/" + snap.universeTotal) + " · 样本 " + snap.symbols + " 标的/" + snap.tradingDays + " 日");
            sum.AppendLine("因子：" + snap.passedCount + "/" + snap.factorCount + " 通过证据门槛（仅候选/观察，不改权重）；PBO " + Fmt(snap.pbo * 100.0, 1) + "% · 试验登记 " + snap.trialCount + " 次");
            sum.AppendLine("组合回测：" + (snap.portfolio.ok ? ("区间 " + snap.portfolio.startDate + "~" + snap.portfolio.endDate + " · 总收益 " + Signed(snap.portfolio.totalReturn, 2) + "% · 最大回撤 " + Fmt(snap.portfolio.maxDrawdown, 2) + "% · Sharpe " + Fmt(snap.portfolio.sharpe, 2) + " · 费用拖累 " + Fmt(snap.portfolio.totalFeePct, 2) + "%") : ("未运行 " + snap.portfolio.error)));
            sum.AppendLine("纸面模拟前向：" + (snap.forward.hasData ? (Fmt(snap.forward.weeks, 1) + " 周 · 平仓 " + snap.forward.closedTrades + " 笔 · 闸门" + (snap.forward.gatePassed ? "通过" : "未通过")) : "尚未开始（样本不足，闸门未通过）"));
            sum.AppendLine("锁箱：" + snap.lockbox.status + " · " + (string.IsNullOrEmpty(snap.lockbox.message) ? "—" : snap.lockbox.message));
            if (res.errors.Count > 0) sum.AppendLine("部分步骤异常：" + string.Join("；", res.errors.ToArray()));
            res.summary = sum.ToString().TrimEnd();
            return res;
        }

        static void TrackLifecycleChanges(QpFactorLifecycleDoc oldDoc)
        {
            QpFactorLifecycleDoc now = QpFactorV2Service.LoadLifecycle();
            if (now == null) return;
            Dictionary<string, string> oldMap = new Dictionary<string, string>();
            if (oldDoc != null && oldDoc.items != null) foreach (QpFactorLifecycleItem it in oldDoc.items) if (it != null) oldMap[it.id] = it.state;
            List<QpLifecycleChange> hist = new List<QpLifecycleChange>();
            try
            {
                if (File.Exists(LifecycleHistoryPath))
                {
                    List<QpLifecycleChange> prev = Api.Deserialize<List<QpLifecycleChange>>(File.ReadAllText(LifecycleHistoryPath, Encoding.UTF8));
                    if (prev != null) hist = prev;
                }
            }
            catch { }
            bool changed = false;
            foreach (QpFactorLifecycleItem it in now.items)
            {
                if (it == null) continue;
                string oldState;
                if (oldMap.TryGetValue(it.id, out oldState) && oldState != it.state)
                {
                    QpLifecycleChange c = new QpLifecycleChange();
                    c.at = now.generatedAt; c.factorId = it.id; c.from = oldState; c.to = it.state; c.reason = it.reason ?? "";
                    hist.Add(c); changed = true;
                }
            }
            if (!changed) return;
            if (hist.Count > 120) hist = hist.GetRange(hist.Count - 120, 120);
            File.WriteAllText(LifecycleHistoryPath, Api.Serialize(hist), new UTF8Encoding(false));
        }

        static void AppendFailureLog(List<string> failures)
        {
            // 仅当失效原因集合变化时追加，保留最近 60 条（只读研究记录，不改任何权重）
            List<QpFactorFailureRecord> hist = new List<QpFactorFailureRecord>();
            try
            {
                if (File.Exists(FailureLogPath))
                {
                    List<QpFactorFailureRecord> prev = Api.Deserialize<List<QpFactorFailureRecord>>(File.ReadAllText(FailureLogPath, Encoding.UTF8));
                    if (prev != null) hist = prev;
                }
            }
            catch { }
            string nowText = string.Join("\n", (failures ?? new List<string>()).ToArray());
            if (hist.Count > 0 && hist[hist.Count - 1].snapshot == nowText) return;
            QpFactorFailureRecord rec = new QpFactorFailureRecord();
            rec.date = QpClock.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            rec.factorCount = (failures ?? new List<string>()).Count;
            rec.snapshot = nowText;
            hist.Add(rec);
            if (hist.Count > 60) hist = hist.GetRange(hist.Count - 60, 60);
            File.WriteAllText(FailureLogPath, Api.Serialize(hist), new UTF8Encoding(false));
        }

        class QpFactorFailureRecord
        {
            public string date = "", snapshot = "";
            public int factorCount;
        }

        // 快照写入严格 JSON：NaN/Infinity 转 null（缺失不补造），避免手机端 JSON.parse 与同步负载失败
        public static object SanitizeForJson(object v)
        {
            if (v == null) return null;
            if (v is string || v is bool) return v;
            if (v is double)
            {
                double d = (double)v;
                return (double.IsNaN(d) || double.IsInfinity(d)) ? null : (object)d;
            }
            if (v is float)
            {
                float f = (float)v;
                return (float.IsNaN(f) || float.IsInfinity(f)) ? null : (object)(double)f;
            }
            Type t = v.GetType();
            if (t.IsPrimitive || v is decimal) return v;
            if (v is IEnumerable)
            {
                List<object> list = new List<object>();
                foreach (object item in (IEnumerable)v) list.Add(SanitizeForJson(item));
                return list;
            }
            Dictionary<string, object> dict = new Dictionary<string, object>();
            FieldInfo[] fields = t.GetFields(BindingFlags.Public | BindingFlags.Instance);
            for (int i = 0; i < fields.Length; i++) dict[fields[i].Name] = SanitizeForJson(fields[i].GetValue(v));
            return dict;
        }

        static QpResearchSnapshot BuildSnapshot(QpResearchUpdateResult res, QpUniverseEnsureResult uni)
        {
            QpResearchSnapshot s = new QpResearchSnapshot();
            s.generatedAt = res.generatedAt; s.ruleVersion = RuleVersion;
            s.universeTotal = QpFactorResearchService.UniverseCount;
            s.universeLoaded = uni != null ? uni.loaded : 0;
            QpFactorV3Result v3 = res.factorV3;
            if (v3 != null && v3.raw != null)
            {
                s.symbols = v3.raw.symbols; s.tradingDays = v3.raw.tradingDays; s.startDate = v3.raw.startDate; s.endDate = v3.raw.endDate;
                s.factorCount = v3.decisions.Count;
                int passed = 0; foreach (QpFactorDecision d in v3.decisions) if (d.passed) passed++;
                s.passedCount = passed;
                foreach (QpFactorCluster c in v3.clusters)
                {
                    QpSnapshotCluster sc = new QpSnapshotCluster();
                    sc.id = c.id; sc.representative = c.representative; sc.members = new List<string>(c.members);
                    sc.highCorrPairs = new List<string>(c.highCorrPairs);
                    s.clusters.Add(sc);
                }
                s.incrementalCount = v3.incremental != null ? v3.incremental.Count : 0;
                foreach (QpFactorDecision d in v3.decisions)
                {
                    QpSnapshotDecision sd = new QpSnapshotDecision();
                    sd.factorId = d.factorId; sd.name = d.name; sd.passed = d.passed; sd.state = d.passed ? "candidate" : "observe"; sd.reason = d.reason;
                    sd.rankIC20 = d.rankIC20; sd.nwT20 = d.nwT20; sd.fdrQ20 = d.fdrQ20; sd.oosIC20 = d.oosIC20; sd.coverage20 = d.coverage20;
                    sd.monotonicity20 = d.monotonicity20; sd.costSpread20 = d.costSpread20; sd.residualIC = d.residualIC; sd.deltaCompositeIC = d.deltaCompositeIC;
                    sd.cluster = d.cluster ?? "";
                    s.factorDecisions.Add(sd);
                }
            }
            QpStrategyRobustResult rob = res.strategies;
            if (rob != null)
            {
                s.pbo = rob.pbo; s.pboCombos = rob.pboCombos; s.pboStrategies = rob.pboStrategies; s.trialCount = rob.trialCount > 0 ? rob.trialCount : QpTrialRegistryService.EffectiveTrialCount();
                s.stressReturnHalfFee = rob.stressReturnHalfFee; s.stressReturnBaseFee = rob.stressReturnBaseFee; s.stressReturnOneHalfFee = rob.stressReturnOneHalfFee; s.stressReturnDoubleFee = rob.stressReturnDoubleFee;
                s.missingAssets = new List<string>(rob.missingAssets);
                foreach (QpMultiAssetRow row in rob.multiAsset)
                {
                    QpSnapshotMultiAsset sa = new QpSnapshotMultiAsset();
                    sa.code = row.code; sa.name = row.name; sa.strategy = row.strategy; sa.ok = row.ok; sa.error = row.error;
                    sa.totalReturn = row.totalReturn; sa.benchReturn = row.benchReturn; sa.excessReturn = row.excessReturn; sa.maxDrawdown = QpV44Math.Finite(row.maxDrawdown) ? Math.Abs(row.maxDrawdown) : double.NaN;
                    sa.sharpe = row.sharpe; sa.sortino = row.sortino; sa.calmar = row.calmar; sa.winRate = row.winRate; sa.closedTrades = row.closedTrades;
                    sa.profitLossRatio = row.profitLossRatio; sa.rolling1yExcessWinRate = row.rolling1yExcessWinRate; sa.longestDrawdownDays = row.longestDrawdownDays; sa.totalFeePct = row.totalFeePct;
                    s.multiAsset.Add(sa);
                }
                foreach (QpDsrRow d in rob.dsrRows)
                {
                    QpSnapshotDsr sd = new QpSnapshotDsr();
                    sd.strategy = d.strategy; sd.sharpe = d.sharpe; sd.dsr = d.dsr; sd.annLow = d.bootstrapAnnLow; sd.annHigh = d.bootstrapAnnHigh; sd.sharpeLow = d.bootstrapSharpeLow; sd.sharpeHigh = d.bootstrapSharpeHigh;
                    s.dsr.Add(sd);
                }
                foreach (QpPlateauRow p in rob.plateau)
                {
                    QpSnapshotPlateau sp = new QpSnapshotPlateau();
                    sp.strategy = p.strategy; sp.goodConfigs = p.goodConfigs; sp.configs = p.configs; sp.goodRatio = p.goodRatio; sp.minExcess = p.minExcess; sp.medianExcess = p.medianExcess; sp.maxExcess = p.maxExcess;
                    s.plateau.Add(sp);
                }
                foreach (QpWalkForwardRow w in rob.walkForward)
                {
                    QpSnapshotWalk sw = new QpSnapshotWalk();
                    sw.strategy = w.strategy; sw.rollingMedianExcess = w.rollingMedianExcess; sw.rollingWorstExcess = w.rollingWorstExcess; sw.rollingPositive = w.rollingPositive; sw.rollingFailed = w.rollingFailed;
                    sw.anchoredMedianExcess = w.anchoredMedianExcess; sw.anchoredWorstExcess = w.anchoredWorstExcess; sw.anchoredPositive = w.anchoredPositive; sw.anchoredFailed = w.anchoredFailed;
                    sw.robustScore = w.robustScore; sw.passed = w.passed;
                    s.walkForward.Add(sw);
                }
            }
            if (res.portfolio != null)
            {
                QpSnapshotPortfolio sp = new QpSnapshotPortfolio();
                sp.ok = res.portfolio.ok; sp.error = res.portfolio.error; sp.startDate = res.portfolio.startDate; sp.endDate = res.portfolio.endDate;
                sp.days = res.portfolio.days; sp.trades = res.portfolio.trades; sp.closedTrades = res.portfolio.closedTrades;
                sp.rebalanceCount = res.portfolio.rebalanceCount; sp.stopLossCount = res.portfolio.stopLossCount; sp.takeProfitCount = res.portfolio.takeProfitCount;
                sp.totalReturn = res.portfolio.totalReturn; sp.annReturn = res.portfolio.annReturn; sp.maxDrawdown = QpV44Math.Finite(res.portfolio.maxDrawdown) ? Math.Abs(res.portfolio.maxDrawdown) : double.NaN;
                sp.sharpe = res.portfolio.sharpe; sp.sortino = res.portfolio.sortino; sp.calmar = res.portfolio.calmar;
                sp.turnoverMultiple = res.portfolio.turnoverMultiple; sp.totalFeePct = res.portfolio.totalFeePct; sp.cashRatioTarget = res.portfolio.cashRatioTarget;
                sp.notes = new List<string>(res.portfolio.notes); sp.missingAssets = new List<string>(res.portfolio.missingAssets);
                s.portfolio = sp;
            }
            if (res.lockbox != null)
            {
                QpSnapshotLockbox sl = new QpSnapshotLockbox();
                sl.status = res.lockbox.status ?? ""; sl.message = res.lockbox.message ?? "";
                if (res.lockbox.doc != null)
                {
                    sl.id = res.lockbox.doc.id; sl.ruleVersion = res.lockbox.doc.ruleVersion; sl.startDate = res.lockbox.doc.startDate; sl.endDate = res.lockbox.doc.endDate;
                    sl.openedAt = res.lockbox.doc.openedAt; sl.invalidated = res.lockbox.doc.invalidated; sl.resultSummary = res.lockbox.doc.resultSummary;
                }
                s.lockbox = sl;
            }
            if (res.forward != null)
            {
                QpSnapshotForward sf = new QpSnapshotForward();
                sf.hasData = res.forward.hasData; sf.sampleSufficient = res.forward.sampleSufficient; sf.gatePassed = res.forward.gatePassed;
                sf.startDate = res.forward.startDate; sf.endDate = res.forward.endDate; sf.sampleNote = res.forward.sampleNote; sf.gateNote = res.forward.gateNote;
                sf.weeks = res.forward.weeks; sf.winRate = res.forward.winRate; sf.triggerRatePct = res.forward.triggerRatePct; sf.feePct = res.forward.feePct;
                sf.maxDrawdownPct = res.forward.maxDrawdownPct; sf.drawdownDeviationPct = res.forward.drawdownDeviationPct; sf.totalReturnPct = res.forward.totalReturnPct; sf.excessPct = res.forward.excessPct;
                sf.closedTrades = res.forward.closedTrades; sf.followOrders = res.forward.followOrders; sf.manualOrders = res.forward.manualOrders;
                s.forward = sf;
            }
            s.attribution = res.attribution ?? new List<QpOrderAttributionRow>();
            s.promotions = res.promotions != null ? res.promotions.items : new List<QpPromotionItem>();
            if (v3 != null && v3.decisions != null)
            {
                foreach (QpFactorDecision d in v3.decisions) if (!d.passed) s.failures.Add(d.factorId + " " + (d.name ?? "") + "：" + (d.reason ?? "证据未过门槛"));
            }
            s.notes.Add("只读研究快照：不改变评分权重、操作单规则与真实账本；新因子/策略须人工确认且纸面模拟前向验证通过后才可进入操作单。");
            s.notes.Add("符号约定：收益/超额按带符号百分数；最大回撤与回撤偏差为正数幅度（越大越差）；缺失数据以 null 表示，不补造。");
            return s;
        }
    }
}
