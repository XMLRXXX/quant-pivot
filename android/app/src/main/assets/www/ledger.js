/* 枢机 QuantPivot Android — 本机账本（单一数据源）：基金档案 + 期初快照 + 交易流水 → 持仓缓存
 * 纯函数模块，不直接调用原生桥；由 app.js 负责持久化与界面刷新。
 */
(function (global) {
  'use strict';
  const Q = global.QP || {};
  function num(v) { const n = Number(v); return Number.isFinite(n) ? n : 0; }
  // 同步兼容（v1.3.9）：归一化时保留未来/桌面端新增字段，避免旧版 Android 把 v4.x plan 或持仓扩展字段洗掉。
  // 已知字段由各 normalize* 重新覆盖为规范值；未识别字段原样透传。
  function withExtras(src, x) {
    if (!src || typeof src !== 'object') return x;
    return Object.assign({}, src, x);
  }
  function numOrUnknown(v, def) { if (v === undefined || v === null || v === '') return def; const n = Number(v); return Number.isFinite(n) ? n : def; }
  function toTimeMs(v, date) {
    if (typeof v === 'number' && Number.isFinite(v)) return v > 1e15 ? Math.floor((v - 621355968000000000) / 10000) : v;
    const s = String(v == null ? '' : v).trim();
    if (/^\d+$/.test(s)) { const n = Number(s); return n > 1e15 ? Math.floor((n - 621355968000000000) / 10000) : n; }
    if (s) { const t = Date.parse(s.replace(' ', 'T')); if (Number.isFinite(t)) return t; }
    const ds = String(date || '').trim();
    if (/^\d{4}-\d{2}-\d{2}$/.test(ds)) { const t = Date.parse(ds + 'T00:00:00'); if (Number.isFinite(t)) return t; }
    return Date.now();
  }
  function todayStr(d) {
    const p = function (n) { return (n < 10 ? '0' : '') + n; };
    if (!d) {
      // 默认按北京时间（UTC+8）取日期，不受设备时区设置影响。
      const b = new Date(Date.now() + 8 * 3600000);
      return b.getUTCFullYear() + '-' + p(b.getUTCMonth() + 1) + '-' + p(b.getUTCDate());
    }
    const x = d;
    return x.getFullYear() + '-' + p(x.getMonth() + 1) + '-' + p(x.getDate());
  }
  function uid(prefix) {
    return (prefix || 'id') + '-' + Date.now().toString(36) + '-' + Math.random().toString(36).slice(2, 8);
  }
  // 通用估值映射：按持仓自带的 ETF 代码 / 名称 / 跟踪指数推断，不写死任何基金代码。
  const BOARD_HINTS = [
    { key: 'gold', name: '贵金属', re: /黄金|贵金属/ },
    { key: 'rare', name: '小金属', re: /稀有金属|小金属|稀土/ },
    { key: 'grid', name: '电网设备', re: /电网|电力设备|智能电网/ },
    { key: 'chem', name: '化工均值', re: /化工/ },
    { key: 'elec', name: '电子均值', re: /电子|半导体|芯片/ },
    { key: 'tech', name: '科技均值', re: /科技|人工智能|算力|软件|通信|传媒/ },
    { key: 'metal', name: '有色均值', re: /有色|工业金属|基本金属|铜|铝/ }
  ];
  function inferValuation(h) {
    if (!h) return h;
    if (h.valuationType && ['etf', 'ndx', 'board', 'none'].indexOf(h.valuationType) >= 0) return h;
    const etf = String(h.etfCode || '').trim();
    const nm = [h.indexName, h.name, h.etfName, h.group].map(function (x) { return String(x || ''); }).join(' ');
    if (/^\d{6}$/.test(etf)) { h.valuationType = 'etf'; return h; }
    if (/纳斯达克|纳指/.test(nm)) { h.valuationType = 'ndx'; return h; }
    for (let i = 0; i < BOARD_HINTS.length; i++) {
      if (BOARD_HINTS[i].re.test(nm)) { h.valuationType = 'board'; h.valuationBoard = BOARD_HINTS[i].key; h.valuationName = BOARD_HINTS[i].name; return h; }
    }
    h.valuationType = 'none';
    return h;
  }
  function applyFundMeta(x, src) {
    x.fundType = String(src.fundType || 'other');
    x.shareClass = String(src.shareClass || '');
    x.qdii = src.qdii === true || x.fundType === 'qdii';
    x.buyFeeRate = numOrUnknown(src.buyFeeRate, -1);
    x.redeemLt7 = numOrUnknown(src.redeemLt7, -1);
    x.redeemLt30 = numOrUnknown(src.redeemLt30, -1);
    x.redeemLt180 = numOrUnknown(src.redeemLt180, -1);
    x.redeemGe180 = numOrUnknown(src.redeemGe180, -1);
    x.minBuyAmount = Math.max(0, num(src.minBuyAmount));
    x.maxDailyBuy = Math.max(0, num(src.maxDailyBuy));
    x.minRedeemAmount = Math.max(0, num(src.minRedeemAmount));
    x.lockDays = Math.max(0, Math.round(num(src.lockDays)));
    x.confirmDays = Math.max(0, Math.round(num(src.confirmDays)));
    x.purchasePaused = !!src.purchasePaused;
    x.redeemPaused = !!src.redeemPaused;
    x.exchangeTraded = !!src.exchangeTraded;
    x.salesServiceRate = numOrUnknown(src.salesServiceRate, -1);
    x.feeAuto = !!src.feeAuto;
    x.feeSourceNote = String(src.feeSourceNote || '');
    x.annLimit = !!src.annLimit;
    x.annApproxLimit = !!src.annApproxLimit;
    x.annUpdatedAt = String(src.annUpdatedAt || '');
    x.annDate = String(src.annDate || '');
    x.annTitle = String(src.annTitle || '');
    x.annCode = String(src.annCode || '');
    x.annNote = String(src.annNote || '');
    x.giantRedemptionDate = String(src.giantRedemptionDate || '');
    return x;
  }
  function normalizeHolding(h) {
    const x = withExtras(h, {
      code: String(h.code || '').trim(), name: String(h.name || ''), group: String(h.group || ''),
      amount: num(h.amount), holdingProfit: num(h.holdingProfit), yesterdayPnl: num(h.yesterdayPnl),
      etfCode: String(h.etfCode || '').trim(), lookthroughCode: String(h.lookthroughCode || '').trim(),
      etfName: String(h.etfName || ''), indexName: String(h.indexName || ''),
      valuationType: String(h.valuationType || ''), valuationBoard: String(h.valuationBoard || ''),
      valuationName: String(h.valuationName || ''), proxyCode: String(h.proxyCode || '').trim(),
      proxyLabel: String(h.proxyLabel || '')
    });
    applyFundMeta(x, h);
    if (h.demoSeed === true) x.demoSeed = true;
    return inferValuation(x);
  }
  function normalizeConfig(cfg) {
    cfg = cfg && typeof cfg === 'object' ? cfg : {};
    if (!Array.isArray(cfg.holdings)) cfg.holdings = [];
    cfg.newsBias = Number.isFinite(Number(cfg.newsBias)) ? Number(cfg.newsBias) : 0;
    cfg.targetAmount = Number.isFinite(Number(cfg.targetAmount)) ? Number(cfg.targetAmount) : 0;
    cfg.refreshSec = Number.isFinite(Number(cfg.refreshSec)) && Number(cfg.refreshSec) >= 15 ? Number(cfg.refreshSec) : 60;
    cfg.theme = ['system', 'light', 'dark'].indexOf(cfg.theme) >= 0 ? cfg.theme : 'system';
    cfg.holdings = cfg.holdings.filter(function (h) { return h && String(h.code || '').trim(); }).map(normalizeHolding);
    const chSeen = {};
    cfg.customHolidays = (Array.isArray(cfg.customHolidays) ? cfg.customHolidays : []).filter(function (x) {
      const d = String(x || '').trim();
      if (!/^\d{4}-\d{2}-\d{2}$/.test(d) || chSeen[d]) return false;
      chSeen[d] = true; return true;
    }).slice(0, 120);
    return cfg;
  }
  function normalizeFund(f) {
    const x = withExtras(f, {
      code: String(f.code || '').trim(), name: String(f.name || ''), group: String(f.group || ''),
      etfCode: String(f.etfCode || '').trim(), lookthroughCode: String(f.lookthroughCode || '').trim(),
      etfName: String(f.etfName || ''), indexName: String(f.indexName || ''),
      valuationType: String(f.valuationType || ''), valuationBoard: String(f.valuationBoard || ''),
      valuationName: String(f.valuationName || ''), proxyCode: String(f.proxyCode || '').trim(),
      proxyLabel: String(f.proxyLabel || ''),
      archived: !!f.archived, addedDate: String(f.addedDate || '')
    });
    applyFundMeta(x, f);
    if (f.demoSeed === true) x.demoSeed = true;
    return x;
  }
  function normalizePortfolio(p) {
    p = p && typeof p === 'object' ? p : {};
    if (!Array.isArray(p.funds)) p.funds = [];
    if (!Array.isArray(p.openings)) p.openings = [];
    if (!Array.isArray(p.trades)) p.trades = [];
    if (!p.version) p.version = 2;
    if (!Array.isArray(p.migrations)) p.migrations = [];
    p.funds = p.funds.filter(function (f) { return f && f.code; }).map(normalizeFund);
    p.openings = p.openings.filter(function (o) { return o && o.code; }).map(function (o) {
      const x = withExtras(o, {
        code: String(o.code), amount: num(o.amount), holdingProfit: num(o.holdingProfit), yesterdayPnl: num(o.yesterdayPnl),
        date: String(o.date || p.openingDate || ''), note: String(o.note || ''),
        snapshot: o.snapshot === true || String(o.note || '').indexOf('期初快照') >= 0
      });
      if (o.demoSeed === true) x.demoSeed = true;
      return x;
    });
    p.trades = p.trades.filter(function (t) { return t && t.code; }).map(function (t) {
      const rawType = String(t.type || '').trim().toLowerCase().replace(/[\s_-]+/g, '');
      const typeMap = { buy: 'buy', subscribe: 'buy', purchase: 'buy', add: 'buy', 申购: 'buy', 买入: 'buy', 加仓: 'buy',
        sell: 'sell', redeem: 'sell', 赎回: 'sell', 卖出: 'sell', 减仓: 'sell',
        dividend: 'dividend', reinvest: 'dividend', 红利再投: 'dividend',
        cashdividend: 'cashDividend', 现金分红: 'cashDividend',
        calibrate: 'calibrate', reconcile: 'calibrate', 校准: 'calibrate' };
      // 未知类型保留原值，不再静默改成 buy，避免把卖出/其他流水误当买入
      const type = typeMap[rawType] || rawType || 'buy';
      let status = String(t.status == null || t.status === '' ? 'confirmed' : t.status).trim().toLowerCase();
      // 未知状态保留原值，不静默当成 confirmed 计入持仓（仅空值默认 confirmed）
      if (!status) status = 'confirmed';
      const x = withExtras(t, {
        id: String(t.id || uid('tr')), date: String(t.date || ''), code: String(t.code), type: type,
        amount: num(t.amount), profit: num(t.profit), note: String(t.note || ''), createdAt: toTimeMs(t.createdAt, t.date),
        confirmDate: String(t.confirmDate || ''), status: status, fee: num(t.fee)
      });
      if (t.yesterdayPnl !== undefined && t.yesterdayPnl !== null && t.yesterdayPnl !== '') x.yesterdayPnl = num(t.yesterdayPnl);
      if (t.dcaPlanId) x.dcaPlanId = String(t.dcaPlanId);
      if (t.dcaPeriod) x.dcaPeriod = String(t.dcaPeriod);
      return x;
    });
    return p;
  }
  function normalizePlan(p) {
    p = p && typeof p === 'object' ? p : {};
    const clamp01 = function (v) { return Math.max(0, Math.min(1, v)); };
    const fin = function (v) { return typeof v === 'number' && isFinite(v); };
    // ---- v1.4.0 / 桌面 v4.0：PlanStore.NormalizeConfig 同口径 ----
    const hadConfigVersion = p.configVersion !== undefined && p.configVersion !== null;
    const hadBatchMode = p.batchMode !== undefined && p.batchMode !== null && String(p.batchMode).trim() !== '';
    let cv = num(p.configVersion);
    if (!hadConfigVersion || cv < 4) {
      // 旧 attackRatio/neutralRatio/defenseRatio 是“权益比例”，等价换算为目标现金比例
      const oldA = num(p.attackRatio) > 0 ? num(p.attackRatio) : 1.0;
      const oldN = num(p.neutralRatio) > 0 ? num(p.neutralRatio) : 0.85;
      const oldD = num(p.defenseRatio) > 0 ? num(p.defenseRatio) : 0.70;
      p.cashRatioAttack = clamp01(1.0 - oldA);
      p.cashRatioNeutral = clamp01(1.0 - oldN);
      p.cashRatioDefense = clamp01(1.0 - oldD);
      p.configVersion = 4;
    } else {
      p.configVersion = cv;
    }
    let cm = String(p.cashMode == null ? '' : p.cashMode).trim().toLowerCase();
    p.cashMode = cm === 'auto' ? 'auto' : 'custom';
    ['cashRatioAttack', 'cashRatioNeutral', 'cashRatioDefense'].forEach(function (k, i) {
      const dft = [0.10, 0.20, 0.35][i];
      const raw = p[k];
      if (raw === undefined || raw === null || raw === '' || !isFinite(Number(raw)) || Number(raw) < 0 || Number(raw) > 1) p[k] = dft;
      else p[k] = Number(raw);
    });
    // 旧字段回写为权益比例，兼容同步/旧界面读取
    p.attackRatio = 1.0 - p.cashRatioAttack;
    p.neutralRatio = 1.0 - p.cashRatioNeutral;
    p.defenseRatio = 1.0 - p.cashRatioDefense;
    p.cash = Math.max(0, num(p.cash) || 0);
    p.minCashReserve = Math.max(0, fin(num(p.minCashReserve)) ? num(p.minCashReserve) : 0);
    const dbb = num(p.dailyBuyPct);
    p.dailyBuyPct = (isFinite(dbb) && dbb > 0 && dbb <= 100) ? dbb : 33;
    let bm = String(p.batchMode == null ? '' : p.batchMode).trim().toLowerCase();
    if (!hadBatchMode) {
      // 旧 plan.json 无 batchMode：33% → 固定 3 天；100% → 一次性
      if (p.dailyBuyPct >= 99.5) { bm = 'once'; p.batchFixedDays = 1; }
      else { bm = 'fixed'; p.batchFixedDays = Math.max(1, Math.min(10, Math.round(100 / Math.max(1, p.dailyBuyPct)))); }
    } else if (bm !== 'auto' && bm !== 'fixed' && bm !== 'once') bm = 'auto';
    p.batchMode = bm;
    if (!(num(p.batchFixedDays) > 0)) p.batchFixedDays = Math.max(1, Math.min(10, Math.round(100 / Math.max(1, p.dailyBuyPct))));
    p.batchFixedDays = Math.max(1, Math.min(10, Math.round(num(p.batchFixedDays))));
    const bpd = num(p.batchPlannedDays);
    p.batchPlannedDays = (bpd >= 0 && bpd <= 10) ? Math.round(bpd) : 0;
    if (p.batchStartDate && !/^\d{4}-\d{2}-\d{2}$/.test(String(p.batchStartDate))) delete p.batchStartDate;
    if (p.batchStartDate == null) p.batchStartDate = '';
    p.minRedeemAmount = Math.max(0, num(p.minRedeemAmount) || 1);
    p.minTrade = fin(num(p.minTrade)) && num(p.minTrade) > 0 ? num(p.minTrade) : 100;
    p.minDiff = fin(num(p.minDiff)) ? num(p.minDiff) : 200;
    p.maxOrders = Math.max(1, Math.round(num(p.maxOrders) || 4));
    p.feeGuardDays = Math.max(0, Math.round(num(p.feeGuardDays) || 0));
    p.band = fin(num(p.band)) && num(p.band) > 0 ? num(p.band) : 3;
    p.coreBand = fin(num(p.coreBand)) && num(p.coreBand) > 0 ? num(p.coreBand) : 5;
    p.maxClusterPct = fin(num(p.maxClusterPct)) && num(p.maxClusterPct) > 0 ? num(p.maxClusterPct) : 35;
    p.coreMaxFundPct = fin(num(p.coreMaxFundPct)) && num(p.coreMaxFundPct) > 0 ? num(p.coreMaxFundPct) : 40;
    p.satMaxFundPct = fin(num(p.satMaxFundPct)) && num(p.satMaxFundPct) > 0 ? num(p.satMaxFundPct) : 20;
    p.top2MaxPct = fin(num(p.top2MaxPct)) && num(p.top2MaxPct) > 0 ? num(p.top2MaxPct) : 60;
    p.riskContribMaxPct = fin(num(p.riskContribMaxPct)) && num(p.riskContribMaxPct) > 0 ? num(p.riskContribMaxPct) : 35;
    p.coreMinPct = fin(num(p.coreMinPct)) && num(p.coreMinPct) > 0 ? num(p.coreMinPct) : 50;
    p.coreMaxPct = fin(num(p.coreMaxPct)) && num(p.coreMaxPct) > 0 ? num(p.coreMaxPct) : 60;
    p.satMinPct = fin(num(p.satMinPct)) && num(p.satMinPct) > 0 ? num(p.satMinPct) : 40;
    p.satMaxPct = fin(num(p.satMaxPct)) && num(p.satMaxPct) > 0 ? num(p.satMaxPct) : 50;
    p.stopCooldownDays = fin(num(p.stopCooldownDays)) && num(p.stopCooldownDays) >= 0 ? Math.round(num(p.stopCooldownDays)) : 5;
    p.rebalanceCooldownDays = fin(num(p.rebalanceCooldownDays)) && num(p.rebalanceCooldownDays) >= 0 ? Math.round(num(p.rebalanceCooldownDays)) : 2;
    if (!(fin(num(p.maxFundPct)) && num(p.maxFundPct) > 0)) p.maxFundPct = p.coreMaxFundPct;
    p.riskPerTradePct = fin(num(p.riskPerTradePct)) && num(p.riskPerTradePct) > 0 ? num(p.riskPerTradePct) : 0.0075;
    p.maxDailyRiskPct = fin(num(p.maxDailyRiskPct)) && num(p.maxDailyRiskPct) > 0 ? num(p.maxDailyRiskPct) : 0.02;
    p.trailingDrawdownPct = fin(num(p.trailingDrawdownPct)) && num(p.trailingDrawdownPct) > 0 ? num(p.trailingDrawdownPct) : 8.0;
    p.dailyLossLimitPct = fin(num(p.dailyLossLimitPct)) && num(p.dailyLossLimitPct) > 0 ? num(p.dailyLossLimitPct) : 0.02;
    p.weeklyLossLimitPct = fin(num(p.weeklyLossLimitPct)) && num(p.weeklyLossLimitPct) > 0 ? num(p.weeklyLossLimitPct) : 0.05;
    p.monthlyLossLimitPct = fin(num(p.monthlyLossLimitPct)) && num(p.monthlyLossLimitPct) > 0 ? num(p.monthlyLossLimitPct) : 0.10;
    p.cashStaleDays = fin(num(p.cashStaleDays)) && num(p.cashStaleDays) > 0 ? Math.round(num(p.cashStaleDays)) : 15;
    if (p.cashUpdatedAt == null) p.cashUpdatedAt = '';
    const validBand = function (b) { return b === '进攻' || b === '中性' || b === '防守'; };
    if (!validBand(p.stableBand)) p.stableBand = '';
    if (!validBand(p.pendingBand)) { p.pendingBand = ''; p.pendingBandDays = 0; p.pendingBandDate = ''; }
    if (p.pendingBandDate == null) p.pendingBandDate = '';
    p.pendingBandDays = Math.max(0, Math.round(num(p.pendingBandDays) || 0));
    if (p.stableBand === '') { p.pendingBand = ''; p.pendingBandDays = 0; p.pendingBandDate = ''; }
    p.rebalanceSellStart = (p.rebalanceSellStart && typeof p.rebalanceSellStart === 'object' && !Array.isArray(p.rebalanceSellStart)) ? Object.assign({}, p.rebalanceSellStart) : {};
    p.defenseNoBuy = p.defenseNoBuy !== false;
    p.takeProfitEnabled = p.takeProfitEnabled !== false;
    p.enableShortTerm = p.enableShortTerm !== false;
    p.isDefault = p.isDefault !== false;
    if (!Array.isArray(p.targets)) p.targets = [];
    p.targets = p.targets.filter(function (t) { return t && t.code; }).map(function (t) {
      // 保留 benchmark 及桌面端未来新增的目标字段（v1.3.9 同步兼容）。
      const x = withExtras(t, { code: String(t.code), weight: num(t.weight) });
      if (t.strategyType) x.strategyType = String(t.strategyType); else if (x.strategyType == null) x.strategyType = '';
      if (x.benchmark == null) x.benchmark = '';
      if (t.demoSeed === true) x.demoSeed = true;
      return x;
    });
    const hist = [];
    const seen = {};
    if (Array.isArray(p.assetHistory)) {
      p.assetHistory.forEach(function (pt) {
        if (!pt) return;
        const d = String(pt.date || ''); const v = num(pt.totalAssets);
        if (!/^\d{4}-\d{2}-\d{2}$/.test(d) || !isFinite(v) || v <= 0 || seen[d]) return;
        seen[d] = true; hist.push({ date: d, totalAssets: Math.round(v * 100) / 100 });
      });
    }
    hist.sort(function (a, b) { return a.date < b.date ? -1 : (a.date > b.date ? 1 : 0); });
    p.assetHistory = hist.slice(-500);
    const tp = {};
    if (p.takeProfitDone && typeof p.takeProfitDone === 'object' && !Array.isArray(p.takeProfitDone)) {
      Object.keys(p.takeProfitDone).forEach(function (c) { const m = Math.floor(num(p.takeProfitDone[c])) & 3; if (c && m > 0) tp[String(c)] = m; });
    }
    p.takeProfitDone = tp;
    if (p.circuitBreakerUntil && !/^\d{4}-\d{2}-\d{2}$/.test(String(p.circuitBreakerUntil))) delete p.circuitBreakerUntil;
    // 独立定投模块：计划与执行记录独立存放于 plan.json，不混入每日再平衡操作单
    p.dcaPlans = (Array.isArray(p.dcaPlans) ? p.dcaPlans : []).filter(function (x) { return x && x.code && num(x.amount) > 0; }).map(function (x) {
      const d = Math.max(1, Math.min(28, Math.round(num(x.day) || 1)));
      return withExtras(x, {
        id: String(x.id || uid('dca')), code: String(x.code), name: String(x.name || x.code),
        amount: Math.round(num(x.amount) * 100) / 100, day: d,
        startDate: /^\d{4}-\d{2}-\d{2}$/.test(String(x.startDate || '')) ? String(x.startDate) : todayStr(),
        enabled: x.enabled !== false, note: String(x.note || ''), createdAt: toTimeMs(x.createdAt, x.startDate)
      });
    });
    p.dcaRuns = (Array.isArray(p.dcaRuns) ? p.dcaRuns : []).filter(function (x) { return x && x.planId; }).map(function (x) {
      return withExtras(x, {
        id: String(x.id || uid('dcar')), planId: String(x.planId), period: String(x.period || ''),
        date: String(x.date || ''), amount: num(x.amount), nav: Math.max(0, num(x.nav)),
        shares: Math.max(0, num(x.shares)), tradeId: String(x.tradeId || ''), note: String(x.note || '')
      });
    });
    return p;
  }
  function normalizeWatchlist(w) {
    if (!Array.isArray(w)) return [];
    return w.filter(function (x) { return x && x.code && x.market; }).map(function (x) {
      return withExtras(x, { code: String(x.code), name: String(x.name || x.code), market: String(x.market).toLowerCase(), kind: String(x.kind || 'stock'), typeLabel: String(x.typeLabel || '') });
    });
  }
  // 演示账本与真实持仓隔离（v1.2.3 全盘清理）：
  // 1) 新版种子带 demoSeed 标记（公开演示基金 110020/161725/000478，5000/3000/2000）；纯演示账本保留，一旦导入/添加真实持仓即自动剥离演示记录。
  // 2) 对 v1.2.0/v1.2.1 旧版混入的公开演示种子做一次性升级迁移（防止旧版同步把演示期初改名为“期初快照（迁移）”后无法识别），迁移后打上标记不再重复执行。
  const DEMO_SEED_CODES = ['110020', '161725', '000478'];
  const DEMO_SEED_AMOUNTS = { '110020': 5000, '161725': 3000, '000478': 2000 };
  const DEMO_SEED_WEIGHTS = { '110020': 40, '161725': 35, '000478': 25 };
  const DEMO_MIGRATION_ID = 'v120-public-demo-cleanup';
  function isDemoCode(code) { return DEMO_SEED_CODES.indexOf(String(code || '')) >= 0; }
  function isDemoNote(x) { return !!x && /公开演示数据|示例期初快照/.test(String(x.note || '')); }
  function isDemoEntry(x) { return !!x && (x.demoSeed === true || isDemoNote(x)); }

  // 一次性旧版迁移：仅针对同时满足“三只公开演示种子金额 5000/3000/2000、旧演示权重 40/35/25 或缺目标”的整组记录；
  // 纯演示账本保留并补 demoSeed 标记；真实账本混入演示记录则删除。
  function migrateLegacyPublicDemo(data) {
    const cfg = data && data.config, pf = data && data.portfolio, plan = data && data.plan;
    if (!cfg || !pf || !plan) return false;
    if (!Array.isArray(pf.migrations)) pf.migrations = [];
    const migratedBefore = pf.migrations.indexOf(DEMO_MIGRATION_ID) >= 0;
    const funds = Array.isArray(pf.funds) ? pf.funds : [];
    const openings = Array.isArray(pf.openings) ? pf.openings : [];
    const holdings = Array.isArray(cfg.holdings) ? cfg.holdings : [];
    const targets = Array.isArray(plan.targets) ? plan.targets : [];
    const allCodes = {};
    [].concat(funds, openings, holdings, targets).forEach(function (x) { if (x && x.code) allCodes[String(x.code)] = true; });
    const hasAllThree = DEMO_SEED_CODES.every(function (c) { return !!allCodes[c]; });
    let matches = false;
    if (hasAllThree) {
      const amountsOk = DEMO_SEED_CODES.every(function (c) {
        const amt = openings.filter(function (o) { return o && String(o.code) === c; }).reduce(function (a, o) { return a + num(o.amount); }, 0);
        return Math.abs(amt - DEMO_SEED_AMOUNTS[c]) <= 0.01;
      });
      const notesOk = [].concat(openings, holdings, funds).some(isDemoNote);
      const weightsOk = DEMO_SEED_CODES.every(function (c) {
        const ts = targets.filter(function (t) { return t && String(t.code) === c; });
        return ts.length === 0 || ts.some(function (t) { return Math.abs(num(t.weight) - DEMO_SEED_WEIGHTS[c]) <= 0.05; });
      });
      matches = (amountsOk || notesOk) && weightsOk;
    }
    if (!matches) {
      // 已执行过迁移的旧账本/正常真实账本不再重复处理；首次执行只记录迁移标记
      if (!migratedBefore) { pf.migrations.push(DEMO_MIGRATION_ID); return true; }
      return false;
    }
    const hasReal = [].concat(funds, openings, holdings).some(function (x) { return x && x.code && !isDemoCode(x.code) && !isDemoEntry(x); });
    if (!hasReal) {
      // 纯演示账本：不删，只补标记；日后添加真实持仓时按标记剥离
      let marked = false;
      [].concat(funds, openings, holdings, targets).forEach(function (x) { if (x && isDemoCode(x.code) && x.demoSeed !== true) { x.demoSeed = true; marked = true; } });
      if (!migratedBefore) pf.migrations.push(DEMO_MIGRATION_ID);
      return marked || !migratedBefore;
    }
    if (!migratedBefore) pf.migrations.push(DEMO_MIGRATION_ID);
    // 混合脏数据：只删除整组公开演示代码且仅当该代码没有真实记录（非演示标记）时
    const realCodes = {};
    [].concat(funds, openings, holdings).forEach(function (x) { if (x && x.code && !isDemoCode(x.code)) realCodes[String(x.code)] = true; });
    const removeCodes = {};
    DEMO_SEED_CODES.forEach(function (c) { if (allCodes[c] && !realCodes[c]) removeCodes[c] = true; });
    if (!Object.keys(removeCodes).length) return true;
    const before = [funds.length, openings.length, (pf.trades || []).length, targets.length, holdings.length];
    pf.funds = funds.filter(function (f) { return !(f && removeCodes[String(f.code)]); });
    pf.openings = openings.filter(function (o) { return !(o && removeCodes[String(o.code)]); });
    pf.trades = (Array.isArray(pf.trades) ? pf.trades : []).filter(function (t) { return !(t && removeCodes[String(t.code)]); });
    plan.targets = targets.filter(function (t) { return !(t && removeCodes[String(t.code)]); });
    cfg.holdings = holdings.filter(function (h) { return !(h && removeCodes[String(h.code)]); });
    data.__removedDemoCodes = Object.keys(removeCodes);
    return before[0] !== pf.funds.length || before[1] !== pf.openings.length || before[2] !== (pf.trades || []).length || before[3] !== plan.targets.length || before[4] !== cfg.holdings.length;
  }

  // 返回 { changed, removedCodes }；同时供 boot / 同步 / 导入备份 / 恢复回滚调用。
  function sanitizeDemoData(data) {
    const cfg = data && data.config, pf = data && data.portfolio, plan = data && data.plan;
    const removed = {};
    let changed = false;
    if (!cfg || !pf || !plan) return { changed: false, removedCodes: [] };
    data.__removedDemoCodes = [];
    if (migrateLegacyPublicDemo(data)) changed = true;
    (data.__removedDemoCodes || []).forEach(function (c) { removed[c] = true; });
    delete data.__removedDemoCodes;
    if (!Array.isArray(pf.funds)) pf.funds = [];
    if (!Array.isArray(pf.openings)) pf.openings = [];
    if (!Array.isArray(pf.trades)) pf.trades = [];
    if (!Array.isArray(cfg.holdings)) cfg.holdings = [];
    if (!Array.isArray(plan.targets)) plan.targets = [];
    // 记录级：如果某代码同时有真实记录，则不删该代码，只清除演示标记；只有全部记录均为演示源的代码才整体剥离。
    const byCode = {};
    function scan(arr) { (arr || []).forEach(function (x) { if (!x || !x.code) return; const c = String(x.code); if (!byCode[c]) byCode[c] = { demo: 0, real: 0 }; if (isDemoEntry(x)) byCode[c].demo++; else byCode[c].real++; }); }
    scan(pf.funds); scan(pf.openings); scan(cfg.holdings); scan(plan.targets); scan(pf.trades);
    const removeCodes = {};
    Object.keys(byCode).forEach(function (c) {
      if (byCode[c].demo > 0 && byCode[c].real === 0) removeCodes[c] = true;
      else if (byCode[c].demo > 0 && byCode[c].real > 0) {
        // 同一代码同时存在真实记录：保留真实数据并清掉演示标记
        [].concat(pf.funds, pf.openings, cfg.holdings, plan.targets, pf.trades).forEach(function (x) { if (x && String(x.code || '') === c && x.demoSeed === true) { delete x.demoSeed; changed = true; } });
      }
    });
    // 但只有“存在真实持仓/真实账本记录”时才剥离纯演示代码；纯演示账本保持原样。
    const hasRealLedger = [].concat(pf.funds, pf.openings, cfg.holdings).some(function (x) { return x && x.code && !isDemoEntry(x); });
    if (hasRealLedger && Object.keys(removeCodes).length) {
      ['funds', 'openings', 'trades'].forEach(function (k) {
        const arr = pf[k] || []; const n = arr.length;
        pf[k] = arr.filter(function (x) { return !(x && removeCodes[String(x.code)]); });
        if (pf[k].length !== n) changed = true;
      });
      const t0 = plan.targets.length;
      plan.targets = plan.targets.filter(function (t) { return !(t && removeCodes[String(t.code)]); });
      if (plan.targets.length !== t0) changed = true;
      const h0 = cfg.holdings.length;
      cfg.holdings = cfg.holdings.filter(function (h) { return !(h && removeCodes[String(h.code)]); });
      if (cfg.holdings.length !== h0) changed = true;
      Object.keys(removeCodes).forEach(function (c) { removed[c] = true; });
    }
    // takeProfitDone 里已不存在的代码一并清掉（不影响真实持仓）
    if (plan.takeProfitDone && typeof plan.takeProfitDone === 'object') {
      const active = {};
      cfg.holdings.forEach(function (h) { if (h && h.code) active[String(h.code)] = true; });
      Object.keys(plan.takeProfitDone).forEach(function (c) { if (!active[c]) { delete plan.takeProfitDone[c]; changed = true; } });
    }
    return { changed: changed, removedCodes: Object.keys(removed) };
  }

  function purgeMixedDemoSeed(data) { return sanitizeDemoData(data).changed; }

  // 迁移：旧版直接编辑 config.holdings 的持仓若账本中不存在，自动补为基金档案 + 期初快照
  function ensureLedger(data) {
    const cfg = data.config, pf = data.portfolio;
    let changed = sanitizeDemoData(data).changed;
    const baseDate = String(pf.openingDate || cfg.holdingsBaseDate || todayStr());
    if (!pf.openingDate) pf.openingDate = baseDate;
    if (!cfg.holdingsBaseDate) cfg.holdingsBaseDate = baseDate;
    cfg.holdings.forEach(function (h) {
      const hasFund = pf.funds.some(function (f) { return f.code === h.code; });
      const hasOpening = pf.openings.some(function (o) { return o.code === h.code; });
      const hasTrade = pf.trades.some(function (t) { return t.code === h.code; });
      if (!hasFund) {
        if (!hasOpening && !hasTrade) {
          pf.openings.push({
            code: h.code, amount: num(h.amount), holdingProfit: num(h.holdingProfit), yesterdayPnl: num(h.yesterdayPnl),
            date: baseDate, note: '期初快照（迁移）', snapshot: true
          });
          changed = true;
        }
        pf.funds.push(normalizeFund({
          code: h.code, name: h.name, group: h.group, etfCode: h.etfCode, lookthroughCode: h.lookthroughCode, etfName: h.etfName,
          indexName: h.indexName, valuationType: h.valuationType, valuationBoard: h.valuationBoard, valuationName: h.valuationName,
          proxyCode: h.proxyCode, proxyLabel: h.proxyLabel, archived: false, addedDate: baseDate
        }));
        changed = true;
      } else {
        const f = pf.funds.filter(function (z) { return z.code === h.code; })[0];
        ['valuationType', 'valuationBoard', 'valuationName', 'proxyCode', 'proxyLabel', 'fundType', 'shareClass'].forEach(function (k) {
          if (!f[k] && h[k]) { f[k] = h[k]; changed = true; }
        });
        ['buyFeeRate', 'redeemLt7', 'redeemLt30', 'redeemLt180', 'redeemGe180', 'minBuyAmount', 'maxDailyBuy', 'minRedeemAmount', 'lockDays', 'confirmDays', 'salesServiceRate'].forEach(function (k) {
          if ((f[k] === undefined || f[k] === null || f[k] === '') && h[k] !== undefined && h[k] !== null && h[k] !== '') { f[k] = h[k]; changed = true; }
        });
        ['qdii', 'purchasePaused', 'redeemPaused', 'exchangeTraded', 'feeAuto', 'annLimit', 'annApproxLimit'].forEach(function (k) {
          if (!f[k] && h[k]) { f[k] = true; changed = true; }
        });
        ['annUpdatedAt', 'annDate', 'annTitle', 'annCode', 'annNote', 'giantRedemptionDate', 'feeSourceNote'].forEach(function (k) {
          if (!f[k] && h[k]) { f[k] = h[k]; changed = true; }
        });
      }
    });
    // 存量基金费率自动补全：仅对五档费率都未配置的基金按类型/份额类别补默认档位，不覆盖手工值
    const def = global.QP && typeof global.QP.autoFillFundFees === 'function' ? global.QP.autoFillFundFees : null;
    if (def) {
      pf.funds.forEach(function (f) { if (f && def(f)) changed = true; });
    }
    if (changed) recalculate(data);
    return changed;
  }
  function recalculate(data) {
    const pf = data.portfolio, cfg = data.config;
    const positions = {};
    pf.funds.forEach(function (f) {
      if (!f || !f.code) return;
      const p = { code: f.code, amount: 0, holdingProfit: 0, yesterdayPnl: 0 };
      pf.openings.forEach(function (o) {
        if (o.code === f.code) { p.amount += num(o.amount); p.holdingProfit += num(o.holdingProfit); p.yesterdayPnl += num(o.yesterdayPnl); }
      });
      positions[f.code] = p;
    });
    const trades = pf.trades.slice().sort(function (a, b) {
      const da = String(a.date || ''), db = String(b.date || '');
      if (da !== db) return da < db ? -1 : 1;
      const ca = num(a.createdAt), cb = num(b.createdAt);
      if (ca !== cb) return ca < cb ? -1 : 1;
      return String(a.id || '') < String(b.id || '') ? -1 : 1;
    });
    trades.forEach(function (t) {
      if (!t || !t.code) return;
      const stt = String(t.status || 'confirmed').trim().toLowerCase();
      if (stt !== 'confirmed') return; // 仅已确认流水计入持仓；待确认/已撤单/失败不计入
      let p = positions[t.code];
      if (!p) { p = { code: t.code, amount: 0, holdingProfit: 0, yesterdayPnl: 0 }; positions[t.code] = p; }
      const amt = num(t.amount);
      if (t.type === 'buy') { p.amount += Math.max(0, amt); }
      else if (t.type === 'dividend') { p.amount += amt; if (p.amount < 0) p.amount = 0; }
      else if (t.type === 'cashDividend') { p.amount -= Math.max(0, amt); if (p.amount < 0) p.amount = 0; }
      else if (t.type === 'sell') {
        const old = p.amount;
        if (old > 0) {
          const sold = Math.min(old, Math.max(0, amt));
          const neu = old - sold;
          if (neu <= 0.005) { p.amount = 0; p.holdingProfit = 0; }
          else { p.holdingProfit = p.holdingProfit * (neu / old); p.amount = neu; }
        } else p.amount = 0;
      } else if (t.type === 'calibrate') {
        p.amount = Math.max(0, amt);
        p.holdingProfit = num(t.profit);
        if (t.yesterdayPnl !== undefined && t.yesterdayPnl !== null) p.yesterdayPnl = num(t.yesterdayPnl);
      }
    });
    const holdings = [];
    const activeCodes = {};
    pf.funds.forEach(function (f) {
      if (!f || !f.code) return;
      const p = positions[f.code];
      if (!p) return;
      if (p.amount <= 0.005) { p.amount = 0; p.holdingProfit = 0; p.yesterdayPnl = 0; }
      if (p.amount > 0.005 && !f.archived) {
        activeCodes[f.code] = true;
        const hobj = {
          code: f.code, name: f.name, group: f.group, amount: p.amount, holdingProfit: p.holdingProfit, yesterdayPnl: p.yesterdayPnl,
          etfCode: f.etfCode, lookthroughCode: f.lookthroughCode, etfName: f.etfName, indexName: f.indexName,
          valuationType: f.valuationType, valuationBoard: f.valuationBoard, valuationName: f.valuationName,
          proxyCode: f.proxyCode, proxyLabel: f.proxyLabel,
          fundType: f.fundType, shareClass: f.shareClass, qdii: f.qdii,
          buyFeeRate: f.buyFeeRate, redeemLt7: f.redeemLt7, redeemLt30: f.redeemLt30, redeemLt180: f.redeemLt180, redeemGe180: f.redeemGe180,
          minBuyAmount: f.minBuyAmount, maxDailyBuy: f.maxDailyBuy, minRedeemAmount: f.minRedeemAmount,
          lockDays: f.lockDays, confirmDays: f.confirmDays,
          purchasePaused: f.purchasePaused, redeemPaused: f.redeemPaused, exchangeTraded: f.exchangeTraded,
          salesServiceRate: f.salesServiceRate,
          feeAuto: !!f.feeAuto, feeSourceNote: f.feeSourceNote || '',
          annLimit: !!f.annLimit, annApproxLimit: !!f.annApproxLimit, annUpdatedAt: f.annUpdatedAt || '',
          annDate: f.annDate || '', annTitle: f.annTitle || '', annCode: f.annCode || '', annNote: f.annNote || '',
          giantRedemptionDate: f.giantRedemptionDate || ''
        };
        if (f.demoSeed === true) hobj.demoSeed = true;
        holdings.push(hobj);
      }
    });
    cfg.holdings = holdings.map(normalizeHolding);
    cfg.holdingsBaseDate = pf.openingDate || cfg.holdingsBaseDate || '';
    return { positions: positions, activeCodes: activeCodes, holdings: cfg.holdings };
  }
  function blankConfig() {
    return normalizeConfig({
      newsBias: 0, newsNote: '', targetAmount: 0, refreshSec: 60, soundEnabled: true,
      alertCut: true, alertAdd: true, alert1445: true, alertBand: true, alertFund: true, fundAlertPct: 3,
      holdingsBaseDate: todayStr(), theme: 'system', holdings: []
    });
  }
  function blankPortfolio() {
    return { version: 2, openingDate: todayStr(), funds: [], openings: [], trades: [] };
  }
  function blankPlan() {
    return {
      configVersion: 4, cash: 0, minCashReserve: 0, cashMode: 'custom',
      cashRatioAttack: 0.10, cashRatioNeutral: 0.20, cashRatioDefense: 0.35,
      attackRatio: 0.90, neutralRatio: 0.80, defenseRatio: 0.65,
      batchMode: 'auto', batchFixedDays: 3, batchPlannedDays: 0, batchStartDate: '', dailyBuyPct: 33,
      band: 3, coreBand: 5, minDiff: 200, minTrade: 100, minRedeemAmount: 1, maxOrders: 4, enableShortTerm: true, feeGuardDays: 0,
      defenseNoBuy: true, takeProfitEnabled: true,
      riskPerTradePct: 0.0075, maxDailyRiskPct: 0.02, maxFundPct: 40, maxClusterPct: 35,
      coreMaxFundPct: 40, satMaxFundPct: 20, top2MaxPct: 60, riskContribMaxPct: 35,
      coreMinPct: 50, coreMaxPct: 60, satMinPct: 40, satMaxPct: 50,
      stopCooldownDays: 5, rebalanceCooldownDays: 2,
      stableBand: '', pendingBand: '', pendingBandDays: 0, pendingBandDate: '', rebalanceSellStart: {},
      trailingDrawdownPct: 8, dailyLossLimitPct: 0.02, weeklyLossLimitPct: 0.05, monthlyLossLimitPct: 0.10,
      cashUpdatedAt: '', cashStaleDays: 15, assetHistory: [], takeProfitDone: {},
      targets: [], isDefault: true, dcaPlans: [], dcaRuns: []
    };
  }
  function blankData() {
    return {
      config: blankConfig(), portfolio: blankPortfolio(), plan: normalizePlan(blankPlan()), watchlist: [], researchPool: []
    };
  }
  function targetSum(targets) {
    return (targets || []).reduce(function (a, t) { return a + num(t && t.weight); }, 0);
  }
  global.QPLedger = {
    todayStr: todayStr, toTimeMs: toTimeMs, uid: uid, inferValuation: inferValuation, normalizeHolding: normalizeHolding,
    normalizeFund: normalizeFund, normalizeConfig: normalizeConfig, normalizePortfolio: normalizePortfolio,
    normalizePlan: normalizePlan, normalizeWatchlist: normalizeWatchlist,
    ensureLedger: ensureLedger, recalculate: recalculate, purgeMixedDemoSeed: purgeMixedDemoSeed, sanitizeDemoData: sanitizeDemoData,
    blankData: blankData, targetSum: targetSum, inferValuation: inferValuation
  };
})(window);
