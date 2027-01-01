using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace QuantPivot
{
    // v4.3 因子台账 2.0：快照版本化、状态机、Newey-West/BH-FDR、因子归因、严格 PIT 财务因子（全部只读）
    static class QpFactorV2Stats
    {
        public static double Clamp(double v, double lo, double hi)
        {
            if (double.IsNaN(v)) return lo;
            if (v < lo) return lo;
            if (v > hi) return hi;
            return v;
        }

        static double Erfc(double x)
        {
            double z = Math.Abs(x);
            double t = 1.0 / (1.0 + 0.5 * z);
            double ans = t * Math.Exp(-z * z - 1.26551223 + t * (1.00002368 + t * (0.37409196 + t * (0.09678418 + t * (-0.18628806 + t * (0.27886807 + t * (-1.13520398 + t * (1.48851587 + t * (-0.82215223 + t * 0.17087277)))))))));
            return x >= 0 ? ans : 2.0 - ans;
        }

        public static double TwoSidedP(double t)
        {
            if (double.IsNaN(t) || double.IsInfinity(t)) return double.NaN;
            double p = Erfc(Math.Abs(t) / Math.Sqrt(2.0));
            if (p < 0) p = 0; if (p > 1) p = 1;
            return p;
        }

        // Newey-West（Bartlett 核）自相关稳健标准误
        public static double NeweyWestSE(List<double> raw, out int lag)
        {
            lag = 0;
            List<double> x = new List<double>();
            if (raw != null) foreach (double v in raw) if (!double.IsNaN(v) && !double.IsInfinity(v)) x.Add(v);
            int n = x.Count;
            if (n < 3) return double.NaN;
            double mean = 0; for (int i = 0; i < n; i++) mean += x[i]; mean /= n;
            double g0 = 0; for (int i = 0; i < n; i++) { double d = x[i] - mean; g0 += d * d; } g0 /= n;
            lag = Math.Max(1, (int)Math.Floor(4.0 * Math.Pow(n / 100.0, 2.0 / 9.0)));
            if (lag > n - 2) lag = Math.Max(0, n - 2);
            double lrv = g0;
            for (int k = 1; k <= lag; k++)
            {
                double gk = 0;
                for (int i = k; i < n; i++) gk += (x[i] - mean) * (x[i - k] - mean);
                gk /= n;
                double w = 1.0 - k / (double)(lag + 1);
                lrv += 2.0 * w * gk;
            }
            if (lrv < 1e-18) lrv = g0;
            if (lrv < 0) lrv = 0;
            return Math.Sqrt(lrv / n);
        }

        // Benjamini-Hochberg FDR q 值（单调回填，NaN 保持 NaN）
        public static double[] BhFdr(List<double> pvals)
        {
            int n = pvals == null ? 0 : pvals.Count;
            double[] q = new double[n];
            for (int i = 0; i < n; i++) q[i] = double.NaN;
            List<int> idx = new List<int>();
            for (int i = 0; i < n; i++) if (!double.IsNaN(pvals[i]) && !double.IsInfinity(pvals[i])) idx.Add(i);
            int m = idx.Count;
            if (m == 0) return q;
            idx.Sort(delegate(int a, int b) { int c = pvals[a].CompareTo(pvals[b]); return c != 0 ? c : a.CompareTo(b); });
            double running = 1.0;
            for (int r = m - 1; r >= 0; r--)
            {
                int original = idx[r];
                double raw = pvals[original] * m / (double)(r + 1);
                if (raw < running) running = raw;
                if (running > 1.0) running = 1.0;
                if (running < 0.0) running = 0.0;
                q[original] = running;
            }
            return q;
        }

        public static double Percentile(double[] sortedAsc, double v)
        {
            if (sortedAsc == null || sortedAsc.Length == 0 || double.IsNaN(v)) return double.NaN;
            int below = 0, equal = 0;
            for (int i = 0; i < sortedAsc.Length; i++)
            {
                if (sortedAsc[i] < v - 1e-12) below++;
                else if (Math.Abs(sortedAsc[i] - v) <= 1e-12) equal++;
            }
            if (sortedAsc.Length == 1) return 50.0;
            if (equal < 1) return double.NaN;
            return (below + 0.5 * (equal - 1)) / (sortedAsc.Length - 1) * 100.0;
        }
    }

    class QpFactorLifecycleItem
    {
        public string id = "", name = "", category = "", baseState = "", state = "", reason = "";
        public int horizon = 20, days = 0;
        public double rankIC = double.NaN, icStd = double.NaN, neweyWestT = double.NaN, pValue = double.NaN, fdrQ = double.NaN, oosIC = double.NaN;
        public bool significant = false;
    }

    class QpFactorLifecycleDoc
    {
        public string schemaVersion = "qp.factor.lifecycle.v2";
        public string generatedAt = "";
        public string snapshotId = "";
        public string source = "";
        public List<QpFactorLifecycleItem> items = new List<QpFactorLifecycleItem>();
        public List<string> notes = new List<string>();
    }

    class QpFactorSnapshotVersion
    {
        public string date = "", snapshotId = "", previousSnapshotId = "", payloadSha256 = "", generatedAt = "", source = "";
        public int rows = 0, factors = 0;
    }

    class QpFactorSnapshotIndex
    {
        public string schemaVersion = "qp.factor.snapshot.index.v2";
        public string updatedAt = "";
        public List<QpFactorSnapshotVersion> items = new List<QpFactorSnapshotVersion>();
    }

    class QpFactorAttributionRow
    {
        public string factorId = "", name = "";
        public int coveredHoldings = 0;
        public double coveredWeightPct = double.NaN, avgPercentile = double.NaN, tilt = double.NaN, spread20 = double.NaN, proxyContributionPct = double.NaN;
    }

    class QpFinancialObservation
    {
        public string factorId = "", code = "", annDate = "", reportPeriod = "";
        public double value = double.NaN;
    }

    class QpFinancialPitCache
    {
        public string schemaVersion = "qp.factor.financial_pit.v1";
        public string updatedAt = "";
        public List<QpFinancialObservation> observations = new List<QpFinancialObservation>();
    }

    class QpFinancialPitResult
    {
        public string asOf = "";
        public List<QpFinancialObservation> accepted = new List<QpFinancialObservation>();
        public int rejectedFuture = 0;
        public int rejectedMissingDate = 0;
        public int rejectedOther = 0;
    }

    static class QpFinancialPitService
    {
        public static string Path { get { return System.IO.Path.Combine(QpFactorV2Service.Dir, "financial_pit.json"); } }

        // 严格 PIT：只允许 annDate <= asOf；缺失 annDate 的未来数据一律 fail-closed 剔除
        public static QpFinancialPitResult FilterAsOf(List<QpFinancialObservation> src, string asOf)
        {
            QpFinancialPitResult r = new QpFinancialPitResult();
            r.asOf = asOf ?? "";
            if (src == null || string.IsNullOrEmpty(r.asOf)) return r;
            foreach (QpFinancialObservation o in src)
            {
                if (o == null || string.IsNullOrEmpty(o.factorId) || string.IsNullOrEmpty(o.code) || double.IsNaN(o.value) || double.IsInfinity(o.value)) { r.rejectedOther++; continue; }
                if (string.IsNullOrEmpty(o.annDate) || o.annDate.Length < 10) { r.rejectedMissingDate++; continue; }
                if (string.CompareOrdinal(o.annDate, r.asOf) > 0) { r.rejectedFuture++; continue; }
                r.accepted.Add(o);
            }
            return r;
        }

        public static List<QpFinancialObservation> LoadCachedObservations()
        {
            try
            {
                if (!File.Exists(Path)) return new List<QpFinancialObservation>();
                QpFinancialPitCache c = Api.Deserialize<QpFinancialPitCache>(File.ReadAllText(Path, Encoding.UTF8));
                return c == null || c.observations == null ? new List<QpFinancialObservation>() : c.observations;
            }
            catch { return new List<QpFinancialObservation>(); }
        }

        public static string SummaryText(string asOf)
        {
            List<QpFinancialObservation> all = LoadCachedObservations();
            QpFinancialPitResult f = FilterAsOf(all, asOf);
            if (all.Count == 0) return "PIT 财务缓存：0 条（未接入数据源；4 项 draft 因子仅登记，不进入评分/推荐/操作单）";
            return "PIT 财务缓存：" + all.Count + " 条；截至 " + (asOf ?? "—") + " 可用 " + f.accepted.Count + " 条 · 未来公告剔除 " + f.rejectedFuture + " 条 · 缺失公告日剔除 " + f.rejectedMissingDate + " 条";
        }
    }

    static class QpFactorV2Service
    {
        public static string Dir { get { return System.IO.Path.Combine(Store.DataRoot, "factors"); } }
        public static string LifecyclePath { get { return System.IO.Path.Combine(Dir, "lifecycle.json"); } }
        public static string SnapshotIndexPath { get { return System.IO.Path.Combine(Dir, "versions", "index.json"); } }

        static string Hex(byte[] data)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < data.Length; i++) sb.Append(data[i].ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        static string Sha256(string text)
        {
            using (SHA256 sha = SHA256.Create())
            {
                return Hex(sha.ComputeHash(new UTF8Encoding(false).GetBytes(text ?? "")));
            }
        }

        static string F(double v, int digits)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "";
            return v.ToString("F" + digits, CultureInfo.InvariantCulture);
        }

        static string Code6(string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            code = code.Trim().ToLowerInvariant();
            if (code.Length >= 6) return code.Substring(code.Length - 6);
            return code.PadLeft(6, '0');
        }

        public static void StampSnapshot(QpFactorDailySnapshot snap)
        {
            if (snap == null) return;
            snap.schemaVersion = "qp.factor.snapshot.v2";
            List<QpFactorDailyRow> rows = new List<QpFactorDailyRow>(snap.rows ?? new List<QpFactorDailyRow>());
            rows.Sort(delegate(QpFactorDailyRow a, QpFactorDailyRow b)
            {
                if (a == null && b == null) return 0;
                if (a == null) return -1;
                if (b == null) return 1;
                return string.CompareOrdinal(a.code ?? "", b.code ?? "");
            });
            SortedSet<string> keys = new SortedSet<string>(StringComparer.Ordinal);
            foreach (QpFactorDailyRow r in rows)
            {
                if (r == null || r.factors == null) continue;
                foreach (string k in r.factors.Keys) keys.Add(k);
            }
            StringBuilder sb = new StringBuilder();
            sb.Append("qp.factor.snapshot.v2\n").Append(snap.date ?? "").Append("\n");
            foreach (string k in keys) sb.Append(k).Append(',');
            sb.Append("\n");
            foreach (QpFactorDailyRow r in rows)
            {
                if (r == null) continue;
                sb.Append(r.date ?? "").Append('|').Append(r.code ?? "").Append('|').Append(F(r.close, 4)).Append('|');
                foreach (string k in keys)
                {
                    double v;
                    if (r.factors != null && r.factors.TryGetValue(k, out v)) sb.Append(k).Append('=').Append(F(v, 6));
                    sb.Append(';');
                }
                sb.Append('\n');
            }
            string hash = Sha256(sb.ToString());
            snap.payloadSha256 = hash;
            snap.factorCount = keys.Count;
            snap.snapshotId = (snap.date ?? "") + "-" + hash.Substring(0, 12);
            string prevId = "", prevDate = "";
            try
            {
                if (File.Exists(QpFactorResearchService.LatestDailyPath))
                {
                    QpFactorDailySnapshot prev = Api.Deserialize<QpFactorDailySnapshot>(File.ReadAllText(QpFactorResearchService.LatestDailyPath, Encoding.UTF8));
                    if (prev != null)
                    {
                        prevDate = prev.date ?? "";
                        prevId = string.IsNullOrEmpty(prev.snapshotId) ? "" : prev.snapshotId;
                        if (prev.date == snap.date) snap.previousSnapshotId = prev.previousSnapshotId ?? "";
                        else snap.previousSnapshotId = prevId;
                    }
                }
            }
            catch { }
            if (snap.previousSnapshotId == null) snap.previousSnapshotId = "";
        }

        public static QpFactorSnapshotIndex LoadSnapshotIndex()
        {
            try
            {
                if (!File.Exists(SnapshotIndexPath)) return new QpFactorSnapshotIndex();
                QpFactorSnapshotIndex idx = Api.Deserialize<QpFactorSnapshotIndex>(File.ReadAllText(SnapshotIndexPath, Encoding.UTF8));
                if (idx == null) idx = new QpFactorSnapshotIndex();
                if (idx.items == null) idx.items = new List<QpFactorSnapshotVersion>();
                return idx;
            }
            catch { return new QpFactorSnapshotIndex(); }
        }

        public static void SaveSnapshotIndex(QpFactorDailySnapshot snap)
        {
            if (snap == null || string.IsNullOrEmpty(snap.snapshotId)) return;
            QpFactorSnapshotIndex idx = LoadSnapshotIndex();
            List<QpFactorSnapshotVersion> keep = new List<QpFactorSnapshotVersion>();
            foreach (QpFactorSnapshotVersion v in idx.items) if (v != null && v.date != snap.date) keep.Add(v);
            QpFactorSnapshotVersion nv = new QpFactorSnapshotVersion();
            nv.date = snap.date; nv.snapshotId = snap.snapshotId; nv.previousSnapshotId = snap.previousSnapshotId ?? "";
            nv.payloadSha256 = snap.payloadSha256; nv.rows = snap.rows == null ? 0 : snap.rows.Count; nv.factors = snap.factorCount;
            nv.generatedAt = snap.generatedAt; nv.source = snap.source;
            keep.Add(nv);
            keep.Sort(delegate(QpFactorSnapshotVersion a, QpFactorSnapshotVersion b) { return string.CompareOrdinal(a.date ?? "", b.date ?? ""); });
            if (keep.Count > 120) keep.RemoveRange(0, keep.Count - 120);
            idx.items = keep;
            idx.updatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            Directory.CreateDirectory(System.IO.Path.Combine(Dir, "versions"));
            File.WriteAllText(SnapshotIndexPath, Api.Serialize(idx), new UTF8Encoding(false));
        }

        public static string LatestSnapshotId()
        {
            try
            {
                if (!File.Exists(QpFactorResearchService.LatestDailyPath)) return "";
                QpFactorDailySnapshot s = Api.Deserialize<QpFactorDailySnapshot>(File.ReadAllText(QpFactorResearchService.LatestDailyPath, Encoding.UTF8));
                return s == null ? "" : (s.snapshotId ?? "");
            }
            catch { return ""; }
        }

        public static string SnapshotVersionSummary()
        {
            QpFactorSnapshotIndex idx = LoadSnapshotIndex();
            if (idx.items == null || idx.items.Count == 0) return "尚无版本化因子快照（打开因子中心点“更新体检”生成）";
            QpFactorSnapshotVersion last = idx.items[idx.items.Count - 1];
            string prev = string.IsNullOrEmpty(last.previousSnapshotId) ? "无" : last.previousSnapshotId;
            return "最新快照 " + last.snapshotId + "（" + last.rows + " 行 · " + last.factors + " 因子 · SHA-256 " + (last.payloadSha256 ?? "").Substring(0, Math.Min(16, (last.payloadSha256 ?? "").Length)) + "…）· 上一版 " + prev + " · 本地保留版本 " + idx.items.Count + " 个";
        }

        static QpFactorHorizonStat PickHorizon(QpFactorEvalRow row, int horizon)
        {
            if (row == null || row.stats == null) return null;
            foreach (QpFactorHorizonStat s in row.stats) if (s != null && s.horizon == horizon) return s;
            return row.stats.Count > 0 ? row.stats[0] : null;
        }

        public static QpFactorLifecycleDoc BuildLifecycle(QpFactorEvalReport r, string snapshotId)
        {
            QpFactorLifecycleDoc doc = new QpFactorLifecycleDoc();
            doc.generatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            doc.snapshotId = snapshotId ?? "";
            doc.source = r == null ? "" : (r.source ?? "");
            doc.notes.Add("状态机：active 生产在用 / watch 观察 / retired 退役标记（不删除、不自动调权）/ draft 草稿（PIT 数据未接入）");
            doc.notes.Add("研究因子迁移只看 20 日 RankIC 的 Newey-West t 与 BH-FDR q≤0.10，并要求样本外同向；只读展示，不修改任何评分权重。");
            List<QpFactorDef> defs = QpFactorRegistry.All();
            foreach (QpFactorDef d in defs)
            {
                QpFactorLifecycleItem it = new QpFactorLifecycleItem();
                it.id = d.id; it.name = d.name; it.category = d.category; it.baseState = d.state; it.state = d.state;
                it.reason = "生产在用因子（不参与研究体检状态迁移）";
                if (d.state == "draft") it.reason = "PIT 财务草稿：等待 ann_date≤评估日 的数据接入";
                else if (d.state == "retired") it.reason = "注册表保留未启用（退役标记）";
                else
                {
                    QpFactorEvalRow row = null;
                    if (r != null && r.factors != null) foreach (QpFactorEvalRow x in r.factors) if (x != null && x.id == d.id) { row = x; break; }
                    if (row != null)
                    {
                        QpFactorHorizonStat st = PickHorizon(row, 20);
                        if (st != null)
                        {
                            it.horizon = st.horizon; it.days = st.days; it.rankIC = st.rankIC; it.icStd = st.icStd;
                            it.neweyWestT = st.neweyWestT; it.pValue = st.pValue; it.fdrQ = st.fdrQ; it.oosIC = st.oosIC; it.significant = st.significant;
                        }
                        if (st == null || st.days < 20)
                        {
                            it.state = "watch"; it.reason = "样本日不足（" + (st == null ? 0 : st.days) + "<20），仅观察";
                        }
                        else
                        {
                            bool finiteIC = !double.IsNaN(st.rankIC);
                            bool oosSame = finiteIC && !double.IsNaN(st.oosIC) && Math.Sign(st.oosIC) == Math.Sign(st.rankIC);
                            bool reverse = finiteIC && !double.IsNaN(st.oosIC) && Math.Abs(st.oosIC) >= 0.02 && Math.Sign(st.oosIC) != Math.Sign(st.rankIC);
                            bool negativeSig = !double.IsNaN(st.neweyWestT) && st.neweyWestT <= -1.96 && !double.IsNaN(st.oosIC) && st.oosIC < 0;
                            if (st.significant && finiteIC && Math.Abs(st.rankIC) >= 0.02 && oosSame && Math.Abs(st.oosIC) >= 0.01)
                            {
                                it.state = "active"; it.reason = "显著（q≤0.10 且 |NW t|≥1.96）且样本外同向";
                            }
                            else if ((st.significant && reverse) || negativeSig)
                            {
                                it.state = "retired"; it.reason = "显著反向/样本外失效（退役标记，仅观察，不删除）";
                            }
                            else
                            {
                                it.state = "watch"; it.reason = "统计不显著或样本外不稳（观察）";
                            }
                        }
                    }
                }
                doc.items.Add(it);
            }
            return doc;
        }

        public static void SaveLifecycle(QpFactorLifecycleDoc doc)
        {
            if (doc == null) return;
            Directory.CreateDirectory(Dir);
            File.WriteAllText(LifecyclePath, Api.Serialize(doc), new UTF8Encoding(false));
        }

        public static void SaveLifecycleFromEval(QpFactorEvalReport r)
        {
            try
            {
                QpFactorLifecycleDoc doc = BuildLifecycle(r, LatestSnapshotId());
                SaveLifecycle(doc);
            }
            catch { }
        }

        public static QpFactorLifecycleDoc LoadLifecycle()
        {
            try
            {
                if (!File.Exists(LifecyclePath)) return null;
                return Api.Deserialize<QpFactorLifecycleDoc>(File.ReadAllText(LifecyclePath, Encoding.UTF8));
            }
            catch { return null; }
        }

        static string ST(double v, int digits)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "—";
            return (v >= 0 ? "+" : "") + v.ToString("F" + digits, CultureInfo.InvariantCulture);
        }

        static string P(double v, int digits)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "—";
            return v.ToString("F" + digits, CultureInfo.InvariantCulture);
        }

        public static string BuildLedgerSection(QpFactorEvalReport r)
        {
            StringBuilder b = new StringBuilder();
            string snapId = LatestSnapshotId();
            QpFactorLifecycleDoc doc = BuildLifecycle(r, snapId);
            b.AppendLine("【三、因子台账 2.0：统计检验、状态机与 PIT（只读）】");
            b.AppendLine("· 口径：IC 序列用 Newey-West 自相关稳健标准误（Bartlett 核，滞后阶数自动）；BH-FDR 对全部因子×周期检验统一校正；q≤0.10 且 |NW t|≥1.96 记显著；只读展示，不自动调权/删除因子。");
            b.AppendLine("因子ID            名称        状态     NW_t     p值     FDR_q   样本外IC  说明");
            foreach (QpFactorLifecycleItem it in doc.items)
            {
                bool research = false;
                foreach (string rid in QpFactorResearchService.ResearchIds) if (rid == it.id) { research = true; break; }
                if (!research) continue;
                b.AppendLine(PadRight(it.id, 17) + " " + PadRight(it.name, 10) + " " + PadRight(it.state, 7) + " "
                    + PadRight(ST(it.neweyWestT, 2), 7) + " " + PadRight(P(it.pValue, 3), 6) + " " + PadRight(P(it.fdrQ, 3), 6) + " "
                    + PadRight(ST(it.oosIC, 3), 8) + " " + it.reason);
            }
            int a = 0, w = 0, rt = 0, d = 0;
            foreach (QpFactorLifecycleItem it in doc.items)
            {
                if (it.state == "active") a++; else if (it.state == "watch") w++; else if (it.state == "retired") rt++; else d++;
            }
            b.AppendLine("· 状态机汇总：active " + a + " · watch " + w + " · retired " + rt + " · draft " + d + "（retired 仅标记不删除；draft 财务因子 PIT 未接入不参与计算）");
            b.AppendLine("· 快照版本：" + SnapshotVersionSummary());
            string asOf = r != null && !string.IsNullOrEmpty(r.endDate) ? r.endDate : DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            b.AppendLine("· " + QpFinancialPitService.SummaryText(asOf));
            b.AppendLine("· PIT 规则：财务观测必须带公告日 ann_date，只有 ann_date≤评估日 才能进入截面；缺失 ann_date 一律剔除，不猜测报告期。");
            return b.ToString();
        }

        static string PadRight(string s, int width)
        {
            s = s ?? "";
            if (s.Length >= width) return s;
            return s.PadRight(width);
        }

        public static List<QpFactorAttributionRow> ComputeAttribution(QpFactorDailySnapshot snap, QpFactorEvalReport eval, List<KeyValuePair<string, double>> weights)
        {
            List<QpFactorAttributionRow> rows = new List<QpFactorAttributionRow>();
            if (snap == null || snap.rows == null || snap.rows.Count == 0 || weights == null || weights.Count == 0) return rows;
            Dictionary<string, QpFactorDailyRow> byCode = new Dictionary<string, QpFactorDailyRow>();
            foreach (QpFactorDailyRow r in snap.rows)
            {
                if (r == null) continue;
                string c6 = Code6(r.code);
                if (!string.IsNullOrEmpty(c6)) byCode[c6] = r;
            }
            double totalW = 0;
            foreach (KeyValuePair<string, double> kv in weights) if (kv.Value > 0 && !double.IsNaN(kv.Value)) totalW += kv.Value;
            if (totalW <= 0) return rows;
            for (int fi = 0; fi < QpFactorResearchService.ResearchIds.Length; fi++)
            {
                string fid = QpFactorResearchService.ResearchIds[fi];
                List<double> vals = new List<double>();
                foreach (QpFactorDailyRow r in snap.rows)
                {
                    double v;
                    if (r != null && r.factors != null && r.factors.TryGetValue(fid, out v) && !double.IsNaN(v) && !double.IsInfinity(v)) vals.Add(v);
                }
                if (vals.Count == 0) continue;
                vals.Sort();
                double[] sorted = vals.ToArray();
                double coveredW = 0, weightedPct = 0; int coveredCount = 0;
                HashSet<string> seen = new HashSet<string>();
                foreach (KeyValuePair<string, double> kv in weights)
                {
                    if (kv.Value <= 0 || double.IsNaN(kv.Value)) continue;
                    string c6 = Code6(kv.Key);
                    if (!seen.Add(c6)) { }
                    QpFactorDailyRow r;
                    if (!byCode.TryGetValue(c6, out r) || r.factors == null) continue;
                    double v;
                    if (!r.factors.TryGetValue(fid, out v) || double.IsNaN(v) || double.IsInfinity(v)) continue;
                    double pct = QpFactorV2Stats.Percentile(sorted, v);
                    if (double.IsNaN(pct)) continue;
                    coveredW += kv.Value; weightedPct += pct * kv.Value; coveredCount++;
                }
                QpFactorAttributionRow ar = new QpFactorAttributionRow();
                ar.factorId = fid; ar.name = QpFactorResearchService.ResearchNames[fi];
                ar.coveredHoldings = coveredCount;
                ar.coveredWeightPct = coveredW / totalW * 100.0;
                if (coveredW > 0) { ar.avgPercentile = weightedPct / coveredW; ar.tilt = ar.avgPercentile - 50.0; }
                if (eval != null && eval.factors != null)
                {
                    foreach (QpFactorEvalRow er in eval.factors)
                    {
                        if (er == null || er.id != fid) continue;
                        QpFactorHorizonStat st = PickHorizon(er, 20);
                        if (st != null) ar.spread20 = st.spread;
                        break;
                    }
                }
                if (!double.IsNaN(ar.tilt) && !double.IsNaN(ar.spread20)) ar.proxyContributionPct = ar.tilt / 100.0 * ar.spread20;
                rows.Add(ar);
            }
            return rows;
        }

        public static List<KeyValuePair<string, double>> BuildHoldingProxyWeights(PortfolioState st, PortfolioData pf)
        {
            List<KeyValuePair<string, double>> list = new List<KeyValuePair<string, double>>();
            if (st == null || st.ActiveHoldings == null) return list;
            Dictionary<string, double> agg = new Dictionary<string, double>();
            foreach (HoldingConfig h in st.ActiveHoldings)
            {
                if (h == null || h.amount <= 0 || string.IsNullOrEmpty(h.code)) continue;
                PortfolioFund f = null;
                if (pf != null && pf.funds != null) foreach (PortfolioFund x in pf.funds) if (x != null && x.code == h.code) { f = x; break; }
                if (f == null && st.AllFunds != null) foreach (PortfolioFund x in st.AllFunds) if (x != null && x.code == h.code) { f = x; break; }
                if (f == null) continue;
                string m, c, label;
                if (!KlineService.ResolveFundProxy(f, out m, out c, out label)) continue;
                string c6 = Code6(c);
                double prev;
                agg.TryGetValue(c6, out prev);
                agg[c6] = prev + h.amount;
            }
            foreach (KeyValuePair<string, double> kv in agg) list.Add(new KeyValuePair<string, double>(kv.Key, kv.Value));
            return list;
        }

        public static string BuildAttributionSection(QpFactorEvalReport eval, PortfolioState st, PortfolioData pf)
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("【四、组合因子暴露归因（只读研究，不是实际收益归因）】");
            QpFactorDailySnapshot snap = null;
            try
            {
                if (File.Exists(QpFactorResearchService.LatestDailyPath)) snap = Api.Deserialize<QpFactorDailySnapshot>(File.ReadAllText(QpFactorResearchService.LatestDailyPath, Encoding.UTF8));
            }
            catch { }
            if (snap == null || snap.rows == null || snap.rows.Count == 0)
            {
                b.AppendLine("· 当日因子截面快照缺失（打开因子中心点“更新体检”生成 daily\\latest.json 后再看）。");
                return b.ToString();
            }
            List<KeyValuePair<string, double>> weights = BuildHoldingProxyWeights(st, pf);
            if (weights.Count == 0)
            {
                b.AppendLine("· 无可用持仓代理（需持仓金额>0 且已配置 ETF/代理代码）。");
                return b.ToString();
            }
            List<QpFactorAttributionRow> rows = ComputeAttribution(snap, eval, weights);
            b.AppendLine("· 快照：" + (snap.date ?? "—") + " · " + (snap.rows.Count) + " 个标的" + (string.IsNullOrEmpty(snap.snapshotId) ? "" : " · " + snap.snapshotId));
            b.AppendLine("· 口径：持仓按代理 ETF 映射后合成权重；暴露=持仓在当日截面中的因子分位（0=最低，100=最高）；倾斜=暴露-50；隐含价差贡献=倾斜/100×20日多空价差（百分点）。只是研究暴露画像与价差代理，不代表实际收益归因或因果。");
            b.AppendLine("因子ID            名称        覆盖权重  平均暴露  倾斜     20日多空差   隐含价差贡献");
            foreach (QpFactorAttributionRow r in rows)
            {
                if (r.coveredHoldings == 0)
                {
                    b.AppendLine(PadRight(r.factorId, 17) + " " + PadRight(r.name, 10) + " 无重叠（持仓代理不在当日因子截面）");
                    continue;
                }
                b.AppendLine(PadRight(r.factorId, 17) + " " + PadRight(r.name, 10) + " " + PadRight(P(r.coveredWeightPct, 0) + "%", 8) + " "
                    + PadRight(P(r.avgPercentile, 1), 8) + " " + PadRight(ST(r.tilt, 1), 8) + " "
                    + PadRight(ST(r.spread20, 2) + "%", 11) + " " + ST(r.proxyContributionPct, 2) + "pp");
            }
            return b.ToString();
        }
    }
}
