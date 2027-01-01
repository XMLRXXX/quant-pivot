using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace QuantPivot
{
    // v4.3 统一监控中心 2.0：只读告警（AND/OR、冷却去重、严重级别、触发详情），与操作单/模拟盘/账本严格分离
    class QpMonitorCondition
    {
        public string field = "", op = ">=";
        public double value = 0;
    }

    class QpMonitorRule
    {
        public string id = "", name = "", kind = "holding", logic = "AND", severity = "提示", message = "";
        public int cooldownMin = 60;
        public bool enabled = true;
        public List<QpMonitorCondition> conditions = new List<QpMonitorCondition>();
    }

    class QpMonitorRuleSet
    {
        public string schemaVersion = "qp.monitor.rules.v2";
        public string updatedAt = "";
        public List<QpMonitorRule> rules = new List<QpMonitorRule>();
    }

    class QpMonitorItem
    {
        public string kind = "", code = "", name = "", detail = "";
        public Dictionary<string, double> metrics = new Dictionary<string, double>();
        public List<string> missing = new List<string>();
    }

    class QpMonitorAlert
    {
        public string key = "", ruleId = "", ruleName = "", severity = "提示", kind = "", code = "", name = "", message = "", logic = "", conditionText = "", detail = "", triggeredAt = "";
    }

    class QpMonitorSuppressed
    {
        public string key = "", ruleId = "", ruleName = "", severity = "", kind = "", code = "", name = "", reason = "", lastTriggeredAt = "", cooldownUntil = "";
    }

    class QpMonitorState
    {
        public string schemaVersion = "qp.monitor.state.v1";
        public Dictionary<string, string> lastTriggered = new Dictionary<string, string>();
    }

    class QpMonitorEvalResult
    {
        public List<QpMonitorAlert> alerts = new List<QpMonitorAlert>();
        public List<QpMonitorSuppressed> suppressed = new List<QpMonitorSuppressed>();
        public int evaluatedItems = 0, rulesEvaluated = 0, itemsWithMissing = 0;
    }

    class QpMonitorReport
    {
        public string schemaVersion = "qp.monitor.report.v2";
        public string generatedAt = "";
        public string sourceSummary = "";
        public List<QpMonitorAlert> alerts = new List<QpMonitorAlert>();
        public List<QpMonitorSuppressed> suppressed = new List<QpMonitorSuppressed>();
        public List<QpMonitorRule> rules = new List<QpMonitorRule>();
        public List<string> notes = new List<string>();
        public List<string> missingNotes = new List<string>();
        public int evaluatedItems = 0, rulesEvaluated = 0;
    }

    static class QpMonitorService
    {
        public static string Dir { get { return Path.Combine(Store.DataRoot, "monitor"); } }
        public static string RulesPath { get { return Path.Combine(Dir, "rules.json"); } }
        public static string StatePath { get { return Path.Combine(Dir, "state.json"); } }
        public static string LatestPath { get { return Path.Combine(Dir, "latest.json"); } }
        public static string LatestTextPath { get { return Path.Combine(Dir, "latest.txt"); } }

        static bool Finite(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }

        static QpMonitorCondition Cond(string field, string op, double value)
        {
            QpMonitorCondition c = new QpMonitorCondition(); c.field = field; c.op = op; c.value = value; return c;
        }

        static QpMonitorRule Rule(string id, string name, string kind, string logic, string severity, int cooldownMin, string message, params QpMonitorCondition[] conds)
        {
            QpMonitorRule r = new QpMonitorRule();
            r.id = id; r.name = name; r.kind = kind; r.logic = logic; r.severity = severity; r.cooldownMin = cooldownMin; r.message = message; r.enabled = true;
            if (conds != null) foreach (QpMonitorCondition c in conds) if (c != null) r.conditions.Add(c);
            return r;
        }

        public static QpMonitorRuleSet DefaultRules()
        {
            QpMonitorRuleSet set = new QpMonitorRuleSet();
            set.updatedAt = "2027-01-02";
            set.rules.Add(Rule("holding_technical_weak", "持仓技术转弱", "holding", "AND", "警告", 240, "跌破 MA20 且 MACD 转弱，同时距 20 日高点回撤超过 8%",
                Cond("belowMa20", "==", 1), Cond("macdBear", "==", 1), Cond("drawdown20Pct", "<=", -8)));
            set.rules.Add(Rule("holding_daily_move", "持仓/ETF 单日异动", "holding", "OR", "提示", 120, "单日估算涨跌达到阈值（≤-2.5% 或 ≥+3.0%）",
                Cond("pct1d", "<=", -2.5), Cond("pct1d", ">=", 3.0)));
            set.rules.Add(Rule("strategy_retired", "策略守护退役", "strategy", "OR", "严重", 720, "策略守护给出退役标记（只提示，不停用、不调权）",
                Cond("stateRetired", "==", 1)));
            set.rules.Add(Rule("factor_retired", "因子生命周期退役", "factor", "OR", "警告", 720, "因子状态机给出退役标记（只观察，不删除、不调权）",
                Cond("stateRetired", "==", 1)));
            set.rules.Add(Rule("sentiment_weak", "情绪弱档否决", "sentiment", "OR", "警告", 240, "市场情绪处于冰点/退潮（弱档否决，不生成进攻提示）",
                Cond("phaseWeak", "==", 1)));
            set.rules.Add(Rule("data_quality_warn", "数据质量告警", "market", "OR", "严重", 60, "行情/数据质量报告非 PASS 或缺失",
                Cond("qualityFail", "==", 1)));
            return set;
        }

        public static QpMonitorRuleSet LoadRules()
        {
            try
            {
                if (!File.Exists(RulesPath)) return DefaultRules();
                QpMonitorRuleSet set = Api.Deserialize<QpMonitorRuleSet>(File.ReadAllText(RulesPath, Encoding.UTF8));
                if (set == null || set.rules == null || set.rules.Count == 0) return DefaultRules();
                return set;
            }
            catch { return DefaultRules(); }
        }

        public static void SaveRules(QpMonitorRuleSet set)
        {
            if (set == null) return;
            Directory.CreateDirectory(Dir);
            File.WriteAllText(RulesPath, Api.Serialize(set), new UTF8Encoding(false));
        }

        public static QpMonitorState LoadState()
        {
            try
            {
                if (!File.Exists(StatePath)) return new QpMonitorState();
                QpMonitorState s = Api.Deserialize<QpMonitorState>(File.ReadAllText(StatePath, Encoding.UTF8));
                if (s == null) s = new QpMonitorState();
                if (s.lastTriggered == null) s.lastTriggered = new Dictionary<string, string>();
                return s;
            }
            catch { return new QpMonitorState(); }
        }

        static bool EvalCond(QpMonitorItem item, QpMonitorCondition c, out string text)
        {
            text = "";
            double actual;
            if (c == null || string.IsNullOrEmpty(c.field) || item == null || item.metrics == null || !item.metrics.TryGetValue(c.field, out actual) || !Finite(actual))
            {
                text = (c == null ? "?" : c.field) + " " + (c == null ? "" : c.op) + " " + (c == null ? "" : c.value.ToString("0.##", CultureInfo.InvariantCulture)) + " [缺失]";
                return false;
            }
            bool ok = false;
            if (c.op == ">=") ok = actual >= c.value;
            else if (c.op == "<=") ok = actual <= c.value;
            else if (c.op == ">") ok = actual > c.value;
            else if (c.op == "<") ok = actual < c.value;
            else if (c.op == "==") ok = Math.Abs(actual - c.value) <= 1e-9;
            else if (c.op == "!=") ok = Math.Abs(actual - c.value) > 1e-9;
            text = c.field + " " + c.op + " " + c.value.ToString("0.##", CultureInfo.InvariantCulture) + (ok ? " ✓" : " ✗") + "（实际 " + actual.ToString("0.##", CultureInfo.InvariantCulture) + "）";
            return ok;
        }

        public static void EvaluateRules(List<QpMonitorItem> items, QpMonitorRuleSet rules, QpMonitorState state, DateTime now, out QpMonitorEvalResult result)
        {
            result = new QpMonitorEvalResult();
            if (state == null) state = new QpMonitorState();
            if (state.lastTriggered == null) state.lastTriggered = new Dictionary<string, string>();
            if (rules == null || rules.rules == null || items == null) return;
            result.evaluatedItems = items.Count;
            foreach (QpMonitorItem it in items) if (it != null && it.missing != null && it.missing.Count > 0) result.itemsWithMissing++;
            Dictionary<string, QpMonitorAlert> dedup = new Dictionary<string, QpMonitorAlert>();
            Dictionary<string, int> sevRank = new Dictionary<string, int>(); sevRank["严重"] = 3; sevRank["警告"] = 2; sevRank["提示"] = 1;
            foreach (QpMonitorRule rule in rules.rules)
            {
                if (rule == null || !rule.enabled || rule.conditions == null || rule.conditions.Count == 0) continue;
                result.rulesEvaluated++;
                foreach (QpMonitorItem it in items)
                {
                    if (it == null || it.kind != rule.kind) continue;
                    bool isAnd = rule.logic != "OR";
                    bool matched = isAnd;
                    StringBuilder ct = new StringBuilder();
                    bool anyMissing = false;
                    for (int i = 0; i < rule.conditions.Count; i++)
                    {
                        string txt;
                        bool ok = EvalCond(it, rule.conditions[i], out txt);
                        if (txt.IndexOf("[缺失]") >= 0) anyMissing = true;
                        if (i > 0) ct.Append(" " + (isAnd ? "且" : "或") + " ");
                        ct.Append(txt);
                        if (isAnd) { if (!ok) matched = false; }
                        else { if (ok) matched = true; }
                    }
                    if (anyMissing) matched = false; // fail-closed：条件字段缺失不触发
                    if (!matched) continue;
                    string key = rule.id + "|" + it.kind + "|" + it.code;
                    string lastStr;
                    DateTime lastAt = DateTime.MinValue;
                    if (state.lastTriggered.TryGetValue(key, out lastStr) && DateTime.TryParseExact(lastStr, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out lastAt))
                    {
                        double elapsedMin = (now - lastAt).TotalMinutes;
                        if (elapsedMin >= 0 && elapsedMin < rule.cooldownMin)
                        {
                            QpMonitorSuppressed sp = new QpMonitorSuppressed();
                            sp.key = key; sp.ruleId = rule.id; sp.ruleName = rule.name; sp.severity = rule.severity; sp.kind = it.kind; sp.code = it.code; sp.name = it.name;
                            sp.lastTriggeredAt = lastStr; sp.cooldownUntil = lastAt.AddMinutes(rule.cooldownMin).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                            sp.reason = "冷却中（" + rule.cooldownMin + " 分钟内不重复告警）";
                            result.suppressed.Add(sp);
                            continue;
                        }
                    }
                    QpMonitorAlert a = new QpMonitorAlert();
                    a.key = key; a.ruleId = rule.id; a.ruleName = rule.name; a.severity = rule.severity; a.kind = it.kind; a.code = it.code; a.name = it.name;
                    a.message = rule.message; a.logic = isAnd ? "AND" : "OR"; a.conditionText = ct.ToString(); a.detail = it.detail;
                    a.triggeredAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                    QpMonitorAlert existing;
                    if (dedup.TryGetValue(key, out existing))
                    {
                        if (sevRank.ContainsKey(a.severity) && sevRank.ContainsKey(existing.severity) && sevRank[a.severity] > sevRank[existing.severity]) dedup[key] = a;
                    }
                    else dedup[key] = a;
                    state.lastTriggered[key] = a.triggeredAt;
                }
            }
            foreach (QpMonitorAlert a in dedup.Values) result.alerts.Add(a);
            result.alerts.Sort(delegate(QpMonitorAlert x, QpMonitorAlert y)
            {
                int rx = sevRank.ContainsKey(x.severity) ? sevRank[x.severity] : 0, ry = sevRank.ContainsKey(y.severity) ? sevRank[y.severity] : 0;
                int c = ry.CompareTo(rx); if (c != 0) return c;
                c = string.CompareOrdinal(x.ruleId ?? "", y.ruleId ?? ""); if (c != 0) return c;
                return string.CompareOrdinal(x.code ?? "", y.code ?? "");
            });
        }

        class TechInfo
        {
            public bool ok = false; public string date = "";
            public double pct1d = double.NaN, drawdown20Pct = double.NaN, close = double.NaN, ma20 = double.NaN;
            public bool belowMa20 = false, macdBear = false;
        }

        static TechInfo CalcTech(List<Bar> bars)
        {
            TechInfo t = new TechInfo();
            if (bars == null || bars.Count < 26) return t;
            List<Bar> list = new List<Bar>();
            foreach (Bar b in bars) if (b != null && b.close > 0 && !double.IsNaN(b.close) && !string.IsNullOrEmpty(b.date)) list.Add(b);
            if (list.Count < 26) return t;
            list.Sort(delegate(Bar a, Bar b) { return string.CompareOrdinal(a.date, b.date); });
            int n = list.Count;
            double close = list[n - 1].close, prev = list[n - 2].close;
            t.date = list[n - 1].date; t.close = close;
            if (prev > 0) t.pct1d = (close / prev - 1.0) * 100.0;
            double ma20 = 0; for (int i = n - 20; i < n; i++) ma20 += list[i].close; ma20 /= 20.0; t.ma20 = ma20;
            t.belowMa20 = close < ma20;
            double high = 0;
            for (int i = n - 20; i < n; i++)
            {
                double h = list[i].high > 0 && !double.IsNaN(list[i].high) ? list[i].high : list[i].close;
                if (h > high) high = h;
            }
            if (high > 0) t.drawdown20Pct = (close / high - 1.0) * 100.0;
            double ema12 = list[0].close, ema26 = list[0].close, dea = 0;
            for (int i = 0; i < n; i++)
            {
                double c = list[i].close;
                ema12 = c * 2.0 / 13.0 + ema12 * 11.0 / 13.0;
                ema26 = c * 2.0 / 27.0 + ema26 * 25.0 / 27.0;
                double dif = ema12 - ema26;
                dea = dif * 2.0 / 10.0 + dea * 8.0 / 10.0;
            }
            double finalDif = ema12 - ema26;
            t.macdBear = finalDif < dea;
            t.ok = true;
            return t;
        }

        static double SnapFundPct(QuoteSnapshot s, string code)
        {
            if (s == null || s.funds == null) return double.NaN;
            foreach (FundRow f in s.funds)
            {
                if (f == null || f.code != code) continue;
                if (Finite(f.pct)) return f.pct;
                if (Finite(f.navPct)) return f.navPct;
            }
            return double.NaN;
        }

        static List<Bar> LoadBenchBars(out string src)
        {
            src = "KlineService.LoadCached(sh,000300,day)";
            try
            {
                KlineSeries ks = KlineService.LoadCached("sh", "000300", "day");
                if (ks != null && ks.ok && ks.bars != null && ks.bars.Count >= 240) return ks.bars;
            }
            catch { }
            src = "QpFactorResearchService.LoadDayBars(sh,000300)";
            try
            {
                KlineSeries ks = QpFactorResearchService.LoadDayBars("sh", "000300");
                if (ks != null && ks.ok) return ks.bars;
            }
            catch { }
            return new List<Bar>();
        }

        public static List<QpMonitorItem> BuildItems(QuoteSnapshot s, PortfolioState st, PortfolioData pf, DateTime now, QpSentimentReport sent, List<string> notes)
        {
            List<QpMonitorItem> items = new List<QpMonitorItem>();
            if (notes == null) notes = new List<string>();
            QpMonitorItem mk = new QpMonitorItem();
            mk.kind = "market"; mk.code = "MKT"; mk.name = "行情数据质量";
            bool qFail = s == null || s.quality == null || s.quality.level != "PASS";
            mk.metrics["qualityFail"] = qFail ? 1 : 0;
            mk.detail = s == null ? "无行情快照" : (s.quality == null ? "无质量报告" : ("质量 " + s.quality.level + " " + s.quality.score + " 分 · 完整度 " + s.dataComplete + "/5"));
            if (s == null || s.quality == null) mk.missing.Add("quality");
            items.Add(mk);

            if (st != null && st.ActiveHoldings != null)
            {
                foreach (HoldingConfig h in st.ActiveHoldings)
                {
                    if (h == null || string.IsNullOrEmpty(h.code) || h.amount <= 0) continue;
                    QpMonitorItem it = new QpMonitorItem();
                    it.kind = "holding"; it.code = h.code; it.name = h.name ?? "";
                    PortfolioFund f = null;
                    if (pf != null && pf.funds != null) foreach (PortfolioFund x in pf.funds) if (x != null && x.code == h.code) { f = x; break; }
                    if (f == null && st.AllFunds != null) foreach (PortfolioFund x in st.AllFunds) if (x != null && x.code == h.code) { f = x; break; }
                    string m = "", c = "", label = "";
                    TechInfo tech = null;
                    if (f != null && KlineService.ResolveFundProxy(f, out m, out c, out label))
                    {
                        try
                        {
                            KlineSeries ks = KlineService.LoadCached(m, c, "day");
                            if (ks != null && ks.ok) tech = CalcTech(ks.bars);
                        }
                        catch { }
                    }
                    double snapPct = SnapFundPct(s, h.code);
                    double pct = Finite(snapPct) ? snapPct : (tech != null ? tech.pct1d : double.NaN);
                    if (Finite(pct)) it.metrics["pct1d"] = pct; else it.missing.Add("pct1d");
                    if (tech != null && tech.ok)
                    {
                        it.metrics["drawdown20Pct"] = tech.drawdown20Pct;
                        it.metrics["belowMa20"] = tech.belowMa20 ? 1 : 0;
                        it.metrics["macdBear"] = tech.macdBear ? 1 : 0;
                        it.detail = "代理 " + (label.Length > 0 ? label : (m + c)) + "（日K " + tech.date + "）· 收盘 " + tech.close.ToString("0.###", CultureInfo.InvariantCulture) + " · MA20 " + tech.ma20.ToString("0.###", CultureInfo.InvariantCulture) + " · 20日回撤 " + (Finite(tech.drawdown20Pct) ? tech.drawdown20Pct.ToString("0.00", CultureInfo.InvariantCulture) + "%" : "—") + " · MACD " + (tech.macdBear ? "弱" : "强") + (Finite(snapPct) ? " · 快照估算 " + snapPct.ToString("0.00", CultureInfo.InvariantCulture) + "%" : "") + " · 金额 ¥" + h.amount.ToString("N2", CultureInfo.InvariantCulture);
                    }
                    else
                    {
                        it.missing.Add("K线技术指标");
                        it.detail = (string.IsNullOrEmpty(label) ? "无代理/无缓存" : "代理 " + label + " 日K缓存不足") + (Finite(snapPct) ? " · 快照估算 " + snapPct.ToString("0.00", CultureInfo.InvariantCulture) + "%" : "") + " · 金额 ¥" + h.amount.ToString("N2", CultureInfo.InvariantCulture);
                    }
                    items.Add(it);
                }
            }

            string src;
            List<Bar> bars = LoadBenchBars(out src);
            QpStrategyGuardReport sg = QpStrategyGuardService.EvaluateAll(bars, now, src);
            if (sg != null && sg.items != null)
            {
                foreach (QpStrategyGuardRow row in sg.items)
                {
                    if (row == null) continue;
                    QpMonitorItem it = new QpMonitorItem();
                    it.kind = "strategy"; it.code = row.strategy; it.name = row.strategy;
                    it.metrics["stateRetired"] = row.state == "退役" ? 1 : 0;
                    it.metrics["stateWatch"] = row.state == "观察" ? 1 : 0;
                    if (Finite(row.robustScore)) it.metrics["robustScore"] = row.robustScore;
                    it.detail = "[" + row.state + "] " + row.reason + " · " + row.paramsText;
                    items.Add(it);
                }
            }
            if (sg == null || sg.items == null || sg.items.Count == 0) notes.Add("策略守护无结果（基准日K不足 240 根时为观察）");

            QpFactorLifecycleDoc lc = QpFactorV2Service.LoadLifecycle();
            if (lc != null && lc.items != null)
            {
                foreach (QpFactorLifecycleItem f in lc.items)
                {
                    if (f == null) continue;
                    QpMonitorItem it = new QpMonitorItem();
                    it.kind = "factor"; it.code = f.id; it.name = f.name;
                    it.metrics["stateRetired"] = f.state == "retired" ? 1 : 0;
                    it.metrics["stateWatch"] = f.state == "watch" ? 1 : 0;
                    if (Finite(f.fdrQ)) it.metrics["fdrQ"] = f.fdrQ;
                    it.detail = "[" + f.state + "] " + f.reason + (Finite(f.fdrQ) ? " · FDR q=" + f.fdrQ.ToString("0.###", CultureInfo.InvariantCulture) : "");
                    items.Add(it);
                }
            }
            else notes.Add("因子生命周期尚未生成（打开因子中心“更新体检”后写入 data\\factors\\lifecycle.json）");

            if (sent != null)
            {
                QpMonitorItem it = new QpMonitorItem();
                it.kind = "sentiment"; it.code = "MKT"; it.name = "市场情绪周期";
                it.metrics["phaseWeak"] = sent.veto ? 1 : 0;
                if (Finite(sent.ema)) it.metrics["ema"] = sent.ema;
                it.detail = "原始 " + sent.rawPhase + " / 确认 " + sent.confirmedPhase + " / EMA " + (Finite(sent.ema) ? sent.ema.ToString("0.0", CultureInfo.InvariantCulture) : "—") + " / 覆盖 " + sent.evidenceCoveragePct.ToString("0", CultureInfo.InvariantCulture) + "%" + (sent.veto ? " · " + sent.vetoReason : "");
                items.Add(it);
            }
            return items;
        }

        public static QpMonitorReport Evaluate(AppConfig cfg, QuoteSnapshot s, PortfolioState st, PortfolioData pf, DateTime now, bool persist)
        {
            QpMonitorReport rep = new QpMonitorReport();
            rep.generatedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            QpMonitorRuleSet rules = LoadRules();
            if (persist && !File.Exists(RulesPath)) { try { SaveRules(rules); } catch { } }
            LimitPoolData lpd = LimitPoolService.LoadLatestCached();
            QpSentimentReport sent = QpSentimentService.Evaluate(s, lpd, now, persist);
            List<string> notes = new List<string>();
            List<QpMonitorItem> items = BuildItems(s, st, pf, now, sent, notes);
            QpMonitorState state = LoadState();
            QpMonitorEvalResult er;
            EvaluateRules(items, rules, state, now, out er);
            rep.alerts = er.alerts; rep.suppressed = er.suppressed; rep.evaluatedItems = er.evaluatedItems; rep.rulesEvaluated = er.rulesEvaluated; rep.rules = rules.rules;
            int holdCount = 0, stratCount = 0, facCount = 0;
            foreach (QpMonitorItem it in items) { if (it.kind == "holding") holdCount++; else if (it.kind == "strategy") stratCount++; else if (it.kind == "factor") facCount++; }
            rep.sourceSummary = "评估对象 " + items.Count + " 个（持仓 " + holdCount + " · 策略 " + stratCount + " · 因子 " + facCount + " · 市场/情绪 2）· 规则 " + er.rulesEvaluated + " 条 · 告警 " + rep.alerts.Count + " · 冷却抑制 " + rep.suppressed.Count + " · 因子快照 " + QpFactorV2Service.SnapshotVersionSummary() + " · 涨跌停池缓存 " + (lpd == null ? "无（降级）" : (lpd.date ?? "有")) + " · 因子生命周期 " + (QpFactorV2Service.LoadLifecycle() == null ? "未生成" : "已加载");
            rep.notes.AddRange(notes);
            rep.notes.Add("只读告警：不生成操作单、不写模拟盘、不写真实账本、不修改风控/评分权重、不自动交易。");
            rep.notes.Add("冷却去重键=规则ID|对象类型|代码；同键在冷却分钟内只记录一次抑制；字段缺失的条件 fail-closed 不触发。");
            rep.notes.Add("规则可在 data\\monitor\\rules.json 查看/调整（支持 AND/OR、比较符 >= <= > < == !=、严重级别 严重/警告/提示、cooldownMin 冷却分钟）。");
            if (persist)
            {
                try
                {
                    Directory.CreateDirectory(Dir);
                    File.WriteAllText(StatePath, Api.Serialize(state), new UTF8Encoding(false));
                    File.WriteAllText(LatestPath, Api.Serialize(rep), new UTF8Encoding(false));
                    File.WriteAllText(LatestTextPath, BuildReportText(rep), new UTF8Encoding(false));
                }
                catch { }
            }
            return rep;
        }

        public static string BuildReportText(QpMonitorReport r)
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("枢机 · 统一监控中心 2.0（v4.3 · 只读告警）");
            if (r == null) return b.AppendLine("尚无监控报告").ToString();
            b.AppendLine("生成时间：" + (string.IsNullOrEmpty(r.generatedAt) ? "—" : r.generatedAt));
            b.AppendLine("来源：" + (string.IsNullOrEmpty(r.sourceSummary) ? "—" : r.sourceSummary));
            b.AppendLine();
            b.AppendLine("【一、当前告警（按严重级别）】");
            if (r.alerts == null || r.alerts.Count == 0) b.AppendLine("· 无触发告警。");
            else
            {
                foreach (QpMonitorAlert a in r.alerts)
                {
                    b.AppendLine("● [" + a.severity + "] " + a.ruleName + "（" + a.ruleId + "）→ " + a.kind + " " + a.code + " " + a.name);
                    b.AppendLine("  说明：" + a.message);
                    b.AppendLine("  触发详情：" + a.logic + " ｜ " + a.conditionText);
                    if (!string.IsNullOrEmpty(a.detail)) b.AppendLine("  对象：" + a.detail);
                    b.AppendLine("  时间：" + a.triggeredAt + " · 只读提示（不生成操作单/不写模拟盘）");
                }
            }
            b.AppendLine();
            b.AppendLine("【二、冷却去重抑制】");
            if (r.suppressed == null || r.suppressed.Count == 0) b.AppendLine("· 无。");
            else foreach (QpMonitorSuppressed sp in r.suppressed) b.AppendLine("· [" + sp.severity + "] " + sp.ruleName + " → " + sp.kind + " " + sp.code + " " + sp.name + "：" + sp.reason + "（上次 " + sp.lastTriggeredAt + "，至 " + sp.cooldownUntil + "）");
            b.AppendLine();
            b.AppendLine("【三、规则清单】");
            if (r.rules != null) foreach (QpMonitorRule rule in r.rules)
            {
                if (rule == null) continue;
                StringBuilder cs = new StringBuilder();
                if (rule.conditions != null) foreach (QpMonitorCondition c in rule.conditions)
                {
                    if (cs.Length > 0) cs.Append(rule.logic == "OR" ? " 或 " : " 且 ");
                    cs.Append(c.field).Append(' ').Append(c.op).Append(' ').Append(c.value.ToString("0.##", CultureInfo.InvariantCulture));
                }
                b.AppendLine("· " + rule.id + "｜" + rule.name + "｜对象 " + rule.kind + "｜" + rule.logic + "：[" + cs + "]｜" + rule.severity + "｜冷却 " + rule.cooldownMin + " 分钟" + (rule.enabled ? "" : "（停用）"));
            }
            b.AppendLine();
            b.AppendLine("【四、口径与边界】");
            if (r.notes != null) foreach (string n in r.notes) if (!string.IsNullOrEmpty(n)) b.AppendLine("· " + n);
            return b.ToString();
        }
    }

    static class QpV43CenterService
    {
        public static string BuildMonitorCenter(AppConfig cfg, QuoteSnapshot s, PortfolioState st, PortfolioData pf, DateTime now, bool persist)
        {
            StringBuilder b = new StringBuilder();
            LimitPoolData lpd = LimitPoolService.LoadLatestCached();
            QpSentimentReport sent = QpSentimentService.Evaluate(s, lpd, now, persist);
            b.AppendLine(QpSentimentService.BuildReportText(sent));
            b.AppendLine("============================================================");
            QpMonitorReport rep = QpMonitorService.Evaluate(cfg, s, st, pf, now, persist);
            b.AppendLine(QpMonitorService.BuildReportText(rep));
            return b.ToString();
        }

        public static void MonitorReportFile(string path)
        {
            AppConfig cfg = ConfigStore.Load();
            PortfolioData pd = PortfolioStore.LoadOrMigrate(cfg);
            PortfolioState st = PortfolioStore.BuildState(pd);
            PortfolioStore.SyncConfig(pd, cfg, st);
            QuoteSnapshot s = HistoryStore.LoadLatest();
            string txt = BuildMonitorCenter(cfg, s, st, pd, DateTime.Now, true);
            File.WriteAllText(path, txt, new UTF8Encoding(false));
        }
    }
}
