using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace QuantPivot
{
    // v4.1 P0/P1：因子台账 + 量价因子体检（只读，不自动改评分权重）
    class QpFactorDef
    {
        public string id = "";
        public string name = "";
        public string category = "";
        public string status = "启用";
        public string direction = "";
        public string formula = "";
        public string usage = "";
        public string source = "";
        public string version = "v4.1";
        public string state = "active"; // v4.3 状态机：active / watch / retired / draft
    }

    static class QpFactorRegistry
    {
        static string MapState(string status)
        {
            if (status == "启用") return "active";
            if (status != null && status.IndexOf("候选", StringComparison.Ordinal) >= 0) return "watch";
            return "retired";
        }

        static void Add(List<QpFactorDef> list, string id, string name, string category, string status, string direction, string formula, string usage, string source)
        {
            QpFactorDef d = new QpFactorDef();
            d.id = id; d.name = name; d.category = category; d.status = status; d.direction = direction;
            d.formula = formula; d.usage = usage; d.source = source;
            d.state = MapState(status);
            list.Add(d);
        }

        static void AddDraft(List<QpFactorDef> list, string id, string name, string category, string direction, string formula, string usage, string source)
        {
            QpFactorDef d = new QpFactorDef();
            d.id = id; d.name = name; d.category = category; d.status = "候选·观察"; d.direction = direction;
            d.formula = formula; d.usage = usage; d.source = source; d.version = "v4.3"; d.state = "draft";
            list.Add(d);
        }

        public static List<QpFactorDef> All()
        {
            List<QpFactorDef> a = new List<QpFactorDef>();
            // 市场择时（QuantPivot.cs 的 MarketScore 体系）
            Add(a, "mkt_trend", "市场趋势分", "市场择时", "启用", "越高越强", "五维连续评分中的趋势维，0–25 分", "市场评分权重 25/100", "行情快照");
            Add(a, "mkt_vol", "市场量能分", "市场择时", "启用", "越高越强", "成交额/预估额相对 5 日均额与目标额，0–25 分", "市场评分权重 25/100", "行情快照");
            Add(a, "mkt_breadth", "赚钱效应分", "市场择时", "启用", "越高越强", "涨跌家数、涨停/跌停结构，0–20 分", "市场评分权重 20/100", "行情快照");
            Add(a, "mkt_mood", "情绪分", "市场择时", "启用", "越高越强", "涨停/跌停池与连板情绪，0–15 分", "市场评分权重 15/100", "行情快照");
            Add(a, "mkt_lines", "四线动能分", "市场择时", "启用", "越高越强", "黄金/有色/纳指/网格四条线涨跌，0–15 分", "市场评分权重 15/100", "行情快照");
            Add(a, "mkt_news", "消息面偏向", "市场择时", "启用", "越高越强", "人工录入消息偏向，范围 -15 至 +15", "叠加进市场总评分，不单独触发交易", "配置");
            Add(a, "mkt_total", "市场总评分", "市场择时", "启用", "越高越强", "五维加权分 + 消息偏向，截断 0–100；按覆盖率和趋势总闸分档", "档位：防守/中性/进攻；覆盖率<60% 不进攻、<40% 强制防守；沪深300 收盘<MA60 且 MA20 下行时最高中性", "行情快照");
            Add(a, "mkt_coverage", "市场数据覆盖率", "市场择时", "启用", "越高越稳", "dataComplete/5 与 scoreCoverage 共同评估数据完整度", "覆盖率门槛与质量审计", "行情快照/质量报告");

            // 量价与横截面研究因子（P1 因子体检使用）
            Add(a, "ret_5", "5日收益", "量价动量", "启用", "研究观察", "(收盘价 / 5日前收盘价 - 1) × 100%", "P1 因子体检；未接入推荐/操作单权重", "日K缓存");
            Add(a, "ret_20", "20日动量", "量价动量", "启用", "越高越强", "(收盘价 / 20日前收盘价 - 1) × 100%", "推荐评分 0.15 权重；操作单趋势/卫星仓门槛；P1 体检", "日K缓存");
            Add(a, "ret_60", "60日收益", "量价动量", "启用", "研究观察", "(收盘价 / 60日前收盘价 - 1) × 100%", "P1 因子体检；未单独接入评分", "日K缓存");
            Add(a, "ma20_bias", "MA20乖离", "量价动量", "启用", "过高追涨风险", "(收盘价 / MA20 - 1) × 100%", "操作单追涨过滤：偏离 MA20>8% 不追涨；P1 体检", "日K缓存");
            Add(a, "ma60_trend", "MA60斜率", "量价动量", "启用", "越高越强", "(MA60 / 5日前 MA60 - 1) × 100%", "长线推荐 MA60 走平/上行判定；P1 体检", "日K缓存");
            Add(a, "rsi_14", "RSI(14)", "量价动量", "启用", "区间指标", "14日相对强弱指标（Wilder 平滑）", "技术评分：45–70 +6、>75 -8、<30 +4；推荐/入场 RSI 上限；P1 体检", "日K缓存");
            Add(a, "macd_hist_norm", "MACD柱/价格", "量价动量", "启用", "正强负弱", "MACD(12,26,9) 柱值 / 收盘价 × 100%", "技术评分和推荐红柱判定；P1 体检", "日K缓存");
            Add(a, "vol_20", "20日年化波动", "风险", "启用", "高波动高风险", "近20日收益率标准差 × √250 × 100%", "推荐评分、建议权重（技术分/20日年化波动）；P1 体检", "日K缓存");
            Add(a, "vol_ratio", "量比", "量价动量", "启用", "放量观察", "当日成交量 / 前5日均量（不含当日）", "技术评分量比>1.2 +4；P1 体检", "日K缓存");
            Add(a, "rs_20", "20日相对沪深300超额", "相对强弱", "启用", "越高越强", "标的20日收益 - 沪深300同期20日收益（百分点）", "卫星仓超额>0 门槛；P1 体检", "日K缓存");

            // 技术指标与综合评分（Quant.Analyze）
            Add(a, "tech_score", "技术综合分", "技术趋势", "启用", "越高越强", "基础 50 分，按均线/MACD/RSI/KDJ/量比/BOLL 规则加减，截断 0–100", "短线推荐 0.40 权重、建议仓位权重基数", "Quant.Analyze");
            Add(a, "ma5_gt_ma20", "MA5>MA20", "技术趋势", "启用", "多头排列", "MA5 是否大于 MA20", "技术评分 +6", "Quant.Analyze");
            Add(a, "ma20_gt_ma60", "MA20>MA60", "技术趋势", "启用", "多头排列", "MA20 是否大于 MA60", "技术评分 +6，否则 -4", "Quant.Analyze");
            Add(a, "macd_dif_gt_dea", "DIF>DEA", "技术趋势", "启用", "多头动能", "MACD DIF 是否大于 DEA", "技术评分 +4；操作单要求未死叉", "Quant.Analyze");
            Add(a, "kdj_k_gt_d", "KDJ K>D", "技术趋势", "启用", "多头动能", "KDJ(9,3,3) K 值是否大于 D 值", "技术评分 +4", "Quant.Analyze");
            Add(a, "boll_mid_up", "收盘>BOLL中轨", "技术趋势", "启用", "偏强", "收盘价是否高于 BOLL(20,2) 中轨", "技术评分 +4", "Quant.Analyze");
            Add(a, "atr_pct", "ATR14占价格比", "风险", "启用", "高波动高风险", "ATR14 / 收盘价 × 100%", "反转策略 3×ATR 宽止损", "Quant.Analyze");
            Add(a, "dd_20", "距20日高点回撤", "风险", "启用", "回撤为负", "收盘价 / 20日最高价 - 1", "操作单高位回撤与止损矩阵", "Quant.Analyze");
            Add(a, "obv_5", "5日OBV变化", "技术趋势", "保留未启用", "量价配合", "OBV(当日) - OBV(5日前)", "已计算字段，当前未接入任何评分（保留审计）", "Quant.Analyze");

            // 基金推荐
            Add(a, "rec_score_short", "短线推荐分", "基金推荐", "启用", "越高越优", "30 + 技术分×0.40 + 20日动量×0.15 + 站上MA20/60 + MACD红柱 + RSI区间，转弱/回撤封顶", "短线主题排序；仅推荐不改账本", "QpRecommendService");
            Add(a, "rec_score_long", "长线推荐分", "基金推荐", "启用", "越高越优", "20 + 站上MA60 + MA60走平/上行 + 120/250日收益 + 回撤/波动档 + 收益波动比", "长线主题排序；仅推荐不改账本", "QpRecommendService");
            Add(a, "rec_120d", "120日收益", "基金推荐", "启用", "越高越优", "(最新净值 / 120个交易日前净值 - 1) × 100%", "长线推荐 >0 加15分", "场外基金净值");
            Add(a, "rec_250d", "250日收益", "基金推荐", "启用", "越高越优", "(最新净值 / 250个交易日前净值 - 1) × 100%", "长线推荐 >0 加10分", "场外基金净值");
            Add(a, "rec_dd_120", "120日最大回撤", "基金推荐", "启用", "回撤越小越好", "近120日净值峰值到谷底的最大跌幅", "长线推荐回撤档位 +10/+5", "场外基金净值");
            Add(a, "rec_vol_120", "120日年化波动", "风险", "启用", "越低越稳", "近120日收益标准差 × √250", "长线推荐波动档位 +12/+8/+3", "场外基金净值");
            Add(a, "rec_return_vol", "收益波动比", "基金推荐", "启用", "越高越优", "120日收益 / 120日年化波动", "长线推荐加分（封顶 10）", "场外基金净值");

            // 操作单与风控
            Add(a, "plan_rs20", "20日超额门槛", "操作单门槛", "启用", "需为正", "20日相对沪深300超额 > 0", "卫星仓入场必要条件", "PlanEngine");
            Add(a, "plan_chase", "追涨过滤", "操作单门槛", "启用", "不追高", "偏离 MA20 > 8% 不生成追涨买点", "全角色通用入场门槛", "PlanEngine");
            Add(a, "plan_core_ma60", "核心/价值MA60门槛", "操作单门槛", "启用", "站上MA60", "收盘价 ≥ MA60", "核心/价值角色入场必要条件", "PlanEngine");
            Add(a, "plan_reversal_setup", "反转入场条件", "操作单门槛", "启用", "左侧反转", "MA60走平/向上、高于前60日低点3%、≥MA20×0.95、ATR 3×宽止损、含费 R:R≥2", "反转策略入场", "PlanEngine");
            Add(a, "plan_trend_setup", "趋势入场条件", "操作单门槛", "启用", "右侧趋势", "站上/走平MA20、20日动量>0、RSI≤75、MACD未死叉、含费 R:R≥2", "趋势策略入场", "PlanEngine");
            Add(a, "plan_rr", "含费盈亏比", "操作单门槛", "启用", "越高越好", "(目标空间 - 费用) / (止损空间 + 费用) ≥ 2", "入场审批必要条件", "PlanEngine");
            Add(a, "plan_corr_cluster", "风险簇相关性过滤", "操作单门槛", "启用", "避免集中", "60日相关性 > 0.8 归为同一风险簇，限制重复买入", "组合风控", "PlanEngine");
            Add(a, "plan_weight", "建议权重", "操作单门槛", "启用", "风险预算", "技术分 / 20日年化波动，再按单日预算与角色上限约束", "建议买入金额计算", "PlanEngine");
            Add(a, "risk_stop_matrix", "止损矩阵", "止损风控", "启用", "控制回撤", "MA20+MACD、成本回撤10%/15%/20%、20日高点回撤8%、MA10、时间止损", "持仓风控与卖出建议", "QpStopMatrix");
            Add(a, "risk_take_profit", "分批止盈", "止损风控", "启用", "锁定收益", "达到 +1R / +2R 分批止盈", "持仓止盈建议", "QpStopMatrix");

            // P2 候选因子（只登记，不改权重）
            Add(a, "cand_yc_10y", "中债国债10Y收益率", "候选因子", "候选·观察", "宏观利率", "中国债券信息网官方国债收益率曲线 10Y（%）", "候选宏观环境因子；仅展示，不改评分", "中债官方");
            Add(a, "cand_yc_spread_10_2", "10Y-2Y期限利差", "候选因子", "候选·观察", "越高越陡", "中债国债 10Y - 2Y（百分点/BP）", "候选期限结构因子；仅展示，不改评分", "中债官方");
            Add(a, "cand_yc_10y_chg", "10Y日变动", "候选因子", "候选·观察", "上行为紧", "当日10Y - 前一交易日10Y（BP）", "候选利率变化因子；仅展示，不改评分", "中债官方/缓存");
            Add(a, "cand_csi_peg", "中证指数官方peg字段", "候选因子", "候选·观察", "估值参考", "中证指数官网行情接口 peg 字段（原样保留，口径以中证为准）", "候选估值因子；仅展示，不改评分", "中证指数官方");
            Add(a, "cand_cninfo_ann30", "巨潮公告30日计数", "候选因子", "候选·观察", "事件密度", "巨潮资讯公告查询近30日公告条数", "候选事件因子；仅展示，不改评分", "巨潮资讯");
            Add(a, "cand_fund_top10", "基金季报前十大持仓占净值比", "候选因子", "候选·观察", "集中度", "Tushare fund_portfolio 最新报告期前十大持仓权重之和", "候选集中度因子；仅展示，不改评分", "Tushare 基金季报持仓（需权限）");
            Add(a, "cand_cross_conflict", "双源核验冲突数", "候选因子", "候选·观察", "越低越稳", "最新双源核验中 WARN 数量", "数据质量观察；P0 已直接接入质量闸门", "双源核验");

            // v4.3 财务质量因子（严格 PIT，草稿态；只登记，不进入评分/推荐/操作单）
            AddDraft(a, "fin_roe_ttm", "ROE(TTM)", "财务质量（PIT）", "越高越优", "近四个季度归母净利润 / 期末归母净资产（按公告日 ann_date 对齐）", "仅当 ann_date ≤ 评估日才可用；缺失 ann_date 或未来公告数据直接剔除；当前未接入数据源", "财务指标（PIT，待接入）");
            AddDraft(a, "fin_revenue_yoy", "营收同比", "财务质量（PIT）", "越高越优", "报告期营业收入同比增速（按公告日 ann_date 对齐）", "严格 PIT：公告日之后才进入截面；缺失标 PIT 不足；当前未接入数据源", "财务指标（PIT，待接入）");
            AddDraft(a, "fin_netprofit_yoy", "归母净利同比", "财务质量（PIT）", "越高越优", "报告期归母净利润同比增速（按公告日 ann_date 对齐）", "严格 PIT：公告日之后才进入截面；缺失标 PIT 不足；当前未接入数据源", "财务指标（PIT，待接入）");
            AddDraft(a, "fin_debt_ratio", "资产负债率", "财务质量（PIT）", "越低越稳", "期末总负债 / 总资产（按公告日 ann_date 对齐）", "严格 PIT：公告日之后才进入截面；缺失标 PIT 不足；当前未接入数据源", "财务指标（PIT，待接入）");
            return a;
        }

        public static string StatusSummary()
        {
            List<QpFactorDef> all = All();
            int active = 0, candidate = 0, inactive = 0;
            int stActive = 0, stWatch = 0, stRetired = 0, stDraft = 0;
            foreach (QpFactorDef d in all)
            {
                if (d.status == "启用") active++;
                else if (d.status.IndexOf("候选", StringComparison.Ordinal) >= 0) candidate++;
                else inactive++;
                if (d.state == "active") stActive++;
                else if (d.state == "watch") stWatch++;
                else if (d.state == "retired") stRetired++;
                else stDraft++;
            }
            return "共 " + all.Count + " 项（启用 " + active + " · 候选 " + candidate + " · 保留未启用 " + inactive + "；状态机 active " + stActive + " / watch " + stWatch + " / retired " + stRetired + " / draft " + stDraft + "）";
        }

        static string D(double v, int digits)
        {
            return double.IsNaN(v) || double.IsInfinity(v) ? "—" : v.ToString("F" + digits, CultureInfo.InvariantCulture);
        }

        public static string BuildReport(AppConfig cfg, QuoteSnapshot s, PortfolioState st, PortfolioData pf, PlanResult pr)
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("枢机 · 因子台账（P0）");
            b.AppendLine("生成时间：" + QpClock.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            b.AppendLine("清单：" + StatusSummary());
            b.AppendLine("口径：只读台账，不修改评分权重；候选因子仅登记观察，未接入任何买卖决策。");
            b.AppendLine();
            b.AppendLine("【一、因子清单】");
            string lastCat = "";
            foreach (QpFactorDef d in All())
            {
                if (d.category != lastCat)
                {
                    lastCat = d.category;
                    b.AppendLine();
                    b.AppendLine("[" + lastCat + "]");
                }
                b.AppendLine("· " + d.id + "｜" + d.name + "｜" + d.status + "｜状态机：" + d.state + "｜方向：" + d.direction);
                b.AppendLine("  公式：" + d.formula);
                b.AppendLine("  用途：" + d.usage + "　来源：" + d.source + "　版本：" + d.version);
            }

            b.AppendLine();
            b.AppendLine("【二、当前值（只读，来自最新快照 / 本机缓存）】");
            b.AppendLine("[市场择时]");
            if (s == null)
            {
                b.AppendLine("  尚无行情快照");
            }
            else
            {
                b.AppendLine("  快照：" + (string.IsNullOrEmpty(s.tradeDate) ? "—" : s.tradeDate) + " " + (string.IsNullOrEmpty(s.time) ? "—" : s.time) + "　档位：" + (string.IsNullOrEmpty(s.band) ? "—" : s.band));
                b.AppendLine("  mkt_trend=" + s.scTrend + "/25　mkt_vol=" + s.scVol + "/25　mkt_breadth=" + s.scBreadth + "/20　mkt_mood=" + s.scMood + "/15　mkt_lines=" + s.scLines + "/15　mkt_news=" + s.scNews.ToString("+0;-0;0", CultureInfo.InvariantCulture));
                b.AppendLine("  mkt_total=" + s.scTotal + "/100　mkt_coverage=" + (s.scoreCoverage > 0 ? D(s.scoreCoverage, 1) + "%" : "—") + "（dataComplete " + s.dataComplete + "/5" + (string.IsNullOrEmpty(s.dataMissing) ? "" : "，缺 " + s.dataMissing) + "）");
                b.AppendLine("  趋势总闸：沪深300=" + D(s.hs300Price, 2) + "　MA60=" + D(s.hsMa60, 2) + "　MA20=" + D(s.hsMa20, 2) + "　5日前MA20=" + D(s.hsMa20Prev5, 2));
            }

            b.AppendLine();
            b.AppendLine("[技术指标与横截面因子（持仓代理K线缓存，最多 12 只）]");
            bool anyTech = false;
            KlineSeries benchSeries = null;
            try { benchSeries = QpFactorResearchService.LoadDayBars("sh", "000300"); } catch { }
            if (benchSeries == null || !benchSeries.ok || benchSeries.bars == null || benchSeries.bars.Count < 21)
            {
                try { benchSeries = QpFactorResearchService.LoadDayBars("sh", "000001"); } catch { }
            }
            Dictionary<string, double> benchMap = QpFactorMath.BuildBenchRet20(benchSeries);
            if (st != null && st.ActiveFunds != null)
            {
                int shown = 0;
                foreach (PortfolioFund f in st.ActiveFunds)
                {
                    if (shown >= 12) break;
                    if (f == null) continue;
                    string market, code, label;
                    if (!KlineService.ResolveFundProxy(f, out market, out code, out label))
                    {
                        b.AppendLine("  · " + f.code + " " + (f.name ?? "") + "：未配置 ETF/代理，无当前值");
                        continue;
                    }
                    KlineSeries ks = null;
                    try { ks = QpFactorResearchService.LoadDayBars(market, code); } catch { }
                    if (ks == null || !ks.ok || ks.bars == null || ks.bars.Count < 20)
                    {
                        b.AppendLine("  · " + f.code + " " + (f.name ?? "") + " → " + label + "：K线缓存不足 20 根，无当前值");
                        continue;
                    }
                    QpFactorSeries fs = QpFactorSeries.Build(ks.market, ks.code, label, ks.bars, benchMap);
                    int i = ks.bars.Count - 1;
                    TechSnapshot ts = Quant.Analyze(ks.bars, benchSeries != null && benchSeries.ok ? benchSeries.bars : null);
                    b.AppendLine("  · " + f.code + " " + (f.name ?? "") + " → " + label + "（" + (ks.bars[i].date ?? "") + "）");
                    b.AppendLine("    tech_score=" + ts.score + "　ma5_gt_ma20=" + (fs.ma5GtMa20[i] ? "是" : "否") + "　ma20_gt_ma60=" + (fs.ma20GtMa60[i] ? "是" : "否") + "　macd_dif_gt_dea=" + (ts.macdDif > ts.macdDea ? "是" : "否") + "　kdj_k_gt_d=" + (ts.kdjK > ts.kdjD ? "是" : "否") + "　boll_mid_up=" + (ts.close > ts.bollMid ? "是" : "否"));
                    b.AppendLine("    ret_5=" + D(fs.ret5[i], 2) + "%　ret_20=" + D(fs.ret20[i], 2) + "%　ret_60=" + D(fs.ret60[i], 2) + "%　ma20_bias=" + D(fs.ma20Bias[i], 2) + "%　ma60_trend=" + D(fs.ma60Trend[i], 2) + "%");
                    b.AppendLine("    rsi_14=" + D(fs.rsi14[i], 2) + "　macd_hist_norm=" + D(fs.macdHistNorm[i], 3) + "%　vol_20=" + D(fs.vol20[i], 2) + "%　vol_ratio=" + D(fs.volRatio[i], 2) + "　rs_20=" + D(fs.rs20[i], 2) + "%　atr_pct=" + D(ts.atrPct, 2) + "%　dd_20=" + D(ts.drawFromHigh20, 2) + "%");
                    shown++;
                    anyTech = true;
                }
            }
            if (!anyTech) b.AppendLine("  （无可用持仓代理缓存；刷新K线后再查看）");

            b.AppendLine();
            b.AppendLine("[基金推荐（缓存）]");
            QpRecommendResult rec = null;
            try { rec = QpRecommendService.LoadCache(); } catch { }
            if (rec == null || rec.items == null || rec.items.Count == 0) b.AppendLine("  （尚无推荐缓存；打开推荐页刷新后可见）");
            else
            {
                b.AppendLine("  缓存时间：" + (string.IsNullOrEmpty(rec.updatedAt) ? "—" : rec.updatedAt) + "　来源：" + (string.IsNullOrEmpty(rec.source) ? "—" : rec.source));
                foreach (QpRecommendItem it in rec.items)
                {
                    if (it == null) continue;
                    b.AppendLine("  · " + it.theme + " " + it.code + " " + (it.name ?? "") + "（" + it.horizon + "）");
                    b.AppendLine("    rec_score=" + D(it.score, 1) + "　rec_120d=" + D(it.d120, 2) + "%　rec_250d=" + D(it.d250, 2) + "%　rec_dd_120=" + D(it.maxDrawdown, 2) + "%　rec_vol_120=" + D(it.volatility, 2) + "%　rec_return_vol=" + D(QpFactorMath.SafeDiv(it.d120, it.volatility), 2));
                }
            }

            b.AppendLine();
            b.AppendLine("[操作单与风控阈值]");
            b.AppendLine("  plan_rs20：20日超额>0；plan_chase：偏离MA20>8%不追涨；plan_core_ma60：收盘≥MA60");
            b.AppendLine("  plan_reversal_setup：MA60走平/向上、高于60日低点3%、≥MA20×0.95、ATR 3×宽止损、含费R:R≥2");
            b.AppendLine("  plan_trend_setup：站上/走平MA20、20日动量>0、RSI≤75、MACD未死叉、含费R:R≥2");
            b.AppendLine("  plan_rr：含费R:R≥2；plan_corr_cluster：60日相关性>0.8风险簇；plan_weight：技术分/20日年化波动；risk_stop_matrix/risk_take_profit：止损矩阵与+1R/+2R分批止盈");
            if (pr != null) b.AppendLine("  本次操作单：dataStatus=" + (string.IsNullOrEmpty(pr.dataStatus) ? "—" : pr.dataStatus) + "　可执行=" + (pr.actionable ? "是" : "否") + "　执行单=" + pr.executableCount + " 笔");

            b.AppendLine();
            b.AppendLine("[候选因子（P2 官方源缓存）]");
            QpP2SourceReport p2 = null;
            try { p2 = QpP2SourceService.LoadLatest(); } catch { }
            if (p2 == null || p2.items == null || p2.items.Count == 0) b.AppendLine("  （尚未运行官方数据源刷新；在「官方数据源」页手动刷新或等待收盘后自动任务）");
            else
            {
                b.AppendLine("  缓存时间：" + (string.IsNullOrEmpty(p2.generatedAt) ? "—" : p2.generatedAt));
                foreach (QpP2SourceItem it in p2.items)
                {
                    if (it == null) continue;
                    if (!string.IsNullOrEmpty(it.factorId) || !string.IsNullOrEmpty(it.valueText))
                        b.AppendLine("  · " + it.name + " [" + it.status + "] " + (string.IsNullOrEmpty(it.valueText) ? "—" : it.valueText) + (string.IsNullOrEmpty(it.detail) ? "" : " · " + it.detail));
                }
                QpCrossCheckReport xr = null;
                try { xr = QpCrossCheckService.LoadLatest(); } catch { }
                if (xr != null) b.AppendLine("  · cand_cross_conflict=" + xr.warnCount + "（共 " + (xr.items == null ? 0 : xr.items.Count) + " 项）");
            }
            return b.ToString();
        }
    }

    // 单标的因子时间序列（全部为因果/滚动计算，不使用未来数据）
    class QpFactorSeries
    {
        public string market = "";
        public string code = "";
        public string name = "";
        public List<Bar> bars = new List<Bar>();
        public string[] dates = new string[0];
        public double[] closes = new double[0];
        public double[] ret5 = new double[0], ret20 = new double[0], ret60 = new double[0];
        public double[] ma20Bias = new double[0], ma60Trend = new double[0], rsi14 = new double[0];
        public double[] macdHistNorm = new double[0], vol20 = new double[0], volRatio = new double[0], rs20 = new double[0];
        public bool[] ma5GtMa20 = new bool[0], ma20GtMa60 = new bool[0];
        public double ma5 = double.NaN, ma20 = double.NaN, ma60 = double.NaN;

        static void FillNaN(double[] a) { for (int i = 0; i < a.Length; i++) a[i] = double.NaN; }

        public static QpFactorSeries Build(string market, string code, string name, List<Bar> rawBars, Dictionary<string, double> benchRet20)
        {
            QpFactorSeries s = new QpFactorSeries();
            s.market = market ?? ""; s.code = code ?? ""; s.name = name ?? "";
            List<Bar> bars = new List<Bar>();
            if (rawBars != null)
            {
                foreach (Bar b in rawBars)
                {
                    if (b == null || string.IsNullOrEmpty(b.date) || b.close <= 0 || double.IsNaN(b.close)) continue;
                    bars.Add(b);
                }
            }
            bars.Sort(delegate(Bar a, Bar b) { return string.CompareOrdinal(a.date, b.date); });
            s.bars = bars;
            int n = bars.Count;
            s.dates = new string[n];
            for (int i = 0; i < n; i++) s.dates[i] = bars[i].date;
            s.closes = Quant.Closes(bars);
            s.ret5 = new double[n]; s.ret20 = new double[n]; s.ret60 = new double[n];
            s.ma20Bias = new double[n]; s.ma60Trend = new double[n]; s.rsi14 = new double[n];
            s.macdHistNorm = new double[n]; s.vol20 = new double[n]; s.volRatio = new double[n]; s.rs20 = new double[n];
            s.ma5GtMa20 = new bool[n]; s.ma20GtMa60 = new bool[n];
            FillNaN(s.ret5); FillNaN(s.ret20); FillNaN(s.ret60); FillNaN(s.ma20Bias); FillNaN(s.ma60Trend);
            FillNaN(s.rsi14); FillNaN(s.macdHistNorm); FillNaN(s.vol20); FillNaN(s.volRatio); FillNaN(s.rs20);
            if (n == 0) return s;
            double[] ma5 = Quant.SMA(s.closes, 5), ma20 = Quant.SMA(s.closes, 20), ma60 = Quant.SMA(s.closes, 60);
            double[] rsi = Quant.RSI(bars, 14);
            double[] dif, dea, hist;
            Quant.MACD(bars, out dif, out dea, out hist);
            s.ma5 = ma5[n - 1]; s.ma20 = ma20[n - 1]; s.ma60 = ma60[n - 1];
            for (int i = 0; i < n; i++)
            {
                if (i >= 5) s.ret5[i] = (s.closes[i] / s.closes[i - 5] - 1.0) * 100.0;
                if (i >= 20) s.ret20[i] = (s.closes[i] / s.closes[i - 20] - 1.0) * 100.0;
                if (i >= 60) s.ret60[i] = (s.closes[i] / s.closes[i - 60] - 1.0) * 100.0;
                if (i >= 19 && !double.IsNaN(ma20[i]) && ma20[i] > 0) s.ma20Bias[i] = (s.closes[i] / ma20[i] - 1.0) * 100.0;
                if (i >= 64 && !double.IsNaN(ma60[i]) && !double.IsNaN(ma60[i - 5]) && ma60[i - 5] > 0) s.ma60Trend[i] = (ma60[i] / ma60[i - 5] - 1.0) * 100.0;
                if (i < rsi.Length && !double.IsNaN(rsi[i])) s.rsi14[i] = rsi[i];
                if (s.closes[i] > 0) s.macdHistNorm[i] = hist[i] / s.closes[i] * 100.0;
                if (i >= 20)
                {
                    double sum = 0, sum2 = 0; int cnt = 0;
                    for (int j = i - 19; j <= i; j++)
                    {
                        if (j < 1 || s.closes[j - 1] <= 0) continue;
                        double r = s.closes[j] / s.closes[j - 1] - 1.0;
                        sum += r; sum2 += r * r; cnt++;
                    }
                    if (cnt >= 10)
                    {
                        double mean = sum / cnt;
                        double var = Math.Max(0, sum2 / cnt - mean * mean);
                        s.vol20[i] = Math.Sqrt(var) * Math.Sqrt(250.0) * 100.0;
                    }
                }
                if (i >= 5 && bars[i].volume > 0)
                {
                    double vsum = 0; int vc = 0;
                    for (int j = i - 5; j < i; j++) { if (bars[j].volume > 0) { vsum += bars[j].volume; vc++; } }
                    if (vc >= 3) s.volRatio[i] = bars[i].volume / (vsum / vc);
                }
                if (benchRet20 != null && !double.IsNaN(s.ret20[i]))
                {
                    double bv;
                    if (benchRet20.TryGetValue(s.dates[i], out bv) && !double.IsNaN(bv)) s.rs20[i] = s.ret20[i] - bv;
                }
                s.ma5GtMa20[i] = !double.IsNaN(ma5[i]) && !double.IsNaN(ma20[i]) && ma5[i] > ma20[i];
                s.ma20GtMa60[i] = !double.IsNaN(ma20[i]) && !double.IsNaN(ma60[i]) && ma20[i] > ma60[i];
            }
            return s;
        }

        public double Value(int idx, int factorIndex)
        {
            switch (factorIndex)
            {
                case 0: return ret5[idx];
                case 1: return ret20[idx];
                case 2: return ret60[idx];
                case 3: return ma20Bias[idx];
                case 4: return ma60Trend[idx];
                case 5: return rsi14[idx];
                case 6: return macdHistNorm[idx];
                case 7: return vol20[idx];
                case 8: return volRatio[idx];
                case 9: return rs20[idx];
            }
            return double.NaN;
        }
    }

    static class QpFactorMath
    {
        public static double SafeDiv(double a, double b)
        {
            if (double.IsNaN(a) || double.IsNaN(b) || Math.Abs(b) < 1e-12) return double.NaN;
            return a / b;
        }

        public static double Mean(List<double> a)
        {
            if (a == null || a.Count == 0) return double.NaN;
            double s = 0; int n = 0;
            for (int i = 0; i < a.Count; i++) if (!double.IsNaN(a[i]) && !double.IsInfinity(a[i])) { s += a[i]; n++; }
            return n > 0 ? s / n : double.NaN;
        }

        public static double Std(List<double> a)
        {
            if (a == null || a.Count == 0) return double.NaN;
            double mean = Mean(a);
            if (double.IsNaN(mean)) return double.NaN;
            double s = 0; int n = 0;
            for (int i = 0; i < a.Count; i++) if (!double.IsNaN(a[i]) && !double.IsInfinity(a[i])) { double d = a[i] - mean; s += d * d; n++; }
            return n > 0 ? Math.Sqrt(s / n) : double.NaN;
        }

        static double[] Ranks(double[] x)
        {
            int n = x.Length;
            double[] r = new double[n];
            int[] idx = new int[n];
            for (int i = 0; i < n; i++) idx[i] = i;
            Array.Sort(idx, delegate(int a, int b) { return x[a].CompareTo(x[b]); });
            int i2 = 0;
            while (i2 < n)
            {
                int j = i2;
                while (j + 1 < n && Math.Abs(x[idx[j + 1]] - x[idx[i2]]) < 1e-15) j++;
                double avg = (i2 + j) / 2.0 + 1.0;
                for (int k = i2; k <= j; k++) r[idx[k]] = avg;
                i2 = j + 1;
            }
            return r;
        }

        // Spearman 秩相关（平均秩处理并列；样本不足或一方为常数返回 NaN）
        public static double Spearman(double[] x, double[] y)
        {
            if (x == null || y == null) return double.NaN;
            int n = Math.Min(x.Length, y.Length);
            if (n < 3) return double.NaN;
            List<double> xs = new List<double>(), ys = new List<double>();
            for (int i = 0; i < n; i++)
            {
                if (double.IsNaN(x[i]) || double.IsNaN(y[i]) || double.IsInfinity(x[i]) || double.IsInfinity(y[i])) continue;
                xs.Add(x[i]); ys.Add(y[i]);
            }
            int m = xs.Count;
            if (m < 3) return double.NaN;
            double[] ax = xs.ToArray(), ay = ys.ToArray();
            double[] rx = Ranks(ax), ry = Ranks(ay);
            double mx = 0, my = 0;
            for (int i = 0; i < m; i++) { mx += rx[i]; my += ry[i]; }
            mx /= m; my /= m;
            double cov = 0, vx = 0, vy = 0;
            for (int i = 0; i < m; i++)
            {
                double dx = rx[i] - mx, dy = ry[i] - my;
                cov += dx * dy; vx += dx * dx; vy += dy * dy;
            }
            if (vx <= 1e-18 || vy <= 1e-18) return double.NaN;
            return cov / Math.Sqrt(vx * vy);
        }

        public static Dictionary<string, double> BuildBenchRet20(KlineSeries bench)
        {
            Dictionary<string, double> map = new Dictionary<string, double>();
            if (bench == null || !bench.ok || bench.bars == null || bench.bars.Count < 21) return map;
            List<Bar> bars = new List<Bar>();
            foreach (Bar b in bench.bars) if (b != null && !string.IsNullOrEmpty(b.date) && b.close > 0 && !double.IsNaN(b.close)) bars.Add(b);
            bars.Sort(delegate(Bar a, Bar b) { return string.CompareOrdinal(a.date, b.date); });
            for (int i = 20; i < bars.Count; i++)
            {
                double baseClose = bars[i - 20].close;
                if (baseClose <= 0) continue;
                map[bars[i].date] = (bars[i].close / baseClose - 1.0) * 100.0;
            }
            return map;
        }
    }

    class QpFactorPoint
    {
        public string date = "";
        public string code = "";
        public string name = "";
        public string industry = "";
        public string regime = "";
        public double close = double.NaN;
        public double beta60 = double.NaN;
        public double sizeProxy = double.NaN;
        public double[] values = new double[0];
        public double fwd1 = double.NaN, fwd5 = double.NaN, fwd10 = double.NaN, fwd20 = double.NaN, fwd60 = double.NaN;
    }

    class QpFactorPanel
    {
        public List<QpFactorPoint> points = new List<QpFactorPoint>();
        public List<string> symbols = new List<string>();
        public string startDate = "";
        public string endDate = "";
        public int tradingDays = 0;
        public int filledDays = 0;
        public string source = "";
        public int universeTotal = 0;
        public int universeLoaded = 0;
    }

    class QpFactorHorizonStat
    {
        public int horizon = 5;
        public int days = 0;
        public double avgAssets = double.NaN;
        public double rankIC = double.NaN;
        public double icir = double.NaN;
        public double topRet = double.NaN;
        public double bottomRet = double.NaN;
        public double spread = double.NaN;
        public double turnover = double.NaN;
        public double coverage = double.NaN;
        public double oosIC = double.NaN;
        // v4.3 统计检验与多重检验校正（只读展示）
        public double icStd = double.NaN;
        public int neweyWestLag = 0;
        public double neweyWestT = double.NaN;
        public double pValue = double.NaN;
        public double fdrQ = double.NaN;
        public bool significant = false;
        // v4.4 分层单调性 / 滚动 IC / 牛熊震荡分段 / 成本后多空
        public double q1Ret = double.NaN, q2Ret = double.NaN, q3Ret = double.NaN, q4Ret = double.NaN, q5Ret = double.NaN;
        public double monotonicity = double.NaN;
        public double icPositive60 = double.NaN, icPositive120 = double.NaN;
        public double bullIC = double.NaN, bearIC = double.NaN, rangeIC = double.NaN;
        public double costSpread = double.NaN;
    }

    class QpFactorEvalRow
    {
        public string id = "";
        public string name = "";
        public List<QpFactorHorizonStat> stats = new List<QpFactorHorizonStat>();
    }

    class QpFactorEvalReport
    {
        public string generatedAt = "";
        public string source = "";
        public string startDate = "";
        public string endDate = "";
        public int tradingDays = 0;
        public int symbols = 0;
        public int panelRows = 0;
        public int universeTotal = 0;
        public int universeLoaded = 0;
        public List<string> notes = new List<string>();
        public List<QpFactorEvalRow> factors = new List<QpFactorEvalRow>();
    }

    class QpFactorDailyRow
    {
        public string date = "";
        public string code = "";
        public string name = "";
        public double close = double.NaN;
        public Dictionary<string, double> factors = new Dictionary<string, double>();
    }

    class QpFactorDailySnapshot
    {
        public string date = "";
        public string generatedAt = "";
        public string source = "";
        public int symbols = 0;
        public List<QpFactorDailyRow> rows = new List<QpFactorDailyRow>();
        // v4.3 因子快照版本化
        public string schemaVersion = "qp.factor.snapshot.v2";
        public string snapshotId = "";
        public string previousSnapshotId = "";
        public string payloadSha256 = "";
        public int factorCount = 0;
    }

    static class QpFactorResearchService
    {
        public static readonly string[] ResearchIds = new string[] { "ret_5", "ret_20", "ret_60", "ma20_bias", "ma60_trend", "rsi_14", "macd_hist_norm", "vol_20", "vol_ratio", "rs_20" };
        public static readonly string[] ResearchNames = new string[] { "5日收益", "20日动量", "60日收益", "MA20乖离", "MA60斜率", "RSI(14)", "MACD柱/价格", "20日年化波动", "量比", "20日超额" };
        // v4.4：IC 衰减周期 1/5/10/20/60 日；5 日保持首位兼容旧调用
        public static readonly int[] Horizons = new int[] { 5, 20, 60, 1, 10 };
        public const int MinCrossSection = 5;
        public const int MaxPanelSymbols = 60;

        // v4.4 固定 PIT 研究池（54 只宽基/行业/主题 ETF 与指数代理；缓存缺失时明确标注不补造）
        static readonly string[] UM = new string[] {
            "sh", "sh", "sh", "sz", "sh", "sh", "sh", "sh", "sz", "sh", "sh", "sh", "sh", "sh", "sh", "sh", "sh", "sz", "sh", "sh", "sh", "sh", "sh", "sh", "sh", "sz", "sh", "sh", "sh", "sh", "sz", "sh", "sh", "sz", "sh", "sh", "sh", "sh", "sh", "sh", "sh", "sh", "sh", "sh", "sh", "sh", "sh", "sz", "sh", "sh", "sh", "sz", "sh", "sz" };
        static readonly string[] UC = new string[] {
            "000300","000905","000852","399006","000016","510300","510500","512100","159915","588000","510050","510880",
            "512880","512800","512000","512010","512170","159928","512690","515030","515790","516160","515880","515000",
            "512480","159995","512760","515260","512720","512980","159869","512660","512200","159611","515700","516110",
            "512400","518880","513100","513500","513050","513180","513130","518800","511010","511260","511380","159996",
            "512580","516970","515210","159985","510180","159941" };
        static readonly string[] UN = new string[] {
            "沪深300指数","中证500指数","中证1000指数","创业板指","上证50指数","沪深300ETF","中证500ETF","中证1000ETF","创业板ETF","科创50ETF","上证50ETF","红利ETF",
            "证券ETF","银行ETF","券商ETF","医药ETF","医疗ETF","消费ETF","酒ETF","新能源车ETF","光伏ETF","新能源ETF","通信ETF","科技ETF",
            "半导体ETF","芯片ETF","半导体设备ETF","电子ETF","计算机ETF","传媒ETF","游戏ETF","军工ETF","房地产ETF","电力ETF","新能车ETF","汽车ETF",
            "有色ETF","黄金ETF","纳指100ETF","标普500ETF","中概互联ETF","恒生科技ETF","恒生科技ETF(深)","黄金基金ETF","国债ETF","十年国债ETF","可转债ETF","家电ETF",
            "环保ETF","基建ETF","钢铁ETF","豆粕ETF","上证180ETF","纳指ETF(深)" };
        static readonly string[] UCat = new string[] {
            "宽基","宽基","宽基","宽基","宽基","宽基","宽基","宽基","宽基","宽基","宽基","红利",
            "金融","金融","金融","医药","医药","消费","消费","新能源","新能源","新能源","科技","科技",
            "科技","科技","科技","科技","科技","传媒","传媒","军工","地产","电力","新能源","汽车",
            "周期","贵金属","海外","海外","海外","海外","海外","贵金属","债券","债券","债券","消费",
            "周期","基建","周期","农业","宽基","新能源" };
        public static int UniverseCount { get { return UC.Length; } }
        public static string[] UniverseCodes { get { return (string[])UC.Clone(); } }
        public static string UniverseName(string market, string code)
        {
            for (int i = 0; i < UC.Length; i++) if (UM[i] == market && UC[i] == code) return UN[i];
            return code;
        }
        public static string UniverseCategory(string market, string code)
        {
            for (int i = 0; i < UC.Length; i++) if (UM[i] == market && UC[i] == code) return UCat[i];
            return "其他";
        }
        public static void UniverseAt(int i, out string market, out string code, out string name, out string category)
        {
            market = UM[i]; code = UC[i]; name = UN[i]; category = UCat[i];
        }

        public static string Dir { get { return Path.Combine(Store.DataRoot, "factors"); } }
        public static string DailyDir { get { return Path.Combine(Dir, "daily"); } }
        public static string EvalPath { get { return Path.Combine(Dir, "eval_latest.json"); } }
        public static string LatestDailyPath { get { return Path.Combine(DailyDir, "latest.json"); } }

        public static string LoadUniverseText()
        {
            QpFactorPanel p = BuildPanelFromCache();
            if (p == null || p.points.Count == 0) return "本地日K缓存不足（需至少 5 个指数/ETF 且每个 130 根以上）";
            return p.symbols.Count + " 个标的 · " + p.startDate + " 至 " + p.endDate + " · " + p.tradingDays + " 个交易日";
        }

        static bool IsResearchCode(string code)
        {
            if (string.IsNullOrEmpty(code) || code.Length != 6) return false;
            if (code.StartsWith("5") || code.StartsWith("1")) return true; // 沪/深 ETF
            if (code == "000001" || code == "000300" || code == "000905" || code == "000016") return true;
            if (code.StartsWith("399")) return true;
            return false;
        }

        static string IndexName(string market, string code)
        {
            if (market == "sh" && code == "000001") return "上证指数";
            if (market == "sh" && code == "000300") return "沪深300";
            if (market == "sh" && code == "000905") return "中证500";
            if (market == "sh" && code == "000016") return "上证50";
            if (market == "sz" && code == "399001") return "深证成指";
            if (market == "sz" && code == "399006") return "创业板指";
            return code;
        }

        // 优先走正常缓存校验；旧缓存缺少 schemaVersion 时只读兼容解析，不改写缓存文件
        public static KlineSeries LoadDayBars(string market, string code)
        {
            KlineSeries ks = null;
            try { ks = KlineService.LoadCached(market, code, "day"); } catch { }
            if (ks != null && ks.ok && ks.bars != null && ks.bars.Count > 0) return ks;
            try
            {
                string path = Path.Combine(KlineService.Dir, market + "_" + code + "_day.json");
                if (File.Exists(path))
                {
                    KlineSeries legacy = Api.Deserialize<KlineSeries>(File.ReadAllText(path, Encoding.UTF8));
                    if (legacy != null && legacy.ok && legacy.bars != null && legacy.bars.Count > 0) return legacy;
                }
            }
            catch { }
            return ks;
        }

        public static QpFactorPanel BuildPanelFromCache()
        {
            QpFactorPanel panel = new QpFactorPanel();
            panel.source = "固定 PIT 池日K缓存（data\\kline，最多 " + MaxPanelSymbols + " 只；缺失不补造，未复权/前复权沿用缓存）";
            panel.universeTotal = UniverseCount;
            KlineSeries bench = null;
            try { bench = LoadDayBars("sh", "000300"); } catch { }
            if (bench == null || !bench.ok || bench.bars == null || bench.bars.Count < 21)
            {
                try { bench = LoadDayBars("sh", "000001"); } catch { }
            }
            Dictionary<string, double> benchMap = QpFactorMath.BuildBenchRet20(bench);
            Dictionary<string, double> benchDailyRet = new Dictionary<string, double>();
            Dictionary<string, string> regimeMap = new Dictionary<string, string>();
            if (bench != null && bench.ok && bench.bars != null && bench.bars.Count > 0)
            {
                List<Bar> bb = new List<Bar>();
                foreach (Bar b in bench.bars) if (b != null && !string.IsNullOrEmpty(b.date) && b.close > 0 && !double.IsNaN(b.close)) bb.Add(b);
                bb.Sort(delegate(Bar a, Bar b2) { return string.CompareOrdinal(a.date, b2.date); });
                for (int i = 1; i < bb.Count; i++) benchDailyRet[bb[i].date] = bb[i].close / bb[i - 1].close - 1.0;
                for (int i = 59; i < bb.Count; i++)
                {
                    double s20 = 0, s60 = 0;
                    for (int k = i - 19; k <= i; k++) s20 += bb[k].close;
                    for (int k = i - 59; k <= i; k++) s60 += bb[k].close;
                    double ma20 = s20 / 20.0, ma60 = s60 / 60.0;
                    string reg = (bb[i].close > ma60 && ma20 > ma60) ? "牛" : ((bb[i].close < ma60 && ma20 < ma60) ? "熊" : "震荡");
                    regimeMap[bb[i].date] = reg;
                }
            }
            List<QpFactorSeries> seriesList = new List<QpFactorSeries>();
            List<int> uniIndexes = new List<int>();
            try
            {
                for (int ui = 0; ui < UC.Length && seriesList.Count < MaxPanelSymbols; ui++)
                {
                    string market = UM[ui], code = UC[ui];
                    if (!IsResearchCode(code)) continue;
                    KlineSeries ks = null;
                    try { ks = LoadDayBars(market, code); } catch { }
                    if (ks == null || !ks.ok || ks.bars == null || ks.bars.Count < 130) continue;
                    string nm = string.IsNullOrEmpty(ks.name) ? UN[ui] : ks.name;
                    QpFactorSeries fs = QpFactorSeries.Build(market, code, nm, ks.bars, benchMap);
                    if (fs.bars.Count < 130) continue;
                    seriesList.Add(fs); uniIndexes.Add(ui);
                }
            }
            catch { }
            panel.universeLoaded = seriesList.Count;
            if (seriesList.Count == 0) return panel;
            Dictionary<string, int> dateSet = new Dictionary<string, int>();
            List<Dictionary<string, int>> indexMaps = new List<Dictionary<string, int>>();
            for (int si = 0; si < seriesList.Count; si++)
            {
                QpFactorSeries fs = seriesList[si];
                panel.symbols.Add(fs.market + fs.code + " " + fs.name);
                Dictionary<string, int> map = new Dictionary<string, int>();
                for (int i = 0; i < fs.dates.Length; i++)
                {
                    map[fs.dates[i]] = i;
                    if (!dateSet.ContainsKey(fs.dates[i])) dateSet[fs.dates[i]] = 1;
                }
                indexMaps.Add(map);
            }
            List<string> dates = new List<string>();
            foreach (string d in dateSet.Keys) dates.Add(d);
            dates.Sort(StringComparer.Ordinal);
            panel.startDate = dates.Count > 0 ? dates[0] : "";
            panel.endDate = dates.Count > 0 ? dates[dates.Count - 1] : "";
            panel.tradingDays = dates.Count;
            for (int si = 0; si < seriesList.Count; si++)
            {
                QpFactorSeries fs = seriesList[si];
                int ui = uniIndexes[si];
                int n = fs.bars.Count;
                double[] beta = new double[n]; double[] size = new double[n];
                for (int i = 0; i < n; i++) { beta[i] = double.NaN; size[i] = double.NaN; }
                double[] amountSums = new double[n]; int[] amountCnt = new int[n];
                for (int i = 0; i < n; i++)
                {
                    double a = fs.bars[i].amount;
                    if (double.IsNaN(a) || a <= 0) a = fs.bars[i].close * (double.IsNaN(fs.bars[i].volume) ? 0 : fs.bars[i].volume);
                    double sum = a; int cnt = 1;
                    for (int k = Math.Max(0, i - 19); k < i; k++)
                    {
                        double ak = fs.bars[k].amount;
                        if (double.IsNaN(ak) || ak <= 0) ak = fs.bars[k].close * (double.IsNaN(fs.bars[k].volume) ? 0 : fs.bars[k].volume);
                        sum += ak; cnt++;
                    }
                    if (sum > 0) size[i] = Math.Log(sum / Math.Max(1, cnt) + 1.0);
                }
                for (int i = 60; i < n; i++)
                {
                    double sx = 0, sy = 0, sxx = 0, syy = 0, sxy = 0; int cnt = 0;
                    for (int k = i - 59; k <= i; k++)
                    {
                        if (k <= 0) continue;
                        double rx = fs.closes[k] / fs.closes[k - 1] - 1.0;
                        double ry;
                        if (!benchDailyRet.TryGetValue(fs.dates[k], out ry)) continue;
                        sx += rx; sy += ry; sxx += rx * rx; syy += ry * ry; sxy += rx * ry; cnt++;
                    }
                    if (cnt >= 20)
                    {
                        double mx = sx / cnt, my = sy / cnt;
                        double var = syy - cnt * my * my;
                        if (var > 1e-12) beta[i] = (sxy - cnt * mx * my) / var;
                    }
                }
                for (int di = 0; di < dates.Count; di++)
                {
                    int idx;
                    if (!indexMaps[si].TryGetValue(dates[di], out idx)) continue;
                    QpFactorPoint pt = new QpFactorPoint();
                    pt.date = dates[di]; pt.code = fs.market + fs.code; pt.name = fs.name;
                    pt.industry = UCat[ui];
                    string reg = "震荡";
                    regimeMap.TryGetValue(dates[di], out reg); if (string.IsNullOrEmpty(reg)) reg = "震荡";
                    pt.regime = reg;
                    pt.close = fs.closes[idx];
                    pt.values = new double[ResearchIds.Length];
                    for (int f = 0; f < ResearchIds.Length; f++) pt.values[f] = fs.Value(idx, f);
                    pt.beta60 = beta[idx]; pt.sizeProxy = size[idx];
                    if (idx + 1 < n) pt.fwd1 = (fs.closes[idx + 1] / fs.closes[idx] - 1.0) * 100.0;
                    if (idx + 5 < n) pt.fwd5 = (fs.closes[idx + 5] / fs.closes[idx] - 1.0) * 100.0;
                    if (idx + 10 < n) pt.fwd10 = (fs.closes[idx + 10] / fs.closes[idx] - 1.0) * 100.0;
                    if (idx + 20 < n) pt.fwd20 = (fs.closes[idx + 20] / fs.closes[idx] - 1.0) * 100.0;
                    if (idx + 60 < n) pt.fwd60 = (fs.closes[idx + 60] / fs.closes[idx] - 1.0) * 100.0;
                    panel.points.Add(pt);
                }
            }
            Dictionary<string, int> dayCount = new Dictionary<string, int>();
            foreach (QpFactorPoint pt in panel.points)
            {
                int prev; dayCount.TryGetValue(pt.date, out prev);
                dayCount[pt.date] = prev + 1;
            }
            foreach (int c in dayCount.Values) if (c >= MinCrossSection) panel.filledDays++;
            return panel;
        }

        static double FwdValue(QpFactorPoint p, int horizon)
        {
            if (horizon == 1) return p.fwd1;
            if (horizon == 5) return p.fwd5;
            if (horizon == 10) return p.fwd10;
            if (horizon == 20) return p.fwd20;
            if (horizon == 60) return p.fwd60;
            return double.NaN;
        }

        static bool Finite(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }

        public static QpFactorEvalReport EvaluateFromCache()
        {
            QpFactorPanel panel = BuildPanelFromCache();
            QpFactorEvalReport r = EvaluatePanel(panel);
            r.source = panel.source;
            r.universeTotal = UniverseCount;
            r.universeLoaded = panel.universeLoaded;
            return r;
        }

        public static QpFactorEvalReport EvaluatePanel(QpFactorPanel panel)
        {
            QpFactorEvalReport r = new QpFactorEvalReport();
            r.generatedAt = QpClock.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            r.notes.Add("口径：因子只用当日及以前数据；1/5/10/20/60 日前瞻收益仅作评价标签；RankIC=Spearman 秩相关。");
            r.notes.Add("分组：每日按因子值降序，前 30% 为多头组、后 30% 为空头组（至少各 1 个）；另按 5 层分位检验单调性；多空差扣 0.60% 双边成本后为成本后多空。");
            r.notes.Add("样本外：按日期先后前 70% 计算、后 30% 检验；滚动 60/120 日 IC 正比例、牛/熊/震荡分段 IC；只出体检报告，不自动改任何评分权重。");
            if (panel == null || panel.points.Count == 0)
            {
                r.notes.Add("本地日K缓存不足，无法构建截面面板（需至少 5 个指数/ETF 且每个 130 根以上）。");
                return r;
            }
            r.startDate = panel.startDate; r.endDate = panel.endDate; r.tradingDays = panel.tradingDays; r.symbols = panel.symbols.Count; r.panelRows = panel.points.Count;
            r.universeTotal = panel.universeTotal; r.universeLoaded = panel.universeLoaded > 0 ? panel.universeLoaded : panel.symbols.Count;
            r.source = panel.source;
            r.notes.Add("限制：仅用本机缓存的指数/ETF日K，历史长度有限，未计交易费用、申赎限制与停牌；结果不代表未来收益。");

            Dictionary<string, List<QpFactorPoint>> byDate = new Dictionary<string, List<QpFactorPoint>>();
            foreach (QpFactorPoint p in panel.points)
            {
                if (p == null || string.IsNullOrEmpty(p.date)) continue;
                List<QpFactorPoint> list;
                if (!byDate.TryGetValue(p.date, out list)) { list = new List<QpFactorPoint>(); byDate[p.date] = list; }
                list.Add(p);
            }
            List<string> dates = new List<string>();
            foreach (string d in byDate.Keys) dates.Add(d);
            dates.Sort(StringComparer.Ordinal);
            List<QpFactorHorizonStat> allStats = new List<QpFactorHorizonStat>();
            List<double> allP = new List<double>();

            for (int fi = 0; fi < ResearchIds.Length; fi++)
            {
                QpFactorEvalRow row = new QpFactorEvalRow();
                row.id = ResearchIds[fi]; row.name = ResearchNames[fi];
                for (int hi = 0; hi < Horizons.Length; hi++)
                {
                    int horizon = Horizons[hi];
                    QpFactorHorizonStat st = new QpFactorHorizonStat();
                    st.horizon = horizon;
                    List<double> ics = new List<double>(), tops = new List<double>(), bottoms = new List<double>(), spreads = new List<double>(), turns = new List<double>(), counts = new List<double>();
                    List<string> icDates = new List<string>();
                    List<string> icRegimes = new List<string>();
                    double[] qSum = new double[5]; int[] qCnt = new int[5];
                    HashSet<string> prevTop = null; int prevN = 0;
                    int totalFwd = 0, validPairs = 0;
                    for (int di = 0; di < dates.Count; di++)
                    {
                        List<QpFactorPoint> day = byDate[dates[di]];
                        List<QpFactorPoint> valid = new List<QpFactorPoint>();
                        for (int k = 0; k < day.Count; k++)
                        {
                            double y = FwdValue(day[k], horizon);
                            if (!Finite(y)) continue;
                            totalFwd++;
                            if (fi < day[k].values.Length && Finite(day[k].values[fi])) { valid.Add(day[k]); validPairs++; }
                        }
                        if (valid.Count < MinCrossSection) continue;
                        double[] x = new double[valid.Count], y2 = new double[valid.Count];
                        for (int k = 0; k < valid.Count; k++) { x[k] = valid[k].values[fi]; y2[k] = FwdValue(valid[k], horizon); }
                        double ic = QpFactorMath.Spearman(x, y2);
                        if (!Finite(ic)) continue;
                        ics.Add(ic); icDates.Add(dates[di]); counts.Add(valid.Count);
                        icRegimes.Add(string.IsNullOrEmpty(valid[0].regime) ? "震荡" : valid[0].regime);

                        List<QpFactorPoint> sorted = new List<QpFactorPoint>(valid);
                        sorted.Sort(delegate(QpFactorPoint a, QpFactorPoint b)
                        {
                            double va = a.values[fi], vb = b.values[fi];
                            int c = vb.CompareTo(va);
                            if (c != 0) return c;
                            return string.CompareOrdinal(a.code, b.code);
                        });
                        int g = Math.Max(1, (int)Math.Floor(sorted.Count * 0.30));
                        if (g * 2 > sorted.Count) g = Math.Max(1, sorted.Count / 2);
                        double topSum = 0, botSum = 0; HashSet<string> topSet = new HashSet<string>();
                        for (int k = 0; k < g; k++) { topSum += FwdValue(sorted[k], horizon); topSet.Add(sorted[k].code); }
                        for (int k = sorted.Count - g; k < sorted.Count; k++) botSum += FwdValue(sorted[k], horizon);
                        double top = topSum / g, bot = botSum / g;
                        tops.Add(top); bottoms.Add(bot); spreads.Add(top - bot);
                        for (int b = 0; b < 5; b++)
                        {
                            int bStart = (int)Math.Floor(b * sorted.Count / 5.0);
                            int bEnd = (int)Math.Floor((b + 1) * sorted.Count / 5.0);
                            if (bEnd <= bStart) continue;
                            double bSum = 0;
                            for (int k = bStart; k < bEnd; k++) bSum += FwdValue(sorted[k], horizon);
                            qSum[b] += bSum / (bEnd - bStart); qCnt[b]++;
                        }
                        if (prevTop != null && prevTop.Count > 0)
                        {
                            int overlap = 0;
                            foreach (string c in topSet) if (prevTop.Contains(c)) overlap++;
                            turns.Add(1.0 - overlap / (double)Math.Max(prevTop.Count, topSet.Count));
                        }
                        prevTop = topSet; prevN = topSet.Count;
                    }
                    st.days = ics.Count;
                    st.avgAssets = QpFactorMath.Mean(counts);
                    st.rankIC = QpFactorMath.Mean(ics);
                    double sd = QpFactorMath.Std(ics);
                    st.icStd = sd;
                    if (Finite(st.rankIC) && Finite(sd) && sd > 1e-12) st.icir = st.rankIC / sd;
                    st.topRet = QpFactorMath.Mean(tops);
                    st.bottomRet = QpFactorMath.Mean(bottoms);
                    st.spread = QpFactorMath.Mean(spreads);
                    st.turnover = QpFactorMath.Mean(turns);
                    st.coverage = totalFwd > 0 ? validPairs / (double)totalFwd : double.NaN;
                    if (ics.Count >= 2)
                    {
                        int split = Math.Max(1, (int)Math.Floor(ics.Count * 0.70));
                        if (split >= ics.Count) split = ics.Count - 1;
                        List<double> oos = new List<double>();
                        for (int k = split; k < ics.Count; k++) oos.Add(ics[k]);
                        st.oosIC = QpFactorMath.Mean(oos);
                    }
                    int nwLag = 0;
                    double nwSe = QpFactorV2Stats.NeweyWestSE(ics, out nwLag);
                    st.neweyWestLag = nwLag;
                    st.neweyWestT = (Finite(st.rankIC) && Finite(nwSe) && nwSe > 1e-12) ? st.rankIC / nwSe : double.NaN;
                    st.pValue = QpFactorV2Stats.TwoSidedP(st.neweyWestT);
                    // v4.4 分层单调 / 滚动 IC / 牛熊震荡 / 成本后多空
                    double[] qMeans = new double[5]; bool qOk = true;
                    for (int b = 0; b < 5; b++)
                    {
                        qMeans[b] = qCnt[b] > 0 ? qSum[b] / qCnt[b] : double.NaN;
                        if (!Finite(qMeans[b])) qOk = false;
                    }
                    st.q1Ret = qMeans[0]; st.q2Ret = qMeans[1]; st.q3Ret = qMeans[2]; st.q4Ret = qMeans[3]; st.q5Ret = qMeans[4];
                    if (qOk)
                        st.monotonicity = QpFactorMath.Spearman(new double[] { 5, 4, 3, 2, 1 }, qMeans);
                    st.icPositive60 = RollingPositiveRatio(ics, 60);
                    st.icPositive120 = RollingPositiveRatio(ics, 120);
                    st.bullIC = RegimeMeanIC(ics, icRegimes, "牛");
                    st.bearIC = RegimeMeanIC(ics, icRegimes, "熊");
                    st.rangeIC = RegimeMeanIC(ics, icRegimes, "震荡");
                    if (Finite(st.spread)) st.costSpread = st.spread - 0.60;
                    allStats.Add(st);
                    allP.Add(st.pValue);
                    row.stats.Add(st);
                }
                r.factors.Add(row);
            }
            double[] qs = QpFactorV2Stats.BhFdr(allP);
            for (int i = 0; i < allStats.Count && i < qs.Length; i++)
            {
                QpFactorHorizonStat st = allStats[i];
                st.fdrQ = qs[i];
                st.significant = Finite(st.fdrQ) && st.fdrQ <= 0.10 && Finite(st.neweyWestT) && Math.Abs(st.neweyWestT) >= 1.96;
            }
            return r;
        }

        static double RollingPositiveRatio(List<double> ics, int window)
        {
            if (ics == null || window <= 1 || ics.Count < window) return double.NaN;
            int pos = 0, total = 0;
            double sum = 0;
            for (int i = 0; i < ics.Count; i++)
            {
                sum += ics[i];
                if (i >= window) sum -= ics[i - window];
                if (i >= window - 1)
                {
                    total++;
                    if (sum > 0) pos++;
                }
            }
            return total > 0 ? (double)pos / total : double.NaN;
        }

        static double RegimeMeanIC(List<double> ics, List<string> regimes, string regime)
        {
            if (ics == null || regimes == null) return double.NaN;
            double sum = 0; int cnt = 0;
            for (int i = 0; i < ics.Count && i < regimes.Count; i++)
            {
                if (regimes[i] == regime) { sum += ics[i]; cnt++; }
            }
            return cnt > 0 ? sum / cnt : double.NaN;
        }

        static string P(double v, int digits)
        {
            return Finite(v) ? v.ToString("F" + digits, CultureInfo.InvariantCulture) : "—";
        }

        static string S(double v, int digits)
        {
            if (!Finite(v)) return "—";
            return (v >= 0 ? "+" : "") + v.ToString("F" + digits, CultureInfo.InvariantCulture);
        }

        public static string BuildResearchReport(QpFactorEvalReport r)
        {
            return BuildResearchReport(r, null, null);
        }

        public static string BuildResearchReport(QpFactorEvalReport r, PortfolioState st, PortfolioData pf)
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("枢机 · 因子有效性体检（P1）");
            if (r == null) return b.AppendLine("尚无体检结果").ToString();
            b.AppendLine("生成时间：" + (string.IsNullOrEmpty(r.generatedAt) ? "—" : r.generatedAt));
            b.AppendLine("样本：" + (r.symbols > 0 ? (r.symbols + " 个指数/ETF" + (r.universeTotal > 0 ? "（研究池 " + r.universeLoaded + "/" + r.universeTotal + "）" : "") + " · " + r.startDate + " 至 " + r.endDate + " · " + r.tradingDays + " 个交易日 · 面板 " + r.panelRows + " 行") : "样本不足"));
            b.AppendLine("来源：" + (string.IsNullOrEmpty(r.source) ? "—" : r.source));
            b.AppendLine();
            b.AppendLine("【一、因子体检汇总】");
            b.AppendLine("因子ID            周期   RankIC   ICIR    样本日  平均标的  多头均收  空头均收  多空差   换手   覆盖率  样本外IC");
            if (r.factors != null)
            {
                foreach (QpFactorEvalRow row in r.factors)
                {
                    if (row == null || row.stats == null) continue;
                    foreach (QpFactorHorizonStat s in row.stats)
                    {
                        if (s == null) continue;
                        if (s.days <= 0)
                        {
                            b.AppendLine(Pad(row.id, 17) + " " + Pad(s.horizon + "日", 5) + " 样本不足（有效截面日 0）");
                            continue;
                        }
                        b.AppendLine(Pad(row.id, 17) + " " + Pad(s.horizon + "日", 5) + " "
                            + Pad(S(s.rankIC, 3), 8) + " " + Pad(S(s.icir, 2), 7) + " "
                            + Pad(s.days.ToString(CultureInfo.InvariantCulture), 6) + "  " + Pad(P(s.avgAssets, 1), 8) + "  "
                            + Pad(S(s.topRet, 2) + "%", 8) + "  " + Pad(S(s.bottomRet, 2) + "%", 8) + "  "
                            + Pad(S(s.spread, 2) + "%", 8) + " " + Pad(P(s.turnover * 100.0, 0) + "%", 6) + " "
                            + Pad(P(s.coverage * 100.0, 0) + "%", 6) + " " + S(s.oosIC, 3));
                    }
                }
            }
            b.AppendLine();
            b.AppendLine("【二、IC 衰减 / 5 层单调 / 滚动与分段（v4.4）】");
            if (r.factors != null)
            {
                foreach (QpFactorEvalRow row in r.factors)
                {
                    if (row == null || row.stats == null) continue;
                    foreach (QpFactorHorizonStat s in row.stats)
                    {
                        if (s == null || s.days <= 0) continue;
                        b.AppendLine(Pad(row.id, 17) + " " + Pad(s.horizon + "日", 5)
                            + " 分层Q1..Q5 " + Pad(S(s.q1Ret, 2), 6) + "/" + Pad(S(s.q2Ret, 2), 6) + "/" + Pad(S(s.q3Ret, 2), 6) + "/" + Pad(S(s.q4Ret, 2), 6) + "/" + Pad(S(s.q5Ret, 2), 6)
                            + " 单调 " + Pad(S(s.monotonicity, 2), 6)
                            + " 滚动IC正比例60/120 " + P(s.icPositive60 * 100.0, 0) + "%/" + P(s.icPositive120 * 100.0, 0) + "%"
                            + " 牛/熊/震荡IC " + S(s.bullIC, 3) + "/" + S(s.bearIC, 3) + "/" + S(s.rangeIC, 3)
                            + " 成本后多空 " + S(s.costSpread, 2) + "%");
                    }
                }
            }
            b.AppendLine();
            b.AppendLine("【三、口径与限制】");
            foreach (string n in r.notes) if (!string.IsNullOrEmpty(n)) b.AppendLine("· " + n);
            b.AppendLine("· 因子中文名：" + ResearchNameList());
            try { b.AppendLine(); b.Append(QpFactorV2Service.BuildLedgerSection(r)); } catch (Exception ex) { b.AppendLine("台账 2.0 生成失败：" + ex.Message); }
            if (st != null && pf != null)
            {
                try { b.AppendLine(); b.Append(QpFactorV2Service.BuildAttributionSection(r, st, pf)); } catch (Exception ex) { b.AppendLine("因子归因生成失败：" + ex.Message); }
            }
            return b.ToString();
        }

        static string ResearchNameList()
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < ResearchIds.Length; i++)
            {
                if (i > 0) sb.Append("；");
                sb.Append(ResearchIds[i]).Append(" ").Append(ResearchNames[i]);
            }
            return sb.ToString();
        }

        static string Pad(string s, int width)
        {
            s = s ?? "";
            if (s.Length >= width) return s;
            return s.PadRight(width);
        }

        public static string SaveEvaluation(QpFactorEvalReport r)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(EvalPath, Api.Serialize(r), new UTF8Encoding(false));
                try { QpFactorV2Service.SaveLifecycleFromEval(r); } catch { }
                return EvalPath;
            }
            catch { return ""; }
        }

        public static QpFactorEvalReport LoadEvaluation()
        {
            try
            {
                if (!File.Exists(EvalPath)) return null;
                return Api.Deserialize<QpFactorEvalReport>(File.ReadAllText(EvalPath, Encoding.UTF8));
            }
            catch { return null; }
        }

        public static string ReportForCurrentCache()
        {
            return ReportForCurrentCache(null, null);
        }

        public static string ReportForCurrentCache(PortfolioState st, PortfolioData pf)
        {
            QpFactorEvalReport r = null;
            try { r = EvaluateFromCache(); } catch (Exception ex) { return "因子体检计算失败：" + ex.Message; }
            try { SaveEvaluation(r); } catch { }
            return BuildResearchReport(r, st, pf);
        }

        // 保存最新交易日的因子截面快照；返回快照日期（失败返回空字符串）
        public static string RecordDaily()
        {
            try
            {
                QpFactorPanel panel = BuildPanelFromCache();
                if (panel == null || panel.points.Count == 0) return "";
                Dictionary<string, List<QpFactorPoint>> byDate = new Dictionary<string, List<QpFactorPoint>>();
                string bestDate = "";
                int bestCount = 0;
                foreach (QpFactorPoint p in panel.points)
                {
                    List<QpFactorPoint> list;
                    if (!byDate.TryGetValue(p.date, out list)) { list = new List<QpFactorPoint>(); byDate[p.date] = list; }
                    list.Add(p);
                    if (list.Count >= MinCrossSection && string.CompareOrdinal(p.date, bestDate) > 0) { bestDate = p.date; bestCount = list.Count; }
                }
                if (bestDate == "") return "";
                List<QpFactorPoint> rows = byDate[bestDate];
                QpFactorDailySnapshot snap = new QpFactorDailySnapshot();
                snap.date = bestDate;
                snap.generatedAt = QpClock.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                snap.source = panel.source;
                snap.symbols = rows.Count;
                foreach (QpFactorPoint p in rows)
                {
                    QpFactorDailyRow dr = new QpFactorDailyRow();
                    dr.date = p.date; dr.code = p.code; dr.name = p.name;
                    dr.close = p.close;
                    for (int f = 0; f < ResearchIds.Length; f++)
                    {
                        if (f < p.values.Length && Finite(p.values[f])) dr.factors[ResearchIds[f]] = p.values[f];
                    }
                    snap.rows.Add(dr);
                }
                Directory.CreateDirectory(DailyDir);
                try { QpFactorV2Service.StampSnapshot(snap); } catch { }
                string json = Api.Serialize(snap);
                string dayPath = Path.Combine(DailyDir, bestDate + ".json");
                File.WriteAllText(dayPath, json, new UTF8Encoding(false));
                File.WriteAllText(LatestDailyPath, json, new UTF8Encoding(false));
                try { QpFactorV2Service.SaveSnapshotIndex(snap); } catch { }
                return bestDate;
            }
            catch { return ""; }
        }

        public static string LastRecordedDate()
        {
            try
            {
                if (!File.Exists(LatestDailyPath)) return "";
                QpFactorDailySnapshot s = Api.Deserialize<QpFactorDailySnapshot>(File.ReadAllText(LatestDailyPath, Encoding.UTF8));
                return s == null ? "" : (s.date ?? "");
            }
            catch { return ""; }
        }

        public static bool IsDailyDue(DateTime now)
        {
            try
            {
                if (!File.Exists(LatestDailyPath)) return true;
                QpFactorDailySnapshot s = Api.Deserialize<QpFactorDailySnapshot>(File.ReadAllText(LatestDailyPath, Encoding.UTF8));
                if (s == null || string.IsNullOrEmpty(s.generatedAt) || s.generatedAt.Length < 10) return true;
                return s.generatedAt.Substring(0, 10) != now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
            catch { return true; }
        }
    }
}
