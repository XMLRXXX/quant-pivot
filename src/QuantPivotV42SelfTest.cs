using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace QuantPivot
{
    // v4.2 离线自检：能力矩阵/路由 fail-closed、健康/熔断、快照指纹、证据卡、策略守护、错题本
    static class QpV42SelfTest
    {
        static bool Near(double a, double b, double eps)
        {
            if (double.IsNaN(a) || double.IsNaN(b)) return false;
            return Math.Abs(a - b) <= eps;
        }

        public static void Run(Action<string, bool, string> check)
        {
            try
            {
                int bad = 0;
                bool hasTushare = false;
                foreach (QpSourceSpec sp in QpDataSourceRegistry.All)
                {
                    if (sp == null) continue;
                    if (string.IsNullOrEmpty(sp.datasets) || string.IsNullOrEmpty(sp.fields) || string.IsNullOrEmpty(sp.unit)
                        || string.IsNullOrEmpty(sp.adjust) || string.IsNullOrEmpty(sp.timezone) || string.IsNullOrEmpty(sp.rateLimit)) bad++;
                    if (sp.id == "tushare_fund_nav") hasTushare = true;
                }
                DateTime now = DateTime.Now;
                QpDataRoute idx = QpDataRoutingService.RouteFor("指数快照", now);
                QpDataRoute unknown = QpDataRoutingService.RouteFor("自检未声明数据集", now);
                bool ok = bad == 0 && hasTushare && idx.declared && idx.hops != null && idx.hops.Count >= 3 && !unknown.declared && unknown.failClosed;
                check("v42 capability matrix + route fail-closed", ok, "bad=" + bad + " tushare=" + hasTushare + " hops=" + (idx.hops == null ? 0 : idx.hops.Count) + " unknownClosed=" + unknown.failClosed);
            }
            catch (Exception ex) { check("v42 capability matrix + route fail-closed", false, ex.Message); }

            try
            {
                string prov = "selftest_provider";
                string ds = "selftest_dataset";
                QpSourceHealthStore.Clear(prov, ds);
                DateTime t = new DateTime(2027, 1, 4, 10, 0, 0);
                QpSourceHealthStore.Record(prov, ds, false, 10, 0, "", "", "e1", t);
                QpSourceHealthStore.Record(prov, ds, false, 10, 0, "", "", "e2", t.AddSeconds(1));
                QpSourceHealthStore.Record(prov, ds, false, 10, 0, "", "", "e3", t.AddSeconds(2));
                QpProviderHealth h = QpSourceHealthStore.Get(prov, ds);
                bool open = h != null && h.status == "CIRCUIT_OPEN" && QpSourceHealthStore.IsCircuitOpen(h, t.AddSeconds(3)) && h.failStreak == 3;
                QpSourceHealthStore.Record(prov, ds, true, 5, 12, "2027-01-04", "abc", "", t.AddSeconds(4));
                QpProviderHealth h2 = QpSourceHealthStore.Get(prov, ds);
                bool recovered = h2 != null && h2.status == "OK" && h2.failStreak == 0 && h2.lastRows == 12;
                QpSourceHealthStore.Clear(prov, ds);
                check("v42 source health circuit breaker", open && recovered, "open=" + open + " recovered=" + recovered);
            }
            catch (Exception ex) { check("v42 source health circuit breaker", false, ex.Message); }

            try
            {
                QuoteSnapshot s = new QuoteSnapshot();
                s.tradeDate = "2030-01-07"; s.time = "14:40:00"; s.sourceSummary = "selftest";
                s.indices.Add(new IndexRow { code = "000001", name = "上证", price = 3200.5, pct = 0.42, amount = 100 });
                s.indices.Add(new IndexRow { code = "000300", name = "沪深300", price = 3900.2, pct = 0.35, amount = 200 });
                s.funds.Add(new FundRow { code = "999001", name = "自检基金", pct = 0.2, nav = 1.2345, navDate = "2030-01-07", amount = 1000 });
                DateTime now = new DateTime(2030, 1, 7, 14, 40, 0);
                QpSnapshotDigestSet a = QpSnapshotDigestService.Build(s, now);
                QpSnapshotDigestSet b = QpSnapshotDigestService.Build(s, now);
                string ha = QpSnapshotDigestService.FindDigestText(a, "指数快照");
                s.indices[0].price = 3201.0;
                QpSnapshotDigestSet c = QpSnapshotDigestService.Build(s, now);
                string ha2 = QpSnapshotDigestService.FindDigestText(c, "指数快照");
                bool same = ha == QpSnapshotDigestService.FindDigestText(b, "指数快照");
                bool changed = ha != ha2;
                bool hasMarket = QpSnapshotDigestService.FindDigestText(a, "市场汇总").IndexOf("SHA256") >= 0;
                check("v42 snapshot sha256 digest", same && changed && hasMarket && a.items.Count >= 4, "same=" + same + " changed=" + changed + " items=" + a.items.Count);
            }
            catch (Exception ex) { check("v42 snapshot sha256 digest", false, ex.Message); }

            try
            {
                DateTime now = new DateTime(2030, 1, 7, 14, 40, 0);
                QuoteSnapshot snap = new QuoteSnapshot();
                snap.tradeDate = "2030-01-07"; snap.time = "14:40:00"; snap.tradingDay = true; snap.dataComplete = 5;
                snap.indices.Add(new IndexRow { code = "000001", name = "上证", price = 3200.5, pct = 0.42, amount = 100 });
                snap.indices.Add(new IndexRow { code = "000300", name = "沪深300", price = 3900.2, pct = 0.35, amount = 200 });
                snap.indices.Add(new IndexRow { code = "399001", name = "深证", price = 10500.0, pct = 0.50, amount = 150 });
                snap.up = 3000; snap.down = 1800; snap.amount = 8500; snap.estAmount = 9000; snap.avg5Amount = 8800; snap.mainFlow = 120;
                snap.ma20 = 3150; snap.hsMa20 = 3850; snap.zt = 60; snap.dt = 5; snap.pctGrid = 0.8; snap.pctMetal = 0.3; snap.pctGold = 0.1; snap.pctNdx = 0.4;
                snap.funds.Add(new FundRow { code = "990001", name = "自检基金", pct = 0.2, nav = 1.0, navDate = "2030-01-07", amount = 1000 });
                QpDataQuality.FinalizeSnapshot(snap, now, "东方财富指数", "em", "东方财富涨跌停池");
                bool qpass = snap.quality != null && snap.quality.level == "PASS";
                PortfolioData pf = new PortfolioData();
                PortfolioFund pf1 = new PortfolioFund { code = "990001", name = "自检基金" };
                pf.funds.Add(pf1);
                PortfolioState st = PortfolioStore.BuildState(pf);
                PlanConfig pcfg = new PlanConfig();
                PlanResult plan = new PlanResult();
                plan.date = "2030-01-07"; plan.generatedAt = "2030-01-07 14:40:00"; plan.ruleVersion = "4.0";
                plan.dataStatus = "PASS"; plan.actionable = true; plan.cash = 200; plan.cashRatio = 0.20; plan.targetCash = 200; plan.buyBudget = 500; plan.batchDay = 1; plan.batchDays = 3;
                PlanOrder o = new PlanOrder();
                o.id = "2030-01-07|ok|buy|990001"; o.code = "990001"; o.name = "自检基金"; o.side = "buy"; o.type = "rebalance";
                o.amount = 500; o.status = "ok"; o.executable = true; o.gate = "";
                o.targetWeight = 0.25; o.currentWeight = 0.10; o.targetAmount = 1250; o.currentAmount = 500;
                o.invalidationRule = "跌破代理MA20"; o.profitTargetRule = "+1R卖1/3"; o.strategyType = "trend";
                plan.orders.Add(o);
                QpEvidenceCard card = QpEvidenceService.BuildCard(o, plan, new AppConfig(), snap, st, pf, pcfg, now);
                bool full = qpass && card.evidenceComplete && !card.riskBlocking && card.verdict.StartsWith("证据齐全", StringComparison.Ordinal)
                    && card.planFingerprint.Length == 64 && card.inputSha256.Length == 64 && card.snapshots.IndexOf("SHA") >= 0;
                string txt = QpEvidenceService.BuildText("", card);
                bool txtOk = txt.IndexOf("订单证据卡 3.0", StringComparison.Ordinal) >= 0 && txt.IndexOf("不自动交易", StringComparison.Ordinal) >= 0 && txt.IndexOf("闸门记录", StringComparison.Ordinal) >= 0;
                QpEvidenceCard missing = QpEvidenceService.BuildCard(o, plan, new AppConfig(), null, st, pf, pcfg, now);
                bool missingOk = !missing.evidenceComplete && missing.verdict.IndexOf("证据不全", StringComparison.Ordinal) >= 0;
                PlanOrder blocked = new PlanOrder();
                blocked.id = "2030-01-07|blocked|buy|990001"; blocked.code = "990001"; blocked.name = "自检基金"; blocked.side = "buy"; blocked.status = "blocked"; blocked.executable = false; blocked.gate = "DATA"; blocked.blockReason = "质量 WARN";
                plan.orders.Add(blocked);
                QpEvidenceCard bc = QpEvidenceService.BuildCard(blocked, plan, new AppConfig(), snap, st, pf, pcfg, now);
                bool blockedOk = !bc.executable && bc.riskBlocking && bc.verdict.IndexOf("不可执行", StringComparison.Ordinal) >= 0;
                check("v42 evidence card 3.0", full && txtOk && missingOk && blockedOk, "qpass=" + qpass + " complete=" + card.evidenceComplete + " verdict=" + card.verdict + " missing=" + missing.verdict + " blocked=" + bc.verdict);
            }
            catch (Exception ex) { check("v42 evidence card 3.0", false, ex.GetType().Name + ": " + ex.Message); }

            try
            {
                List<Bar> few = new List<Bar>();
                for (int i = 0; i < 80; i++) few.Add(new Bar { date = new DateTime(2026, 1, 1).AddDays(i).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), open = 1, high = 1.01, low = 0.99, close = 1, volume = 100 });
                QpStrategyGuardReport rg = QpStrategyGuardService.EvaluateAll(few, new DateTime(2027, 1, 2), "selftest");
                bool failClosed = rg.items.Count == 3;
                foreach (QpStrategyGuardRow row in rg.items) if (row.state != "观察" || row.reason.IndexOf("K线不足", StringComparison.Ordinal) < 0) failClosed = false;

                List<Bar> bars = new List<Bar>();
                double px = 1.0;
                for (int i = 0; i < 420; i++)
                {
                    px = Math.Max(0.2, px * (1.0 + ((i % 17 < 9) ? 0.006 : -0.0045) + Math.Sin(i * 0.11) * 0.003));
                    Bar b = new Bar();
                    b.date = new DateTime(2024, 1, 1).AddDays(i).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    b.open = px * 0.998; b.close = px; b.high = px * 1.012; b.low = px * 0.988; b.volume = 100000; b.amount = px * 100000;
                    bars.Add(b);
                }
                QpStrategyGuardReport rr = QpStrategyGuardService.EvaluateAll(bars, new DateTime(2027, 1, 2), "selftest");
                bool statesOk = rr.items.Count == 3;
                bool formulaOk = true;
                foreach (QpStrategyGuardRow row in rr.items)
                {
                    if (row.state != "健康" && row.state != "观察" && row.state != "退役") statesOk = false;
                    if (row.trades < rr.minTrades && row.state != "观察") statesOk = false;
                    if (!double.IsNaN(row.robustScore) && !Near(row.robustScore, 0.6 * row.medianScore + 0.4 * row.worstScore, 1e-6)) formulaOk = false;
                }
                string gt = QpStrategyGuardService.BuildText(rr);
                bool textOk = gt.IndexOf("健康 / 观察 / 退役", StringComparison.Ordinal) >= 0 && gt.IndexOf("不自动", StringComparison.Ordinal) >= 0;
                check("v42 strategy guard walk-forward", failClosed && statesOk && formulaOk && textOk, "failClosed=" + failClosed + " states=" + statesOk + " formula=" + formulaOk + " " + rr.summary);
            }
            catch (Exception ex) { check("v42 strategy guard walk-forward", false, ex.GetType().Name + ": " + ex.Message); }

            try
            {
                string center = QpV42CenterService.BuildCenterText(new AppConfig(), null, null, null, new PlanConfig(), null);
                bool ok = center.IndexOf("证据卡与验证", StringComparison.Ordinal) >= 0 && center.IndexOf("策略守护", StringComparison.Ordinal) >= 0
                    && center.IndexOf("推荐基金证据", StringComparison.Ordinal) >= 0
                    && center.IndexOf("错题本", StringComparison.Ordinal) >= 0 && center.IndexOf("不自动调权", StringComparison.Ordinal) >= 0;
                check("v42 evidence center report", ok, "len=" + center.Length);
            }
            catch (Exception ex) { check("v42 evidence center report", false, ex.GetType().Name + ": " + ex.Message); }

            try
            {
                string cache = KlineService.CachePath("sh", "999001", "day");
                bool existed = File.Exists(cache);
                string backup = existed ? File.ReadAllText(cache, Encoding.UTF8) : null;
                KlineSeries ks = new KlineSeries();
                ks.ok = true; ks.market = "sh"; ks.code = "999001"; ks.period = "day"; ks.source = "selftest"; ks.adjust = "qfq";
                ks.schemaVersion = KlineService.SchemaVersion; ks.validated = true; ks.qualityLevel = "PASS"; ks.requestedCount = 80; ks.fetchedAt = 0;
                for (int i = 0; i < 80; i++)
                {
                    double px = 1.0 + i * 0.01;
                    Bar b = new Bar();
                    b.date = new DateTime(2025, 1, 1).AddDays(i).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    b.open = px; b.close = px; b.high = px + 0.02; b.low = px - 0.02; b.volume = 1000; b.amount = px * 1000;
                    ks.bars.Add(b);
                }
                Directory.CreateDirectory(Path.GetDirectoryName(cache));
                File.WriteAllText(cache, Api.Serialize(ks), new UTF8Encoding(false));
                KlineSeries loaded = KlineService.LoadCached("sh", "999001", "day");
                PortfolioData pf = new PortfolioData();
                pf.funds.Add(new PortfolioFund { code = "999001", name = "自检基金", proxyCode = "999001", proxyLabel = "自检代理", group = "测试" });
                pf.trades.Add(new TradeRecord { id = "t1", date = "2025-01-03", code = "999001", type = "buy", amount = 100, note = "计划买入", status = "confirmed" });
                QpLedgerRecord rec = new QpLedgerRecord();
                rec.date = "2025-01-03"; rec.revision = 1; rec.buyBudget = 100;
                PlanOrder o = new PlanOrder();
                o.id = "2025-01-03|ok|buy|999001"; o.code = "999001"; o.name = "自检基金"; o.side = "buy"; o.status = "ok"; o.executable = true; o.amount = 100; o.type = "rebalance"; o.strategyType = "trend";
                rec.orders.Add(o);
                List<QpLedgerRecord> recs = new List<QpLedgerRecord>(); recs.Add(rec);
                QpMistakeBookReport mb = QpReviewBookService.BuildFrom(pf, recs, new DateTime(2025, 3, 1), false);
                bool match = loaded != null && mb.matchedTrades == 1 && mb.records.Count >= 1 && mb.records[0].executed && mb.records[0].evaluated && mb.records[0].effective
                    && mb.stats.Count >= 1 && mb.stats[0].verdict.IndexOf("样本不足", StringComparison.Ordinal) >= 0;
                string mt = QpReviewBookService.BuildText(mb);
                bool txtOk = mt.IndexOf("错题本", StringComparison.Ordinal) >= 0 && mt.IndexOf("不自动调权", StringComparison.Ordinal) >= 0;
                if (existed) File.WriteAllText(cache, backup, new UTF8Encoding(false)); else try { File.Delete(cache); } catch { }
                check("v42 mistake book backfill", match && txtOk, "loaded=" + (loaded != null) + " matched=" + mb.matchedTrades + " eval=" + mb.evaluated + " stats=" + mb.stats.Count);
            }
            catch (Exception ex) { check("v42 mistake book backfill", false, ex.GetType().Name + ": " + ex.Message); }
        }
    }
}
