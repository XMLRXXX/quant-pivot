using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace QuantPivot
{
    // v4.3 市场情绪周期（六阶段）+ 主线识别（只读，不生成操作信号）
    class QpSentimentDay
    {
        public string date = "", rawPhase = "", confirmedPhase = "";
        public double rawScore = double.NaN, ema = double.NaN, breadthPct = double.NaN, zt = double.NaN, dt = double.NaN;
        public int lianbanHeight = 0, lianbanCount = 0;
    }

    class QpSentimentState
    {
        public string schemaVersion = "qp.sentiment.state.v1";
        public string lastDate = "", lastConfirmedPhase = "", pendingPhase = "";
        public int pendingCount = 0;
        public bool hasEma = false, hasPrevZt = false;
        public double prevEma = 0, prevZt = 0;
        public List<QpSentimentDay> history = new List<QpSentimentDay>();
    }

    class QpMainlineRow
    {
        public string name = "", type = "", confidence = "", label = "", evidence = "";
        public double boardPct = double.NaN, score = double.NaN;
        public int limitUpCount = 0, lianbanMax = 0, rank = 0;
    }

    class QpSentimentReport
    {
        public string schemaVersion = "qp.sentiment.report.v2";
        public string generatedAt = "", date = "", rawPhase = "", confirmedPhase = "", pendingPhase = "", vetoReason = "";
        public bool confirmed = false, veto = false;
        public int pendingCount = 0, lianbanHeight = 0, lianbanCount = 0, ladderCovered = 0;
        public double rawScore = double.NaN, ema = double.NaN, evidenceCoveragePct = 0;
        public double breadthPct = double.NaN, zt = double.NaN, dt = double.NaN, ztRatio = double.NaN, sealRate = double.NaN, promotionRate = double.NaN, amountRatio = double.NaN;
        public bool hasLimitPool = false, indexAboveMa20 = false, mainFlowPositive = false, hasMainFlow = false;
        public double mainFlow = double.NaN;
        public List<string> notes = new List<string>();
        public List<string> ladder = new List<string>();
        public List<string> filteredBroad = new List<string>();
        public List<QpMainlineRow> mainlines = new List<QpMainlineRow>();
    }

    static class QpSentimentService
    {
        public static string Dir { get { return Path.Combine(Store.DataRoot, "sentiment"); } }
        public static string StatePath { get { return Path.Combine(Dir, "state.json"); } }
        public static string LatestPath { get { return Path.Combine(Dir, "latest.json"); } }
        public static string LatestTextPath { get { return Path.Combine(Dir, "latest.txt"); } }

        static readonly string[] WeakPhases = new string[] { "冰点", "退潮" };

        static bool Finite(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }

        static double Clamp(double v, double lo, double hi)
        {
            if (double.IsNaN(v)) return lo;
            if (v < lo) return lo;
            if (v > hi) return hi;
            return v;
        }

        public static QpSentimentState LoadState()
        {
            try
            {
                if (!File.Exists(StatePath)) return new QpSentimentState();
                QpSentimentState s = Api.Deserialize<QpSentimentState>(File.ReadAllText(StatePath, Encoding.UTF8));
                if (s == null) s = new QpSentimentState();
                if (s.history == null) s.history = new List<QpSentimentDay>();
                return s;
            }
            catch { return new QpSentimentState(); }
        }

        public static void SaveState(QpSentimentState st)
        {
            if (st == null) return;
            Directory.CreateDirectory(Dir);
            File.WriteAllText(StatePath, Api.Serialize(st), new UTF8Encoding(false));
        }

        static string RawPhase(double score, double delta, string prevConfirmed)
        {
            if (score < 25) return "冰点";
            if (score >= 65) return "高潮";
            if (score >= 48)
            {
                if (delta <= -5 && (prevConfirmed == "主升" || prevConfirmed == "高潮")) return "退潮";
                return "主升";
            }
            if (score >= 30)
            {
                if ((prevConfirmed == "冰点" || prevConfirmed == "退潮") && delta >= 0) return "修复";
                if (delta <= -4 && (prevConfirmed == "启动" || prevConfirmed == "主升" || prevConfirmed == "高潮")) return "退潮";
                return "启动";
            }
            return "冰点";
        }

        public static QpSentimentReport Compute(QuoteSnapshot s, LimitPoolData lpd, DateTime now, QpSentimentState prev, out QpSentimentState next)
        {
            QpSentimentReport r = new QpSentimentReport();
            r.generatedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            if (prev == null) prev = new QpSentimentState();
            next = new QpSentimentState();
            next.lastDate = prev.lastDate; next.lastConfirmedPhase = prev.lastConfirmedPhase;
            next.pendingPhase = prev.pendingPhase; next.pendingCount = prev.pendingCount;
            next.hasEma = prev.hasEma; next.prevEma = prev.prevEma; next.hasPrevZt = prev.hasPrevZt; next.prevZt = prev.prevZt;
            if (prev.history != null) next.history = new List<QpSentimentDay>(prev.history);
            if (s == null)
            {
                r.rawPhase = "样本不足"; r.confirmedPhase = "样本不足"; r.veto = true; r.vetoReason = "无行情快照";
                r.notes.Add("无行情快照，fail-closed：不判断情绪阶段。");
                return r;
            }
            r.date = !string.IsNullOrEmpty(s.tradeDate) && s.tradeDate.Length >= 10 ? s.tradeDate.Substring(0, 10) : now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            double weighted = 0, weightSum = 0;
            if (Finite(s.up) && Finite(s.down) && s.up + s.down >= 50)
            {
                r.breadthPct = s.up / (s.up + s.down) * 100.0;
                weighted += Clamp(r.breadthPct, 0, 100) * 22.0; weightSum += 22.0;
            }
            double zt = Finite(s.zt) ? s.zt : double.NaN;
            double dt = Finite(s.dt) ? s.dt : double.NaN;
            r.hasLimitPool = lpd != null && lpd.ok && lpd.up != null && lpd.up.Count > 0;
            if (r.hasLimitPool)
            {
                if (Finite(lpd.zt)) zt = lpd.zt;
                if (Finite(lpd.dt)) dt = lpd.dt;
            }
            r.zt = zt; r.dt = dt;
            if (Finite(zt) && Finite(dt) && zt + dt > 0)
            {
                r.ztRatio = zt / (zt + dt + 1.0);
                weighted += Clamp(r.ztRatio * 100.0, 0, 100) * 18.0; weightSum += 18.0;
            }
            if (r.hasLimitPool)
            {
                int maxH = 0, multi = 0, broken = 0;
                SortedDictionary<int, int> levels = new SortedDictionary<int, int>();
                foreach (LimitStock x in lpd.up)
                {
                    if (x == null) continue;
                    int b = x.boards > 0 ? x.boards : 1;
                    if (b > maxH) maxH = b;
                    if (b >= 2) multi++;
                    if (x.broken > 0) broken++;
                    int cnt; levels.TryGetValue(b, out cnt); levels[b] = cnt + 1;
                }
                r.lianbanHeight = maxH; r.lianbanCount = multi; r.ladderCovered = levels.Count;
                double completeness = maxH > 0 ? Math.Min(1.0, levels.Count / (double)maxH) : 0;
                double ladderScore = Math.Min(7.0, maxH) / 7.0 * 60.0 + completeness * 40.0;
                weighted += Clamp(ladderScore, 0, 100) * 20.0; weightSum += 20.0;
                r.sealRate = lpd.up.Count > 0 ? Clamp(1.0 - broken / (double)lpd.up.Count, 0, 1) : double.NaN;
                if (Finite(r.sealRate)) { weighted += r.sealRate * 100.0 * 8.0; weightSum += 8.0; }
                bool prevZtValid = prev.lastDate != r.date && prev.hasPrevZt && prev.prevZt > 0;
                if (prevZtValid)
                {
                    r.promotionRate = Clamp(multi / Math.Max(1.0, prev.prevZt), 0, 1);
                    weighted += r.promotionRate * 100.0 * 7.0; weightSum += 7.0;
                }
                StringBuilder lb = new StringBuilder();
                foreach (KeyValuePair<int, int> kv in levels) { if (lb.Length > 0) lb.Append(" · "); lb.Append(kv.Key + "板 " + kv.Value + "只"); }
                r.ladder.Add("梯队分布（接口返回前 " + lpd.up.Count + " 只）：" + (lb.Length > 0 ? lb.ToString() : "—"));
                r.ladder.Add("连板高度 " + maxH + " 板 · 连板家数 " + multi + " · 梯队完整度 " + (completeness * 100.0).ToString("F0", CultureInfo.InvariantCulture) + "% · 炸板/开板标的 " + broken + " 只");
            }
            double amountForRatio = s.estAmount > 0 ? s.estAmount : s.amount;
            if (amountForRatio > 0 && s.avg5Amount > 0)
            {
                r.amountRatio = amountForRatio / s.avg5Amount;
                double volScore = Clamp((r.amountRatio - 0.6) / 0.8, 0, 1) * 100.0;
                weighted += volScore * 10.0; weightSum += 10.0;
            }
            if (s.hs300Price > 0 && s.hsMa20 > 0)
            {
                r.indexAboveMa20 = s.hs300Price >= s.hsMa20;
                weighted += (r.indexAboveMa20 ? 100.0 : 20.0) * 10.0; weightSum += 10.0;
            }
            if (Math.Abs(s.mainFlow) > 1e-9)
            {
                r.hasMainFlow = true; r.mainFlow = s.mainFlow;
                r.mainFlowPositive = s.mainFlow > 0;
                weighted += (r.mainFlowPositive ? 80.0 : 20.0) * 5.0; weightSum += 5.0;
            }
            r.evidenceCoveragePct = weightSum;
            if (weightSum < 40)
            {
                r.rawPhase = "样本不足"; r.confirmedPhase = "样本不足"; r.rawScore = double.NaN; r.veto = true;
                r.vetoReason = "情绪证据覆盖不足（" + weightSum.ToString("F0", CultureInfo.InvariantCulture) + "%<40%）";
                r.notes.Add("情绪证据不足，fail-closed：不判断阶段，不给出弱档/进攻提示。");
                return r;
            }
            r.rawScore = Clamp(weighted / weightSum, 0, 100);
            double ema = prev.hasEma ? 0.4 * r.rawScore + 0.6 * prev.prevEma : r.rawScore;
            r.ema = ema;
            double prevRef = prev.hasEma ? prev.prevEma : r.rawScore;
            double delta = r.rawScore - prevRef;
            string prevPhase = string.IsNullOrEmpty(prev.lastConfirmedPhase) ? "" : prev.lastConfirmedPhase;
            // 阶段按原始分与变化方向判定；EMA 仅作平滑参考展示，避免暴跌日被 EMA 滞后掩盖
            r.rawPhase = RawPhase(r.rawScore, delta, prevPhase);
            string candidate = r.rawPhase;
            string pendingPhase = prev.pendingPhase ?? "";
            int pendingCount = prev.pendingCount;
            bool sameDate = prev.lastDate == r.date;
            if (!sameDate)
            {
                if (pendingPhase == candidate) pendingCount++;
                else { pendingPhase = candidate; pendingCount = 1; }
            }
            else if (pendingPhase != candidate) { pendingPhase = candidate; pendingCount = 1; }
            if (pendingCount < 1) pendingCount = 1;
            string confirmed = "";
            if (!string.IsNullOrEmpty(prevPhase) && candidate == prevPhase) confirmed = candidate;
            else if (pendingCount >= 2) confirmed = candidate;
            else if (!string.IsNullOrEmpty(prevPhase)) confirmed = prevPhase;
            else confirmed = "待确认";
            r.pendingPhase = pendingPhase; r.pendingCount = pendingCount;
            r.confirmedPhase = confirmed;
            r.confirmed = confirmed == candidate && confirmed != "待确认";
            bool weak = Array.IndexOf(WeakPhases, confirmed) >= 0 || Array.IndexOf(WeakPhases, candidate) >= 0;
            r.veto = weak;
            r.vetoReason = weak ? "情绪处于冰点/退潮（原始 " + candidate + "，确认 " + confirmed + "），弱档否决：不生成进攻/加仓提示" : "";
            next.lastDate = r.date;
            next.lastConfirmedPhase = confirmed == "待确认" || confirmed == "样本不足" ? prevPhase : confirmed;
            next.pendingPhase = pendingPhase; next.pendingCount = pendingCount;
            next.hasEma = true; next.prevEma = ema;
            if (Finite(zt)) { next.hasPrevZt = true; next.prevZt = zt; }
            QpSentimentDay day = new QpSentimentDay();
            day.date = r.date; day.rawPhase = candidate; day.confirmedPhase = confirmed; day.rawScore = r.rawScore; day.ema = ema;
            day.breadthPct = r.breadthPct; day.zt = zt; day.dt = dt; day.lianbanHeight = r.lianbanHeight; day.lianbanCount = r.lianbanCount;
            List<QpSentimentDay> hist = new List<QpSentimentDay>();
            foreach (QpSentimentDay h in next.history) if (h != null && h.date != r.date) hist.Add(h);
            hist.Add(day);
            hist.Sort(delegate(QpSentimentDay a, QpSentimentDay b) { return string.CompareOrdinal(a.date ?? "", b.date ?? ""); });
            if (hist.Count > 60) hist.RemoveRange(0, hist.Count - 60);
            next.history = hist;

            r.mainlines = QpMainlineService.Build(s, lpd, out r.filteredBroad);
            r.notes.Add("口径：六阶段=冰点/启动/主升/高潮/退潮/修复；阶段按原始分与变化方向判定，EMA(α=0.4)仅作平滑参考展示；连续 2 个交易日同向确认；弱档（冰点/退潮）否决进攻提示。");
            r.notes.Add("只读展示：情绪与主线不生成操作信号，不修改操作单、闸门、模拟盘、真实账本或同步。");
            if (r.hasLimitPool) r.notes.Add("限制：涨跌停池来自东财 push2ex（每页 30 条），连板高度/梯队可能低估；晋级率需前一交易日缓存。");
            else r.notes.Add("降级：无涨跌停池缓存（data\\limit\\latest.json），连板/晋级/封板率缺失，证据覆盖 " + weightSum.ToString("F0", CultureInfo.InvariantCulture) + "%。");
            return r;
        }

        public static QpSentimentReport Evaluate(QuoteSnapshot s, LimitPoolData lpd, DateTime now, bool persist)
        {
            QpSentimentState prev = persist ? LoadState() : LoadState(); // 只读历史状态；persist=false 时不写回
            QpSentimentState next;
            QpSentimentReport r = Compute(s, lpd, now, prev, out next);
            if (persist)
            {
                try
                {
                    Directory.CreateDirectory(Dir);
                    SaveState(next);
                    File.WriteAllText(LatestPath, Api.Serialize(r), new UTF8Encoding(false));
                    File.WriteAllText(LatestTextPath, BuildReportText(r), new UTF8Encoding(false));
                }
                catch { }
            }
            return r;
        }

        static string P(double v, int digits)
        {
            return Finite(v) ? v.ToString("F" + digits, CultureInfo.InvariantCulture) : "—";
        }

        public static string BuildReportText(QpSentimentReport r)
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("枢机 · 市场情绪周期与主线识别（v4.3 · 只读）");
            if (r == null) return b.AppendLine("尚无情绪报告").ToString();
            b.AppendLine("生成时间：" + (string.IsNullOrEmpty(r.generatedAt) ? "—" : r.generatedAt) + "　数据日：" + (string.IsNullOrEmpty(r.date) ? "—" : r.date));
            b.AppendLine("原始阶段：" + (string.IsNullOrEmpty(r.rawPhase) ? "—" : r.rawPhase) + "　确认阶段：" + (string.IsNullOrEmpty(r.confirmedPhase) ? "—" : r.confirmedPhase) + (r.confirmed ? "（已确认）" : "（待确认/延续）") + "　待确认：" + (string.IsNullOrEmpty(r.pendingPhase) ? "—" : r.pendingPhase) + " " + r.pendingCount + "/2 日");
            b.AppendLine("情绪分：原始 " + P(r.rawScore, 1) + " / 100　EMA " + P(r.ema, 1) + "　证据覆盖 " + P(r.evidenceCoveragePct, 0) + "%");
            if (r.veto) b.AppendLine("弱档否决：" + (string.IsNullOrEmpty(r.vetoReason) ? "是" : r.vetoReason));
            else b.AppendLine("弱档否决：否");
            b.AppendLine();
            b.AppendLine("【一、市场宽度与量能】");
            b.AppendLine("· 涨跌家数比：" + (Finite(r.breadthPct) ? P(r.breadthPct, 1) + "% 上涨占比" : "—") + "　涨停 " + P(r.zt, 0) + " / 跌停 " + P(r.dt, 0) + "　涨停占比 " + (Finite(r.ztRatio) ? P(r.ztRatio * 100.0, 1) + "%" : "—"));
            b.AppendLine("· 成交额/5日均额：" + P(r.amountRatio, 2) + " 倍　沪深300≥MA20：" + (r.indexAboveMa20 ? "是" : "否") + "　主力资金：" + (r.hasMainFlow ? ((r.mainFlow >= 0 ? "净流入 " : "净流出 ") + P(r.mainFlow, 1)) : "—"));
            b.AppendLine("· 封板率：" + (Finite(r.sealRate) ? P(r.sealRate * 100.0, 0) + "%" : "—") + "　晋级率：" + (Finite(r.promotionRate) ? P(r.promotionRate * 100.0, 0) + "%" : "—（需前一日涨停数缓存）") + "　连板高度：" + (r.lianbanHeight > 0 ? r.lianbanHeight + " 板" : "—") + "　连板家数：" + r.lianbanCount);
            if (r.ladder != null && r.ladder.Count > 0) foreach (string x in r.ladder) b.AppendLine("· " + x);
            b.AppendLine();
            b.AppendLine("【二、主线识别（概念/行业，已过滤宽基标签）】");
            if (r.mainlines == null || r.mainlines.Count == 0)
            {
                b.AppendLine("· 无可用板块/涨停行业数据（降级）");
            }
            else
            {
                int shown = 0;
                foreach (QpMainlineRow m in r.mainlines)
                {
                    if (shown++ >= 8) break;
                    b.AppendLine("· #" + m.rank + " " + m.name + "｜" + m.label + "｜" + m.type + "｜评分 " + P(m.score, 1) + "｜板块 " + (Finite(m.boardPct) ? (m.boardPct >= 0 ? "+" : "") + P(m.boardPct, 2) + "%" : "—") + "｜涨停 " + m.limitUpCount + " 家｜最高 " + (m.lianbanMax > 0 ? m.lianbanMax + " 板" : "—") + "｜置信 " + m.confidence);
                    if (!string.IsNullOrEmpty(m.evidence)) b.AppendLine("   证据：" + m.evidence);
                }
            }
            if (r.filteredBroad != null && r.filteredBroad.Count > 0) b.AppendLine("· 已过滤宽基标签：" + string.Join("、", r.filteredBroad.ToArray()));
            b.AppendLine();
            b.AppendLine("【三、口径与限制】");
            if (r.notes != null) foreach (string n in r.notes) if (!string.IsNullOrEmpty(n)) b.AppendLine("· " + n);
            return b.ToString();
        }
    }

    static class QpMainlineService
    {
        static bool Finite(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }

        static readonly string[] BroadKeywords = new string[] { "沪深300", "中证500", "中证1000", "中证2000", "中证A500", "上证50", "上证指数", "深证成指", "创业板指", "科创50", "北证50", "深证100", "宽基", "大盘", "小盘", "全指", "A股", "MSCI", "标普", "纳斯达克", "恒生" };

        public static bool IsBroadTag(string name)
        {
            if (string.IsNullOrEmpty(name)) return true;
            for (int i = 0; i < BroadKeywords.Length; i++) if (name.IndexOf(BroadKeywords[i], StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        class Agg
        {
            public string name = "", type = "";
            public double pct = double.NaN;
            public int limitCount = 0, maxBoards = 0;
            public List<string> stocks = new List<string>();
            public bool hasPct = false, hasLimit = false;
        }

        public static List<QpMainlineRow> Build(QuoteSnapshot s, LimitPoolData lpd, out List<string> filteredBroad)
        {
            List<QpMainlineRow> rows = new List<QpMainlineRow>();
            filteredBroad = new List<string>();
            if (s == null) return rows;
            Dictionary<string, Agg> map = new Dictionary<string, Agg>(StringComparer.Ordinal);
            HashSet<string> filteredSet = new HashSet<string>(StringComparer.Ordinal);
            if (s.indTop != null) foreach (BoardRow b in s.indTop) AddBoard(map, filteredSet, b, "行业");
            if (s.conTop != null) foreach (BoardRow b in s.conTop) AddBoard(map, filteredSet, b, "概念");
            if (lpd != null && lpd.up != null)
            {
                foreach (LimitStock x in lpd.up)
                {
                    if (x == null || string.IsNullOrEmpty(x.industry)) continue;
                    string name = x.industry.Trim();
                    if (name.Length == 0) continue;
                    if (IsBroadTag(name)) { filteredSet.Add(name); continue; }
                    Agg a;
                    if (!map.TryGetValue(name, out a)) { a = new Agg(); a.name = name; a.type = "涨停驱动"; map[name] = a; }
                    a.hasLimit = true; a.limitCount++;
                    int b = x.boards > 0 ? x.boards : 1;
                    if (b > a.maxBoards) a.maxBoards = b;
                    string sn = (x.name ?? "") + (b >= 2 ? "(" + b + "板)" : "");
                    if (a.stocks.Count < 6) a.stocks.Add(sn);
                }
            }
            foreach (Agg a in map.Values)
            {
                QpMainlineRow r = new QpMainlineRow();
                r.name = a.name; r.type = a.type; r.boardPct = a.pct; r.limitUpCount = a.limitCount; r.lianbanMax = a.maxBoards;
                double pctPart = 0, limitPart = 0, ladderPart = 0;
                if (a.hasPct && Finite(a.pct)) pctPart = QpFactorV2Stats.Clamp((a.pct + 1.0) / 10.0, 0, 1) * 55.0;
                if (a.hasLimit) { limitPart = Math.Min(a.limitCount, 8) / 8.0 * 30.0; ladderPart = Math.Min(a.maxBoards, 5) / 5.0 * 15.0; }
                r.score = pctPart + limitPart + ladderPart;
                r.confidence = (a.hasPct && a.hasLimit) ? "高（板块+涨停/连板）" : (a.hasPct ? "中（仅板块涨幅，缺涨停/连板证据）" : "中（仅涨停行业，缺板块涨幅）");
                if (a.hasPct && a.hasLimit) r.evidence = "板块涨幅 " + (a.pct >= 0 ? "+" : "") + a.pct.ToString("F2", CultureInfo.InvariantCulture) + "%；涨停 " + a.limitCount + " 家；最高 " + a.maxBoards + " 板" + (a.stocks.Count > 0 ? "；" + string.Join("、", a.stocks.ToArray()) : "");
                else if (a.hasPct) r.evidence = "仅板块涨幅 " + (a.pct >= 0 ? "+" : "") + a.pct.ToString("F2", CultureInfo.InvariantCulture) + "%；无涨跌停池/行业映射";
                else r.evidence = "涨停 " + a.limitCount + " 家；最高 " + a.maxBoards + " 板" + (a.stocks.Count > 0 ? "；" + string.Join("、", a.stocks.ToArray()) : "");
                rows.Add(r);
            }
            rows.Sort(delegate(QpMainlineRow x, QpMainlineRow y)
            {
                int c = y.score.CompareTo(x.score);
                if (c != 0) return c;
                double px = Finite(x.boardPct) ? x.boardPct : -999, py = Finite(y.boardPct) ? y.boardPct : -999;
                c = py.CompareTo(px);
                if (c != 0) return c;
                return string.CompareOrdinal(x.name, y.name);
            });
            for (int i = 0; i < rows.Count; i++)
            {
                rows[i].rank = i + 1;
                if (i == 0 && rows[i].score >= 45) rows[i].label = "主线";
                else if (rows[i].score >= 35) rows[i].label = "次主线";
                else rows[i].label = "观察/异动";
            }
            foreach (string n in filteredSet) filteredBroad.Add(n);
            filteredBroad.Sort(StringComparer.Ordinal);
            return rows;
        }

        static void AddBoard(Dictionary<string, Agg> map, HashSet<string> filtered, BoardRow b, string type)
        {
            if (b == null || string.IsNullOrEmpty(b.name)) return;
            string name = b.name.Trim();
            if (name.Length == 0) return;
            if (IsBroadTag(name)) { filtered.Add(name); return; }
            if (!Finite(b.pct)) return;
            Agg a;
            if (!map.TryGetValue(name, out a)) { a = new Agg(); a.name = name; a.type = type; map[name] = a; }
            if (!a.hasPct || b.pct > a.pct) a.pct = b.pct;
            a.hasPct = true;
            if (a.type == "涨停驱动" || a.type == "") a.type = type;
        }
    }
}
