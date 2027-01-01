using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace QuantPivot
{
    // ======================= v4.2 第一批：订单 / 推荐证据卡 3.0 =======================
    // 只读聚合：操作单 + 行情质量 + 双源核验 + 因子快照 + 公告/限购 + 闸门记录 + 现金/目标 + 失效/止盈。
    // 证据卡不生成信号、不改 plan.json、不绕过 QpDataGate / QpRiskGate / QpFeeGuard。

    class QpEvidenceCard
    {
        public string schemaVersion = "qp.evidence.v42";
        public string cardId = "";
        public string generatedAt = "";
        public string tradeDate = "";
        public string orderId = "";
        public string code = "";
        public string name = "";
        public string side = "";
        public string type = "";
        public double amount;
        public string status = "";
        public bool executable;
        public string gate = "";
        public string blockReason = "";
        public string strategyType = "";
        public string stopKind = "";
        public double riskAmount;
        public double riskPct = double.NaN;
        public double confidence = double.NaN;
        public double targetWeight = double.NaN;
        public double currentWeight = double.NaN;
        public double targetAmount = double.NaN;
        public double currentAmount = double.NaN;
        public double targetCash = double.NaN;
        public double cashRatio = double.NaN;
        public double buyBudget = double.NaN;
        public int batchDay, batchDays;
        public string batchNote = "";
        public string invalidationRule = "";
        public string profitTargetRule = "";
        public string reason = "";
        public string dataStatus = "";
        public string dataReasons = "";
        public string qualityLevel = "";
        public int qualityScore = -1;
        public string qualitySummary = "";
        public string qualitySource = "";
        public string snapshots = "";
        public string planFingerprint = "";
        public string inputSha256 = "";
        public string factorSnapshot = "";
        public string crossCheck = "";
        public string tushareNav = "";
        public List<string> announcements = new List<string>();
        public List<string> gateRecord = new List<string>();
        public List<string> riskItems = new List<string>();
        public List<string> missingItems = new List<string>();
        public List<string> sourceStates = new List<string>();
        public bool evidenceComplete = false;
        public bool riskBlocking = false;
        public string verdict = "";
    }

    class QpEvidenceLatestDoc
    {
        public string schemaVersion = "qp.evidence.latest.v1";
        public string generatedAt = "";
        public string tradeDate = "";
        public List<QpEvidenceCard> cards = new List<QpEvidenceCard>();
    }

    class QpRecommendEvidence
    {
        public string code = "";
        public string name = "";
        public string horizon = "";
        public double score = double.NaN;
        public string action = "";
        public double nav = double.NaN;
        public string navDate = "";
        public string purchaseStatus = "";
        public string reason = "";
        public string riskNote = "";
        public string updatedAt = "";
        public string inputSha256 = "";
        public string qualityLevel = "";
        public int qualityScore = -1;
        public string verdict = "";
    }

    class QpRecommendEvidenceDoc
    {
        public string schemaVersion = "qp.recommend.evidence.v1";
        public string generatedAt = "";
        public string tradeDate = "";
        public string note = "";
        public List<QpRecommendEvidence> items = new List<QpRecommendEvidence>();
    }

    static class QpEvidenceService
    {
        public static string Dir { get { return Path.Combine(Store.DataRoot, "evidence"); } }
        public static string CardsDir { get { return Path.Combine(Dir, "cards"); } }
        public static string LatestPath { get { return Path.Combine(Dir, "latest.json"); } }

        static string SafeJson(object o)
        {
            string json = Api.Serialize(o);
            return Regex.Replace(json, @"(?<=[:,\[])\s*(?:NaN|-?Infinity)(?=\s*[,}\]])", "null");
        }

        static void WriteAtomic(string path, string content)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, content, new UTF8Encoding(false));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch { }
        }

        static string D(double v, int digits)
        {
            return double.IsNaN(v) || double.IsInfinity(v) ? "—" : v.ToString("F" + digits, CultureInfo.InvariantCulture);
        }

        static string Pct(double v, int digits)
        {
            return double.IsNaN(v) || double.IsInfinity(v) ? "—" : (v * 100.0).ToString("F" + digits, CultureInfo.InvariantCulture) + "%";
        }

        static string Clean(string s)
        {
            return (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
        }

        static string SafeId(string s)
        {
            string x = Regex.Replace(s ?? "", @"[^A-Za-z0-9_\-]+", "_");
            if (x.Length > 80) x = x.Substring(0, 80);
            if (x.Length == 0) x = "order";
            return x + "_" + QpSnapshotDigestService.Sha256(s ?? "").Substring(0, 8);
        }

        public static string PlanFingerprint(PlanResult plan)
        {
            if (plan == null) return "";
            StringBuilder b = new StringBuilder();
            b.AppendLine("rule=" + (plan.ruleVersion ?? ""));
            b.AppendLine("date=" + (plan.date ?? ""));
            b.AppendLine("generatedAt=" + (plan.generatedAt ?? ""));
            b.AppendLine("band=" + (plan.band ?? "") + ";data=" + (plan.dataStatus ?? "") + ";actionable=" + (plan.actionable ? "1" : "0"));
            b.AppendLine("cash=" + D(plan.cash, 2) + ";budget=" + D(plan.buyBudget, 2) + ";cashRatio=" + D(plan.cashRatio, 4) + ";targetCash=" + D(plan.targetCash, 2));
            if (plan.orders != null)
                foreach (PlanOrder o in plan.orders)
                    if (o != null) b.AppendLine("O|" + (o.id ?? "") + "|" + (o.code ?? "") + "|" + (o.side ?? "") + "|" + o.amount.ToString("F2", CultureInfo.InvariantCulture) + "|" + (o.status ?? "") + "|" + (o.gate ?? "") + "|" + (o.executable ? "1" : "0"));
            if (plan.blockedOrders != null)
                foreach (PlanOrder o in plan.blockedOrders)
                    if (o != null) b.AppendLine("B|" + (o.code ?? "") + "|" + (o.side ?? "") + "|" + (o.gate ?? "") + "|" + (o.blockReason ?? ""));
            return QpSnapshotDigestService.Sha256(b.ToString());
        }

        static string FactorSnapshotText()
        {
            try
            {
                string path = Path.Combine(Path.Combine(Store.DataRoot, "factors"), "daily", "latest.json");
                if (!File.Exists(path)) return "未生成（可选：因子日快照缺失）";
                string txt = File.ReadAllText(path, Encoding.UTF8);
                QpFactorDailySnapshot fs = Api.Deserialize<QpFactorDailySnapshot>(txt);
                if (fs == null) return "读取失败（可选：因子日快照）";
                return "日期 " + (string.IsNullOrEmpty(fs.date) ? "—" : fs.date) + " · 来源 " + (string.IsNullOrEmpty(fs.source) ? "—" : fs.source)
                    + " · 标的 " + fs.symbols + " · 行 " + (fs.rows == null ? 0 : fs.rows.Count) + " · SHA256 " + QpSnapshotDigestService.Short(QpSnapshotDigestService.Sha256(txt));
            }
            catch { return "读取失败（可选：因子日快照）"; }
        }

        static string FundExtraText(PortfolioFund f)
        {
            if (f == null) return "无基金档案";
            List<string> p = new List<string>();
            if (f.purchasePaused) p.Add("暂停申购");
            if (f.redeemPaused) p.Add("暂停赎回");
            if (f.exchangeTraded) p.Add("场内ETF");
            if (f.annLimit) p.Add("限购");
            if (!string.IsNullOrEmpty(f.annTitle)) p.Add("公告：" + Clean(f.annTitle) + (string.IsNullOrEmpty(f.annDate) ? "" : "（" + f.annDate + "）"));
            else if (!string.IsNullOrEmpty(f.annNote)) p.Add("公告：" + Clean(f.annNote));
            if (!string.IsNullOrEmpty(f.giantRedemptionDate)) p.Add("巨额赎回日：" + f.giantRedemptionDate);
            if (!string.IsNullOrEmpty(f.feeSourceNote)) p.Add("费率：" + Clean(f.feeSourceNote));
            return p.Count == 0 ? "无限购/暂停公告记录" : string.Join("；", p.ToArray());
        }

        public static QpEvidenceCard BuildCard(PlanOrder o, PlanResult plan, AppConfig cfg, QuoteSnapshot snap, PortfolioState st, PortfolioData pf, PlanConfig pcfg, DateTime now)
        {
            QpEvidenceCard c = new QpEvidenceCard();
            c.generatedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            c.tradeDate = plan != null && !string.IsNullOrEmpty(plan.date) ? plan.date : (snap != null ? (snap.tradeDate ?? "") : "");
            if (o == null) { c.verdict = "无操作单，无法生成证据卡"; return c; }
            c.orderId = o.id ?? ""; c.code = o.code ?? ""; c.name = o.name ?? "";
            c.side = o.side ?? ""; c.type = o.type ?? ""; c.amount = (double)o.amount;
            c.status = o.status ?? ""; c.executable = o.executable; c.gate = o.gate ?? ""; c.blockReason = o.blockReason ?? "";
            c.strategyType = o.strategyType ?? ""; c.stopKind = o.stopKind ?? "";
            c.riskAmount = o.riskAmount; c.riskPct = o.riskPct; c.confidence = o.confidence;
            c.targetWeight = o.targetWeight; c.currentWeight = o.currentWeight; c.targetAmount = o.targetAmount; c.currentAmount = o.currentAmount;
            c.invalidationRule = o.invalidationRule ?? ""; c.profitTargetRule = o.profitTargetRule ?? "";
            c.reason = o.reason ?? ""; c.batchNote = o.batchNote ?? "";
            if (plan != null)
            {
                c.targetCash = plan.targetCash; c.cashRatio = plan.cashRatio; c.buyBudget = plan.buyBudget;
                c.batchDay = plan.batchDay; c.batchDays = plan.batchDays;
                c.dataStatus = plan.dataStatus ?? ""; c.dataReasons = plan.dataReasons == null ? "" : string.Join("；", plan.dataReasons.ToArray());
            }
            c.cardId = c.tradeDate + "-" + SafeId(c.orderId);

            bool criticalMissing = false;
            if (snap == null)
            {
                c.missingItems.Add("行情快照缺失");
                criticalMissing = true;
            }
            else
            {
                c.qualitySource = string.IsNullOrEmpty(snap.sourceSummary) ? (snap.snapshotSource ?? "") : snap.sourceSummary;
                if (snap.quality == null)
                {
                    c.missingItems.Add("数据质量报告缺失（旧版快照）");
                    criticalMissing = true;
                }
                else
                {
                    c.qualityLevel = snap.quality.level; c.qualityScore = snap.quality.score; c.qualitySummary = snap.quality.summary ?? "";
                    if (snap.quality.level != "PASS")
                        c.riskItems.Add("数据质量 " + snap.quality.level + "（" + snap.quality.score + " 分）：" + Clean(snap.quality.summary));
                    QpSnapshotDigestSet ds = QpSnapshotDigestService.Build(snap, now);
                    List<string> parts = new List<string>();
                    bool anySha = false;
                    foreach (QpSnapshotDigest d in ds.items)
                    {
                        if (d == null) continue;
                        if (!string.IsNullOrEmpty(d.sha256)) anySha = true;
                        parts.Add(d.dataset + "：" + d.rows + " 行/SHA " + QpSnapshotDigestService.Short(d.sha256));
                    }
                    c.snapshots = string.Join("；", parts.ToArray());
                    if (!anySha || ds.items.Count < 4)
                    {
                        c.missingItems.Add("数据快照 SHA-256 指纹不完整");
                        criticalMissing = true;
                    }
                    c.inputSha256 = QpSnapshotDigestService.Sha256(c.snapshots ?? "");
                }
                if (snap.dataSources != null)
                {
                    foreach (QpSourceTrace tr in snap.dataSources)
                    {
                        if (tr == null) continue;
                        c.sourceStates.Add(tr.metric + "：" + tr.primary + " → " + tr.used + " · " + tr.status + (tr.fallback ? "（降级）" : ""));
                    }
                }
            }
            if (plan == null)
            {
                c.missingItems.Add("操作单快照缺失");
                criticalMissing = true;
            }
            else
            {
                c.planFingerprint = PlanFingerprint(plan);
                if (string.IsNullOrEmpty(c.planFingerprint)) { c.missingItems.Add("操作单指纹缺失"); criticalMissing = true; }
            }
            if (!string.IsNullOrEmpty(c.dataStatus) && c.dataStatus != "PASS")
                c.riskItems.Add("数据审计 " + c.dataStatus + (string.IsNullOrEmpty(c.dataReasons) ? "" : "：" + c.dataReasons));

            // 双源核验
            QpCrossCheckReport xr = null;
            try { xr = QpCrossCheckService.LoadLatest(); } catch { }
            if (xr == null || xr.items == null || xr.items.Count == 0)
            {
                c.crossCheck = "尚未核验（不阻断；证据项未核验）";
            }
            else
            {
                bool fresh = QpCrossCheckService.IsFresh(xr, now);
                c.crossCheck = xr.SummaryText() + (fresh ? "" : "（报告已过期）") + " · 生成 " + (string.IsNullOrEmpty(xr.generatedAt) ? "—" : xr.generatedAt);
                string reason;
                if (QpCrossCheckService.IsFreshWarn(xr, now, out reason))
                {
                    c.riskItems.Add(reason);
                    c.riskBlocking = true;
                }
            }

            // 第三净值核验
            QpTushareVerifyReport tv = null;
            try { tv = QpTushareFundService.LoadLatest(); } catch { }
            if (tv == null) c.tushareNav = "尚未运行（未配置 Token 时自动跳过，不阻断）";
            else
            {
                c.tushareNav = (string.IsNullOrEmpty(tv.summary) ? tv.status : tv.summary);
                if (tv.items != null)
                {
                    foreach (QpTushareNavCheck x in tv.items)
                    {
                        if (x == null || x.code != c.code || x.status != "WARN") continue;
                        c.riskItems.Add("第三净值差异：" + x.note);
                        c.riskBlocking = true;
                    }
                }
            }
            c.tushareNav += "；" + QpTushareFundService.PortfolioDetailText();

            // 因子快照
            c.factorSnapshot = FactorSnapshotText();
            if (c.factorSnapshot.StartsWith("未生成", StringComparison.Ordinal) || c.factorSnapshot.StartsWith("读取失败", StringComparison.Ordinal))
                c.missingItems.Add("因子日快照缺失（可选，不单独阻断）");

            // 基金公告 / 限购 / 暂停
            PortfolioFund f = pf == null ? null : PortfolioStore.FindFund(pf, c.code);
            c.announcements.Add(FundExtraText(f));
            if (f != null)
            {
                if (c.side == "buy" && (f.purchasePaused || f.annLimit))
                {
                    c.riskItems.Add("基金申购受限：" + (f.purchasePaused ? "暂停申购" : "限购") + (string.IsNullOrEmpty(f.annDate) ? "" : "（" + f.annDate + "）"));
                    c.riskBlocking = true;
                }
                if (c.side == "sell" && f.redeemPaused)
                {
                    c.riskItems.Add("基金暂停赎回");
                    c.riskBlocking = true;
                }
            }

            // 闸门记录
            c.gateRecord.Add("订单状态 " + (string.IsNullOrEmpty(c.status) ? "—" : c.status) + "；executable=" + (c.executable ? "true" : "false") + "；gate=" + (string.IsNullOrEmpty(c.gate) ? "无" : c.gate));
            if (!string.IsNullOrEmpty(c.blockReason)) c.gateRecord.Add("闸门原因：" + Clean(c.blockReason));
            c.gateRecord.Add("数据审计 " + (string.IsNullOrEmpty(c.dataStatus) ? "—" : c.dataStatus) + "；plan.actionable=" + (plan != null && plan.actionable ? "true" : "false"));
            c.gateRecord.Add("质量等级 " + (string.IsNullOrEmpty(c.qualityLevel) ? "—" : c.qualityLevel) + "；allowBuy=" + (snap != null && snap.quality != null && snap.quality.allowBuyExecutable ? "true" : "false") + "；allowSell=" + (snap != null && snap.quality != null && snap.quality.allowSellExecutable ? "true" : "false"));

            // 目标与现金
            if (plan != null)
            {
                c.gateRecord.Add("目标权重 " + Pct(c.targetWeight, 2) + " / 当前 " + Pct(c.currentWeight, 2) + "；目标金额 ¥" + D(c.targetAmount, 2) + " / 当前 ¥" + D(c.currentAmount, 2));
                c.gateRecord.Add("现金比例 " + Pct(plan.cashRatio, 1) + "（" + (plan.cashMode == "auto" ? "自动" : "自定义") + "）；目标现金 ¥" + D(plan.targetCash, 2) + "；当日买入预算 ¥" + D(plan.buyBudget, 2) + "；分批 " + plan.batchDay + "/" + plan.batchDays);
            }

            // 风险项补充
            if (!o.executable || o.status != "ok") c.riskBlocking = true;
            if (plan != null && !plan.actionable) c.riskBlocking = true;
            if (snap != null && snap.quality != null && snap.quality.level != "PASS") c.riskBlocking = true;
            if (!string.IsNullOrEmpty(c.gate)) c.riskBlocking = true;
            if (c.invalidationRule.Length == 0) c.missingItems.Add("失效条件为空");
            if (c.profitTargetRule.Length == 0) c.missingItems.Add("止盈规则为空");

            c.evidenceComplete = !criticalMissing;
            if (!c.evidenceComplete)
                c.verdict = "证据不全，不建议执行（仅解释；不绕过闸门）";
            else if (!o.executable || o.status != "ok" || !string.IsNullOrEmpty(c.gate))
                c.verdict = "未通过闸门，不可执行（" + (string.IsNullOrEmpty(c.gate) ? c.status : c.gate) + "）";
            else if (c.riskBlocking)
                c.verdict = "证据显示风险/冲突，不建议执行（仅解释；不绕过闸门）";
            else if (plan != null && plan.actionable)
                c.verdict = "证据齐全，闸门已放行；仅按操作单人工执行（不自动交易）";
            else
                c.verdict = "证据齐全，但操作单不可执行，不建议执行";
            return c;
        }

        public static string BuildText(string baseGuide, QpEvidenceCard c)
        {
            StringBuilder b = new StringBuilder();
            if (!string.IsNullOrEmpty(baseGuide)) { b.AppendLine(baseGuide.TrimEnd()); b.AppendLine(); }
            b.AppendLine("━━━━━━━━━━━━━━━━━━━━");
            b.AppendLine("订单证据卡 3.0（v4.2） · 只读解释");
            if (c == null) { b.AppendLine("无证据卡"); return b.ToString(); }
            b.AppendLine("卡片：" + c.cardId + "　生成：" + c.generatedAt);
            b.AppendLine("结论：" + c.verdict);
            b.AppendLine("证据完整：" + (c.evidenceComplete ? "是" : "否") + "　风险阻断：" + (c.riskBlocking ? "是" : "否"));
            b.AppendLine("操作单：" + c.code + " " + c.name + " · " + (c.side == "buy" ? "买入" : "卖出") + " ¥" + c.amount.ToString("N2", CultureInfo.InvariantCulture) + " · 状态 " + c.status + (c.executable ? " · 可执行" : " · 不可执行"));
            b.AppendLine();
            b.AppendLine("【一、行情与数据质量】");
            b.AppendLine("  质量：" + (string.IsNullOrEmpty(c.qualityLevel) ? "无报告" : (c.qualityLevel + " · " + c.qualityScore + " 分")) + " · 审计 " + (string.IsNullOrEmpty(c.dataStatus) ? "—" : c.dataStatus));
            b.AppendLine("  摘要：" + (string.IsNullOrEmpty(c.qualitySummary) ? "—" : c.qualitySummary));
            b.AppendLine("  数据源：" + (string.IsNullOrEmpty(c.qualitySource) ? "—" : c.qualitySource));
            b.AppendLine("  快照指纹：" + (string.IsNullOrEmpty(c.snapshots) ? "缺失" : c.snapshots));
            b.AppendLine("  输入摘要 SHA-256：" + (string.IsNullOrEmpty(c.inputSha256) ? "—" : c.inputSha256));
            b.AppendLine();
            b.AppendLine("【二、核验与证据项】");
            b.AppendLine("  双源核验：" + c.crossCheck);
            b.AppendLine("  第三净值：" + c.tushareNav);
            b.AppendLine("  因子快照：" + c.factorSnapshot);
            b.AppendLine("  公告/限购：" + string.Join("｜", c.announcements.ToArray()));
            b.AppendLine();
            b.AppendLine("【三、闸门记录与目标/现金】");
            foreach (string s in c.gateRecord) b.AppendLine("  · " + s);
            b.AppendLine("  失效条件：" + (string.IsNullOrEmpty(c.invalidationRule) ? "—" : c.invalidationRule));
            b.AppendLine("  止盈纪律：" + (string.IsNullOrEmpty(c.profitTargetRule) ? "—" : c.profitTargetRule));
            b.AppendLine("  策略/规则版本：plan.ruleVersion=" + (c.planFingerprint.Length >= 12 ? c.planFingerprint.Substring(0, 12) : c.planFingerprint) + "（计划指纹）");
            if (c.riskItems.Count > 0)
            {
                b.AppendLine();
                b.AppendLine("【四、风险项】");
                foreach (string s in c.riskItems) b.AppendLine("  · " + s);
            }
            if (c.missingItems.Count > 0)
            {
                b.AppendLine();
                b.AppendLine("【五、缺失项】");
                foreach (string s in c.missingItems) b.AppendLine("  · " + s);
            }
            b.AppendLine();
            b.AppendLine("说明：证据卡只汇总当时可见证据，不改变闸门、规则权重、操作单与真实账本；证据不全或存在阻断风险时只提示不建议执行，不自动交易。");
            return b.ToString();
        }

        public static void SaveCards(List<QpEvidenceCard> cards)
        {
            try
            {
                if (cards == null || cards.Count == 0) return;
                Directory.CreateDirectory(CardsDir);
                QpEvidenceLatestDoc doc = new QpEvidenceLatestDoc();
                doc.generatedAt = cards[0].generatedAt;
                doc.tradeDate = cards[0].tradeDate;
                foreach (QpEvidenceCard c in cards)
                {
                    if (c == null) continue;
                    doc.cards.Add(c);
                    string dir = Path.Combine(CardsDir, string.IsNullOrEmpty(c.tradeDate) ? "unknown" : c.tradeDate);
                    WriteAtomic(Path.Combine(dir, c.cardId + ".json"), SafeJson(c));
                }
                WriteAtomic(LatestPath, SafeJson(doc));
            }
            catch { }
        }

        public static QpEvidenceLatestDoc LoadLatest()
        {
            try
            {
                if (!File.Exists(LatestPath)) return null;
                return Api.Deserialize<QpEvidenceLatestDoc>(File.ReadAllText(LatestPath, Encoding.UTF8));
            }
            catch { return null; }
        }

        public static string ExplainOrder(PlanOrder o, PlanResult plan, AppConfig cfg, QuoteSnapshot snap, PortfolioState st, PortfolioData pf, PlanConfig pcfg, bool persist)
        {
            DateTime now = DateTime.Now;
            QpEvidenceCard c = BuildCard(o, plan, cfg, snap, st, pf, pcfg, now);
            if (persist)
            {
                try
                {
                    QpSnapshotDigestSet ds = QpSnapshotDigestService.Build(snap, now);
                    if (ds != null && ds.items.Count > 0) QpSnapshotDigestService.SaveLatest(ds);
                }
                catch { }
                SaveCards(new List<QpEvidenceCard>() { c });
            }
            string guide = "";
            try { guide = GuideExplain.ForOrder(o, plan); } catch { }
            return BuildText(guide, c);
        }

        public static List<QpEvidenceCard> BuildTodayCards(PlanResult plan, AppConfig cfg, QuoteSnapshot snap, PortfolioState st, PortfolioData pf, PlanConfig pcfg, DateTime now, bool save)
        {
            List<QpEvidenceCard> cards = new List<QpEvidenceCard>();
            if (plan == null || plan.orders == null) return cards;
            foreach (PlanOrder o in plan.orders)
            {
                if (o == null) continue;
                cards.Add(BuildCard(o, plan, cfg, snap, st, pf, pcfg, now));
            }
            if (save && cards.Count > 0)
            {
                safeSave(d => QpSnapshotDigestService.SaveLatest(d), snap, now);
                SaveCards(cards);
            }
            return cards;
        }

        public static QpRecommendEvidenceDoc BuildRecommendEvidence(QuoteSnapshot snap, DateTime now, bool save)
        {
            QpRecommendEvidenceDoc doc = new QpRecommendEvidenceDoc();
            doc.generatedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            doc.tradeDate = snap != null && !string.IsNullOrEmpty(snap.tradeDate) ? snap.tradeDate : "";
            QpRecommendResult rec = null;
            try { rec = QpRecommendService.LoadCache(); } catch { }
            if (rec == null || rec.items == null || rec.items.Count == 0)
            {
                doc.note = "无推荐缓存（data\\recommend\\latest.json 不存在或为空）；不生成推荐证据，仅提示先刷新推荐";
                if (save) SaveRecommend(doc);
                return doc;
            }
            string qLevel = snap != null && snap.quality != null ? snap.quality.level : "";
            int qScore = snap != null && snap.quality != null ? snap.quality.score : -1;
            string snaps = "";
            if (snap != null)
            {
                QpSnapshotDigestSet ds = QpSnapshotDigestService.Build(snap, now);
                List<string> parts = new List<string>();
                foreach (QpSnapshotDigest d in ds.items) if (d != null) parts.Add(d.dataset + ":" + d.rows + ":" + d.sha256);
                snaps = string.Join("|", parts.ToArray());
            }
            string inputHash = QpSnapshotDigestService.Sha256((doc.tradeDate ?? "") + "|" + snaps);
            List<QpRecommendItem> picks = new List<QpRecommendItem>(rec.items);
            picks.Sort(delegate(QpRecommendItem a, QpRecommendItem b) { return (b == null ? 0 : b.score).CompareTo(a == null ? 0 : a.score); });
            int take = Math.Min(12, picks.Count);
            for (int i = 0; i < take; i++)
            {
                QpRecommendItem it = picks[i];
                if (it == null) continue;
                QpRecommendEvidence e = new QpRecommendEvidence();
                e.code = it.code ?? ""; e.name = it.name ?? ""; e.horizon = it.horizon ?? ""; e.score = it.score; e.action = it.action ?? "";
                e.nav = it.nav; e.navDate = it.navDate ?? ""; e.purchaseStatus = it.purchaseStatus ?? "";
                e.reason = it.reason ?? ""; e.riskNote = it.riskNote ?? ""; e.updatedAt = string.IsNullOrEmpty(it.updatedAt) ? (rec.updatedAt ?? "") : it.updatedAt;
                e.inputSha256 = inputHash; e.qualityLevel = qLevel; e.qualityScore = qScore;
                bool positive = e.action == "关注" || e.action == "长线配置";
                if (qLevel == "PASS" && positive) e.verdict = "研究观察；非操作单、不进闸门，需人工核验";
                else if (qLevel != "PASS") e.verdict = "数据质量非 PASS（" + (string.IsNullOrEmpty(qLevel) ? "无报告" : qLevel + " " + qScore) + "）：仅参考，不建议据此操作";
                else e.verdict = "动作「" + (string.IsNullOrEmpty(e.action) ? "—" : e.action) + "」：仅观察";
                doc.items.Add(e);
            }
            doc.note = "推荐证据来自 data\\recommend\\latest.json（" + (string.IsNullOrEmpty(rec.updatedAt) ? "时间未知" : rec.updatedAt) + "，共 " + picks.Count + " 项，列前 " + take + " 项）；只读研究，不生成操作单、不进入闸门、不自动交易。";
            if (save) SaveRecommend(doc);
            return doc;
        }

        static void SaveRecommend(QpRecommendEvidenceDoc doc)
        {
            try { WriteAtomic(Path.Combine(Dir, "recommend-latest.json"), SafeJson(doc)); } catch { }
        }

        static void safeSave(Action<QpSnapshotDigestSet> save, QuoteSnapshot snap, DateTime now)
        {
            try { if (snap != null) save(QpSnapshotDigestService.Build(snap, now)); } catch { }
        }
    }
}
