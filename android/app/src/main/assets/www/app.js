/* 枢机 QuantPivot Android — 移动端 H5 界面与交互（v1.1 独立版：本机账本 + 规则复算 + 研究/回测 + 局域网同步） */
(function (global) {
  'use strict';
  const Q = window.QP;
  const L = window.QPLedger;
  const Bridge = Q.getBridge();
  const APP_VERSION = '1.4.1';
  const SYNC_SCHEMA_VERSION = 1; // 与桌面 v4.4 相同的同步负载结构（新增只读 researchSnapshot 透传，向后兼容）；Android v1.4.1 起展示桌面研究快照

  const S = function (inner) {
    return '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">' + inner + '</svg>';
  };
  const ICONS = {
    overview: S('<rect x="3" y="3" width="7.5" height="7.5" rx="2"/><rect x="13.5" y="3" width="7.5" height="7.5" rx="2"/><rect x="3" y="13.5" width="7.5" height="7.5" rx="2"/><rect x="13.5" y="13.5" width="7.5" height="7.5" rx="2"/>'),
    market: S('<circle cx="11" cy="11" r="6.8"/><path d="m20 20-3.6-3.6"/><path d="M7.6 12.6h2l1.2-3 2 4.4 1.2-2.2h2.3"/>'),
    holdings: S('<path d="M4 7.5A2.5 2.5 0 0 1 6.5 5h11A2.5 2.5 0 0 1 20 7.5v9a2.5 2.5 0 0 1-2.5 2.5h-11A2.5 2.5 0 0 1 4 16.5z"/><path d="M4 9h16"/><path d="M15 13.5h3.5"/>'),
    action: S('<rect x="5" y="4" width="14" height="17" rx="3"/><path d="M9 4.5h6v3H9z"/><path d="m8.8 12.4 2 2 4-4.2"/><path d="M8.8 17.3h6.4"/>'),
    research: S('<path d="M4 19V5"/><path d="M4 19h16"/><path d="m7 15 3.2-3.6 2.6 2.2L17 8"/><path d="M14.5 8H17v2.5"/>'),
    settings: S('<path d="M4 7h9"/><path d="M17 7h3"/><circle cx="15" cy="7" r="2"/><path d="M4 17h3"/><path d="M11 17h9"/><circle cx="9" cy="17" r="2"/><path d="M4 12h5"/><path d="M13 12h7"/><circle cx="11" cy="12" r="2"/>'),
    refresh: S('<path d="M20 12a8 8 0 0 1-13.7 5.6"/><path d="M4 12a8 8 0 0 1 13.7-5.6"/><path d="M17.7 3.6v3.2h-3.2"/><path d="M6.3 20.4v-3.2h3.2"/>'),
    search: S('<circle cx="11" cy="11" r="7"/><path d="m20 20-3.6-3.6"/>'),
    close: S('<path d="M6 6l12 12M18 6L6 18"/>'),
    chevron: S('<path d="m9 6 6 6-6 6"/>'),
    chevronDown: S('<path d="m6 9 6 6 6-6"/>'),
    clock: S('<circle cx="12" cy="12" r="8.5"/><path d="M12 7.5V12l3 1.8"/>'),
    info: S('<circle cx="12" cy="12" r="8.5"/><path d="M12 11v5"/><path d="M12 7.8h.01"/>'),
    check: S('<path d="m5 12.5 4.5 4.5L19 7"/>'),
    x: S('<path d="M6 6l12 12M18 6L6 18"/>'),
    copy: S('<rect x="8" y="8" width="11" height="12" rx="2"/><path d="M16 8V6a2 2 0 0 0-2-2H6a2 2 0 0 0-2 2v9a2 2 0 0 0 2 2h2"/>'),
    shield: S('<path d="M12 3.5 19 6v5.5c0 4.3-2.8 7.4-7 8.9-4.2-1.5-7-4.6-7-8.9V6z"/><path d="M9 12.3l2 2 4-4.2"/>'),
    lock: S('<rect x="5" y="10" width="14" height="10" rx="2.5"/><path d="M8.5 10V7.5a3.5 3.5 0 0 1 7 0V10"/>'),
    download: S('<path d="M12 4v11"/><path d="m8 11 4 4 4-4"/><path d="M5 19h14"/>'),
    upload: S('<path d="M12 16V5"/><path d="m8 9 4-4 4 4"/><path d="M5 19h14"/>'),
    trash: S('<path d="M5 7h14"/><path d="M9 7V5h6v2"/><path d="m7 7 .8 12h8.4L17 7"/><path d="M10 11v4M14 11v4"/>'),
    alert: S('<path d="M12 4.5 20 19H4z"/><path d="M12 10v4"/><path d="M12 16.5h.01"/>'),
    arrowRight: S('<path d="M5 12h14"/><path d="m14 7 5 5-5 5"/>')
  };

  const TAB_INFO = {
    overview: { label: '总览', title: '总览', subtitle: '大盘温度与持仓估算' },
    market: { label: '行情', title: '行情', subtitle: 'A股 · ETF · 场外基金 · 美股' },
    holdings: { label: '持仓', title: '持仓', subtitle: '场外基金 · 本机账本' },
    action: { label: '操作', title: '操作', subtitle: '今日操作单 · 规则复算' },
    research: { label: '研究', title: '研究', subtitle: '信号 · 回测 · 复盘 · 资讯 · 桌面研究' },
    settings: { label: '设置', title: '设置', subtitle: '账本 · 规则 · 数据 · 关于' }
  };
  const DEFAULT_BT_TARGET = { market: 'sh', code: '000300', name: '沪深300', kind: 'index', typeLabel: '指数' };
  const BT_STRATS = ['趋势波段', '20日突破', '回踩均线'];
  const BT_BAR_OPTIONS = [120, 250, 320, 500];
  const BT_FEE_OPTIONS = [0, 0.05, 0.1, 0.25];
  const BT_FEE_MODES = [['simple', '双边固定'], ['fund', '基金申赎分档']];
  const BT_FUND_FEE_DEFAULTS = { buyFeePct: 0.15, redeemLt7: 1.5, redeemLt30: 1.0, redeemLt180: 0.5, redeemGe180: 0 };
  const BT_SPLIT_OPTIONS = [60, 70, 80];
  const FEE_CALC_DEFAULT = { amount: 10000, kind: 'stock', side: 'buy', commissionPct: 0.025, minCommission: 5, stampPct: 0.05, transferPct: 0.001 };
  const ORDER_STATUS = {
    ok: { label: '可执行', cls: 'accent' },
    preschedule: { label: '预排', cls: 'info' },
    review: { label: '待复核', cls: 'warn' },
    locked: { label: '已冻结', cls: 'fail' },
    blocked: { label: '未通过', cls: 'fail' }
  };

  const state = {
    tab: 'overview',
    loaded: false,
    refreshing: false,
    error: '',
    refreshError: '',
    snapshot: null,
    planResult: null,
    data: { config: null, portfolio: null, plan: null, watchlist: [], researchPool: null, researchSnapshot: null },
    lastFetchAt: 0,
    fromCache: false,
    usQuotes: {},
    watchQuotes: {},
    search: { query: '', results: [], loading: false, seq: 0 },
    sheet: null,
    sheetSeq: 0,
    secrets: { ths: false, tushare: false },
    device: {},
    pendingRender: false,
    appPaused: false,
    holdSort: 'amount',
    holdView: 'holdings',
    needsOnboarding: false,
    orderState: { items: {} },
    rollbackInfo: null,
    sync: { running: false, info: null },
    rpSearch: { query: '', results: [], loading: false, seq: 0 },
    btSearch: { query: '', results: [], loading: false, seq: 0 },
    btDraft: null,
    feeCalc: null,
    research: {
      mode: 'signals', signals: null, scanning: false, scanSeq: 0, scanError: '', scanAt: '',
      backtest: { strategy: '趋势波段', target: Object.assign({}, DEFAULT_BT_TARGET), barsCount: 320, feePct: 0.25, feeMode: 'simple', buyFeePct: 0.15, redeemLt7: 1.5, redeemLt30: 1.0, redeemLt180: 0.5, redeemGe180: 0, splitPct: 70, bars: null, barsSource: '', loading: false, error: '', cache: {}, seq: 0 },
      news: null, newsLoading: false, newsError: '', newsAt: '',
      review: null
    },
    kline: null,
    fundTop10: {},
    annBusy: false, annMsg: '', annAutoTried: false
  };

  function $(id) { return document.getElementById(id); }
  let toastTimer = null;
  function toast(msg) {
    const el = $('toast');
    if (!el) return;
    el.textContent = msg;
    el.classList.add('show');
    if (toastTimer) clearTimeout(toastTimer);
    toastTimer = setTimeout(function () { el.classList.remove('show'); }, 2300);
  }
  function setSplashText(t) { const el = $('splash-text'); if (el) el.textContent = t; }
  function hideSplash() { const el = $('splash'); if (el) el.classList.add('hidden'); }
  function updateProgress(on) { const el = $('top-progress'); if (el) el.classList.toggle('active', !!on); }
  function pill(text, cls) { return '<span class="pill ' + (cls || 'neutral') + '">' + Q.esc(text) + '</span>'; }
  function dotPill(text, cls) { return '<span class="pill ' + (cls || 'neutral') + '"><i class="dot"></i>' + Q.esc(text) + '</span>'; }
  function pctHtml(v, digits) { return '<span class="pct-text ' + Q.clsOf(v) + '">' + Q.fmtPct(v, digits) + '</span>'; }
  function pctInline(v) { return '<span class="' + Q.clsOf(v) + '">' + Q.fmtPct(v) + '</span>'; }
  function bandCls(band) { return band === '进攻' ? 'attack' : (band === '防守' ? 'defense' : 'neutralband'); }
  function dataCls(level) { return level === 'PASS' ? 'pass' : (level === 'FAIL' ? 'fail' : 'warn'); }

  // ---------------- persistence ----------------
  function readLocalJson(name) {
    try {
      const s = Bridge.loadData(name);
      if (!s) return null;
      return JSON.parse(s);
    } catch (e) { return null; }
  }
  function writeLocalJson(name, obj) {
    try { Bridge.saveData(name, typeof obj === 'string' ? obj : JSON.stringify(obj)); } catch (e) { /* ignore */ }
  }
  function normalizeConfig(cfg) { return L.normalizeConfig(cfg); }
  function normalizePlan(p) { return L.normalizePlan(p); }
  function normalizePortfolio(p) { return L.normalizePortfolio(p); }
  function normalizeWatchlist(w) { return L.normalizeWatchlist(w); }
  function normalizeResearchPool(w) {
    if (!Array.isArray(w)) return [];
    const seen = {}, out = [];
    w.forEach(function (x) {
      if (!x || !x.code) return;
      const market = String(x.market || '').toLowerCase();
      if (!market) return;
      const key = market + '|' + String(x.code);
      if (seen[key]) return; seen[key] = true;
      const o = { code: String(x.code), name: String(x.name || x.code), market: market, kind: String(x.kind || 'stock'), typeLabel: String(x.typeLabel || '') };
      ['etfCode', 'proxyCode', 'proxyLabel', 'etfName', 'indexName', 'group'].forEach(function (k) { if (x[k]) o[k] = String(x[k]); });
      out.push(o);
    });
    return out;
  }
  function normalizeData() {
    state.data.config = normalizeConfig(state.data.config);
    state.data.portfolio = normalizePortfolio(state.data.portfolio);
    state.data.plan = normalizePlan(state.data.plan);
    state.data.watchlist = normalizeWatchlist(state.data.watchlist);
    if (Array.isArray(state.data.researchPool)) state.data.researchPool = normalizeResearchPool(state.data.researchPool);
    if (!state.data.researchSnapshot || typeof state.data.researchSnapshot !== 'object' || !state.data.researchSnapshot.schemaVersion) state.data.researchSnapshot = null;
  }
  function saveConfig() { writeLocalJson('config.json', state.data.config); }
  function savePortfolio() { writeLocalJson('portfolio.json', state.data.portfolio); }
  function savePlanCfg() { writeLocalJson('plan.json', state.data.plan); }
  function saveWatchlist() { writeLocalJson('watchlist.json', state.data.watchlist); }
  function saveResearchPool() { writeLocalJson('research_pool.json', state.data.researchPool || []); }
  function saveResearchSnapshot() { if (state.data.researchSnapshot) writeLocalJson('research_snapshot.json', state.data.researchSnapshot); }
  function saveAllData() { saveConfig(); savePortfolio(); savePlanCfg(); saveWatchlist(); }

  // ---- 回测自定义设置（标的 / K线根数 / 手续费 / 样本切分），仅保存在本机 ----
  function normalizeBtTarget(t) {
    const src = t || {};
    const market = String(src.market || '').toLowerCase();
    const code = String(src.code || '').trim();
    if (['sh', 'sz', 'bj', 'jj'].indexOf(market) < 0 || !/^\d{6}$/.test(code)) return null;
    const out = { market: market, code: code, name: String(src.name || code), kind: String(src.kind || (market === 'jj' ? 'fund' : 'stock')), typeLabel: String(src.typeLabel || '') };
    ['etfCode', 'proxyCode', 'proxyLabel', 'etfName', 'indexName', 'group'].forEach(function (k) { if (src[k]) out[k] = String(src[k]); });
    return out;
  }
  function normalizeBtSettings(x) {
    const o = x || {};
    const barsN = Math.round(Number(o.barsCount));
    const fee = Number(o.feePct);
    const split = Math.round(Number(o.splitPct));
    function pct(v, dft) { const n = Number(v); return (Q.finite(n) && n >= 0 && n <= 5) ? n : dft; }
    return {
      target: normalizeBtTarget(o.target) || Object.assign({}, DEFAULT_BT_TARGET),
      barsCount: (Q.finite(barsN) && barsN >= 60 && barsN <= 600) ? barsN : 320,
      feePct: (Q.finite(fee) && fee >= 0 && fee <= 2) ? fee : 0.25,
      feeMode: o.feeMode === 'fund' ? 'fund' : 'simple',
      buyFeePct: pct(o.buyFeePct, BT_FUND_FEE_DEFAULTS.buyFeePct),
      redeemLt7: pct(o.redeemLt7, BT_FUND_FEE_DEFAULTS.redeemLt7),
      redeemLt30: pct(o.redeemLt30, BT_FUND_FEE_DEFAULTS.redeemLt30),
      redeemLt180: pct(o.redeemLt180, BT_FUND_FEE_DEFAULTS.redeemLt180),
      redeemGe180: pct(o.redeemGe180, BT_FUND_FEE_DEFAULTS.redeemGe180),
      splitPct: (Q.finite(split) && split >= 50 && split <= 85) ? split : 70
    };
  }
  function btFeeLabel(v) {
    const n = Number(v);
    if (!Q.finite(n) || n === 0) return '0%（不计费用）';
    return String(Math.round(n * 100) / 100) + '%';
  }
  function btFeeModeLabel(mode) { return mode === 'fund' ? '基金申赎分档' : '双边固定'; }
  function btFeeSummary(o) {
    const x = o || {};
    if (x.feeMode === 'fund') {
      return '基金申赎（申购 ' + btFeeLabel(x.buyFeePct) + '，赎回 <7天 ' + btFeeLabel(x.redeemLt7) + ' / 7–30天 ' + btFeeLabel(x.redeemLt30) + ' / 30–180天 ' + btFeeLabel(x.redeemLt180) + ' / ≥180天 ' + btFeeLabel(x.redeemGe180) + '）';
    }
    return '双边各 ' + btFeeLabel(x.feePct);
  }
  function btTargetKline(t) {
    if (!t || !/^\d{6}$/.test(String(t.code || ''))) return null;
    const market = String(t.market || '').toLowerCase();
    const code = String(t.code);
    if (market === 'sh' || market === 'sz') {
      return { secid: (market === 'sh' ? '1.' : '0.') + code, sina: market + code, sym: market + code };
    }
    if (market === 'bj') return { secid: '0.' + code, sina: 'bj' + code, sym: 'bj' + code };
    if (market === 'jj') {
      const h = ((state.data.config && state.data.config.holdings) || []).filter(function (x) { return x && String(x.code) === code; })[0] || {};
      const px = Q.resolveProxy(Object.assign({}, h, t, { code: code }));
      if (!px) return null;
      return { secid: px.secid, sina: px.sina, sym: px.sym, proxyLabel: px.label || px.code };
    }
    return null;
  }
  function loadSavedBtSettings() {
    const saved = readLocalJson('research_bt.json');
    const st = normalizeBtSettings(saved);
    const B = state.research.backtest;
    B.target = st.target; B.barsCount = st.barsCount; B.feePct = st.feePct; B.splitPct = st.splitPct;
    B.feeMode = st.feeMode; B.buyFeePct = st.buyFeePct; B.redeemLt7 = st.redeemLt7; B.redeemLt30 = st.redeemLt30; B.redeemLt180 = st.redeemLt180; B.redeemGe180 = st.redeemGe180;
    if (saved && BT_STRATS.indexOf(saved.strategy) >= 0) B.strategy = saved.strategy;
  }
  function saveBtSettings() {
    const B = state.research.backtest;
    writeLocalJson('research_bt.json', { target: B.target, barsCount: B.barsCount, feePct: B.feePct, splitPct: B.splitPct, strategy: B.strategy,
      feeMode: B.feeMode, buyFeePct: B.buyFeePct, redeemLt7: B.redeemLt7, redeemLt30: B.redeemLt30, redeemLt180: B.redeemLt180, redeemGe180: B.redeemGe180 });
  }

  // ---- v1.2.3 自定义研究池：信号中心只扫描研究池里的标的，可任意增删/搜索添加，不改动持仓与自选 ----
  function poolKey(x) { return String((x && x.market) || '').toLowerCase() + '|' + String((x && x.code) || ''); }
  function holdingToPoolItem(h) {
    return {
      code: String(h.code), name: String(h.name || h.code), market: 'jj', kind: 'fund', typeLabel: '持仓基金',
      etfCode: h.etfCode || '', proxyCode: h.proxyCode || '', proxyLabel: h.proxyLabel || '', etfName: h.etfName || '', indexName: h.indexName || '', group: h.group || ''
    };
  }
  function deriveResearchPool(data) {
    data = data || state.data || {};
    const out = [], seen = {};
    function add(it) { if (!it || !it.code) return; const k = poolKey(it); if (seen[k]) return; seen[k] = true; out.push(it); }
    ((data.config && data.config.holdings) || []).forEach(function (h) { add(holdingToPoolItem(h)); });
    (data.watchlist || []).forEach(function (w) { add({ code: w.code, name: w.name, market: w.market, kind: w.kind || 'stock', typeLabel: w.typeLabel || '' }); });
    return normalizeResearchPool(out);
  }
  function mergeResearchPool(items) {
    const pool = normalizeResearchPool(state.data.researchPool || []);
    const seen = {}; pool.forEach(function (x) { seen[poolKey(x)] = true; });
    let added = 0;
    (items || []).forEach(function (it) {
      if (!it || !it.code) return;
      const k = poolKey(it); if (seen[k]) return;
      seen[k] = true; pool.push(it); added++;
    });
    state.data.researchPool = normalizeResearchPool(pool);
    saveResearchPool();
    return added;
  }
  function researchPoolChanged() {
    state.research.scanSeq++; state.research.signals = null; state.research.scanning = false; state.research.scanError = ''; state.research.scanAt = '';
    if (state.tab === 'research') ensureResearch();
  }
  function keyRefersCodes(key, removed) {
    return String(key || '').split('|').some(function (seg) { return Object.prototype.hasOwnProperty.call(removed, seg); });
  }
  function sanitizeStoredState(obj) {
    if (!obj || !obj.config || !obj.portfolio || !obj.plan) return false;
    const d = {
      config: normalizeConfig(JSON.parse(JSON.stringify(obj.config))),
      portfolio: normalizePortfolio(JSON.parse(JSON.stringify(obj.portfolio))),
      plan: normalizePlan(JSON.parse(JSON.stringify(obj.plan))),
      watchlist: normalizeWatchlist(JSON.parse(JSON.stringify(obj.watchlist || [])))
    };
    const res = L.sanitizeDemoData(d);
    if (!res.changed) return false;
    obj.config = d.config; obj.portfolio = d.portfolio; obj.plan = d.plan; obj.watchlist = d.watchlist;
    return true;
  }
  // 演示数据清理后，全盘同步清理其他本机缓存/历史/回滚点/同步基线，防止演示记录从旧快照或撤销里复活
  function scrubCachesAfterDemoCleanup(removedCodes) {
    const removed = {}; (removedCodes || []).forEach(function (c) { removed[String(c)] = true; });
    const hasRemoved = Object.keys(removed).length > 0;
    if (hasRemoved && Array.isArray(state.data.researchPool)) {
      const before = state.data.researchPool.length;
      state.data.researchPool = state.data.researchPool.filter(function (x) { return !(x && removed[String(x.code)]); });
      if (state.data.researchPool.length !== before) saveResearchPool();
    }
    if (hasRemoved && state.orderState && state.orderState.items) {
      let changed = false;
      Object.keys(state.orderState.items).forEach(function (k) { if (keyRefersCodes(k, removed)) { delete state.orderState.items[k]; changed = true; } });
      if (changed) saveOrderState();
    }
    for (let i = 0; i < RB_COUNT; i++) {
      const rb = readRollback(i);
      if (!rb || !rb.data) continue;
      let changed = sanitizeStoredState(rb.data);
      if (hasRemoved && Array.isArray(rb.data.researchPool)) {
        const n = rb.data.researchPool.length;
        rb.data.researchPool = rb.data.researchPool.filter(function (x) { return !(x && removed[String(x.code)]); });
        if (rb.data.researchPool.length !== n) changed = true;
      }
      if (changed) writeLocalJson('rollback_' + i + '.json', rb);
    }
    const base = readLocalJson('sync_base.json');
    if (base && base.data && sanitizeStoredState(base.data)) writeLocalJson('sync_base.json', base);
    if (hasRemoved && state.snapshot) {
      rebaseSnapshot();
      writeLocalJson('snapshot_cache.json', state.snapshot);
    }
    if (hasRemoved) { state.research.scanSeq++; state.research.signals = null; state.research.scanning = false; state.research.scanError = ''; state.research.scanAt = ''; }
    return hasRemoved;
  }
  function loadOrderState() {
    const st = readLocalJson('order_state.json');
    state.orderState = st && st.items && typeof st.items === 'object' ? st : { items: {} };
  }
  function saveOrderState() { writeLocalJson('order_state.json', state.orderState); }

  // ---- 自动回滚点（最近 5 个，保存在应用私有目录，不随备份/同步外传） ----
  const RB_COUNT = 5;
  function readRollback(i) { return readLocalJson('rollback_' + i + '.json'); }
  function refreshRollbackInfo() {
    const rb = readRollback(0);
    state.rollbackInfo = rb ? { at: rb.at, reason: rb.reason } : null;
  }
  function pushRollback(reason) {
    try {
      for (let i = RB_COUNT - 1; i >= 1; i--) {
        const prev = readRollback(i - 1);
        if (prev) writeLocalJson('rollback_' + i + '.json', prev);
      }
      const snap = {
        at: new Date().toISOString(), reason: reason || '修改账本',
        data: { config: JSON.parse(JSON.stringify(state.data.config)), portfolio: JSON.parse(JSON.stringify(state.data.portfolio)), plan: JSON.parse(JSON.stringify(state.data.plan)), watchlist: JSON.parse(JSON.stringify(state.data.watchlist)) }
      };
      writeLocalJson('rollback_0.json', snap);
      refreshRollbackInfo();
    } catch (e) { /* 回滚点失败不阻断主流程 */ }
  }
  function restoreRollback() {
    const rb = readRollback(0);
    if (!rb || !rb.data || !rb.data.config) { toast('暂无可撤销的修改'); return; }
    pushRollback('撤销：' + (rb.reason || '上一修改')); // 让当前状态也能找回
    // pushRollback 已把旧 slot0 移到 slot1；重新读 slot1 作为要恢复的内容
    const target = readRollback(1) || rb;
    state.data.config = normalizeConfig(JSON.parse(JSON.stringify(target.data.config)));
    state.data.portfolio = normalizePortfolio(JSON.parse(JSON.stringify(target.data.portfolio)));
    state.data.plan = normalizePlan(JSON.parse(JSON.stringify(target.data.plan)));
    state.data.watchlist = normalizeWatchlist(JSON.parse(JSON.stringify(target.data.watchlist)));
    const rbClean = L.sanitizeDemoData(state.data);
    L.ensureLedger(state.data); L.recalculate(state.data); saveAllData();
    if (Array.isArray(target.data.researchPool)) {
      state.data.researchPool = normalizeResearchPool(target.data.researchPool);
      if (rbClean.removedCodes.length) state.data.researchPool = state.data.researchPool.filter(function (x) { return !rbClean.removedCodes.some(function (c) { return x && String(x.code) === String(c); }); });
      saveResearchPool();
    }
    scrubCachesAfterDemoCleanup(rbClean.removedCodes);
    applyTheme(); rebaseSnapshot(); recomputePlan(); renderAll(false);
    toast('已撤销「' + (rb.reason || '上一修改') + '」');
  }

  // 本机账本改动后的统一提交：重算持仓 → 保存 → 重算快照（离线也可用）→ 重算操作单
  function persistLedgerAndRefresh(refreshNet) {
    L.recalculate(state.data);
    saveConfig(); savePortfolio(); savePlanCfg();
    rebaseSnapshot();
    recomputePlan();
    renderAll(false);
    if (refreshNet) refresh();
  }
  function rebaseSnapshot() {
    const snap = state.snapshot;
    if (!snap) return;
    const cfg = state.data.config || {};
    const oldBy = {};
    (snap.funds || []).forEach(function (f) { oldBy[f.code] = f; });
    const funds = (cfg.holdings || []).map(function (h) {
      const old = oldBy[h.code];
      let pct = old && old.valuationType === h.valuationType && String(old.etfCode || '') === String(h.etfCode || '') ? Q.num(old.pct) : NaN;
      if (h.valuationType === 'etf' && old && old.etfCode !== h.etfCode) pct = NaN;
      const vt = h.valuationType || Q.valuationTypeOf(h);
      let basis = Q.valuationLabelOf(h), quoteKind = '不估值';
      if (vt === 'etf') { basis = '场内ETF'; quoteKind = '场内ETF'; }
      else if (vt === 'ndx') { quoteKind = '指数'; }
      else if (vt === 'board') { quoteKind = '板块估算'; basis = h.valuationName || '板块均值'; }
      if (!old && Q.finite(pct)) pct = NaN;
      return {
        code: h.code, name: h.name, group: h.group, amount: Q.num(h.amount), holdingProfit: Q.num(h.holdingProfit),
        yesterdayPnl: Q.num(h.yesterdayPnl), etfCode: h.etfCode, etfName: h.etfName, indexName: h.indexName,
        pct: pct, basis: basis, quoteKind: quoteKind, valuationType: vt,
        todayPnl: Q.finite(pct) ? Q.num(h.amount) * pct / 100 : NaN
      };
    });
    let total = 0, today = 0, profit = 0, yest = 0;
    funds.forEach(function (f) { if (f.amount <= 0) return; total += f.amount; if (Q.finite(f.todayPnl)) today += f.todayPnl; profit += f.holdingProfit; yest += f.yesterdayPnl; });
    snap.funds = funds; snap.fundsTotal = total; snap.fundsTodayPnl = today; snap.fundsProfit = profit; snap.fundsYesterdayPnl = yest;
    snap.holdingsBaseDate = cfg.holdingsBaseDate || '';
  }

  function kindLabel(market, kind) {
    if (kind === 'index') return market === 'us' ? '美股指数' : '指数';
    if (kind === 'etf') return market === 'us' ? '美股 ETF' : 'ETF';
    if (kind === 'fund') return '场外基金';
    if (market === 'us') return '美股';
    if (market === 'bj') return '北交所';
    return 'A股';
  }

  // ---------------- theme / secrets / device ----------------
  function resolveTheme() {
    const pref = (state.data.config && state.data.config.theme) || 'system';
    if (pref === 'light' || pref === 'dark') return pref;
    try {
      if (window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches) return 'dark';
    } catch (e) { /* ignore */ }
    return 'light';
  }
  function applyTheme() {
    const resolved = resolveTheme();
    state.themeResolved = resolved;
    document.documentElement.setAttribute('data-theme', resolved);
    const meta = document.querySelector('meta[name="theme-color"]');
    if (meta) meta.setAttribute('content', resolved === 'dark' ? '#080D17' : '#F3F6FB');
    try { Bridge.setThemeChrome(resolved === 'dark'); } catch (e) { /* ignore */ }
  }
  function refreshSecrets() {
    try {
      const raw = Bridge.getSecretStatus ? Bridge.getSecretStatus() : '{}';
      const s = JSON.parse(raw || '{}');
      state.secrets = { ths: !!s.ths, tushare: !!s.tushare };
    } catch (e) { state.secrets = { ths: false, tushare: false }; }
  }
  function refreshDevice() {
    try { state.device = JSON.parse(Bridge.getDeviceInfo ? Bridge.getDeviceInfo() : '{}') || {}; }
    catch (e) { state.device = {}; }
  }

  // ---------------- fetch orchestration ----------------
  function recomputePlan() {
    const d = state.data;
    if (!d || !d.config) { state.planResult = null; return; }
    const cleanRes = L.sanitizeDemoData ? L.sanitizeDemoData(d) : { changed: false, removedCodes: [] };
    if (cleanRes.changed) {
      L.ensureLedger(d);
      L.recalculate(d);
      saveAllData();
      scrubCachesAfterDemoCleanup(cleanRes.removedCodes);
    }
    if (d.plan && d.plan.takeProfitDone && typeof d.plan.takeProfitDone === 'object') {
      const active = {};
      (d.config.holdings || []).forEach(function (h) { if (h && h.code && (Q.num(h.amount) || 0) > 0.005) active[h.code] = true; });
      Object.keys(d.plan.takeProfitDone).forEach(function (c) { if (!active[c]) delete d.plan.takeProfitDone[c]; });
    }
    state.planResult = Q.buildPlan(state.snapshot, d, Q.beijingNow());
    if (state.planResult && state.planResult.planMutated) savePlanCfg();
  }
  async function refresh() {
    if (state.refreshing || !state.data.config) return;
    state.refreshing = true;
    updateProgress(true);
    if (!state.loaded) {
      setSplashText('正在获取实时行情…');
      $('splash').classList.remove('hidden');
    }
    renderTopbar();
    let ok = false;
    try {
      const snapPromise = Q.fetchSnapshot(state.data.config);
      fetchMarketExtras();
      const snap = await snapPromise;
      state.snapshot = snap;
      state.lastFetchAt = Date.now();
      state.fromCache = false;
      state.refreshError = '';
      state.error = '';
      recomputePlan();
      writeLocalJson('snapshot_cache.json', snap);
      ok = true;
      if (typeof maybeRefreshAnnouncements === 'function') maybeRefreshAnnouncements();
    } catch (err) {
      state.refreshError = '刷新失败：' + (err && err.message ? err.message : String(err));
      if (!state.snapshot) state.error = state.refreshError;
    }
    state.refreshing = false;
    updateProgress(false);
    if (!state.loaded) state.loaded = true;
    renderTopbar();
    renderAll(false);
    hideSplash();
    if (ok === false && state.snapshot) toast('刷新失败，当前显示缓存行情');
    if (state.sheet) renderSheet();
  }

  async function fetchMarketExtras() {
    await Promise.allSettled([fetchUsQuotes(), fetchWatchQuotes()]);
  }
  async function fetchUsQuotes() {
    const syms = ['usNDX', 'usINX', 'us.DJI'];
    try {
      const r = await Q.nativeFetch('https://qt.gtimg.cn/q=' + syms.join(','), { headers: { Referer: 'https://gu.qq.com/' }, charset: 'GBK', timeout: 10000 });
      if (!r.ok) return;
      const map = Q.parseTencentMap(r.body);
      const keys = ['NDX', 'SPX', 'DJI'];
      const out = {};
      for (let i = 0; i < syms.length; i++) {
        const q = Q.parseTencentLine(syms[i], map[syms[i]]);
        if (q && q.ok) {
          if (keys[i] === 'SPX') q.code = 'SPX';
          q.kind = 'index';
          out[keys[i]] = q;
        }
      }
      state.usQuotes = out;
      softRender();
    } catch (e) { /* ignore */ }
  }
  function watchSymbol(it) {
    if (it.market === 'jj') return 'jj' + it.code;
    return Q.tencentSymbol(it.market, it.code);
  }
  async function fetchWatchQuotes() {
    const list = state.data.watchlist || [];
    if (!list.length) { state.watchQuotes = {}; return; }
    const syms = [];
    list.forEach(function (it) { const s = watchSymbol(it); if (syms.indexOf(s) < 0) syms.push(s); });
    try {
      const r = await Q.nativeFetch('https://qt.gtimg.cn/q=' + syms.join(','), { headers: { Referer: 'https://gu.qq.com/' }, charset: 'GBK', timeout: 10000 });
      if (!r.ok) return;
      const map = Q.parseTencentMap(r.body);
      const out = {};
      list.forEach(function (it) {
        const sym = watchSymbol(it);
        const q = Q.parseTencentLine(sym, map[sym]);
        if (q && q.ok) {
          q.code = it.code;
          if (!q.name) q.name = it.name;
          if (it.kind) q.kind = it.kind;
          out[sym] = q;
        }
      });
      state.watchQuotes = out;
      softRender();
    } catch (e) { /* ignore */ }
  }
  function softRender() {
    if (state.sheet) { state.pendingRender = true; return; }
    const ae = document.activeElement;
    if (ae && (ae.id === 'search-input' || ae.tagName === 'INPUT' || ae.tagName === 'TEXTAREA')) { state.pendingRender = true; return; }
    if (state.tab === 'market') {
      if (state.search.query.trim()) { renderAll(false); } else renderAll(false);
    }
  }

  // ---------------- shell rendering ----------------
  function renderTopbar() {
    const info = TAB_INFO[state.tab] || TAB_INFO.overview;
    let sub = info.subtitle;
    if (state.tab === 'overview' && state.snapshot) {
      const s = state.snapshot;
      const level = state.planResult ? state.planResult.dataStatus : 'PASS';
      sub = dotPill(Q.esc(s.phase || '—'), s.phase === '交易中' ? 'ok' : 'neutral') +
        ' ' + dotPill('数据 ' + level, dataCls(level)) +
        ' <span>更新 ' + Q.esc(s.time || '—') + '</span>';
    } else if (state.tab === 'action' && state.planResult) {
      const pr = state.planResult;
      sub = pill(pr.band + '档', bandCls(pr.band)) + ' ' + pill('数据 ' + pr.dataStatus, dataCls(pr.dataStatus)) + ' <span>仅复算</span>';
    } else if (state.tab === 'holdings') {
      const n = ((state.data.config && state.data.config.holdings) || []).length;
      sub = '<span>' + Q.esc(TAB_INFO.holdings.subtitle) + ' · ' + n + ' 只</span>';
    } else if (state.tab === 'research') {
      const rm = state.research.mode;
      const rmNames = { signals: '信号中心', backtest: '策略回测 · 防过拟合', review: '复盘', news: '资讯' };
      sub = '<span>' + Q.esc(rmNames[rm] || TAB_INFO.research.subtitle) + ' · 本机计算</span>';
    } else if (state.tab === 'settings') {
      sub = '<span>' + Q.esc(TAB_INFO.settings.subtitle) + '</span>';
    }
    const right = [];
    if (state.tab === 'holdings') {
      right.push('<button class="icon-btn" data-action="add-holding" aria-label="添加持仓">' + S('<path d="M12 5v14M5 12h14"/>') + '</button>');
    }
    if (state.tab === 'action' && state.planResult) {
      right.push('<button class="icon-btn" data-action="open-plan-settings" aria-label="规则与目标">' + ICONS.shield + '</button>');
      right.push('<button class="icon-btn" data-action="copy-plan" aria-label="复制操作单">' + ICONS.copy + '</button>');
    }
    right.push('<button class="icon-btn' + (state.refreshing ? ' is-spinning' : '') + '" data-action="refresh" aria-label="刷新行情">' + ICONS.refresh + '</button>');
    $('topbar').innerHTML =
      '<div class="topbar-title"><h1>' + Q.esc(info.title) + '</h1><div class="topbar-sub">' + sub + '</div></div>' +
      '<div class="topbar-actions">' + right.join('') + '</div>';
  }
  function renderBottomNav() {
    const tabs = ['overview', 'market', 'holdings', 'action', 'research', 'settings'];
    $('bottomnav').innerHTML = tabs.map(function (t) {
      const active = state.tab === t;
      return '<button class="nav-item' + (active ? ' active' : '') + '" data-tab="' + t + '" aria-label="' + TAB_INFO[t].label + '"' + (active ? ' aria-current="page"' : '') + '>' +
        ICONS[t] + '<span>' + TAB_INFO[t].label + '</span><i class="nav-dot"></i></button>';
    }).join('');
  }
  function errorCardHTML(msg) {
    return '<div class="stack"><section class="card error-card"><div class="empty-icon">' + ICONS.alert + '</div>' +
      '<h3>行情数据还不可用</h3><p>' + Q.esc(msg || '请检查手机网络后重试；本机缓存也会在此显示。') + '</p>' +
      '<button class="btn btn-primary" data-action="refresh">' + ICONS.refresh + '重新获取</button></section>' +
      '<div class="fineprint">数据来源：东方财富 / 腾讯 / 新浪</div></div>';
  }
  function skeletonHTML() {
    return '<div class="stack">' +
      '<div class="skeleton sk-hero"></div>' +
      '<div class="grid-2"><div class="skeleton sk-metric"></div><div class="skeleton sk-metric"></div><div class="skeleton sk-metric"></div><div class="skeleton sk-metric"></div></div>' +
      '<div class="skeleton sk-card"></div>' +
      '<div class="skeleton sk-card"></div>' +
      '</div>';
  }
  function mainHTML() {
    switch (state.tab) {
      case 'overview':
        if (!state.snapshot) return state.error ? errorCardHTML(state.error) : skeletonHTML();
        return renderOverview();
      case 'market':
        return renderMarket();
      case 'holdings':
        return renderHoldings();
      case 'action':
        if (!state.planResult) return state.error ? errorCardHTML(state.error) : skeletonHTML();
        return renderAction();
      case 'research':
        return renderResearch();
      case 'settings':
        return renderSettings();
      default:
        return '';
    }
  }
  function renderAll(resetScroll) {
    renderTopbar();
    renderBottomNav();
    const ae = document.activeElement;
    const typing = !!(ae && (ae.id === 'search-input' || ae.tagName === 'INPUT' || ae.tagName === 'TEXTAREA'));
    let secretDirty = false;
    if (state.tab === 'settings') {
      secretDirty = ['ths', 'tushare'].some(function (k) { const el = $('secret-input-' + k); return !!(el && el.value); });
    }
    if (state.sheet || typing || secretDirty) {
      state.pendingRender = true;
      return;
    }
    const y = window.scrollY;
    $('main').innerHTML = mainHTML();
    state.pendingRender = false;
    if (resetScroll) window.scrollTo(0, 0);
    else window.scrollTo(0, y);
  }
  function switchTab(tab) {
    if (!TAB_INFO[tab] || state.tab === tab) return;
    state.tab = tab;
    state.sheet = null;
    renderSheet();
    renderAll(true);
    if (tab === 'market' && (!Object.keys(state.usQuotes).length || !Object.keys(state.watchQuotes).length)) {
      fetchMarketExtras();
    }
    if (tab === 'research') ensureResearch();
  }

  // ---------------- overview ----------------
  function renderOverview() {
    const s = state.snapshot;
    const pr = state.planResult;
    const cfg = state.data.config || {};
    const score = Q.finite(Q.num(s.scTotal)) ? Math.round(Q.num(s.scTotal)) : null;
    const band = (pr && pr.band) ? pr.band : (s.band || '中性');
    const ratio = pr ? pr.targetRatio : (band === '进攻' ? Math.max(0, 1 - (Q.finite(Q.num(cfg.cashRatioAttack)) ? Q.num(cfg.cashRatioAttack) : 0.10))
      : (band === '防守' ? Math.max(0, 1 - (Q.finite(Q.num(cfg.cashRatioDefense)) ? Q.num(cfg.cashRatioDefense) : 0.35))
        : Math.max(0, 1 - (Q.finite(Q.num(cfg.cashRatioNeutral)) ? Q.num(cfg.cashRatioNeutral) : 0.20))));
    const ratioPct = Math.round(ratio * 100);
    const circ = 2 * Math.PI * 34;
    const dash = circ * Math.min(1, Math.max(0, ratio));
    const bandLine = band === '防守'
      ? '防守档：提高目标现金比例，默认<strong>禁止主动买入</strong>；等待数据修复与决策窗口。'
      : (band === '进攻' ? '进攻档：按进攻档目标现金比例配置权益，带宽触发才再平衡。' : '中性档：按中性档目标现金比例控制仓位，仅在带宽触发时再平衡。');
    const phaseDate = s.phaseDate || s.tradeDate || (Q.beijingDateStr ? Q.beijingDateStr() : Q.dateStr(new Date()));
    const quoteDateNote = (s.tradeDate && s.tradeDate !== phaseDate) ? ' · 行情 ' + Q.esc(s.tradeDate) : '';
    const setupHtml = (cfg.holdings || []).length ? '' :
      '<section class="card setup-card"><div class="card-title-row"><h3 class="card-title">开始建账</h3><span class="pill small accent">3 步完成</span></div>' +
      '<div class="setup-steps"><div class="setup-step"><b>1</b><div><div class="setup-t">设置可用现金与目标权重</div><div class="setup-d">「规则与目标」填现金与权重</div></div></div>' +
      '<div class="setup-step"><b>2</b><div><div class="setup-t">添加第一只持仓</div><div class="setup-d">填金额与持有收益，选估值方式</div></div></div>' +
      '<div class="setup-step"><b>3</b><div><div class="setup-t">刷新行情生成操作单</div><div class="setup-d">数据仅存本机，修改前自动留回滚点</div></div></div></div>' +
      '<div class="sheet-actions"><button class="btn btn-soft" data-action="open-plan-settings">规则与目标</button><button class="btn btn-primary" data-action="add-holding">＋ 添加持仓</button></div></section>';

    const up = Q.finite(Q.num(s.up)) ? Q.num(s.up) : NaN;
    const down = Q.finite(Q.num(s.down)) ? Q.num(s.down) : NaN;
    const totB = (Q.finite(up) ? up : 0) + (Q.finite(down) ? down : 0);
    const upRatio = totB > 0 ? up / totB : NaN;
    const avg5 = Q.finite(Q.num(s.avg5Amount)) ? Q.num(s.avg5Amount) : NaN;
    const est = Q.finite(Q.num(s.estAmount)) ? Q.num(s.estAmount) : NaN;
    const amount = Q.finite(Q.num(s.amount)) ? Q.num(s.amount) : NaN;
    const targetAmt = Q.finite(Q.num(s.targetAmount)) ? Q.num(s.targetAmount) : 0;
    const volRatio = Q.finite(avg5) && avg5 > 0 && Q.finite(est) ? est / avg5 : (Q.finite(est) && targetAmt > 0 ? est / targetAmt : NaN);
    const volBaseLabel = Q.finite(avg5) && avg5 > 0 ? '前5日均 ' + Q.fmtAmountYi(avg5) : ('目标 ' + Q.fmtAmountYi(targetAmt));
    const mainFlow = Q.finite(Q.num(s.mainFlow)) ? Q.num(s.mainFlow) : NaN;

    const subs = [
      ['趋势', s.scTrend, 25], ['量能', s.scVol, 25], ['赚钱', s.scBreadth, 20],
      ['情绪', s.scMood, 15], ['四线', s.scLines, 15], ['消息', s.scNews, null]
    ];
    const subsHtml = subs.map(function (x) {
      const v = Q.num(x[1]);
      let cls = '';
      if (x[2] != null && Q.finite(v)) {
        const ratioV = v / x[2];
        cls = v <= 0 ? 'low' : (ratioV >= 0.8 ? 'high' : 'mid');
      } else if (x[2] == null && Q.finite(v)) {
        cls = v > 0 ? 'high' : (v < 0 ? 'low' : '');
      }
      return '<div class="subscore"><span class="k">' + x[0] + '</span><span class="v ' + cls + '">' +
        (x[2] != null ? Q.fmtInt(v) + '<span class="faint">/' + x[2] + '</span>' : (v > 0 ? '+' : '') + Q.fmtInt(v)) + '</span></div>';
    }).join('');

    const idxMap = {};
    (s.indices || []).forEach(function (r) { idxMap[r.code] = r; });
    const idxDefs = [['000001', '上证指数'], ['399001', '深证成指'], ['399006', '创业板指'], ['000300', '沪深300'], ['000688', '科创50'], ['899050', '北证50']];
    const idxHtml = idxDefs.map(function (d) {
      const r = idxMap[d[0]];
      const price = r ? Q.fmtPrice(r.price, 2) : '—';
      const pct = r ? pctInline(r.pct) : '<span class="flat">—</span>';
      return '<div class="index-cell"><div class="index-name"><span>' + d[1] + '</span><span class="faint">' + (r ? '' : '暂无') + '</span></div>' +
        '<div class="index-price-row"><span class="index-price">' + price + '</span><span class="index-pct ' + (r ? Q.clsOf(r.pct) : 'flat') + '">' + (r ? Q.fmtPct(r.pct) : '—') + '</span></div></div>';
    }).join('');

    function lineCell(label, v) {
      return '<div class="line-cell"><span class="ln"><i class="' + Q.clsOf(v) + '"></i>' + label + '</span><span class="pct-text ' + Q.clsOf(v) + '">' + Q.fmtPct(v) + '</span></div>';
    }

    const funds = (s.funds || []).slice().sort(function (a, b) { return (b.amount || 0) - (a.amount || 0); });
    const top3 = funds.slice(0, 3).map(function (f) {
      const pct = Q.finite(Q.num(f.pct)) ? Q.num(f.pct) : NaN;
      return '<button class="list-row" data-action="open-fund" data-code="' + Q.esc(f.code) + '">' +
        '<div class="row-main"><div class="row-title-line"><span class="row-name">' + Q.esc(f.name) + '</span><span class="row-code">' + Q.esc(f.code) + '</span></div>' +
        '<div class="row-sub">' + Q.esc(f.group || '') + ' · ' + Q.esc(f.basis || '') + '</div></div>' +
        '<div class="row-right"><span class="row-val">' + Q.fmtMoney(f.amount) + '</span>' +
        '<span class="row-pct ' + Q.clsOf(pct) + '">' + Q.fmtPct(pct) + '</span></div></button>';
    }).join('');

    const todayPnl = Q.finite(Q.num(s.fundsTodayPnl)) ? Q.num(s.fundsTodayPnl) : NaN;
    const todayPct = Q.finite(Q.num(s.fundsTotal)) && Q.num(s.fundsTotal) > 0 && Q.finite(todayPnl) ? todayPnl / Q.num(s.fundsTotal) * 100 : NaN;
    const holdingTotal = Q.finite(Q.num(s.fundsTotal)) ? Q.num(s.fundsTotal) : 0;
    const profit = Q.finite(Q.num(s.fundsProfit)) ? Q.num(s.fundsProfit) : NaN;
    const profitPct = Q.finite(profit) && holdingTotal - profit > 0 ? profit / (holdingTotal - profit) * 100 : NaN;
    const level = pr ? pr.dataStatus : 'WARN';
    const warningText = [s.warnings, state.refreshError].filter(Boolean).join('；');

    return '<div class="stack">' + setupHtml +
      '<section class="card hero">' +
        '<div class="hero-top">' +
          '<div class="hero-main">' +
            '<div class="hero-kicker"><span>市场总分</span><span class="pill ' + bandCls(band) + '"><i class="dot"></i>' + band + '档</span><span class="faint">' + Q.esc(phaseDate) + ' ' + Q.esc(s.phase || '—') + quoteDateNote + '</span></div>' +
            '<div class="score-row"><span class="score-big numeric">' + (score == null ? '—' : score) + '</span><span class="score-unit">/ 100</span></div>' +
            '<div class="hero-band-line">' + bandLine + ' 目标权益 <strong>' + ratioPct + '%</strong>。</div>' +
          '</div>' +
          '<div class="ratio-box"><div class="ratio-ring"><svg viewBox="0 0 84 84"><circle class="ring-track" cx="42" cy="42" r="34"/><circle class="ring-val" cx="42" cy="42" r="34" stroke-dasharray="' + circ.toFixed(2) + '" stroke-dashoffset="' + (circ - dash).toFixed(2) + '"/></svg><div class="ratio-center"><b>' + ratioPct + '%</b><span>目标仓位</span></div></div><span class="ratio-cap">计划权益比例</span></div>' +
        '</div>' +
        '<div class="subscores">' + subsHtml + '</div>' +
      '</section>' +

      '<div class="grid-2">' +
        '<div class="card metric-card"><div class="metric-label"><span>上证指数</span>' + pctHtml(s.shPct) + '</div>' +
          '<div class="metric-value-row"><span class="metric-value">' + Q.fmtPrice(s.shPrice, 2) + '</span></div>' +
          '<div class="metric-sub">沪深300 ' + Q.fmtPrice(s.hs300Price, 2) + ' · ' + pctInline(s.hs300Pct) + '</div></div>' +
        '<div class="card metric-card"><div class="metric-label"><span>两市成交</span><span class="mini">' + (Q.finite(volRatio) ? (volRatio.toFixed(2) + '×') : '—') + '</span></div>' +
          '<div class="metric-value-row"><span class="metric-value sm">' + Q.fmtAmountYi(est) + '</span></div>' +
          '<div class="metric-sub">' + (Q.finite(volRatio) && est > amount * 1.02 ? '预估 · ' : '') + '实际 ' + Q.fmtAmountYi(amount) + '<br>' + volBaseLabel + '</div></div>' +
        '<div class="card metric-card"><div class="metric-label"><span>赚钱效应</span><span class="mini">赚钱分 ' + Q.fmtInt(s.scBreadth) + '/20</span></div>' +
          '<div class="metric-value-row"><span class="metric-value ' + Q.clsOf(upRatio - 0.5) + '">' + (Q.finite(upRatio) ? Math.round(upRatio * 100) + '%' : '—') + '</span></div>' +
          '<div class="progress"><i class="' + (Q.finite(upRatio) && upRatio >= 0.5 ? 'up' : 'down') + '" style="width:' + (Q.finite(upRatio) ? Math.min(100, Math.max(0, upRatio * 100)) : 0) + '%"></i></div>' +
          '<div class="metric-sub">涨 ' + Q.fmtInt(up) + ' 家 · 跌 ' + Q.fmtInt(down) + ' 家</div></div>' +
        '<div class="card metric-card"><div class="metric-label"><span>涨停 / 跌停</span><span class="mini">情绪 ' + Q.fmtInt(s.scMood) + '/15</span></div>' +
          '<div class="metric-value-row"><span class="metric-value up">' + Q.fmtInt(s.zt) + '</span><span class="metric-value down">/ ' + Q.fmtInt(s.dt) + '</span></div>' +
          '<div class="metric-sub">涨停家数 / 跌停家数<br>主力净流入 <b class="' + Q.clsOf(mainFlow) + '">' + (Q.finite(mainFlow) ? (mainFlow > 0 ? '+' : '') + mainFlow.toFixed(1) + ' 亿' : '—') + '</b></div></div>' +
      '</div>' +

      '<section class="card"><div class="card-title-row"><h3 class="card-title">主要指数</h3><span class="card-note">' + Q.esc(s.sourceSummary || '') + '</span></div><div class="index-grid">' + idxHtml + '</div></section>' +

      '<div class="section-head"><h2>市场主线 · 四线风向</h2><span class="card-note">四线得分 ' + Q.fmtInt(s.scLines) + '/15</span></div>' +
      '<section class="card"><div class="lines-grid">' +
        lineCell('电网设备', Q.num(s.pctGrid)) + lineCell('有色均值', Q.num(s.pctMetal)) +
        lineCell('黄金', Q.num(s.pctGold)) + lineCell('纳指100', Q.num(s.pctNdx)) +
      '</div></section>' +

      '<div class="section-head"><h2>持仓估算</h2><button class="link-btn" data-action="go" data-tab="holdings">全部持仓 ' + ICONS.chevron + '</button></div>' +
      '<section class="card">' +
        '<div class="card-title-row"><h3 class="card-title">持仓合计 <small>' + funds.length + ' 只</small></h3><span class="card-note">' + (Q.finite(todayPct) ? '今日 ' + pctInline(todayPct) : '') + '</span></div>' +
        '<div class="hold-total-label">持仓总金额</div><div class="hold-total numeric">' + Q.fmtMoney(holdingTotal) + '</div>' +
        '<div class="mini-stats">' +
          '<div class="mini-stat"><div class="k"><span>今日估算</span><span class="' + Q.clsOf(todayPnl) + '">' + Q.fmtPct(todayPct) + '</span></div><div class="v ' + Q.clsOf(todayPnl) + '">' + Q.fmtSignedMoney(todayPnl) + '</div></div>' +
          '<div class="mini-stat"><div class="k"><span>持有收益</span><span class="' + Q.clsOf(profit) + '">' + Q.fmtPct(profitPct) + '</span></div><div class="v ' + Q.clsOf(profit) + '">' + Q.fmtSignedMoney(profit) + '</div></div>' +
        '</div>' +
        '<div class="in-card-list">' + top3 + '</div>' +
        '<div class="card-note note-top">按估值映射估算，非官方净值。</div>' +
      '</section>' +

      '<section class="card"><div class="card-title-row"><h3 class="card-title">数据状态</h3><span class="pill small ' + dataCls(level) + '">数据 ' + level + '</span></div>' +
        '<div class="status-line">' + pill(s.sourceSummary || '—', 'neutral') + ' ' + pill('完整度 ' + Q.fmtInt(s.dataComplete) + '/5', Q.num(s.dataComplete) >= 5 ? 'ok' : 'warn') + ' ' + pill('更新 ' + (s.time || '—'), 'neutral') + '</div>' +
        '<div class="data-grid">' +
          '<div class="data-item"><div class="k">数据来源</div><div class="v">' + Q.esc(s.sourceSummary || '—') + '</div></div>' +
          '<div class="data-item"><div class="k">数据完整度</div><div class="v">' + Q.fmtInt(s.dataComplete) + ' / 5 项' + (s.dataMissing ? ' · 缺 ' + Q.esc(s.dataMissing) : '') + '</div></div>' +
          '<div class="data-item"><div class="k">同花顺 Key</div><div class="v">' + (state.secrets.ths ? '已加密保存（备用）' : '未配置') + '</div></div>' +
          '<div class="data-item"><div class="k">持仓基准日</div><div class="v">' + Q.esc(s.holdingsBaseDate || '—') + '</div></div>' +
        '</div>' +
        (warningText ? '<div class="warn-box">' + Q.esc(warningText) + '</div>' : '<div class="note-box note-top">数据源正常 · 行情来自公开接口</div>') +
      '</section>' +
      '<div class="fineprint">枢机 Android v' + APP_VERSION + ' · 账本仅存本机</div>' +
      '</div>';
  }

  // ---------------- market ----------------
  function renderMarket() {
    const q = state.search.query;
    const usDefs = [['NDX', '纳斯达克100'], ['SPX', '标普500'], ['DJI', '道琼斯']];
    const usTiles = usDefs.map(function (d) {
      const qd = state.usQuotes[d[0]];
      const pct = qd ? qd.pct : NaN;
      return '<button class="us-tile" data-action="open-quote" data-market="us" data-code="' + d[0] + '" data-name="' + d[1] + '" data-kind="index" data-label="美股指数">' +
        '<span class="un">' + d[1] + '</span><span class="up-val">' + (qd ? Q.fmtPrice(qd.price, 2) : '—') + '</span><span class="up-pct ' + Q.clsOf(pct) + '">' + Q.fmtPct(pct) + '</span></button>';
    }).join('');

    const wl = state.data.watchlist || [];
    const watchRows = wl.length ? wl.map(function (it) {
      const sym = watchSymbol(it);
      const qd = state.watchQuotes[sym];
      const pct = qd ? qd.pct : NaN;
      return '<button class="list-row" data-action="open-quote" data-market="' + Q.esc(it.market) + '" data-code="' + Q.esc(it.code) + '" data-name="' + Q.esc(it.name) + '" data-kind="' + Q.esc(it.kind) + '" data-label="' + Q.esc(it.typeLabel) + '">' +
        '<div class="row-main"><div class="row-title-line"><span class="row-name">' + Q.esc(it.name) + '</span><span class="row-code">' + Q.esc(it.code) + '</span></div>' +
        '<div class="row-sub">' + Q.esc(it.typeLabel) + (qd && qd.timeText ? ' · ' + Q.esc(qd.statusText || '') : '') + '</div></div>' +
        '<div class="row-right"><span class="row-val">' + (qd ? Q.fmtPrice(qd.price, qd.isFund ? 4 : 2) : '—') + '</span>' +
        '<span class="row-pct ' + Q.clsOf(pct) + '">' + Q.fmtPct(pct) + '</span></div></button>';
    }).join('') : '<div class="empty-state"><div class="empty-icon">' + ICONS.search + '</div>自选列表为空<br><span class="faint">搜索标的并在详情页加入自选</span></div>';

    const quick = ['沪深300', '中证500', '纳斯达克100', '黄金', '白酒'];
    const quickHtml = quick.map(function (x) {
      return '<button class="chip-btn' + (q === x ? ' active' : '') + '" data-action="quick-search" data-q="' + Q.esc(x) + '">' + Q.esc(x) + '</button>';
    }).join('');

    const hidden = q.trim() ? ' hidden' : '';
    return '<div class="stack">' +
      '<div class="search-wrap"><div class="search-box">' + ICONS.search +
        '<input id="search-input" type="search" inputmode="search" autocomplete="off" autocapitalize="off" spellcheck="false" placeholder="名称 / 代码，如 沪深300、510300、NVDA" value="' + Q.esc(q) + '" aria-label="搜索行情">' +
        '<button class="search-clear' + (q ? '' : ' hidden') + '" id="search-clear" data-action="clear-search" aria-label="清空搜索">' + ICONS.close + '</button>' +
      '</div></div>' +
      '<div class="quick-chips market-quick-chips">' + quickHtml + '</div>' +
      '<div id="search-results">' + renderSearchResultsHTML() + '</div>' +
      '<div id="market-default" class="stack' + hidden + '">' +
        '<section class="card"><div class="card-title-row"><h3 class="card-title">美股指数</h3><span class="card-note">美东时间 · 腾讯行情</span></div><div class="us-grid">' + usTiles + '</div></section>' +
        '<div class="section-head"><h2>自选行情</h2><span class="card-note">' + wl.length + ' 个 · 点击查看详情</span></div>' +
        '<section class="card flush">' + watchRows + '</section>' +
        '<section class="card tight"><div class="note-box">支持 A股 / ETF / LOF / 指数 / 场外基金 / 美股；点击结果查看行情并管理自选。</div></section>' +
      '</div>' +
      '<div class="fineprint">行情来自腾讯 / 新浪公开接口 · 自选保存在本机</div>' +
      '</div>';
  }
  function renderSearchResultsHTML() {
    const q = state.search.query.trim();
    if (!q) return '';
    if (state.search.loading) {
      return '<section class="card"><div class="empty-state">正在搜索“' + Q.esc(q) + '”…</div></section>';
    }
    if (!state.search.results.length) {
      return '<section class="card"><div class="empty-state"><div class="empty-icon">' + ICONS.search + '</div>未找到“' + Q.esc(q) + '”<br><span class="faint">试试股票代码、基金代码或简称</span></div></section>';
    }
    return '<div class="section-head"><h2>搜索结果</h2><span class="card-note">' + state.search.results.length + ' 条 · 点击查看行情</span></div>' +
      '<section class="card flush">' + state.search.results.map(function (it) {
      return '<button class="list-row" data-action="open-quote" data-market="' + Q.esc(it.market) + '" data-code="' + Q.esc(it.code) + '" data-name="' + Q.esc(it.name) + '" data-kind="' + Q.esc(it.kind) + '" data-label="' + Q.esc(it.typeLabel) + '">' +
        '<div class="row-main"><div class="row-title-line"><span class="row-name">' + Q.esc(it.name) + '</span><span class="tag">' + Q.esc(it.typeLabel) + '</span></div>' +
        '<div class="row-sub"><span class="row-code">' + Q.esc(it.code) + '</span> · ' + Q.esc(it.market.toUpperCase()) + '</div></div>' +
        '<div class="row-right"><span class="row-hint">查看行情 ›</span></div></button>';
    }).join('') + '</section>';
  }
  let searchTimer = null;
  function onSearchInput(val) {
    state.search.query = val;
    const clearBtn = $('search-clear');
    if (clearBtn) clearBtn.classList.toggle('hidden', !val);
    const def = $('market-default');
    if (def) def.classList.toggle('hidden', !!val.trim());
    const box = $('search-results');
    if (searchTimer) clearTimeout(searchTimer);
    if (!val.trim()) {
      state.search.results = []; state.search.loading = false;
      if (box) box.innerHTML = '';
      return;
    }
    const seq = ++state.search.seq;
    state.search.loading = true;
    if (box) box.innerHTML = renderSearchResultsHTML();
    searchTimer = setTimeout(async function () {
      try {
        const res = await Q.searchMarket(val.trim());
        if (seq !== state.search.seq) return;
        state.search.results = res;
      } catch (e) {
        if (seq !== state.search.seq) return;
        state.search.results = [];
      }
      state.search.loading = false;
      if (state.tab === 'market') {
        const box2 = $('search-results');
        if (box2) box2.innerHTML = renderSearchResultsHTML();
      }
    }, 320);
  }
  function updateMarketPageForQuery(q) {
    // 重新渲染整页但保留输入焦点
    const input = $('search-input');
    const wasFocused = document.activeElement === input;
    const selStart = input ? input.selectionStart : null;
    renderAll(false);
    const inp = $('search-input');
    if (inp && wasFocused) {
      inp.focus();
      if (selStart != null) { try { inp.setSelectionRange(selStart, selStart); } catch (e) { /* ignore */ } }
    }
  }

  // ---------------- holdings / ledger ----------------
  function tradeTypeLabel(t) {
    if (t === 'buy') return '买入 / 加仓';
    if (t === 'sell') return '卖出 / 减仓';
    if (t === 'dividend') return '红利再投';
    if (t === 'cashDividend' || t === 'cashdividend') return '现金分红';
    if (t === 'calibrate') return '校准持仓';
    if (t === 'opening') return '期初建仓';
    return t;
  }
  function tradeStatusLabel(st) {
    const s = String(st || 'confirmed').trim().toLowerCase();
    if (!s || s === 'confirmed') return '已确认';
    if (s === 'pending') return '待确认';
    if (s === 'cancelled') return '已撤单';
    if (s === 'failed') return '失败';
    return '状态异常（' + s + '）';
  }
  function isOpeningSnapshot(o) {
    return !!o && (o.snapshot === true || String(o.note || '').indexOf('期初快照') >= 0);
  }
  function flowRowsOf(pf) {
    const rows = [];
    ((pf && pf.openings) || []).forEach(function (o) {
      if (!o || !o.code || Q.num(o.amount) <= 0.005) return;
      rows.push({ __opening: true, id: '', date: String(o.date || (pf && pf.openingDate) || ''), code: String(o.code), type: 'opening',
        amount: Q.num(o.amount), profit: Q.num(o.holdingProfit), note: String(o.note || ''), snapshot: isOpeningSnapshot(o), status: 'confirmed', createdAt: 0 });
    });
    ((pf && pf.trades) || []).forEach(function (t) { if (t && t.code) { const x = Object.assign({}, t); x.__opening = false; rows.push(x); } });
    return rows;
  }
  function flowCount(pf) { return flowRowsOf(pf).length; }
  function flowCountFor(pf, code) { return flowRowsOf(pf).filter(function (x) { return x.code === code; }).length; }
  function renderTradesView() {
    const pf = state.data.portfolio || {};
    const flows = flowRowsOf(pf).sort(function (a, b) {
      const da = String(a.date || ''), db = String(b.date || '');
      if (da !== db) return da < db ? 1 : -1;
      const ca = Number(a.createdAt) || 0, cb = Number(b.createdAt) || 0;
      if (ca !== cb) return cb - ca;
      return a.__opening ? 1 : (b.__opening ? -1 : 0);
    });
    const fundName = {};
    (pf.funds || []).forEach(function (f) { fundName[f.code] = f.name || f.code; });
    if (!flows.length) {
      const hasHoldings = ((state.data.config && state.data.config.holdings) || []).length > 0;
      return '<section class="card"><div class="empty-state"><div class="empty-icon">' + ICONS.action + '</div>' + (hasHoldings ? '暂无交易流水<br><span class="faint">在持仓详情里记加仓 / 卖出 / 分红 / 校准</span>' : '还没有持仓<br><span class="faint">先添加一只持仓，再记录交易流水</span>') +
        '<div class="sheet-actions">' + (hasHoldings ? '<button class="btn btn-primary" data-action="add-trade" data-mode="buy" data-code="">＋ 记一笔买入</button><button class="btn btn-soft" data-action="add-holding">＋ 添加持仓</button>' : '<button class="btn btn-primary" data-action="add-holding">＋ 添加第一只持仓</button>') + '</div></div></section>';
    }
    const rows = flows.map(function (t) {
      const name = Q.esc(fundName[t.code] || t.code);
      if (t.__opening) {
        const isSnap = !!t.snapshot;
        const title = isSnap ? '期初建仓' : '建仓买入';
        const subBits = '<span>' + Q.esc(t.date || '—') + '</span>' + (isSnap ? '<span> · 基准日（未录实际买入日）</span>' : '<span> · 建仓确认</span>') + (t.note ? '<span> · ' + Q.esc(t.note) + '</span>' : '');
        return '<article class="trade-card"><div class="trade-main">' +
          '<div class="trade-top"><span class="tag ' + (isSnap ? 'accent' : 'up') + '">' + title + '</span>' +
          '<span class="tag ' + (isSnap ? 'neutral' : 'info') + '">' + (isSnap ? '期初快照' : '已确认') + '</span>' +
          '<span class="trade-name">' + name + '</span><span class="row-code">' + Q.esc(t.code) + '</span></div>' +
          '<div class="trade-sub">' + subBits + '</div></div>' +
          '<div class="trade-right"><span class="trade-amt numeric up">+' + Q.fmtMoney(t.amount) + '</span><span class="trade-sub">建仓记录只读</span></div></article>';
      }
      let amt = '';
      if (t.type === 'calibrate') amt = '校准为 ' + Q.fmtMoney(t.amount) + ' · 收益 ' + Q.fmtSignedMoney(t.profit);
      else if (t.type === 'sell') amt = '-' + Q.fmtMoney(t.amount);
      else if (t.type === 'dividend') amt = (t.amount >= 0 ? '+' : '-') + Q.fmtMoney(Math.abs(t.amount));
      else if (t.type === 'cashDividend') amt = '+现金 ' + Q.fmtMoney(Math.abs(t.amount));
      else if (t.type === 'buy') amt = '+' + Q.fmtMoney(t.amount);
      else amt = (t.amount >= 0 ? '+' : '-') + Q.fmtMoney(Math.abs(t.amount));
      const cls = t.type === 'sell' || t.type === 'cashDividend' ? 'down' : (t.type === 'buy' || t.type === 'dividend' ? 'up' : 'accent');
      const st = String(t.status || 'confirmed').trim().toLowerCase();
      const stKnown = !st || st === 'confirmed' || st === 'pending' || st === 'cancelled' || st === 'failed';
      const stCls = st === 'pending' || !stKnown ? 'warn' : (st === 'cancelled' || st === 'failed' ? '' : 'info');
      let stateActs = '';
      if (st === 'pending') stateActs = '<div class="trade-actions"><button class="link-btn accent-text" data-action="confirm-trade" data-id="' + Q.esc(t.id) + '">确认入账</button><button class="link-btn warn-text" data-action="fail-trade" data-id="' + Q.esc(t.id) + '">标记失败</button><button class="link-btn" data-action="cancel-trade" data-id="' + Q.esc(t.id) + '">撤单</button></div>';
      else if (st === 'failed') stateActs = '<div class="trade-actions"><button class="link-btn accent-text" data-action="retry-trade" data-id="' + Q.esc(t.id) + '">重新提交</button></div>';
      const feeTxt = Q.num(t.fee) > 0.005 ? '<span> · 费用 ' + Q.fmtMoney(Q.num(t.fee)) + '</span>' : '';
      return '<article class="trade-card"><div class="trade-main">' +
        '<div class="trade-top"><span class="tag ' + (t.type === 'sell' ? 'down' : (t.type === 'buy' ? 'up' : 'accent')) + '">' + Q.esc(tradeTypeLabel(t.type)) + '</span>' +
        '<span class="tag ' + stCls + '">' + Q.esc(tradeStatusLabel(st)) + '</span>' +
        '<span class="trade-name">' + name + '</span><span class="row-code">' + Q.esc(t.code) + '</span></div>' +
        '<div class="trade-sub"><span>' + Q.esc(t.date || '—') + '</span>' + (t.confirmDate ? '<span> · 确认 ' + Q.esc(t.confirmDate) + '</span>' : '') + feeTxt + (t.note ? '<span> · ' + Q.esc(t.note) + '</span>' : '') + '</div>' + stateActs + '</div>' +
        '<div class="trade-right"><span class="trade-amt numeric ' + cls + '">' + amt + '</span>' +
        '<button class="link-btn danger-text" data-action="ask-delete-trade" data-id="' + Q.esc(t.id) + '">删除</button></div></article>';
    }).join('');
    return '<section class="card tight"><div class="card-title-row"><h3 class="card-title">交易流水 <small>' + flows.length + ' 条</small></h3><button class="btn btn-primary btn-sm" data-action="add-trade" data-mode="buy" data-code="">＋ 记一笔</button></div>' +
      '<div class="card-note note-top">期初建仓只读；仅「已确认」流水计入持仓，「待确认」可确认或撤单。</div></section>' +
      '<section class="trade-list">' + rows + '</section>';
  }
  function renderHoldings() {
    const isTrades = state.holdView === 'trades';
    const s = state.snapshot || {};
    const pr = state.planResult;
    const cfg = state.data.config || {};
    let funds = (s.funds || []).slice();
    if (!funds.length && (cfg.holdings || []).length) {
      funds = cfg.holdings.map(function (h) {
        return { code: h.code, name: h.name, group: h.group, amount: Q.num(h.amount), holdingProfit: Q.num(h.holdingProfit), yesterdayPnl: Q.num(h.yesterdayPnl), pct: NaN, todayPnl: NaN, basis: Q.valuationLabelOf(h), quoteKind: Q.valuationTypeOf(h) === 'etf' ? '场内ETF' : (Q.valuationTypeOf(h) === 'ndx' ? '指数' : (Q.valuationTypeOf(h) === 'board' ? '板块估算' : '不估值')) };
      });
    }
    const total = Q.finite(Q.num(s.fundsTotal)) ? Q.num(s.fundsTotal) : funds.reduce(function (a, f) { return a + (Q.num(f.amount) || 0); }, 0);
    const todayPnl = Q.finite(Q.num(s.fundsTodayPnl)) ? Q.num(s.fundsTodayPnl) : funds.reduce(function (a, f) { return a + (Q.finite(f.todayPnl) ? f.todayPnl : 0); }, 0);
    const todayPct = total > 0 && Q.finite(todayPnl) ? todayPnl / total * 100 : NaN;
    const profit = Q.finite(Q.num(s.fundsProfit)) ? Q.num(s.fundsProfit) : funds.reduce(function (a, f) { return a + (Q.num(f.holdingProfit) || 0); }, 0);
    const cost = total - profit;
    const profitPct = cost > 0 ? profit / cost * 100 : NaN;
    const yesterday = Q.finite(Q.num(s.fundsYesterdayPnl)) ? Q.num(s.fundsYesterdayPnl) : funds.reduce(function (a, f) { return a + (Q.num(f.yesterdayPnl) || 0); }, 0);
    const cash = pr ? pr.cash : (Q.num((state.data.plan || {}).cash) || 0);
    const totalAssets = total + cash;
    const posPct = totalAssets > 0 ? total / totalAssets * 100 : NaN;

    const targetMap = {};
    if (pr && pr.targetRows) pr.targetRows.forEach(function (r) { targetMap[r.code] = r; });
    const planTargets = {};
    ((state.data.plan || {}).targets || []).forEach(function (t) { planTargets[t.code] = t; });
    const sort = state.holdSort || 'amount';
    funds.sort(function (a, b) {
      if (sort === 'today') return (Q.finite(Q.num(b.pct)) ? Q.num(b.pct) : -999) - (Q.finite(Q.num(a.pct)) ? Q.num(a.pct) : -999);
      if (sort === 'profit') return (Q.num(a.holdingProfit) || 0) - (Q.num(b.holdingProfit) || 0);
      return (b.amount || 0) - (a.amount || 0);
    });
    const rows = funds.map(function (f) {
      const pct = Q.num(f.pct);
      const tPnl = Q.finite(Q.num(f.todayPnl)) ? Q.num(f.todayPnl) : (Q.finite(pct) ? f.amount * pct / 100 : NaN);
      const tr = targetMap[f.code];
      const pt = planTargets[f.code];
      const weightPct = total > 0 ? f.amount / total * 100 : 0;
      const targetTag = pt ? '<span class="tag ' + (tr && tr.qdii ? 'info' : '') + '">目标 ' + Q.fmtFixed(Q.num(pt.weight), 1) + '%' + (tr && tr.qdii ? ' · QDII' : '') + '</span>' : '<span class="tag warn">未设目标</span>';
      const kindCls = f.quoteKind === '场内ETF' ? 'info' : (f.quoteKind === '指数' ? 'accent' : (f.quoteKind === '不估值' ? '' : 'warn'));
      return '<button class="list-row holding-row" data-action="open-fund" data-code="' + Q.esc(f.code) + '">' +
        '<div class="row-main">' +
          '<div class="row-title-line"><span class="row-name">' + Q.esc(f.name) + '</span><span class="row-code">' + Q.esc(f.code) + '</span></div>' +
          '<div class="holding-tags"><span class="tag">' + Q.esc(f.group || '未分组') + '</span><span class="tag ' + kindCls + '">' + Q.esc(f.basis || f.quoteKind || '估算') + '</span>' + targetTag + '</div>' +
          '<div class="holding-weight-bar"><i style="width:' + Math.min(100, Math.max(0, weightPct)) + '%"></i></div>' +
        '</div>' +
        '<div class="row-right">' +
          '<span class="holding-amount">' + Q.fmtMoney(f.amount) + '</span>' +
          '<span class="pct-text ' + Q.clsOf(pct) + '">' + Q.fmtPct(pct) + '</span>' +
          '<span class="holding-today">今日 ' + Q.fmtSignedMoney(tPnl) + '</span>' +
          '<span class="holding-today">持有 <span class="' + Q.clsOf(f.holdingProfit) + '">' + Q.fmtSignedMoney(f.holdingProfit) + '</span></span>' +
        '</div></button>';
    }).join('');

    const chips = [['amount', '按金额'], ['today', '按今日估算'], ['profit', '按持有收益']];
    return '<div class="stack">' +
      '<section class="card">' +
        '<div class="hold-total-label">持仓总金额</div><div class="hold-total numeric">' + Q.fmtMoney(total) + '</div>' +
        '<div class="hold-total-sub">含现金总资产 ' + Q.fmtMoney(totalAssets) + ' · 现金 ' + Q.fmtMoney(cash) + '</div>' +
        '<div class="mini-stats">' +
          '<div class="mini-stat"><div class="k"><span>今日估算</span><span class="' + Q.clsOf(todayPct) + '">' + Q.fmtPct(todayPct) + '</span></div><div class="v ' + Q.clsOf(todayPnl) + '">' + Q.fmtSignedMoney(todayPnl) + '</div><div class="s">按估值映射</div></div>' +
          '<div class="mini-stat"><div class="k"><span>持有收益</span><span class="' + Q.clsOf(profitPct) + '">' + Q.fmtPct(profitPct) + '</span></div><div class="v ' + Q.clsOf(profit) + '">' + Q.fmtSignedMoney(profit) + '</div><div class="s">按累计成本估算</div></div>' +
          '<div class="mini-stat"><div class="k"><span>昨日收益</span></div><div class="v ' + Q.clsOf(yesterday) + '">' + Q.fmtSignedMoney(yesterday) + '</div><div class="s">基准 ' + Q.esc((cfg.holdingsBaseDate || '—')) + '</div></div>' +
          '<div class="mini-stat"><div class="k"><span>仓位占比</span></div><div class="v">' + (Q.finite(posPct) ? posPct.toFixed(1) + '%' : '—') + '</div><div class="s">持仓 / 含现金总资产</div></div>' +
        '</div>' +
      '</section>' +
      '<div class="hold-tool-row">' +
        '<div class="segmented compact" role="group" aria-label="持仓与流水"><button class="' + (!isTrades ? 'active' : '') + '" data-action="set-hold-view" data-view="holdings" aria-pressed="' + (!isTrades) + '">持仓</button><button class="' + (isTrades ? 'active' : '') + '" data-action="set-hold-view" data-view="trades" aria-pressed="' + isTrades + '">流水</button></div>' +
        '<button class="btn btn-primary btn-sm" data-action="add-holding">＋ 添加持仓</button>' +
      '</div>' +
      (isTrades ? renderTradesView() :
        ((funds.length ? '<div class="hold-sort-row"><div class="quick-chips">' + chips.map(function (c) {
          return '<button class="chip-btn' + (sort === c[0] ? ' active' : '') + '" data-action="hold-sort" data-sort="' + c[0] + '">' + c[1] + '</button>';
        }).join('') + '</div><span class="hold-count">' + funds.length + ' 只 · 点击管理</span></div>' : '') +
        (rows ? '<section class="card flush">' + rows + '</section>' :
          '<section class="card"><div class="empty-state"><div class="empty-icon">' + ICONS.holdings + '</div>还没有持仓<br><span class="faint">点「添加持仓」，或在行情里「加入持仓」</span>' +
          '<div class="sheet-actions"><button class="btn btn-primary" data-action="add-holding">＋ 添加第一只持仓</button></div></div></section>') +
        '<section class="card tight"><div class="note-box">按估值映射估算，非官方净值。</div></section>')) +
      '<div class="fineprint">账本自动保存在本机，可在设置里撤销上次修改。</div>' +
      '</div>';
  }

  // ---------------- action / plan ----------------
  function targetStatus(r, pr) {
    if (!pr || !pr.pcfg) return { label: '—', cls: 'neutral', actionable: false };
    const orders = pr.orders || [];
    const blocked = pr.blockedOrders || [];
    const sell = orders.filter(function (o) { return o.code === r.code && o.side === 'sell'; })[0];
    if (sell) {
      if (sell.status === 'locked') return { label: '卖出冻结', cls: 'warn', actionable: false };
      if (sell.status === 'review') return { label: '卖出待复核', cls: 'warn', actionable: false };
      if (sell.status === 'preschedule') return { label: '预排减仓', cls: 'info', actionable: false };
      return { label: '可执行减仓', cls: 'info', actionable: true };
    }
    const buy = orders.filter(function (o) { return o.code === r.code && o.side === 'buy'; })[0];
    if (buy) {
      if (buy.status === 'preschedule') return { label: '预排加仓', cls: 'info', actionable: false };
      return { label: '可执行加仓', cls: 'accent', actionable: true };
    }
    const b = blocked.filter(function (o) { return o.code === r.code; })[0];
    if (b) {
      const gate = GATE_LABEL[b.gate] || b.gate || 'Gate';
      if (b.gate === 'BUDGET' || b.gate === 'CAP' || b.gate === 'RISK') return { label: '低配差额·未通过「' + gate + '」', cls: 'warn', actionable: false };
      return { label: '未通过「' + gate + '」', cls: 'fail', actionable: false };
    }
    const hitDiff = Q.finite(r.diff) && Math.abs(r.diff) >= pr.pcfg.minDiff;
    const hitBand = Q.finite(r.currentWeight) && Q.finite(r.targetWeight) && Math.abs(r.currentWeight - r.targetWeight) >= pr.pcfg.band;
    if (hitDiff && hitBand) return r.diff > 0 ? { label: '低于目标', cls: 'neutral', actionable: false } : { label: '高于目标', cls: 'neutral', actionable: false };
    return { label: '带宽内', cls: 'neutral', actionable: false };
  }
  const GATE_LABEL = { CONFIG: '目标配置', DATA: '数据审计', DEFENSE: '防守档', PAUSED: '暂停/限购', CONFLICT: '同基金冲突', FEE: '费用冷却', COOLDOWN: '冷静期', ENTRY: '买入逻辑', RR: '盈亏比', BUDGET: '现金/预算', CAP: '集中度上限', LIMIT: '单日限购', RISK: '风险预算', MAX_ORDERS: '单日笔数' };
  const ORDER_LOG_LABEL = { checked: '已核对', done: '已执行', skipped: '已跳过' };
  function orderLogOf(o) { return state.orderState.items[o.id] || null; }
  function findOrderById(id) {
    const pr = state.planResult;
    if (!pr) return null;
    const list = (pr.orders || []).concat(pr.blockedOrders || []);
    for (let i = 0; i < list.length; i++) if (list[i].id === id) return list[i];
    return null;
  }
  function renderOrder(o, pr) {
    const st = ORDER_STATUS[o.status] || { label: o.status || '—', cls: 'neutral' };
    const sideCls = o.side === 'sell' ? 'side-sell' : 'side-buy';
    const sideLabel = o.side === 'sell' ? '卖出' : '买入';
    const typeLabel = o.type === 'short' ? '短线风控' : '再平衡';
    const log = orderLogOf(o);
    let lockHtml = '';
    if (o.lockReason) {
      const lbCls = o.status === 'review' ? 'review' : (o.status === 'locked' ? 'red' : '');
      const lbTitle = o.status === 'review' ? '复核原因：' : (o.status === 'locked' ? '冻结原因：' : '限制说明：');
      lockHtml += '<div class="lock-box ' + lbCls + '"><b>' + lbTitle + '</b>' + Q.esc(o.lockReason) + '</div>';
    }
    if (o.status === 'preschedule') {
      lockHtml += '<div class="lock-box"><b>执行窗口：</b>不在 14:30–15:00 决策窗口，已标为预排。</div>';
    }
    let logHtml = '';
    if (log) {
      const cls = log.status === 'done' ? 'accent' : (log.status === 'skipped' ? 'warn' : 'info');
      logHtml = '<span class="tag ' + cls + '">' + Q.esc(ORDER_LOG_LABEL[log.status] || log.status) + (log.tradeId ? ' · 已记一笔' : '') + '</span>';
    }
    let actions = '';
    if (o.status !== 'locked') {
      actions = '<div class="order-actions">' +
        (log && log.status === 'checked' ? '' : '<button class="btn btn-ghost btn-xs" data-action="order-set" data-order="' + Q.esc(o.id) + '" data-state="checked">已核对</button>') +
        '<button class="btn btn-soft btn-xs" data-action="open-order-exec" data-order="' + Q.esc(o.id) + '">' + (log && log.status === 'done' ? (log.tradeId ? '已记一笔' : '同步记一笔') : '已执行') + '</button>' +
        (log && log.status === 'skipped' ? '' : '<button class="btn btn-ghost btn-xs" data-action="order-set" data-order="' + Q.esc(o.id) + '" data-state="skipped">跳过</button>') +
        (log ? '<button class="btn btn-ghost btn-xs" data-action="order-clear" data-order="' + Q.esc(o.id) + '">清除</button>' : '') +
        '</div>';
    }
    const riskLine = Q.finite(Q.num(o.riskPct))
      ? '<div class="fee-line">风险预算占用 ' + Q.fmtFixed(Q.num(o.riskPct), 2) + '%（约 ¥' + Q.fmtFixed(Q.num(o.riskAmount), 2) + '）' + (Q.finite(Q.num(o.rr)) ? ' · 含费 R:R ' + Q.fmtFixed(Q.num(o.rr), 2) : ' · R:R 豁免（' + Q.roleLabel(o.strategyType) + '仓再平衡）') + '</div>'
      : '';
    return '<article class="order-card">' +
      '<div class="order-top"><span class="side-badge ' + sideCls + '">' + sideLabel + '</span>' +
        '<div class="order-who"><div class="order-name">' + Q.esc(o.name) + '</div>' +
        '<div class="order-meta"><span>' + Q.esc(o.code) + '</span><span>·</span><span>' + Q.roleLabel(o.strategyType) + ' · ' + typeLabel + '</span>' +
        '<span>·</span><span>配置 ' + Q.fmtFixed(Q.num(o.configuredWeight), 1) + '% × ' + Q.fmtFixed(pr.targetRatio, 2) + '</span></div></div>' +
        '<div class="order-right"><div class="order-amount">约 ¥' + Q.fmtFixed(o.amount, 2) + '</div><div class="order-status"><span class="pill small ' + st.cls + '">' + st.label + '</span>' + logHtml + '</div></div>' +
      '</div>' +
      '<div class="order-reason">' + Q.esc(o.reason) + '</div>' +
      '<div class="order-detail">' + Q.esc(o.detail) + '</div>' +
      lockHtml +
      riskLine +
      (o.feeNote ? '<div class="fee-line">' + Q.esc(o.feeNote) + '</div>' : '') +
      (o.invalidationRule ? '<details class="order-rule"><summary>失效 / 止盈纪律</summary><div class="order-rule-body"><b>失效：</b>' + Q.esc(o.invalidationRule) + '<br><b>止盈：</b>' + Q.esc(o.profitTargetRule || '') + '</div></details>' : '') +
      actions +
      '</article>';
  }
  function renderBlocked(o) {
    const diff = Q.finite(Q.num(o.diff)) ? Q.num(o.diff) : ((Q.num(o.targetAmount) || 0) - (Q.num(o.currentAmount) || 0));
    const amt = Q.finite(Q.num(o.amount)) ? Q.num(o.amount) : 0;
    return '<article class="blocked-card">' +
      '<span class="blocked-x">' + ICONS.x + '</span>' +
      '<div class="blocked-main"><div class="blocked-name-line"><span class="blocked-name">' + Q.esc(o.name) + '</span><span class="row-code">' + Q.esc(o.code) + '</span><span class="tag warn">' + Q.esc(GATE_LABEL[o.gate] || o.gate || 'GATE') + ' Gate</span></div>' +
      '<div class="blocked-reason">' + Q.esc(o.blockReason || o.reason || '') + '</div></div>' +
      '<div class="blocked-right"><span class="blocked-diff accent">' + (amt > 0 ? Q.fmtMoney(amt) : '预算已满') + '</span><span class="blocked-amt">' + (amt > 0 ? '预算内上限' : ('低配差额 ' + Q.fmtSignedMoney(diff))) + '</span></div>' +
      '</article>';
  }
  function renderTargets(pr) {
    const rows = (pr.targetRows || []).slice();
    rows.sort(function (a, b) { return (b.currentWeight || 0) - (a.currentWeight || 0); });
    if (!rows.length) return '<div class="empty-state">暂无目标配置</div>';
    const sum = Q.finite(Q.num(pr.targetWeightSum)) ? Q.num(pr.targetWeightSum) : (pr.pcfg ? L.targetSum(pr.pcfg.targets) : 0);
    const bad = !!pr.configError || Math.abs(sum - 100) > 0.05;
    const head = '<div class="target-summary" style="display:flex;justify-content:space-between;align-items:center;gap:8px;margin-bottom:8px;font-size:12px;color:var(--muted,#7a8194)"><span>权重合计 <b class="' + (bad ? 'warn' : 'ok') + '">' + Q.fmtFixed(sum, 2) + '%</b>' + (pr.minCashReserve > 0 ? ' · 最低保留现金 ' + Q.fmtMoney(pr.minCashReserve) : '') + '</span><span>仅作对照，不直接生成指令</span></div>';
    return head + '<div class="target-list">' + rows.map(function (r) {
      const hit = targetStatus(r, pr);
      const diffCls = hit.label === '可执行加仓' ? 'accent' : (hit.label === '可执行减仓' ? 'info' : (hit.cls === 'fail' || hit.cls === 'warn' ? 'warn' : 'faint'));
      const pctFill = r.targetWeight > 0 ? Math.min(100, Math.max(0, r.currentWeight / r.targetWeight * 100)) : 0;
      return '<div class="target-row">' +
        '<div class="target-top"><span class="target-name">' + Q.esc(r.name) + ' <span class="target-code">' + Q.esc(r.code) + '</span></span>' +
        '<span class="pill small ' + hit.cls + '">' + hit.label + (r.qdii ? ' · QDII' : '') + ' · ' + Q.roleLabel(r.strategyType || 'trend') + '</span>' +
        '<span class="target-diff ' + diffCls + '">' + Q.fmtSignedMoney(r.diff) + '</span></div>' +
        '<div class="target-bottom"><span>现 <b>' + Q.fmtFixed(r.currentWeight, 1) + '%</b> → 目标 <b>' + Q.fmtFixed(r.targetWeight, 1) + '%</b></span><span>目标金额 <b>' + Q.fmtMoney(r.targetAmount) + '</b></span><span>当前 ' + Q.fmtMoney(r.amount) + '</span></div>' +
        '<div class="target-bar"><i style="width:' + pctFill.toFixed(1) + '%"></i></div></div>';
    }).join('') + '</div>';
  }
  function renderRules(pr) {
    const p = pr.pcfg || {};
    const firstReason = (pr.auditReasons && pr.auditReasons[0]) || '';
    const cov = pr.klineCoverage || { covered: 0, total: 0 };
    function row(k, v) { return '<div class="rule-row"><div class="rule-k">' + k + '</div><div class="rule-v">' + v + '</div></div>'; }
    const riskPer = Q.finite(Q.num(p.riskPerTradePct)) ? Q.num(p.riskPerTradePct) : 0.0075;
    const maxDailyRisk = Q.finite(Q.num(p.maxDailyRiskPct)) ? Q.num(p.maxDailyRiskPct) : 0.02;
    return row('档位 / 目标权益', '<b>' + Q.esc(pr.band) + '</b> / ' + (pr.targetRatio * 100).toFixed(0) + '%') +
      row('数据审计', '<b>' + Q.esc(pr.dataStatus) + '</b> · ' + Q.esc(firstReason)) +
      row('代理K线覆盖', cov.covered + ' / ' + cov.total + ' 只（≥60 根）' + (cov.covered < cov.total ? ' · 未覆盖仅限制买入' : '')) +
      row('决策窗口', Q.esc(pr.windowStatus || '—')) +
      row('再平衡带宽', '≥ ' + Q.fmtFixed(p.band, 1) + ' 个百分点') +
      row('最小差额 / 单笔最低', '≥ ¥' + Q.fmtFixed(p.minDiff, 0) + ' / ¥' + Q.fmtFixed(p.minTrade, 0)) +
      row('单日最多笔数', Q.fmtInt(p.maxOrders) + ' 笔（卖单优先）') +
      row('跨日分批建仓', '第 ' + Q.fmtInt(pr.batchDay || 1) + ' / ' + Q.fmtInt(pr.batchDays || 3) + ' 个交易日（起始 ' + Q.esc(pr.batchStartDate || pr.date) + '）· 剩余缺口 ¥' + Q.fmtFixed(pr.batchRemainingGap != null ? pr.batchRemainingGap : pr.rawBuyBudget, 2) + ' ÷ 剩余 ' + Q.fmtInt(pr.batchRemainDays || 1) + ' 天') +
      row('持有期保护', p.feeGuardDays <= 0 ? '<b>已关闭</b>（仅提示赎回费）' : '<b>硬保护 ' + Q.fmtInt(p.feeGuardDays) + ' 天</b>') +
      row('QDII 规则', '每开放日 15:00 前申赎；T+2 确认，赎回到账 T+10 内') +
      row('买入预算', '¥' + Q.fmtFixed(pr.buyBudget, 2) + '（' + (pr.budgetBlockReason ? '<b>已阻断</b>：' + Q.esc(pr.budgetBlockReason) : '今日基准上限 ¥' + Q.fmtFixed(pr.dailyBudgetBase != null ? pr.dailyBudgetBase : pr.buyBudget, 2) + '（缺口 ¥' + Q.fmtFixed(pr.rawBuyBudget, 2) + ' ÷ 剩余天数）' + (pr.budgetReduced ? ' · 已折减：' + Q.esc(pr.budgetReduceReason || '') : '')) + '）') +
      row('最低保留现金', '¥' + Q.fmtFixed(Q.num(pr.minCashReserve), 2)) +
      row('风控历史', '本机资产点 ' + Q.fmtInt(pr.assetPointCount || 0) + ' 天') +
      row('回撤 / 日周月亏损', '回撤 ' + (Q.finite(pr.drawdownPct) ? Q.fmtFixed(pr.drawdownPct, 1) + '%' : '—') + ' / 日 ' + (Q.finite(pr.dailyPnlPct) ? Q.fmtFixed(pr.dailyPnlPct, 1) + '%' : '—') + ' · 周 ' + (Q.finite(pr.weeklyPnlPct) ? Q.fmtFixed(pr.weeklyPnlPct, 1) + '%' : '—') + ' · 月 ' + (Q.finite(pr.monthlyPnlPct) ? Q.fmtFixed(pr.monthlyPnlPct, 1) + '%' : '—')) +
      row('回撤熔断', '回撤 5%/10%/15%：预算减半 / 暂停买入 / 熔断 5 日' + (pr.circuitBreakerUntil ? ' · <b>冷静期至 ' + Q.esc(pr.circuitBreakerUntil) + '</b>' : '')) +
      row('亏损限额', '日 ' + Q.fmtFixed(Q.num(p.dailyLossLimitPct) * 100, 1) + '% 禁买 · 周 ' + Q.fmtFixed(Q.num(p.weeklyLossLimitPct) * 100, 1) + '% 预算减半 · 月 ' + Q.fmtFixed(Q.num(p.monthlyLossLimitPct) * 100, 1) + '% 禁买') +
      row('单笔 / 日风险上限', Q.fmtFixed(riskPer * 100, 2) + '% / ' + Q.fmtFixed(maxDailyRisk * 100, 2) + '% · 已占用 ' + Q.fmtFixed(Q.num(pr.riskUsedPct), 2) + '%') +
      row('单基金 / 簇上限', Q.fmtInt(p.maxFundPct) + '% / ' + Q.fmtInt(p.maxClusterPct) + '%') +
      row('止损 / 止盈纪律', p.enableShortTerm === false ? '<b>已关闭</b>' : '趋势/反转硬止损；+1R 卖 1/3、+2R 卖 1/2；核心/价值逻辑复核') +
      row('可用现金', '¥' + Q.fmtFixed(p.cash, 2));
  }
  function planSummaryForCopy(pr) {
    return {
      ruleVersion: pr.ruleVersion, date: pr.date, generatedAt: pr.generatedAt, band: pr.band,
      targetRatio: pr.targetRatio, totalAssets: pr.totalAssets, cash: pr.cash, targetEquity: pr.targetEquity,
      dataStatus: pr.dataStatus, dataReasons: pr.dataReasons, windowStatus: pr.windowStatus, actionable: pr.actionable,
      klineCoverage: pr.klineCoverage,
      buyTotal: pr.buyTotal, sellTotal: pr.sellTotal, executableCount: pr.executableCount, prescheduleCount: pr.prescheduleCount, dailyBuyPct: pr.dailyBuyPct, rawBuyBudget: pr.rawBuyBudget,
      lockedCount: pr.lockedCount, reviewCount: pr.reviewCount, buyBudget: pr.buyBudget, equityAfter: pr.equityAfter, riskUsedPct: pr.riskUsedPct,
      orders: pr.orders.map(function (o) {
        return { code: o.code, name: o.name, side: o.side, type: o.type, amount: o.amount, status: o.status, gate: o.gate, reason: o.reason, lockReason: o.lockReason, feeNote: o.feeNote, riskPct: o.riskPct, riskAmount: o.riskAmount, rr: o.rr, log: orderLogOf(o) };
      }),
      blockedOrders: pr.blockedOrders.map(function (o) {
        return { code: o.code, name: o.name, side: o.side, gate: o.gate, amount: o.amount, diff: o.diff, blockReason: o.blockReason };
      }),
      notices: pr.notices
    };
  }
  function buildPlanText(pr) {
    const lines = [];
    lines.push('枢机 QuantPivot 操作单 · ' + pr.date + ' · ' + pr.band + '档 · 数据审计 ' + pr.dataStatus);
    lines.push('总资产 ¥' + Q.fmtFixed(pr.totalAssets, 2) + ' · 可用现金 ¥' + Q.fmtFixed(pr.cash, 2) + ' · 目标现金 ¥' + Q.fmtFixed(pr.targetCash || 0, 2) + '（现金比例 ' + ((pr.cashRatio || 0) * 100).toFixed(0) + '%）· 目标权益 ¥' + Q.fmtFixed(pr.targetEquity, 2) + '（' + (pr.targetRatio * 100).toFixed(1) + '%）');
    lines.push('当日买入预算 ¥' + Q.fmtFixed(pr.buyBudget, 2) + '（' + (pr.batchMode === 'once' ? '一次性' : (pr.batchMode === 'fixed' ? '固定' + (pr.pcfg && pr.pcfg.batchFixedDays || '') + '日' : '自动')) + '分批 第 ' + (pr.batchDay || 1) + '/' + (pr.batchDays || 1) + ' 日，组合缺口未折减 ¥' + Q.fmtFixed(pr.rawBuyBudget, 2) + '）');
    lines.push('窗口：' + pr.windowStatus + ' · 可执行 ' + pr.executableCount + ' · 预排 ' + pr.prescheduleCount + ' · 冻结 ' + pr.lockedCount + ' · 待复核 ' + pr.reviewCount + ' · 未通过 ' + pr.blockedOrders.length);
    lines.push('');
    if (pr.orders.length) {
      lines.push('【订单】');
      pr.orders.forEach(function (o) {
        const st = ORDER_STATUS[o.status] || { label: o.status };
        const log = orderLogOf(o);
        lines.push((o.side === 'sell' ? '卖出' : '买入') + ' ' + o.name + ' ' + o.code + ' 约 ¥' + Q.fmtFixed(o.amount, 2) + ' [' + st.label + (log ? ' / ' + (ORDER_LOG_LABEL[log.status] || log.status) : '') + ']');
        lines.push('  ' + o.reason);
        if (o.lockReason) lines.push('  原因：' + o.lockReason);
        if (o.feeNote) lines.push('  费用：' + o.feeNote);
      });
    } else {
      lines.push('【订单】无 · ' + (pr.noTradeReason || ''));
    }
    if (pr.blockedOrders.length) {
      lines.push('');
      lines.push('【未通过买单 · 不执行】');
      pr.blockedOrders.forEach(function (o) {
        const diff = Q.finite(Q.num(o.diff)) ? Q.num(o.diff) : (o.targetAmount - o.currentAmount);
        lines.push(o.name + ' ' + o.code + ' 低配差额 ' + Q.fmtSignedMoney(diff) + ' [' + (GATE_LABEL[o.gate] || o.gate) + '] ' + o.blockReason);
      });
    }
    lines.push('');
    lines.push('提示：仅本机复算，不自动下单。');
    return lines.join('\n');
  }
  function renderAction() {
    const pr = state.planResult;
    if (!pr) return '<div class="stack"><section class="card"><div class="empty-state"><div class="empty-icon">' + ICONS.action + '</div>等待行情与账本数据…<br><span class="faint">请先刷新行情</span></div></section></div>';
    if (!pr.ok) {
      const noHoldings = !((state.data.config || {}).holdings || []).length;
      return '<div class="stack">' +
        '<section class="card"><div class="empty-state"><div class="empty-icon">' + ICONS.action + '</div><b>' + Q.esc(pr.error || '暂时无法生成操作单') + '</b><br><span class="faint">' + (noHoldings ? '先添加持仓并设置现金与目标权重。' : '请检查可用现金、目标权重与行情快照后重试。') + '</span>' +
        '<div class="sheet-actions">' + (noHoldings ? '<button class="btn btn-primary" data-action="add-holding">＋ 添加持仓</button>' : '') + '<button class="btn btn-soft" data-action="open-plan-settings">规则与目标</button><button class="btn btn-ghost" data-action="refresh">刷新行情</button></div></div></section>' +
        '<div class="fineprint">操作单仅作个人研究与决策参考，不构成投资建议。</div></div>';
    }
    const orders = pr.orders || [];
    const blocked = pr.blockedOrders || [];
    const notices = pr.notices || [];
    const bandClsV = bandCls(pr.band);
    const dCls = dataCls(pr.dataStatus);
    const noticeHtml = notices.map(function (n) {
      let cls = '';
      if (n.indexOf('防守档') === 0) cls = 'accent';
      else if (n.indexOf('数据审计 FAIL') === 0) cls = 'warn';
      else if (/冻结|未通过|失败/.test(n)) cls = 'warn';
      return '<div class="notice-row ' + cls + '"><i class="nd"></i><span class="notice-text">' + Q.esc(n) + '</span></div>';
    }).join('');
    const ordersHtml = orders.length
      ? '<div class="orders-wrap">' + orders.map(function (o) { return renderOrder(o, pr); }).join('') + '</div>'
      : '<section class="card"><div class="empty-state"><div class="empty-icon">' + ICONS.check + '</div>' + Q.esc(pr.noTradeReason || '今日暂无操作单') + '<br><span class="faint">未触发再平衡带宽或类型化买卖信号</span></div></section>';
    const blockedHtml = blocked.length
      ? '<div class="section-head"><h2>未通过买单 · 不执行</h2><span class="card-note">' + blocked.length + ' 笔 · 仅列低配差额</span></div><section class="blocked-wrap">' + blocked.map(renderBlocked).join('') + '</section>'
      : '';
    const logCount = orders.filter(function (o) { return !!orderLogOf(o); }).length;
    return '<div class="stack">' +
      '<section class="card plan-hero">' +
        '<div class="plan-head"><div><h2>今日操作单</h2><div class="plan-date">' + Q.esc(pr.date) + ' · 规则 v' + Q.esc(pr.ruleVersion) + ' · ' + Q.esc(String(pr.generatedAt || '').slice(11, 19)) + '</div></div>' +
        '<div class="plan-tags"><span class="pill ' + bandClsV + '"><i class="dot"></i>' + Q.esc(pr.band) + '档</span><span class="pill ' + dCls + '">数据 ' + Q.esc(pr.dataStatus) + '</span></div></div>' +
        '<div class="asset-grid">' +
          '<div class="asset-cell"><div class="k">总资产</div><div class="v">' + Q.fmtMoney(pr.totalAssets) + '</div><div class="s">持仓 + 可用现金（现金独立仓位）</div></div>' +
          '<button class="asset-cell asset-btn" data-action="open-plan-settings" aria-label="修改可用现金"><div class="k">可用现金 <span class="edit-hint">修改 ›</span></div><div class="v">' + Q.fmtMoney(pr.cash) + '</div><div class="s">目标现金 ' + Q.fmtMoney(pr.targetCash || 0) + ' · 档位比例 ' + ((pr.cashRatio || 0) * 100).toFixed(0) + '%</div></button>' +
          '<div class="asset-cell"><div class="k">目标权益</div><div class="v">' + Q.fmtMoney(pr.targetEquity) + '</div><div class="s">占比 ' + (pr.targetRatio * 100).toFixed(1) + '% · 最低保留 ' + Q.fmtMoney(pr.minCashReserve || 0) + '</div></div>' +
          '<div class="asset-cell"><div class="k">买入预算</div><div class="v">' + Q.fmtMoney(pr.buyBudget) + '</div><div class="s">' + (pr.batchMode === 'once' ? '一次性' : (pr.batchMode === 'fixed' ? '固定' + Q.fmtInt((pr.pcfg && pr.pcfg.batchFixedDays) || pr.batchDays || 1) + '日' : '自动分批')) + ' · 第 ' + Q.fmtInt(pr.batchDay || 1) + '/' + Q.fmtInt(pr.batchDays || 1) + ' 个交易日</div></div>' +
        '</div>' +
        '<div class="plan-band-reason">' + Q.esc(pr.bandReason) + '</div>' +
        '<div class="plan-window-row"><span class="pill info"><i class="dot"></i>' + Q.esc(pr.windowStatus) + '</span><span class="pill neutral">' + ICONS.lock + '仅复算</span><button class="link-btn" data-action="open-plan-settings">规则与目标 ' + ICONS.chevron + '</button><button class="link-btn" data-action="open-order-log">操作记录 ' + logCount + ' ' + ICONS.chevron + '</button><button class="link-btn" data-action="open-dca">定投计划 ' + ((state.data.plan && state.data.plan.dcaPlans) ? state.data.plan.dcaPlans.length : 0) + ' ' + ICONS.chevron + '</button></div>' +
        '<div class="readonly-note">' + ICONS.info + '<div>本机复算，不自动下单。' + (pr.actionable ? '请到销售平台手动操作。' : '未到窗口，订单为预排。') + '</div></div>' +
      '</section>' +
      (notices.length ? '<section class="card notice-card">' + noticeHtml + '</section>' : '') +
      '<div class="section-head"><h2>精确订单</h2><span class="card-note">可执行 ' + pr.executableCount + ' · 预排 ' + pr.prescheduleCount + ' · 冻结 ' + pr.lockedCount + ' · 待复核 ' + pr.reviewCount + '</span></div>' +
      ordersHtml + blockedHtml +
      '<div class="section-head"><h2>目标配置对照</h2><span class="card-note">保留现金 ¥' + Q.fmtFixed(Q.num(pr.minCashReserve), 0) + ' · 目标权益 ' + (pr.targetRatio * 100).toFixed(0) + '%</span></div>' +
      '<section class="card">' + renderTargets(pr) + '</section>' +
      '<div class="section-head"><h2>规则核对 · v3.8</h2><span class="card-note">点右上角盾牌修改</span></div>' +
      '<section class="card"><div class="rules-list">' + renderRules(pr) + '</div>' +
        '<details class="raw-details"><summary><span>查看本次复算摘要（JSON）</span>' + ICONS.chevronDown + '</summary><pre class="raw-json">' + Q.esc(JSON.stringify(planSummaryForCopy(pr), null, 2)) + '</pre></details>' +
      '</section>' +
      '<div class="fineprint">仅作研究参考，不构成投资建议；15:00 前提交按当日净值确认。</div>' +
      '</div>';
  }

  // ---------------- settings ----------------
  // ---------------- research tab: signals / backtest / review / news ----------------
  function ensureResearch() {
    const r = state.research;
    if (r.mode === 'signals') { if (!r.signals && !r.scanning) startSignalScan(); }
    else if (r.mode === 'backtest') { if (!state.research.backtest.cache[r.strategy] && !state.research.backtest.loading) startBacktest(); }
    else if (r.mode === 'news') { if (!r.news && !r.newsLoading) loadNews(); }
  }
  function actionCls(a) {
    if (a === '技术转弱' || a === '回撤提示' || a === '过热提示') return 'warn';
    if (a === '趋势偏多') return 'pass';
    return 'neutral';
  }
  function scoreCls(sc) { return sc >= 70 ? 'attack' : (sc <= 40 ? 'defense' : 'neutralband'); }

  async function startSignalScan() {
    const R = state.research;
    if (R.scanning) return;
    const seq = ++R.scanSeq;
    R.scanning = true; R.scanError = '';
    if (state.tab === 'research') renderAll(false);
    try {
      if (!window.QPResearch) throw new Error('研究模块未加载');
      const targets = window.QPResearch.buildSignalTargets(state.data.config || {}, state.data.researchPool || []);
      if (!targets.length) { if (seq === R.scanSeq) { R.signals = []; R.scanAt = Q.timeStr(Q.beijingNow()); R.scanning = false; } if (state.tab === 'research') renderAll(false); return; }
      const res = await window.QPResearch.scanTargets(targets);
      if (seq !== R.scanSeq) return;
      res.sort(function (a, b) { return (b.ok ? 1 : 0) - (a.ok ? 1 : 0) || (b.score || 0) - (a.score || 0); });
      R.signals = res; R.scanAt = Q.timeStr(Q.beijingNow());
    } catch (e) { if (seq === R.scanSeq) R.scanError = String((e && e.message) || e); }
    if (seq !== R.scanSeq) return;
    R.scanning = false;
    if (state.tab === 'research') renderAll(false);
  }

  async function startBacktest(force) {
    const B = state.research.backtest;
    const seq = ++B.seq;
    if (B.bars && !force) { runBacktestCompute(); if (state.tab === 'research') renderAll(false); return; }
    B.loading = true; B.error = '';
    if (state.tab === 'research') renderAll(false);
    try {
      if (!window.QPResearch) throw new Error('研究模块未加载');
      const tg = B.target || DEFAULT_BT_TARGET;
      const klDef = btTargetKline(tg);
      if (!klDef) throw new Error(tg.market === 'jj' ? '该场外基金缺少 ETF/指数代理，请在持仓中配置跟踪 ETF 或更换标的' : (tg.market === 'us' ? '美股个股 K 线暂未接入手机端' : '该市场暂不支持 K 线回测'));
      const kl = await Q.fetchKline(klDef.secid, klDef.sina, klDef.sym, B.barsCount);
      if (seq !== B.seq) return;
      if (!kl || !kl.bars || kl.bars.length < 40) throw new Error((kl && kl.error) || ((tg.name || tg.code) + ' K线不足 40 根，稍后重试'));
      B.bars = kl.bars; B.barsSource = kl.source || '';
      B.cache = {};
      runBacktestCompute();
    } catch (e) {
      if (seq !== B.seq) return;
      B.bars = null; B.cache = {};
      B.error = '回测数据获取失败：' + String((e && e.message) || e) + '（可稍后重试或在「自定义」里更换标的）';
    }
    if (seq !== B.seq) return;
    B.loading = false;
    if (state.tab === 'research') renderAll(false);
  }
  function runBacktestCompute() {
    const B = state.research.backtest;
    if (!B.bars || !window.QPResearch) return;
    const tg = B.target || DEFAULT_BT_TARGET;
    B.cache = {};
    const feeModel = {
      mode: B.feeMode === 'fund' ? 'fund' : 'simple',
      feeRate: Number(B.feePct) / 100,
      buyFeeRate: Number(B.buyFeePct) / 100,
      redeemLt7: Number(B.redeemLt7) / 100,
      redeemLt30: Number(B.redeemLt30) / 100,
      redeemLt180: Number(B.redeemLt180) / 100,
      redeemGe180: Number(B.redeemGe180) / 100
    };
    const res = window.QPResearch.backtest(B.bars, B.strategy, Number(B.feePct) / 100, Number(B.splitPct) / 100, feeModel);
    if (res && res.ok) {
      res.benchLabel = tg.name || '标的'; res.feePct = Number(B.feePct); res.splitPct = Number(B.splitPct);
      res.feeMode = feeModel.mode; res.buyFeePct = Number(B.buyFeePct); res.redeemLt7Pct = Number(B.redeemLt7); res.redeemLt30Pct = Number(B.redeemLt30);
      res.redeemLt180Pct = Number(B.redeemLt180); res.redeemGe180Pct = Number(B.redeemGe180);
    }
    B.cache[B.strategy] = res;
  }
  function backtestSvg(r) {
    if (!r || !r.equity || !r.equity.length) return '';
    const W = 320, H = 150, padL = 30, padR = 8, padT = 10, padB = 20;
    const n = r.equity.length;
    let lo = Infinity, hi = -Infinity;
    for (let i = 0; i < n; i++) {
      const a = r.equity[i], b = r.bench && i < r.bench.length ? r.bench[i] : a;
      if (Q.finite(a)) { if (a < lo) lo = a; if (a > hi) hi = a; }
      if (Q.finite(b)) { if (b < lo) lo = b; if (b > hi) hi = b; }
    }
    if (!Q.finite(lo) || !Q.finite(hi) || hi <= lo) return '';
    const span = hi - lo; lo -= span * 0.06; hi += span * 0.06;
    const X = function (i) { return padL + (W - padL - padR) * (n > 1 ? i / (n - 1) : 0.5); };
    const Y = function (v) { return padT + (H - padT - padB) * (1 - (v - lo) / (hi - lo)); };
    function poly(arr) {
      if (!arr || !arr.length) return '';
      let d = '';
      for (let i = 0; i < arr.length; i++) if (Q.finite(arr[i])) d += (d ? 'L' : 'M') + X(i).toFixed(1) + ' ' + Y(arr[i]).toFixed(1) + ' ';
      return d;
    }
    const splitX = r.hasOos && r.splitDay > 0 && r.splitDay < n ? X(r.splitDay).toFixed(1) : '';
    let grid = '';
    for (let g = 0; g <= 3; g++) {
      const v = lo + (hi - lo) * g / 3, yy = Y(v).toFixed(1);
      grid += '<line x1="' + padL + '" y1="' + yy + '" x2="' + (W - padR) + '" y2="' + yy + '" stroke="var(--line)" stroke-width="1"/>' +
        '<text x="' + (padL - 4) + '" y="' + (Number(yy) + 3) + '" text-anchor="end" font-size="8" fill="var(--text-3)">' + v.toFixed(2) + '</text>';
    }
    let svg = '<svg class="bt-chart" viewBox="0 0 ' + W + ' ' + H + '" role="img" aria-label="策略与' + Q.esc(r.benchLabel || '基准') + '资金曲线">' + grid;
    if (splitX) svg += '<line x1="' + splitX + '" y1="' + padT + '" x2="' + splitX + '" y2="' + (H - padB) + '" stroke="var(--warn)" stroke-width="1" stroke-dasharray="3 3"/>' +
      '<text x="' + (Number(splitX) + 4) + '" y="' + (padT + 9) + '" font-size="8" fill="var(--text-3)">样本外 →</text>';
    svg += '<path d="' + poly(r.bench) + '" fill="none" stroke="var(--text-3)" stroke-width="1.4" opacity="0.85"/>';
    svg += '<path d="' + poly(r.equity) + '" fill="none" stroke="var(--accent)" stroke-width="2"/>';
    svg += '</svg>';
    return svg;
  }

  async function loadNews(force) {
    const R = state.research;
    if (R.newsLoading) return;
    R.newsLoading = true; R.newsError = '';
    if (state.tab === 'research') renderAll(false);
    try {
      if (!window.QPResearch) throw new Error('研究模块未加载');
      const res = await window.QPResearch.fetchNews();
      if (res && res.ok) { R.news = res; R.newsAt = Q.timeStr(Q.beijingNow()); }
      else { R.newsError = (res && res.error) || '资讯暂不可用'; if (!R.news) R.news = { ok: false, items: [], source: '' }; }
    } catch (e) { R.newsError = String((e && e.message) || e); }
    R.newsLoading = false;
    if (state.tab === 'research') renderAll(false);
  }

  function renderResearch() {
    const R = state.research;
    const modes = [['signals', '信号'], ['backtest', '回测'], ['review', '复盘'], ['news', '资讯'], ['snapshot', '桌面']];
    const seg = '<div class="segmented research-seg" role="group" aria-label="研究模块">' + modes.map(function (m) {
      return '<button class="' + (R.mode === m[0] ? 'active' : '') + '" data-action="research-mode" data-mode="' + m[0] + '" aria-pressed="' + (R.mode === m[0]) + '">' + m[1] + '</button>';
    }).join('') + '</div>';
    let body = '';
    if (R.mode === 'signals') body = renderSignals();
    else if (R.mode === 'backtest') body = renderBacktest();
    else if (R.mode === 'review') body = renderReview();
    else if (R.mode === 'snapshot') body = renderDeskSnapshot();
    else body = renderNews();
    return '<div class="stack">' + seg + body + '</div>';
  }

  // ---------------- v1.4.1 桌面研究快照（只读展示，不参与本机操作单/策略计算） ----------------
  function snapN(v, d) { return Q.finite(v) ? Number(v).toFixed(d == null ? 2 : d) : '—'; }
  function snapSigned(v, d) { return Q.finite(v) ? (v > 0 ? '+' : '') + Number(v).toFixed(d == null ? 2 : d) : '—'; }
  function snapPct(v, d) { return Q.finite(v) ? (v > 0 ? '+' : '') + Number(v).toFixed(d == null ? 2 : d) + '%' : '—'; }
  function snapDd(v, d) { return Q.finite(v) ? '-' + Math.abs(Number(v)).toFixed(d == null ? 2 : d) + '%' : '—'; }
  function snapRow(k, v) { return '<div class="rule-row"><div class="rule-k">' + k + '</div><div class="rule-v">' + v + '</div></div>'; }
  function snapBlock(title, sub, inner) {
    return '<section class="card"><div class="card-title-row"><div><h3 class="card-title">' + title + '</h3>' + (sub ? '<span class="card-note">' + sub + '</span>' : '') + '</div></div>' + inner + '</section>';
  }
  function renderDeskSnapshot() {
    const sn = state.data && state.data.researchSnapshot;
    let head = '<section class="card"><div class="card-title-row"><div><h3 class="card-title">桌面研究快照</h3><span class="card-note">只读展示 · 不参与本机操作单/策略计算</span></div></div>';
    if (!sn || typeof sn !== 'object') {
      return head + '<div class="empty-state"><div class="empty-icon">' + ICONS.research + '</div>尚未同步桌面研究快照<br><span class="faint">在桌面端「因子中心 → 更新体检」生成后，执行「设置 → 与桌面同步」；Android 仅阅读，不改权重与操作单</span></div></section>';
    }
    const pf = sn.portfolio || {};
    const fw = sn.forward || {};
    const lb = sn.lockbox || {};
    head += snapRow('生成时间', Q.esc(sn.generatedAt || '—')) +
      snapRow('版本 / 规则', Q.esc((sn.appVersion || '—') + ' · ' + (sn.ruleVersion || '—'))) +
      snapRow('研究池 / 样本', Q.esc(String(sn.universeLoaded == null ? '—' : sn.universeLoaded) + '/' + String(sn.universeTotal == null ? '—' : sn.universeTotal) + ' 只 · ' + String(sn.symbols == null ? '—' : sn.symbols) + ' 标的 · ' + String(sn.tradingDays == null ? '—' : sn.tradingDays) + ' 日')) +
      snapRow('因子证据门槛', Q.esc(String(sn.passedCount == null ? '—' : sn.passedCount) + '/' + String(sn.factorCount == null ? '—' : sn.factorCount) + ' 通过（仅候选/观察，不改权重）')) +
      snapRow('PBO / 试验登记', Q.esc(snapN(sn.pbo == null ? null : sn.pbo * 100, 1) + '% · ' + String(sn.trialCount == null ? '—' : sn.trialCount) + ' 次')) +
      '<div class="card-note note-top">' + Q.esc((sn.notes && sn.notes[0]) || '缺失数据不补造；纸面模拟前向验证通过前，新因子/策略不进入正式操作单。') + '</div></section>';

    // 组合级回测
    let pfHtml = '';
    if (!pf.ok) pfHtml = '<div class="empty-state">组合回测未运行：' + Q.esc(pf.error || '无数据') + '</div>';
    else {
      pfHtml = '<div class="snap-metrics">' +
        snapMetric('总收益', snapPct(pf.totalReturn, 2), Q.clsOf(pf.totalReturn)) +
        snapMetric('年化', snapPct(pf.annReturn, 2), Q.clsOf(pf.annReturn)) +
        snapMetric('最大回撤', snapDd(pf.maxDrawdown, 2), 'neg') +
        snapMetric('Sharpe / Sortino', snapN(pf.sharpe, 2) + ' / ' + snapN(pf.sortino, 2), '') +
        snapMetric('Calmar', snapN(pf.calmar, 2), '') +
        snapMetric('费用拖累', snapN(pf.totalFeePct, 2) + '%', '') +
        '</div>' +
        snapRow('区间 / 交易日', Q.esc((pf.startDate || '—') + ' ~ ' + (pf.endDate || '—') + ' · ' + String(pf.days || 0) + ' 日')) +
        snapRow('交易 / 再平衡', Q.esc(String(pf.trades || 0) + ' 笔 · 再平衡 ' + String(pf.rebalanceCount || 0) + ' · 止损 ' + String(pf.stopLossCount || 0) + ' · 止盈 ' + String(pf.takeProfitCount || 0))) +
        snapRow('换手 / 目标现金', Q.esc(snapN(pf.turnoverMultiple, 2) + '× · ' + snapN(pf.cashRatioTarget == null ? null : pf.cashRatioTarget * 100, 1) + '%')) +
        ((pf.notes && pf.notes.length) ? '<div class="card-note note-top">' + pf.notes.map(function (x) { return Q.esc(x); }).join('<br>') + '</div>' : '') +
        ((pf.missingAssets && pf.missingAssets.length) ? '<div class="warn-box note-top">缺失：' + pf.missingAssets.map(function (x) { return Q.esc(x); }).join('；') + '</div>' : '');
    }
    let html = head + snapBlock('组合级回测', '按 plan.json 关键规则近似 · 只读', pfHtml);

    // 策略稳健性
    const ma = sn.multiAsset || [];
    let maHtml = '';
    if (!ma.length) maHtml = '<div class="empty-state">无多资产回测结果</div>';
    else {
      const okRows = ma.filter(function (r) { return r && r.ok; });
      const badRows = ma.filter(function (r) { return r && !r.ok; });
      maHtml = '<div class="snap-list">' + okRows.map(function (r) {
        return '<div class="snap-row"><div class="snap-row-head"><b>' + Q.esc(r.name || '') + '</b><span class="pill small neutral">' + Q.esc(r.strategy || '') + '</span><span class="pill small ' + (r.excessReturn > 0 ? 'pass' : 'fail') + '">超额 ' + snapPct(r.excessReturn, 2) + '</span></div>' +
          '<div class="snap-row-nums"><span>总 ' + snapPct(r.totalReturn, 2) + '</span><span>回撤 ' + snapDd(r.maxDrawdown, 2) + '</span><span>Sharpe ' + snapN(r.sharpe, 2) + '</span><span>Sortino ' + snapN(r.sortino, 2) + '</span><span>Calmar ' + snapN(r.calmar, 2) + '</span><span>胜率 ' + (Q.finite(r.winRate) ? snapN(r.winRate, 0) + '%' : '—') + '</span><span>盈亏比 ' + snapN(r.profitLossRatio, 2) + '</span><span>1年超额胜率 ' + (Q.finite(r.rolling1yExcessWinRate) ? snapN(r.rolling1yExcessWinRate, 0) + '%' : '—') + '</span></div></div>';
      }).join('') + '</div>';
      if (badRows.length) maHtml += '<div class="card-note note-top">数据缺失（未纳入、不补造）：' + badRows.map(function (r) { return Q.esc((r.name || '') + ' · ' + (r.strategy || '') + '：' + (r.error || '不可得')); }).join('；') + '</div>';
      if (sn.missingAssets && sn.missingAssets.length) maHtml += '<div class="warn-box note-top">核心资产缺失：' + sn.missingAssets.map(function (x) { return Q.esc(x); }).join('；') + '</div>';
    }
    html += snapBlock('多资产策略回测', '3 策略 × 7 大核心资产 · 固定参数', maHtml);

    // 压力 + 过拟合
    let ovHtml = snapRow('费用压力（×0.5/1.0/1.5/2.0）', Q.esc([snapPct(sn.stressReturnHalfFee, 2), snapPct(sn.stressReturnBaseFee, 2), snapPct(sn.stressReturnOneHalfFee, 2), snapPct(sn.stressReturnDoubleFee, 2)].join(' / '))) +
      snapRow('PBO（CSCV）', Q.esc(snapN(sn.pbo == null ? null : sn.pbo * 100, 1) + '% · 组合 ' + String(sn.pboCombos || 0) + ' · 候选 ' + String(sn.pboStrategies || 0) + ' 个 · 试验 ' + String(sn.trialCount || 0) + ' 次'));
    const dsr = sn.dsr || [], pl = sn.plateau || [], wf = sn.walkForward || [];
    if (dsr.length) ovHtml += '<div class="snap-subtitle">DSR / bootstrap</div>' + dsr.map(function (d) {
      return '<div class="snap-row"><div class="snap-row-head"><b>' + Q.esc(d.strategy || '') + '</b><span class="pill small neutral">DSR ' + (Q.finite(d.dsr) ? snapN(d.dsr * 100, 1) + '%' : '—') + '</span><span class="pill small neutral">Sha ' + snapN(d.sharpe, 2) + '</span></div>' +
        '<div class="snap-row-nums"><span>年化 95%：' + snapPct(d.annLow, 1) + ' ~ ' + snapPct(d.annHigh, 1) + '</span><span>Sharpe 95%：' + snapN(d.sharpeLow, 2) + ' ~ ' + snapN(d.sharpeHigh, 2) + '</span></div></div>';
    }).join('');
    if (pl.length) ovHtml += '<div class="snap-subtitle">参数高原</div>' + pl.map(function (p) {
      return snapRow(Q.esc(p.strategy || ''), Q.esc(String(p.goodConfigs || 0) + '/' + String(p.configs || 0) + ' 邻域跑赢（' + (Q.finite(p.goodRatio) ? snapN(p.goodRatio * 100, 1) : '—') + '%）· 超额中位 ' + snapPct(p.medianExcess, 2)));
    }).join('');
    if (wf.length) ovHtml += '<div class="snap-subtitle">Walk-Forward（4 段）</div>' + wf.map(function (w) {
      return '<div class="snap-row"><div class="snap-row-head"><b>' + Q.esc(w.strategy || '') + '</b><span class="pill small ' + (w.passed ? 'pass' : 'warn') + '">' + (w.passed ? '通过初筛' : '仅观察') + '</span></div>' +
        '<div class="snap-row-nums"><span>rolling 中位/最差 ' + snapPct(w.rollingMedianExcess, 2) + ' / ' + snapPct(w.rollingWorstExcess, 2) + '（正 ' + String(w.rollingPositive || 0) + '/失败 ' + String(w.rollingFailed || 0) + '）</span><span>anchored ' + snapPct(w.anchoredMedianExcess, 2) + ' / ' + snapPct(w.anchoredWorstExcess, 2) + '</span><span>稳健分 ' + snapPct(w.robustScore, 2) + '</span></div></div>';
    }).join('');
    html += snapBlock('压力测试 / 过拟合体检', 'PBO · DSR · 参数高原 · Walk-Forward', ovHtml);

    // 锁箱与因子门槛
    let lockHtml = snapRow('锁箱状态', '<span class="pill small ' + (lb.invalidated ? 'fail' : (lb.status ? 'info' : 'neutral')) + '">' + Q.esc(lb.status || '未运行') + '</span> ' + (lb.id ? Q.esc(lb.id) : '')) +
      (lb.message ? '<div class="card-note note-top">' + Q.esc(lb.message) + '</div>' : '') +
      (lb.resultSummary ? '<div class="card-note">' + Q.esc(lb.resultSummary) + '</div>' : '');
    html += snapBlock('锁箱验证', '固定留出只跑一次 · 规则冻结', lockHtml);
    const decs = sn.factorDecisions || [];
    let decHtml = decs.length ? '<div class="snap-list">' + decs.map(function (d) {
      return '<div class="snap-row"><div class="snap-row-head"><b>' + Q.esc(d.factorId || '') + '</b><span class="pill small ' + (d.passed ? 'pass' : 'warn') + '">' + (d.passed ? '候选' : '观察') + '</span>' + (d.cluster ? '<span class="pill small neutral">' + Q.esc(d.cluster) + '</span>' : '') + '</div>' +
        '<div class="snap-row-nums"><span>20日IC ' + snapSigned(d.rankIC20, 3) + '</span><span>NW t ' + snapSigned(d.nwT20, 2) + '</span><span>FDR q ' + snapN(d.fdrQ20, 3) + '</span><span>OOS ' + snapSigned(d.oosIC20, 3) + '</span><span>覆盖 ' + (Q.finite(d.coverage20) ? snapN(d.coverage20 * 100, 0) + '%' : '—') + '</span><span>单调 ' + snapSigned(d.monotonicity20, 2) + '</span><span>成本后多空 ' + snapSigned(d.costSpread20, 2) + '</span><span>增量IC ' + snapSigned(d.residualIC, 3) + '</span></div>' +
        '<div class="snap-row-note">' + Q.esc(d.reason || '') + '</div></div>';
    }).join('') + '</div>' : '<div class="empty-state">无因子门槛结果</div>';
    html += snapBlock('因子证据门槛', '未过门槛只观察，不改评分权重', decHtml);

    // 前向验证
    let fwHtml = snapRow('纸面模拟', '<span class="pill small ' + (fw.gatePassed ? 'pass' : 'warn') + '">' + (fw.gatePassed ? '前向闸门通过' : '样本不足/未通过') + '</span>') +
      snapRow('区间 / 样本', Q.esc((fw.startDate || '—') + ' ~ ' + (fw.endDate || '—') + ' · ' + snapN(fw.weeks, 1) + ' 周 · 平仓 ' + String(fw.closedTrades || 0) + ' 笔')) +
      snapRow('触发率 / 胜率', Q.esc(snapN(fw.triggerRatePct, 1) + '% · ' + (Q.finite(fw.winRate) ? snapN(fw.winRate, 1) + '%' : '—'))) +
      snapRow('费用 / 回撤偏差', Q.esc(snapN(fw.feePct, 2) + '% · ' + (Q.finite(fw.drawdownDeviationPct) ? snapSigned(fw.drawdownDeviationPct, 1) + 'pp' : '—'))) +
      (fw.sampleNote ? '<div class="card-note note-top">' + Q.esc(fw.sampleNote) + '</div>' : '') +
      (fw.gateNote ? '<div class="card-note">' + Q.esc(fw.gateNote) + '</div>' : '');
    html += snapBlock('纸面模拟前向验证', '只读统计 data/paper · 不自动调权', fwHtml);

    // 归因 + 失效 + 晋升
    const at = sn.attribution || [], fl = sn.failures || [], pm = sn.promotions || [];
    let atHtml = '';
    if (at.length) atHtml += '<div class="snap-subtitle">操作单 / 目标配置归因</div>' + at.map(function (a) {
      return '<div class="snap-row"><div class="snap-row-head"><b>' + Q.esc(a.name || '') + '</b><span class="row-code">' + Q.esc(a.code || '') + '</span><span class="pill small neutral">' + Q.esc(a.side || '') + '</span><span class="pill small neutral">' + (Q.finite(a.weightPct) ? snapN(a.weightPct, 1) + '%' : '—') + '</span></div>' +
        '<div class="snap-row-nums"><span>' + Q.esc(a.topFactors || '—') + '</span></div>' +
        ((a.failedFactors || a.note) ? '<div class="snap-row-note">' + Q.esc((a.failedFactors ? '失效/未过门槛：' + a.failedFactors + ' · ' : '') + (a.note || '')) + '</div>' : '') + '</div>';
    }).join('') + '';
    if (fl.length) atHtml += '<div class="snap-subtitle">近期失效记录</div><div class="snap-row-note">' + fl.map(function (x) { return Q.esc(x); }).join('<br>') + '</div>';
    if (pm.length) atHtml += '<div class="snap-subtitle">因子晋升状态</div>' + pm.map(function (it) {
      return '<div class="snap-row"><div class="snap-row-head"><b>' + Q.esc(it.factorId || '') + '</b><span class="pill small ' + (it.state === 'active' ? 'pass' : 'info') + '">' + Q.esc(promoLabel(it.state)) + '</span><span class="pill small neutral">证据' + (it.evidencePassed ? '通过' : '未过') + ' · 前向' + (it.forwardGatePassed ? '通过' : '未通过') + '</span></div></div>';
    }).join('') + '<div class="card-note note-top">状态变更须在桌面「因子中心 → 晋升管理」人工确认；手机端只读，不提供调权入口。</div>';
    if (!atHtml) atHtml = '<div class="empty-state">尚无归因、失效或晋升记录</div>';
    html += snapBlock('前向归因与生命周期', '只读 · 人工确认才能晋升', atHtml);
    return html;
  }
  function snapMetric(k, v, cls) {
    return '<div class="snap-metric"><div class="snap-metric-v ' + (cls || '') + '">' + Q.esc(String(v == null ? '—' : v)) + '</div><div class="snap-metric-k">' + Q.esc(k) + '</div></div>';
  }
  function promoLabel(st) {
    return st === 'candidate' ? '候选' : (st === 'observing' ? '观察' : (st === 'probation' ? '试用' : (st === 'active' ? '启用' : (st === 'retired' ? '退役' : String(st || '—')))));
  }

  function renderSignals() {
    const R = state.research;
    const list = R.signals || [];
    const okList = list.filter(function (x) { return x.ok; });
    const badList = list.filter(function (x) { return !x.ok; });
    const poolN = (state.data.researchPool || []).length;
    // 顶部标题卡始终保留「自定义 / 重新扫描」入口，扫描中/报错/空池都不能把功能区藏掉
    let html = '<section class="card"><div class="card-title-row"><div class="sig-head-title"><h3 class="card-title">信号中心</h3><span class="card-note">研究池 ' + poolN + ' 只' + (R.scanAt ? ' · ' + Q.esc(R.scanAt) : '') + (list.length ? ' · 成功 ' + okList.length + '/' + list.length : '') + '</span></div>' +
      '<div class="card-head-actions"><button class="btn btn-soft btn-sm" data-action="research-pool-open">自定义</button>' +
      '<button class="btn btn-soft btn-sm" data-action="research-scan"' + (R.scanning ? ' disabled' : '') + '>' + ICONS.refresh + (R.scanning ? '扫描中' : '重新扫描') + '</button></div></div>' +
      '<div class="card-note">MA5/10/20/60 · MACD · RSI14 · 偏多 ≥70 / 偏空 ≤40</div>' +
      (R.scanError ? '<div class="warn-box">' + Q.esc(R.scanError) + '</div>' : '') + '</section>';
    if (R.scanning) return html + '<section class="card"><div class="empty-state"><div class="empty-icon">' + ICONS.research + '</div>正在扫描 K 线…</div></section>';
    if (R.scanError && !R.signals) return html + '<section class="card"><div class="empty-state"><div class="empty-icon">' + ICONS.alert + '</div>' + Q.esc(R.scanError) + '<div class="sheet-actions"><button class="btn btn-primary" data-action="research-scan">' + ICONS.refresh + '重新扫描</button></div></div></section>';
    if (!list.length) {
      if (!poolN) return html + '<section class="card"><div class="empty-state">研究池为空<br><span class="faint">点「自定义」添加标的，或从持仓/自选一键加入</span><div class="sheet-actions"><button class="btn btn-primary btn-sm" data-action="research-pool-open">管理研究池</button></div></div></section>';
      return html + '<section class="card"><div class="empty-state">研究池暂无可用信号<br><span class="faint">点「重新扫描」或调整研究池</span></div></section>';
    }
    if (okList.length) html += '<div class="signal-list">' + okList.map(function (s) {
      return '<section class="card signal-card"><div class="signal-head"><div class="signal-name"><b>' + Q.esc(s.name) + '</b><span class="row-code">' + Q.esc(s.code) + '</span><span class="pill small neutral">' + Q.esc(s.label || '') + '</span></div>' +
        '<div class="signal-tags"><span class="pill small ' + scoreCls(s.score) + '">评分 ' + Q.esc(String(s.score)) + ' · ' + Q.esc(s.rating || '') + '</span><span class="pill small ' + actionCls(s.action) + '">' + Q.esc(s.action || '') + '</span></div></div>' +
        '<div class="signal-nums"><span>现价 <b>' + Q.fmtPrice(s.price, 2) + '</b></span><span>MA20 ' + Q.fmtPrice(s.ma20, 2) + '</span><span>RSI ' + (Q.finite(s.rsi14) ? s.rsi14.toFixed(1) : '—') + '</span><span>MACD柱 ' + (Q.finite(s.macdHist) ? s.macdHist.toFixed(3) : '—') + '</span></div>' +
        '<div class="signal-reason">' + Q.esc(s.reason || '') + '</div>' +
        '<div class="signal-foot">' + Q.esc(s.date || '') + ' · ' + Q.esc(String(s.bars || 0)) + ' 根日K · 来源 ' + Q.esc(s.source || '—') + (s.proxyFor ? ' · 代理 ' + Q.esc(s.proxyFor) : '') + '</div></section>';
    }).join('') + '</div>';
    if (badList.length) html += '<section class="card"><div class="card-title-row"><h3 class="card-title">暂不可得</h3><span class="card-note">' + badList.length + ' 个</span></div>' +
      badList.map(function (s) { return '<div class="setting-row"><div class="setting-main"><div class="setting-title">' + Q.esc(s.name) + ' <span class="row-code">' + Q.esc(s.code) + '</span></div><div class="setting-desc">' + Q.esc(s.error || '数据不可用') + '</div></div></div>'; }).join('') + '</section>';
    return html;
  }

  function fmtMetric(v, digits, suffix) { return Q.finite(v) ? v.toFixed(digits == null ? 2 : digits) + (suffix || '') : '—'; }
  function pctMetric(v) { return Q.finite(v) ? (v > 0 ? '+' : '') + v.toFixed(2) + '%' : '—'; }
  function renderBacktest() {
    const B = state.research.backtest;
    const tg = B.target || DEFAULT_BT_TARGET;
    const tgName = tg.name || tg.code || '标的';
    const tgLabel = tg.typeLabel || kindLabel(tg.market, tg.kind);
    const inPct = r0Split(B.splitPct);
    const outPct = 100 - inPct;
    const seg = '<div class="segmented bt-strat" role="group" aria-label="回测策略">' + BT_STRATS.map(function (s) {
      return '<button class="' + (B.strategy === s ? 'active' : '') + '" data-action="research-backtest" data-strategy="' + s + '" aria-pressed="' + (B.strategy === s) + '">' + s + '</button>';
    }).join('') + '</div>';
    let html = '<section class="card"><div class="card-title-row"><div class="bt-head-title"><h3 class="card-title">策略回测</h3><span class="card-note">' + Q.esc(tgName) + ' · ' + Q.esc(String(B.barsCount)) + ' 根日K</span></div>' +
      '<button class="btn btn-soft btn-sm" data-action="research-bt-config">自定义</button></div>' +
      '<div class="bt-controls note-top">' + seg +
      '<button class="btn btn-soft btn-sm bt-run-btn" data-action="research-bt-run"' + (B.loading ? ' disabled' : '') + '>' + ICONS.refresh + (B.loading ? '加载中' : '重跑') + '</button></div>' +
      '<div class="card-note note-top"><b>' + Q.esc(tgName) + '</b> <span class="row-code">' + Q.esc(String(tg.code || '')) + '</span> · ' + Q.esc(tgLabel) + (tg.market === 'jj' && btTargetKline(tg) ? ' · ' + Q.esc(btTargetKline(tg).proxyLabel || 'ETF') + ' 代理K线' : '') + ' · T+1</div>' +
      '<div class="card-note note-top">参数固定不寻优 · ' + Q.esc(String(B.barsCount)) + ' 根 · ' + Q.esc(btFeeSummary(B)) + ' · 样本 ' + inPct + '/' + outPct + ' · 历史回测不代表未来</div></section>';
    if (B.loading) return html + '<section class="card"><div class="empty-state">正在获取 K 线并回测…<br><span class="faint">最多 ' + Q.esc(String(B.barsCount)) + ' 根日K</span></div></section>';
    if (B.error) return html + '<section class="card"><div class="empty-state"><div class="empty-icon">' + ICONS.alert + '</div>' + Q.esc(B.error) + '<div class="sheet-actions"><button class="btn btn-primary" data-action="research-bt-run">' + ICONS.refresh + '重试</button><button class="btn btn-soft" data-action="research-bt-config">自定义标的</button></div></div></section>';
    const r = B.cache[B.strategy];
    if (!r) return html + '<section class="card"><div class="empty-state">点击「重跑」获取回测数据</div></section>';
    if (!r.ok) return html + '<section class="card"><div class="empty-state"><div class="empty-icon">' + ICONS.alert + '</div>' + Q.esc(r.error || '回测失败') + '<div class="sheet-actions"><button class="btn btn-primary" data-action="research-bt-config">更换标的 / 参数</button></div></div></section>';
    const oosDiff = r.hasOos ? r.oosReturn - r.oosBenchReturn : NaN;
    const benchCol = tgName + ' 同期';
    const splitIn = r.splitPct || inPct;
    const splitOut = 100 - splitIn;
    const feePct = r.feePct != null ? r.feePct : B.feePct;
    const rFee = { feeMode: r.feeMode || 'simple', feePct: feePct, buyFeePct: r.buyFeePct != null ? r.buyFeePct : B.buyFeePct,
      redeemLt7: r.redeemLt7Pct != null ? r.redeemLt7Pct : B.redeemLt7, redeemLt30: r.redeemLt30Pct != null ? r.redeemLt30Pct : B.redeemLt30,
      redeemLt180: r.redeemLt180Pct != null ? r.redeemLt180Pct : B.redeemLt180, redeemGe180: r.redeemGe180Pct != null ? r.redeemGe180Pct : B.redeemGe180 };
    const feeNoteLine = btFeeSummary(rFee);
    const feeHead = rFee.feeMode === 'fund' ? '累计费用 ' + fmtMetric(r.totalFeePct, 2, '%') : '费用' + feeNoteLine;
    const cells = [
      ['策略总收益', pctMetric(r.totalReturn), r.totalReturn],
      [benchCol, pctMetric(r.benchReturn), r.benchReturn],
      ['策略年化', pctMetric(r.annReturn), r.annReturn],
      ['最大回撤（策略）', pctMetric(-r.maxDrawdown), -r.maxDrawdown],
      ['最大回撤（基准）', pctMetric(-r.benchMaxDrawdown), -r.benchMaxDrawdown],
      ['夏普（rf 1.5%）', fmtMetric(r.sharpe, 2), r.sharpe],
      ['胜率 / 交易次数', (Q.finite(r.winRate) ? r.winRate.toFixed(0) + '%' : '—') + ' / ' + r.trades, r.winRate],
      ['样本交易日', r.days + ' 天', 0],
      ['累计交易费用（占初始本金）', fmtMetric(r.totalFeePct, 2, '%'), 0]
    ];
    html += '<section class="card"><div class="card-title-row"><h3 class="card-title">' + Q.esc(r.strategy) + ' · 回测结果</h3><span class="card-note">' + Q.esc(feeHead) + '</span></div>' +
      '<div class="quote-grid">' + cells.map(function (c) {
        const isDd = c[0].indexOf('最大回撤') === 0;
        const isPerf = !isDd && (c[0].indexOf('收益') >= 0 || c[0].indexOf(' 同期') >= 0 || c[0] === '策略年化');
        const cls = isDd ? 'fall' : (isPerf ? Q.clsOf(c[2]) : '');
        return '<div class="quote-cell"><div class="k">' + Q.esc(c[0]) + '</div><div class="v ' + cls + '">' + c[1] + '</div></div>';
      }).join('') + '</div>' +
      '<div class="note-box note-top">区间：' + Q.esc(r.range || '—') + ' · 标的 ' + Q.esc(tgName) + '（' + Q.esc(String(tg.code || '')) + '）· 数据源 ' + Q.esc(B.barsSource || '—') + ' · 样本 ' + splitIn + '/' + splitOut + '</div>' +
      '<div class="card-note note-top">费用口径：' + Q.esc(feeNoteLine) + ' · 累计 ' + fmtMetric(r.totalFeePct, 2, '%') + '（其中申购 ' + fmtMetric(r.buyFeeTotalPct, 2, '%') + '、赎回 ' + fmtMetric(r.sellFeeTotalPct, 2, '%') + '）' + (rFee.feeMode === 'fund' ? ' · 申购外扣，赎回按持有天数分档' : '') + '</div></section>';
    if (r.hasOos) {
      html += '<section class="card"><div class="card-title-row"><h3 class="card-title">样本外检验（后 ' + splitOut + '%）</h3><span class="pill small ' + (oosDiff >= 0 ? 'pass' : 'warn') + '">' + (oosDiff >= 0 ? '跑赢基准' : '跑输基准') + '</span></div>' +
        '<div class="mini-stats">' +
          '<div class="mini-stat"><div class="k"><span>样本内前 ' + splitIn + '%</span></div><div class="v ' + Q.clsOf(r.isReturn) + '">' + pctMetric(r.isReturn) + '</div><div class="s">最大回撤 ' + pctMetric(-r.isMaxDrawdown) + ' · 基准 ' + pctMetric(r.isBenchReturn) + '</div></div>' +
          '<div class="mini-stat"><div class="k"><span>样本外后 ' + splitOut + '%</span></div><div class="v ' + Q.clsOf(r.oosReturn) + '">' + pctMetric(r.oosReturn) + '</div><div class="s">最大回撤 ' + pctMetric(-r.oosMaxDrawdown) + ' · 基准 ' + pctMetric(r.oosBenchReturn) + '</div></div>' +
          '<div class="mini-stat"><div class="k"><span>样本外超额</span></div><div class="v ' + Q.clsOf(oosDiff) + '">' + pctMetric(oosDiff) + '</div><div class="s">相对' + Q.esc(tgName) + '（第 ' + r.splitDay + ' 根切分）</div></div>' +
        '</div>' +
        (r.oosReturn < 0 && r.isReturn > 0 ? '<div class="warn-box">样本内盈利、样本外转亏，谨慎使用。</div>' : '') +
        '</section>';
    }
    html += '<section class="card"><div class="card-title-row"><h3 class="card-title">资金曲线（起始 = 1.0）</h3><span class="card-note">策略 vs ' + Q.esc(tgName) + '</span></div>' +
      (backtestSvg(r) || '<div class="empty-state">暂无曲线</div>') +
      '<div class="bt-legend"><span><i class="lg-dot accent"></i>策略</span><span><i class="lg-dot muted"></i>' + Q.esc(tgName) + ' 买入持有</span>' + (r.hasOos ? '<span><i class="lg-dot warn"></i>样本切分线</span>' : '') + '</div>' +
      '<div class="card-note note-top">日线收盘出信号，次日收盘执行（T+1）· 场外基金 15:00 截止。</div></section>';
    return html;
  }
  function r0Split(v) {
    const n = Math.round(Number(v));
    return (Q.finite(n) && n >= 50 && n <= 85) ? n : 70;
  }
  function renderReview() {
    const pr = state.planResult;
    const cfg = state.data.config || {};
    const pf = state.data.portfolio || {};
    const s = state.snapshot || {};
    const orders = (pr && pr.orders) || [];
    const blocked = (pr && pr.blockedOrders) || [];
    const logs = [];
    orders.concat(blocked).forEach(function (o) {
      const lg = orderLogOf(o);
      if (lg) logs.push({ order: o, log: lg });
    });
    const doneN = logs.filter(function (x) { return x.log.status === 'done'; }).length;
    const skipN = logs.filter(function (x) { return x.log.status === 'skipped'; }).length;
    const chkN = logs.filter(function (x) { return x.log.status === 'checked'; }).length;
    const trades = pf.trades || [];
    const cash = Q.num(state.data.plan && state.data.plan.cash);
    const total = Q.finite(Q.num(s.fundsTotal)) ? Q.num(s.fundsTotal) + cash : (pr ? Q.num(pr.totalAssets) : NaN);
    const cashRatio = total > 0 ? cash / total * 100 : NaN;
    let html = '<section class="card"><div class="card-title-row"><h3 class="card-title">复盘 · 今日操作与账本</h3><span class="card-note">' + Q.esc(pr ? pr.date : '') + '</span></div>';
    if (!pr) html += '<div class="empty-state">操作单尚未生成</div>';
    else {
      html += '<div class="mini-stats">' +
        '<div class="mini-stat"><div class="k"><span>档位 / 数据</span></div><div class="v">' + Q.esc(pr.band) + '档</div><div class="s">数据 ' + Q.esc(pr.dataStatus) + ' · ' + Q.esc(pr.windowStatus || '—') + '</div></div>' +
        '<div class="mini-stat"><div class="k"><span>今日操作单</span></div><div class="v">' + orders.length + ' 笔</div><div class="s">未通过 ' + blocked.length + ' · 冻结 ' + Q.num(pr.lockedCount) + '</div></div>' +
        '<div class="mini-stat"><div class="k"><span>操作记录</span></div><div class="v">' + logs.length + ' / ' + (orders.length + blocked.length) + '</div><div class="s">已执行 ' + doneN + ' · 已跳过 ' + skipN + ' · 已核对 ' + chkN + '</div></div>' +
        '<div class="mini-stat"><div class="k"><span>现金占比</span></div><div class="v">' + (Q.finite(cashRatio) ? cashRatio.toFixed(1) + '%' : '—') + '</div><div class="s">现金 ' + Q.fmtMoney(cash) + '</div></div>' +
      '</div>';
      const reasons = pr.dataReasons || [];
      html += '<div class="note-box note-top"><b>纪律核对：</b>' + (pr.dataStatus === 'PASS' ? '数据审计通过' : '数据审计 ' + Q.esc(pr.dataStatus) + (reasons.length ? '：' + Q.esc(reasons[0]) : '')) +
        (pr.actionable ? ' · 可逐笔手动复核。' : ' · 当前不可执行。') + '</div>';
    }
    html += '</section>';
    html += '<section class="card"><div class="card-title-row"><h3 class="card-title">操作轨迹</h3><span class="card-note">' + logs.length + ' 条</span></div>';
    if (!logs.length) html += '<div class="empty-state">暂无操作记录<br><span class="faint">在操作页标记订单后汇总到这里</span></div>';
    else html += logs.map(function (x) {
      const o = x.order, lg = x.log;
      const st = ORDER_LOG_LABEL[lg.status] || lg.status || '—';
      const cls = lg.status === 'done' ? 'pass' : (lg.status === 'skipped' ? 'warn' : 'neutral');
      return '<div class="setting-row"><div class="setting-main"><div class="setting-title">' + (o.side === 'sell' ? '卖出' : '买入') + ' ' + Q.esc(o.name || '') + ' <span class="row-code">' + Q.esc(o.code || '') + '</span> <span class="pill small ' + cls + '">' + Q.esc(st) + '</span></div>' +
        '<div class="setting-desc">' + Q.fmtMoney(o.amount) + ' · ' + (lg.tradeId ? '已记一笔流水' : '未记流水') + ' · ' + Q.esc(lg.at ? fmtLocalTime(lg.at) : '') + '</div></div></div>';
    }).join('') + '</section>';
    html += '<section class="card"><div class="card-title-row"><h3 class="card-title">账本与数据质量</h3><span class="pill small ' + (s.dataComplete >= 5 ? 'pass' : 'warn') + '">完整度 ' + Q.esc(String(s.dataComplete == null ? '—' : s.dataComplete)) + '/5</span></div>' +
      '<div class="quote-grid">' +
        '<div class="quote-cell"><div class="k">持仓 / 流水</div><div class="v">' + ((cfg.holdings || []).length) + ' 只 · ' + flowCount(pf) + ' 条</div></div>' +
        '<div class="quote-cell"><div class="k">累计持有收益</div><div class="v ' + Q.clsOf(Q.num(s.fundsProfit)) + '">' + Q.fmtSignedMoney(Q.num(s.fundsProfit)) + '</div></div>' +
        '<div class="quote-cell"><div class="k">代理K线覆盖</div><div class="v">' + (pr && pr.klineCoverage ? pr.klineCoverage.covered + ' / ' + pr.klineCoverage.total : '—') + '</div></div>' +
        '<div class="quote-cell"><div class="k">数据来源</div><div class="v">' + Q.esc(s.sourceSummary || '—') + '</div></div>' +
      '</div>' +
      (s.dataMissing ? '<div class="warn-box">缺失项：' + Q.esc(s.dataMissing) + '</div>' : '') +
      '<div class="card-note note-top">复盘只读本机记录；修改账本前自动留回滚点。</div></section>';
    return html;
  }

  function renderNews() {
    const R = state.research;
    let html = '<section class="card"><div class="card-title-row"><div><h3 class="card-title">财经快讯</h3><span class="card-note">' + Q.esc((R.news && R.news.source) || '东方财富 / 新浪') + (R.newsAt ? ' · ' + Q.esc(R.newsAt) : '') + '</span></div>' +
      '<button class="btn btn-soft btn-sm" data-action="research-news-refresh"' + (R.newsLoading ? ' disabled' : '') + '>' + ICONS.refresh + (R.newsLoading ? '加载中' : '刷新') + '</button></div>' +
      '<div class="card-note">消息面用于大盘评分 ±15 偏置；快讯来自公开接口。</div></section>';
    if (R.newsLoading && !R.news) return html + '<section class="card"><div class="empty-state">正在获取财经快讯…</div></section>';
    if (R.newsError) html += '<div class="warn-box">' + Q.esc(R.newsError) + '</div>';
    const items = (R.news && R.news.items) || [];
    if (!items.length && !R.newsLoading) return html + '<section class="card"><div class="empty-state">暂无快讯<br><span class="faint">点击右上角刷新重试</span></div></section>';
    html += '<section class="card flush news-list">' + items.map(function (n) {
      const url = /^https?:\/\//i.test(String(n.url || '')) ? n.url : '';
      return '<button class="news-item" data-action="research-news-open" data-url="' + Q.esc(url) + '">' +
        '<div class="news-head"><span class="news-title">' + Q.esc(n.title || '') + '</span><span class="news-time">' + Q.esc(String(n.time || '').slice(5, 16)) + '</span></div>' +
        '<div class="news-summary">' + Q.esc(n.summary || '') + '</div>' +
        '<div class="news-foot"><span class="pill small neutral">' + Q.esc(n.source || '快讯') + '</span><span class="news-more">查看原文 ›</span></div></button>';
    }).join('') + '</section>';
    return html;
  }

  function fmtLocalTime(iso) {
    try { const d = new Date(iso); if (!Q.finite(d.getTime())) return ''; return Q.dateTimeStr(d); } catch (e) { return ''; }
  }
  function renderSettings() {
    const cfg = state.data.config || {};
    const theme = cfg.theme || 'system';
    const s = state.snapshot;
    const pr = state.planResult;
    const dev = state.device || {};
    const pf = state.data.portfolio || {};
    const plan = state.data.plan || {};
    const holdCount = ((cfg.holdings) || []).length;
    const cash = Q.num(plan.cash) || 0;
    const totalHold = Q.finite(Q.num(s && s.fundsTotal)) ? Q.num(s.fundsTotal) : (cfg.holdings || []).reduce(function (a, h) { return a + (Q.num(h.amount) || 0); }, 0);
    const tradeCount = flowCount(pf);
    const tsum = L.targetSum(plan.targets || []);
    const tSumOk = plan.cashMode === 'auto' ? (holdCount > 0) : (Math.abs(tsum - 100) <= 0.05 && (holdCount > 0));
    const rb = state.rollbackInfo;
    const secretRow = function (key, label) {
      const has = !!state.secrets[key];
      return '<div class="secret-row">' +
        '<div class="secret-head"><div class="secret-title">' + label + ' <span class="pill small ' + (has ? 'pass' : 'neutral') + '" id="secret-status-' + key + '">' + (has ? '已加密保存' : '未配置') + '</span></div></div>' +
        '<div class="secret-input-row"><input class="secret-input" id="secret-input-' + key + '" type="password" autocomplete="new-password" autocapitalize="off" spellcheck="false" placeholder="' + (has ? '已保存 · 输入新值可替换' : '粘贴 Key 后保存（本机 AES-GCM 加密）') + '">' +
        '<button class="btn btn-soft btn-sm" data-action="save-secret" data-key="' + key + '">保存</button>' +
        (has ? '<button class="btn btn-ghost btn-sm" data-action="clear-secret" data-key="' + key + '" aria-label="清除 ' + label + '">' + ICONS.trash + '</button>' : '') +
        '</div></div>';
    };
    const phase = s ? s.phase : '—';
    const lastTime = s ? (s.time || '—') : '—';
    const syncInfo = (state.sync && state.sync.info && !state.sync.done && state.sync.expiresAt > Date.now()) ? state.sync.info : null;
    return '<div class="stack">' +

      '<section class="card"><div class="card-title-row"><h3 class="card-title">本机账本</h3><span class="pill small ' + (tSumOk || holdCount === 0 ? 'pass' : 'warn') + '">' + holdCount + ' 只持仓 · 流水 ' + tradeCount + ' 笔</span></div>' +
        '<div class="mini-stats">' +
          '<div class="mini-stat"><div class="k"><span>持仓金额</span></div><div class="v">' + Q.fmtMoney(totalHold) + '</div><div class="s">含现金 ' + Q.fmtMoney(totalHold + cash) + '</div></div>' +
          '<div class="mini-stat"><div class="k"><span>可用现金</span></div><div class="v">' + Q.fmtMoney(cash) + '</div><div class="s">卖出回款到账后手动校准</div></div>' +
          '<div class="mini-stat"><div class="k"><span>目标权重合计</span><span class="' + (tSumOk ? 'down' : 'accent') + '">' + (holdCount ? Q.fmtFixed(tsum, 1) + '%' : '—') + '</span></div><div class="v ' + (tSumOk ? '' : 'accent') + '">' + (holdCount ? (tSumOk ? '已平衡' : '需归一') : '未设置') + '</div><div class="s">持仓后合计应为 100%</div></div>' +
          '<div class="mini-stat"><div class="k"><span>最近回滚点</span></div><div class="v sm-val">' + (rb ? Q.esc(fmtLocalTime(rb.at).slice(5, 16)) : '暂无') + '</div><div class="s">' + (rb ? Q.esc(rb.reason || '') : '修改前自动留存') + '</div></div>' +
        '</div>' +
        '<div class="setting-row note-top"><div class="setting-main"><div class="setting-title">规则、目标权重与可用现金</div><div class="setting-desc">再平衡带宽、持有期、风险预算与目标权重</div></div>' +
        '<button class="btn btn-soft btn-sm" data-action="open-plan-settings">编辑</button></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">持仓与交易流水</div><div class="setting-desc">加仓 / 卖出 / 分红 / 校准与流水</div></div>' +
        '<button class="btn btn-ghost btn-sm" data-action="go" data-tab="holdings">查看</button></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">撤销最近一次修改</div><div class="setting-desc">' + (rb ? '回滚点时间 ' + Q.esc(fmtLocalTime(rb.at)) + ' · 修改：' + Q.esc(rb.reason || '') : '还没有可撤销的修改') + '</div></div>' +
        '<button class="btn btn-ghost btn-sm" data-action="undo-last"' + (rb ? '' : ' disabled') + '>撤销</button></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">定投计划</div><div class="setting-desc">' + ((plan.dcaPlans || []).length ? (plan.dcaPlans || []).length + ' 个计划 · 独立于操作单' : '独立管理扣款日、每期金额与执行记录') + '</div></div>' +
        '<button class="btn btn-soft btn-sm" data-action="open-dca">管理</button></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">申赎状态公告</div><div class="setting-desc">' + Q.esc(state.annBusy ? (state.annMsg || '正在读取公告…') : (state.annMsg || '限购 / 暂停申赎 / 巨额赎回，来自基金公告')) + '</div></div>' +
        '<button class="btn btn-ghost btn-sm" data-action="refresh-announcements"' + (state.annBusy ? ' disabled' : '') + '>' + (state.annBusy ? '读取中' : '刷新') + '</button></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">存量基金费率补全</div><div class="setting-desc">' + (function () { const auto = (pf.funds || []).filter(function (f) { return f && f.feeAuto; }).length; const miss = (pf.funds || []).filter(function (f) { return f && !Q.feeConfigured(f); }).length; return auto ? '已按类型默认补全 ' + auto + ' 只，以基金合同为准' : (miss ? miss + ' 只未配置，按类型补全默认档位' : '费率已配置'); })() + '</div></div>' +
        '<button class="btn btn-ghost btn-sm" data-action="autofill-fees">补全</button></div>' +
      '</section>' +

      '<section class="card"><div class="card-title-row"><h3 class="card-title">交易费用估算</h3><span class="card-note">场内 ETF / 股票</span></div>' +
        '<div class="card-note">佣金 · 过户费 · 印花税；场外申赎费在操作单中提示。</div>' +
        '<div class="setting-row note-top"><div class="setting-main"><div class="setting-title">场内交易费用速算</div><div class="setting-desc">按金额、方向与证券类型估算</div></div>' +
        '<button class="btn btn-soft btn-sm" data-action="open-fee-calc">打开</button></div>' +
      '</section>' +

      '<section class="card"><div class="card-title-row"><h3 class="card-title">与桌面同步</h3><span class="pill small ' + (syncInfo ? 'pass' : 'neutral') + '">' + (syncInfo ? '等待桌面连接' : '局域网直连') + '</span></div>' +
        '<div class="card-note">同一 Wi-Fi 下与桌面端双向同步，仅局域网，不同步 API Key。</div>' +
        (syncInfo ? '<div class="note-box note-top">同步服务已开启：<b>' + Q.esc(syncInfo.url || '') + '</b> · 配对码 <b>' + Q.esc(syncInfo.code || '') + '</b> · 约 ' + Math.max(0, Math.ceil((state.sync.expiresAt - Date.now()) / 1000)) + ' 秒后自动关闭</div>' : '') +
        '<div class="setting-row note-top"><div class="setting-main"><div class="setting-title">' + (syncInfo ? '查看配对码 / 关闭同步' : '开启同步') + '</div><div class="setting-desc">显示 6 位配对码（2 分钟有效），桌面端「手机同步」输入后预览并确认</div></div>' +
        '<button class="btn ' + (syncInfo ? 'btn-soft' : 'btn-primary') + ' btn-sm" data-action="open-sync">' + (syncInfo ? '查看' : '开启') + '</button></div>' +
      '</section>' +

      '<section class="card"><div class="card-title-row"><h3 class="card-title">消息面与量能目标</h3><span class="card-note">进入大盘评分卡</span></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">消息面偏置（±15）</div><div class="setting-desc">' + (Q.num(cfg.newsBias) > 0 ? '+' : '') + Q.num(cfg.newsBias) + ' · 主观修正，0 为中性</div></div>' +
        '<select class="mini-select" id="news-bias-select" data-change-action="news-bias-change" aria-label="消息面偏置">' +
          [-15, -10, -5, 0, 5, 10, 15].map(function (v) { return '<option value="' + v + '"' + ((Q.num(cfg.newsBias) || 0) === v ? ' selected' : '') + '>' + (v > 0 ? '+' : '') + v + '</option>'; }).join('') +
        '</select></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">量能目标（万亿）</div><div class="setting-desc">当前 ' + (Q.num(cfg.targetAmount) / 1e12).toFixed(2) + ' 万亿</div></div>' +
        '<div class="inline-save"><input class="mini-input" id="target-amount-input" type="number" inputmode="decimal" step="0.05" min="0.1" max="100" value="' + (Q.num(cfg.targetAmount) / 1e12).toFixed(2) + '" aria-label="量能目标（万亿）"><button class="btn btn-soft btn-sm" data-action="save-target-amount">保存</button></div></div>' +
        '<div class="card-note note-top">趋势 / 量能 / 宽度 / 情绪 / 均线五项 + 消息面偏置。</div>' +
      '</section>' +

      '<section class="card"><div class="card-title-row"><h3 class="card-title">外观</h3><span class="card-note">当前：' + (state.themeResolved === 'dark' ? '深色' : '浅色') + '</span></div>' +
        '<div class="segmented" role="group" aria-label="主题模式">' +
          [['system', '跟随系统'], ['light', '浅色'], ['dark', '深色']].map(function (t) {
            return '<button class="' + (theme === t[0] ? 'active' : '') + '" data-action="set-theme" data-theme="' + t[0] + '" aria-pressed="' + (theme === t[0]) + '">' + t[1] + '</button>';
          }).join('') +
        '</div>' +
        '<div class="card-note note-top">A股红涨绿跌，带 +/- 号。</div>' +
      '</section>' +

      '<section class="card"><div class="card-title-row"><h3 class="card-title">行情与数据源</h3><span class="pill small ' + (state.refreshing ? 'warn' : 'pass') + '">' + (state.refreshing ? '刷新中' : '可刷新') + '</span></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">行情快照</div><div class="setting-desc">' + Q.esc(phase) + ' · 更新 ' + Q.esc(lastTime) + (state.fromCache ? ' · 缓存' : '') + '</div></div>' +
        '<button class="btn btn-soft btn-sm" data-action="refresh">' + ICONS.refresh + '刷新</button></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">自动刷新间隔</div><div class="setting-desc">仅前台可见时自动刷新</div></div>' +
        '<select class="mini-select" id="refresh-sec-select" data-change-action="refresh-sec-change" aria-label="自动刷新间隔">' +
          [30, 60, 120, 300].map(function (v) { return '<option value="' + v + '"' + ((Q.num(cfg.refreshSec) || 60) === v ? ' selected' : '') + '>' + (v < 60 ? v + ' 秒' : (v / 60) + ' 分钟') + '</option>'; }).join('') +
        '</select></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">数据完整度</div><div class="setting-desc">' + (s ? Q.fmtInt(s.dataComplete) + '/5' + (s.dataMissing ? ' · 缺 ' + Q.esc(s.dataMissing) : ' · 五项齐全') : '尚未获取') + '</div></div>' +
        (pr ? '<span class="pill small ' + dataCls(pr.dataStatus) + '">' + pr.dataStatus + '</span>' : '') + '</div>' +
        (s && s.warnings ? '<div class="warn-box">' + Q.esc(s.warnings) + '</div>' : '') +
        '<div class="source-list">' +
          '<div class="source-item"><span class="source-badge">东方财富</span><span>指数 / 板块 / 日K线 / 涨跌停池（主源）</span></div>' +
          '<div class="source-item"><span class="source-badge">腾讯</span><span>ETF / 代理K线 / 搜索 / 美股指数 / 基金净值</span></div>' +
          '<div class="source-item"><span class="source-badge">新浪</span><span>纳指100 / 行业概念 / 指数兜底</span></div>' +
        '</div>' +
        '<div class="card-note note-top">失败自动降级；代理K线不足 60 根仅限制该基金买入。</div>' +
      '</section>' +

      '<section class="card"><div class="card-title-row"><h3 class="card-title">备份与恢复</h3><span class="card-note">JSON · 仅本机 / 换机迁移</span></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">导出本机备份</div><div class="setting-desc">账本、流水、目标、规则、自选与外观；不含 API Key</div></div>' +
        '<button class="btn btn-soft btn-sm" data-action="export-backup">' + ICONS.download + '导出</button></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">导入备份</div><div class="setting-desc">读取 JSON；导入前自动留回滚点，导入后重算</div></div>' +
        '<button class="btn btn-ghost btn-sm" data-action="import-backup">' + ICONS.upload + '导入</button></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">清空账本重新开始</div><div class="setting-desc">清空持仓、流水、目标、自选与现金，可撤销</div></div>' +
        '<button class="btn btn-danger btn-sm" data-action="ask-clear">清空</button></div>' +
        '<div class="card-note note-top">数据自动保存在本机；备份仅用于换机迁移或留存。</div>' +
      '</section>' +

      '<section class="card"><div class="card-title-row"><h3 class="card-title">高级数据源 Key</h3><span class="card-note">Keystore 加密</span></div>' +
        '<div class="card-note">可选数据源，Keystore 加密存本机；不进备份、不同步、不上传。</div>' +
        '<div class="secret-list">' + secretRow('ths', '同花顺金融数据 Key') + secretRow('tushare', 'Tushare Token') + '</div>' +
      '</section>' +

      '<section class="card"><div class="about-head"><img class="about-logo" src="logo.png" alt="QuantPivot"><div><div class="about-title">枢机 QuantPivot</div><div class="about-sub">Android 独立版 v' + APP_VERSION + ' · 构建 ' + Q.esc(String(dev.versionCode || '1')) + '</div></div></div>' +
        '<div class="about-desc">本机离线运行，账本、规则（v4.0 现金独立仓位）与桌面端 v4.3.0 交易内核同口径复算。</div>' +
        '<div class="rules-list note-top">' +
          '<div class="rule-row"><div class="rule-k">设备</div><div class="rule-v">' + Q.esc([dev.manufacturer, dev.model].filter(Boolean).join(' ') || 'Android') + ' · Android ' + Q.esc(dev.android || '—') + '</div></div>' +
          '<div class="rule-row"><div class="rule-k">版本</div><div class="rule-v">v' + Q.esc(dev.versionName || APP_VERSION) + '（versionCode ' + Q.esc(String(dev.versionCode || '1')) + '）</div></div>' +
          '<div class="rule-row"><div class="rule-k">桌面仓库</div><div class="rule-v">github.com/XMLRXXX/quant-pivot</div></div>' +
          '<div class="rule-row"><div class="rule-k">数据与隐私</div><div class="rule-v">数据仅存本机，无账号、无云上传</div></div>' +
        '</div>' +
        '<div class="fineprint">仅用于个人研究，不构成投资建议；交易以销售平台确认结果为准。</div>' +
      '</section>' +
      '</div>';
  }

  // ---------------- sheets ----------------
  function closeSheet() {
    state.sheet = null;
    renderSheet();
    if (state.pendingRender) renderAll(false);
  }
  function openQuoteSheet(item) {
    state.sheet = { type: 'quote', item: item, loading: true, detail: null, error: '' };
    state.sheetSeq++;
    const token = state.sheetSeq;
    renderSheet();
    (async function () {
      let detail = null, error = '';
      try {
        detail = await Q.fetchQuoteDetail(item);
        if (!detail || !detail.ok) error = (detail && (detail.error || '未获取到行情')) || '未获取到行情';
      } catch (e) { error = '网络错误：' + (e && e.message ? e.message : String(e)); }
      if (token !== state.sheetSeq || !state.sheet || state.sheet.type !== 'quote') return;
      state.sheet.loading = false;
      state.sheet.detail = detail && detail.ok ? detail : null;
      state.sheet.error = error;
      renderSheet();
    })();
  }
  function openFundSheet(code) {
    state.sheetSeq++;
    state.sheet = { type: 'fund', code: code };
    renderSheet();
    loadFundTop10(code);
  }
  async function loadFundTop10(code) {
    const cur = state.fundTop10[code];
    if (cur && (cur.loading || cur.ok)) return;
    state.fundTop10[code] = { loading: true, ok: false, items: [], cutoff: '', error: '' };
    // 场外联接/指数基金若映射了对应 ETF，直接看 ETF 前十大；否则看本基金季报前十大
    const sf = ((state.snapshot && state.snapshot.funds) || []).filter(function (x) { return x.code === code; })[0];
    const ch = ((state.data.config || {}).holdings || []).filter(function (x) { return x.code === code; })[0] || {};
    let etf = String((sf && sf.etfCode) || ch.etfCode || '').trim();
    if (!/^\d{6}$/.test(etf) || etf === code) etf = '';
    let res;
    try {
      if (!window.QPResearch) throw new Error('研究模块未加载');
      res = await window.QPResearch.fetchFundTop10(etf || code);
    } catch (e) { res = { ok: false, items: [], cutoff: '', error: String((e && e.message) || e) }; }
    res.loading = false; res.proxyEtf = etf;
    state.fundTop10[code] = res;
    if (state.sheet && state.sheet.type === 'fund' && state.sheet.code === code) renderSheet();
  }
  function openKlineSheet(opts) {
    const market = String(opts.market || '').toLowerCase();
    const code = String(opts.code || '');
    let secid = '', sina = '', sym = '', title = opts.name || code, sub = code;
    if (market === 'sh' || market === 'sz') {
      const pre = market === 'sh' ? 'sh' : 'sz';
      secid = (pre === 'sh' ? '1.' : '0.') + code; sina = pre + code; sym = pre + code;
      sub = code + ' · 日K线 · ' + pre.toUpperCase();
    } else if (market === 'jj') {
      const cfg = state.data.config || {};
      const ch = (cfg.holdings || []).filter(function (x) { return x.code === code; })[0] || {};
      const px = Q.resolveProxy(Object.assign({ code: code }, ch, opts));
      if (!px) { toast('该基金未配置对应 ETF / 指数代理，无法绘制 K 线'); return; }
      secid = px.secid; sina = px.sina; sym = px.sym;
      title = (ch.name || opts.name || code) + ' · 代理K线';
      sub = px.label || px.code;
    } else {
      toast(market === 'us' ? '美股个股 K 线暂未接入手机端，可查看实时报价' : '该市场暂不支持 K 线');
      return;
    }
    state.sheetSeq++;
    state.kline = { target: { market: market, code: code, secid: secid, sina: sina, sym: sym }, title: title, sub: sub, loading: true, error: '', bars: [], source: '', idx: 0 };
    state.sheet = { type: 'kline' };
    renderSheet();
    loadKlineSheet(state.sheetSeq);
  }
  async function loadKlineSheet(token) {
    const K = state.kline;
    if (!K) return;
    try {
      const kl = await Q.fetchKline(K.target.secid, K.target.sina, K.target.sym, 120);
      if (token !== state.sheetSeq || !state.kline) return;
      if (!kl || !kl.bars || !kl.bars.length) throw new Error((kl && kl.error) || 'K线为空');
      K.bars = kl.bars; K.source = kl.source || ''; K.idx = kl.bars.length - 1; K.loading = false; K.error = '';
    } catch (e) {
      if (token !== state.sheetSeq || !state.kline) return;
      K.loading = false; K.error = String((e && e.message) || e);
    }
    if (state.sheet && state.sheet.type === 'kline') renderSheet();
  }
  function klineSvg(K) {
    const bars = K.bars || []; if (!bars.length) return '';
    const view = bars.slice(-60);
    const start = bars.length - view.length;
    const sel = Math.max(start, Math.min(bars.length - 1, K.idx));
    const closes = bars.map(function (b) { return b.close; });
    const ma5 = Q.smaSeries(closes, 5), ma20 = Q.smaSeries(closes, 20);
    const W = 320, H = 200, padL = 8, padR = 46, padT = 10, padB = 24;
    let lo = Infinity, hi = -Infinity;
    view.forEach(function (b) { if (b.low < lo) lo = b.low; if (b.high > hi) hi = b.high; });
    for (let i = start; i < bars.length; i++) {
      if (Q.finite(ma20[i])) { if (ma20[i] < lo) lo = ma20[i]; if (ma20[i] > hi) hi = ma20[i]; }
    }
    if (!Q.finite(lo) || !Q.finite(hi) || hi <= lo) return '';
    const plotW = W - padL - padR, plotH = H - padT - padB;
    const step = plotW / view.length, cw = Math.max(2.2, Math.min(7, step * 0.62));
    const X = function (j) { return padL + step * (j + 0.5); };
    const Y = function (v) { return padT + plotH * (1 - (v - lo) / (hi - lo)); };
    let svg = '<svg class="kline-svg" viewBox="0 0 ' + W + ' ' + H + '" role="img" aria-label="交互日K线">';
    for (let g = 0; g <= 3; g++) {
      const v = lo + (hi - lo) * g / 3, yy = Y(v).toFixed(1);
      svg += '<line x1="' + padL + '" y1="' + yy + '" x2="' + (W - padR) + '" y2="' + yy + '" stroke="var(--line)" stroke-width="1"/>' +
        '<text x="' + (W - padR + 4) + '" y="' + (Number(yy) + 3) + '" font-size="8" fill="var(--text-3)">' + v.toFixed(2) + '</text>';
    }
    view.forEach(function (b, j) {
      const x = X(j), up = b.close >= b.open;
      const col = up ? 'var(--up)' : 'var(--down)';
      const yH = Y(b.high), yL = Y(b.low), yO = Y(b.open), yC = Y(b.close);
      const top = Math.min(yO, yC), bh = Math.max(1, Math.abs(yO - yC));
      svg += '<line x1="' + x.toFixed(1) + '" y1="' + yH.toFixed(1) + '" x2="' + x.toFixed(1) + '" y2="' + yL.toFixed(1) + '" stroke="' + col + '" stroke-width="1"/>' +
        '<rect x="' + (x - cw / 2).toFixed(1) + '" y="' + top.toFixed(1) + '" width="' + cw.toFixed(1) + '" height="' + bh.toFixed(1) + '" rx="0.6" fill="' + col + '"/>';
    });
    function maLine(arr) {
      let d = '';
      for (let i = start; i < bars.length; i++) if (Q.finite(arr[i])) d += (d ? 'L' : 'M') + X(i - start).toFixed(1) + ' ' + Y(arr[i]).toFixed(1) + ' ';
      return d;
    }
    const d5 = maLine(ma5), d20 = maLine(ma20);
    if (d5) svg += '<path d="' + d5 + '" fill="none" stroke="var(--accent)" stroke-width="1.2" opacity="0.9"/>';
    if (d20) svg += '<path d="' + d20 + '" fill="none" stroke="var(--info)" stroke-width="1.2" opacity="0.9"/>';
    const sx = X(sel - start).toFixed(1);
    svg += '<line x1="' + sx + '" y1="' + padT + '" x2="' + sx + '" y2="' + (H - padB) + '" stroke="var(--text-3)" stroke-width="1" stroke-dasharray="2 2"/>';
    svg += '<circle cx="' + sx + '" cy="' + Y(bars[sel].close).toFixed(1) + '" r="3" fill="var(--accent)" stroke="var(--card)" stroke-width="1.2"/>';
    const d0 = String(view[0].date || '').slice(5), d1 = String(view[view.length - 1].date || '').slice(5);
    svg += '<text x="' + padL + '" y="' + (H - 6) + '" font-size="8" fill="var(--text-3)">' + Q.esc(d0) + '</text>' +
      '<text x="' + (W - padR) + '" y="' + (H - 6) + '" font-size="8" text-anchor="end" fill="var(--text-3)">' + Q.esc(d1) + '</text>';
    view.forEach(function (_, j) {
      svg += '<rect x="' + (padL + step * j).toFixed(1) + '" y="' + padT + '" width="' + step.toFixed(1) + '" height="' + plotH + '" fill="transparent" data-action="kline-bar" data-idx="' + (start + j) + '" aria-label="选择 ' + Q.esc(String(view[j].date || '')) + '"/>';
    });
    svg += '</svg>';
    return svg;
  }
  function renderKlineSheet(sh) {
    const K = state.kline;
    if (!K) return { title: '日K线', sub: '', html: '<div class="empty-state">未选择标的</div>' };
    if (K.loading) return { title: K.title, sub: K.sub, html: '<div class="empty-state"><div class="empty-icon">' + ICONS.research + '</div>正在获取日K线…</div>' };
    if (K.error || !K.bars.length) return { title: K.title, sub: K.sub, html: '<div class="card"><div class="empty-state"><div class="empty-icon">' + ICONS.alert + '</div>' + Q.esc(K.error || 'K线为空') + '<div class="sheet-actions"><button class="btn btn-primary" data-action="kline-retry">' + ICONS.refresh + '重试</button></div></div></div>' };
    const bars = K.bars;
    const start = Math.max(0, bars.length - 60);
    const idx = Math.max(start, Math.min(bars.length - 1, K.idx));
    K.idx = idx;
    const b = bars[idx], prev = idx > 0 ? bars[idx - 1] : null;
    const pct = prev && prev.close > 0 ? (b.close / prev.close - 1) * 100 : NaN;
    let tech = null;
    try { tech = Q.analyzeBars(bars.slice(0, idx + 1)); } catch (e) { tech = null; }
    const techOk = tech && tech.ok;
    const act = techOk && window.QPResearch ? window.QPResearch.signalAction(tech) : '—';
    const html = '<section class="card tight"><div class="kline-readout">' +
        '<div class="kline-date">' + Q.esc(String(b.date || '')) + ' · 第 ' + (idx + 1) + ' / ' + bars.length + ' 根</div>' +
        '<div class="kline-ohlc"><span>开 <b>' + Q.fmtPrice(b.open, 2) + '</b></span><span>高 <b>' + Q.fmtPrice(b.high, 2) + '</b></span><span>低 <b>' + Q.fmtPrice(b.low, 2) + '</b></span><span>收 <b class="' + Q.clsOf(pct) + '">' + Q.fmtPrice(b.close, 2) + '</b></span><span class="' + Q.clsOf(pct) + '">' + Q.fmtPct(pct) + '</span></div>' +
      '</div>' +
      '<div class="kline-chart-wrap">' + klineSvg(K) + '</div>' +
      '<div class="bt-legend"><span><i class="lg-dot accent"></i>MA5</span><span><i class="lg-dot info"></i>MA20</span><span><i class="lg-dot muted"></i>选中日</span></div>' +
      '<div class="kline-controls"><button class="btn btn-ghost btn-sm" data-action="kline-step" data-delta="-1" aria-label="前一根">‹ 前一根</button>' +
        '<button class="btn btn-soft btn-sm" data-action="kline-step" data-delta="1" aria-label="后一根">后一根 ›</button>' +
        '<button class="btn btn-ghost btn-sm" data-action="kline-latest">最新</button></div>' +
      '<div class="card-note note-top">最近 60 根前复权日K · 来源 ' + Q.esc(K.source || '—') + '</div></section>' +
      '<section class="card tight note-top"><div class="card-title-row"><h3 class="card-title">截至选中日的技术面</h3>' + (techOk ? '<span class="pill small ' + actionCls(act) + '">' + Q.esc(act) + '</span>' : '') + '</div>' +
      (techOk ?
        '<div class="quote-grid">' +
          '<div class="quote-cell"><div class="k">技术评分 / 评级</div><div class="v">' + Math.round(tech.score) + ' · ' + Q.esc(tech.score >= 70 ? '偏多' : (tech.score <= 40 ? '偏空' : '中性')) + '</div></div>' +
          '<div class="quote-cell"><div class="k">MA20 / MA60</div><div class="v">' + Q.fmtPrice(tech.ma20, 2) + ' / ' + Q.fmtPrice(tech.ma60, 2) + '</div></div>' +
          '<div class="quote-cell"><div class="k">RSI14 / ATR%</div><div class="v">' + (Q.finite(tech.rsi14) ? tech.rsi14.toFixed(1) : '—') + ' / ' + (Q.finite(tech.atrPct) ? tech.atrPct.toFixed(2) + '%' : '—') + '</div></div>' +
          '<div class="quote-cell"><div class="k">MACD 柱</div><div class="v">' + (Q.finite(tech.macdHist) ? tech.macdHist.toFixed(3) : '—') + '</div></div>' +
        '</div>' : '<div class="card-note">选中日之前有效 K 线不足 20 根，无法计算技术指标。</div>') +
      '</section>';
    return { title: K.title + ' · 日K线', sub: K.sub, html: html };
  }
  function openConfirmSheet(kind, id) {
    state.sheetSeq++;
    state.sheet = { type: 'confirm-reset', kind: kind || 'clear', id: id || '' };
    renderSheet();
  }
  function isWatched(item) {
    const list = state.data.watchlist || [];
    return list.some(function (x) { return x.market === item.market && String(x.code).toUpperCase() === String(item.code).toUpperCase(); });
  }
  function renderSheet() {
    const root = $('sheet-root');
    if (!state.sheet) { root.innerHTML = ''; root.removeAttribute('data-sheet-key'); return; }
    const sh = state.sheet;
    const sheetKey = [sh.type, sh.mode || '', sh.code || '', sh.id || ''].join('|');
    const oldSheet = root.querySelector('.sheet');
    const sameSheet = root.getAttribute('data-sheet-key') === sheetKey;
    const keepScroll = sameSheet && oldSheet ? oldSheet.scrollTop : 0;
    let body = '';
    if (sh.type === 'quote') body = renderQuoteSheet(sh);
    else if (sh.type === 'fund') body = renderFundSheet(sh);
    else if (sh.type === 'kline') body = renderKlineSheet(sh);
    else if (sh.type === 'confirm-reset') body = renderConfirmSheet(sh);
    else if (typeof renderExtraSheet === 'function') body = renderExtraSheet(sh);
    if (!body) body = { title: '提示', sub: '', html: '<div class="empty-state">未知面板</div>' };
    root.innerHTML = '<div class="sheet-backdrop" data-action="backdrop-close"><div class="sheet" role="dialog" aria-modal="true">' +
      '<div class="sheet-handle"></div>' +
      '<div class="sheet-head"><div><div class="sheet-title">' + body.title + '</div><div class="sheet-sub">' + body.sub + '</div></div>' +
      (sh.noClose ? '' : '<button class="sheet-close" data-action="close-sheet" aria-label="关闭">' + ICONS.close + '</button>') + '</div>' +
      '<div class="sheet-body">' + body.html + '</div></div></div>';
    root.setAttribute('data-sheet-key', sheetKey);
    if (sameSheet) {
      const nextSheet = root.querySelector('.sheet');
      if (nextSheet) nextSheet.scrollTop = keepScroll;
    }
  }
  function renderQuoteSheet(sh) {
    const item = sh.item;
    const label = item.label || kindLabel(item.market, item.kind);
    const title = Q.esc(item.name);
    const sub = Q.esc(item.code) + ' · ' + Q.esc(label) + ' · ' + Q.esc(String(item.market).toUpperCase());
    if (sh.loading) {
      return { title: title, sub: sub, html: '<div class="empty-state"><div class="empty-icon">' + ICONS.market + '</div>正在获取行情…</div>' };
    }
    if (sh.error || !sh.detail) {
      return { title: title, sub: sub, html: '<div class="card"><div class="empty-state"><div class="empty-icon">' + ICONS.alert + '</div>' + Q.esc(sh.error || '未获取到行情') + '<br><span class="faint">请检查网络后重试</span></div>' +
        '<div class="sheet-actions"><button class="btn btn-primary" data-action="retry-quote">' + ICONS.refresh + '重试</button></div></div>' };
    }
    const q = sh.detail;
    const pct = Q.finite(Q.num(q.pct)) ? Q.num(q.pct) : NaN;
    const change = Q.finite(Q.num(q.change)) ? Q.num(q.change) : NaN;
    const watched = isWatched(item);
    const isFund = !!q.isFund;
    const digits = isFund ? 4 : 2;
    const dateLine = isFund
      ? '<div class="quote-cell"><div class="k">净值日期</div><div class="v">' + Q.esc(q.navDate || q.dateText || '—') + '</div></div>'
      : '<div class="quote-cell"><div class="k">最高 / 最低</div><div class="v">' + Q.fmtPrice(q.high, 2) + ' / ' + Q.fmtPrice(q.low, 2) + '</div></div>';
    const grid = isFund
      ? '<div class="quote-grid">' +
          '<div class="quote-cell"><div class="k">最新净值</div><div class="v">' + Q.fmtPrice(q.price, 4) + '</div></div>' +
          '<div class="quote-cell"><div class="k">日涨跌幅</div><div class="v ' + Q.clsOf(pct) + '">' + Q.fmtPct(pct) + '</div></div>' +
          dateLine +
          '<div class="quote-cell"><div class="k">数据来源</div><div class="v">' + Q.esc(q.source || '腾讯基金') + '</div></div>' +
        '</div>'
      : '<div class="quote-grid">' +
          '<div class="quote-cell"><div class="k">今开</div><div class="v">' + Q.fmtPrice(q.open, 2) + '</div></div>' +
          '<div class="quote-cell"><div class="k">昨收</div><div class="v">' + Q.fmtPrice(q.prevClose, 2) + '</div></div>' +
          dateLine +
          '<div class="quote-cell"><div class="k">成交额</div><div class="v">' + (Q.finite(Q.num(q.amount)) ? Q.fmtAmountYi(Q.num(q.amount) / 1e8) : '—') + '</div></div>' +
          '<div class="quote-cell"><div class="k">行情时间</div><div class="v">' + Q.esc(q.timeText || '—') + '</div></div>' +
          '<div class="quote-cell"><div class="k">数据来源</div><div class="v">' + Q.esc(q.source || '—') + ' · ' + Q.esc(q.statusText || '') + '</div></div>' +
        '</div>';
    const html = '<div class="quote-hero">' +
        '<div class="quote-name-line"><span class="quote-name">' + Q.esc(q.name || item.name) + '</span><span class="tag ' + (item.market === 'us' ? 'info' : '') + '">' + Q.esc(label) + '</span></div>' +
        '<div class="quote-code">' + Q.esc(item.code) + '</div>' +
        '<div class="quote-price-line"><span class="quote-price ' + Q.clsOf(pct) + '">' + Q.fmtPrice(q.price, digits) + '</span>' +
          '<span class="quote-change ' + Q.clsOf(pct) + '">' + (Q.finite(change) ? (change > 0 ? '+' : '') + Q.fmtFixed(change, digits) + ' ' : '') + Q.fmtPct(pct) + '</span></div>' +
        '<div class="quote-meta">' + pill(q.source || '行情', 'neutral') + ' ' + pill(q.statusText || '—', 'neutral') + ' ' + pill(isFund ? '场外基金' : '公开行情', 'info') + '</div>' +
      '</div>' + grid +
      '<section class="card tight note-top"><div class="note-box">' + (isFund ? '最新已披露净值，非实时估值；15:00 前提交按当日净值。' : '公开行情可能有延迟，仅供研究。') + '</div></section>' +
      ((item.market === 'jj' || isFund) ? '<div class="sheet-actions">' + ((state.data.config.holdings || []).some(function (x) { return x.code === item.code; }) ?
          '<button class="btn btn-soft" data-action="open-fund" data-code="' + Q.esc(item.code) + '">查看持仓</button><button class="btn btn-ghost" data-action="open-trade-form" data-mode="buy" data-code="' + Q.esc(item.code) + '">记加仓</button>' :
          '<button class="btn btn-soft" data-action="quote-to-holding">加入持仓（建仓）</button>') + '</div>' : '') +
      '<div class="sheet-actions">' +
        ((item.market === 'sh' || item.market === 'sz' || item.market === 'jj') ? '<button class="btn btn-soft" data-action="open-kline" data-market="' + Q.esc(item.market) + '" data-code="' + Q.esc(item.code) + '" data-name="' + Q.esc(item.name || '') + '">查看日K线</button>' : '') +
        '<button class="btn ' + (watched ? 'btn-ghost' : 'btn-primary') + '" data-action="toggle-watch">' + (watched ? '移出自选' : '加入自选') + '</button></div>';
    return { title: title, sub: sub, html: html };
  }
  function renderFundSheet(sh) {
    const code = sh.code;
    const cfg = state.data.config || {};
    const snap = state.snapshot || {};
    let f = (snap.funds || []).filter(function (x) { return x.code === code; })[0];
    const ch = (cfg.holdings || []).filter(function (x) { return x.code === code; })[0];
    if (!f && ch) {
      f = { code: ch.code, name: ch.name, group: ch.group, amount: Q.num(ch.amount), holdingProfit: Q.num(ch.holdingProfit), yesterdayPnl: Q.num(ch.yesterdayPnl), etfCode: ch.etfCode, etfName: ch.etfName, indexName: ch.indexName, pct: NaN, todayPnl: NaN, basis: Q.valuationLabelOf(ch), quoteKind: Q.valuationTypeOf(ch) === 'etf' ? '场内ETF' : (Q.valuationTypeOf(ch) === 'ndx' ? '指数' : (Q.valuationTypeOf(ch) === 'board' ? '板块估算' : '不估值')) };
    }
    if (!f) return { title: '持仓详情', sub: code, html: '<div class="empty-state">未找到该持仓</div>' };
    const pr = state.planResult;
    const tr = pr && pr.targetRows ? pr.targetRows.filter(function (r) { return r.code === code; })[0] : null;
    const pct = Q.num(f.pct);
    const tPnl = Q.finite(Q.num(f.todayPnl)) ? Q.num(f.todayPnl) : (Q.finite(pct) ? f.amount * pct / 100 : NaN);
    const profit = Q.num(f.holdingProfit) || 0;
    const cost = f.amount - profit;
    const profitPct = cost > 0 ? profit / cost * 100 : NaN;
    const item = { market: 'jj', code: f.code, name: f.name, kind: 'fund', typeLabel: '场外基金' };
    const watched = isWatched(item);
    const diff = tr ? tr.diff : NaN;
    const kn = (snap.klines || {})[code];
    const klineText = kn ? (kn.ok ? ((kn.proxyLabel || kn.proxyCode || '') + ' · ' + kn.bars + ' 根 · 已覆盖') : ((kn.proxyLabel || kn.proxyCode || '未配置代理') + ' · ' + (kn.bars || 0) + ' 根 · ' + (kn.error || '不足60根'))) : '刷新行情后计算';
    const pf = state.data.portfolio || {};
    const trades = (pf.trades || []).filter(function (t) { return t.code === code; });
    const targetWeight = tr ? tr.targetWeight : ((cfg && (state.data.plan.targets || []).filter(function (t) { return t.code === code; })[0]) ? Q.num((state.data.plan.targets || []).filter(function (t) { return t.code === code; })[0].weight) : NaN);
    const top = state.fundTop10[code];
    let top10Html = '';
    if (!top || top.loading) top10Html = '<section class="card tight note-top"><div class="card-title-row"><h3 class="card-title">前十大股票穿透</h3><span class="pill small neutral">加载中</span></div><div class="card-note">正在获取基金季报披露的前十大持仓…</div></section>';
    else if (top.ok && top.items.length) {
      const sumW = Q.finite(top.sumWeight) ? top.sumWeight : top.items.reduce(function (a, x) { return a + x.weight; }, 0);
      const maxW = Q.finite(top.maxWeight) ? top.maxWeight : Math.max.apply(null, top.items.map(function (x) { return x.weight; }));
      const feeder = !top.proxyEtf && sumW < 5;
      const risk = feeder ? '直接股票仓位很低（可能为 ETF 联接）' : (sumW >= 50 ? '前十大集中度偏高' : (maxW >= 8 ? '单票集中度偏高' : '分散度尚可'));
      top10Html = '<section class="card tight note-top"><div class="card-title-row"><h3 class="card-title">' + (top.proxyEtf ? '对应 ETF ' + Q.esc(top.proxyEtf) + ' 前十大' : '前十大股票穿透') + '</h3><span class="pill small ' + (feeder || sumW >= 50 || maxW >= 8 ? 'warn' : 'pass') + '">' + Q.esc(risk) + '</span></div>' +
        '<div class="mini-stats">' +
          '<div class="mini-stat"><div class="k"><span>前十大合计</span></div><div class="v">' + sumW.toFixed(1) + '%</div><div class="s">' + (top.proxyEtf ? '占对应 ETF 净值' : '占基金净值') + '</div></div>' +
          '<div class="mini-stat"><div class="k"><span>第一大重仓</span></div><div class="v">' + maxW.toFixed(1) + '%</div><div class="s">' + Q.esc(top.items[0].name) + '</div></div>' +
        '</div>' +
        '<div class="top10-list">' + top.items.map(function (x, i) {
          const w = Math.min(100, x.weight / Math.max(1, maxW) * 100);
          return '<div class="top10-row"><span class="top10-rank">' + (i + 1) + '</span><div class="top10-main"><div class="top10-name">' + Q.esc(x.name) + ' <span class="row-code">' + Q.esc(x.code) + '</span></div><div class="top10-bar"><i style="width:' + w.toFixed(1) + '%"></i></div></div><span class="top10-w">' + x.weight.toFixed(2) + '%</span></div>';
        }).join('') + '</div>' +
        '<div class="card-note note-top">来源：天天基金季报 · 截止 ' + Q.esc(top.cutoff || '最新披露') + (top.proxyEtf ? ' · 展示对应 ETF 前十大' : '') + (feeder ? ' · 直接持股过低，以 ETF 披露为准' : '') + ' · 季报有滞后</div></section>';
    } else top10Html = '<section class="card tight note-top"><div class="card-title-row"><h3 class="card-title">前十大股票穿透</h3><span class="pill small neutral">暂无</span></div><div class="card-note">' + Q.esc(top ? (top.error || '基金季报尚未披露前十大持仓') : '打开持仓后自动获取') + '</div></section>';
    const html = '<div class="quote-hero"><div class="quote-name-line"><span class="quote-name">' + Q.esc(f.name) + '</span><span class="tag ' + (f.quoteKind === '场内ETF' ? 'info' : (f.quoteKind === '不估值' ? '' : 'accent')) + '">' + Q.esc(f.basis || f.quoteKind || '估算') + '</span></div>' +
        '<div class="quote-code">' + Q.esc(f.code) + ' · ' + Q.esc(f.group || '未分组') + ' · 流水 ' + flowCountFor(pf, code) + ' 条</div>' +
        '<div class="hold-total-label note-top">当前持仓金额</div><div class="hold-total numeric">' + Q.fmtMoney(f.amount) + '</div>' +
        '<div class="mini-stats">' +
          '<div class="mini-stat"><div class="k"><span>今日估算</span><span class="' + Q.clsOf(pct) + '">' + Q.fmtPct(pct) + '</span></div><div class="v ' + Q.clsOf(pct) + '">' + Q.fmtSignedMoney(tPnl) + '</div></div>' +
          '<div class="mini-stat"><div class="k"><span>持有收益</span><span class="' + Q.clsOf(profitPct) + '">' + Q.fmtPct(profitPct) + '</span></div><div class="v ' + Q.clsOf(profit) + '">' + Q.fmtSignedMoney(profit) + '</div></div>' +
          '<div class="mini-stat"><div class="k"><span>昨日收益</span></div><div class="v ' + Q.clsOf(f.yesterdayPnl) + '">' + Q.fmtSignedMoney(f.yesterdayPnl) + '</div></div>' +
          '<div class="mini-stat"><div class="k"><span>仓位 / 目标</span></div><div class="v">' + (Q.finite(targetWeight) ? Q.fmtFixed(targetWeight, 1) + '%' : '—') + '</div><div class="s">' + (tr ? '当前 ' + Q.fmtFixed(tr.currentWeight, 1) + '%' : '') + '</div></div>' +
        '</div></div>' +
      '<div class="quote-grid">' +
        '<div class="quote-cell"><div class="k">估值方式</div><div class="v">' + Q.esc(f.quoteKind === '指数' ? '纳指100指数映射' : (f.quoteKind === '场内ETF' ? '对应场内 ETF 实时涨跌' : (f.quoteKind === '不估值' ? '不估值（仅显示金额）' : '板块均值近似'))) + '</div></div>' +
        '<div class="quote-cell"><div class="k">对应 ETF</div><div class="v">' + (f.etfCode ? Q.esc((f.etfName || '') + ' ' + f.etfCode) : '无') + '</div></div>' +
        '<div class="quote-cell"><div class="k">跟踪指数</div><div class="v">' + Q.esc(f.indexName || '—') + '</div></div>' +
        '<div class="quote-cell"><div class="k">目标配置 / 差额</div><div class="v">' + (tr ? Q.fmtMoney(tr.targetAmount) + '<br><span>差额 ' + Q.fmtSignedMoney(diff) + '</span>' : '未配置') + '</div></div>' +
        '<div class="quote-cell"><div class="k">代理K线（≥60根）</div><div class="v">' + Q.esc(klineText) + '</div></div>' +
        '<div class="quote-cell"><div class="k">持有成本估算</div><div class="v">' + Q.fmtMoney(cost > 0 ? cost : 0) + '</div></div>' +
      '</div>' +
      top10Html +
      '<div class="fund-actions">' +
        '<button class="btn btn-soft btn-sm" data-action="open-kline" data-market="jj" data-code="' + Q.esc(f.code) + '" data-name="' + Q.esc(f.name || '') + '">查看代理K线</button>' +
        '<button class="btn btn-soft btn-sm" data-action="open-trade-form" data-mode="buy" data-code="' + Q.esc(f.code) + '">＋ 加仓</button>' +
        '<button class="btn btn-ghost btn-sm" data-action="open-trade-form" data-mode="sell" data-code="' + Q.esc(f.code) + '">卖出 / 减仓</button>' +
        '<button class="btn btn-ghost btn-sm" data-action="open-trade-form" data-mode="convert" data-code="' + Q.esc(f.code) + '">基金转换</button>' +
        '<button class="btn btn-ghost btn-sm" data-action="open-trade-form" data-mode="dividend" data-code="' + Q.esc(f.code) + '">红利再投</button>' +
        '<button class="btn btn-ghost btn-sm" data-action="open-trade-form" data-mode="cashDividend" data-code="' + Q.esc(f.code) + '">现金分红</button>' +
        '<button class="btn btn-ghost btn-sm" data-action="open-trade-form" data-mode="calibrate" data-code="' + Q.esc(f.code) + '">校准持仓</button>' +
        '<button class="btn btn-ghost btn-sm" data-action="open-holding-edit" data-mode="edit" data-code="' + Q.esc(f.code) + '">' + ICONS.settings + '编辑资料 / 估值映射</button>' +
        '<button class="btn btn-ghost btn-sm" data-action="toggle-watch-fund" data-code="' + Q.esc(f.code) + '">' + (watched ? '移出自选' : '加入自选') + '</button>' +
      '</div>' +
      '<section class="card tight note-top"><div class="note-box">交易记入流水并重算持仓；回款到账后手动校准现金。</div></section>';
    return { title: '持仓详情', sub: f.code + ' · ' + (f.group || '未分组'), html: html };
  }
  function renderConfirmSheet(sh) {
    const kind = (sh && sh.kind) || 'clear';
    if (kind === 'clear') {
      return {
        title: '清空账本重新开始？', sub: '清空本机持仓 / 流水 / 目标 / 自选 / 现金',
        html: '<div class="confirm-body">清空持仓、流水、目标、自选与现金；规则保留默认值。清空前自动留回滚点。</div>' +
          '<div class="sheet-actions"><button class="btn btn-ghost" data-action="close-sheet">取消</button><button class="btn btn-danger" data-action="confirm-clear">确认清空</button></div>'
      };
    }
    if (kind === 'delete-trade') {
      const pf = state.data.portfolio || {};
      const t = (pf.trades || []).filter(function (x) { return x.id === sh.id; })[0];
      if (!t) return { title: '删除流水', sub: '', html: '<div class="empty-state">该流水已不存在</div>' };
      const f = (pf.funds || []).filter(function (x) { return x.code === t.code; })[0];
      return {
        title: '删除这笔交易流水？', sub: (f ? f.name : t.code) + ' · ' + tradeTypeLabel(t.type),
        html: '<div class="confirm-body">日期 <b>' + Q.esc(t.date) + '</b> · 金额 <b>' + Q.fmtMoney(t.amount) + '</b>' + (t.type === 'calibrate' ? ' · 收益 ' + Q.fmtSignedMoney(t.profit) : '') + (t.note ? '<br>备注：' + Q.esc(t.note) : '') + '<br><br>删除后按剩余流水重算，删除前自动留回滚点。</div>' +
          '<div class="sheet-actions"><button class="btn btn-ghost" data-action="close-sheet">取消</button><button class="btn btn-danger" data-action="confirm-delete-trade" data-id="' + Q.esc(t.id) + '">确认删除</button></div>'
      };
    }
    return { title: '确认操作', sub: '', html: '<div class="empty-state">该操作已不可用<div class="sheet-actions"><button class="btn btn-primary" data-action="close-sheet">关闭</button></div></div>' };
  }

  // ---------------- v1.0 表单与操作面板 ----------------
  function fld(label, id, value, attrs) {
    return '<div class="form-field"><label class="form-label" for="' + id + '">' + label + '</label>' +
      '<input class="form-input" id="' + id + '" ' + (attrs || '') + ' value="' + Q.esc(value == null ? '' : String(value)) + '"></div>';
  }
  function numVal(id, label, opt) {
    opt = opt || {};
    const el = $(id);
    const raw = el ? String(el.value == null ? '' : el.value).trim().replace(/[,，¥￥%\s]/g, '') : '';
    if (raw === '') {
      if (opt.optional) return opt.def;
      throw new Error('请输入' + label);
    }
    const n = Number(raw);
    if (!isFinite(n)) throw new Error(label + ' 不是有效数字');
    if (opt.min !== undefined && n < opt.min) throw new Error(label + ' 不能小于 ' + opt.min);
    if (opt.max !== undefined && n > opt.max) throw new Error(label + ' 不能大于 ' + opt.max);
    if (opt.int && Math.round(n) !== n) throw new Error(label + ' 需为整数');
    return n;
  }
  function strVal(id) { const el = $(id); return el ? String(el.value || '').trim() : ''; }
  function checkedVal(id) { const el = $(id); return !!(el && el.checked); }

  function renderOnboardingSheet() {
    return {
      title: '欢迎使用枢机 QuantPivot', sub: '首次启动 · 从空白账本开始',
      html: '<div class="onboard-hero"><img src="logo.png" alt="QuantPivot" class="about-logo"><div><b>独立运行的安卓基金决策台</b><br><span class="faint">账本、规则与操作单都在本机完成，不自动下单。</span></div></div>' +
        '<div class="onboard-option"><div class="onboard-t">从空白开始建账</div><div class="onboard-d">从空白账本开始：设现金与目标权重 → 添加持仓 → 刷新行情。</div>' +
        '<button class="btn btn-primary btn-block" data-action="onboard-blank">开始建账</button></div>' +
        '<div class="card-note note-top">支持任意基金、股票、ETF 与指数；数据仅存本机。</div>'
    };
  }

  function renderHoldingForm(sh) {
    const isEdit = sh.mode === 'edit';
    const pf = state.data.portfolio || {};
    const plan = state.data.plan || {};
    let h = {};
    if (isEdit) {
      const ch = (state.data.config.holdings || []).filter(function (x) { return x.code === sh.code; })[0];
      const f = (pf.funds || []).filter(function (x) { return x.code === sh.code; })[0];
      h = Object.assign({}, f || {}, ch || {});
      if (!h.valuationType && ch) h.valuationType = Q.valuationTypeOf(ch);
    } else {
      h = Object.assign({ valuationType: 'etf' }, sh.prefill || {});
      if (!h.valuationType) h.valuationType = String(h.etfCode || '').length === 6 ? 'etf' : 'etf';
    }
    const vt = h.valuationType || 'etf';
    const tr = (plan.targets || []).filter(function (t) { return t.code === (h.code || ''); })[0];
    const vtOpts = [['etf', '场内 ETF 实时涨跌'], ['ndx', '纳指100 指数映射'], ['none', '不估值（只显示金额）']];
    const rateVal = function (v) {
      const n = Q.num(v);
      if (!Q.finite(n) || n < 0) return '';
      return (n * 100).toFixed(4).replace(/\.?0+$/, '');
    };
    const numVal0 = function (v) { const n = Q.num(v); return Q.finite(n) && n > 0 ? n : ''; };
    const ft = String(h.fundType || 'other');
    const sc = String(h.shareClass || '');
    if (vt === 'board') vtOpts.push(['board', '板块均值近似（旧版映射）']);
    const html = '<div class="form-grid">' +
        (isEdit ? '<div class="form-field"><div class="form-label">基金代码</div><div class="form-static">' + Q.esc(h.code) + '</div></div>' :
          fld('基金代码（6 位）', 'hf-code', h.code || '', 'inputmode="numeric" maxlength="6" placeholder="6 位数字代码"')) +
        fld('基金名称', 'hf-name', h.name || '', 'placeholder="如 沪深300ETF联接A"') +
        fld('分组 / 行业簇', 'hf-group', h.group || '', 'placeholder="如 消费、科技、宽基"') +
        '<div class="form-field"><label class="form-label" for="hf-valtype">今日估算方式</label><select class="form-input" id="hf-valtype" data-change-action="holding-val-change">' +
          vtOpts.map(function (o) { return '<option value="' + o[0] + '"' + (vt === o[0] ? ' selected' : '') + '>' + o[1] + '</option>'; }).join('') +
        '</select></div>' +
        '<div class="form-field vt-etf' + (vt === 'etf' ? '' : ' hidden') + '"><label class="form-label" for="hf-etfcode">跟踪场内 ETF 代码（6 位）</label><input class="form-input" id="hf-etfcode" inputmode="numeric" maxlength="6" placeholder="如 510300" value="' + Q.esc(h.etfCode || '') + '"></div>' +
        '<div class="form-field vt-etf' + (vt === 'etf' ? '' : ' hidden') + '"><label class="form-label" for="hf-etfname">ETF 名称（可选）</label><input class="form-input" id="hf-etfname" placeholder="如 沪深300ETF" value="' + Q.esc(h.etfName || '') + '"></div>' +
        '<div class="form-field vt-board' + (vt === 'board' ? '' : ' hidden') + '"><label class="form-label" for="hf-boardname">板块名称</label><input class="form-input" id="hf-boardname" value="' + Q.esc(h.valuationName || '') + '" placeholder="如 科技均值"></div>' +
        fld('跟踪指数 / 业绩基准（可选）', 'hf-index', h.indexName || '', 'placeholder="如 沪深300、中证500"') +
        fld('代理 K 线代码（可选，6 位 ETF）', 'hf-proxy', h.proxyCode || '', 'inputmode="numeric" maxlength="6" placeholder="留空优先用跟踪 ETF；也可填任意 6 位场内 ETF"') +
        '<div class="form-hint">用于 ≥60 根数据审计与止损止盈；不填仅限制买入。</div>' +
      '</div>' +
      '<details class="form-section"><summary class="form-section-title">交易规则与费率（可选，面向任意基金）</summary><div class="form-grid">' +
        '<div class="form-field"><label class="form-label" for="hf-fundtype">基金类型</label><select class="form-input" id="hf-fundtype">' +
          [['other', '未指定 / 其他'], ['equity', '股票型'], ['index', '指数型'], ['hybrid', '混合型'], ['bond', '债券型'], ['money', '货币型'], ['qdii', 'QDII'], ['fof', 'FOF'], ['etf', '场内 ETF'], ['stock', '股票']].map(function (o) {
            return '<option value="' + o[0] + '"' + (ft === o[0] ? ' selected' : '') + '>' + o[1] + '</option>';
          }).join('') + '</select></div>' +
        '<div class="form-field"><label class="form-label" for="hf-shareclass">份额类别</label><select class="form-input" id="hf-shareclass">' +
          [['', '未指定'], ['A', 'A 类'], ['C', 'C 类'], ['E', 'E 类'], ['I', 'I 类']].map(function (o) {
            return '<option value="' + o[0] + '"' + (sc === o[0] ? ' selected' : '') + '>' + o[1] + '</option>';
          }).join('') + '</select></div>' +
        fld('申购费率（%，留空=未配置）', 'hf-buyfee', rateVal(h.buyFeeRate), 'inputmode="decimal" placeholder="如 0.12"') +
        fld('赎回费 ＜7天（%）', 'hf-red7', rateVal(h.redeemLt7), 'inputmode="decimal" placeholder="留空=未配置"') +
        fld('赎回费 7–30天（%）', 'hf-red30', rateVal(h.redeemLt30), 'inputmode="decimal" placeholder="留空=未配置"') +
        fld('赎回费 30–180天（%）', 'hf-red180', rateVal(h.redeemLt180), 'inputmode="decimal" placeholder="留空=未配置"') +
        fld('赎回费 ≥180天（%）', 'hf-redge180', rateVal(h.redeemGe180), 'inputmode="decimal" placeholder="留空=未配置"') +
        fld('最低申购（元，0=用全局）', 'hf-minbuy', numVal0(h.minBuyAmount), 'inputmode="decimal" placeholder="如 2"') +
        fld('单日限购（元，0=不限）', 'hf-maxdaily', numVal0(h.maxDailyBuy), 'inputmode="decimal" placeholder="如 2"') +
        fld('最低赎回（元，0=用全局）', 'hf-minredeem', numVal0(h.minRedeemAmount), 'inputmode="decimal" placeholder="如 0.1"') +
        fld('锁定天数（持有期内禁卖）', 'hf-lockdays', numVal0(h.lockDays), 'inputmode="numeric" placeholder="0"') +
        fld('确认 T+N（0=自动）', 'hf-confirmdays', numVal0(h.confirmDays), 'inputmode="numeric" placeholder="QDII=2，其余=1"') +
      '</div>' +
      '<label class="check-row"><input type="checkbox" id="hf-qdii"' + (h.qdii || ft === 'qdii' ? ' checked' : '') + '><span>QDII（T+2 确认，到账常见 T+10 内）</span></label>' +
      '<label class="check-row"><input type="checkbox" id="hf-paused-buy"' + (h.purchasePaused ? ' checked' : '') + '><span>暂停申购 / 限大额</span></label>' +
      '<label class="check-row"><input type="checkbox" id="hf-paused-sell"' + (h.redeemPaused ? ' checked' : '') + '><span>暂停赎回</span></label>' +
      '<label class="check-row"><input type="checkbox" id="hf-exchangetraded"' + (h.exchangeTraded ? ' checked' : '') + '><span>场内 ETF / 股票（不套用场外申赎规则）</span></label>' +
      '<div class="form-hint">费率 0 = 免费，留空按类型默认补全；确认日 = 申请日 + T+N 交易日（QDII 默认 T+2）。</div>' +
      (isEdit && h.annNote ? '<div class="card-note">公告：' + Q.esc(h.annNote) + (h.annUpdatedAt ? ' · 更新 ' + Q.esc(h.annUpdatedAt) : '') + '</div>' : '') + '</details>' +
      (isEdit ? '' :
        '<div class="form-section"><div class="form-section-title">初始持仓（记入本机账本）</div><div class="form-grid">' +
          fld('持仓金额（元）', 'hf-amount', '', 'inputmode="decimal" placeholder="如 1000"') +
          fld('持有收益（元，可负）', 'hf-profit', '0', 'inputmode="decimal" placeholder="亏损填负数"') +
          fld('昨日收益（元，可选）', 'hf-yesterday', '0', 'inputmode="decimal"') +
        '</div><div class="form-hint">新持仓以今天为建仓日；已有持仓请用「加仓 / 校准」。</div></div>') +
      '<div class="form-section"><div class="form-section-title">目标配置（可选）</div><div class="form-grid">' +
        fld('目标权重（%）', 'hf-target', tr ? Q.num(tr.weight) : '', 'inputmode="decimal" placeholder="留空暂不设目标"') +
        '<div class="form-field"><label class="form-label" for="hf-strategy">策略类型</label><select class="form-input" id="hf-strategy">' +
          [['', '自动判断'], ['core', '核心（不做价格硬止损）'], ['trend', '趋势（MA20/MACD 止损止盈）'], ['value', '价值/主动（逻辑复核）'], ['reversal', '反转（ATR 宽止损）']].map(function (o) {
            return '<option value="' + o[0] + '"' + (((tr && tr.strategyType) || '') === o[0] ? ' selected' : '') + '>' + o[1] + '</option>';
          }).join('') +
        '</select></div></div><div class="form-hint">目标权重合计应为 100%，可一键归一。</div></div>' +
      '<div class="sheet-actions"><button class="btn btn-ghost" data-action="close-sheet">取消</button><button class="btn btn-primary" data-action="save-holding" data-mode="' + (isEdit ? 'edit' : 'new') + '" data-code="' + Q.esc(isEdit ? h.code : '') + '" data-board="' + Q.esc((sh.board || (isEdit && h.valuationType === 'board') ? (h.valuationBoard || '') : '')) + '">' + (isEdit ? '保存修改' : '添加到账本') + '</button></div>';
    return { title: isEdit ? '编辑持仓资料' : '添加持仓', sub: isEdit ? (h.code + ' · 名称、分组、估值映射与代理K线') : '录入基金资料、估值映射与初始持仓', html: html };
  }

  function pendingOutReserved(code) {
    const pf = state.data.portfolio || {};
    let sum = 0;
    (pf.trades || []).forEach(function (t) {
      if (!t || t.code !== code) return;
      const ty = String(t.type || '').toLowerCase();
      if (ty !== 'sell' && ty !== 'cashdividend') return;
      if (String(t.status || 'confirmed').trim().toLowerCase() !== 'pending') return;
      sum += Q.num(t.amount);
    });
    return Math.max(0, sum);
  }
  function availableHoldingAmount(code) {
    const h = ((state.data.config && state.data.config.holdings) || []).filter(function (x) { return x.code === code; })[0];
    if (!h) return 0;
    return Math.max(0, Q.num(h.amount) - pendingOutReserved(code));
  }

  function renderTradeForm(sh) {
    const mode = sh.mode || 'buy';
    const pf = state.data.portfolio || {};
    const cfg = state.data.config || {};
    const today = L.todayStr();
    const titleMap = { buy: '加仓 / 买入', sell: '卖出 / 减仓', dividend: '红利再投', cashDividend: '现金分红', calibrate: '校准持仓', convert: '基金转换' };
    let code = sh.code || '';
    const h = (cfg.holdings || []).filter(function (x) { return x.code === code; })[0];
    const confirmDefault = h ? Q.dateStr(Q.estimateConfirmDate(h, Q.beijingNow())) : today;
    const pickHtml = code ? '<div class="form-field"><div class="form-label">基金</div><div class="form-static">' + Q.esc(h ? h.name : code) + ' <span class="row-code">' + Q.esc(code) + '</span></div></div>'
      : '<div class="form-field"><label class="form-label" for="trade-code">选择持仓基金</label><select class="form-input" id="trade-code">' + (cfg.holdings || []).map(function (x) { return '<option value="' + Q.esc(x.code) + '">' + Q.esc(x.name) + ' ' + Q.esc(x.code) + '</option>'; }).join('') + '</select></div>';
    const cur = h ? Q.num(h.amount) : 0;
    const reservedOut = code ? pendingOutReserved(code) : 0;
    const avail = Math.max(0, cur - reservedOut);
    let amountLabel = '金额（元）';
    let amountVal = '';
    let extra = '';
    if (mode === 'sell') { amountLabel = '卖出金额（元）'; amountVal = avail.toFixed(2); }
    else if (mode === 'convert') {
      amountLabel = '转出金额（元）'; amountVal = avail.toFixed(2);
      const others = (cfg.holdings || []).filter(function (x) { return x.code !== code; });
      extra += '<div class="form-field"><label class="form-label" for="trade-to-code">转入基金</label><select class="form-input" id="trade-to-code">' +
        (others.length ? others.map(function (x) { return '<option value="' + Q.esc(x.code) + '">' + Q.esc(x.name) + ' ' + Q.esc(x.code) + '</option>'; }).join('') : '<option value="">（暂无其他可转入持仓）</option>') + '</select></div>' +
        fld('转入金额（元，按销售平台确认金额）', 'trade-to-amount', '', 'inputmode="decimal" placeholder="输入转入基金确认金额"');
    }
    else if (mode === 'calibrate') {
      amountLabel = '校准后持仓金额（元）'; amountVal = cur.toFixed(2);
      extra = fld('校准后持有收益（元，可负）', 'trade-profit', h ? Q.num(h.holdingProfit).toFixed(2) : '0', 'inputmode="decimal"') +
        fld('校准后昨日收益（元，可选）', 'trade-yesterday', h ? Q.num(h.yesterdayPnl).toFixed(2) : '0', 'inputmode="decimal"');
    }
    let hint = '';
    if (mode === 'buy') hint = '记一笔买入流水，持有收益不变；新份额从今天起算持有天数。';
    else if (mode === 'sell') {
      const plan = state.data.plan || {};
      hint = '当前持仓 ¥' + cur.toFixed(2) + (reservedOut > 0.005 ? '，待确认卖出占用 ¥' + reservedOut.toFixed(2) + '，可用 ¥' + avail.toFixed(2) : '') + '；回款不自动计入现金，到账后手动校准。' +
        (Q.num(plan.feeGuardDays) > 0 ? '持有期保护 ' + Q.num(plan.feeGuardDays) + ' 天：未满期冻结。' : '持有期保护关闭：仅提示赎回费。');
    } else if (mode === 'dividend') hint = '红利再投填正数；现金分红请选「现金分红」。';
    else if (mode === 'cashDividend') hint = '填正数：减少持仓金额，不新建份额。';
    else if (mode === 'calibrate') hint = '按销售平台实际持仓与收益校准，保留流水并记一笔校准。';
    else if (mode === 'convert') hint = '生成卖出 + 买入两笔联动流水，入账状态相同。' + (reservedOut > 0.005 ? '待确认占用 ¥' + reservedOut.toFixed(2) + '；本次最多转出 ¥' + avail.toFixed(2) + '。' : '') + '金额按平台确认结果填写。';
    const quick = mode === 'sell' ? '<div class="quick-chips note-top"><button class="chip-btn" data-action="fill-sell" data-ratio="0.333333">卖 1/3</button><button class="chip-btn" data-action="fill-sell" data-ratio="0.5">卖 1/2</button><button class="chip-btn" data-action="fill-sell" data-ratio="1">全部卖出</button></div>' : '';
    const feeField = (mode === 'buy' || mode === 'sell' || mode === 'dividend' || mode === 'cashDividend')
      ? fld('交易费用（元，可选）', 'trade-fee', '0', 'inputmode="decimal" placeholder="如 1.50，单独记录"') : '';
    const html = '<div class="form-grid">' + pickHtml +
      '<div class="form-field"><label class="form-label" for="trade-date">申请日期</label><input class="form-input" id="trade-date" type="date" max="' + today + '" value="' + today + '"></div>' +
      '<div class="form-field"><label class="form-label" for="trade-confirm">确认日期（T+1/T+2）</label><input class="form-input" id="trade-confirm" type="date" value="' + confirmDefault + '"></div>' +
      fld(amountLabel, 'trade-amount', amountVal, 'inputmode="decimal" placeholder="' + (mode === 'dividend' ? '正数再投 / 负数转出' : '输入金额') + '"') +
      feeField + extra +
      '<div class="form-field"><label class="form-label" for="trade-status">入账状态</label><select class="form-input" id="trade-status"><option value="confirmed">已确认（计入持仓）</option><option value="pending">待确认（暂不计入）</option><option value="failed">失败（未成交，不计入）</option></select></div></div>' + quick +
      fld('备注（可选）', 'trade-note', '', 'placeholder="如 销售平台实际成交、分红到账"') +
      '<div class="note-box note-top">' + hint + '</div>' +
      '<div class="sheet-actions"><button class="btn btn-ghost" data-action="close-sheet">取消</button><button class="btn btn-primary" data-action="save-trade" data-mode="' + mode + '" data-code="' + Q.esc(code) + '">确认' + titleMap[mode] + '</button></div>';
    return { title: titleMap[mode], sub: code ? ('本机账本 · ' + code) : '本机账本', html: html };
  }

  function renderPlanSettingsForm(sh) {
    const plan = state.data.plan || {};
    const cfg = state.data.config || {};
    const holdings = cfg.holdings || [];
    const targets = plan.targets || [];
    const tmap = {};
    targets.forEach(function (t) { tmap[t.code] = t; });
    const total = holdings.reduce(function (a, h) { return a + (Q.num(h.amount) || 0); }, 0);
    const sum = L.targetSum(targets);
    const pctVal = function (v, def) { return Q.finite(Q.num(v)) ? (Q.num(v) * 100).toFixed(2).replace(/\.?0+$/, '') : def; };
    const numValOf = function (v, def) { return Q.finite(Q.num(v)) ? Q.num(v) : def; };
    const cashMode = plan.cashMode === 'auto' ? 'auto' : 'custom';
    const batchMode = (plan.batchMode === 'fixed' || plan.batchMode === 'once') ? plan.batchMode : 'auto';
    const rows = holdings.map(function (h) {
      const t = tmap[h.code];
      const w = t ? Q.num(t.weight) : NaN;
      const curW = total > 0 ? (Q.num(h.amount) || 0) / total * 100 : 0;
      return '<div class="target-edit-row">' +
        '<div class="target-edit-main"><div class="target-edit-name">' + Q.esc(h.name) + ' <span class="row-code">' + Q.esc(h.code) + '</span></div>' +
        '<div class="target-edit-sub">当前 ¥' + Q.fmtMoney(h.amount) + ' · 市值占比 ' + curW.toFixed(1) + '% · ' + Q.esc(h.group || '未分组') + '</div></div>' +
        '<div class="target-edit-inputs"><input class="form-input weight-input" data-target-weight data-code="' + Q.esc(h.code) + '" inputmode="decimal" placeholder="0" value="' + (Q.finite(w) ? w : '') + '" aria-label="' + Q.esc(h.name) + ' 目标权重百分比"><span class="unit">%</span>' +
        '<select class="mini-select" data-target-strategy data-code="' + Q.esc(h.code) + '" aria-label="策略类型">' +
          [['', '自动策略'], ['core', '核心'], ['trend', '趋势'], ['value', '价值/主动'], ['reversal', '反转']].map(function (o) { return '<option value="' + o[0] + '"' + (((t && t.strategyType) || '') === o[0] ? ' selected' : '') + '>' + o[1] + '</option>'; }).join('') +
        '</select></div></div>';
    }).join('');
    const sumOk = cashMode === 'auto' ? true : Math.abs(sum - 100) <= 0.05;
    const html =
      '<div class="form-section"><div class="form-section-title">现金与目标权重（规则 v4.0）</div>' +
        fld('可用现金（元）', 'plan-cash', Q.num(plan.cash).toFixed(2), 'inputmode="decimal"') +
        fld('最低保留现金（元，硬底线）', 'plan-mincash', Q.num(plan.minCashReserve).toFixed(2), 'inputmode="decimal"') +
        '<div class="form-field"><label class="form-label" for="plan-cashmode">现金模式</label><select class="form-input" id="plan-cashmode">' +
          '<option value="custom"' + (cashMode === 'custom' ? ' selected' : '') + '>自定义（手工目标权重）</option>' +
          '<option value="auto"' + (cashMode === 'auto' ? ' selected' : '') + '>自动（按当前持仓市值占比，只读预览）</option>' +
        '</select></div>' +
        '<div class="form-grid three">' +
          fld('进攻档现金（%）', 'plan-cashratio-attack', pctVal(plan.cashRatioAttack, '10'), 'inputmode="decimal"') +
          fld('中性档现金（%）', 'plan-cashratio-neutral', pctVal(plan.cashRatioNeutral, '20'), 'inputmode="decimal"') +
          fld('防守档现金（%）', 'plan-cashratio-defense', pctVal(plan.cashRatioDefense, '35'), 'inputmode="decimal"') +
        '</div>' +
        '<div class="form-grid">' +
          '<div class="form-field"><label class="form-label" for="plan-batchmode">分批建仓方式</label><select class="form-input" id="plan-batchmode">' +
            '<option value="auto"' + (batchMode === 'auto' ? ' selected' : '') + '>自动（按缺口/总资产）</option>' +
            '<option value="fixed"' + (batchMode === 'fixed' ? ' selected' : '') + '>固定天数</option>' +
            '<option value="once"' + (batchMode === 'once' ? ' selected' : '') + '>一次性</option>' +
          '</select></div>' +
          fld('固定分批天数（1–10）', 'plan-batchdays', Q.finite(Q.num(plan.batchFixedDays)) ? Q.num(plan.batchFixedDays) : 3, 'inputmode="numeric"') +
        '</div>' +
        '<div class="form-hint">目标现金 = max(总资产 × 档位现金比例, 最低保留现金)；目标权益 = 总资产 − 目标现金。自动分批：缺口≤3% 1 天、3–10% 2 天、>10% 3 天；固定 1–10 天；跨日按剩余缺口 ÷ 剩余交易日。' + (cashMode === 'auto' ? '自动模式按当前持仓市值占比计算目标权重，不覆盖手工权重，也不要求手工合计 100%。' : '') + '</div>' +
        (holdings.length ? '<div class="target-edit-head"><span>持仓目标配置</span><span class="weight-sum ' + (sumOk ? 'ok' : 'warn') + '" id="plan-weight-sum">' + (cashMode === 'auto' ? '手工合计 ' : '合计 ') + Q.fmtFixed(sum, 2) + '%</span></div>' +
          '<div class="quick-chips"><button class="chip-btn" type="button" data-action="plan-weight" data-kind="normalize">一键归一 100%</button><button class="chip-btn" type="button" data-action="plan-weight" data-kind="equal">等权</button><button class="chip-btn" type="button" data-action="plan-weight" data-kind="market">按当前市值</button></div>' +
          '<div class="target-edit-list">' + rows + '</div>' :
          '<div class="empty-state">暂无持仓，添加持仓后可在这里设置目标权重与策略类型。</div>') +
      '</div>' +
      '<div class="form-section"><div class="form-section-title">再平衡与费用</div><div class="form-grid">' +
        fld('卫星再平衡带宽（百分点）', 'plan-band', plan.band, 'inputmode="decimal"') +
        fld('核心再平衡带宽（百分点）', 'plan-coreband', numValOf(plan.coreBand, 5), 'inputmode="decimal"') +
        fld('最小差额（元）', 'plan-mindiff', plan.minDiff, 'inputmode="decimal"') +
        fld('单笔最低买入（元）', 'plan-mintrade', plan.minTrade, 'inputmode="decimal"') +
        fld('单笔最低赎回（元，全赎不受限）', 'plan-minredeem', numValOf(plan.minRedeemAmount, 1), 'inputmode="decimal"') +
        fld('单日最多笔数', 'plan-maxorders', plan.maxOrders, 'inputmode="numeric"') +
        fld('持有期硬保护（天，0=关闭）', 'plan-feeguard', plan.feeGuardDays, 'inputmode="numeric"') +
        fld('自定义休市日（可选，逗号分隔）', 'plan-extra-holidays', (cfg.customHolidays || []).join(', '), 'placeholder="如 2028-01-03,2028-02-08"') +
      '</div><div class="form-hint">0 = 不冻结，仅提示赎回费；>0 未满期冻结。' + Q.esc(Q.calendarNote(Q.beijingNow())) + '；QDII 默认 T+2 确认，赎回到账 T+10 内。</div></div>' +
      '<div class="form-section"><div class="form-section-title">档位纪律与止损止盈</div>' +
        '<label class="check-row"><input type="checkbox" id="plan-defense-nobuy"' + (plan.defenseNoBuy !== false ? ' checked' : '') + '><span>防守档禁止主动买入（含低配补齐）</span></label>' +
        '<label class="check-row"><input type="checkbox" id="plan-short"' + (plan.enableShortTerm !== false ? ' checked' : '') + '><span>启用短线止损/止盈矩阵（趋势/反转硬止损，+1R/+2R 分批止盈）</span></label>' +
        '<label class="check-row"><input type="checkbox" id="plan-takeprofit"' + (plan.takeProfitEnabled !== false ? ' checked' : '') + '><span>开启分批止盈（+1R 卖 1/3、+2R 卖 1/2；MA10/高点回撤移动止盈）</span></label>' +
        '<div class="form-grid">' +
          fld('单笔风险上限（%）', 'plan-risk-trade', pctVal(plan.riskPerTradePct, '0.75'), 'inputmode="decimal"') +
          fld('单日风险上限（%）', 'plan-risk-day', pctVal(plan.maxDailyRiskPct, '2'), 'inputmode="decimal"') +
          fld('核心单只上限（% 总资产）', 'plan-coremaxfund', numValOf(plan.coreMaxFundPct, 40), 'inputmode="decimal"') +
          fld('卫星单只上限（% 总资产）', 'plan-satmaxfund', numValOf(plan.satMaxFundPct, 20), 'inputmode="decimal"') +
          fld('前二大合计上限（%）', 'plan-top2max', numValOf(plan.top2MaxPct, 60), 'inputmode="decimal"') +
          fld('单只风险贡献上限（%）', 'plan-riskcontrib', numValOf(plan.riskContribMaxPct, 35), 'inputmode="decimal"') +
          fld('簇群上限（%）', 'plan-maxcluster', numValOf(plan.maxClusterPct, 35), 'inputmode="decimal"') +
          fld('止损/止盈冷静期（交易日）', 'plan-stopcooldown', Q.finite(Q.num(plan.stopCooldownDays)) ? Q.num(plan.stopCooldownDays) : 5, 'inputmode="numeric"') +
          fld('再平衡卖出冷静期（交易日）', 'plan-rebcooldown', Q.finite(Q.num(plan.rebalanceCooldownDays)) ? Q.num(plan.rebalanceCooldownDays) : 2, 'inputmode="numeric"') +
        '</div><div class="form-hint">单笔风险 = 止损 + 申赎费 + 1.5% 跳空；回撤 5%/10%/15% 分别减半/暂停/熔断 5 日。核心/价值仓适用核心单只上限与核心带宽；趋势/反转仓适用卫星上限与卫星带宽。前二大、风险贡献、簇群超限只减不增。</div></div>' +
      '<div class="sheet-actions sticky-actions"><button class="btn btn-ghost" data-action="close-sheet">取消</button><button class="btn btn-primary" data-action="save-plan-settings">保存全部修改</button></div>';
    return { title: '规则与目标', sub: '规则 v4.0：修改后立即重算操作单；保存前自动留回滚点', html: html };
  }

  function renderOrderExecForm(sh) {
    const o = findOrderById(sh.id);
    if (!o) return { title: '执行订单', sub: '', html: '<div class="empty-state">订单已失效，请关闭后刷新重算<div class="sheet-actions"><button class="btn btn-primary" data-action="close-sheet">关闭</button></div></div>' };
    const log = orderLogOf(o);
    const sideLabel = o.side === 'sell' ? '卖出' : '买入';
    const today = L.todayStr();
    const alreadyRecorded = log && log.tradeId;
    const actionLabel = sideLabel + ' ' + o.name + ' ' + o.code + ' · 操作单执行';
    const recordedActions = '<div class="sheet-actions"><button class="btn btn-primary btn-block" data-action="close-sheet">关闭</button></div>';
    const pendingActions = '<div class="sheet-actions"><button class="btn btn-ghost" data-action="order-exec-mark" data-order="' + Q.esc(o.id) + '">仅标记已执行</button><button class="btn btn-primary" data-action="order-exec-record" data-order="' + Q.esc(o.id) + '">标记并同步记一笔</button></div>' +
      '<div class="sheet-actions"><button class="btn btn-ghost btn-block" data-action="close-sheet">取消</button></div>';
    return {
      title: alreadyRecorded ? '已执行并记一笔' : '确认已执行', sub: sideLabel + ' ' + o.name + ' ' + o.code + ' · 约 ¥' + Q.fmtFixed(o.amount, 2),
      html: '<div class="confirm-body">操作单金额 <b>¥' + Q.fmtFixed(o.amount, 2) + '</b>（' + Q.esc(ORDER_STATUS[o.status] ? ORDER_STATUS[o.status].label : o.status) + '）。请先在销售平台完成，再回来记录结果。</div>' +
        (alreadyRecorded ? '<div class="note-box note-top">已同步记入交易流水（流水 ID ' + Q.esc(log.tradeId) + '，' + Q.esc(fmtLocalTime(log.at)) + '）。</div>' + recordedActions :
        '<div class="form-grid note-top">' +
          '<div class="form-field"><label class="form-label" for="exec-date">实际日期</label><input class="form-input" id="exec-date" type="date" max="' + today + '" value="' + today + '"></div>' +
          fld('实际金额（元）', 'exec-amount', Q.num(o.amount).toFixed(2), 'inputmode="decimal"') +
          '</div>' + fld('备注（可选）', 'exec-note', actionLabel, '') +
          '<div class="form-hint">同步记一笔会写入账本并重算持仓；仅标记只记状态。</div>' +
          pendingActions)
    };
  }
  function renderOrderLogSheet() {
    const pr = state.planResult;
    if (!pr || !pr.orders) return { title: '操作记录', sub: '今日订单状态', html: '<div class="empty-state">暂无操作单</div>' };
    const rows = pr.orders.map(function (o) {
      const log = orderLogOf(o);
      const statusTxt = log ? (ORDER_LOG_LABEL[log.status] || log.status) + (log.tradeId ? ' · 已记一笔' : '') : '未处理';
      return '<div class="log-row"><div class="log-main"><div class="log-name">' + (o.side === 'sell' ? '卖' : '买') + ' ' + Q.esc(o.name) + ' <span class="row-code">' + Q.esc(o.code) + '</span></div>' +
        '<div class="log-sub">约 ¥' + Q.fmtFixed(o.amount, 2) + ' · ' + (ORDER_STATUS[o.status] ? ORDER_STATUS[o.status].label : o.status) + '</div></div>' +
        '<span class="pill small ' + (log ? (log.status === 'done' ? 'accent' : (log.status === 'skipped' ? 'warn' : 'info')) : 'neutral') + '">' + Q.esc(statusTxt) + '</span></div>';
    }).join('');
    const blocked = (pr.blockedOrders || []).length;
    return { title: '操作记录', sub: pr.date + ' · 订单 ' + pr.orders.length + ' 笔 · 未通过 ' + blocked + ' 笔', html: '<div class="log-list">' + rows + '</div>' +
      '<div class="card-note note-top">仅记录在本机；同步记一笔会生成对应买卖流水。</div>' +
      '<div class="sheet-actions"><button class="btn btn-primary" data-action="close-sheet">关闭</button></div>' };
  }

  // ---------------- 与桌面局域网同步（手机端作为临时服务端） ----------------
  let syncTicker = null;
  function syncIsActive() {
    const sy = state.sync || {};
    return !!(sy.info && !sy.done && !sy.stopped && sy.expiresAt && sy.expiresAt > Date.now());
  }
  function buildSyncState() {
    const out = {
      appVersion: APP_VERSION, syncSchemaVersion: SYNC_SCHEMA_VERSION, exportedAt: new Date().toISOString(),
      config: state.data.config, portfolio: state.data.portfolio, plan: state.data.plan, watchlist: state.data.watchlist
    };
    if (state.data.researchSnapshot && typeof state.data.researchSnapshot === 'object') out.researchSnapshot = state.data.researchSnapshot;
    return out;
  }
  function startSyncTicker() {
    if (syncTicker) return;
    syncTicker = setInterval(function () {
      if (!state.sync || !state.sync.info) { clearInterval(syncTicker); syncTicker = null; return; }
      if (!syncIsActive()) {
        state.sync.stopped = true;
        if (state.sheet && state.sheet.type === 'sync') renderSheet();
        else renderAll(false);
        clearInterval(syncTicker); syncTicker = null;
        return;
      }
      const el = $('sync-countdown');
      if (el) el.textContent = Math.max(0, Math.ceil((state.sync.expiresAt - Date.now()) / 1000)) + ' 秒后自动关闭';
    }, 1000);
  }
  function startSyncServer() {
    state.sync = { info: null, expiresAt: 0, done: false, stopped: false, error: '', summary: '', appliedAt: 0, payloadNote: '' };
    if (!Bridge || typeof Bridge.syncStart !== 'function') {
      state.sync.error = '当前环境不支持局域网同步。请在 Android 应用内使用（手机与电脑连接同一 Wi-Fi）。';
      openSheet({ type: 'sync' });
      return;
    }
    try {
      const baseRec = readLocalJson('sync_base.json');
      const payload = { data: buildSyncState(), base: baseRec && baseRec.data ? baseRec.data : null };
      const raw = Bridge.syncStart(JSON.stringify(payload));
      const info = JSON.parse(raw || '{}');
      if (!info || !info.ok) throw new Error((info && info.error) || '开启同步服务失败');
      state.sync.info = info;
      state.sync.expiresAt = Number(info.expiresAt) || (Date.now() + (Number(info.ttl) || 120) * 1000);
      state.sync.stopped = false; state.sync.error = '';
    } catch (e) {
      state.sync.error = '开启同步服务失败：' + (e && e.message ? e.message : String(e));
      openSheet({ type: 'sync' });
      return;
    }
    openSheet({ type: 'sync' });
    startSyncTicker();
  }
  function openSyncSheet() {
    if (syncIsActive()) { openSheet({ type: 'sync' }); startSyncTicker(); return; }
    startSyncServer();
  }
  function stopSyncServer(silent) {
    try { if (Bridge && typeof Bridge.syncStop === 'function') Bridge.syncStop(); } catch (e) { /* ignore */ }
    if (state.sync) { state.sync.expiresAt = 0; state.sync.stopped = true; }
    if (!silent) toast('已关闭同步服务');
    if (state.sheet && state.sheet.type === 'sync') closeSheet();
    renderAll(false);
  }
  function syncStopAction() {
    if (state.sync) { state.sync.info = null; state.sync.expiresAt = 0; state.sync.stopped = true; state.sync.done = false; }
    stopSyncServer(false);
  }
  function renderSyncSheet(sh) {
    const sy = state.sync || {};
    if (sy.error) {
      return {
        title: '与桌面同步', sub: '局域网直连 · 临时配对',
        html: '<div class="empty-state"><div class="empty-icon">' + ICONS.info + '</div>' + Q.esc(sy.error) + '</div>' +
          '<div class="sheet-actions"><button class="btn btn-primary" data-action="open-sync">重试</button><button class="btn btn-ghost" data-action="close-sheet">关闭</button></div>'
      };
    }
    if (sy.done) {
      return {
        title: '同步完成', sub: '本机账本已应用桌面同步结果',
        html: '<div class="sync-card"><div class="sync-row"><span class="k">状态</span><span class="v accent">已与桌面完成同步（合并或直接覆盖）</span></div>' +
          '<div class="sync-row"><span class="k">本机账本</span><span class="v">' + (state.data.config.holdings || []).length + ' 只持仓 · ' + flowCount(state.data.portfolio) + ' 条流水</span></div>' +
          '<div class="sync-row"><span class="k">同步时间</span><span class="v">' + Q.esc(fmtLocalTime(sy.appliedAt || Date.now())) + '</span></div>' +
          '<div class="sync-row"><span class="k">已留回滚点</span><span class="v">设置 → 撤销最近一次修改</span></div></div>' +
          '<div class="card-note note-top">同步账本、目标、规则、自选与桌面只读研究快照，不含 API Key；外观与刷新偏好各自保留。</div>' +
          '<div class="sheet-actions"><button class="btn btn-primary" data-action="close-sheet">完成</button></div>'
      };
    }
    const info = sy.info;
    if (!info || !syncIsActive()) {
      return {
        title: '与桌面同步', sub: '局域网直连 · 临时配对',
        html: '<div class="empty-state"><div class="empty-icon">' + ICONS.clock + '</div>同步服务已关闭（2 分钟有效或已停止）<br><span class="faint">需要同步时重新开启，会生成新的 6 位配对码</span></div>' +
          '<div class="sheet-actions"><button class="btn btn-primary" data-action="open-sync">重新开启</button><button class="btn btn-ghost" data-action="close-sheet">关闭</button></div>'
      };
    }
    const left = Math.max(0, Math.ceil((sy.expiresAt - Date.now()) / 1000));
    const hc = (state.data.config.holdings || []).length;
    const tc = flowCount(state.data.portfolio);
    return {
      title: '与桌面同步', sub: '仅局域网 · 2 分钟临时配对',
      html: '<div class="sync-card"><div class="sync-row"><span class="k">桌面端输入配对码</span><span class="v"></span></div>' +
          '<div class="sync-code" id="sync-code">' + Q.esc(info.code || '------') + '</div>' +
          '<div class="sync-url">' + Q.esc(info.url || '') + '</div>' +
          '<div style="text-align:center;margin:-4px 0 10px"><button class="link-btn" data-action="copy-sync-info">复制地址与配对码</button></div>' +
          '<div class="sync-row"><span class="k">倒计时</span><span class="v accent" id="sync-countdown">' + left + ' 秒后自动关闭</span></div>' +
          '<div class="sync-row"><span class="k">本机待同步</span><span class="v">' + hc + ' 只持仓 · ' + tc + ' 条流水 · 目标/规则/自选</span></div>' +
          (info.udp ? '<div class="sync-row"><span class="k">自动发现</span><span class="v">已开启（UDP ' + Q.esc(String(info.udpPort || 39527)) + '）</span></div>' : '<div class="sync-row"><span class="k">自动发现</span><span class="v">未开启，请手动输入上方地址</span></div>') +
        '</div>' +
        '<div class="form-section"><div class="form-section-title">操作步骤</div>' +
          '<ol class="sync-steps"><li>手机与电脑连接同一 Wi-Fi。</li><li>电脑「设置 → 手机同步」自动发现或填上方地址。</li><li>输入配对码，预览差异后确认同步。</li></ol>' +
          '<div class="form-hint">仅局域网直连，不同步 API Key；防火墙弹窗请允许专用网络。</div></div>' +
        '<div class="sheet-actions"><button class="btn btn-ghost" data-action="sync-stop">停止同步</button><button class="btn btn-primary" data-action="close-sheet">收起（后台保持）</button></div>'
    };
  }
  global.__qpSyncApplied = function (dataJson, baseJson) {
    try {
      const d = JSON.parse(dataJson || '{}');
      if (!d || !d.portfolio || !d.plan) throw new Error('同步数据不完整');
      pushRollback('与桌面同步');
      state.data.portfolio = normalizePortfolio(d.portfolio);
      state.data.plan = normalizePlan(d.plan);
      if (Array.isArray(d.watchlist)) state.data.watchlist = normalizeWatchlist(d.watchlist);
      if (d.config && typeof d.config === 'object') {
        // 关键：config.holdings 是旧版缓存入口；若不同步覆盖，ensureLedger 会把桌面已删除的旧基金重新补回，
        // 出现“同步后持仓重叠/目标 200%”的脏数据。本机外观/刷新/提醒等偏好保留各自不变。
        if (Array.isArray(d.config.holdings)) state.data.config.holdings = JSON.parse(JSON.stringify(d.config.holdings));
        if (d.config.holdingsBaseDate) state.data.config.holdingsBaseDate = d.config.holdingsBaseDate;
      }
      state.data.config = normalizeConfig(state.data.config);
      if (d.researchSnapshot && typeof d.researchSnapshot === 'object' && d.researchSnapshot.schemaVersion) {
        state.data.researchSnapshot = JSON.parse(JSON.stringify(d.researchSnapshot));
        writeLocalJson('research_snapshot.json', state.data.researchSnapshot);
      }
      const syncClean = L.sanitizeDemoData(state.data);
      L.ensureLedger(state.data);
      L.recalculate(state.data);
      saveAllData();
      if (!Array.isArray(state.data.researchPool)) state.data.researchPool = deriveResearchPool(state.data);
      else if (syncClean.removedCodes.length) state.data.researchPool = state.data.researchPool.filter(function (x) { return !syncClean.removedCodes.some(function (c) { return x && String(x.code) === String(c); }); });
      saveResearchPool();
      let baseObj = null;
      try { baseObj = baseJson ? JSON.parse(baseJson) : null; } catch (e) { baseObj = null; }
      writeLocalJson('sync_base.json', { savedAt: new Date().toISOString(), data: baseObj || d });
      scrubCachesAfterDemoCleanup(syncClean.removedCodes);
      applyTheme();
      rebaseSnapshot();
      recomputePlan();
      state.sync = state.sync || {};
      state.sync.done = true; state.sync.stopped = true; state.sync.expiresAt = 0;
      state.sync.appliedAt = Date.now();
      state.sync.summary = (state.data.config.holdings || []).length + ' 只持仓 · ' + flowCount(state.data.portfolio) + ' 条流水';
      renderAll(false);
      if (state.sheet && state.sheet.type === 'sync') renderSheet();
      toast('已与桌面同步：' + state.sync.summary);
      refresh();
    } catch (e) {
      toast('应用桌面同步数据失败：' + (e && e.message ? e.message : String(e)));
    }
  };
  global.__qpSyncStopped = function (reason) {
    if (!state.sync) return;
    if (reason === 'applied' && state.sync.done) return;
    state.sync.stopped = true;
    if (reason === 'expired') state.sync.expiresAt = 0;
    if (state.sheet && state.sheet.type === 'sync') renderSheet();
    renderAll(false);
  };
  function copySyncInfo() {
    const info = state.sync && state.sync.info;
    if (!info) return;
    try {
      Bridge.copyText('QuantPivot 手机同步\n地址：' + info.url + '\n配对码：' + info.code);
      if (!Q.IS_NATIVE) toast('已复制同步地址与配对码');
    } catch (e) { toast('复制失败'); }
  }

  function renderRpSearchResultsHTML() {
    const S = state.rpSearch;
    const q = String(S.query || '').trim();
    if (!q) return '<div class="card-note">输入名称或 6 位代码。</div>';
    if (S.loading) return '<div class="empty-state">正在搜索“' + Q.esc(q) + '”…</div>';
    const list = (S.results || []).filter(function (it) { return it && it.market !== 'us'; });
    if (!list.length) return '<div class="empty-state">未找到“' + Q.esc(q) + '”<br><span class="faint">试试股票代码、基金代码或简称</span></div>';
    return '<section class="card flush">' + list.map(function (it) {
      const inPool = (state.data.researchPool || []).some(function (x) { return poolKey(x) === poolKey(it); });
      return '<button class="list-row" data-action="rp-add" data-market="' + Q.esc(it.market) + '" data-code="' + Q.esc(it.code) + '" data-name="' + Q.esc(it.name) + '" data-kind="' + Q.esc(it.kind) + '" data-label="' + Q.esc(it.typeLabel || '') + '"' + (inPool ? ' disabled' : '') + '>' +
        '<div class="row-main"><div class="row-title-line"><span class="row-name">' + Q.esc(it.name) + '</span><span class="row-code">' + Q.esc(it.code) + '</span><span class="pill small neutral">' + Q.esc(it.typeLabel || '') + '</span></div>' +
        '<div class="row-sub">' + Q.esc(String(it.market || '').toUpperCase()) + ' · ' + (inPool ? '已在研究池' : '点此加入研究池') + '</div></div>' +
        '<div class="row-right"><span class="row-hint">' + (inPool ? '已添加' : '+ 添加') + '</span></div></button>';
    }).join('') + '</section>';
  }
  let rpSearchTimer = null;
  function onRpSearchInput(val) {
    state.rpSearch.query = val;
    const box = $('rp-search-results');
    if (rpSearchTimer) clearTimeout(rpSearchTimer);
    if (!String(val || '').trim()) {
      state.rpSearch.results = []; state.rpSearch.loading = false; state.rpSearch.seq++;
      if (box) box.innerHTML = renderRpSearchResultsHTML();
      return;
    }
    const seq = ++state.rpSearch.seq;
    state.rpSearch.loading = true;
    if (box) box.innerHTML = renderRpSearchResultsHTML();
    rpSearchTimer = setTimeout(async function () {
      try {
        const res = await Q.searchMarket(String(val || '').trim());
        if (seq !== state.rpSearch.seq) return;
        state.rpSearch.results = (res || []).filter(function (it) { return it && it.market !== 'us'; });
      } catch (e) { if (seq !== state.rpSearch.seq) return; state.rpSearch.results = []; }
      state.rpSearch.loading = false;
      const box2 = $('rp-search-results');
      if (box2) box2.innerHTML = renderRpSearchResultsHTML();
    }, 320);
  }
  function renderResearchPoolSheet(sh) {
    const pool = state.data.researchPool || [];
    const rows = pool.length ? pool.map(function (it) {
      const label = it.typeLabel || kindLabel(it.market, it.kind);
      return '<div class="setting-row"><div class="setting-main"><div class="setting-title">' + Q.esc(it.name) + ' <span class="row-code">' + Q.esc(it.code) + '</span></div>' +
        '<div class="setting-desc">' + Q.esc(label) + (it.market === 'jj' ? ' · 基金代理 K 线' : ' · ' + Q.esc(String(it.market || '').toUpperCase())) + '</div></div>' +
        '<button class="btn btn-ghost btn-sm" data-action="rp-remove" data-market="' + Q.esc(it.market) + '" data-code="' + Q.esc(it.code) + '">移除</button></div>';
    }).join('') : '<div class="empty-state"><div class="empty-icon">' + ICONS.research + '</div>研究池为空<br><span class="faint">搜索添加，或从下方加入持仓/自选</span></div>';
    const html = '<section class="card"><div class="card-title-row"><div><h3 class="card-title">搜索添加</h3><span class="card-note">A股 / ETF / LOF / 指数 / 场外基金</span></div></div>' +
        '<div class="search-box">' + ICONS.search + '<input id="rp-search-input" type="search" inputmode="search" autocomplete="off" autocapitalize="off" spellcheck="false" placeholder="名称 / 代码，如 沪深300、510300、白酒" value="' + Q.esc(state.rpSearch.query || '') + '" aria-label="搜索研究池标的"></div>' +
        '<div id="rp-search-results" class="note-top">' + renderRpSearchResultsHTML() + '</div>' +
        '<div class="quick-chips note-top"><button class="chip-btn" data-action="rp-add-all-holdings">加入全部持仓</button><button class="chip-btn" data-action="rp-add-all-watchlist">加入全部自选</button><button class="chip-btn" data-action="rp-reset-default">恢复默认（持仓+自选）</button></div></section>' +
      '<section class="card"><div class="card-title-row"><div><h3 class="card-title">研究池标的</h3><span class="card-note">' + pool.length + ' 只 · 仅保存在本机</span></div></div>' +
      '<div class="note-top">' + rows + '</div>' +
      '<div class="card-note note-top">移除只影响扫描列表，不影响持仓/自选；场外基金需代理K线才能扫描。</div></section>' +
      '<div class="sheet-actions sticky-actions"><button class="btn btn-primary" data-action="close-sheet">完成</button></div>';
    return { title: '自定义研究池', sub: '只扫描研究池标的 · 不改持仓与自选', html: html };
  }

  function renderBtSearchResultsHTML() {
    const S = state.btSearch;
    const q = String(S.query || '').trim();
    if (!q) return '<div class="card-note">输入名称或 6 位代码；场外基金自动匹配代理K线。</div>';
    if (S.loading) return '<div class="empty-state">正在搜索“' + Q.esc(q) + '”…</div>';
    const list = (S.results || []).filter(function (it) { return it && it.market !== 'us'; });
    if (!list.length) return '<div class="empty-state">未找到“' + Q.esc(q) + '”<br><span class="faint">试试股票代码、基金代码、指数简称或 ETF 代码</span></div>';
    const cur = (state.btDraft && state.btDraft.target) || {};
    return '<section class="card flush">' + list.map(function (it) {
      const same = String(cur.market || '') === String(it.market || '') && String(cur.code || '') === String(it.code || '');
      return '<button class="list-row" data-action="bt-pick" data-market="' + Q.esc(it.market) + '" data-code="' + Q.esc(it.code) + '" data-name="' + Q.esc(it.name) + '" data-kind="' + Q.esc(it.kind) + '" data-label="' + Q.esc(it.typeLabel || '') + '"' + (same ? ' disabled' : '') + '>' +
        '<div class="row-main"><div class="row-title-line"><span class="row-name">' + Q.esc(it.name) + '</span><span class="row-code">' + Q.esc(it.code) + '</span><span class="pill small neutral">' + Q.esc(it.typeLabel || '') + '</span></div>' +
        '<div class="row-sub">' + Q.esc(String(it.market || '').toUpperCase()) + (it.market === 'jj' ? ' · 场外基金将用 ETF/指数代理K线' : '') + '</div></div>' +
        '<div class="row-right"><span class="row-hint">' + (same ? '当前标的' : '选为回测标的') + '</span></div></button>';
    }).join('') + '</section>';
  }
  let btSearchTimer = null;
  function onBtSearchInput(val) {
    state.btSearch.query = val;
    const box = $('bt-search-results');
    if (btSearchTimer) clearTimeout(btSearchTimer);
    if (!String(val || '').trim()) {
      state.btSearch.results = []; state.btSearch.loading = false; state.btSearch.seq++;
      if (box) box.innerHTML = renderBtSearchResultsHTML();
      return;
    }
    const seq = ++state.btSearch.seq;
    state.btSearch.loading = true;
    if (box) box.innerHTML = renderBtSearchResultsHTML();
    btSearchTimer = setTimeout(async function () {
      try {
        const res = await Q.searchMarket(String(val || '').trim());
        if (seq !== state.btSearch.seq) return;
        state.btSearch.results = (res || []).filter(function (it) { return it && it.market !== 'us'; });
      } catch (e) { if (seq !== state.btSearch.seq) return; state.btSearch.results = []; }
      state.btSearch.loading = false;
      const box2 = $('bt-search-results');
      if (box2) box2.innerHTML = renderBtSearchResultsHTML();
    }, 320);
  }
  function renderBacktestConfigSheet(sh) {
    const d = state.btDraft || normalizeBtSettings(state.research.backtest);
    const tg = d.target || DEFAULT_BT_TARGET;
    const tgLabel = tg.typeLabel || kindLabel(tg.market, tg.kind);
    const klDef = btTargetKline(tg);
    const canRun = tg.market !== 'jj' || !!klDef;
    const proxyNote = tg.market === 'jj' ? (klDef ? '代理K线：' + Q.esc(klDef.proxyLabel || 'ETF') : '缺少 ETF/指数代理') : '直接用日K线';
    const pool = state.data.researchPool || [];
    function chip(action, attr, val, active, text) {
      return '<button class="chip-btn' + (active ? ' active' : '') + '" data-action="' + action + '" data-' + attr + '="' + Q.esc(String(val)) + '">' + Q.esc(text) + '</button>';
    }
    let html = '<section class="card"><div class="card-title-row"><h3 class="card-title">当前回测标的</h3>' +
      '<button class="btn btn-ghost btn-sm" data-action="bt-reset-default">恢复默认</button></div>' +
      '<div class="setting-row"><div class="setting-main"><div class="setting-title">' + Q.esc(tg.name || tg.code) + ' <span class="row-code">' + Q.esc(String(tg.code || '')) + '</span></div>' +
      '<div class="setting-desc">' + Q.esc(tgLabel) + ' · ' + Q.esc(String(tg.market || '').toUpperCase()) + ' · ' + proxyNote + '</div></div>' +
      '<span class="pill small ' + (canRun ? 'pass' : 'fail') + '">' + (canRun ? '可回测' : '缺少代理') + '</span></div>' +
      (canRun ? '' : '<div class="warn-box">该基金缺少 ETF/指数代理K线，请配置跟踪 ETF 或改选标的。</div>') +
      '<div class="card-note note-top">默认沪深300；场外基金自动用代理K线。</div></section>';
    html += '<section class="card"><div class="card-title-row"><h3 class="card-title">从研究池选择</h3><span class="card-note">' + pool.length + ' 只' + (pool.length ? ' · 左右滑动' : '') + '</span></div>' +
      (pool.length ? '<div class="quick-chips bt-pool-chips note-top">' + pool.map(function (it, i) {
        const active = String(tg.market) === String(it.market).toLowerCase() && String(tg.code) === String(it.code);
        return '<button class="chip-btn' + (active ? ' active' : '') + '" data-action="bt-pool-pick" data-idx="' + i + '">' + Q.esc(it.name || it.code) + ' · ' + Q.esc(String(it.code)) + '</button>';
      }).join('') + '</div>' : '<div class="card-note note-top">研究池为空，可在信号页「自定义」添加。</div>') + '</section>';
    html += '<section class="card"><div class="card-title-row"><h3 class="card-title">搜索任意标的</h3><span class="card-note">A股 / ETF / LOF / 指数 / 场外基金</span></div>' +
        '<div class="search-box">' + ICONS.search + '<input id="bt-search-input" type="search" inputmode="search" autocomplete="off" autocapitalize="off" spellcheck="false" placeholder="名称 / 代码，如 沪深300、510300、110022" value="' + Q.esc(state.btSearch.query || '') + '" aria-label="搜索回测标的"></div>' +
        '<div id="bt-search-results" class="note-top">' + renderBtSearchResultsHTML() + '</div></section>';
    html += '<section class="card"><div class="card-title-row"><h3 class="card-title">历史长度、手续费与切分</h3></div>' +
      '<div class="card-note">策略参数固定；K线 40–600 根。</div>' +
      '<div class="card-note note-top">K线根数</div>' +
      '<div class="quick-chips">' + BT_BAR_OPTIONS.map(function (n) { return chip('bt-set-bars', 'v', n, Number(d.barsCount) === n, n + ' 根'); }).join('') + '</div>' +
      '<div class="card-note note-top">费用模型</div>' +
      '<div class="quick-chips">' + BT_FEE_MODES.map(function (m) { return chip('bt-set-fee-mode', 'v', m[0], (d.feeMode === 'fund' ? 'fund' : 'simple') === m[0], m[1]); }).join('') + '</div>' +
      (d.feeMode === 'fund'
        ? '<div class="card-note note-top">场外基金申赎费率（%）</div>' +
          '<div class="form-grid">' +
            '<div class="form-field"><label class="form-label" for="bt-buyFeePct">申购费率</label><input class="form-input bt-fee-field" id="bt-buyFeePct" data-bt-field="buyFeePct" inputmode="decimal" value="' + Q.esc(String(d.buyFeePct)) + '"></div>' +
            '<div class="form-field"><label class="form-label" for="bt-redeemLt7">赎回 &lt;7 天</label><input class="form-input bt-fee-field" id="bt-redeemLt7" data-bt-field="redeemLt7" inputmode="decimal" value="' + Q.esc(String(d.redeemLt7)) + '"></div>' +
            '<div class="form-field"><label class="form-label" for="bt-redeemLt30">赎回 7–30 天</label><input class="form-input bt-fee-field" id="bt-redeemLt30" data-bt-field="redeemLt30" inputmode="decimal" value="' + Q.esc(String(d.redeemLt30)) + '"></div>' +
            '<div class="form-field"><label class="form-label" for="bt-redeemLt180">赎回 30–180 天</label><input class="form-input bt-fee-field" id="bt-redeemLt180" data-bt-field="redeemLt180" inputmode="decimal" value="' + Q.esc(String(d.redeemLt180)) + '"></div>' +
            '<div class="form-field"><label class="form-label" for="bt-redeemGe180">赎回 ≥180 天</label><input class="form-input bt-fee-field" id="bt-redeemGe180" data-bt-field="redeemGe180" inputmode="decimal" value="' + Q.esc(String(d.redeemGe180)) + '"></div>' +
          '</div>' +
          '<div class="card-note note-top">申购外扣；赎回按持有自然天数分档，&lt;7 天默认 1.5%。</div>'
        : '<div class="card-note note-top">双边固定费率</div>' +
          '<div class="quick-chips">' + BT_FEE_OPTIONS.map(function (v) { return chip('bt-set-fee', 'v', v, Math.abs(Number(d.feePct) - v) < 1e-9, btFeeLabel(v)); }).join('') + '</div>') +
      '<div class="card-note note-top">样本切分（前段样本内 / 后段样本外）</div>' +
      '<div class="quick-chips">' + BT_SPLIT_OPTIONS.map(function (v) { return chip('bt-set-split', 'v', v, Number(d.splitPct) === v, v + ' / ' + (100 - v)); }).join('') + '</div>' +
      '<div class="card-note note-top">参数固定不寻优 · 历史回测不代表未来。</div></section>';
    html += '<div class="sheet-actions sticky-actions"><button class="btn btn-ghost" data-action="close-sheet">取消</button>' +
      '<button class="btn btn-primary" data-action="bt-apply"' + (canRun ? '' : ' disabled') + '>保存并回测</button></div>';
    return { title: '自定义回测', sub: '任意标的 · 历史长度 · 手续费 · 样本切分', html: html };
  }

  function renderFeeCalcSheet(sh) {
    const F = state.feeCalc || Object.assign({}, FEE_CALC_DEFAULT, { result: null });
    const r = F.result;
    const kind = F.kind === 'etf' ? 'etf' : 'stock';
    const side = F.side === 'sell' ? 'sell' : 'buy';
    function inp(id, label, val, hint) {
      return '<div class="form-field"><label class="form-label" for="' + id + '">' + label + '</label><input class="form-input" id="' + id + '" inputmode="decimal" value="' + Q.esc(String(val)) + '">' + (hint ? '<div class="form-hint">' + hint + '</div>' : '') + '</div>';
    }
    let html = '<section class="card"><div class="card-title-row"><h3 class="card-title">交易参数</h3><span class="card-note">A股 / 场内ETF</span></div>' +
      '<div class="form-grid">' +
        '<div class="form-field"><label class="form-label" for="fee-kind">证券类型</label><select class="form-input" id="fee-kind"><option value="stock"' + (kind === 'stock' ? ' selected' : '') + '>股票（A股）</option><option value="etf"' + (kind === 'etf' ? ' selected' : '') + '>场内 ETF</option></select></div>' +
        '<div class="form-field"><label class="form-label" for="fee-side">交易方向</label><select class="form-input" id="fee-side"><option value="buy"' + (side === 'buy' ? ' selected' : '') + '>买入</option><option value="sell"' + (side === 'sell' ? ' selected' : '') + '>卖出</option></select></div>' +
        inp('fee-amount', '成交金额（元）', F.amount) +
        inp('fee-commission', '佣金率（%）', F.commissionPct, '') +
        inp('fee-min', '最低佣金（元）', F.minCommission, '') +
        inp('fee-transfer', '过户费率（%）', F.transferPct, '') +
        inp('fee-stamp', '印花税率（%）', F.stampPct, '') +
      '</div>' +
      '<div class="card-note note-top">ETF 免过户费和印花税；实际以券商回单为准。</div>' +
      '<div class="sheet-actions"><button class="btn btn-primary" data-action="fee-calc-run">计算费用</button></div></section>';
    if (r && r.ok) {
      const isSell = r.side === 'sell';
      const kindLabel = r.kind === 'etf' ? '场内 ETF' : '股票';
      html += '<section class="card"><div class="card-title-row"><h3 class="card-title">估算结果</h3><span class="pill small ' + (r.ratePct >= 0.5 ? 'warn' : 'pass') + '">' + Q.esc(kindLabel + ' · ' + (isSell ? '卖出' : '买入')) + '</span></div>' +
        '<div class="mini-stats">' +
          '<div class="mini-stat"><div class="k"><span>总费用</span></div><div class="v">' + Q.fmtMoney(r.total) + '</div><div class="s">占成交额 ' + r.ratePct.toFixed(2) + '%</div></div>' +
          '<div class="mini-stat"><div class="k"><span>' + (isSell ? '卖出实得' : '买入需支付') + '</span></div><div class="v">' + Q.fmtMoney(r.net) + '</div><div class="s">成交金额 ' + Q.fmtMoney(r.amount) + '</div></div>' +
        '</div>' +
        '<div class="setting-row note-top"><div class="setting-main"><div class="setting-title">佣金</div><div class="setting-desc">' + r.commissionPct + '% / 最低 ' + Q.fmtMoney(r.minCommission) + '</div></div><b>' + Q.fmtMoney(r.commission) + '</b></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">过户费</div><div class="setting-desc">' + (r.kind === 'etf' ? '不收取' : r.transferPct + '% · 双向') + '</div></div><b>' + Q.fmtMoney(r.transfer) + '</b></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">印花税</div><div class="setting-desc">' + (r.kind === 'etf' ? '免征' : (isSell ? '卖出 ' + r.stampPct + '%' : '买入不收取')) + '</div></div><b>' + Q.fmtMoney(r.stamp) + '</b></div>' +
        '<div class="card-note note-top">' + (r.total > 0 && r.ratePct >= 1 ? '小额成交受最低佣金影响明显，可合并笔数。' : '') + '</div></section>';
    }
    return { title: '场内交易费用估算', sub: '股票 / 场内 ETF · 佣金 · 过户费 · 印花税', html: html };
  }

  // ---------------- 独立定投计划 ----------------
  function dcaPad2(n) { return (n < 10 ? '0' : '') + n; }
  function dcaDueInfo(p, now) {
    now = now || Q.beijingNow();
    const today = L.todayStr(now);
    const start = String(p.startDate || today);
    let y = now.getFullYear(), m = now.getMonth();
    function periodOf(yy, mm) {
      const last = new Date(yy, mm + 1, 0).getDate();
      const day = Math.min(Math.max(1, p.day || 1), last);
      return yy + '-' + dcaPad2(mm + 1) + '-' + dcaPad2(day);
    }
    let due = periodOf(y, m), guard = 0;
    while (due < start && guard++ < 36) { m++; if (m > 11) { m = 0; y++; } due = periodOf(y, m); }
    const runs = ((state.data.plan && state.data.plan.dcaRuns) || []).filter(function (x) { return x && x.planId === p.id; });
    guard = 0;
    while (runs.some(function (x) { return String(x.period) === due.slice(0, 7); }) && guard++ < 36) { m++; if (m > 11) { m = 0; y++; } due = periodOf(y, m); }
    const d0 = Q.parseDateOnly(due), t0 = Q.parseDateOnly(today);
    const days = d0 && t0 ? Math.round((d0.getTime() - t0.getTime()) / 86400000) : 0;
    return { period: due.slice(0, 7), dueDate: due, daysUntil: days, isDue: days <= 0, overdue: days < 0 };
  }
  function dcaTotals(p) {
    const runs = ((state.data.plan && state.data.plan.dcaRuns) || []).filter(function (x) { return x && x.planId === p.id; });
    let invested = 0, shares = 0, knownShares = 0;
    runs.forEach(function (x) { invested += Q.num(x.amount) || 0; shares += Q.num(x.shares) || 0; if (Q.num(x.nav) > 0) knownShares++; });
    const h = ((state.data.config && state.data.config.holdings) || []).filter(function (x) { return x && x.code === p.code; })[0];
    let estProfit = 0, hasProfit = false;
    if (h && invested > 0) {
      const cost = (Q.num(h.amount) || 0) - (Q.num(h.holdingProfit) || 0);
      if (cost > 0.01) { estProfit = (Q.num(h.holdingProfit) || 0) * invested / cost; hasProfit = true; }
    }
    return { runs: runs.length, invested: invested, shares: shares, knownShares: knownShares, estProfit: estProfit, hasProfit: hasProfit };
  }
  function renderDcaSheet(sh) {
    const plan = state.data.plan || {};
    const plans = plan.dcaPlans || [];
    const holdings = (state.data.config && state.data.config.holdings) || [];
    const now = Q.beijingNow();
    const edit = sh.editId ? plans.filter(function (x) { return x.id === sh.editId; })[0] : null;
    const cards = plans.length ? plans.map(function (p) {
      const info = dcaDueInfo(p, now);
      const tot = dcaTotals(p);
      const h = holdings.filter(function (x) { return x.code === p.code; })[0];
      const status = !p.enabled ? '<span class="pill neutral">已暂停</span>' : (info.isDue ? '<span class="pill accent">' + (info.overdue ? '已过扣款日' : '今日待扣款') + '</span>' : '<span class="pill info">下次 ' + Q.esc(info.dueDate) + '</span>');
      const ann = h && h.annNote ? '<div class="card-note">公告：' + Q.esc(h.annNote) + '</div>' : '';
      return '<section class="card"><div class="card-title-row"><h3 class="card-title">' + Q.esc(p.name) + ' <span class="row-code">' + Q.esc(p.code) + '</span></h3>' + status + '</div>' +
        '<div class="mini-stats">' +
          '<div class="mini-stat"><div class="k"><span>每期</span></div><div class="v">' + Q.fmtMoney(p.amount) + '</div><div class="s">每月 ' + p.day + ' 日</div></div>' +
          '<div class="mini-stat"><div class="k"><span>累计投入</span></div><div class="v">' + Q.fmtMoney(tot.invested) + '</div><div class="s">' + tot.runs + ' 期</div></div>' +
          '<div class="mini-stat"><div class="k"><span>累计份额</span></div><div class="v">' + (tot.knownShares ? Q.fmtFixed(tot.shares, 2) : '—') + '</div><div class="s">' + (tot.knownShares ? '已录净值 ' + tot.knownShares + ' 期' : '记一期时填净值可得') + '</div></div>' +
          '<div class="mini-stat"><div class="k"><span>收益估算</span></div><div class="v">' + (tot.hasProfit ? Q.fmtSignedMoney(tot.estProfit) : '—') + '</div><div class="s">按当前持仓收益率折算</div></div>' +
        '</div>' + ann +
        '<div class="card-note">扣款日 ' + Q.esc(info.dueDate) + ' · 起始 ' + Q.esc(p.startDate) + (p.note ? ' · ' + Q.esc(p.note) : '') + '</div>' +
        '<div class="form-field note-top"><input class="form-input" id="dca-nav-' + Q.esc(p.id) + '" inputmode="decimal" placeholder="确认净值（选填，有净值才累计份额）" aria-label="确认净值"></div>' +
        '<div class="sheet-actions"><button class="btn btn-soft btn-sm" data-action="dca-record" data-id="' + Q.esc(p.id) + '"' + (p.enabled ? '' : ' disabled') + '>记一期</button>' +
          '<button class="btn btn-ghost btn-sm" data-action="dca-edit" data-id="' + Q.esc(p.id) + '">编辑</button>' +
          '<button class="btn btn-ghost btn-sm" data-action="dca-toggle" data-id="' + Q.esc(p.id) + '">' + (p.enabled ? '暂停' : '启用') + '</button>' +
          '<button class="btn btn-ghost btn-sm" data-action="dca-del" data-id="' + Q.esc(p.id) + '">删除</button></div>' +
      '</section>';
    }).join('') : '<section class="card"><div class="empty-state">暂无定投计划<br><span class="faint">在下方选择持仓，设置扣款日与每期金额</span></div></section>';
    const opts = holdings.map(function (h) { return '<option value="' + Q.esc(h.code) + '"' + ((edit && edit.code === h.code) ? ' selected' : '') + '>' + Q.esc(h.name) + ' · ' + Q.esc(h.code) + '</option>'; }).join('');
    const form = '<section class="card"><div class="card-title-row"><h3 class="card-title">' + (edit ? '编辑定投计划' : '新增定投计划') + '</h3><span class="card-note">独立于操作单</span></div>' +
      '<div class="form-grid">' +
        '<div class="form-field"><label class="form-label" for="dca-code">持仓基金</label><select class="form-input" id="dca-code">' + (opts || '<option value="">暂无持仓</option>') + '</select></div>' +
        fld('每期金额（元）', 'dca-amount', edit ? edit.amount : '', 'inputmode="decimal" placeholder="如 500"') +
        fld('每月扣款日（1–28）', 'dca-day', edit ? edit.day : 1, 'inputmode="numeric" placeholder="1–28"') +
        fld('起始日期', 'dca-start', edit ? edit.startDate : L.todayStr(), 'placeholder="YYYY-MM-DD"') +
        fld('备注（可选）', 'dca-note', edit ? (edit.note || '') : '', 'placeholder="如 工资日定投"') +
      '</div><div class="form-hint">扣款日遇周末/节假日按平台规则处理；到扣款日手动「记一期」写入已确认买入流水。</div>' +
      '<div class="sheet-actions"><button class="btn btn-ghost" data-action="dca-cancel-edit">' + (edit ? '取消编辑' : '清空') + '</button><button class="btn btn-primary" data-action="dca-save" data-id="' + Q.esc(edit ? edit.id : '') + '">' + (edit ? '保存修改' : '添加计划') + '</button></div></section>';
    return { title: '定投计划', sub: '每月扣款 · 累计投入 · 份额与收益估算', html: '<div class="stack">' + cards + form + '</div>' };
  }
  function saveDcaPlan(el) {
    const plan = state.data.plan;
    if (!Array.isArray(plan.dcaPlans)) plan.dcaPlans = [];
    if (!Array.isArray(plan.dcaRuns)) plan.dcaRuns = [];
    const editId = el.getAttribute('data-id') || '';
    const code = strVal('dca-code');
    if (!/^\d{6}$/.test(code)) throw new Error('请先选择一只持仓基金');
    const h = (state.data.config.holdings || []).filter(function (x) { return x.code === code; })[0];
    const name = h ? h.name : code;
    const amount = numVal('dca-amount', '每期金额', { min: 0.01 });
    const day = numVal('dca-day', '扣款日', { min: 1, max: 28, int: true });
    const startDate = strVal('dca-start') || L.todayStr();
    if (!/^\d{4}-\d{2}-\d{2}$/.test(startDate)) throw new Error('起始日期格式需为 YYYY-MM-DD');
    const note = strVal('dca-note');
    pushRollback('保存定投计划 ' + name);
    if (editId) {
      const p = plan.dcaPlans.filter(function (x) { return x.id === editId; })[0];
      if (!p) throw new Error('定投计划不存在');
      p.code = code; p.name = name; p.amount = Q.round2(amount); p.day = day; p.startDate = startDate; p.note = note;
    } else {
      plan.dcaPlans.push({ id: L.uid('dca'), code: code, name: name, amount: Q.round2(amount), day: day, startDate: startDate, note: note, enabled: true, createdAt: Date.now() });
    }
    plan.isDefault = false;
    savePlanCfg(); rebaseSnapshot(); recomputePlan();
    state.sheet = { type: 'dca' };
    renderAll(false); renderSheet();
    toast(editId ? '定投计划已更新' : '已添加定投计划：' + name);
  }
  function recordDcaRun(id, el) {
    const plan = state.data.plan || {};
    const p = (plan.dcaPlans || []).filter(function (x) { return x.id === id; })[0];
    if (!p) throw new Error('定投计划不存在');
    if (!p.enabled) throw new Error('计划已暂停，请先启用');
    const info = dcaDueInfo(p, Q.beijingNow());
    if (!info.isDue) throw new Error('未到扣款日（' + info.dueDate + '），届时再记一期');
    const h = (state.data.config.holdings || []).filter(function (x) { return x.code === p.code; })[0];
    if (!h) throw new Error('持仓中未找到该基金，请先添加持仓');
    if (h.exchangeTraded) throw new Error('场内基金不适用场外定投记录');
    if (h.purchasePaused) throw new Error('该基金已暂停申购（以基金公告为准），本次不记账');
    if (Q.num(h.maxDailyBuy) > 0 && p.amount > Q.num(h.maxDailyBuy) + 0.005) throw new Error('每期 ' + p.amount.toFixed(2) + ' 超过单日限购 ¥' + Q.num(h.maxDailyBuy).toFixed(2) + '，请调整金额或分笔');
    const navEl = document.getElementById('dca-nav-' + id);
    const nav = navEl && navEl.value.trim() !== '' ? Number(navEl.value) : 0;
    if (navEl && navEl.value.trim() !== '' && (!isFinite(nav) || nav <= 0)) throw new Error('确认净值需为大于 0 的数字，或留空');
    const today = L.todayStr();
    const pf = state.data.portfolio;
    if (!Array.isArray(pf.trades)) pf.trades = [];
    const tradeId = L.uid('tr');
    const fee = Q.round2(Q.buyFeeAmount(h, p.amount));
    const confirmDate = Q.dateStr(Q.estimateConfirmDate(h, Q.beijingNow()));
    const runId = L.uid('dcar');
    pf.trades.push({
      id: tradeId, date: today, code: p.code, type: 'buy', amount: Q.round2(p.amount), profit: 0,
      note: '定投 ' + p.name + ' ' + info.period, createdAt: Date.now(), confirmDate: confirmDate,
      status: 'confirmed', fee: fee, dcaPlanId: p.id, dcaPeriod: info.period
    });
    if (!Array.isArray(plan.dcaRuns)) plan.dcaRuns = [];
    plan.dcaRuns.push({ id: runId, planId: p.id, period: info.period, date: today, amount: Q.round2(p.amount), nav: nav > 0 ? nav : 0, shares: nav > 0 ? Q.round2(Math.max(0, p.amount - fee) / nav * 10000) / 10000 : 0, tradeId: tradeId, note: '定投扣款' });
    L.recalculate(state.data); saveAllData(); rebaseSnapshot(); recomputePlan();
    renderAll(false); renderSheet();
    toast('已记定投 ' + info.period + '：' + Q.fmtMoney(p.amount) + (fee > 0 ? '（申购费约 ¥' + fee.toFixed(2) + '）' : ''));
  }

  // ---------------- 基金公告刷新 / 存量费率补全 ----------------
  async function refreshAnnouncements(showResult) {
    if (state.annBusy) { if (showResult) toast('正在刷新公告，请稍候'); return; }
    const pf = state.data.portfolio || {};
    const funds = (pf.funds || []).filter(function (f) { return f && /^\d{6}$/.test(String(f.code || '')) && !f.exchangeTraded; });
    if (!funds.length) { state.annMsg = '暂无场外基金'; if (showResult) { toast('暂无场外基金'); renderAll(false); if (state.sheet) renderSheet(); } return; }
    state.annBusy = true; state.annMsg = '正在读取公告 0/' + funds.length;
    if (showResult) { renderAll(false); if (state.sheet) renderSheet(); }
    let done = 0, ok = 0, fail = 0;
    await Promise.all(funds.map(async function (f) {
      try {
        const r = await Q.fetchFundAnnouncementState(f);
        if (r && r.ok) { Q.applyFundAnnouncement(f, r, Q.beijingNow()); ok++; } else fail++;
      } catch (e) { fail++; }
      done++; state.annMsg = '正在读取公告 ' + done + '/' + funds.length;
    }));
    if (ok > 0) {
      L.recalculate(state.data); saveAllData(); rebaseSnapshot(); recomputePlan();
    }
    state.annBusy = false;
    state.annMsg = '已更新 ' + ok + ' 只' + (fail ? '，失败 ' + fail + ' 只' : '') + ' · ' + Q.timeStr(Q.beijingNow());
    // 后台刷新（启动时自动）不改写已打开的表单，避免覆盖用户正在输入的内容；结果在下次渲染或手动刷新时显示。
    renderAll(false); if (showResult && state.sheet) renderSheet();
    if (showResult) toast(state.annMsg);
  }
  function maybeRefreshAnnouncements() {
    if (state.annAutoTried || state.annBusy) return;
    state.annAutoTried = true;
    const funds = ((state.data.portfolio && state.data.portfolio.funds) || []).filter(function (f) { return f && /^\d{6}$/.test(String(f.code || '')) && !f.exchangeTraded; });
    if (!funds.length) return;
    const now = Date.now();
    const stale = funds.some(function (f) {
      const t = f.annUpdatedAt ? Date.parse(String(f.annUpdatedAt).replace(' ', 'T')) : 0;
      return !t || !isFinite(t) || now - t > 12 * 3600 * 1000;
    });
    if (stale) refreshAnnouncements(false);
  }
  function autoFillAllFees() {
    const pf = state.data.portfolio || {};
    let n = 0;
    (pf.funds || []).forEach(function (f) { if (f && Q.autoFillFundFees(f)) n++; });
    if (n > 0) {
      L.recalculate(state.data); saveAllData(); rebaseSnapshot(); recomputePlan();
    }
    renderAll(false); if (state.sheet) renderSheet();
    toast(n > 0 ? '已按基金类型补全 ' + n + ' 只基金默认费率（以合同为准）' : '存量基金费率均已配置');
  }

  function renderExtraSheet(sh) {
    if (sh.type === 'onboarding') return renderOnboardingSheet(sh);
    if (sh.type === 'research-pool') return renderResearchPoolSheet(sh);
    if (sh.type === 'backtest-config') return renderBacktestConfigSheet(sh);
    if (sh.type === 'holding-form') return renderHoldingForm(sh);
    if (sh.type === 'trade-form') return renderTradeForm(sh);
    if (sh.type === 'plan-settings') return renderPlanSettingsForm(sh);
    if (sh.type === 'order-exec') return renderOrderExecForm(sh);
    if (sh.type === 'order-log') return renderOrderLogSheet(sh);
    if (sh.type === 'fee-calc') return renderFeeCalcSheet(sh);
    if (sh.type === 'dca') return renderDcaSheet(sh);
    if (sh.type === 'sync' && typeof renderSyncSheet === 'function') return renderSyncSheet(sh);
    return null;
  }

  // ---------------- actions ----------------
  function openSheet(sh) { state.sheetSeq++; state.sheet = sh; renderSheet(); }
  async function toggleWatch(item) {
    const list = state.data.watchlist || [];
    const idx = list.findIndex(function (x) { return x.market === item.market && String(x.code).toUpperCase() === String(item.code).toUpperCase(); });
    if (idx >= 0) {
      list.splice(idx, 1);
      state.data.watchlist = list;
      saveWatchlist();
      toast('已移出自选');
    } else {
      list.push({ code: item.code, name: item.name || item.code, market: item.market, kind: item.kind || 'stock', typeLabel: item.label || kindLabel(item.market, item.kind) });
      state.data.watchlist = list;
      saveWatchlist();
      toast('已加入自选');
    }
    fetchWatchQuotes();
    if (state.sheet) renderSheet();
    if (!state.sheet) renderAll(false);
    else if (state.tab === 'market') { state.pendingRender = true; }
  }
  function exportBackup() {
    const payload = {
      app: 'QuantPivot Android', format: 'qp-android-backup', version: APP_VERSION,
      exportedAt: new Date().toISOString(),
      config: state.data.config, portfolio: state.data.portfolio, plan: state.data.plan, watchlist: state.data.watchlist,
      researchPool: state.data.researchPool || [], researchSnapshot: state.data.researchSnapshot || null
    };
    const content = JSON.stringify(payload, null, 2);
    try {
      Bridge.exportBackup('QuantPivot-backup-' + Q.beijingDateStr() + '.json', content);
    } catch (e) {
      toast('无法调用系统导出：' + (e && e.message ? e.message : '未知错误'));
    }
  }
  global.__nativeExportResult = function (ok, msg) {
    toast(msg || (ok ? '已导出备份' : '导出失败'));
  };
  function importBackup() {
    try { Bridge.importBackup(); } catch (e) { toast('无法调用系统文件选择器'); }
  }
  global.__nativeImportResult = function (ok, payload) {
    if (!ok) { toast(payload || '已取消导入'); return; }
    try {
      const clean = String(payload == null ? '' : payload).replace(/^\uFEFF+/, '').trim();
      if (!clean) throw new Error('备份文件为空');
      const j = JSON.parse(clean);
      if (!j || typeof j !== 'object') throw new Error('不是有效 JSON 对象');
      if (!(j.config && Array.isArray(j.config.holdings))) throw new Error('备份缺少 config.holdings（请使用本应用导出的备份）');
      pushRollback('导入备份');
      const hasPortfolio = j.portfolio && Array.isArray(j.portfolio.funds);
      state.data.config = normalizeConfig(j.config);
      if (hasPortfolio) state.data.portfolio = normalizePortfolio(j.portfolio);
      if (j.plan) state.data.plan = normalizePlan(j.plan);
      if (Array.isArray(j.watchlist)) state.data.watchlist = normalizeWatchlist(j.watchlist);
      if (j.researchSnapshot && typeof j.researchSnapshot === 'object' && j.researchSnapshot.schemaVersion) {
        state.data.researchSnapshot = JSON.parse(JSON.stringify(j.researchSnapshot));
        writeLocalJson('research_snapshot.json', state.data.researchSnapshot);
      }
      if (!hasPortfolio) {
        // 兼容 P0 只读版备份：仅有 config.holdings，没有账本 → 自动迁移为期初快照
        state.data.portfolio = L.blankData().portfolio;
      }
      const impClean = L.sanitizeDemoData(state.data);
      L.ensureLedger(state.data);
      L.recalculate(state.data);
      state.data.researchPool = Array.isArray(j.researchPool) ? normalizeResearchPool(j.researchPool) : deriveResearchPool(state.data);
      if (impClean.removedCodes.length) state.data.researchPool = state.data.researchPool.filter(function (x) { return !impClean.removedCodes.some(function (c) { return x && String(x.code) === String(c); }); });
      saveAllData(); saveResearchPool();
      scrubCachesAfterDemoCleanup(impClean.removedCodes);
      applyTheme();
      rebaseSnapshot();
      recomputePlan();
      renderAll(false);
      fetchWatchQuotes();
      refresh();
      toast('备份已导入并重算账本，正在刷新行情');
    } catch (e) {
      toast('导入失败：' + (e && e.message ? e.message : '格式不正确'));
    }
  };
  function clearLedger() {
    closeSheet();
    pushRollback('清空账本');
    const keepSnap = state.data.researchSnapshot || null;
    state.data = L.blankData(); state.data.researchPool = []; state.data.researchSnapshot = keepSnap;
    saveAllData(); saveResearchPool(); saveResearchSnapshot(); applyTheme();
    if (state.snapshot) { rebaseSnapshot(); } else { state.snapshot = null; state.lastFetchAt = 0; }
    recomputePlan(); state.tab = 'holdings'; state.holdView = 'holdings'; renderAll(true);
    toast('账本已清空，可点「添加持仓」开始建账');
    refresh();
  }
  function copyPlan() {
    if (!state.planResult || !state.planResult.ok) { toast('暂无可复制的操作单'); return; }
    try { Bridge.copyText(buildPlanText(state.planResult)); }
    catch (e) { toast('复制失败'); }
  }
  global.__nativeCopyResult = function (ok) {
    if (ok) { if (!Q.IS_NATIVE) toast('已复制操作单'); }
    else toast('复制失败');
  };

  // ---- v1 账本 / 规则 / 订单状态动作 ----
  function refreshPlanAndView() {
    recomputePlan(); renderAll(false);
  }
  function saveNewHolding(el) {
    const isEdit = el.getAttribute('data-mode') === 'edit';
    const pf = state.data.portfolio;
    const plan = state.data.plan;
    const cfg = state.data.config;
    let code = isEdit ? String(el.getAttribute('data-code') || '') : strVal('hf-code');
    if (!/^\d{6}$/.test(code)) throw new Error('基金代码需为 6 位数字');
    const name = strVal('hf-name');
    if (!name) throw new Error('请填写基金名称');
    const group = strVal('hf-group') || '其他';
    const vt = strVal('hf-valtype') || 'etf';
    let etfCode = '', etfName = '', valuationBoard = '', valuationName = '', indexName = strVal('hf-index');
    if (vt === 'etf') {
      etfCode = strVal('hf-etfcode');
      if (!/^\d{6}$/.test(etfCode)) throw new Error('场内 ETF 映射需要 6 位代码（不知道可改选「不估值」）');
      etfName = strVal('hf-etfname');
    } else if (vt === 'board') {
      valuationBoard = el.getAttribute('data-board') || '';
      valuationName = strVal('hf-boardname') || '板块均值';
      if (!valuationBoard) throw new Error('旧版板块映射缺少板块键，请改选其他估值方式');
    }
    let proxyCode = strVal('hf-proxy');
    if (proxyCode && !/^\d{6}$/.test(proxyCode)) throw new Error('代理 K 线代码需为 6 位数字或留空');
    const proxyLabel = proxyCode ? ('代理 ' + proxyCode) : '';
    // 目标权重
    const twRaw = strVal('hf-target');
    let weight = null;
    if (twRaw !== '') {
      weight = Number(twRaw.replace(/[,，%\s]/g, ''));
      if (!isFinite(weight) || weight < 0 || weight > 100) throw new Error('目标权重需在 0–100 之间');
    }
    const strategy = strVal('hf-strategy');
    const chk = function (id) { const x = document.getElementById(id); return !!(x && x.checked); };
    const rateField = function (id, label) {
      const raw = strVal(id).replace(/[,，%\s]/g, '');
      if (raw === '') return -1;
      const v = Number(raw);
      if (!isFinite(v) || v < 0 || v > 100) throw new Error(label + ' 需为 0–100 的数字，或留空表示未配置');
      return v / 100;
    };
    const numField = function (id, label, def) {
      const raw = strVal(id).replace(/[,，\s]/g, '');
      if (raw === '') return def;
      const v = Number(raw);
      if (!isFinite(v) || v < 0) throw new Error(label + ' 需为非负数字');
      return v;
    };
    const fundType = strVal('hf-fundtype') || 'other';
    const shareClass = strVal('hf-shareclass') || '';
    const meta = {
      code: code, name: name, group: group, etfCode: etfCode, etfName: etfName, indexName: indexName,
      valuationType: vt, valuationBoard: valuationBoard, valuationName: valuationName,
      proxyCode: proxyCode, proxyLabel: proxyLabel,
      fundType: fundType, shareClass: shareClass,
      qdii: chk('hf-qdii') || fundType === 'qdii',
      buyFeeRate: rateField('hf-buyfee', '申购费率'),
      redeemLt7: rateField('hf-red7', '赎回费＜7天'),
      redeemLt30: rateField('hf-red30', '赎回费7–30天'),
      redeemLt180: rateField('hf-red180', '赎回费30–180天'),
      redeemGe180: rateField('hf-redge180', '赎回费≥180天'),
      minBuyAmount: numField('hf-minbuy', '最低申购', 0),
      maxDailyBuy: numField('hf-maxdaily', '单日限购', 0),
      minRedeemAmount: numField('hf-minredeem', '最低赎回', 0),
      lockDays: Math.round(numField('hf-lockdays', '锁定天数', 0)),
      confirmDays: Math.round(numField('hf-confirmdays', '确认T+N', 0)),
      purchasePaused: chk('hf-paused-buy'),
      redeemPaused: chk('hf-paused-sell'),
      exchangeTraded: chk('hf-exchangetraded') || fundType === 'etf',
      salesServiceRate: -1,
      feeAuto: false, annLimit: false, annApproxLimit: false
    };
    if (isEdit) {
      const f = pf.funds.filter(function (x) { return x.code === code; })[0];
      if (!f) throw new Error('账本中未找到该基金');
      pushRollback('编辑持仓 ' + name);
      Object.assign(f, meta, { lookthroughCode: f.lookthroughCode || '' });
      f.feeSourceNote = '';
      if (weight !== null) {
        const t = plan.targets.filter(function (x) { return x.code === code; })[0];
        if (t) { t.weight = weight; if (strategy) t.strategyType = strategy; else delete t.strategyType; }
        else { const nt = { code: code, weight: weight }; if (strategy) nt.strategyType = strategy; plan.targets.push(nt); }
      } else {
        const t = plan.targets.filter(function (x) { return x.code === code; })[0];
        if (t) { if (strategy) t.strategyType = strategy; else delete t.strategyType; }
      }
      L.recalculate(state.data); saveAllData(); rebaseSnapshot(); recomputePlan();
      closeSheet(); renderAll(false);
      toast('已保存 ' + name + ' 的资料与估值映射');
      refresh();
      return;
    }
    // 新增
    const amount = numVal('hf-amount', '持仓金额', { min: 0.01 });
    const profit = numVal('hf-profit', '持有收益', { optional: true, def: 0 });
    const yesterday = numVal('hf-yesterday', '昨日收益', { optional: true, def: 0 });
    const today = L.todayStr();
    pushRollback('添加持仓 ' + name);
    const existing = pf.funds.filter(function (x) { return x.code === code; })[0];
    if (existing) {
      // 已有档案（可能已清仓/归档）：更新资料，记买入 + 校准两笔流水
      Object.assign(existing, meta, { archived: false });
      if (!existing.addedDate) existing.addedDate = today;
      pf.trades.push({ id: L.uid('tr'), date: today, code: code, type: 'buy', amount: amount, profit: 0, note: '建仓买入', createdAt: Date.now() });
      pf.trades.push({ id: L.uid('tr'), date: today, code: code, type: 'calibrate', amount: amount, profit: profit, yesterdayPnl: yesterday, note: '建仓校准确认', createdAt: Date.now() + 1000 });
    } else {
      pf.funds.push(L.normalizeFund(Object.assign({}, meta, { archived: false, addedDate: today })));
      pf.openings.push({ code: code, amount: amount, holdingProfit: profit, yesterdayPnl: yesterday, date: today, note: '初始建仓', snapshot: false });
    }
    if (weight !== null) {
      const t = plan.targets.filter(function (x) { return x.code === code; })[0];
      if (t) { t.weight = weight; if (strategy) t.strategyType = strategy; else delete t.strategyType; }
      else { const nt = { code: code, weight: weight }; if (strategy) nt.strategyType = strategy; plan.targets.push(nt); }
    }
    L.recalculate(state.data); saveAllData(); rebaseSnapshot(); recomputePlan();
    closeSheet(); renderAll(false);
    toast('已添加 ' + name + '，账本已重算');
    refresh();
  }
  function saveTrade(el) {
    const mode = el.getAttribute('data-mode');
    const pf = state.data.portfolio;
    const cfg = state.data.config;
    let code = el.getAttribute('data-code') || '';
    if (!code) code = strVal('trade-code');
    const h = (cfg.holdings || []).filter(function (x) { return x.code === code; })[0];
    if (!h) throw new Error('请选择一只持仓基金');
    const date = strVal('trade-date') || L.todayStr();
    if (!/^\d{4}-\d{2}-\d{2}$/.test(date)) throw new Error('日期格式应为 YYYY-MM-DD');
    if (date > L.todayStr()) throw new Error('交易日期不能晚于今天');
    const amount = numVal('trade-amount', mode === 'calibrate' ? '校准后持仓金额' : (mode === 'cashDividend' ? '现金分红金额' : '金额'), mode === 'calibrate' ? { min: 0 } : { min: 0.01 });
    const feeRecordable = mode === 'buy' || mode === 'sell' || mode === 'dividend' || mode === 'cashDividend';
    let tradeFee = 0;
    if (feeRecordable) {
      tradeFee = numVal('trade-fee', '交易费用', { optional: true, def: 0 });
      if (tradeFee < 0 || tradeFee > amount + 0.005) throw new Error('交易费用不能小于 0，也不能大于交易金额');
      tradeFee = Q.round2(tradeFee);
    }
    const outReserved = pendingOutReserved(code);
    const outAvail = Math.max(0, Q.num(h.amount) - outReserved);
    const outMsg = '（当前持仓 ' + Q.fmtMoney(Q.num(h.amount)) + (outReserved > 0.005 ? '，待确认卖出占用 ' + Q.fmtMoney(outReserved) + '，可用 ' + Q.fmtMoney(outAvail) : '') + '）';
    if (mode === 'sell' && amount > outAvail + 0.005) throw new Error('卖出金额不能超过可用持仓 ' + Q.fmtMoney(outAvail) + outMsg);
    if (mode === 'cashDividend' && amount > outAvail + 0.005) throw new Error('现金分红金额不能超过可用持仓 ' + Q.fmtMoney(outAvail) + outMsg);
    const note = strVal('trade-note');
    const confirmRaw = strVal('trade-confirm');
    const confirmDate = /^\d{4}-\d{2}-\d{2}$/.test(confirmRaw) ? confirmRaw : Q.dateStr(Q.estimateConfirmDate(h, new Date(date + 'T00:00:00')));
    if (mode !== 'calibrate' && confirmDate < date) throw new Error('确认日期不能早于申请日期');
    const statusRaw = strVal('trade-status');
    const status = statusRaw === 'pending' ? 'pending' : (statusRaw === 'failed' ? 'failed' : 'confirmed');
    if (mode === 'convert') {
      const toCode = strVal('trade-to-code');
      const toH = (cfg.holdings || []).filter(function (x) { return x.code === toCode && x.code !== code; })[0];
      if (!toH) throw new Error('请选择转入基金（不能与转出基金相同）');
      const toAmount = numVal('trade-to-amount', '转入金额', { min: 0.01 });
      if (amount > outAvail + 0.005) throw new Error('转出金额不能超过可用持仓 ' + Q.fmtMoney(outAvail) + outMsg);
      const baseNote = note ? '；' + note : '';
      const outTr = { id: L.uid('tr'), date: date, code: code, type: 'sell', amount: Q.round2(amount), profit: 0, note: '转换转出→' + toH.name + ' ' + toH.code + baseNote, createdAt: Date.now(), confirmDate: confirmDate, status: status, fee: Q.round2(Math.max(0, amount - toAmount)) };
      const inTr = { id: L.uid('tr'), date: date, code: toH.code, type: 'buy', amount: Q.round2(toAmount), profit: 0, note: '转换转入←' + h.name + ' ' + h.code + baseNote, createdAt: Date.now() + 1, confirmDate: confirmDate, status: status, fee: 0 };
      pushRollback('基金转换 ' + h.name + ' → ' + toH.name);
      pf.trades.push(outTr, inTr);
      L.recalculate(state.data); saveAllData(); rebaseSnapshot(); recomputePlan();
      closeSheet(); renderAll(false);
      toast(status === 'pending' ? '基金转换已记为待确认（两笔联动流水）' : (status === 'failed' ? '基金转换已记为失败（两笔联动流水，均不计入持仓）' : '基金转换已入账：转出卖出 + 转入买入'));
      return;
    }
    const tr = { id: L.uid('tr'), date: date, code: code, type: mode, amount: Q.round2(amount), profit: 0, note: note, createdAt: Date.now(), confirmDate: confirmDate, status: status, fee: mode === 'calibrate' ? 0 : tradeFee };
    if (mode === 'calibrate') {
      tr.profit = numVal('trade-profit', '校准后持有收益', { optional: true, def: 0 });
      tr.yesterdayPnl = numVal('trade-yesterday', '校准后昨日收益', { optional: true, def: 0 });
    }
    pushRollback(tradeTypeLabel(mode) + ' ' + h.name);
    pf.trades.push(tr);
    L.recalculate(state.data); saveAllData(); rebaseSnapshot(); recomputePlan();
    closeSheet(); renderAll(false);
    toast(status === 'pending' ? (tradeTypeLabel(mode) + '已记为待确认，尚未计入持仓') : (status === 'failed' ? (tradeTypeLabel(mode) + '已记为失败，不计入持仓') : (tradeTypeLabel(mode) + '已记入账本，持仓与操作单已重算')));
  }
  function setTradeStatus(id, nextStatus) {
    const pf = state.data.portfolio;
    const tr = (pf.trades || []).filter(function (t) { return t.id === id; })[0];
    if (!tr) { toast('流水不存在'); return; }
    const cur = String(tr.status || 'confirmed').trim().toLowerCase();
    const f = pf.funds.filter(function (x) { return x.code === tr.code; })[0];
    if (nextStatus === 'pending' && cur === 'failed') {
      pushRollback('重新提交 ' + (f ? f.name : tr.code));
      tr.status = 'pending';
      L.recalculate(state.data); saveAllData(); rebaseSnapshot(); recomputePlan();
      renderAll(false);
      toast('已重新提交为待确认，请核对后确认入账或撤单');
      return;
    }
    if (cur !== 'pending') { toast('只有待确认或失败流水可以执行该操作'); return; }
    if (nextStatus === 'failed') {
      pushRollback('标记失败 ' + (f ? f.name : tr.code));
      tr.status = 'failed';
      L.recalculate(state.data); saveAllData(); rebaseSnapshot(); recomputePlan();
      renderAll(false);
      toast('已标记失败：该笔不计入持仓，可重新提交或删除');
      return;
    }
    if (nextStatus === 'confirmed') {
      if (tr.type === 'sell' || tr.type === 'cashDividend') {
        const h = (state.data.config.holdings || []).filter(function (x) { return x.code === tr.code; })[0];
        const held = h ? Q.num(h.amount) : 0;
        if (Q.num(tr.amount) > held + 0.005) { toast('该笔金额超过当前可用持仓 ¥' + Q.fmtMoney(held) + '，请先核对其他流水或编辑金额'); return; }
      }
      pushRollback('确认入账 ' + (f ? f.name : tr.code));
      tr.status = 'confirmed';
      if (!tr.confirmDate && f) tr.confirmDate = Q.dateStr(Q.estimateConfirmDate(f, new Date(String(tr.date || '') + 'T00:00:00')));
      L.recalculate(state.data); saveAllData(); rebaseSnapshot(); recomputePlan();
      renderAll(false);
      toast('已确认入账，持仓与操作单已重算');
      return;
    }
    if (nextStatus === 'cancelled') {
      pushRollback('撤单 ' + (f ? f.name : tr.code));
      tr.status = 'cancelled';
      L.recalculate(state.data); saveAllData(); rebaseSnapshot(); recomputePlan();
      renderAll(false);
      toast('已撤单：该笔不计入持仓，记录仍保留');
      return;
    }
  }
  function deleteTrade(id) {
    const pf = state.data.portfolio;
    const idx = (pf.trades || []).findIndex(function (t) { return t.id === id; });
    if (idx < 0) { toast('流水不存在'); closeSheet(); return; }
    const tr = pf.trades[idx];
    const f = pf.funds.filter(function (x) { return x.code === tr.code; })[0];
    pushRollback('删除流水 ' + (f ? f.name : tr.code));
    pf.trades.splice(idx, 1);
    L.recalculate(state.data); saveAllData(); rebaseSnapshot(); recomputePlan();
    closeSheet(); renderAll(false);
    toast('流水已删除，持仓已重算');
  }
  function readPlanWeightsFromDom() {
    const out = [];
    const inputs = document.querySelectorAll('[data-target-weight]');
    for (let i = 0; i < inputs.length; i++) {
      const code = inputs[i].getAttribute('data-code');
      const raw = String(inputs[i].value || '').trim().replace(/[,，%\s]/g, '');
      const w = raw === '' ? 0 : Number(raw);
      if (!isFinite(w) || w < 0) throw new Error('目标权重需为非负数字');
      const sel = document.querySelector('[data-target-strategy][data-code="' + code + '"]');
      out.push({ code: code, weight: w, strategyType: sel ? sel.value : '' });
    }
    return out;
  }
  function updatePlanWeightSum() {
    const el = $('plan-weight-sum'); if (!el) return;
    let sum = 0, bad = false;
    const inputs = document.querySelectorAll('[data-target-weight]');
    for (let i = 0; i < inputs.length; i++) {
      const raw = String(inputs[i].value || '').trim().replace(/[,，%\s]/g, '');
      if (raw === '') continue;
      const w = Number(raw); if (!isFinite(w) || w < 0) { bad = true; continue; }
      sum += w;
    }
    const modeSel = document.getElementById('plan-cashmode');
    const autoMode = !!(modeSel && modeSel.value === 'auto');
    el.textContent = (autoMode ? '手工合计 ' : '合计 ') + (bad ? '—' : sum.toFixed(2) + '%');
    el.className = 'weight-sum ' + (bad || (!autoMode && Math.abs(sum - 100) > 0.05) ? 'warn' : 'ok');
  }
  function applyPlanWeightQuick(kind) {
    const inputs = Array.prototype.slice.call(document.querySelectorAll('[data-target-weight]'));
    if (!inputs.length) return;
    const n = inputs.length;
    let weights = [];
    if (kind === 'equal') {
      weights = inputs.map(function (_, i) { return i === n - 1 ? 0 : Q.round2(100 / n); });
      weights[n - 1] = Q.round2(100 - weights.slice(0, n - 1).reduce(function (a, b) { return a + b; }, 0));
    } else if (kind === 'normalize') {
      let cur = inputs.map(function (inp) { const w = Number(String(inp.value || '').replace(/[,，%\s]/g, '')); return isFinite(w) && w > 0 ? w : 0; });
      let s = cur.reduce(function (a, b) { return a + b; }, 0);
      if (s <= 0) { applyPlanWeightQuick('equal'); return; }
      weights = cur.map(function (w, i) { return i === n - 1 ? 0 : Q.round2(w / s * 100); });
      weights[n - 1] = Q.round2(100 - weights.slice(0, n - 1).reduce(function (a, b) { return a + b; }, 0));
    } else if (kind === 'market') {
      const holdings = state.data.config.holdings || [];
      const amt = {};
      let total = 0;
      holdings.forEach(function (h) { amt[h.code] = Q.num(h.amount) || 0; total += amt[h.code]; });
      const codes = inputs.map(function (inp) { return inp.getAttribute('data-code'); });
      if (total <= 0) { applyPlanWeightQuick('equal'); return; }
      weights = codes.map(function (c, i) { return i === n - 1 ? 0 : Q.round2((amt[c] || 0) / total * 100); });
      weights[n - 1] = Q.round2(100 - weights.slice(0, n - 1).reduce(function (a, b) { return a + b; }, 0));
    }
    inputs.forEach(function (inp, i) { inp.value = String(weights[i]); });
    updatePlanWeightSum();
  }
  function savePlanSettings() {
    const plan = state.data.plan;
    const holdings = state.data.config.holdings || [];
    const cash = numVal('plan-cash', '可用现金', { min: 0 });
    const minCash = numVal('plan-mincash', '最低保留现金', { min: 0 });
    // 规则 v4：最低保留现金是硬底线，允许高于当前可用现金（缺口会优先留作目标现金）
    const cashMode = (strVal('plan-cashmode') === 'auto') ? 'auto' : 'custom';
    const crAttack = numVal('plan-cashratio-attack', '进攻档目标现金比例', { min: 0, max: 100 }) / 100;
    const crNeutral = numVal('plan-cashratio-neutral', '中性档目标现金比例', { min: 0, max: 100 }) / 100;
    const crDefense = numVal('plan-cashratio-defense', '防守档目标现金比例', { min: 0, max: 100 }) / 100;
    const bmRaw = strVal('plan-batchmode');
    const batchMode = (bmRaw === 'fixed' || bmRaw === 'once') ? bmRaw : 'auto';
    const batchDays = numVal('plan-batchdays', '固定分批天数', { min: 1, max: 10, int: true });
    const weights = readPlanWeightsFromDom();
    if (holdings.length && cashMode !== 'auto') {
      const sum = weights.reduce(function (a, w) { return a + w.weight; }, 0);
      if (Math.abs(sum - 100) > 0.05) throw new Error('目标权重合计 ' + sum.toFixed(2) + '%，需等于 100%（可点「一键归一 100%」；或切换自动模式按市值占比）');
    }
    const band = numVal('plan-band', '卫星再平衡带宽', { min: 0, max: 20 });
    const coreBand = numVal('plan-coreband', '核心再平衡带宽', { min: 0, max: 20 });
    const minDiff = numVal('plan-mindiff', '最小差额', { min: 0 });
    const minTrade = numVal('plan-mintrade', '单笔最低买入', { min: 1 });
    const minRedeem = numVal('plan-minredeem', '单笔最低赎回', { min: 0 });
    const maxOrders = numVal('plan-maxorders', '单日最多笔数', { min: 1, max: 50, int: true });
    const feeGuard = numVal('plan-feeguard', '持有期硬保护', { min: 0, max: 365, int: true });
    const riskTrade = numVal('plan-risk-trade', '单笔风险上限', { min: 0.01, max: 5 }) / 100;
    const riskDay = numVal('plan-risk-day', '单日风险上限', { min: 0.01, max: 20 }) / 100;
    const coreMaxFund = numVal('plan-coremaxfund', '核心单只上限', { min: 1, max: 100 });
    const satMaxFund = numVal('plan-satmaxfund', '卫星单只上限', { min: 1, max: 100 });
    const top2Max = numVal('plan-top2max', '前二大合计上限', { min: 1, max: 100 });
    const riskContrib = numVal('plan-riskcontrib', '单只风险贡献上限', { min: 1, max: 100 });
    const maxCluster = numVal('plan-maxcluster', '簇群上限', { min: 1, max: 100 });
    const stopCooldown = numVal('plan-stopcooldown', '止损/止盈冷静期', { min: 0, max: 60, int: true });
    const rebCooldown = numVal('plan-rebcooldown', '再平衡卖出冷静期', { min: 0, max: 60, int: true });
    if (riskDay < riskTrade) throw new Error('单日风险上限不能小于单笔风险上限');
    pushRollback('修改规则与目标');
    const prevCash = Q.num(plan.cash) || 0;
    const prevMode = plan.batchMode;
    const prevDays = plan.batchFixedDays;
    plan.configVersion = 4;
    plan.cash = Q.round2(cash); plan.minCashReserve = Q.round2(minCash);
    if (Math.abs(cash - prevCash) > 0.001 || !plan.cashUpdatedAt) plan.cashUpdatedAt = L.todayStr();
    plan.cashMode = cashMode;
    plan.cashRatioAttack = crAttack; plan.cashRatioNeutral = crNeutral; plan.cashRatioDefense = crDefense;
    plan.attackRatio = Q.round4(1 - crAttack); plan.neutralRatio = Q.round4(1 - crNeutral); plan.defenseRatio = Q.round4(1 - crDefense);
    plan.batchMode = batchMode; plan.batchFixedDays = batchDays;
    if (prevMode !== batchMode || prevDays !== batchDays) { plan.batchStartDate = ''; plan.batchPlannedDays = 0; }
    plan.band = band; plan.coreBand = coreBand; plan.minDiff = minDiff; plan.minTrade = minTrade; plan.minRedeemAmount = minRedeem; plan.maxOrders = maxOrders;
    plan.feeGuardDays = feeGuard;
    plan.defenseNoBuy = checkedVal('plan-defense-nobuy'); plan.enableShortTerm = checkedVal('plan-short'); plan.takeProfitEnabled = checkedVal('plan-takeprofit');
    plan.riskPerTradePct = riskTrade; plan.maxDailyRiskPct = riskDay;
    plan.coreMaxFundPct = coreMaxFund; plan.satMaxFundPct = satMaxFund; plan.top2MaxPct = top2Max; plan.riskContribMaxPct = riskContrib; plan.maxClusterPct = maxCluster;
    plan.maxFundPct = coreMaxFund;
    plan.stopCooldownDays = stopCooldown; plan.rebalanceCooldownDays = rebCooldown;
    const extraRaw = strVal('plan-extra-holidays');
    const extraList = extraRaw ? extraRaw.split(/[,，;；\s]+/).map(function (x) { return x.trim(); }).filter(function (x) { return /^\d{4}-\d{2}-\d{2}$/.test(x); }) : [];
    state.data.config.customHolidays = extraList;
    Q.setExtraHolidays(extraList);
    if (extraRaw && extraList.length !== extraRaw.split(/[,，;；\s]+/).filter(Boolean).length) toast('部分休市日格式无效，已忽略（需 YYYY-MM-DD）');
    saveConfig();
    const prevTargets = {};
    (plan.targets || []).forEach(function (t) { if (t && t.code) prevTargets[String(t.code)] = t; });
    plan.targets = weights.map(function (w) {
      // 保留 benchmark 及其他桌面端字段（同步兼容）。
      const t = Object.assign({}, prevTargets[String(w.code)] || {}, { code: w.code, weight: Q.round2(w.weight) });
      if (w.strategyType) t.strategyType = w.strategyType; else delete t.strategyType;
      return t;
    });
    plan.isDefault = false;
    L.normalizePlan(plan);
    savePlanCfg();
    closeSheet(); recomputePlan(); renderAll(false);
    toast('规则与目标已保存，操作单已重算');
  }
  function setOrderLogState(id, st, extra) {
    const o = findOrderById(id);
    if (!o) { toast('订单已失效，请刷新重算'); return; }
    state.orderState.items[id] = Object.assign({ status: st, at: new Date().toISOString() }, extra || {});
    saveOrderState();
  }
  function markOrderExecuted(id) {
    pushRollback('标记订单执行');
    setOrderLogState(id, 'done', {});
    closeSheet(); renderAll(false);
    toast('已标记为已执行（未写入交易流水）');
  }
  function recordOrderTrade(id) {
    const o = findOrderById(id);
    if (!o) throw new Error('订单已失效，请刷新重算');
    if (o.side === 'sell') {
      const h = (state.data.config.holdings || []).filter(function (x) { return x.code === o.code; })[0];
      if (!h) throw new Error('当前已无该持仓，无法记卖出');
    }
    const amount = numVal('exec-amount', '实际金额', { min: 0.01 });
    if (o.side === 'sell') {
      const h = (state.data.config.holdings || []).filter(function (x) { return x.code === o.code; })[0];
      const reserved = pendingOutReserved(o.code);
      const available = Math.max(0, Q.num(h.amount) - reserved);
      if (amount > available + 0.005) throw new Error('卖出金额不能超过可用持仓 ' + Q.fmtMoney(available) + '（待确认占用 ' + Q.fmtMoney(reserved) + '）');
    }
    const date = strVal('exec-date') || L.todayStr();
    if (!/^\d{4}-\d{2}-\d{2}$/.test(date)) throw new Error('日期格式应为 YYYY-MM-DD');
    if (date > L.todayStr()) throw new Error('日期不能晚于今天');
    const note = strVal('exec-note') || ('操作单' + (o.side === 'sell' ? '卖出 ' : '买入 ') + o.name);
    pushRollback('操作单同步记一笔：' + o.name);
    const tradeId = L.uid('tr');
    const hh = (state.data.config.holdings || []).filter(function (x) { return x.code === o.code; })[0];
    const cf = hh ? Q.dateStr(Q.estimateConfirmDate(hh, new Date(date + 'T00:00:00'))) : date;
    state.data.portfolio.trades.push({ id: tradeId, date: date, code: o.code, type: o.side, amount: Q.round2(amount), profit: 0, note: note, createdAt: Date.now(), confirmDate: cf, status: 'confirmed', fee: 0 });
    if (o.side === 'sell' && state.data.plan) {
      const tier = Number(o.takeProfitTier) || 0;
      const bits = tier === 2 ? 2 : (tier === 3 ? 3 : (tier === 1 ? 1 : 0));
      if (bits > 0) {
        const tp = state.data.plan.takeProfitDone = (state.data.plan.takeProfitDone && typeof state.data.plan.takeProfitDone === 'object') ? state.data.plan.takeProfitDone : {};
        tp[o.code] = (Q.num(tp[o.code]) | 0) | bits;
      }
    }
    setOrderLogState(id, 'done', { tradeId: tradeId });
    L.recalculate(state.data); saveAllData(); rebaseSnapshot(); recomputePlan();
    closeSheet(); renderAll(false);
    toast('已标记已执行，并记入交易流水');
  }
  function onboardBlank() {
    closeSheet();
    const keepSnap2 = state.data.researchSnapshot || null;
    state.data = L.blankData(); state.data.researchPool = []; state.data.researchSnapshot = keepSnap2; L.recalculate(state.data); saveAllData(); saveResearchPool(); saveResearchSnapshot(); applyTheme();
    state.needsOnboarding = false; state.loaded = true; state.snapshot = null; state.lastFetchAt = 0;
    state.tab = 'holdings'; state.holdView = 'holdings';
    recomputePlan(); renderAll(true);
    refresh();
    toast('空白账本已建立');
  }
  function handleV1Action(action, el) {
    if (action === 'add-holding') { openSheet({ type: 'holding-form', mode: 'new', prefill: {} }); return true; }
    if (action === 'open-holding-edit') { openSheet({ type: 'holding-form', mode: 'edit', code: el.getAttribute('data-code') }); return true; }
    if (action === 'save-holding') { try { saveNewHolding(el); } catch (e) { toast(e.message || String(e)); } return true; }
    if (action === 'open-trade-form') { openSheet({ type: 'trade-form', mode: el.getAttribute('data-mode') || 'buy', code: el.getAttribute('data-code') || '' }); return true; }
    if (action === 'add-trade') {
      if (!((state.data.config.holdings || []).length)) { toast('请先添加一只持仓'); return true; }
      openSheet({ type: 'trade-form', mode: el.getAttribute('data-mode') || 'buy', code: el.getAttribute('data-code') || '' }); return true;
    }
    if (action === 'save-trade') { try { saveTrade(el); } catch (e) { toast(e.message || String(e)); } return true; }
    if (action === 'fill-sell') {
      const code = el.closest('.sheet-body') ? (state.sheet && state.sheet.code) : '';
      const inp = $('trade-amount');
      if (inp) inp.value = (availableHoldingAmount(code) * Number(el.getAttribute('data-ratio') || 1)).toFixed(2);
      return true;
    }
    if (action === 'confirm-trade') { try { setTradeStatus(el.getAttribute('data-id'), 'confirmed'); } catch (e) { toast(e.message || String(e)); } return true; }
    if (action === 'fail-trade') { try { setTradeStatus(el.getAttribute('data-id'), 'failed'); } catch (e) { toast(e.message || String(e)); } return true; }
    if (action === 'retry-trade') { try { setTradeStatus(el.getAttribute('data-id'), 'pending'); } catch (e) { toast(e.message || String(e)); } return true; }
    if (action === 'cancel-trade') { try { setTradeStatus(el.getAttribute('data-id'), 'cancelled'); } catch (e) { toast(e.message || String(e)); } return true; }
    if (action === 'ask-delete-trade') { openConfirmSheet('delete-trade', el.getAttribute('data-id')); return true; }
    if (action === 'confirm-delete-trade') { deleteTrade(el.getAttribute('data-id')); return true; }
    if (action === 'set-hold-view') { state.holdView = el.getAttribute('data-view') === 'trades' ? 'trades' : 'holdings'; renderAll(false); return true; }
    if (action === 'ask-clear') { openConfirmSheet('clear'); return true; }
    if (action === 'confirm-clear') { clearLedger(); return true; }
    if (action === 'undo-last') { restoreRollback(); return true; }
    if (action === 'onboard-blank') { onboardBlank(); return true; }
    if (action === 'open-plan-settings') { openSheet({ type: 'plan-settings' }); return true; }
    if (action === 'open-dca') { openSheet({ type: 'dca' }); return true; }
    if (action === 'dca-save') { try { saveDcaPlan(el); } catch (e) { toast(e.message || String(e)); } return true; }
    if (action === 'dca-edit') { openSheet({ type: 'dca', editId: el.getAttribute('data-id') || '' }); return true; }
    if (action === 'dca-cancel-edit') { openSheet({ type: 'dca' }); return true; }
    if (action === 'dca-toggle') {
      const p = ((state.data.plan.dcaPlans) || []).filter(function (x) { return x.id === el.getAttribute('data-id'); })[0];
      if (p) { p.enabled = !p.enabled; savePlanCfg(); renderSheet(); toast(p.enabled ? '已启用 ' + p.name : '已暂停 ' + p.name); }
      return true;
    }
    if (action === 'dca-del') {
      const id = el.getAttribute('data-id');
      state.data.plan.dcaPlans = (state.data.plan.dcaPlans || []).filter(function (x) { return x.id !== id; });
      savePlanCfg(); recomputePlan(); renderAll(false); renderSheet(); toast('已删除定投计划（历史流水与执行记录保留）');
      return true;
    }
    if (action === 'dca-record') { try { recordDcaRun(el.getAttribute('data-id'), el); } catch (e) { toast(e.message || String(e)); } return true; }
    if (action === 'refresh-announcements') { refreshAnnouncements(true); return true; }
    if (action === 'autofill-fees') { autoFillAllFees(); return true; }
    if (action === 'plan-weight') { applyPlanWeightQuick(el.getAttribute('data-kind')); return true; }
    if (action === 'save-plan-settings') { try { savePlanSettings(); } catch (e) { toast(e.message || String(e)); } return true; }
    if (action === 'order-set') { setOrderLogState(el.getAttribute('data-order'), el.getAttribute('data-state') || 'checked', {}); renderAll(false); toast('已标记为' + (ORDER_LOG_LABEL[el.getAttribute('data-state')] || '已处理')); return true; }
    if (action === 'order-clear') { delete state.orderState.items[el.getAttribute('data-order')]; saveOrderState(); renderAll(false); return true; }
    if (action === 'open-order-exec') { openSheet({ type: 'order-exec', id: el.getAttribute('data-order') }); return true; }
    if (action === 'order-exec-mark') { markOrderExecuted(el.getAttribute('data-order')); return true; }
    if (action === 'order-exec-record') { try { recordOrderTrade(el.getAttribute('data-order')); } catch (e) { toast(e.message || String(e)); } return true; }
    if (action === 'open-order-log') { openSheet({ type: 'order-log' }); return true; }
    if (action === 'open-sync') { openSyncSheet(); return true; }
    if (action === 'sync-stop') { syncStopAction(); return true; }
    if (action === 'copy-sync-info') { copySyncInfo(); return true; }
    if (action === 'quote-to-holding') {
      if (!state.sheet || state.sheet.type !== 'quote') return true;
      const it = state.sheet.item; const d = state.sheet.detail || {};
      openSheet({ type: 'holding-form', mode: 'new', prefill: { code: it.code, name: it.name, valuationType: 'none', indexName: '', etfCode: '' } });
      return true;
    }
    if (action === 'research-mode') {
      const m = el.getAttribute('data-mode');
      if (['signals', 'backtest', 'review', 'news', 'snapshot'].indexOf(m) >= 0) { state.research.mode = m; renderAll(false); ensureResearch(); }
      return true;
    }
    if (action === 'research-scan') { startSignalScan(); return true; }
    if (action === 'research-pool-open') {
      state.rpSearch = { query: '', results: [], loading: false, seq: state.rpSearch.seq + 1 };
      openSheet({ type: 'research-pool' });
      return true;
    }
    if (action === 'rp-remove') {
      const market = String(el.getAttribute('data-market') || '').toLowerCase();
      const code = String(el.getAttribute('data-code') || '');
      state.data.researchPool = (state.data.researchPool || []).filter(function (x) { return !(x && String(x.market).toLowerCase() === market && String(x.code) === code); });
      saveResearchPool();
      researchPoolChanged();
      renderSheet();
      toast('已从研究池移除');
      return true;
    }
    if (action === 'rp-add') {
      const market = String(el.getAttribute('data-market') || '').toLowerCase();
      const code = String(el.getAttribute('data-code') || '');
      if (!market || !code) return true;
      const name = el.getAttribute('data-name') || code;
      const kind = el.getAttribute('data-kind') || 'stock';
      const label = el.getAttribute('data-label') || kindLabel(market, kind);
      let it = { code: code, name: name, market: market, kind: kind, typeLabel: label };
      if (market === 'jj') {
        const h = (state.data.config.holdings || []).filter(function (x) { return x && String(x.code) === code; })[0];
        if (h) it = Object.assign(holdingToPoolItem(h), { name: h.name || name, typeLabel: label || '场外基金' });
      }
      if ((state.data.researchPool || []).some(function (x) { return poolKey(x) === poolKey(it); })) { toast('该标的已在研究池中'); return true; }
      state.data.researchPool = (state.data.researchPool || []).concat([it]);
      saveResearchPool();
      researchPoolChanged();
      renderSheet();
      toast('已加入研究池：' + it.name);
      return true;
    }
    if (action === 'rp-add-all-holdings') {
      const n = mergeResearchPool((state.data.config.holdings || []).map(holdingToPoolItem));
      researchPoolChanged(); renderSheet();
      toast(n ? '已加入 ' + n + ' 只持仓到研究池' : '持仓都已在研究池中');
      return true;
    }
    if (action === 'rp-add-all-watchlist') {
      const n = mergeResearchPool((state.data.watchlist || []).map(function (w) { return { code: w.code, name: w.name, market: w.market, kind: w.kind || 'stock', typeLabel: w.typeLabel || '' }; }));
      researchPoolChanged(); renderSheet();
      toast(n ? '已加入 ' + n + ' 只自选到研究池' : '自选都已在研究池中');
      return true;
    }
    if (action === 'rp-reset-default') {
      state.data.researchPool = deriveResearchPool(state.data);
      saveResearchPool();
      researchPoolChanged();
      renderSheet();
      toast('研究池已恢复为 持仓 + 自选');
      return true;
    }
    if (action === 'open-fee-calc') {
      if (!state.feeCalc) state.feeCalc = Object.assign({}, FEE_CALC_DEFAULT, { result: null });
      state.feeCalc.result = null;
      openSheet({ type: 'fee-calc' });
      return true;
    }
    if (action === 'fee-calc-run') {
      const getNum = function (id, dft) { const n = document.getElementById(id); const v = n ? Number(n.value) : dft; return Q.finite(v) ? v : dft; };
      const kindEl = document.getElementById('fee-kind'), sideEl = document.getElementById('fee-side');
      const kind = kindEl && kindEl.value === 'etf' ? 'etf' : 'stock';
      const side = sideEl && sideEl.value === 'sell' ? 'sell' : 'buy';
      const calc = {
        amount: getNum('fee-amount', 0), kind: kind, side: side,
        commissionPct: getNum('fee-commission', 0.025), minCommission: getNum('fee-min', 5),
        stampPct: getNum('fee-stamp', 0.05), transferPct: getNum('fee-transfer', 0.001), result: null
      };
      const q = Q.exchangeFeeQuote(calc.amount, calc.side, calc.kind, calc);
      if (!q || !q.ok) { toast((q && q.error) || '请输入有效金额'); return true; }
      calc.result = q;
      state.feeCalc = calc;
      renderSheet();
      return true;
    }
    if (action === 'research-bt-config') {
      state.btDraft = normalizeBtSettings(state.research.backtest);
      state.btSearch = { query: '', results: [], loading: false, seq: state.btSearch.seq + 1 };
      openSheet({ type: 'backtest-config' });
      return true;
    }
    if (action === 'bt-reset-default') {
      state.btDraft = normalizeBtSettings(null);
      state.btSearch = { query: '', results: [], loading: false, seq: state.btSearch.seq + 1 };
      renderSheet();
      toast('已恢复默认回测设置（沪深300 · 320根 · 0.25% · 70/30）');
      return true;
    }
    if (action === 'bt-set-bars') {
      const v = Math.round(Number(el.getAttribute('data-v')));
      if (state.btDraft && Q.finite(v) && v >= 60 && v <= 600) { state.btDraft.barsCount = v; renderSheet(); }
      return true;
    }
    if (action === 'bt-set-fee') {
      const v = Number(el.getAttribute('data-v'));
      if (state.btDraft && Q.finite(v) && v >= 0 && v <= 2) { state.btDraft.feePct = v; renderSheet(); }
      return true;
    }
    if (action === 'bt-set-fee-mode') {
      const v = el.getAttribute('data-v');
      if (state.btDraft && (v === 'simple' || v === 'fund')) { state.btDraft.feeMode = v; renderSheet(); }
      return true;
    }
    if (action === 'bt-set-split') {
      const v = Math.round(Number(el.getAttribute('data-v')));
      if (state.btDraft && Q.finite(v) && v >= 50 && v <= 85) { state.btDraft.splitPct = v; renderSheet(); }
      return true;
    }
    if (action === 'bt-pool-pick') {
      const idx = Number(el.getAttribute('data-idx'));
      const it = (state.data.researchPool || [])[idx];
      const nt = normalizeBtTarget(it);
      if (nt && state.btDraft) {
        state.btDraft.target = nt;
        state.btSearch = { query: '', results: [], loading: false, seq: state.btSearch.seq + 1 };
        renderSheet();
        const klDef = btTargetKline(nt);
        if (nt.market === 'jj' && !klDef) toast('该基金缺少 ETF/指数代理，无法直接回测');
      }
      return true;
    }
    if (action === 'bt-pick') {
      const market = String(el.getAttribute('data-market') || '').toLowerCase();
      const code = String(el.getAttribute('data-code') || '');
      if (!market || !code || !state.btDraft) return true;
      let it = { market: market, code: code, name: el.getAttribute('data-name') || code, kind: el.getAttribute('data-kind') || 'stock', typeLabel: el.getAttribute('data-label') || '' };
      if (market === 'jj') {
        const h = ((state.data.config && state.data.config.holdings) || []).filter(function (x) { return x && String(x.code) === code; })[0];
        if (h) it = Object.assign({}, holdingToPoolItem(h), it);
      }
      const nt = normalizeBtTarget(it);
      if (nt) {
        state.btDraft.target = nt;
        state.btSearch = { query: '', results: [], loading: false, seq: state.btSearch.seq + 1 };
        renderSheet();
        const klDef = btTargetKline(nt);
        if (nt.market === 'jj' && !klDef) toast('该基金缺少 ETF/指数代理，无法直接回测');
      }
      return true;
    }
    if (action === 'bt-apply') {
      if (!state.btDraft) return true;
      const st = normalizeBtSettings(state.btDraft);
      if (st.target.market === 'jj' && !btTargetKline(st.target)) { toast('该基金缺少 ETF/指数代理，请更换标的'); return true; }
      const B = state.research.backtest;
      B.target = st.target; B.barsCount = st.barsCount; B.feePct = st.feePct; B.splitPct = st.splitPct;
      B.feeMode = st.feeMode; B.buyFeePct = st.buyFeePct; B.redeemLt7 = st.redeemLt7; B.redeemLt30 = st.redeemLt30; B.redeemLt180 = st.redeemLt180; B.redeemGe180 = st.redeemGe180;
      B.bars = null; B.barsSource = ''; B.cache = {}; B.error = '';
      saveBtSettings();
      closeSheet();
      if (state.tab !== 'research') { state.tab = 'research'; state.research.mode = 'backtest'; renderAll(false); }
      startBacktest(true);
      toast('已应用：' + st.target.name + ' · ' + st.barsCount + ' 根K · ' + btFeeSummary(st) + ' · 切分 ' + st.splitPct + '/' + (100 - st.splitPct));
      return true;
    }
    if (action === 'research-backtest') {
      const st = el.getAttribute('data-strategy');
      if (['趋势波段', '20日突破', '回踩均线'].indexOf(st) >= 0) {
        state.research.backtest.strategy = st;
        if (state.research.backtest.cache[st]) renderAll(false);
        else startBacktest(false);
      }
      return true;
    }
    if (action === 'research-bt-run') { startBacktest(true); return true; }
    if (action === 'research-news-refresh') { loadNews(true); return true; }
    if (action === 'research-news-open') {
      const u = el.getAttribute('data-url') || '';
      if (!/^https?:\/\//i.test(u)) { toast('该快讯没有可打开的原文链接'); return true; }
      try {
        if (Q.IS_NATIVE) window.location.href = u;
        else window.open(u, '_blank', 'noopener');
      } catch (e) { toast('无法打开浏览器'); }
      return true;
    }
    if (action === 'open-kline') {
      openKlineSheet({ market: el.getAttribute('data-market') || '', code: el.getAttribute('data-code') || '', name: el.getAttribute('data-name') || '' });
      return true;
    }
    if (action === 'kline-step') {
      const K = state.kline; if (!K || !K.bars.length) return true;
      const d = Number(el.getAttribute('data-delta') || 0);
      const start = Math.max(0, K.bars.length - 60);
      K.idx = Math.max(start, Math.min(K.bars.length - 1, K.idx + d));
      renderSheet();
      return true;
    }
    if (action === 'kline-bar') {
      const K = state.kline; if (!K || !K.bars.length) return true;
      const i = Number(el.getAttribute('data-idx'));
      if (Q.finite(i)) { K.idx = Math.max(0, Math.min(K.bars.length - 1, i)); renderSheet(); }
      return true;
    }
    if (action === 'kline-latest') {
      const K = state.kline; if (!K || !K.bars.length) return true;
      K.idx = K.bars.length - 1; renderSheet();
      return true;
    }
    if (action === 'kline-retry') {
      const K = state.kline; if (!K) return true;
      K.loading = true; K.error = ''; renderSheet();
      loadKlineSheet(state.sheetSeq);
      return true;
    }
    if (action === 'save-target-amount') {
      const inp = $('target-amount-input');
      const v = inp ? Number(inp.value) : NaN;
      if (!isFinite(v) || v <= 0 || v > 100) { toast('请输入 0–100 之间的量能目标（万亿）'); return true; }
      state.data.config.targetAmount = v * 1e12;
      saveConfig();
      recomputePlan();
      renderAll(false);
      toast('量能目标已保存：' + v.toFixed(2) + ' 万亿');
      return true;
    }
    return false;
  }
  // ---------------- events ----------------
  document.addEventListener('click', function (ev) {
    const tabBtn = ev.target.closest('[data-tab]');
    if (tabBtn && tabBtn.classList.contains('nav-item')) {
      switchTab(tabBtn.getAttribute('data-tab'));
      return;
    }
    const actionEl = ev.target.closest('[data-action]');
    if (!actionEl) return;
    const action = actionEl.getAttribute('data-action');
    if (handleV1Action(action, actionEl)) return;
    if (action === 'backdrop-close') {
      if (ev.target === actionEl && !(state.sheet && state.sheet.noClose)) closeSheet();
      return;
    }
    if (action === 'close-sheet') { closeSheet(); return; }
    if (action === 'refresh') { refresh(); return; }
    if (action === 'go') { switchTab(actionEl.getAttribute('data-tab')); return; }
    if (action === 'open-quote') {
      openQuoteSheet({
        market: actionEl.getAttribute('data-market'), code: actionEl.getAttribute('data-code'),
        name: actionEl.getAttribute('data-name'), kind: actionEl.getAttribute('data-kind'),
        typeLabel: actionEl.getAttribute('data-label'), label: actionEl.getAttribute('data-label')
      });
      return;
    }
    if (action === 'retry-quote') {
      if (state.sheet && state.sheet.type === 'quote') openQuoteSheet(state.sheet.item);
      return;
    }
    if (action === 'open-fund') { openFundSheet(actionEl.getAttribute('data-code')); return; }
    if (action === 'toggle-watch') {
      if (state.sheet && state.sheet.type === 'quote') toggleWatch(state.sheet.item);
      return;
    }
    if (action === 'toggle-watch-fund') {
      const code = actionEl.getAttribute('data-code');
      let f = ((state.snapshot && state.snapshot.funds) || []).filter(function (x) { return x.code === code; })[0];
      if (!f) f = ((state.data.config && state.data.config.holdings) || []).filter(function (x) { return x.code === code; })[0];
      if (f) toggleWatch({ market: 'jj', code: f.code, name: f.name, kind: 'fund', typeLabel: '场外基金', label: '场外基金' });
      else toast('未找到该持仓');
      return;
    }
    if (action === 'hold-sort') {
      state.holdSort = actionEl.getAttribute('data-sort') || 'amount';
      renderAll(false);
      return;
    }
    if (action === 'copy-plan') { copyPlan(); return; }
    if (action === 'set-theme') {
      const th = actionEl.getAttribute('data-theme');
      if (['system', 'light', 'dark'].indexOf(th) >= 0) {
        state.data.config.theme = th;
        saveConfig();
        applyTheme();
        renderAll(false);
        if (state.sheet) renderSheet();
      }
      return;
    }
    if (action === 'export-backup') { exportBackup(); return; }
    if (action === 'import-backup') { importBackup(); return; }
    if (action === 'ask-reset') { openConfirmSheet(); return; }
    if (action === 'save-secret') {
      const key = actionEl.getAttribute('data-key');
      const inp = $('secret-input-' + key);
      const val = inp ? inp.value.trim() : '';
      if (!val) { toast('请先输入 Key'); return; }
      let ok = false;
      try { ok = Bridge.saveSecret(key, val); } catch (e) { ok = false; }
      if (ok) {
        if (inp) inp.value = '';
        refreshSecrets();
        renderAll(false);
        toast((key === 'ths' ? '同花顺 Key' : 'Tushare Token') + ' 已加密保存');
      } else toast('保存失败：设备 Keystore 不可用');
      return;
    }
    if (action === 'clear-secret') {
      const key = actionEl.getAttribute('data-key');
      let ok = false;
      try { ok = Bridge.saveSecret(key, ''); } catch (e) { ok = false; }
      if (ok) {
        refreshSecrets(); renderAll(false);
        toast('已清除 ' + (key === 'ths' ? '同花顺 Key' : 'Tushare Token'));
      } else toast('清除失败');
      return;
    }
    if (action === 'clear-search') {
      state.search.query = ''; state.search.results = []; state.search.loading = false; state.search.seq++;
      const inp = $('search-input');
      if (inp) { inp.value = ''; inp.focus(); }
      const def = $('market-default'); if (def) def.classList.remove('hidden');
      const box = $('search-results'); if (box) box.innerHTML = '';
      const cb = $('search-clear'); if (cb) cb.classList.add('hidden');
      return;
    }
    if (action === 'quick-search') {
      const q = actionEl.getAttribute('data-q') || '';
      state.search.query = q;
      const inp = $('search-input');
      if (inp) { inp.value = q; inp.focus(); }
      onSearchInput(q);
      return;
    }
  });

  document.addEventListener('input', function (ev) {
    if (ev.target && ev.target.id === 'search-input') {
      onSearchInput(ev.target.value);
    }
    if (ev.target && ev.target.id === 'rp-search-input') {
      onRpSearchInput(ev.target.value);
    }
    if (ev.target && ev.target.id === 'bt-search-input') {
      onBtSearchInput(ev.target.value);
    }
    if (ev.target && ev.target.hasAttribute && ev.target.hasAttribute('data-target-weight')) {
      updatePlanWeightSum();
    }
  });
  document.addEventListener('change', function (ev) {
    const t = ev.target;
    if (!t || !t.getAttribute) return;
    if (t.hasAttribute && t.hasAttribute('data-bt-field')) {
      const key = t.getAttribute('data-bt-field');
      if (state.btDraft && ['buyFeePct', 'redeemLt7', 'redeemLt30', 'redeemLt180', 'redeemGe180'].indexOf(key) >= 0) {
        const v = Number(t.value);
        if (Q.finite(v) && v >= 0 && v <= 5) state.btDraft[key] = v;
        else { t.value = String(state.btDraft[key]); toast('费率需在 0–5% 之间'); }
      }
      return;
    }
    const chAct = t.getAttribute('data-change-action');
    if (chAct === 'holding-val-change') {
      const vt = t.value;
      const body = document.querySelector('.sheet-body');
      if (body) {
        Array.prototype.forEach.call(body.querySelectorAll('.vt-etf'), function (e) { e.classList.toggle('hidden', vt !== 'etf'); });
        Array.prototype.forEach.call(body.querySelectorAll('.vt-board'), function (e) { e.classList.toggle('hidden', vt !== 'board'); });
      }
      return;
    }
    if (chAct === 'refresh-sec-change') {
      const v = Number(t.value);
      if (isFinite(v) && v >= 15) {
        state.data.config.refreshSec = v; saveConfig(); renderAll(false); toast('自动刷新间隔改为 ' + (v < 60 ? v + ' 秒' : (v / 60) + ' 分钟'));
      }
      return;
    }
    if (chAct === 'news-bias-change') {
      const v = Math.max(-15, Math.min(15, Math.round(Number(t.value) || 0)));
      state.data.config.newsBias = v; saveConfig(); recomputePlan(); renderAll(false);
      toast('消息面偏置已改为 ' + (v > 0 ? '+' : '') + v + '（评分卡 ±15）');
      return;
    }
  });

  window.__handleBack = function () {
    if (state.sheet) {
      if (state.sheet.noClose) return true;
      closeSheet(); return true;
    }
    if (state.needsOnboarding) {
      state.sheetSeq++;
      state.sheet = { type: 'onboarding', noClose: true };
      renderSheet();
      return true;
    }
    if (state.tab !== 'overview') { switchTab('overview'); return true; }
    return false;
  };
  window.__onAppPause = function () { state.appPaused = true; };
  window.__onAppResume = function () {
    state.appPaused = false;
    if (state.data.config && Date.now() - state.lastFetchAt > 20000) refresh();
    else if (state.pendingRender && !state.sheet) renderAll(false);
  };

  // ---------------- boot ----------------
  function startBackgroundTimers() {
    setInterval(function () {
      if (state.needsOnboarding || state.appPaused || state.refreshing || !state.data.config) return;
      if (document.visibilityState !== 'visible') return;
      const sec = Q.num(state.data.config.refreshSec) || 60;
      if (Date.now() - state.lastFetchAt >= sec * 1000) refresh();
    }, 10000);
    try {
      const mq = window.matchMedia('(prefers-color-scheme: dark)');
      const handler = function () {
        if (state.needsOnboarding) return;
        if ((state.data.config.theme || 'system') === 'system') { applyTheme(); renderAll(false); }
      };
      if (mq.addEventListener) mq.addEventListener('change', handler); else if (mq.addListener) mq.addListener(handler);
    } catch (e) { /* ignore */ }
  }
  function boot() {
    try {
      setSplashText('正在载入本机账本与规则…');
      refreshDevice(); refreshSecrets(); loadOrderState(); refreshRollbackInfo(); loadSavedBtSettings();
      const hasLocal = !!readLocalJson('config.json');
      if (!hasLocal) {
        // 全新安装：不预置任何个人/示例持仓，用户确认后从空白账本开始
        state.data = L.blankData();
        L.recalculate(state.data);
        applyTheme();
        state.needsOnboarding = true;
        state.loaded = true;
        hideSplash();
        renderAll(true);
        state.sheetSeq++;
        state.sheet = { type: 'onboarding', noClose: true };
        renderSheet();
        startBackgroundTimers();
        return;
      }
      const blank = L.blankData();
      const localConfig = readLocalJson('config.json');
      const localPortfolio = readLocalJson('portfolio.json');
      const localPlan = readLocalJson('plan.json');
      const localWatchlist = readLocalJson('watchlist.json');
      const localPool = readLocalJson('research_pool.json');
      const localResearchSnap = readLocalJson('research_snapshot.json');
      state.data = {
        config: normalizeConfig(localConfig || blank.config),
        portfolio: normalizePortfolio(localPortfolio || blank.portfolio),
        plan: normalizePlan(localPlan || blank.plan),
        watchlist: normalizeWatchlist(localWatchlist || blank.watchlist),
        researchPool: Array.isArray(localPool) ? normalizeResearchPool(localPool) : null,
        researchSnapshot: (localResearchSnap && typeof localResearchSnap === 'object' && localResearchSnap.schemaVersion) ? localResearchSnap : null
      };
      normalizeData();
      const bootClean = L.sanitizeDemoData(state.data);
      if (state.data.researchPool === null) {
        state.data.researchPool = deriveResearchPool(state.data);
      } else if (bootClean.removedCodes.length) {
        state.data.researchPool = state.data.researchPool.filter(function (x) { return !bootClean.removedCodes.some(function (c) { return x && String(x.code) === String(c); }); });
      }
      if (Array.isArray(state.data.config.customHolidays)) Q.setExtraHolidays(state.data.config.customHolidays);
      const migrated = L.ensureLedger(state.data);
      L.recalculate(state.data);
      saveAllData();
      saveResearchPool();
      if (bootClean.removedCodes.length) scrubCachesAfterDemoCleanup(bootClean.removedCodes);
      applyTheme();
      const cached = readLocalJson('snapshot_cache.json');
      if (cached && cached.scTotal !== undefined) {
        state.snapshot = cached;
        state.lastFetchAt = cached.fetchedAt || 0;
        state.fromCache = true;
        rebaseSnapshot();
        recomputePlan();
        state.loaded = true;
        renderAll(true);
        hideSplash();
        refresh();
      } else {
        state.loaded = false;
        recomputePlan();
        renderAll(true);
        refresh();
      }
      startBackgroundTimers();
    } catch (err) {
      state.loaded = true;
      state.error = '初始化失败：' + (err && err.message ? err.message : String(err));
      renderAll(true);
      hideSplash();
    }
  }

  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', boot);
  else boot();
})(window);
