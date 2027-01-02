using System;
using System.Collections.Generic;
using System.Globalization;

namespace QuantPivot
{
    // v4.4 自测：策略稳健性 / 因子中性化与门槛 / 组合级回测 / 切分锁箱 / 晋升闸门（纯内存，不联网不写真实数据）
    static class QpV44SelfTest
    {
        static List<Bar> MakeBars(int n)
        {
            List<Bar> bars = new List<Bar>();
            double prev = 100.0;
            for (int i = 0; i < n; i++)
            {
                double close = 100.0 + i * 0.008 + 22.0 * Math.Sin(i / 14.0) + 5.0 * Math.Sin(i / 3.3) + 2.5 * Math.Sin(i / 1.7);
                if (close < 5) close = 5;
                Bar b = new Bar();
                DateTime dt = new DateTime(2025, 1, 6).AddDays(i);
                b.date = dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                b.open = prev; b.close = close; b.high = Math.Max(prev, close) * 1.015; b.low = Math.Min(prev, close) * 0.985;
                b.volume = 1000000 + i * 1000; b.amount = b.volume * close;
                b.pct = (close / prev - 1.0) * 100.0;
                prev = close;
                bars.Add(b);
            }
            return bars;
        }

        static QpFactorPanel MakePanel()
        {
            QpFactorPanel p = new QpFactorPanel();
            int codes = 12, days = 110;
            p.startDate = "2025-01-06"; p.endDate = "2025-06-10"; p.tradingDays = days; p.filledDays = days;
            p.universeTotal = 54; p.universeLoaded = codes;
            string[] inds = new string[] { "宽基", "科技", "消费", "周期", "医药", "金融" };
            uint seed = 123456789u;
            for (int c = 0; c < codes; c++)
            {
                p.symbols.Add("S" + c.ToString("00", CultureInfo.InvariantCulture));
                for (int d = 0; d < days; d++)
                {
                    QpFactorPoint pt = new QpFactorPoint();
                    DateTime dt = new DateTime(2025, 1, 6).AddDays(d);
                    pt.date = dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    pt.code = "S" + c.ToString("00", CultureInfo.InvariantCulture);
                    pt.name = "测试标的" + c; pt.close = 10.0 + c * 0.3 + d * 0.02;
                    pt.values = new double[QpFactorResearchService.ResearchIds.Length];
                    for (int f = 0; f < pt.values.Length; f++)
                    {
                        seed = seed * 1664525u + 1013904223u;
                        double u = ((seed >> 8) & 0xFFFF) / 65535.0;
                        pt.values[f] = (u - 0.5) * 2.0 + (f == 1 ? c * 0.03 : 0.0);
                    }
                    // 让 ret_20（索引1）对 20 日前瞻收益有正预测力，其余为噪声
                    double signal = pt.values[1];
                    pt.fwd1 = signal * 0.001; pt.fwd5 = signal * 0.005; pt.fwd10 = signal * 0.010; pt.fwd20 = signal * 0.02; pt.fwd60 = signal * 0.04;
                    pt.industry = inds[c % inds.Length];
                    pt.regime = d < days / 3 ? "bull" : (d < days * 2 / 3 ? "range" : "bear");
                    pt.beta60 = 0.8 + (c % 4) * 0.1; pt.sizeProxy = 20.0 + c * 0.5;
                    p.points.Add(pt);
                }
            }
            return p;
        }

        static List<QpPfAssetInput> MakeAssets(int n)
        {
            List<QpPfAssetInput> assets = new List<QpPfAssetInput>();
            for (int k = 0; k < 2; k++)
            {
                QpPfAssetInput a = new QpPfAssetInput();
                a.code = k == 0 ? "510300" : "512400"; a.name = k == 0 ? "测试宽基ETF" : "测试行业ETF";
                a.strategyType = k == 0 ? "core" : "trend"; a.isFund = false; a.weight = k == 0 ? 55 : 25;
                a.dates = new string[n]; a.closes = new double[n];
                double p0 = 4.0 + k;
                for (int i = 0; i < n; i++)
                {
                    DateTime dt = new DateTime(2025, 1, 6).AddDays(i);
                    a.dates[i] = dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    double drift = k == 0 ? 0.0006 : 0.0002;
                    a.closes[i] = p0 * (1.0 + i * drift + 0.06 * Math.Sin(i / 13.0 + k) + 0.02 * Math.Sin(i / 3.1 + k * 2));
                }
                assets.Add(a);
            }
            return assets;
        }

        public static void Run(Action<string, bool, string> check)
        {
            try
            {
                List<Bar> bars = MakeBars(320);
                BacktestTuning tuning = new BacktestTuning();
                BacktestResult br = Quant.Backtest(bars, "趋势波段", 0.0025, null, tuning);
                bool metricsOk = br != null && br.ok && br.closedTrades > 0 && QpV44Math.Finite(br.sortino) && QpV44Math.Finite(br.calmar)
                    && br.longestDrawdownDays >= 0 && QpV44Math.Finite(br.profitLossRatio) && br.rolling1yWindows >= 0 && !string.IsNullOrEmpty(br.tuningNote);
                check("v44 backtest tuning + metrics", metricsOk,
                    br == null ? "null" : ("ok=" + br.ok + " trades=" + br.closedTrades + " sortino=" + br.sortino.ToString("F2", CultureInfo.InvariantCulture) + " calmar=" + br.calmar.ToString("F2", CultureInfo.InvariantCulture) + " pl=" + br.profitLossRatio.ToString("F2", CultureInfo.InvariantCulture) + " ddDays=" + br.longestDrawdownDays + " mdd=" + br.maxDrawdown.ToString("F2", CultureInfo.InvariantCulture) + " ann=" + br.annReturn.ToString("F2", CultureInfo.InvariantCulture) + " note=" + (br.tuningNote ?? "")));
                BacktestTuning t2 = new BacktestTuning(); t2.maShortDays = 12; t2.maLongDays = 22;
                BacktestResult br2 = Quant.Backtest(bars, "趋势波段", 0.0025, null, t2);
                check("v44 backtest tuning changes path", br2 != null && br2.ok && (Math.Abs(br2.totalReturn - br.totalReturn) > 1e-9), "base=" + br.totalReturn.ToString("F2", CultureInfo.InvariantCulture) + " tuned=" + (br2 == null ? "null" : br2.totalReturn.ToString("F2", CultureInfo.InvariantCulture)));
            }
            catch (Exception ex) { check("v44 backtest tuning + metrics", false, ex.GetType().Name + ": " + ex.Message); }

            try
            {
                List<double> rets = new List<double>();
                uint seed = 42u;
                for (int i = 0; i < 260; i++)
                {
                    seed = seed * 1664525u + 1013904223u;
                    double u = ((seed >> 8) & 0xFFFF) / 65535.0 - 0.5;
                    rets.Add(0.0012 + u * 0.012);
                }
                double dsr = QpV44Math.DeflatedSharpeRatio(rets, 21, 0.0004);
                QpBootstrapCI ci = QpV44Math.BootstrapCI(rets, 10, 200, 777u);
                List<List<double>> series = new List<List<double>>();
                for (int k = 0; k < 4; k++)
                {
                    List<double> rr = new List<double>();
                    uint sd = (uint)(100 + k * 17);
                    for (int i = 0; i < rets.Count; i++) { sd = sd * 1664525u + 1013904223u; rr.Add(0.0003 + ((sd >> 8) & 0xFFFF) / 65535.0 * 0.02 - 0.008); }
                    series.Add(rr);
                }
                int combos, nstrat;
                double pbo = QpV44Math.CscvPbo(series, 8, out combos, out nstrat);
                bool ok = QpV44Math.Finite(dsr) && dsr >= 0 && dsr <= 1 && QpV44Math.Finite(ci.annLow) && QpV44Math.Finite(ci.annHigh) && ci.annLow <= ci.annHigh
                    && QpV44Math.Finite(pbo) && pbo >= 0 && pbo <= 1 && combos > 0 && nstrat == 4;
                check("v44 overfit math DSR/bootstrap/PBO", ok, "dsr=" + dsr.ToString("F3", CultureInfo.InvariantCulture) + " ci=[" + ci.annLow.ToString("F1", CultureInfo.InvariantCulture) + "," + ci.annHigh.ToString("F1", CultureInfo.InvariantCulture) + "] pbo=" + pbo.ToString("F3", CultureInfo.InvariantCulture) + " combos=" + combos);
            }
            catch (Exception ex) { check("v44 overfit math DSR/bootstrap/PBO", false, ex.GetType().Name + ": " + ex.Message); }

            try
            {
                QpFactorPanel panel = MakePanel();
                QpFactorV3Result v3 = QpFactorV3Service.Evaluate(panel);
                bool ok = v3 != null && v3.decisions.Count == QpFactorResearchService.ResearchIds.Length && v3.clusters.Count >= 1 && v3.incremental.Count == QpFactorResearchService.ResearchIds.Length
                    && v3.raw != null && v3.raw.factors.Count == QpFactorResearchService.ResearchIds.Length && v3.neutralized != null && v3.neutralized.factors.Count == QpFactorResearchService.ResearchIds.Length
                    && v3.raw.universeTotal == 54 && v3.raw.universeLoaded == 12 && v3.neutralized.universeTotal == 54;
                QpFactorDecision d20 = null;
                if (v3 != null) foreach (QpFactorDecision d in v3.decisions) if (d.factorId == "ret_20") d20 = d;
                ok = ok && d20 != null && QpV44Math.Finite(d20.rankIC20) && d20.rankIC20 > 0 && !string.IsNullOrEmpty(d20.reason);
                string rep = v3 != null ? QpFactorV3Service.BuildReport(v3, v3.raw) : "";
                ok = ok && rep.Contains("增量正交") && rep.Contains("证据门槛") && rep.Contains("中性化");
                check("v44 factor V3 neutralize/incremental/gate", ok,
                    v3 == null ? "null" : ("decisions=" + v3.decisions.Count + " clusters=" + v3.clusters.Count + " inc=" + v3.incremental.Count + " IC20=" + (d20 == null ? "null" : d20.rankIC20.ToString("F3", CultureInfo.InvariantCulture)) + " reason=" + (d20 == null ? "" : d20.reason)));
            }
            catch (Exception ex) { check("v44 factor V3 neutralize/incremental/gate", false, ex.GetType().Name + ": " + ex.Message); }

            try
            {
                PlanConfig cfg = new PlanConfig();
                cfg.cashRatioNeutral = 0.20; cfg.batchMode = "auto"; cfg.band = 3.0; cfg.takeProfitEnabled = true; cfg.trailingDrawdownPct = 8.0;
                cfg.stopCooldownDays = 5; cfg.rebalanceCooldownDays = 2; cfg.minTrade = 100; cfg.minCashReserve = 0; cfg.coreMaxFundPct = 40; cfg.satMaxFundPct = 20; cfg.top2MaxPct = 60;
                QpPortfolioBacktestResult r1 = QpPortfolioBacktestService.RunSimulation(MakeAssets(180), cfg, 100000, 1.0);
                QpPortfolioBacktestResult r2 = QpPortfolioBacktestService.RunSimulation(MakeAssets(180), cfg, 100000, 2.0);
                bool ok = r1 != null && r1.ok && r1.days == 180 && r1.equity.Count == 180 && QpV44Math.Finite(r1.totalReturn) && QpV44Math.Finite(r1.maxDrawdown) && r1.trades > 0 && r1.pendingEvents > 0
                    && Math.Abs(r1.cashRatioTarget - 0.20) < 1e-9 && r1.totalFeePct > 0 && r2 != null && r2.ok && r2.totalFeePct >= r1.totalFeePct;
                string joined = r1 != null && r1.notes != null ? string.Join(" ", r1.notes.ToArray()) : "";
                ok = ok && joined.Contains("T+1") && joined.Contains("组合级") && joined.Contains("再平衡");
                check("v44 portfolio backtest rules + stress fee", ok,
                    r1 == null ? "null" : ("ok=" + r1.ok + " err=" + r1.error + " days=" + r1.days + " trades=" + r1.trades + " ret=" + r1.totalReturn.ToString("F2", CultureInfo.InvariantCulture) + " mdd=" + r1.maxDrawdown.ToString("F2", CultureInfo.InvariantCulture) + " fee=" + r1.totalFeePct.ToString("F3", CultureInfo.InvariantCulture) + " fee2x=" + (r2 == null ? -1 : r2.totalFeePct).ToString("F3", CultureInfo.InvariantCulture) + " cashTarget=" + r1.cashRatioTarget.ToString("F2", CultureInfo.InvariantCulture)));
            }
            catch (Exception ex) { check("v44 portfolio backtest rules + stress fee", false, ex.GetType().Name + ": " + ex.Message); }

            try
            {
                QpFactorPanel panel = MakePanel();
                QpFactorPanel sub = QpLockboxService.RestrictPanel(panel, "2025-03-01", "2025-04-15");
                bool allIn = sub.points.Count > 0;
                foreach (QpFactorPoint p in sub.points) if (string.CompareOrdinal(p.date, "2025-03-01") < 0 || string.CompareOrdinal(p.date, "2025-04-15") > 0) allIn = false;
                bool mismatch = QpLockboxService.IsRuleMismatch("qp.research.v4.4.0", "qp.research.v4.5.0") && !QpLockboxService.IsRuleMismatch("qp.research.v4.4.0", "qp.research.v4.4.0") && !QpLockboxService.IsRuleMismatch("", "qp.research.v4.4.0");
                check("v44 lockbox split + rule invalidation", allIn && mismatch && sub.universeTotal == 54 && sub.universeLoaded == 12, "points=" + sub.points.Count + " days=" + sub.tradingDays + " mismatch=" + mismatch);
            }
            catch (Exception ex) { check("v44 lockbox split + rule invalidation", false, ex.GetType().Name + ": " + ex.Message); }

            try
            {
                string next, deny;
                bool c1 = QpFactorPromotionService.CanAdvance("candidate", false, out next, out deny) && next == "observing";
                bool c2 = QpFactorPromotionService.CanAdvance("observing", false, out next, out deny) && next == "probation";
                bool c3 = !QpFactorPromotionService.CanAdvance("probation", false, out next, out deny) && deny.Contains("前向");
                bool c4 = QpFactorPromotionService.CanAdvance("probation", true, out next, out deny) && next == "active";
                bool c5 = QpFactorPromotionService.CanAdvance("active", true, out next, out deny) && next == "retired";
                bool c6 = !QpFactorPromotionService.CanAdvance("retired", true, out next, out deny);
                bool labels = QpFactorPromotionService.Label("candidate") == "候选" && QpFactorPromotionService.Label("active") == "启用" && QpFactorPromotionService.IsProduction("ret_20") && !QpFactorPromotionService.IsProduction("ret_5");
                int trials = QpTrialRegistryService.EffectiveTrialCount();
                check("v44 promotion manual gate + labels", c1 && c2 && c3 && c4 && c5 && c6 && labels && trials >= 21, "c=" + c1 + c2 + c3 + c4 + c5 + c6 + " trials=" + trials);
            }
            catch (Exception ex) { check("v44 promotion manual gate + labels", false, ex.GetType().Name + ": " + ex.Message); }

            try
            {
                QpForwardValidationReport f = QpForwardValidationService.Build(double.NaN);
                bool invariant = (!f.gatePassed || (f.hasData && f.sampleSufficient)) && !string.IsNullOrEmpty(f.sampleNote) && !string.IsNullOrEmpty(f.gateNote);
                check("v44 forward gate fail-closed invariant", invariant, "hasData=" + f.hasData + " weeks=" + f.weeks.ToString("F1", CultureInfo.InvariantCulture) + " closed=" + f.closedTrades + " gate=" + f.gatePassed);
            }
            catch (Exception ex) { check("v44 forward gate fail-closed invariant", false, ex.GetType().Name + ": " + ex.Message); }

            try
            {
                QpResearchSnapshot s = new QpResearchSnapshot();
                s.generatedAt = "2027-01-02 12:00:00"; s.factorCount = 10; s.passedCount = 2; s.portfolio.ok = true; s.portfolio.totalReturn = 12.34;
                QpSnapshotDecision d = new QpSnapshotDecision(); d.factorId = "ret_20"; d.passed = true; s.factorDecisions.Add(d);
                QpSnapshotForward fwd = new QpSnapshotForward(); fwd.hasData = false; fwd.gatePassed = false; s.forward = fwd;
                string json = Api.Serialize(s);
                QpResearchSnapshot back = Api.Deserialize<QpResearchSnapshot>(json);
                bool ok = back != null && back.schemaVersion == "qp.research.v1" && back.factorDecisions.Count == 1 && back.factorDecisions[0].factorId == "ret_20"
                    && back.portfolio.ok && Math.Abs(back.portfolio.totalReturn - 12.34) < 1e-9 && !back.forward.gatePassed;
                string clean = Api.Serialize(QpResearchV44Service.SanitizeForJson(s));
                bool strictJson = clean.IndexOf("NaN", StringComparison.Ordinal) < 0 && clean.IndexOf("Infinity", StringComparison.Ordinal) < 0 && clean.IndexOf("null", StringComparison.Ordinal) >= 0;
                Dictionary<string, object> cleanDict = Api.Deserialize<Dictionary<string, object>>(clean);
                bool nullMissing = strictJson && cleanDict != null && cleanDict.ContainsKey("pbo") && cleanDict["pbo"] == null;
                check("v44 research snapshot serialization", ok && nullMissing, "len=" + json.Length + " clean=" + clean.Length + " nullMissing=" + nullMissing);
            }
            catch (Exception ex) { check("v44 research snapshot serialization", false, ex.GetType().Name + ": " + ex.Message); }
        }
    }
}
