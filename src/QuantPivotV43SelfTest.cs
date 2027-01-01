using System;
using System.Collections.Generic;
using System.Globalization;

namespace QuantPivot
{
    // v4.3 第二批自检：因子台账 2.0 / 情绪周期与主线 / 统一监控中心（离线、临时副本内运行）
    static class QpV43SelfTest
    {
        public static void Run(Action<string, bool, string> check)
        {
            // 1) 统计检验：Newey-West 与 BH-FDR
            List<double> ics = new List<double>();
            for (int i = 0; i < 60; i++) ics.Add(0.05 + (i % 2 == 0 ? 0.03 : -0.03));
            int lag;
            double se = QpFactorV2Stats.NeweyWestSE(ics, out lag);
            check("v43 stats newey-west", !double.IsNaN(se) && se > 0 && lag >= 1, "se=" + se.ToString("F5", CultureInfo.InvariantCulture) + " lag=" + lag);
            double pZero = QpFactorV2Stats.TwoSidedP(0.0);
            double p196 = QpFactorV2Stats.TwoSidedP(1.96);
            check("v43 stats p-value", Math.Abs(pZero - 1.0) < 1e-6 && p196 > 0.04 && p196 < 0.06, "p(0)=" + pZero.ToString("F4", CultureInfo.InvariantCulture) + " p(1.96)=" + p196.ToString("F4", CultureInfo.InvariantCulture));
            double[] q = QpFactorV2Stats.BhFdr(new List<double>(new double[] { 0.001, 0.02, 0.04, 0.20 }));
            bool qOk = q.Length == 4 && q[0] <= q[1] && q[1] <= q[2] && q[2] <= q[3] && q[3] <= 1.0 && Math.Abs(q[0] - 0.004) < 1e-9 && Math.Abs(q[3] - 0.20) < 1e-9;
            check("v43 stats bh-fdr", qOk, "q=" + q[0].ToString("F4", CultureInfo.InvariantCulture) + "," + q[1].ToString("F4", CultureInfo.InvariantCulture) + "," + q[2].ToString("F4", CultureInfo.InvariantCulture) + "," + q[3].ToString("F4", CultureInfo.InvariantCulture));

            // 2) 状态机注册表：4 项 PIT 草稿
            List<QpFactorDef> defs = QpFactorRegistry.All();
            int draft = 0, watch = 0, active = 0, retired = 0;
            bool hasFin = false;
            foreach (QpFactorDef d in defs)
            {
                if (d.state == "draft") draft++;
                else if (d.state == "watch") watch++;
                else if (d.state == "active") active++;
                else if (d.state == "retired") retired++;
                if (d.id == "fin_roe_ttm" && d.state == "draft") hasFin = true;
            }
            check("v43 factor registry states", defs.Count == 55 && draft == 4 && hasFin && active > 0 && watch > 0 && retired >= 1, "count=" + defs.Count + " active=" + active + " watch=" + watch + " retired=" + retired + " draft=" + draft + " :: " + QpFactorRegistry.StatusSummary());

            // 3) 快照版本化：同内容同指纹，改价变指纹
            QpFactorDailySnapshot s1 = new QpFactorDailySnapshot();
            s1.date = "2026-12-31"; s1.source = "selftest";
            QpFactorDailyRow r1 = new QpFactorDailyRow(); r1.date = "2026-12-31"; r1.code = "sh510300"; r1.close = 4.123; r1.factors["ret_5"] = 1.23; s1.rows.Add(r1);
            QpFactorDailySnapshot s2 = new QpFactorDailySnapshot();
            s2.date = "2026-12-31"; s2.source = "selftest";
            QpFactorDailyRow r2 = new QpFactorDailyRow(); r2.date = "2026-12-31"; r2.code = "sh510300"; r2.close = 4.123; r2.factors["ret_5"] = 1.23; s2.rows.Add(r2);
            QpFactorV2Service.StampSnapshot(s1); QpFactorV2Service.StampSnapshot(s2);
            string id1 = s1.snapshotId, sha1 = s1.payloadSha256;
            r2.close = 4.456; QpFactorV2Service.StampSnapshot(s2);
            check("v43 factor snapshot version", s1.snapshotId.StartsWith("2026-12-31-") && s1.snapshotId == id1 && s1.payloadSha256 == sha1 && s2.payloadSha256 != sha1 && s2.snapshotId != id1 && s1.factorCount == 1, "id1=" + id1 + " changed=" + s2.snapshotId);

            // 4) 生命周期状态迁移（active / retired / watch / draft 四态）
            QpFactorEvalReport ev = new QpFactorEvalReport();
            ev.endDate = "2026-12-31"; ev.source = "selftest";
            string[] ids = new string[] { "ret_5", "ret_20", "ret_60" };
            for (int i = 0; i < ids.Length; i++)
            {
                QpFactorEvalRow row = new QpFactorEvalRow(); row.id = ids[i]; row.name = ids[i];
                QpFactorHorizonStat st = new QpFactorHorizonStat(); st.horizon = 20; st.days = 60;
                if (i == 0) { st.rankIC = 0.05; st.oosIC = 0.03; st.neweyWestT = 2.6; st.pValue = 0.009; st.fdrQ = 0.03; st.significant = true; }
                else if (i == 1) { st.rankIC = 0.04; st.oosIC = -0.05; st.neweyWestT = 2.4; st.pValue = 0.016; st.fdrQ = 0.04; st.significant = true; }
                else { st.rankIC = 0.01; st.oosIC = 0.005; st.neweyWestT = 0.6; st.pValue = 0.55; st.fdrQ = 0.8; st.significant = false; }
                row.stats.Add(st); ev.factors.Add(row);
            }
            QpFactorLifecycleDoc lc = QpFactorV2Service.BuildLifecycle(ev, "selftest-snap");
            Dictionary<string, string> states = new Dictionary<string, string>();
            foreach (QpFactorLifecycleItem it in lc.items) states[it.id] = it.state;
            check("v43 factor lifecycle", states["ret_5"] == "active" && states["ret_20"] == "retired" && states["ret_60"] == "watch" && states["fin_roe_ttm"] == "draft" && states["obv_5"] == "retired", "ret_5=" + states["ret_5"] + " ret_20=" + states["ret_20"] + " ret_60=" + states["ret_60"] + " fin_roe_ttm=" + states["fin_roe_ttm"]);

            // 5) 严格 PIT 财务过滤：未来公告、缺失公告日一律剔除
            List<QpFinancialObservation> obs = new List<QpFinancialObservation>();
            QpFinancialObservation o1 = new QpFinancialObservation(); o1.factorId = "fin_roe_ttm"; o1.code = "000001"; o1.annDate = "2026-04-20"; o1.value = 12.5; obs.Add(o1);
            QpFinancialObservation o2 = new QpFinancialObservation(); o2.factorId = "fin_roe_ttm"; o2.code = "000002"; o2.annDate = "2027-01-20"; o2.value = 15.0; obs.Add(o2);
            QpFinancialObservation o3 = new QpFinancialObservation(); o3.factorId = "fin_roe_ttm"; o3.code = "000003"; o3.annDate = ""; o3.value = 9.0; obs.Add(o3);
            QpFinancialPitResult pit = QpFinancialPitService.FilterAsOf(obs, "2026-12-31");
            QpFinancialPitResult pitEmpty = QpFinancialPitService.FilterAsOf(obs, "");
            check("v43 pit financial filter", pit.accepted.Count == 1 && pit.rejectedFuture == 1 && pit.rejectedMissingDate == 1 && pitEmpty.accepted.Count == 0, "accepted=" + pit.accepted.Count + " future=" + pit.rejectedFuture + " missing=" + pit.rejectedMissingDate);

            // 6) 因子归因：分位暴露与价差代理
            QpFactorDailySnapshot snap = new QpFactorDailySnapshot(); snap.date = "2026-12-31";
            for (int i = 0; i < 6; i++)
            {
                QpFactorDailyRow rr = new QpFactorDailyRow(); rr.date = "2026-12-31"; rr.code = "sh51030" + i; rr.close = 1 + i; rr.factors["ret_5"] = i + 1; snap.rows.Add(rr);
            }
            QpFactorEvalReport ev2 = new QpFactorEvalReport(); QpFactorEvalRow er = new QpFactorEvalRow(); er.id = "ret_5"; er.name = "5日收益";
            QpFactorHorizonStat es = new QpFactorHorizonStat(); es.horizon = 20; es.spread = 2.0; er.stats.Add(es); ev2.factors.Add(er);
            List<KeyValuePair<string, double>> w = new List<KeyValuePair<string, double>>();
            w.Add(new KeyValuePair<string, double>("sh510305", 100));
            List<QpFactorAttributionRow> attrs = QpFactorV2Service.ComputeAttribution(snap, ev2, w);
            QpFactorAttributionRow a0 = null;
            foreach (QpFactorAttributionRow x in attrs) if (x.factorId == "ret_5") a0 = x;
            check("v43 factor attribution", a0 != null && a0.coveredHoldings == 1 && Math.Abs(a0.avgPercentile - 100.0) < 1e-6 && Math.Abs(a0.tilt - 50.0) < 1e-6 && Math.Abs(a0.proxyContributionPct - 1.0) < 1e-6, a0 == null ? "null" : ("pct=" + a0.avgPercentile.ToString("F1", CultureInfo.InvariantCulture) + " tilt=" + a0.tilt.ToString("F1", CultureInfo.InvariantCulture) + " contrib=" + a0.proxyContributionPct.ToString("F2", CultureInfo.InvariantCulture)));

            // 7) 情绪周期：2 日确认 + 弱档否决；主线：宽基标签过滤
            QuoteSnapshot hot = new QuoteSnapshot();
            hot.tradeDate = "2026-12-29"; hot.up = 3200; hot.down = 1100; hot.zt = 86; hot.dt = 8; hot.amount = 1.0e12; hot.avg5Amount = 8.0e11; hot.hs300Price = 4100; hot.hsMa20 = 3950; hot.mainFlow = 60;
            hot.indTop = new List<BoardRow>(); BoardRow ib = new BoardRow(); ib.name = "电子"; ib.pct = 3.2; hot.indTop.Add(ib);
            hot.conTop = new List<BoardRow>();
            BoardRow cb1 = new BoardRow(); cb1.name = "沪深300"; cb1.pct = 1.5; hot.conTop.Add(cb1);
            BoardRow cb2 = new BoardRow(); cb2.name = "人工智能"; cb2.pct = 4.1; hot.conTop.Add(cb2);
            LimitPoolData lpd = new LimitPoolData(); lpd.ok = true; lpd.date = "2026-12-29"; lpd.zt = 86; lpd.dt = 8;
            for (int b = 1; b <= 5; b++)
            {
                LimitStock ls = new LimitStock(); ls.code = "00000" + b; ls.name = "测试股" + b; ls.boards = b; ls.broken = 0; ls.industry = b == 1 ? "人工智能" : "电子"; lpd.up.Add(ls);
            }
            QpSentimentState st1;
            QpSentimentReport sr1 = QpSentimentService.Compute(hot, lpd, new DateTime(2026, 12, 29, 15, 0, 0), new QpSentimentState(), out st1);
            QpSentimentState st2;
            QpSentimentReport sr2 = QpSentimentService.Compute(hot, lpd, new DateTime(2026, 12, 29, 15, 5, 0), st1, out st2);
            hot.tradeDate = "2026-12-30";
            QpSentimentState st3;
            QpSentimentReport sr3 = QpSentimentService.Compute(hot, lpd, new DateTime(2026, 12, 30, 15, 0, 0), st2, out st3);
            hot.tradeDate = "2026-12-29";
            check("v43 sentiment two-day confirm", sr1.pendingCount == 1 && sr1.confirmedPhase == "待确认" && sr2.pendingCount == 1 && sr3.pendingCount == 2 && sr3.confirmedPhase == sr3.rawPhase && sr3.confirmed, "r1=" + sr1.rawPhase + "/" + sr1.confirmedPhase + " p=" + sr1.pendingCount + " r2 p=" + sr2.pendingCount + " r3=" + sr3.rawPhase + "/" + sr3.confirmedPhase);
            bool broadFiltered = true; bool hasAI = false;
            foreach (QpMainlineRow m in sr3.mainlines) { if (m.name == "沪深300") broadFiltered = false; if (m.name == "人工智能") hasAI = true; }
            check("v43 mainline broad filter", broadFiltered && hasAI && sr3.filteredBroad.Contains("沪深300"), "mainlines=" + sr3.mainlines.Count + " filtered=" + string.Join(",", sr3.filteredBroad.ToArray()));
            QuoteSnapshot cold = new QuoteSnapshot();
            cold.tradeDate = "2026-12-31"; cold.up = 450; cold.down = 4200; cold.zt = 4; cold.dt = 70; cold.amount = 4.0e11; cold.avg5Amount = 9.0e11; cold.hs300Price = 3800; cold.hsMa20 = 4020; cold.mainFlow = -80;
            LimitPoolData lpdCold = new LimitPoolData(); lpdCold.ok = true; lpdCold.date = "2026-12-31"; lpdCold.zt = 4; lpdCold.dt = 70;
            for (int b = 0; b < 3; b++) { LimitStock ls = new LimitStock(); ls.code = "00010" + b; ls.name = "弱股" + b; ls.boards = 1; ls.broken = 1; ls.industry = "综合"; lpdCold.up.Add(ls); }
            QpSentimentState st4;
            QpSentimentReport sr4 = QpSentimentService.Compute(cold, lpdCold, new DateTime(2026, 12, 31, 15, 0, 0), st3, out st4);
            check("v43 sentiment weak veto", sr4.rawPhase == "冰点" && sr4.veto && sr4.confirmedPhase != sr4.rawPhase && !string.IsNullOrEmpty(sr4.vetoReason), "raw=" + sr4.rawPhase + " confirmed=" + sr4.confirmedPhase + " veto=" + sr4.veto);
            string sentText = QpSentimentService.BuildReportText(sr4);
            check("v43 sentiment report", sentText.IndexOf("弱档否决") >= 0 && sentText.IndexOf("只读展示") >= 0, "len=" + sentText.Length);

            // 8) 统一监控中心：AND/OR、冷却去重、严重级别、缺失 fail-closed、只读文本
            QpMonitorRuleSet rules = QpMonitorService.DefaultRules();
            List<QpMonitorItem> items = new List<QpMonitorItem>();
            QpMonitorItem hold = new QpMonitorItem(); hold.kind = "holding"; hold.code = "900001"; hold.name = "测试基金A";
            hold.metrics["belowMa20"] = 1; hold.metrics["macdBear"] = 1; hold.metrics["drawdown20Pct"] = -9.2; hold.metrics["pct1d"] = -3.1;
            items.Add(hold);
            QpMonitorItem strategy = new QpMonitorItem(); strategy.kind = "strategy"; strategy.code = "趋势波段"; strategy.name = "趋势波段"; strategy.metrics["stateRetired"] = 1; items.Add(strategy);
            QpMonitorItem missing = new QpMonitorItem(); missing.kind = "holding"; missing.code = "900002"; missing.name = "测试基金B"; missing.metrics["belowMa20"] = 1; missing.missing.Add("macdBear"); items.Add(missing);
            DateTime t0 = new DateTime(2026, 12, 31, 10, 0, 0);
            QpMonitorState ms = new QpMonitorState();
            QpMonitorEvalResult er1;
            QpMonitorService.EvaluateRules(items, rules, ms, t0, out er1);
            bool hasWeak = false, hasMove = false, hasRet = false, textOk = false; string sevFirst = "";
            if (er1.alerts.Count > 0) sevFirst = er1.alerts[0].severity;
            foreach (QpMonitorAlert a in er1.alerts)
            {
                if (a.ruleId == "holding_technical_weak" && a.severity == "警告" && a.conditionText.IndexOf("实际") >= 0) hasWeak = true;
                if (a.ruleId == "holding_daily_move" && a.severity == "提示") hasMove = true;
                if (a.ruleId == "strategy_retired" && a.severity == "严重") hasRet = true;
            }
            check("v43 monitor and-or-severity", hasWeak && hasMove && hasRet && sevFirst == "严重" && er1.alerts.Count == 3 && ms.lastTriggered.Count == 3, "alerts=" + er1.alerts.Count + " first=" + sevFirst + " keys=" + ms.lastTriggered.Count);
            QpMonitorEvalResult er2;
            QpMonitorService.EvaluateRules(items, rules, ms, t0.AddMinutes(10), out er2);
            check("v43 monitor cooldown dedupe", er2.alerts.Count == 0 && er2.suppressed.Count == 3, "alerts=" + er2.alerts.Count + " suppressed=" + er2.suppressed.Count);
            QpMonitorEvalResult er3;
            QpMonitorService.EvaluateRules(items, rules, ms, t0.AddMinutes(300), out er3);
            check("v43 monitor cooldown expiry", er3.alerts.Count == 2 && er3.suppressed.Count == 1 && er3.suppressed[0].ruleId == "strategy_retired", "alerts=" + er3.alerts.Count + " suppressed=" + er3.suppressed.Count);
            QpMonitorReport rep = new QpMonitorReport();
            rep.generatedAt = "2026-12-31 10:00:00"; rep.sourceSummary = "selftest"; rep.alerts = er1.alerts; rep.rules = rules.rules;
            rep.notes = new List<string>(new string[] { "只读告警：不生成操作单、不写模拟盘、不写真实账本、不修改风控/评分权重、不自动交易。" });
            string mtxt = QpMonitorService.BuildReportText(rep);
            textOk = mtxt.IndexOf("只读告警") >= 0 && mtxt.IndexOf("不生成操作单") >= 0 && mtxt.IndexOf("触发详情") >= 0;
            check("v43 monitor readonly report", textOk, "len=" + mtxt.Length);
        }
    }
}
