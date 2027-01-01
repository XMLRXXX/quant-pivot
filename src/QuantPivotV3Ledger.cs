using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace QuantPivot
{
    // ======================= v3.0 append-only plan ledger =======================

    class QpLedgerRecord
    {
        public string ruleVersion = "3.0";
        public string date = "";
        public int revision = 1;
        public string generatedAt = "";
        public string savedAt = "";
        public string asOf = "";
        public string band = "";
        public double targetRatio;
        public double totalAssets, cash, targetEquity, buyBudget, equityAfter, riskUsedPct;
        public string dataStatus = "";
        public string windowStatus = "";
        public bool actionable;
        public string action = "";
        public string noTradeReason = "";
        public string submittedAt = "";
        public List<PlanOrder> orders = new List<PlanOrder>();
        public List<PlanOrder> blockedOrders = new List<PlanOrder>();
        public List<string> notices = new List<string>();
    }

    class QpAuditLine
    {
        public string savedAt;
        public string date;
        public int revision;
        public string asOf;
        public string band;
        public string dataStatus;
        public string windowStatus;
        public int executableCount;
        public int prescheduleCount;
        public int lockedCount;
        public int blockedCount;
        public double buyTotal;
        public double sellTotal;
        public double buyBudget;
        public string action;
        public string noTradeReason;
    }

    class QpHorizonStat
    {
        public int horizon;
        public int total;
        public int evaluated;
        public int wins;
        public int losses;
        public double winRate = double.NaN;
        public double avgWin;
        public double avgLoss;
        public double expectancy = double.NaN;
        public double breakEvenWin = double.NaN;
    }

    class QpFundExcess
    {
        public string code = "";
        public string name = "";
        public int observations;
        public double avgSignalPct;
        public double avgBenchPct;
        public double avgExcessPct;
    }

    class QpDeviation
    {
        public string date = "";
        public string text = "";
    }

    class QpForwardStats
    {
        public string updatedAt = "";
        public int ledgerRecords;
        public int signals;
        public int evaluated20;
        public double falseStopRate = double.NaN;
        public int falseStopCount;
        public int falseStopBase;
        public int blockedShadowCount;
        public double blockedShadowAvgPct = double.NaN;
        public List<QpHorizonStat> horizons = new List<QpHorizonStat>();
        public List<QpFundExcess> fundExcess = new List<QpFundExcess>();
        public List<QpDeviation> deviations = new List<QpDeviation>();
    }

    static class QpPlanLedger
    {
        public static string LedgerDir
        {
            get { return Path.Combine(PlanStore.StateDir, "ledger"); }
        }

        public static string AuditPath
        {
            get { return Path.Combine(PlanStore.StateDir, "audit.jsonl"); }
        }

        static QpLedgerRecord ToRecord(PlanResult r, int rev, string savedAt, string submittedAt)
        {
            QpLedgerRecord x = new QpLedgerRecord();
            x.date = r.date; x.revision = rev; x.generatedAt = r.generatedAt; x.savedAt = savedAt;
            x.asOf = r.generatedAt; x.band = r.band; x.targetRatio = r.targetRatio;
            x.totalAssets = r.totalAssets; x.cash = r.cash; x.targetEquity = r.targetEquity;
            x.buyBudget = r.buyBudget; x.equityAfter = r.equityAfter; x.riskUsedPct = r.riskUsedPct;
            x.dataStatus = r.dataStatus; x.windowStatus = r.windowStatus; x.actionable = r.actionable;
            x.action = r.action; x.noTradeReason = r.noTradeReason; x.submittedAt = submittedAt ?? "";
            if (r.orders != null) x.orders.AddRange(r.orders);
            if (r.blockedOrders != null) x.blockedOrders.AddRange(r.blockedOrders);
            if (r.notices != null) x.notices.AddRange(r.notices);
            return x;
        }

        public static int SaveSnapshot(PlanResult r)
        {
            if (r == null || string.IsNullOrEmpty(r.date)) return 0;
            try
            {
                Directory.CreateDirectory(LedgerDir);
                int maxRev = 0;
                foreach (string p in Directory.GetFiles(LedgerDir, r.date + "_r*.json"))
                {
                    string fn = Path.GetFileNameWithoutExtension(p);
                    int idx = fn.LastIndexOf("_r", StringComparison.Ordinal);
                    int rev;
                    if (idx >= 0 && int.TryParse(fn.Substring(idx + 2), out rev) && rev > maxRev) maxRev = rev;
                }
                int next = maxRev + 1;
                string savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                string submittedAt = PlanStore.SubmittedAt(r.date);
                QpLedgerRecord rec = ToRecord(r, next, savedAt, submittedAt);
                string path = Path.Combine(LedgerDir, r.date + "_r" + next.ToString(CultureInfo.InvariantCulture) + ".json");
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, Api.Serialize(rec), new UTF8Encoding(false));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);

                QpAuditLine line = new QpAuditLine();
                line.savedAt = savedAt; line.date = r.date; line.revision = next; line.asOf = r.generatedAt;
                line.band = r.band; line.dataStatus = r.dataStatus; line.windowStatus = r.windowStatus;
                line.executableCount = r.executableCount; line.prescheduleCount = r.prescheduleCount; line.lockedCount = r.lockedCount;
                line.blockedCount = r.blockedOrders == null ? 0 : r.blockedOrders.Count;
                line.buyTotal = r.buyTotal; line.sellTotal = r.sellTotal; line.buyBudget = r.buyBudget;
                line.action = r.action; line.noTradeReason = r.noTradeReason;
                File.AppendAllText(AuditPath, Api.Serialize(line) + "\r\n", new UTF8Encoding(false));
                return next;
            }
            catch { return 0; }
        }

        public static List<QpLedgerRecord> LoadRecords()
        {
            List<QpLedgerRecord> list = new List<QpLedgerRecord>();
            try
            {
                if (!Directory.Exists(LedgerDir)) return list;
                foreach (string p in Directory.GetFiles(LedgerDir, "*.json"))
                {
                    try
                    {
                        QpLedgerRecord rec = Api.Deserialize<QpLedgerRecord>(File.ReadAllText(p, Encoding.UTF8));
                        if (rec != null && !string.IsNullOrEmpty(rec.date)) list.Add(rec);
                    }
                    catch { }
                }
            }
            catch { }
            list.Sort(delegate(QpLedgerRecord a, QpLedgerRecord b)
            {
                int c = string.CompareOrdinal(a.date ?? "", b.date ?? "");
                if (c != 0) return c;
                return a.revision.CompareTo(b.revision);
            });
            return list;
        }

        static int FindBaseIndex(KlineSeries ks, string date)
        {
            if (ks == null || ks.bars == null || ks.bars.Count == 0) return -1;
            for (int i = 0; i < ks.bars.Count; i++)
                if (string.CompareOrdinal(ks.bars[i].date ?? "", date ?? "") >= 0) return i;
            return -1;
        }

        static double ForwardReturn(KlineSeries ks, int baseIdx, int horizon)
        {
            if (ks == null || ks.bars == null || baseIdx < 0) return double.NaN;
            int j = baseIdx + horizon;
            if (j >= ks.bars.Count) return double.NaN;
            double b = ks.bars[baseIdx].close, e = ks.bars[j].close;
            if (b <= 0 || e <= 0) return double.NaN;
            return (e / b - 1.0) * 100.0;
        }

        static double MaxRiseAfter(KlineSeries ks, int baseIdx, int horizon)
        {
            if (ks == null || ks.bars == null || baseIdx < 0) return double.NaN;
            double b = ks.bars[baseIdx].close;
            if (b <= 0) return double.NaN;
            double mx = b;
            int end = Math.Min(ks.bars.Count - 1, baseIdx + horizon);
            bool any = false;
            for (int j = baseIdx + 1; j <= end; j++)
            {
                if (ks.bars[j].close > mx) mx = ks.bars[j].close;
                any = true;
            }
            if (!any) return double.NaN;
            return (mx / b - 1.0) * 100.0;
        }

        public static QpForwardStats BuildStats(List<QpLedgerRecord> records, Dictionary<string, KlineSeries> series, KlineSeries benchmark, DateTime asOf)
        {
            QpForwardStats st = new QpForwardStats();
            st.updatedAt = asOf.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            if (records == null) records = new List<QpLedgerRecord>();
            st.ledgerRecords = records.Count;
            int[] hs = new int[] { 1, 5, 20, 60 };
            Dictionary<int, QpHorizonStat> map = new Dictionary<int, QpHorizonStat>();
            foreach (int h in hs)
            {
                QpHorizonStat x = new QpHorizonStat(); x.horizon = h; map[h] = x; st.horizons.Add(x);
            }
            Dictionary<string, QpFundExcess> excess = new Dictionary<string, QpFundExcess>();
            Dictionary<string, List<string>> ordersByDate = new Dictionary<string, List<string>>();
            string today = asOf.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            int falseStop = 0, falseBase = 0, shadowCnt = 0; double shadowSum = 0;

            foreach (QpLedgerRecord rec in records)
            {
                string recDate = rec.date ?? "";
                if (recDate.Length == 0) continue;
                if (string.CompareOrdinal(recDate, today) > 0) continue; // PIT: never evaluate future records
                List<string> diffSig;
                if (!ordersByDate.TryGetValue(recDate, out diffSig)) { diffSig = new List<string>(); ordersByDate[recDate] = diffSig; }
                else if (rec.revision > 1 && rec.notices != null)
                {
                    QpDeviation dv = new QpDeviation();
                    dv.date = recDate;
                    dv.text = recDate + " 修订 r" + rec.revision + "：可执行 " + (rec.orders == null ? 0 : rec.orders.Count) + " 笔，预算 ¥" + rec.buyBudget.ToString("N2", CultureInfo.InvariantCulture);
                    st.deviations.Add(dv);
                }
                if (rec.orders != null)
                {
                    foreach (PlanOrder o in rec.orders)
                    {
                        if (o == null || (o.status != "ok" && o.status != "preschedule" && o.status != "review")) continue;
                        KlineSeries ks;
                        if (series == null || !series.TryGetValue(o.code, out ks) || ks == null || !ks.ok || ks.bars == null) continue;
                        int bi = FindBaseIndex(ks, recDate);
                        if (bi < 0) continue;
                        st.signals++;
                        double sign = o.side == "sell" ? -1.0 : 1.0;
                        foreach (int h in hs)
                        {
                            double f = ForwardReturn(ks, bi, h);
                            if (double.IsNaN(f)) continue;
                            double net = (sign * f) - 0.30; // 双边费用/滑点保守扣 0.30%
                            QpHorizonStat hsx = map[h];
                            hsx.total++;
                            hsx.evaluated++;
                            if (net > 0) { hsx.wins++; hsx.avgWin += net; } else { hsx.losses++; hsx.avgLoss += Math.Abs(net); }
                        }
                        if (o.side == "sell")
                        {
                            double rise = MaxRiseAfter(ks, bi, 20);
                            if (!double.IsNaN(rise))
                            {
                                falseBase++;
                                if (rise > 2.0) falseStop++;
                            }
                        }
                        {
                            double ret20 = ForwardReturn(ks, bi, 20);
                            if (!double.IsNaN(ret20))
                            {
                                string key = o.code + "|" + o.name;
                                QpFundExcess fe;
                                if (!excess.TryGetValue(key, out fe)) { fe = new QpFundExcess(); fe.code = o.code; fe.name = o.name; excess[key] = fe; }
                                double benchEx = 0;
                                if (benchmark != null && benchmark.bars != null)
                                {
                                    int bbi = FindBaseIndex(benchmark, recDate);
                                    double br = ForwardReturn(benchmark, bbi, 20);
                                    if (!double.IsNaN(br)) benchEx = br;
                                }
                                fe.observations++;
                                fe.avgSignalPct += sign * ret20;
                                fe.avgBenchPct += benchEx;
                                fe.avgExcessPct += (sign * ret20 - benchEx);
                            }
                        }
                    }
                }
                if (rec.blockedOrders != null)
                {
                    foreach (PlanOrder o in rec.blockedOrders)
                    {
                        if (o == null || o.side != "buy") continue;
                        KlineSeries ks;
                        if (series == null || !series.TryGetValue(o.code, out ks) || ks == null || !ks.ok || ks.bars == null) continue;
                        int bi = FindBaseIndex(ks, recDate);
                        double f = ForwardReturn(ks, bi, 20);
                        if (double.IsNaN(f)) continue;
                        shadowCnt++; shadowSum += (f - 0.30);
                    }
                }
            }
            foreach (QpHorizonStat x in st.horizons)
            {
                if (x.evaluated <= 0) continue;
                x.winRate = (double)x.wins / x.evaluated;
                x.avgWin = x.wins > 0 ? x.avgWin / x.wins : 0;
                x.avgLoss = x.losses > 0 ? x.avgLoss / x.losses : 0;
                x.expectancy = x.winRate * x.avgWin - (1.0 - x.winRate) * x.avgLoss;
                double denom = x.avgWin + x.avgLoss;
                x.breakEvenWin = denom > 0 ? x.avgLoss / denom : double.NaN;
                if (x.horizon == 20) st.evaluated20 = x.evaluated;
            }
            st.falseStopCount = falseStop; st.falseStopBase = falseBase;
            st.falseStopRate = falseBase > 0 ? (double)falseStop / falseBase : double.NaN;
            st.blockedShadowCount = shadowCnt;
            st.blockedShadowAvgPct = shadowCnt > 0 ? shadowSum / shadowCnt : double.NaN;
            foreach (QpFundExcess fe in excess.Values)
            {
                if (fe.observations <= 0) continue;
                fe.avgSignalPct /= fe.observations;
                fe.avgBenchPct /= fe.observations;
                fe.avgExcessPct /= fe.observations;
                st.fundExcess.Add(fe);
            }
            st.fundExcess.Sort(delegate(QpFundExcess a, QpFundExcess b) { return a.avgExcessPct.CompareTo(b.avgExcessPct); });
            return st;
        }

        static bool h20(KlineSeries ks, int baseIdx, out double ret20)
        {
            ret20 = ForwardReturn(ks, baseIdx, 20);
            return !double.IsNaN(ret20);
        }
    }

    // v3.1 fixed-fractional risk stress test (10 consecutive stops).
    class QpStressRow
    {
        public double riskPct;
        public double remaining;
        public double lossAmount;
        public double needReboundPct;
    }

    static class QpStressMath
    {
        public static QpStressRow AfterLosses(double total, double riskPct, int losses)
        {
            QpStressRow r = new QpStressRow();
            r.riskPct = riskPct;
            if (total <= 0 || losses <= 0) { r.remaining = Math.Max(0, total); r.needReboundPct = 0; return r; }
            double frac = Math.Max(0.0, Math.Min(0.95, riskPct / 100.0));
            double remain = total * Math.Pow(1.0 - frac, losses);
            r.remaining = remain;
            r.lossAmount = total - remain;
            r.needReboundPct = remain > 0.0001 ? (total / remain - 1.0) * 100.0 : double.NaN;
            return r;
        }
    }

    // v3.1 one-click local backup of user state (never uploads; skips kline cache).
    static class QpBackupService
    {
        public static string BackupRoot
        {
            get { return Path.Combine(Store.DataRoot, "backups"); }
        }

        static string LatestDir()
        {
            try
            {
                if (!Directory.Exists(BackupRoot)) return "";
                string[] dirs = Directory.GetDirectories(BackupRoot, "qp-backup-*");
                if (dirs.Length == 0) return "";
                Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
                return dirs[dirs.Length - 1];
            }
            catch { return ""; }
        }

        public static string LastBackupText()
        {
            string d = LatestDir();
            if (string.IsNullOrEmpty(d)) return "暂无本地备份";
            try
            {
                int n = 0;
                foreach (string f in Directory.GetFiles(d, "*", SearchOption.AllDirectories)) if (!f.EndsWith("backup_info.txt", StringComparison.OrdinalIgnoreCase)) n++;
                return Directory.GetCreationTime(d).ToString("MM-dd HH:mm", CultureInfo.InvariantCulture) + " · " + n + " 个文件";
            }
            catch { return "暂无本地备份"; }
        }

        static int CopyDir(string src, string dst)
        {
            if (!Directory.Exists(src)) return 0;
            int n = 0;
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src))
            {
                if (f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
                n++;
            }
            foreach (string d in Directory.GetDirectories(src))
            {
                string name = Path.GetFileName(d);
                if (name.Equals("backups", StringComparison.OrdinalIgnoreCase)) continue;
                if (name.Equals("kline", StringComparison.OrdinalIgnoreCase)) continue;
                n += CopyDir(d, Path.Combine(dst, name));
            }
            return n;
        }

        public static string CreateBackup(out int copiedFiles)
        {
            copiedFiles = 0;
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            Directory.CreateDirectory(BackupRoot);
            string dir = Path.Combine(BackupRoot, "qp-backup-" + stamp);
            int seq = 2;
            while (Directory.Exists(dir)) dir = Path.Combine(BackupRoot, "qp-backup-" + stamp + "-" + seq++);
            Directory.CreateDirectory(dir);
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] rootFiles = new string[] { "config.json", "portfolio.json", "watchlist.json", "plan.json" };
            foreach (string fn in rootFiles)
            {
                string src = Path.Combine(baseDir, fn);
                if (File.Exists(src))
                {
                    File.Copy(src, Path.Combine(dir, fn), true);
                    copiedFiles++;
                }
            }
            string dataDir = Store.DataRoot;
            string[] stateDirs = new string[] { Path.Combine("plan", "ledger"), "recovery", "history", "paper" };
            foreach (string rel in stateDirs)
            {
                string src = Path.Combine(dataDir, rel);
                string dst = Path.Combine(dir, "data", rel);
                if (rel.StartsWith("plan", StringComparison.Ordinal))
                {
                    // include plan state/results/audit alongside ledger
                    string planSrc = Path.Combine(dataDir, "plan");
                    copiedFiles += CopyPlanDir(planSrc, Path.Combine(dir, "data", "plan"));
                }
                else copiedFiles += CopyDir(src, dst);
            }
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("QuantPivot 本地备份");
                sb.AppendLine("备份时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                sb.AppendLine("文件数：" + copiedFiles);
                sb.AppendLine("包含：config.json / portfolio.json / watchlist.json / plan.json / data/plan / data/recovery / data/history / data/paper（模拟盘，独立隔离）");
                sb.AppendLine("不含：data/kline 行情缓存、data/backups 旧备份。");
                sb.AppendLine("还原：关闭枢机后，将本目录根文件复制回程序目录，data 子目录复制回程序目录的 data 下。");
                sb.AppendLine("提醒：config.json 可能包含本机保存的数据源配置，请勿把备份目录发给他人。");
                File.WriteAllText(Path.Combine(dir, "backup_info.txt"), sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
            return dir;
        }

        static int CopyPlanDir(string src, string dst)
        {
            if (!Directory.Exists(src)) return 0;
            Directory.CreateDirectory(dst);
            int n = 0;
            foreach (string f in Directory.GetFiles(src))
            {
                if (f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
                n++;
            }
            foreach (string d in Directory.GetDirectories(src))
            {
                string name = Path.GetFileName(d);
                if (name.Equals("kline", StringComparison.OrdinalIgnoreCase)) continue;
                n += CopyDir(d, Path.Combine(dst, name));
            }
            return n;
        }
    }
}
