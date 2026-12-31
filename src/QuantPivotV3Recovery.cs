using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace QuantPivot
{
    // ======================= v3.0 small-capital gradual recovery plan =======================
    // Rule/position-sizing plan only. It does not pick or bind any specific fund,
    // does not place orders, and does not promise any return.

    class RecoveryConfig
    {
        public double startTotal { get; set; }
        public double targetTotal { get; set; }
        public string startedAt { get; set; }
        public double monthlyConservativePct { get; set; }
        public double monthlyBasePct { get; set; }
        public double monthlyAggressivePct { get; set; }
        public double stage1Pct { get; set; }
        public double stage2Pct { get; set; }
        public double stage3Pct { get; set; }
        public double stage2AtPct { get; set; }
        public double stage3AtPct { get; set; }
        public double perTradeRiskPct { get; set; }
        public double stopLossPct { get; set; }
        public double dailyLossLimitPct { get; set; }
        public double weeklyLossLimitPct { get; set; }
        public double monthlyLossLimitPct { get; set; }
        public double stageDrawdownLimitPct { get; set; }
        public int pauseAfterLosses { get; set; }
        public int pauseDays { get; set; }
        public int minHoldDays { get; set; }
        public bool enabled { get; set; }

        public RecoveryConfig()
        {
            startTotal = 0; targetTotal = 0; startedAt = "";
            monthlyConservativePct = 0.8;
            monthlyBasePct = 1.5;
            monthlyAggressivePct = 2.5;
            stage1Pct = 10.0;
            stage2Pct = 18.0;
            stage3Pct = 25.0;
            stage2AtPct = 10.0;
            stage3AtPct = 35.0;
            perTradeRiskPct = 0.75;
            stopLossPct = 4.5;
            dailyLossLimitPct = 2.0;
            weeklyLossLimitPct = 4.0;
            monthlyLossLimitPct = 8.0;
            stageDrawdownLimitPct = 6.0;
            pauseAfterLosses = 2;
            pauseDays = 5;
            minHoldDays = 7;
            enabled = true;
        }
    }

    class RecoveryPlan
    {
        public bool ok;
        public string status = "等待";
        public string tone = "warn";
        public string band = "";
        public string dataStatus = "";
        public bool hasShortSignal;
        public bool actionable;
        public double startTotal, targetTotal, currentTotal, cash, currentLoss, initialGap, gap;
        public double progressPct, needReturnPct;
        public int stage = 1;
        public double stagePct = 10.0;
        public double sleeveCap, perTradeRisk, stopLossPct, riskPositionCap, firstPositionCap, stopRiskAtFirstCap;
        public double monthlyBaseAmt, monthlyConservativeAmt, monthlyAggressiveAmt;
        public double monthlyConservativePct, monthlyBasePct, monthlyAggressivePct;
        public double stage2Pct, stage3Pct, stage2AtPct, stage3AtPct, stageDrawdownLimitPct;
        public double requiredSleeveMonthlyBasePct;
        public int monthsConservative, monthsBase, monthsAggressive;
        public List<string> reasons = new List<string>();
    }

    static class RecoveryService
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static string PlanPath
        {
            get { return Path.Combine(Store.DataRoot, "recovery", "plan.json"); }
        }

        public static void Normalize(RecoveryConfig c)
        {
            if (c == null) return;
            if (c.monthlyConservativePct <= 0) c.monthlyConservativePct = 0.8;
            if (c.monthlyBasePct <= 0) c.monthlyBasePct = 1.5;
            if (c.monthlyAggressivePct <= 0) c.monthlyAggressivePct = 2.5;
            if (c.stage1Pct <= 0) c.stage1Pct = 10.0;
            if (c.stage2Pct <= 0) c.stage2Pct = 18.0;
            if (c.stage3Pct <= 0) c.stage3Pct = 25.0;
            if (c.stage2AtPct <= 0) c.stage2AtPct = 10.0;
            if (c.stage3AtPct <= 0) c.stage3AtPct = 35.0;
            if (c.perTradeRiskPct <= 0) c.perTradeRiskPct = 0.75;
            if (c.stopLossPct <= 0) c.stopLossPct = 4.5;
            if (c.dailyLossLimitPct <= 0) c.dailyLossLimitPct = 2.0;
            if (c.weeklyLossLimitPct <= 0) c.weeklyLossLimitPct = 4.0;
            if (c.monthlyLossLimitPct <= 0) c.monthlyLossLimitPct = 8.0;
            if (c.stageDrawdownLimitPct <= 0) c.stageDrawdownLimitPct = 6.0;
            if (c.pauseAfterLosses <= 0) c.pauseAfterLosses = 2;
            if (c.pauseDays <= 0) c.pauseDays = 5;
            if (c.minHoldDays <= 0) c.minHoldDays = 7;
            if (c.startedAt == null) c.startedAt = "";
        }

        static RecoveryConfig FromCurrent(PortfolioState st, double cash)
        {
            RecoveryConfig c = new RecoveryConfig();
            double total = st == null ? 0 : st.TotalAmount;
            if (cash > 0) total += cash;
            double loss = st == null ? 0 : Math.Max(0, -st.TotalProfit);
            c.startTotal = Math.Round(total, 2);
            c.targetTotal = Math.Round(total + loss, 2);
            c.startedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", Inv);
            return c;
        }

        public static RecoveryConfig LoadOrInit(PortfolioState st, double cash)
        {
            RecoveryConfig c = null;
            try
            {
                if (File.Exists(PlanPath))
                    c = Api.Deserialize<RecoveryConfig>(File.ReadAllText(PlanPath, Encoding.UTF8));
            }
            catch { c = null; }
            if (c == null || c.startTotal <= 0 || c.targetTotal <= 0)
            {
                c = FromCurrent(st, cash);
                Save(c);
            }
            else Normalize(c);
            return c;
        }

        public static RecoveryConfig Reset(PortfolioState st, double cash)
        {
            RecoveryConfig c = FromCurrent(st, cash);
            Save(c);
            return c;
        }

        public static void Save(RecoveryConfig c)
        {
            try
            {
                Normalize(c);
                string dir = Path.GetDirectoryName(PlanPath);
                Directory.CreateDirectory(dir);
                string tmp = PlanPath + ".tmp";
                File.WriteAllText(tmp, Api.Serialize(c), new UTF8Encoding(false));
                if (File.Exists(PlanPath)) File.Delete(PlanPath);
                File.Move(tmp, PlanPath);
            }
            catch { }
        }

        static int MonthsToTarget(double current, double target, double monthlyRate)
        {
            if (current <= 0.01 || target <= current + 0.005) return 0;
            if (monthlyRate <= 0) return 999;
            double m = Math.Log(target / current) / Math.Log(1.0 + monthlyRate);
            if (double.IsNaN(m) || double.IsInfinity(m)) return 999;
            return Math.Max(1, Math.Min(999, (int)Math.Ceiling(m)));
        }

        public static RecoveryPlan Build(RecoveryConfig cfg, PortfolioState st, double cash, string band, string dataStatus, bool hasShortSignal, bool actionable)
        {
            if (cfg == null) cfg = new RecoveryConfig();
            Normalize(cfg);
            RecoveryPlan p = new RecoveryPlan();
            if (cash < 0) cash = 0;
            p.band = band ?? "";
            p.dataStatus = dataStatus ?? "";
            p.hasShortSignal = hasShortSignal;
            p.actionable = actionable;
            p.cash = Math.Round(cash, 2);
            p.currentTotal = Math.Round((st == null ? 0 : st.TotalAmount) + cash, 2);
            p.currentLoss = Math.Round(st == null ? 0 : Math.Max(0, -st.TotalProfit), 2);
            p.startTotal = cfg.startTotal;
            p.targetTotal = cfg.targetTotal;
            if (p.targetTotal < p.startTotal) p.targetTotal = p.startTotal;
            p.initialGap = Math.Max(0, p.targetTotal - p.startTotal);
            p.gap = Math.Max(0, p.targetTotal - p.currentTotal);
            if (p.initialGap <= 0.01) p.progressPct = 100.0;
            else p.progressPct = Math.Max(0.0, Math.Min(100.0, (p.currentTotal - p.startTotal) / p.initialGap * 100.0));
            p.needReturnPct = p.currentTotal > 0.01 ? Math.Max(0.0, (p.targetTotal / p.currentTotal - 1.0) * 100.0) : 0.0;

            double recoveredPct = p.initialGap <= 0.01 ? 100.0 : (p.currentTotal - p.startTotal) / p.initialGap * 100.0;
            if (recoveredPct >= cfg.stage3AtPct) p.stage = 3;
            else if (recoveredPct >= cfg.stage2AtPct) p.stage = 2;
            else p.stage = 1;
            p.stagePct = p.stage == 3 ? cfg.stage3Pct : (p.stage == 2 ? cfg.stage2Pct : cfg.stage1Pct);
            p.stage2Pct = cfg.stage2Pct; p.stage3Pct = cfg.stage3Pct;
            p.stage2AtPct = cfg.stage2AtPct; p.stage3AtPct = cfg.stage3AtPct;
            p.stageDrawdownLimitPct = cfg.stageDrawdownLimitPct;
            p.sleeveCap = Math.Round(Math.Min(p.cash, p.currentTotal * p.stagePct / 100.0), 2);
            p.perTradeRisk = Math.Round(p.currentTotal * cfg.perTradeRiskPct / 100.0, 2);
            p.stopLossPct = cfg.stopLossPct;
            p.riskPositionCap = Math.Round(cfg.stopLossPct > 0 ? p.perTradeRisk / (cfg.stopLossPct / 100.0) : 0, 2);
            p.firstPositionCap = Math.Round(Math.Min(p.sleeveCap, p.riskPositionCap), 2);
            p.stopRiskAtFirstCap = Math.Round(p.firstPositionCap * cfg.stopLossPct / 100.0, 2);
            p.monthlyConservativePct = cfg.monthlyConservativePct;
            p.monthlyBasePct = cfg.monthlyBasePct;
            p.monthlyAggressivePct = cfg.monthlyAggressivePct;
            p.monthlyConservativeAmt = Math.Round(p.currentTotal * cfg.monthlyConservativePct / 100.0, 2);
            p.monthlyBaseAmt = Math.Round(p.currentTotal * cfg.monthlyBasePct / 100.0, 2);
            p.monthlyAggressiveAmt = Math.Round(p.currentTotal * cfg.monthlyAggressivePct / 100.0, 2);
            p.monthsConservative = MonthsToTarget(p.currentTotal, p.targetTotal, cfg.monthlyConservativePct / 100.0);
            p.monthsBase = MonthsToTarget(p.currentTotal, p.targetTotal, cfg.monthlyBasePct / 100.0);
            p.monthsAggressive = MonthsToTarget(p.currentTotal, p.targetTotal, cfg.monthlyAggressivePct / 100.0);
            p.requiredSleeveMonthlyBasePct = cfg.stage3Pct > 0.01 ? cfg.monthlyBasePct / cfg.stage3Pct * 100.0 : 0;

            if (p.gap <= 0.01)
            {
                p.status = "已达成目标";
                p.tone = "ok";
            }
            else if (!cfg.enabled)
            {
                p.status = "已停用";
                p.tone = "muted";
                p.reasons.Add("回本计划已停用");
            }
            else
            {
                if (p.currentTotal <= 0.01) p.reasons.Add("总资产为 0，无法计算");
                if (!string.Equals(dataStatus, "PASS", StringComparison.OrdinalIgnoreCase)) p.reasons.Add("数据审计 " + (string.IsNullOrEmpty(dataStatus) ? "WAIT" : dataStatus) + "（未 PASS）");
                if (band == "防守") p.reasons.Add("档位 防守，禁止新开短线仓");
                if (!hasShortSignal) p.reasons.Add("暂无合格短线信号");
                if (p.cash <= 1.0) p.reasons.Add("可用现金不足");
                if (p.sleeveCap < 100.0) p.reasons.Add("阶段额度低于 ¥100");
                if (p.reasons.Count == 0 && !actionable) p.reasons.Add("当前不在可执行窗口");
                if (p.reasons.Count == 0) { p.status = "可执行计划"; p.tone = "ok"; }
                else { p.status = "等待"; p.tone = "warn"; }
            }
            p.ok = true;
            return p;
        }
    }
}
