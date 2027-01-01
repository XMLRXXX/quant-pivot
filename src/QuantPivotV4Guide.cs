using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace QuantPivot
{
    // ======================= v3.8 新手买卖指导（只解释并收紧现有操作单） =======================

    class GuideConfig
    {
        public int version { get; set; }
        public string preset { get; set; }            // stable=稳健优先
        public bool autoFollow { get; set; }          // 默认自动跟随今日指导（仅模拟盘）
        public int maxNewBuysPerDay { get; set; }     // 默认 1 笔新买
        public double maxRiskPerTradePct { get; set; } // 默认 0.5%（百分比数值 0.5）
        public string ruleVersion { get; set; }
        public string updatedAt { get; set; }

        public GuideConfig()
        {
            version = 1;
            preset = "stable";
            autoFollow = true;
            maxNewBuysPerDay = 1;
            maxRiskPerTradePct = 0.5;
            ruleVersion = "novice-stable-v1";
            updatedAt = "";
        }
    }

    static class GuideStore
    {
        public static string ConfigPath
        {
            get { return Path.Combine(PaperStore.PaperDir, "guide_config.json"); }
        }

        public static GuideConfig Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    GuideConfig c = Api.Deserialize<GuideConfig>(File.ReadAllText(ConfigPath, Encoding.UTF8));
                    if (c != null) return Normalize(c);
                }
            }
            catch { }
            GuideConfig d = new GuideConfig();
            try { Save(d); } catch { }
            return d;
        }

        public static GuideConfig Normalize(GuideConfig c)
        {
            if (c == null) c = new GuideConfig();
            if (string.IsNullOrEmpty(c.preset)) c.preset = "stable";
            if (c.maxNewBuysPerDay < 1) c.maxNewBuysPerDay = 1;
            if (c.maxNewBuysPerDay > 2) c.maxNewBuysPerDay = 2;
            if (c.maxRiskPerTradePct <= 0 || c.maxRiskPerTradePct > 0.5) c.maxRiskPerTradePct = 0.5;
            if (string.IsNullOrEmpty(c.ruleVersion)) c.ruleVersion = "novice-stable-v1";
            return c;
        }

        public static void Save(GuideConfig c)
        {
            c = Normalize(c);
            Directory.CreateDirectory(PaperStore.PaperDir);
            c.updatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            string tmp = ConfigPath + ".tmp";
            File.WriteAllText(tmp, Api.Serialize(c), new UTF8Encoding(false));
            if (File.Exists(ConfigPath)) File.Delete(ConfigPath);
            File.Move(tmp, ConfigPath);
        }
    }

    class GuideAction
    {
        public string side { get; set; }       // buy / sell
        public string code { get; set; }
        public string name { get; set; }
        public double amount { get; set; }
        public string reason { get; set; }
        public string riskNote { get; set; }
        public string orderId { get; set; }
        public string strategy { get; set; }
        public double riskPct { get; set; }
        public string actionTitle { get; set; } // 例如：分 3 天买 / 止损卖出

        public GuideAction()
        {
            side = ""; code = ""; name = ""; reason = ""; riskNote = ""; orderId = ""; strategy = ""; actionTitle = "";
        }
    }

    class GuideResult
    {
        public string date { get; set; }
        public string generatedAt { get; set; }
        public string light { get; set; }       // green / yellow / red
        public string lightLabel { get; set; }
        public string headline { get; set; }
        public string summary { get; set; }
        public string band { get; set; }
        public string dataStatus { get; set; }
        public bool actionable { get; set; }
        public bool hasPlan { get; set; }
        public string planFingerprint { get; set; }
        public string ruleVersion { get; set; }
        public string windowText { get; set; }
        public List<GuideAction> actions { get; set; }
        public int hiddenActions { get; set; }
        public List<string> steps { get; set; }
        public List<string> notices { get; set; }
        public string disclaimer { get; set; }

        public GuideResult()
        {
            date = ""; generatedAt = ""; light = "yellow"; lightLabel = "先观察"; headline = ""; summary = "";
            band = ""; dataStatus = ""; planFingerprint = ""; ruleVersion = "novice-stable-v1"; windowText = "";
            actions = new List<GuideAction>(); steps = new List<string>(); notices = new List<string>();
            disclaimer = "仅为规则辅助，不保证收益或胜率；不会自动下实盘单。";
        }
    }

    static class GuideEngine
    {
        public static string Fingerprint(PlanResult plan)
        {
            if (plan == null) return "";
            StringBuilder sb = new StringBuilder();
            sb.Append(plan.date).Append('|').Append(plan.band).Append('|').Append(plan.dataStatus).Append('|');
            sb.Append(plan.buyBudget.ToString("F2", CultureInfo.InvariantCulture)).Append('|').Append(plan.actionable ? "1" : "0").Append('|');
            if (plan.orders != null)
            {
                List<string> rows = new List<string>();
                foreach (PlanOrder o in plan.orders)
                {
                    if (o == null) continue;
                    rows.Add(o.id + ":" + o.code + ":" + o.side + ":" + o.amount.ToString("F2", CultureInfo.InvariantCulture) + ":" + o.status + ":" + (o.executable ? "1" : "0"));
                }
                rows.Sort(StringComparer.Ordinal);
                sb.Append(string.Join(";", rows.ToArray()));
            }
            byte[] hash;
            using (SHA1 sha = SHA1.Create()) hash = sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()));
            StringBuilder hex = new StringBuilder();
            for (int i = 0; i < hash.Length && i < 8; i++) hex.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
            return hex.ToString();
        }

        static string StrategyLabel(string s)
        {
            if (s == "trend") return "趋势";
            if (s == "reversal") return "反转";
            if (s == "value") return "价值";
            if (s == "core") return "核心";
            return "再平衡";
        }

        static GuideAction ToAction(PlanOrder o)
        {
            GuideAction a = new GuideAction();
            a.side = o.side; a.code = o.code; a.name = o.name; a.amount = (double)o.amount;
            a.orderId = o.id; a.strategy = StrategyLabel(o.strategyType);
            a.riskPct = o.riskPct;
            a.reason = string.IsNullOrEmpty(o.reason) ? "规则触发" : o.reason;
            if (o.side == "buy")
            {
                a.actionTitle = o.type == "short" ? "短线试仓买入" : "按目标仓位分批买入";
                string why = o.type == "short" ? "短线信号通过风控闸门" : "当前仓位低于目标权重，且满足再平衡带宽";
                a.reason = why + "；" + a.reason;
                a.riskNote = "失效：" + (string.IsNullOrEmpty(o.invalidationRule) ? "按操作单规则" : o.invalidationRule) + "；止盈：" + (string.IsNullOrEmpty(o.profitTargetRule) ? "按操作单规则" : o.profitTargetRule);
            }
            else
            {
                a.actionTitle = o.type == "short" ? "纪律卖出" : "再平衡减仓";
                a.riskNote = "卖出原因：" + a.reason + (string.IsNullOrEmpty(o.feeNote) ? "" : "；" + o.feeNote);
            }
            if (!string.IsNullOrEmpty(o.detail)) a.reason += "（" + o.detail + "）";
            return a;
        }

        public static GuideResult Build(PlanResult plan, GuideConfig cfg, DateTime now)
        {
            if (cfg == null) cfg = new GuideConfig();
            cfg = GuideStore.Normalize(cfg);
            GuideResult r = new GuideResult();
            r.date = plan != null && !string.IsNullOrEmpty(plan.date) ? plan.date : now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            r.generatedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            r.ruleVersion = cfg.ruleVersion;
            r.hasPlan = plan != null;
            r.planFingerprint = Fingerprint(plan);
            r.band = plan != null ? plan.band : "";
            r.dataStatus = plan != null && !string.IsNullOrEmpty(plan.dataStatus) ? plan.dataStatus : (plan != null && plan.ok ? "WAIT" : "FAIL");
            r.actionable = plan != null && plan.ok && plan.actionable;
            r.windowText = plan != null && !string.IsNullOrEmpty(plan.windowStatus) ? plan.windowStatus : (r.actionable ? "决策窗口" : "等待 14:30 后决策窗口");
            r.notices = plan != null && plan.notices != null ? new List<string>(plan.notices) : new List<string>();

            // 交易时段（独立于 plan.actionable 的提示）
            bool inWindow = r.actionable;
            if (plan == null)
            {
                r.light = "yellow"; r.lightLabel = "等待操作单";
                r.headline = "正在准备今日操作单";
                r.summary = "操作单生成后，这里会给出 1–3 个可以照着做的动作。";
            }
            else if (!plan.ok)
            {
                r.light = "red"; r.lightLabel = "暂不操作";
                r.headline = "今日操作单不可用";
                r.summary = "先不要下单：" + (string.IsNullOrEmpty(plan.error) ? "操作单计算失败，请重新计算或查看原因。" : plan.error);
            }
            else if (r.dataStatus == "FAIL")
            {
                r.light = "red"; r.lightLabel = "红灯 · 暂不操作";
                r.headline = "数据审计未通过，今天不买";
                string why = plan.dataReasons != null && plan.dataReasons.Count > 0 ? plan.dataReasons[0] : "行情/估值数据缺失或过期";
                r.summary = "原因：" + why + "。数据不完整时不出新买单；已有纪律卖单仍需按提示复核。";
            }
            else if (r.dataStatus != "PASS")
            {
                r.light = "yellow"; r.lightLabel = "黄灯 · 先观察";
                r.headline = "数据还未完全确认，今天只观察";
                string why = plan.dataReasons != null && plan.dataReasons.Count > 0 ? plan.dataReasons[0] : "数据状态为 " + r.dataStatus;
                r.summary = "原因：" + why + "。黄灯不生成新买单；等刷新后状态变为 PASS，再按动作执行。";
            }
            else if (!inWindow)
            {
                r.light = "yellow"; r.lightLabel = "黄灯 · 等待窗口";
                r.headline = "现在不是执行窗口，先看预演";
                r.summary = "场外基金以 15:00 为截止。当前「" + r.windowText + "」，14:30 后复核操作单；15:00 后自动顺延到下一交易日。";
            }
            else
            {
                r.light = "green"; r.lightLabel = "绿灯 · 可按单执行";
                r.headline = "数据通过，按纪律执行";
                r.summary = "今天只在 15:00 前操作。只做下面列出的动作，不需要额外加仓或补仓。";
            }

            // 只从现有 PlanResult 的可执行单中挑选，并执行稳健优先收紧规则
            List<GuideAction> sells = new List<GuideAction>();
            List<GuideAction> buys = new List<GuideAction>();
            if (plan != null && plan.ok && plan.orders != null)
            {
                int buyCount = 0;
                foreach (PlanOrder o in plan.orders)
                {
                    if (o == null || !o.executable || o.status != "ok" || o.amount <= 0) continue;
                    if (o.side != "buy" && o.side != "sell") continue;
                    if (o.side == "sell") { sells.Add(ToAction(o)); continue; }
                    // 稳健优先：黄/红灯或数据未 PASS 不出新买单；单笔风险 <= 0.5%；每天最多 1–2 笔新买
                    if (r.light != "green" || r.dataStatus != "PASS" || !r.actionable) continue;
                    if (o.riskPct > cfg.maxRiskPerTradePct + 1e-6) continue;
                    if (buyCount >= cfg.maxNewBuysPerDay) continue;
                    buys.Add(ToAction(o)); buyCount++;
                }
            }
            List<GuideAction> all = new List<GuideAction>();
            all.AddRange(sells);
            all.AddRange(buys);
            if (all.Count > 3) { r.hiddenActions = all.Count - 3; all.RemoveRange(3, all.Count - 3); }
            r.actions = all;

            // 四步说明（本地规则生成，不接大模型）
            string dataStep = plan == null ? "等待操作单生成后完成数据体检（账户、行情、估值与日历）。" : (r.dataStatus == "PASS" ? "数据体检通过：行情、估值与日历互相一致。" : (r.light == "red" ? "数据体检未通过：" + (plan.dataReasons != null && plan.dataReasons.Count > 0 ? plan.dataReasons[0] : "请刷新数据") : "数据体检未完全确认：" + r.dataStatus));
            r.steps.Add(dataStep);
            if (r.actions.Count == 0)
            {
                r.headline = r.light == "green" ? "数据通过，今天不需要操作" : r.headline;
                r.summary = r.light == "green" ? "规则没有触发新的可执行动作。不买、不补仓、不追涨，保持现有仓位就是今天的操作。" : r.summary;
                r.steps.Add("今日结论：" + r.headline + "。");
            }
            else
            {
                r.steps.Add("今日结论：" + r.actions.Count + " 个动作（" + (sells.Count > 0 && buys.Count > 0 ? "先卖后买" : (sells.Count > 0 ? "先处理卖出" : "只做买入")) + "）。");
            }
            string pay = r.actions.Count == 0 ? "打开支付宝 → 基金/持仓，不需要提交新单；不要因为手痒临时加仓。" : "打开支付宝 → 基金（买）或持仓（卖）→ 搜索代码/名称 → 输入下列金额 → 15:00 前提交。";
            r.steps.Add(pay);
            r.steps.Add("提交后回到枢机「操作」勾选已核对并点「已执行」；也可以先在「模拟盘」里用模拟单验证，再决定实盘是否照做。");

            if (plan != null && plan.buyBudget > 0 && r.light == "green")
                r.summary += " 今日买入预算上限 ¥" + plan.buyBudget.ToString("N2", CultureInfo.InvariantCulture) + "。";
            return r;
        }
    }

    static class GuideExplain
    {
        public static string ForOrder(PlanOrder o, PlanResult plan)
        {
            if (o == null) return "没有找到这笔订单。";
            StringBuilder sb = new StringBuilder();
            string side = o.side == "buy" ? "买入" : "卖出";
            sb.AppendLine("一句话：这是一笔「" + side + "」动作，金额 ¥" + o.amount.ToString("N2", CultureInfo.InvariantCulture) + "。");
            sb.AppendLine("");
            sb.AppendLine("1. 为什么要做？");
            sb.AppendLine("   " + (string.IsNullOrEmpty(o.reason) ? "规则触发" : o.reason));
            if (!string.IsNullOrEmpty(o.detail)) sb.AppendLine("   补充：" + o.detail);
            sb.AppendLine("");
            sb.AppendLine("2. 金额和仓位怎么来的？");
            sb.AppendLine("   当前仓位 " + o.currentWeight.ToString("F1", CultureInfo.InvariantCulture) + "% → 目标仓位 " + o.targetWeight.ToString("F1", CultureInfo.InvariantCulture) + "%。");
            if (o.currentAmount > 0 || o.targetAmount > 0)
                sb.AppendLine("   当前金额约 ¥" + o.currentAmount.ToString("N2", CultureInfo.InvariantCulture) + "，目标金额约 ¥" + o.targetAmount.ToString("N2", CultureInfo.InvariantCulture) + "。");
            if (o.riskAmount > 0)
                sb.AppendLine("   单笔最大风险约 ¥" + o.riskAmount.ToString("N2", CultureInfo.InvariantCulture) + "（占总资产 " + o.riskPct.ToString("F2", CultureInfo.InvariantCulture) + "%）：即使触发止损，预计只亏这一小块。");
            else
                sb.AppendLine("   这笔动作不是新开试探仓，不额外占用短线风险预算。");
            sb.AppendLine("   预估费用约 ¥" + o.feeAmount.ToString("F2", CultureInfo.InvariantCulture) + (string.IsNullOrEmpty(o.feeNote) ? "" : "（" + o.feeNote + "）") + "。");
            sb.AppendLine("");
            sb.AppendLine("3. 做错了怎么退出？");
            sb.AppendLine("   失效条件：" + (string.IsNullOrEmpty(o.invalidationRule) ? "按操作单规则执行" : o.invalidationRule));
            sb.AppendLine("   止盈规则：" + (string.IsNullOrEmpty(o.profitTargetRule) ? "按操作单规则执行" : o.profitTargetRule));
            if (o.side == "buy") sb.AppendLine("   纪律：不补仓摊平，不因为下跌临时加码。");
            sb.AppendLine("");
            sb.AppendLine("4. 在支付宝怎么照着做？");
            if (o.side == "buy")
                sb.AppendLine("   基金 → 搜索 " + o.code + "（" + o.name + "）→ 买入 → 输入 ¥" + o.amount.ToString("F2", CultureInfo.InvariantCulture) + " → 交易日 15:00 前提交。");
            else
                sb.AppendLine("   理财/基金 → 持仓 → " + o.name + "（" + o.code + "）→ 卖出 → 输入金额 ¥" + o.amount.ToString("F2", CultureInfo.InvariantCulture) + " → 交易日 15:00 前提交。");
            sb.AppendLine("   15:00 后提交按下一交易日净值处理；周末和节假日顺延。");
            sb.AppendLine("");
            sb.AppendLine("5. 提醒");
            sb.AppendLine("   只在操作单状态为可执行时照做；如果数据审计变成红灯/黄灯，先暂停新买单。");
            sb.AppendLine("   这只是规则解释，不保证收益或胜率，也不会替你自动下单。");
            return sb.ToString();
        }
    }
}
