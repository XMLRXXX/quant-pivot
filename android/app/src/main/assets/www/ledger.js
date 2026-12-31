/* 枢机 QuantPivot Android — 本机账本（单一数据源）：基金档案 + 期初快照 + 交易流水 → 持仓缓存
 * 纯函数模块，不直接调用原生桥；由 app.js 负责持久化与界面刷新。
 */
(function (global) {
  'use strict';
  const Q = global.QP || {};
  function num(v) { const n = Number(v); return Number.isFinite(n) ? n : 0; }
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
    const x = d || new Date();
    const p = function (n) { return (n < 10 ? '0' : '') + n; };
    return x.getFullYear() + '-' + p(x.getMonth() + 1) + '-' + p(x.getDate());
  }
  function uid(prefix) {
    return (prefix || 'id') + '-' + Date.now().toString(36) + '-' + Math.random().toString(36).slice(2, 8);
  }
  const LEGACY_BOARD = {
    '025832': { key: 'grid', name: '电网设备' }, '025833': { key: 'grid', name: '电网设备' },
    '017141': { key: 'metal', name: '有色均值' }, '016708': { key: 'metal', name: '有色均值' }, '011630': { key: 'metal', name: '有色均值' },
    '019875': { key: 'rare', name: '小金属' }, '021075': { key: 'gold', name: '贵金属' },
    '012551': { key: 'elec', name: '电子均值' }, '020274': { key: 'chem', name: '化工均值' }, '025500': { key: 'tech', name: '科技均值' }
  };
  function migrateValuation(h) {
    if (!h) return h;
    if (h.valuationType && ['etf', 'ndx', 'board', 'none'].indexOf(h.valuationType) >= 0) return h;
    const etf = String(h.etfCode || '').trim();
    const nm = String(h.indexName || '') + ' ' + String(h.name || '');
    if (etf.length === 6) { h.valuationType = 'etf'; }
    else if (h.code === '016452' || /纳斯达克|纳指/.test(nm)) { h.valuationType = 'ndx'; }
    else if (LEGACY_BOARD[h.code]) {
      h.valuationType = 'board'; h.valuationBoard = LEGACY_BOARD[h.code].key; h.valuationName = LEGACY_BOARD[h.code].name;
    } else { h.valuationType = 'none'; }
    return h;
  }
  function normalizeHolding(h) {
    const x = {
      code: String(h.code || '').trim(), name: String(h.name || ''), group: String(h.group || ''),
      amount: num(h.amount), holdingProfit: num(h.holdingProfit), yesterdayPnl: num(h.yesterdayPnl),
      etfCode: String(h.etfCode || '').trim(), lookthroughCode: String(h.lookthroughCode || '').trim(),
      etfName: String(h.etfName || ''), indexName: String(h.indexName || ''),
      valuationType: String(h.valuationType || ''), valuationBoard: String(h.valuationBoard || ''),
      valuationName: String(h.valuationName || ''), proxyCode: String(h.proxyCode || '').trim(),
      proxyLabel: String(h.proxyLabel || '')
    };
    return migrateValuation(x);
  }
  function normalizeConfig(cfg) {
    cfg = cfg && typeof cfg === 'object' ? cfg : {};
    if (!Array.isArray(cfg.holdings)) cfg.holdings = [];
    cfg.newsBias = Number.isFinite(Number(cfg.newsBias)) ? Number(cfg.newsBias) : 0;
    cfg.targetAmount = Number.isFinite(Number(cfg.targetAmount)) ? Number(cfg.targetAmount) : 0;
    cfg.refreshSec = Number.isFinite(Number(cfg.refreshSec)) && Number(cfg.refreshSec) >= 15 ? Number(cfg.refreshSec) : 60;
    cfg.theme = ['system', 'light', 'dark'].indexOf(cfg.theme) >= 0 ? cfg.theme : 'system';
    cfg.holdings = cfg.holdings.filter(function (h) { return h && String(h.code || '').trim(); }).map(normalizeHolding);
    return cfg;
  }
  function normalizeFund(f) {
    return {
      code: String(f.code || '').trim(), name: String(f.name || ''), group: String(f.group || ''),
      etfCode: String(f.etfCode || '').trim(), lookthroughCode: String(f.lookthroughCode || '').trim(),
      etfName: String(f.etfName || ''), indexName: String(f.indexName || ''),
      valuationType: String(f.valuationType || ''), valuationBoard: String(f.valuationBoard || ''),
      valuationName: String(f.valuationName || ''), proxyCode: String(f.proxyCode || '').trim(),
      proxyLabel: String(f.proxyLabel || ''),
      archived: !!f.archived, addedDate: String(f.addedDate || '')
    };
  }
  function normalizePortfolio(p) {
    p = p && typeof p === 'object' ? p : {};
    if (!Array.isArray(p.funds)) p.funds = [];
    if (!Array.isArray(p.openings)) p.openings = [];
    if (!Array.isArray(p.trades)) p.trades = [];
    if (!p.version) p.version = 2;
    p.funds = p.funds.filter(function (f) { return f && f.code; }).map(normalizeFund);
    p.openings = p.openings.filter(function (o) { return o && o.code; }).map(function (o) {
      return {
        code: String(o.code), amount: num(o.amount), holdingProfit: num(o.holdingProfit), yesterdayPnl: num(o.yesterdayPnl),
        date: String(o.date || p.openingDate || ''), note: String(o.note || ''),
        snapshot: o.snapshot === true || String(o.note || '').indexOf('期初快照') >= 0
      };
    });
    p.trades = p.trades.filter(function (t) { return t && t.code; }).map(function (t) {
      const type = ['buy', 'sell', 'dividend', 'calibrate'].indexOf(String(t.type || '').toLowerCase()) >= 0 ? String(t.type).toLowerCase() : 'buy';
      const x = {
        id: String(t.id || uid('tr')), date: String(t.date || ''), code: String(t.code), type: type,
        amount: num(t.amount), profit: num(t.profit), note: String(t.note || ''), createdAt: toTimeMs(t.createdAt, t.date)
      };
      if (t.yesterdayPnl !== undefined && t.yesterdayPnl !== null && t.yesterdayPnl !== '') x.yesterdayPnl = num(t.yesterdayPnl);
      return x;
    });
    return p;
  }
  function normalizePlan(p) {
    p = p && typeof p === 'object' ? p : {};
    if (!Array.isArray(p.targets)) p.targets = [];
    p.targets = p.targets.filter(function (t) { return t && t.code; }).map(function (t) {
      const x = { code: String(t.code), weight: num(t.weight) };
      if (t.strategyType) x.strategyType = String(t.strategyType);
      return x;
    });
    p.minCashReserve = Math.max(0, num(p.minCashReserve) || 0);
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
    return p;
  }
  function normalizeWatchlist(w) {
    if (!Array.isArray(w)) return [];
    return w.filter(function (x) { return x && x.code && x.market; }).map(function (x) {
      return { code: String(x.code), name: String(x.name || x.code), market: String(x.market).toLowerCase(), kind: String(x.kind || 'stock'), typeLabel: String(x.typeLabel || '') };
    });
  }
  // 迁移：旧版直接编辑 config.holdings 的持仓若账本中不存在，自动补为基金档案 + 期初快照
  function ensureLedger(data) {
    const cfg = data.config, pf = data.portfolio;
    const baseDate = String(pf.openingDate || cfg.holdingsBaseDate || todayStr());
    if (!pf.openingDate) pf.openingDate = baseDate;
    if (!cfg.holdingsBaseDate) cfg.holdingsBaseDate = baseDate;
    let changed = false;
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
        ['valuationType', 'valuationBoard', 'valuationName', 'proxyCode', 'proxyLabel'].forEach(function (k) {
          if (!f[k] && h[k]) { f[k] = h[k]; changed = true; }
        });
      }
    });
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
      let p = positions[t.code];
      if (!p) { p = { code: t.code, amount: 0, holdingProfit: 0, yesterdayPnl: 0 }; positions[t.code] = p; }
      const amt = num(t.amount);
      if (t.type === 'buy') { p.amount += Math.max(0, amt); }
      else if (t.type === 'dividend') { p.amount += amt; if (p.amount < 0) p.amount = 0; }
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
        holdings.push({
          code: f.code, name: f.name, group: f.group, amount: p.amount, holdingProfit: p.holdingProfit, yesterdayPnl: p.yesterdayPnl,
          etfCode: f.etfCode, lookthroughCode: f.lookthroughCode, etfName: f.etfName, indexName: f.indexName,
          valuationType: f.valuationType, valuationBoard: f.valuationBoard, valuationName: f.valuationName,
          proxyCode: f.proxyCode, proxyLabel: f.proxyLabel
        });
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
      cash: 0, band: 3, minDiff: 200, minTrade: 100, maxOrders: 4, enableShortTerm: true, feeGuardDays: 0,
      attackRatio: 1, neutralRatio: 0.85, defenseRatio: 0.7, defenseNoBuy: true, takeProfitEnabled: true,
      riskPerTradePct: 0.0075, maxDailyRiskPct: 0.02, maxFundPct: 25, maxClusterPct: 35,
      dailyLossLimitPct: 0.02, weeklyLossLimitPct: 0.05, monthlyLossLimitPct: 0.10,
      minCashReserve: 0, assetHistory: [], takeProfitDone: {},
      targets: [], isDefault: true
    };
  }
  function blankData() {
    return {
      config: blankConfig(), portfolio: blankPortfolio(), plan: normalizePlan(blankPlan()), watchlist: []
    };
  }
  function targetSum(targets) {
    return (targets || []).reduce(function (a, t) { return a + num(t && t.weight); }, 0);
  }
  global.QPLedger = {
    todayStr: todayStr, toTimeMs: toTimeMs, uid: uid, migrateValuation: migrateValuation, normalizeHolding: normalizeHolding,
    normalizeFund: normalizeFund, normalizeConfig: normalizeConfig, normalizePortfolio: normalizePortfolio,
    normalizePlan: normalizePlan, normalizeWatchlist: normalizeWatchlist,
    ensureLedger: ensureLedger, recalculate: recalculate, blankData: blankData, targetSum: targetSum,
    LEGACY_BOARD: LEGACY_BOARD
  };
})(window);
