using System;
using System.Collections.Generic;

namespace QuantPivot
{
    // v4.1 离线自检：因子台账、因子体检、双源核验解析/阈值、P2 官方源解析
    static class QpV41SelfTest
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
                List<QpFactorDef> defs = QpFactorRegistry.All();
                HashSet<string> ids = new HashSet<string>();
                bool dup = false;
                foreach (QpFactorDef d in defs) if (!ids.Add(d.id)) dup = true;
                bool hasKey = ids.Contains("mkt_total") && ids.Contains("ret_20") && ids.Contains("plan_rr") && ids.Contains("cand_yc_10y");
                check("v41 factor registry", defs.Count >= 45 && !dup && hasKey, "count=" + defs.Count + " dup=" + dup + " summary=" + QpFactorRegistry.StatusSummary());
            }
            catch (Exception ex) { check("v41 factor registry", false, ex.Message); }

            try
            {
                double r1 = QpFactorMath.Spearman(new double[] { 1, 2, 3, 4, 5 }, new double[] { 2, 4, 6, 8, 10 });
                double r2 = QpFactorMath.Spearman(new double[] { 1, 2, 3, 4, 5 }, new double[] { 5, 4, 3, 2, 1 });
                double r3 = QpFactorMath.Spearman(new double[] { 1, 1, 1, 1 }, new double[] { 1, 2, 3, 4 });
                check("v41 spearman", Near(r1, 1.0, 1e-9) && Near(r2, -1.0, 1e-9) && double.IsNaN(r3), "r1=" + r1 + " r2=" + r2 + " r3=" + r3);
            }
            catch (Exception ex) { check("v41 spearman", false, ex.Message); }

            try
            {
                QpFactorPanel panel = new QpFactorPanel();
                panel.startDate = "2026-01-01"; panel.endDate = "2026-01-12"; panel.tradingDays = 12;
                panel.symbols.Add("A"); panel.symbols.Add("B"); panel.symbols.Add("C"); panel.symbols.Add("D"); panel.symbols.Add("E");
                for (int d = 1; d <= 12; d++)
                {
                    for (int k = 0; k < 5; k++)
                    {
                        QpFactorPoint p = new QpFactorPoint();
                        p.date = "2026-01-" + d.ToString("00");
                        p.code = "S" + k; p.name = "S" + k;
                        p.values = new double[QpFactorResearchService.ResearchIds.Length];
                        for (int f = 0; f < p.values.Length; f++) p.values[f] = double.NaN;
                        p.values[0] = k; // ret_5 与收益同向
                        p.fwd5 = k * 1.0; p.fwd20 = k * 1.0; p.fwd60 = k * 1.0;
                        panel.points.Add(p);
                    }
                }
                QpFactorEvalReport r = QpFactorResearchService.EvaluatePanel(panel);
                QpFactorHorizonStat st0 = null;
                foreach (QpFactorEvalRow row in r.factors) if (row.id == "ret_5") st0 = row.stats[0];
                bool ok = st0 != null && st0.days == 12 && Near(st0.rankIC, 1.0, 1e-9) && Near(st0.spread, 4.0, 1e-6)
                    && Near(st0.coverage, 1.0, 1e-9) && Near(st0.oosIC, 1.0, 1e-9) && Near(st0.turnover, 0.0, 1e-9);
                check("v41 factor eval", ok, st0 == null ? "no stat" : ("days=" + st0.days + " ic=" + st0.rankIC + " spread=" + st0.spread + " cov=" + st0.coverage + " oos=" + st0.oosIC));
            }
            catch (Exception ex) { check("v41 factor eval", false, ex.Message); }

            try
            {
                string sse = "{\"code\":\"000001\",\"kline\":[[20261230,1,2,0.5,1.5,10,100],[20261231,1.5,2.5,1.4,2.0,11,110]]}";
                QpOfficialQuote q;
                bool ok = QpCrossCheckService.ParseSseKline(sse, out q) && q.date == "2026-12-31" && Near(q.close, 2.0, 1e-9) && Near(q.pct, 33.333333, 0.01);
                check("v41 sse parse", ok, q == null ? "null" : (q.date + " close=" + q.close + " pct=" + q.pct));
            }
            catch (Exception ex) { check("v41 sse parse", false, ex.Message); }

            try
            {
                string szse = "{\"data\":{\"picupdata\":[[\"2026-12-30\",\"3902.05\",\"3950.52\",\"3901.50\",\"3959.45\",\"38.51\",\"0.98\",\"176418384\",\"360094702906.00\"],[\"2026-12-31\",\"3944.17\",\"3985.80\",\"3943.57\",\"3991.66\",\"35.28\",\"0.89\",\"186943728\",\"384789924847.00\"]]}}";
                QpOfficialQuote q;
                bool ok = QpCrossCheckService.ParseSzseHistory(szse, out q) && q.date == "2026-12-31" && Near(q.close, 3985.80, 1e-6) && Near(q.pct, 0.89, 1e-9);
                check("v41 szse parse", ok, q == null ? "null" : (q.date + " close=" + q.close + " pct=" + q.pct));
            }
            catch (Exception ex) { check("v41 szse parse", false, ex.Message); }

            try
            {
                QpOfficialQuote p = new QpOfficialQuote(); p.date = "2026-12-31"; p.close = 3985.80; p.source = "主";
                QpOfficialQuote s = new QpOfficialQuote(); s.date = "2026-12-31"; s.close = 3985.82; s.source = "备";
                QpCrossCheckItem it = new QpCrossCheckItem();
                QpCrossCheckService.FillKlineComparison(it, p, s, "", "");
                bool pass = it.status == "PASS";
                s.close = 3990.0;
                QpCrossCheckService.FillKlineComparison(it, p, s, "", "");
                bool warn = it.status == "WARN";
                s.close = 3985.80; s.date = "2026-12-30";
                QpCrossCheckService.FillKlineComparison(it, p, s, "", "");
                bool unv = it.status == "UNVERIFIED";
                QpCrossCheckService.FillKlineComparison(it, p, null, "", "无备源");
                bool missing = it.status == "UNVERIFIED";
                check("v41 crosscheck thresholds", pass && warn && unv && missing, "pass=" + pass + " warn=" + warn + " unv=" + unv + " missing=" + missing);
            }
            catch (Exception ex) { check("v41 crosscheck thresholds", false, ex.Message); }

            try
            {
                string sina = "{\"result\":{\"status\":{\"code\":0},\"data\":{\"data\":[{\"fbrq\":\"2026-12-31 00:00:00\",\"jjjz\":\"3.157\",\"ljjz\":\"3.157\"}]}}}";
                string dt; double nav;
                bool ok1 = QpCrossCheckService.ParseSinaNav(sina, out dt, out nav) && dt == "2026-12-31" && Near(nav, 3.157, 1e-9);
                QpCrossCheckItem it = new QpCrossCheckItem();
                QpCrossCheckService.FillNavComparison(it, "2026-12-31", 3.157, "2026-12-31", 3.15704, "", "");
                bool pass = it.status == "PASS";
                QpCrossCheckService.FillNavComparison(it, "2026-12-31", 3.157, "2026-12-31", 3.158, "", "");
                bool warn = it.status == "WARN";
                QpCrossCheckService.FillNavComparison(it, "2026-12-31", 3.157, "2026-12-30", 3.157, "", "");
                bool unv = it.status == "UNVERIFIED";
                check("v41 nav parse + thresholds", ok1 && pass && warn && unv, "parse=" + ok1 + " dt=" + dt + " nav=" + nav + " pass=" + pass + " warn=" + warn + " unv=" + unv);
            }
            catch (Exception ex) { check("v41 nav parse + thresholds", false, ex.Message); }

            try
            {
                QpCrossCheckReport r = new QpCrossCheckReport();
                r.generatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                r.warnCount = 1;
                QpCrossCheckItem it = new QpCrossCheckItem(); it.code = "510300"; it.name = "沪深300ETF"; it.status = "WARN"; it.note = "收盘价差异超过容差";
                r.items.Add(it);
                string reason;
                bool freshWarn = QpCrossCheckService.IsFreshWarn(r, DateTime.Now, out reason) && reason.IndexOf("双源核验冲突") >= 0;
                r.generatedAt = DateTime.Now.AddDays(-3).ToString("yyyy-MM-dd HH:mm:ss");
                bool stale = !QpCrossCheckService.IsFreshWarn(r, DateTime.Now, out reason);
                r.generatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"); r.warnCount = 0; it.status = "PASS";
                bool noWarn = !QpCrossCheckService.IsFreshWarn(r, DateTime.Now, out reason);
                check("v41 crosscheck quality gate", freshWarn && stale && noWarn, "fresh=" + freshWarn + " stale=" + stale + " noWarn=" + noWarn + " reason=" + reason);
            }
            catch (Exception ex) { check("v41 crosscheck quality gate", false, ex.Message); }

            try
            {
                string html = "<table><tr><td>2.0y</td><td>1.1021</td></tr><tr><td>10.0y</td><td>1.5641</td></tr><tr><td>30.0y</td><td>1.9093</td></tr></table>";
                List<QpBondPoint> pts;
                bool ok = QpP2SourceService.ParseChinaBondYields(html, out pts) && pts.Count == 3 && Math.Abs(pts[1].tenor - 10.0) < 1e-9 && Near(pts[1].yieldPct, 1.5641, 1e-9);
                check("v41 chinabond parse", ok, "points=" + (pts == null ? 0 : pts.Count));
            }
            catch (Exception ex) { check("v41 chinabond parse", false, ex.Message); }

            try
            {
                string txt = "{\"code\":\"200\",\"msg\":\"Success\",\"data\":[{\"tradeDate\":\"20261231\",\"close\":3985.8,\"changePct\":0.89,\"peg\":13.3}],\"success\":true}";
                string dt; double close, pct, peg;
                bool ok = QpP2SourceService.ParseCsIndexPerf(txt, out dt, out close, out pct, out peg) && dt == "2026-12-31" && Near(close, 3985.8, 1e-9) && Near(peg, 13.3, 1e-9);
                check("v41 csindex parse", ok, "dt=" + dt + " close=" + close + " peg=" + peg);
            }
            catch (Exception ex) { check("v41 csindex parse", false, ex.Message); }

            try
            {
                string txt = "{\"totalAnnouncement\":2,\"announcements\":[{\"announcementTitle\":\"测试公告\"}]}";
                int total; string title;
                bool ok = QpP2SourceService.ParseCninfoTotal(txt, out total, out title) && total == 2 && title == "测试公告";
                check("v41 cninfo parse", ok, "total=" + total + " title=" + title);
            }
            catch (Exception ex) { check("v41 cninfo parse", false, ex.Message); }

            try
            {
                TushareResult navR = new TushareResult();
                navR.ok = true; navR.fieldsText = "ts_code,nav_date,unit_nav";
                navR.rows.Add(new string[] { "110022.OF", "20261231", "3.157" });
                string nd; double nv;
                bool navOk = QpP2SourceService.ParseTushareFundNav(navR, out nd, out nv) && nd == "2026-12-31" && Near(nv, 3.157, 1e-9);
                TushareResult pfR = new TushareResult();
                pfR.ok = true; pfR.fieldsText = "ts_code,ann_date,end_date,symbol,mkweight";
                for (int i = 1; i <= 11; i++) pfR.rows.Add(new string[] { "110022.OF", "20261025", "20260930", "00000" + i, i.ToString() });
                string ed; double w; int cnt;
                bool pfOk = QpP2SourceService.ParseTushareFundPortfolio(pfR, out ed, out w, out cnt) && ed == "2026-09-30" && cnt == 10 && Near(w, 65.0, 1e-9);
                check("v41 tushare parsers", navOk && pfOk, "nav=" + navOk + " portfolio=" + pfOk + " top10=" + w + " rows=" + cnt);
            }
            catch (Exception ex) { check("v41 tushare parsers", false, ex.Message); }

            try
            {
                QpFactorEvalReport r = new QpFactorEvalReport();
                r.symbols = 5; r.startDate = "2026-01-01"; r.endDate = "2026-01-12"; r.tradingDays = 12; r.panelRows = 60;
                QpFactorEvalRow row = new QpFactorEvalRow(); row.id = "ret_5"; row.name = "5日收益";
                QpFactorHorizonStat hs = new QpFactorHorizonStat(); hs.horizon = 5; hs.days = 12; hs.rankIC = 0.5; hs.spread = 1.0; row.stats.Add(hs); r.factors.Add(row);
                r.notes.Add("只出体检报告，不自动改任何评分权重。");
                string txt = QpFactorResearchService.BuildResearchReport(r);
                bool ok = txt.IndexOf("RankIC") >= 0 && txt.IndexOf("不自动改") >= 0;
                check("v41 factor report text", ok, "len=" + txt.Length);
            }
            catch (Exception ex) { check("v41 factor report text", false, ex.Message); }
        }
    }
}
