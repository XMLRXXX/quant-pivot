using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace QuantPivot
{
    // v3.6 数据质量中心 / 成本看板 / 执行偏差：只读报告弹窗
    class QpInsightForm : Form
    {
        TextBox box;
        public QpInsightForm(string title, string text)
        {
            Text = title + " · 枢机 QuantPivot";
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(600, 460);
            Size = new Size(780, 640);
            BackColor = Color.FromArgb(246, 248, 252);
            Font = new Font("Microsoft YaHei UI", 10f);
            MaximizeBox = true;
            MinimizeBox = false;
            ShowInTaskbar = false;

            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Height = 52;
            top.BackColor = Color.White;
            Label lb = new Label();
            lb.Text = title;
            lb.Font = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold);
            lb.ForeColor = Color.FromArgb(24, 34, 48);
            lb.AutoSize = false;
            lb.SetBounds(18, 12, 420, 30);
            top.Controls.Add(lb);
            Button copy = new Button();
            copy.Text = "复制全部";
            copy.SetBounds(554, 9, 92, 34);
            copy.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            copy.FlatStyle = FlatStyle.Flat;
            copy.FlatAppearance.BorderColor = Color.FromArgb(200, 210, 224);
            copy.BackColor = Color.White;
            copy.ForeColor = Color.FromArgb(38, 52, 72);
            copy.Click += delegate { try { Clipboard.SetText(box.Text); } catch { } };
            top.Controls.Add(copy);
            Button close = new Button();
            close.Text = "关闭";
            close.SetBounds(656, 9, 92, 34);
            close.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            close.FlatStyle = FlatStyle.Flat;
            close.FlatAppearance.BorderColor = Color.FromArgb(47, 92, 148);
            close.BackColor = Color.FromArgb(29, 78, 216);
            close.ForeColor = Color.White;
            close.Click += delegate { Close(); };
            top.Controls.Add(close);

            box = new TextBox();
            box.Multiline = true;
            box.ReadOnly = true;
            box.ScrollBars = ScrollBars.Both;
            box.WordWrap = false;
            box.BorderStyle = BorderStyle.None;
            box.BackColor = Color.White;
            box.ForeColor = Color.FromArgb(28, 38, 54);
            box.Font = new Font("Microsoft YaHei UI", 10f);
            box.Dock = DockStyle.Fill;
            box.Text = text ?? "";
            box.TabStop = false;
            box.KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
            Shown += delegate { try { box.Select(0, 0); box.SelectionLength = 0; } catch { } };

            Panel wrap = new Panel();
            wrap.Dock = DockStyle.Fill;
            wrap.Padding = new Padding(18, 14, 18, 18);
            wrap.BackColor = Color.FromArgb(246, 248, 252);
            wrap.Controls.Add(box);
            Controls.Add(wrap);
            Controls.Add(top);
        }
    }

    static class QpInsights
    {
        static string D(double v, int digits)
        {
            return double.IsNaN(v) ? "—" : v.ToString("F" + digits, CultureInfo.InvariantCulture);
        }

        static string Money(double v)
        {
            return double.IsNaN(v) ? "—" : "¥" + v.ToString("N2", CultureInfo.InvariantCulture);
        }

        public static string BuildQuality(AppConfig cfg, QuoteSnapshot s, PortfolioState st, PortfolioData pf, List<WatchItem> watch, PlanResult pr)
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("枢机 · 数据质量中心（体检 2.0 · v4.2）");
            b.AppendLine("生成时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            b.AppendLine();
            b.AppendLine("【一、行情快照】");
            if (s == null) b.AppendLine("  快照：尚未加载（等待首次刷新或检查网络）");
            else
            {
                b.AppendLine("  快照时间：" + (string.IsNullOrEmpty(s.time) ? "—" : s.time) + "　交易日：" + (s.tradingDay ? "是" : "否") + "　阶段：" + (string.IsNullOrEmpty(s.phase) ? "—" : s.phase));
                b.AppendLine("  完整度：" + s.dataComplete + " / 5" + (string.IsNullOrEmpty(s.dataMissing) ? "（五项齐全）" : "　缺失：" + s.dataMissing));
                b.AppendLine("  来源摘要：" + (string.IsNullOrEmpty(s.sourceSummary) ? "—" : s.sourceSummary));
                b.AppendLine("  Schema：" + (string.IsNullOrEmpty(s.schemaVersion) ? "旧版快照（无 schema）" : s.schemaVersion) + "　采集时间：" + (string.IsNullOrEmpty(s.fetchedAt) ? "—" : s.fetchedAt));
                b.AppendLine("  同花顺：" + (string.IsNullOrEmpty(s.thsStatus) ? "未配置" : s.thsStatus) + (string.IsNullOrEmpty(s.thsDetail) ? "" : " · " + s.thsDetail));
                b.AppendLine("  告警：" + (string.IsNullOrEmpty(s.warnings) ? "无" : s.warnings.Replace("\r", " ").Replace("\n", "；")));
                b.AppendLine("  指数：上证 " + D(s.shPrice, 2) + "（" + D(s.shPct, 2) + "%）　沪深300 " + D(s.hs300Price, 2) + "（" + D(s.hs300Pct, 2) + "%）　MA20 " + D(s.ma20, 2));
                b.AppendLine("  量能：成交 " + D(s.amount, 2) + " 亿　预估 " + D(s.estAmount, 2) + " 亿　5日均 " + D(s.avg5Amount, 2) + " 亿");
                b.AppendLine();
                b.AppendLine("【一之二、数据质量报告】");
                if (s.quality == null) b.AppendLine("  无质量报告（旧版快照或离线缓存）；操作单按完整度与告警兜底判定。");
                else
                {
                    b.AppendLine("  质量分：" + s.quality.score + " / 100　等级：" + s.quality.level + "　可执行买单：" + (s.quality.allowBuyExecutable ? "允许" : "禁止") + "　可执行卖单：" + (s.quality.allowSellExecutable ? "允许" : "禁止"));
                    b.AppendLine("  陈旧：" + (s.quality.stale ? "是" : "否") + "　交易日历：" + (QpDataCalendar.HasYear(DateTime.Now.Year) ? ("同花顺缓存 " + QpDataCalendar.Count() + " 天") : "周末兜底（未配置同花顺日历）"));
                    b.AppendLine("  结论：" + (string.IsNullOrEmpty(s.quality.summary) ? "—" : s.quality.summary));
                    if (s.quality.reasons != null && s.quality.reasons.Count > 0)
                    {
                        b.AppendLine("  质量原因：");
                        foreach (string r in s.quality.reasons) if (!string.IsNullOrEmpty(r)) b.AppendLine("    · " + r);
                    }
                    if (s.quality.cleanNotes != null && s.quality.cleanNotes.Count > 0)
                    {
                        b.AppendLine("  清洗记录（" + s.quality.cleanNotes.Count + " 条）：");
                        foreach (string n in s.quality.cleanNotes) if (!string.IsNullOrEmpty(n)) b.AppendLine("    · " + n);
                    }
                    b.AppendLine("  来源矩阵（主源 / 实际使用 / TTL / 状态）：");
                    if (s.dataSources != null)
                    {
                        foreach (QpSourceTrace tr in s.dataSources)
                        {
                            if (tr == null) continue;
                            b.AppendLine("    · " + tr.metric + "：" + tr.primary + " → " + tr.used + " · TTL " + QpDataSourceRegistry.TtlText(tr.ttlSec) + " · " + tr.status + (tr.fallback ? " · 已降级" : "") + (string.IsNullOrEmpty(tr.note) ? "" : " · " + tr.note));
                        }
                    }
                    b.AppendLine("  分项质量卡：");
                    if (s.quality.items != null)
                    {
                        foreach (QpQualityItem it in s.quality.items)
                        {
                            if (it == null) continue;
                            b.AppendLine("    · " + it.metric + "：" + it.status + " · 来源 " + it.source + (it.fallback ? " · 兜底" : "") + " · " + it.message);
                        }
                    }
                }
                List<QpPitRecord> pit = QpPitStore.LoadHistory();
                b.AppendLine("  原始快照：" + QpPitStore.RawCount() + " 份（data\\raw\\日期，采集后清洗前，按 45 秒节流）");
                b.AppendLine("  PIT 历史：" + pit.Count + " 个交易日（data\\pit\\history.json，按 as-of 只能读取 <= 指定日的快照）");
                if (pit.Count > 0)
                {
                    QpPitRecord last = pit[pit.Count - 1];
                    if (last != null) b.AppendLine("  最近 PIT：" + last.date + " · " + last.qualityLevel + " " + last.qualityScore + " 分 · " + last.schemaVersion + " · " + last.source);
                }
                b.AppendLine();
                b.AppendLine("【一之三、来源注册表 / 兜底链】");
                foreach (QpSourceSpec sp in QpDataSourceRegistry.All)
                    b.AppendLine("  · " + sp.name + "（" + sp.kind + "，优先级 " + sp.priority + "，TTL " + QpDataSourceRegistry.TtlText(sp.ttlSec) + "）：" + sp.metrics + "；兜底：" + sp.fallback);
            }
            DateTime qnow = DateTime.Now;
            b.AppendLine();
            b.AppendLine("【一之三之二、能力矩阵（来源 × 数据集）】");
            foreach (QpSourceSpec sp in QpDataSourceRegistry.All)
            {
                if (sp == null) continue;
                b.AppendLine("  · " + sp.name + "（" + sp.id + "）：数据集 " + (string.IsNullOrEmpty(sp.datasets) ? "未声明" : sp.datasets)
                    + " · 字段 " + sp.fields + " · 单位 " + sp.unit + " · 复权 " + sp.adjust + " · 时区 " + sp.timezone
                    + " · 限流 " + sp.rateLimit + " · " + (sp.critical ? "关键源" : "可选源"));
            }
            b.AppendLine("  未声明的关键能力一律 fail-closed；未配置的可选源显示 UNCONFIGURED，不阻断主流程。");
            b.AppendLine();
            b.AppendLine("【一之三之三、数据集路由 / 降级链】");
            foreach (QpDataRoute rt in QpDataRoutingService.BuildRoutes(qnow))
            {
                if (rt == null) continue;
                if (!rt.declared)
                {
                    b.AppendLine("  · " + rt.dataset + "：未声明（fail-closed）— " + rt.note);
                    continue;
                }
                List<string> hopText = new List<string>();
                foreach (QpRouteHop h in rt.hops)
                    hopText.Add(h.providerName + "[" + h.state + (string.IsNullOrEmpty(h.reason) ? "" : "：" + h.reason) + (string.IsNullOrEmpty(h.lastGood) ? "" : "；" + h.lastGood) + "]");
                b.AppendLine("  · " + rt.dataset + "：" + string.Join(" → ", hopText.ToArray()));
            }
            b.AppendLine("  运行时健康账本：data\\sources\\health.json（按来源记录最近成功/失败、连续失败、熔断至；连续 3 次失败熔断 5 分钟，仅供体检与证据卡，不改抓取主流程）。");
            b.AppendLine();
            b.AppendLine("【一之三之四、快照指纹（行数 / 时间范围 / SHA-256）】");
            QpSnapshotDigestSet dig = QpSnapshotDigestService.Build(s, qnow);
            if (s == null || dig == null || dig.items == null || dig.items.Count == 0) b.AppendLine("  无快照：无法生成指纹");
            else
            {
                foreach (QpSnapshotDigest d in dig.items)
                {
                    if (d == null) continue;
                    b.AppendLine("  · " + d.dataset + "：" + d.rows + " 行 · " + (string.IsNullOrEmpty(d.rangeStart) ? "—" : d.rangeStart) + " ~ " + (string.IsNullOrEmpty(d.rangeEnd) ? "—" : d.rangeEnd) + " · SHA256 " + d.sha256);
                }
                b.AppendLine("  用途：订单证据卡冻结快照摘要；不改变快照内容。最新指纹随证据卡写入 data\\evidence\\snapshots\\latest.json。");
            }
            b.AppendLine();
            b.AppendLine("【一之三之五、第三净值核验 / 备用（Tushare）】");
            b.AppendLine("  " + QpTushareFundService.SummaryText());
            b.AppendLine("  " + QpTushareFundService.PortfolioDetailText());
            b.AppendLine("  说明：fund_nav 作为第三观察来源并与快照净值比对；fund_portfolio 保留季报前十大持仓观察。未配置 Token / 权限不足时不阻断、不改质量分与闸门。");
            b.AppendLine();
            b.AppendLine("【一之三之六、证据卡与验证入口】");
            b.AppendLine("  · 操作单/今日指导「看讲解」：显示并落盘该订单证据卡（data\\evidence\\cards\\日期）。");
            b.AppendLine("  · 设置 → 数据质量与成本 → 证据卡与验证：今日证据卡汇总、策略守护（健康/观察/退役）、错题本。");
            b.AppendLine();
            b.AppendLine("【一之四、双源核验与因子台账】");
            QpCrossCheckReport xr = null;
            try { xr = QpCrossCheckService.LoadLatest(); } catch { }
            if (xr == null || xr.items == null || xr.items.Count == 0) b.AppendLine("  双源核验：尚未运行（不阻断；可在「因子中心」手动核验或等待收盘后自动任务）");
            else
            {
                bool xfresh = QpCrossCheckService.IsFresh(xr, DateTime.Now);
                b.AppendLine("  双源核验：" + xr.SummaryText() + " · 生成 " + (string.IsNullOrEmpty(xr.generatedAt) ? "—" : xr.generatedAt) + (xfresh ? "" : "（已过期，不扣分）"));
                if (xr.warnCount > 0 && xfresh && xr.items != null)
                {
                    int shown = 0;
                    foreach (QpCrossCheckItem it in xr.items)
                    {
                        if (it == null || it.status != "WARN" || shown >= 3) continue;
                        b.AppendLine("    · 冲突：" + (it.name ?? "") + "（" + (it.code ?? "") + "）" + (string.IsNullOrEmpty(it.note) ? "" : "：" + it.note));
                        shown++;
                    }
                }
            }
            b.AppendLine("  因子台账：" + QpFactorRegistry.StatusSummary());
            b.AppendLine("  因子中心：设置 → 数据质量与成本 → 因子与双源核验");
            QpP2SourceReport p2r = null;
            try { p2r = QpP2SourceService.LoadLatest(); } catch { }
            if (p2r != null && p2r.items != null && p2r.items.Count > 0)
            {
                int okN = 0;
                foreach (QpP2SourceItem it in p2r.items) if (it != null && it.status == "OK") okN++;
                b.AppendLine("  官方数据源（P2）：" + okN + "/" + p2r.items.Count + " 正常 · 缓存 " + (string.IsNullOrEmpty(p2r.generatedAt) ? "—" : p2r.generatedAt));
            }
            else b.AppendLine("  官方数据源（P2）：尚未刷新");

            b.AppendLine();
            b.AppendLine("【二、规则数据审计】");
            if (pr == null) b.AppendLine("  操作单尚未生成");
            else
            {
                b.AppendLine("  审计结论：" + (string.IsNullOrEmpty(pr.dataStatus) ? "—" : pr.dataStatus) + "　可执行：" + (pr.actionable ? "是" : "否") + "　数据陈旧：" + (pr.stale ? "是" : "否"));
                b.AppendLine("  时间窗口：" + (string.IsNullOrEmpty(pr.windowStatus) ? "—" : pr.windowStatus));
                if (pr.dataReasons != null && pr.dataReasons.Count > 0)
                    foreach (string r in pr.dataReasons) b.AppendLine("  · " + r);
                else b.AppendLine("  审计原因：无");
                b.AppendLine("  买入预算：" + Money(pr.buyBudget) + "　执行单：" + pr.executableCount + " 笔　冻结：" + pr.lockedCount + " 笔　未通过：" + (pr.blockedOrders == null ? 0 : pr.blockedOrders.Count) + " 笔");
                b.AppendLine("  现金：" + Money(pr.cash) + "　总资产：" + Money(pr.totalAssets) + "　目标权益：" + Money(pr.targetEquity));
            }
            b.AppendLine();
            b.AppendLine("【三、本机账本】");
            if (st == null || pf == null) b.AppendLine("  账本未加载");
            else
            {
                int fundCount = pf.funds == null ? 0 : pf.funds.Count;
                int tradeCount = pf.trades == null ? 0 : pf.trades.Count;
                int openingCount = pf.openings == null ? 0 : pf.openings.Count;
                b.AppendLine("  持仓基金：" + (st.ActiveFunds == null ? 0 : st.ActiveFunds.Count) + " 只　归档：" + (st.ArchivedFunds == null ? 0 : st.ArchivedFunds.Count) + " 只　档案：" + fundCount + " 只");
                b.AppendLine("  自选：" + (watch == null ? 0 : watch.Count) + " 个　期初快照：" + openingCount + " 条　交易流水：" + tradeCount + " 笔");
                b.AppendLine("  持仓金额：" + Money(st.TotalAmount) + "　累计收益：" + Money(st.TotalProfit) + "　昨日收益：" + Money(st.TotalYesterday));
                b.AppendLine("  持仓基准日：" + (string.IsNullOrEmpty(cfg.holdingsBaseDate) ? (string.IsNullOrEmpty(pf.openingDate) ? "—" : pf.openingDate) : cfg.holdingsBaseDate));
            }
            b.AppendLine();
            b.AppendLine("【四、代理 K 线覆盖】");
            int covered = 0, total = 0, cacheFiles = 0;
            try { if (Directory.Exists(KlineService.Dir)) cacheFiles = Directory.GetFiles(KlineService.Dir, "*.json").Length; } catch { }
            if (st != null && st.ActiveFunds != null)
            {
                total = st.ActiveFunds.Count;
                foreach (PortfolioFund f in st.ActiveFunds)
                {
                    string market, code, label;
                    if (!KlineService.ResolveFundProxy(f, out market, out code, out label))
                    {
                        b.AppendLine("  · " + f.code + " " + (f.name ?? "") + "：未配置 ETF/代理，K线覆盖不足（只阻止该基金买入）");
                        continue;
                    }
                    KlineSeries ks = null;
                    try { ks = KlineService.LoadCached(market, code, "day"); } catch { }
                    int cnt = ks != null && ks.bars != null ? ks.bars.Count : 0;
                    bool ok = ks != null && ks.ok && cnt >= 60;
                    if (ok) covered++;
                    b.AppendLine("  · " + f.code + " " + (f.name ?? "") + " → " + label + "：" + (ok ? "已覆盖 " : "不足 ") + cnt + " 根" + (ok ? "" : "（需≥60）"));
                }
            }
            b.AppendLine("  覆盖：" + covered + " / " + total + " 只　本地 K 线缓存文件：" + cacheFiles + " 个");
            b.AppendLine();
            b.AppendLine("【五、前十大穿透集中度】");
            if (pr == null || pr.lookthrough == null || pr.lookthrough.Count == 0) b.AppendLine("  暂无穿透数据（等待持仓估值或持仓分解缓存）");
            else
            {
                int lim = Math.Min(10, pr.lookthrough.Count);
                for (int i = 0; i < lim; i++)
                {
                    LookStock lk = pr.lookthrough[i];
                    b.AppendLine("  " + (i + 1) + ". " + lk.code + " " + (lk.name ?? "") + "　组合暴露 " + D(lk.exposure, 2) + "%　涉及 " + lk.fundCount + " 只基金");
                }
                if (!double.IsNaN(pr.overlapExposure)) b.AppendLine("  重叠暴露：" + D(pr.overlapExposure, 2) + "%");
            }
            b.AppendLine();
            b.AppendLine("【六、处理建议】");
            if (s == null || s.dataComplete < 5) b.AppendLine("  · 刷新行情或切换网络；数据不齐时操作单会降级为不可执行。");
            if (pr != null && pr.dataStatus != "PASS") b.AppendLine("  · 审计为 " + pr.dataStatus + "：优先核对手动补录与缓存时间，不要强行下单。");
            if (total > 0 && covered < total) b.AppendLine("  · 有 " + (total - covered) + " 只基金代理 K 线不足 60 根：等待缓存刷新或补充对应 ETF 代码。");
            if (pr != null && pr.lookthrough != null && pr.lookthrough.Count > 0 && pr.lookthrough[0].exposure >= 15) b.AppendLine("  · 单一个股穿透暴露较高，注意与同行业基金形成风险簇。");
            b.AppendLine("  · 本页只读数据检查，不修改账本与操作单。");
            return b.ToString();
        }

        public static string BuildCost(AppConfig cfg, PlanConfig pcfg, PortfolioData pf, PlanResult pr)
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("枢机 · 成本看板（v3.7）");
            b.AppendLine("生成时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            b.AppendLine();
            b.AppendLine("【一、今日操作单预估费用】");
            if (pr == null) b.AppendLine("  操作单尚未生成");
            else
            {
                double buyAmt = 0, sellAmt = 0, feeSum = 0;
                int buyN = 0, sellN = 0;
                b.AppendLine("  执行单明细：");
                AppendOrderFees(b, pr.orders, ref buyAmt, ref sellAmt, ref feeSum, ref buyN, ref sellN, true);
                b.AppendLine("  未通过区明细：");
                AppendOrderFees(b, pr.blockedOrders, ref buyAmt, ref sellAmt, ref feeSum, ref buyN, ref sellN, false);
                double buyEst = buyAmt * 0.0015;
                b.AppendLine("  合计：买入 " + buyN + " 笔 " + Money(buyAmt) + "　卖出 " + sellN + " 笔 " + Money(sellAmt));
                b.AppendLine("  已计入赎回费/费用：" + Money(feeSum) + "　按 0.15% 估算申购费：" + Money(buyEst));
                double turnover = buyAmt + sellAmt;
                if (turnover > 0.005) b.AppendLine("  预估总成本（赎回费 + 申购费估算）：" + Money(feeSum + buyEst) + "　占本次成交额 " + D((feeSum + buyEst) / turnover * 100.0, 2) + "%");
                else b.AppendLine("  预估总成本：—（今日无可执行成交额）");
                b.AppendLine("  口径说明：C 类份额销售服务费已在每日净值中扣除，不在本表重复计入；销售平台实际确认金额与费率以成交回单为准。");
            }
            b.AppendLine();
            b.AppendLine("【二、持有期与赎回费规则】");
            b.AppendLine("  持有期保护：" + (pcfg != null && pcfg.feeGuardDays > 0 ? "开启（" + pcfg.feeGuardDays + " 个自然日内禁止同基金反向买入）" : "关闭（默认，仅逐笔提示预估赎回费）"));
            b.AppendLine("  赎回费阶梯（按每笔买入份额先进先出估算，最终以销售平台为准）：");
            b.AppendLine("  · 持有 <7 天：1.50%");
            b.AppendLine("  · 7 天 ≤ 持有 <30 天：0.75%（多数混合/股票基金）");
            b.AppendLine("  · 30 天 ≤ 持有 <180 天：0.50%");
            b.AppendLine("  · 180 天 ≤ 持有 <365 天：0.25% 或 0（视份额与基金条款）");
            b.AppendLine("  · 持有 ≥365 天：通常 0；C 类按销售服务费计。");
            b.AppendLine();
            b.AppendLine("【三、历史流水成本观察】");
            if (pf == null || pf.trades == null) b.AppendLine("  暂无流水");
            else
            {
                double buyTotal = 0, sellTotal = 0, dividend = 0, cashDiv = 0;
                int buyN = 0, sellN = 0, divN = 0, calN = 0, cashDivN = 0, pendingN = 0, voidN = 0;
                foreach (TradeRecord t in pf.trades)
                {
                    if (t == null) continue;
                    string stt = string.IsNullOrEmpty(t.status) ? "confirmed" : t.status.Trim().ToLowerInvariant();
                    if (stt == "pending") { pendingN++; continue; }
                    if (stt != "confirmed") { voidN++; continue; }
                    string ty = (t.type ?? "").ToLowerInvariant();
                    if (ty == "buy") { buyTotal += t.amount; buyN++; }
                    else if (ty == "sell") { sellTotal += t.amount; sellN++; }
                    else if (ty == "dividend") { dividend += t.amount; divN++; }
                    else if (ty == "cashdividend") { cashDiv += t.amount; cashDivN++; }
                    else if (ty == "calibrate") calN++;
                }
                b.AppendLine("  买入：" + buyN + " 笔 " + Money(buyTotal) + "　卖出：" + sellN + " 笔 " + Money(sellTotal));
                b.AppendLine("  红利再投：" + divN + " 笔 " + Money(dividend) + "　现金分红：" + cashDivN + " 笔 " + Money(cashDiv) + "　校准：" + calN + " 笔");
                if (pendingN > 0 || voidN > 0) b.AppendLine("  未计入的历史记录：待确认 " + pendingN + " 笔　已撤单/失败 " + voidN + " 笔（不计入持仓与费用汇总）");
                b.AppendLine("  说明：费用按基金档案费率逐笔计算，未配置时按默认档位估算；实际以交易确认单为准。");
                b.AppendLine("  提示：同一基金持有未满 7 天卖出会触发 1.50% 赎回费，通常显著高于波段收益，操作前先看「持有约 N 天」。");
            }
            b.AppendLine();
            b.AppendLine("【四、场内 ETF / 股票交易费用速算】");
            QpExchangeFeeResult sBuy = QpExchangeFee.Quote(10000, false, false, 0.025, 5, 0.05, 0.001);
            QpExchangeFeeResult sSell = QpExchangeFee.Quote(10000, true, false, 0.025, 5, 0.05, 0.001);
            QpExchangeFeeResult eBuy = QpExchangeFee.Quote(10000, false, true, 0.025, 5, 0.05, 0.001);
            QpExchangeFeeResult eSell = QpExchangeFee.Quote(10000, true, true, 0.025, 5, 0.05, 0.001);
            b.AppendLine("  默认口径：佣金万 2.5（最低 5 元）、过户费 0.001%（股票双向）、印花税 0.05%（仅股票卖出）；场内 ETF 免过户费与印花税。");
            b.AppendLine("  以成交额 ¥10,000 为例：");
            b.AppendLine("  · 股票买入：佣金 " + Money(sBuy.commission) + " + 过户费 " + Money(sBuy.transfer) + " = " + Money(sBuy.total) + "（占 " + D(sBuy.ratePct, 2) + "%）");
            b.AppendLine("  · 股票卖出：佣金 " + Money(sSell.commission) + " + 过户费 " + Money(sSell.transfer) + " + 印花税 " + Money(sSell.stamp) + " = " + Money(sSell.total) + "（占 " + D(sSell.ratePct, 2) + "%）");
            b.AppendLine("  · 场内 ETF 买入 / 卖出：均仅佣金 " + Money(eBuy.commission) + "（占 " + D(eBuy.ratePct, 2) + "%；最低佣金以券商为准）");
            b.AppendLine("  小额成交受最低 5 元佣金影响明显：如 ¥1,000 股票买入按默认口径费用约 " + Money(QpExchangeFee.Quote(1000, false, false, 0.025, 5, 0.05, 0.001).total) + "；可在「设置 → 场内交易费用估算」输入任意金额计算。");
            b.AppendLine();
            b.AppendLine("【五、成本纪律提醒】");
            b.AppendLine("  · 单笔小额调仓前先算：预估费用 ≥ 目标差额 × 1% 时，宁可放宽带宽减少换手。");
            b.AppendLine("  · 场外基金 15:00 前提交按当日净值，之后顺延下一交易日；QDII 通常 T+2 确认。");
            b.AppendLine("  · 本页为成本估算与流水汇总，不修改订单，也不构成投资建议。");
            return b.ToString();
        }

        static void AppendOrderFees(StringBuilder b, List<PlanOrder> list, ref double buyAmt, ref double sellAmt, ref double feeSum, ref int buyN, ref int sellN, bool executable)
        {
            if (list == null || list.Count == 0) { b.AppendLine("    （无）"); return; }
            foreach (PlanOrder o in list)
            {
                if (o == null) continue;
                bool isBuy = o.side == "buy";
                double fee = (double)o.feeAmount; double amt = (double)o.amount;
                if (isBuy) { buyAmt += amt; buyN++; }
                else { sellAmt += amt; sellN++; if (fee > 0) feeSum += fee; }
                b.AppendLine("    " + (isBuy ? "买" : "卖") + " " + o.code + " " + (o.name ?? "") + "　" + Money(amt) + "　费用 " + (fee > 0 ? Money(fee) : "—") + (string.IsNullOrEmpty(o.feeNote) ? "" : "　" + o.feeNote));
            }
        }
    }
}
