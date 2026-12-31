/* 枢机 QuantPivot Android — 移动端 H5 界面与交互（v1.1 独立版：本机账本 + 规则复算 + 研究/回测 + 局域网同步） */
(function (global) {
  'use strict';
  const Q = window.QP;
  const L = window.QPLedger;
  const Bridge = Q.getBridge();
  const APP_VERSION = '1.2.0';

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
    holdings: { label: '持仓', title: '持仓', subtitle: '支付宝场外基金 · 本机账本' },
    action: { label: '操作', title: '操作', subtitle: '今日操作单 · 规则复算' },
    research: { label: '研究', title: '研究', subtitle: '信号中心 · 策略回测 · 复盘 · 资讯' },
    settings: { label: '设置', title: '设置', subtitle: '账本 · 规则 · 数据 · 关于' }
  };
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
    data: { config: null, portfolio: null, plan: null, watchlist: [] },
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
    research: {
      mode: 'signals', signals: null, scanning: false, scanError: '', scanAt: '',
      backtest: { strategy: '趋势波段', bars: null, barsSource: '', loading: false, error: '', cache: {} },
      news: null, newsLoading: false, newsError: '', newsAt: '',
      review: null
    },
    kline: null,
    fundTop10: {}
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
  async function loadAssetText(path) {
    if (Q.IS_NATIVE) {
      try { return Bridge.readAsset(path) || ''; } catch (e) { return ''; }
    }
    try {
      const r = await fetch('/' + path, { cache: 'no-store' });
      return r.ok ? await r.text() : '';
    } catch (e) { return ''; }
  }
  async function loadSeedOrLocal(name, assetPath) {
    const local = readLocalJson(name);
    if (local) return local;
    const text = await loadAssetText(assetPath);
    if (!text) throw new Error('缺少种子文件 ' + assetPath);
    const obj = JSON.parse(text);
    writeLocalJson(name, obj);
    return obj;
  }
  function normalizeConfig(cfg) { return L.normalizeConfig(cfg); }
  function normalizePlan(p) { return L.normalizePlan(p); }
  function normalizePortfolio(p) { return L.normalizePortfolio(p); }
  function normalizeWatchlist(w) { return L.normalizeWatchlist(w); }
  function normalizeData() {
    state.data.config = normalizeConfig(state.data.config);
    state.data.portfolio = normalizePortfolio(state.data.portfolio);
    state.data.plan = normalizePlan(state.data.plan);
    state.data.watchlist = normalizeWatchlist(state.data.watchlist);
  }
  function saveConfig() { writeLocalJson('config.json', state.data.config); }
  function savePortfolio() { writeLocalJson('portfolio.json', state.data.portfolio); }
  function savePlanCfg() { writeLocalJson('plan.json', state.data.plan); }
  function saveWatchlist() { writeLocalJson('watchlist.json', state.data.watchlist); }
  function saveAllData() { saveConfig(); savePortfolio(); savePlanCfg(); saveWatchlist(); }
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
    L.recalculate(state.data); saveAllData(); applyTheme(); rebaseSnapshot(); recomputePlan(); renderAll(false);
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
    if (d.plan && d.plan.takeProfitDone && typeof d.plan.takeProfitDone === 'object') {
      const active = {};
      (d.config.holdings || []).forEach(function (h) { if (h && h.code && (Q.num(h.amount) || 0) > 0.005) active[h.code] = true; });
      Object.keys(d.plan.takeProfitDone).forEach(function (c) { if (!active[c]) delete d.plan.takeProfitDone[c]; });
    }
    state.planResult = Q.buildPlan(state.snapshot, d, new Date());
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
      sub = pill(pr.band + '档', bandCls(pr.band)) + ' ' + pill('数据 ' + pr.dataStatus, dataCls(pr.dataStatus)) + ' <span>仅复算 · 不自动下单</span>';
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
      '<div class="fineprint">数据来源：东方财富 / 腾讯 / 新浪公开行情接口；若持续失败请切换网络后重试。</div></div>';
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
    const band = s.band || '中性';
    const ratio = pr ? pr.targetRatio : (band === '进攻' ? (cfg.attackRatio || 1) : (band === '防守' ? 0.7 : 0.85));
    const ratioPct = Math.round(ratio * 100);
    const circ = 2 * Math.PI * 34;
    const dash = circ * Math.min(1, Math.max(0, ratio));
    const bandLine = band === '防守'
      ? '防守档：控制权益暴露，<strong>禁止主动买入</strong>；等待数据修复与决策窗口。'
      : (band === '进攻' ? '进攻档：可满仓权益，按目标权重执行再平衡。' : '中性档：适度控制仓位，仅在带宽触发时再平衡。');
    const setupHtml = (cfg.holdings || []).length ? '' :
      '<section class="card setup-card"><div class="card-title-row"><h3 class="card-title">开始建账</h3><span class="pill small accent">3 步完成</span></div>' +
      '<div class="setup-steps"><div class="setup-step"><b>1</b><div><div class="setup-t">设置可用现金与目标权重</div><div class="setup-d">现金在「规则与目标」里填写；添加持仓后可设权重并一键归一 100%</div></div></div>' +
      '<div class="setup-step"><b>2</b><div><div class="setup-t">添加第一只持仓</div><div class="setup-d">记下金额与持有收益；可按跟踪 ETF / 纳指100 / 板块 / 不估值选择估算方式</div></div></div>' +
      '<div class="setup-step"><b>3</b><div><div class="setup-t">刷新行情生成操作单</div><div class="setup-d">所有数据只保存在本机；操作前自动留存回滚点</div></div></div></div>' +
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
            '<div class="hero-kicker"><span>市场总分</span><span class="pill ' + bandCls(band) + '"><i class="dot"></i>' + band + '档</span><span class="faint">' + Q.esc(s.tradeDate || '') + ' ' + Q.esc(s.phase || '') + '</span></div>' +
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

      '<div class="section-head"><h2>四条线 · 持仓风向</h2><span class="card-note">四线得分 ' + Q.fmtInt(s.scLines) + '/15</span></div>' +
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
        '<div class="card-note note-top">今日估算 = Σ 持仓金额 × 估算涨跌幅；按每只持仓的估值映射（场内 ETF / 纳指100 / 板块近似 / 不估值）计算，非官方净值。</div>' +
      '</section>' +

      '<section class="card"><div class="card-title-row"><h3 class="card-title">数据状态</h3><span class="pill small ' + dataCls(level) + '">数据 ' + level + '</span></div>' +
        '<div class="status-line">' + pill(s.sourceSummary || '—', 'neutral') + ' ' + pill('完整度 ' + Q.fmtInt(s.dataComplete) + '/5', Q.num(s.dataComplete) >= 5 ? 'ok' : 'warn') + ' ' + pill('更新 ' + (s.time || '—'), 'neutral') + '</div>' +
        '<div class="data-grid">' +
          '<div class="data-item"><div class="k">数据来源</div><div class="v">' + Q.esc(s.sourceSummary || '—') + '</div></div>' +
          '<div class="data-item"><div class="k">数据完整度</div><div class="v">' + Q.fmtInt(s.dataComplete) + ' / 5 项' + (s.dataMissing ? ' · 缺 ' + Q.esc(s.dataMissing) : '') + '</div></div>' +
          '<div class="data-item"><div class="k">同花顺 Key</div><div class="v">' + (state.secrets.ths ? '已加密保存（备用）' : '未配置') + '</div></div>' +
          '<div class="data-item"><div class="k">持仓基准日</div><div class="v">' + Q.esc(s.holdingsBaseDate || '—') + '</div></div>' +
        '</div>' +
        (warningText ? '<div class="warn-box">' + Q.esc(warningText) + '</div>' : '<div class="note-box note-top">数据源均正常。行情来自公开接口，可能存在延迟；估值仅供参考。</div>') +
      '</section>' +
      '<div class="fineprint">枢机 Android v' + APP_VERSION + ' · 账本仅保存在本机 · 不自动下单</div>' +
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

    const quick = ['电网设备', '黄金', '纳斯达克100', '沪深300', '016452'];
    const quickHtml = quick.map(function (x) {
      return '<button class="chip-btn' + (q === x ? ' active' : '') + '" data-action="quick-search" data-q="' + Q.esc(x) + '">' + Q.esc(x) + '</button>';
    }).join('');

    const hidden = q.trim() ? ' hidden' : '';
    return '<div class="stack">' +
      '<div class="search-wrap"><div class="search-box">' + ICONS.search +
        '<input id="search-input" type="search" inputmode="search" autocomplete="off" autocapitalize="off" spellcheck="false" placeholder="名称 / 代码，如 电网、016452、NVDA" value="' + Q.esc(q) + '" aria-label="搜索行情">' +
        '<button class="search-clear' + (q ? '' : ' hidden') + '" id="search-clear" data-action="clear-search" aria-label="清空搜索">' + ICONS.close + '</button>' +
      '</div></div>' +
      '<div class="quick-chips">' + quickHtml + '</div>' +
      '<div id="search-results">' + renderSearchResultsHTML() + '</div>' +
      '<div id="market-default" class="stack' + hidden + '">' +
        '<section class="card"><div class="card-title-row"><h3 class="card-title">美股指数</h3><span class="card-note">美东时间 · 腾讯行情</span></div><div class="us-grid">' + usTiles + '</div></section>' +
        '<div class="section-head"><h2>自选行情</h2><span class="card-note">' + wl.length + ' 个 · 点击查看详情</span></div>' +
        '<section class="card flush">' + watchRows + '</section>' +
        '<section class="card tight"><div class="note-box">支持搜索 <b>A股 / ETF / LOF / 指数 / 场外基金 / 美股</b>；点击任意结果查看实时行情并管理自选。场外基金显示最新已披露净值。</div></section>' +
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
    if (t === 'dividend') return '分红再投';
    if (t === 'calibrate') return '校准持仓';
    return t;
  }
  function renderTradesView() {
    const pf = state.data.portfolio || {};
    const trades = (pf.trades || []).slice().sort(function (a, b) {
      const da = String(a.date || ''), db = String(b.date || '');
      if (da !== db) return da < db ? 1 : -1;
      return (Number(b.createdAt) || 0) - (Number(a.createdAt) || 0);
    });
    const fundName = {};
    (pf.funds || []).forEach(function (f) { fundName[f.code] = f.name || f.code; });
    if (!trades.length) {
      return '<div class="stack">' +
        '<section class="card"><div class="empty-state"><div class="empty-icon">' + ICONS.action + '</div>暂无交易流水<br><span class="faint">在持仓详情里点「加仓 / 卖出 / 分红 / 校准」，每笔都会记入本机账本</span>' +
        '<div class="sheet-actions"><button class="btn btn-primary" data-action="add-trade" data-mode="buy" data-code="">＋ 记一笔买入</button><button class="btn btn-soft" data-action="add-holding">＋ 添加持仓</button></div></div></section>' +
        '<div class="fineprint">账本自动保存在本机；修改前会自动留存最近 5 个回滚点。</div></div>';
    }
    const rows = trades.map(function (t) {
      let amt = '';
      if (t.type === 'calibrate') amt = '校准为 ' + Q.fmtMoney(t.amount) + ' · 收益 ' + Q.fmtSignedMoney(t.profit);
      else if (t.type === 'sell') amt = '-' + Q.fmtMoney(t.amount);
      else if (t.type === 'dividend') amt = (t.amount >= 0 ? '+' : '-') + Q.fmtMoney(Math.abs(t.amount));
      else amt = '+' + Q.fmtMoney(t.amount);
      const cls = t.type === 'sell' ? 'down' : (t.type === 'buy' || t.type === 'dividend' ? 'up' : 'accent');
      return '<article class="trade-card"><div class="trade-main">' +
        '<div class="trade-top"><span class="tag ' + (t.type === 'sell' ? 'down' : (t.type === 'buy' ? 'up' : 'accent')) + '">' + Q.esc(tradeTypeLabel(t.type)) + '</span>' +
        '<span class="trade-name">' + Q.esc(fundName[t.code] || t.code) + '</span><span class="row-code">' + Q.esc(t.code) + '</span></div>' +
        '<div class="trade-sub"><span>' + Q.esc(t.date || '—') + '</span>' + (t.note ? '<span> · ' + Q.esc(t.note) + '</span>' : '') + '</div></div>' +
        '<div class="trade-right"><span class="trade-amt numeric ' + cls + '">' + amt + '</span>' +
        '<button class="link-btn danger-text" data-action="ask-delete-trade" data-id="' + Q.esc(t.id) + '">删除</button></div></article>';
    }).join('');
    return '<div class="stack">' +
      '<section class="card tight"><div class="card-title-row"><h3 class="card-title">交易流水 <small>' + trades.length + ' 笔</small></h3><button class="btn btn-primary btn-sm" data-action="add-trade" data-mode="buy" data-code="">＋ 记一笔</button></div>' +
      '<div class="card-note note-top">买入 / 卖出 / 分红 / 校准按日期顺序重算持仓；删除流水后持仓会自动回滚重算。</div></section>' +
      '<section class="trade-list">' + rows + '</section>' +
      '<div class="fineprint">账本自动保存在本机；修改前会自动留存最近 5 个回滚点。</div></div>';
  }
  function renderHoldings() {
    if (state.holdView === 'trades') return renderTradesView();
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
        '<div class="segmented compact" role="group"><button class="' + (state.holdView === 'holdings' ? 'active' : '') + '" data-action="set-hold-view" data-view="holdings">持仓</button><button class="' + (state.holdView === 'trades' ? 'active' : '') + '" data-action="set-hold-view" data-view="trades">流水</button></div>' +
        '<button class="btn btn-primary btn-sm" data-action="add-holding">＋ 添加持仓</button>' +
      '</div>' +
      (funds.length ? '<div class="hold-sort-row"><div class="quick-chips">' + chips.map(function (c) {
        return '<button class="chip-btn' + (sort === c[0] ? ' active' : '') + '" data-action="hold-sort" data-sort="' + c[0] + '">' + c[1] + '</button>';
      }).join('') + '</div><span class="hold-count">' + funds.length + ' 只 · 点击管理</span></div>' : '') +
      (rows ? '<section class="card flush">' + rows + '</section>' :
        '<section class="card"><div class="empty-state"><div class="empty-icon">' + ICONS.holdings + '</div>还没有持仓<br><span class="faint">点「添加持仓」录入第一只基金，或在行情里点「加入持仓」</span>' +
        '<div class="sheet-actions"><button class="btn btn-primary" data-action="add-holding">＋ 添加第一只持仓</button></div></div></section>') +
      '<section class="card tight"><div class="note-box"><b>估算说明：</b>今日估算 = Σ 持仓金额 × 估算涨跌幅。每只持仓可选跟踪场内 ETF、纳指100、板块近似或不估值；非官方净值，实际以支付宝为准。加减仓、分红、校准后账本会自动重算并立即更新操作单。</div></section>' +
      '<div class="fineprint">账本自动保存在本机；每次修改前会自动留存回滚点，可在设置里撤销。</div>' +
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
  const GATE_LABEL = { CONFIG: '目标配置', DATA: '数据审计', DEFENSE: '防守档', CONFLICT: '同基金冲突', FEE: '费用冷却', ENTRY: '买入逻辑', RR: '盈亏比', BUDGET: '现金/预算', CAP: '集中度上限', RISK: '风险预算', MAX_ORDERS: '单日笔数' };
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
      lockHtml += '<div class="lock-box"><b>执行窗口：</b>当前不在 14:30–15:00 决策窗口，已标为「预排」；14:30 后刷新重算，并请自行到支付宝手动操作。</div>';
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
    return '<article class="blocked-card">' +
      '<span class="blocked-x">' + ICONS.x + '</span>' +
      '<div class="blocked-main"><div class="blocked-name-line"><span class="blocked-name">' + Q.esc(o.name) + '</span><span class="row-code">' + Q.esc(o.code) + '</span><span class="tag warn">' + Q.esc(GATE_LABEL[o.gate] || o.gate || 'GATE') + ' Gate</span></div>' +
      '<div class="blocked-reason">' + Q.esc(o.blockReason || o.reason || '') + '</div></div>' +
      '<div class="blocked-right"><span class="blocked-diff accent">' + Q.fmtSignedMoney(diff) + '</span><span class="blocked-amt">低配差额</span></div>' +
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
      row('代理K线覆盖', cov.covered + ' / ' + cov.total + ' 只（≥60 根）' + (cov.covered < cov.total ? ' · 未覆盖的只阻止买入，不影响卖出' : '')) +
      row('决策窗口', Q.esc(pr.windowStatus || '—')) +
      row('再平衡带宽', '≥ ' + Q.fmtFixed(p.band, 1) + ' 个百分点') +
      row('最小差额 / 单笔最低', '≥ ¥' + Q.fmtFixed(p.minDiff, 0) + ' / ¥' + Q.fmtFixed(p.minTrade, 0)) +
      row('单日最多笔数', Q.fmtInt(p.maxOrders) + ' 笔（卖单优先，不因上限丢弃）') +
      row('持有期保护', p.feeGuardDays <= 0 ? '<b>已关闭</b>（仅提示赎回费，不冻结算单）' : '<b>硬保护 ' + Q.fmtInt(p.feeGuardDays) + ' 天</b>') +
      row('QDII 窗口', '仅周五 14:30–15:00 处理') +
      row('买入预算', '¥' + Q.fmtFixed(pr.buyBudget, 2) + '（' + (pr.budgetBlockReason ? '<b>已阻断</b>：' + Q.esc(pr.budgetBlockReason) : '权益缺口与可用现金取小' + (pr.budgetReduced ? ' · 已折减：' + Q.esc(pr.budgetReduceReason || '') : '')) + '）') +
      row('最低保留现金', '¥' + Q.fmtFixed(Q.num(pr.minCashReserve), 2) + '（目标权益 = (总资产 − 保留现金) × 档位比例）') +
      row('风控历史', '本机每日总资产点 ' + Q.fmtInt(pr.assetPointCount || 0) + ' 天（仅用今天之前的历史点，不读旧操作单/演示资金）') +
      row('回撤 / 日周月亏损', '回撤 ' + (Q.finite(pr.drawdownPct) ? Q.fmtFixed(pr.drawdownPct, 1) + '%' : '—') + ' / 日 ' + (Q.finite(pr.dailyPnlPct) ? Q.fmtFixed(pr.dailyPnlPct, 1) + '%' : '—') + ' · 周 ' + (Q.finite(pr.weeklyPnlPct) ? Q.fmtFixed(pr.weeklyPnlPct, 1) + '%' : '—') + ' · 月 ' + (Q.finite(pr.monthlyPnlPct) ? Q.fmtFixed(pr.monthlyPnlPct, 1) + '%' : '—')) +
      row('回撤熔断', '回撤≥5% 当日买入预算减半；≥10% 暂停买入；≥15% 熔断（当日禁买 + 5 个交易日冷静期）' + (pr.circuitBreakerUntil ? ' · <b>冷静期至 ' + Q.esc(pr.circuitBreakerUntil) + '</b>' : '')) +
      row('亏损限额', '日 ' + Q.fmtFixed(Q.num(p.dailyLossLimitPct) * 100, 1) + '% 禁买 · 周 ' + Q.fmtFixed(Q.num(p.weeklyLossLimitPct) * 100, 1) + '% 预算减半 · 月 ' + Q.fmtFixed(Q.num(p.monthlyLossLimitPct) * 100, 1) + '% 禁买') +
      row('单笔 / 日风险上限', Q.fmtFixed(riskPer * 100, 2) + '% / ' + Q.fmtFixed(maxDailyRisk * 100, 2) + '% · 已占用 ' + Q.fmtFixed(Q.num(pr.riskUsedPct), 2) + '%（含止损+申赎费+跳空缓冲）') +
      row('单基金 / 簇上限', Q.fmtInt(p.maxFundPct) + '% / ' + Q.fmtInt(p.maxClusterPct) + '%') +
      row('止损 / 止盈纪律', p.enableShortTerm === false ? '<b>已关闭</b>' : '已启用 · 趋势/反转硬止损；+1R 卖 1/3、+2R 再卖剩余 1/2（按档记档不重复）；核心/价值仅逻辑复核') +
      row('可用现金', '¥' + Q.fmtFixed(p.cash, 2) + '（卖出回款到账前不计入）');
  }
  function planSummaryForCopy(pr) {
    return {
      ruleVersion: pr.ruleVersion, date: pr.date, generatedAt: pr.generatedAt, band: pr.band,
      targetRatio: pr.targetRatio, totalAssets: pr.totalAssets, cash: pr.cash, targetEquity: pr.targetEquity,
      dataStatus: pr.dataStatus, dataReasons: pr.dataReasons, windowStatus: pr.windowStatus, actionable: pr.actionable,
      klineCoverage: pr.klineCoverage,
      buyTotal: pr.buyTotal, sellTotal: pr.sellTotal, executableCount: pr.executableCount, prescheduleCount: pr.prescheduleCount,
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
    lines.push('总资产 ¥' + Q.fmtFixed(pr.totalAssets, 2) + ' · 可用现金 ¥' + Q.fmtFixed(pr.cash, 2) + ' · 目标权益 ¥' + Q.fmtFixed(pr.targetEquity, 2) + '（' + (pr.targetRatio * 100).toFixed(0) + '%）');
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
    lines.push('提示：本操作单只在本机复算，不会自动下单；请自行到支付宝手动复核操作。');
    return lines.join('\n');
  }
  function renderAction() {
    const pr = state.planResult;
    if (!pr) return '<div class="stack"><section class="card"><div class="empty-state"><div class="empty-icon">' + ICONS.action + '</div>等待行情与账本数据…<br><span class="faint">请先刷新行情</span></div></section></div>';
    if (!pr.ok) {
      const noHoldings = !((state.data.config || {}).holdings || []).length;
      return '<div class="stack">' +
        '<section class="card"><div class="empty-state"><div class="empty-icon">' + ICONS.action + '</div><b>' + Q.esc(pr.error || '暂时无法生成操作单') + '</b><br><span class="faint">' + (noHoldings ? '操作单需要至少一只持仓；先添加持仓并设置可用现金与目标权重。' : '请检查可用现金、目标权重与行情快照后重试。') + '</span>' +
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
          '<div class="asset-cell"><div class="k">总资产</div><div class="v">' + Q.fmtMoney(pr.totalAssets) + '</div><div class="s">持仓 + 可用现金</div></div>' +
          '<button class="asset-cell asset-btn" data-action="open-plan-settings" aria-label="修改可用现金"><div class="k">可用现金 <span class="edit-hint">修改 ›</span></div><div class="v">' + Q.fmtMoney(pr.cash) + '</div><div class="s">卖出回款到账前不计入</div></button>' +
          '<div class="asset-cell"><div class="k">目标权益</div><div class="v">' + Q.fmtMoney(pr.targetEquity) + '</div><div class="s">' + (pr.targetRatio * 100).toFixed(0) + '% · 进攻/中性/防守三档</div></div>' +
          '<div class="asset-cell"><div class="k">买入预算</div><div class="v">' + Q.fmtMoney(pr.buyBudget) + '</div><div class="s">权益缺口与现金取小</div></div>' +
        '</div>' +
        '<div class="plan-band-reason">' + Q.esc(pr.bandReason) + '</div>' +
        '<div class="plan-window-row"><span class="pill info"><i class="dot"></i>' + Q.esc(pr.windowStatus) + '</span><span class="pill neutral">' + ICONS.lock + '仅复算 · 不自动下单</span><button class="link-btn" data-action="open-plan-settings">规则与目标 ' + ICONS.chevron + '</button><button class="link-btn" data-action="open-order-log">操作记录 ' + logCount + ' ' + ICONS.chevron + '</button></div>' +
        '<div class="readonly-note">' + ICONS.info + '<div>本页只在本机按桌面 v3.7 口径复算（规则 v3.6），不会向支付宝/券商提交订单。' + (pr.actionable ? '当前处于决策窗口，请自行到支付宝手动复核操作。' : '未到决策窗口时订单仅为预排，14:30 后刷新确认。') + '</div></div>' +
      '</section>' +
      (notices.length ? '<section class="card notice-card">' + noticeHtml + '</section>' : '') +
      '<div class="section-head"><h2>精确订单</h2><span class="card-note">可执行 ' + pr.executableCount + ' · 预排 ' + pr.prescheduleCount + ' · 冻结 ' + pr.lockedCount + ' · 待复核 ' + pr.reviewCount + '</span></div>' +
      ordersHtml + blockedHtml +
      '<div class="section-head"><h2>目标配置对照</h2><span class="card-note">目标 = (总资产 − 保留现金) × ' + (pr.targetRatio * 100).toFixed(0) + '% × 目标权重</span></div>' +
      '<section class="card">' + renderTargets(pr) + '</section>' +
      '<div class="section-head"><h2>规则核对 · v3.6</h2><span class="card-note">实际生效参数 · 点右上角盾牌可改</span></div>' +
      '<section class="card"><div class="rules-list">' + renderRules(pr) + '</div>' +
        '<details class="raw-details"><summary><span>查看本次复算摘要（JSON）</span>' + ICONS.chevronDown + '</summary><pre class="raw-json">' + Q.esc(JSON.stringify(planSummaryForCopy(pr), null, 2)) + '</pre></details>' +
      '</section>' +
      '<div class="fineprint">操作单仅作个人研究与决策参考，不构成投资建议；场外基金 15:00 前提交按当日净值确认，实际以支付宝为准。</div>' +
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
    R.scanning = true; R.scanError = '';
    if (state.tab === 'research') renderAll(false);
    try {
      if (!window.QPResearch) throw new Error('研究模块未加载');
      const targets = window.QPResearch.buildSignalTargets(state.data.config || {}, state.data.watchlist || []);
      if (!targets.length) { R.signals = []; R.scanAt = Q.timeStr(new Date()); R.scanning = false; if (state.tab === 'research') renderAll(false); return; }
      const res = await window.QPResearch.scanTargets(targets);
      res.sort(function (a, b) { return (b.ok ? 1 : 0) - (a.ok ? 1 : 0) || (b.score || 0) - (a.score || 0); });
      R.signals = res; R.scanAt = Q.timeStr(new Date());
    } catch (e) { R.scanError = String((e && e.message) || e); }
    R.scanning = false;
    if (state.tab === 'research') renderAll(false);
  }

  async function startBacktest(force) {
    const B = state.research.backtest;
    if (B.loading) return;
    B.loading = true; B.error = '';
    if (B.bars && !force) { runBacktestCompute(); B.loading = false; if (state.tab === 'research') renderAll(false); return; }
    if (state.tab === 'research') renderAll(false);
    try {
      if (!window.QPResearch) throw new Error('研究模块未加载');
      const kl = await Q.fetchKline('1.000300', 'sh000300', 'sh000300', 320);
      if (!kl || !kl.bars || kl.bars.length < 40) throw new Error((kl && kl.error) || '沪深300 K线不足 40 根，稍后重试');
      B.bars = kl.bars; B.barsSource = kl.source || '';
      B.cache = {};
      runBacktestCompute();
    } catch (e) { B.error = '回测数据获取失败：' + String((e && e.message) || e) + '（可稍后重试或切换网络）'; }
    B.loading = false;
    if (state.tab === 'research') renderAll(false);
  }
  function runBacktestCompute() {
    const B = state.research.backtest;
    if (!B.bars || !window.QPResearch) return;
    B.cache = {};
    B.cache[B.strategy] = window.QPResearch.backtest(B.bars, B.strategy, 0.0025);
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
    let svg = '<svg class="bt-chart" viewBox="0 0 ' + W + ' ' + H + '" role="img" aria-label="策略与沪深300资金曲线">' + grid;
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
      if (res && res.ok) { R.news = res; R.newsAt = Q.timeStr(new Date()); }
      else { R.newsError = (res && res.error) || '资讯暂不可用'; if (!R.news) R.news = { ok: false, items: [], source: '' }; }
    } catch (e) { R.newsError = String((e && e.message) || e); }
    R.newsLoading = false;
    if (state.tab === 'research') renderAll(false);
  }

  function renderResearch() {
    const R = state.research;
    const modes = [['signals', '信号'], ['backtest', '回测'], ['review', '复盘'], ['news', '资讯']];
    const seg = '<div class="segmented research-seg" role="group" aria-label="研究模块">' + modes.map(function (m) {
      return '<button class="' + (R.mode === m[0] ? 'active' : '') + '" data-action="research-mode" data-mode="' + m[0] + '" aria-pressed="' + (R.mode === m[0]) + '">' + m[1] + '</button>';
    }).join('') + '</div>';
    let body = '';
    if (R.mode === 'signals') body = renderSignals();
    else if (R.mode === 'backtest') body = renderBacktest();
    else if (R.mode === 'review') body = renderReview();
    else body = renderNews();
    return '<div class="stack">' + seg + body + '</div>';
  }

  function renderSignals() {
    const R = state.research;
    if (R.scanning) return '<section class="card"><div class="empty-state"><div class="empty-icon">' + ICONS.research + '</div>正在扫描自选与持仓代理 K 线…<br><span class="faint">并发 3 路，腾讯/东财/新浪依次兜底</span></div></section>';
    if (R.scanError && !R.signals) return '<section class="card"><div class="empty-state"><div class="empty-icon">' + ICONS.alert + '</div>' + Q.esc(R.scanError) + '<div class="sheet-actions"><button class="btn btn-primary" data-action="research-scan">' + ICONS.refresh + '重新扫描</button></div></div></section>';
    const list = R.signals || [];
    const okList = list.filter(function (x) { return x.ok; });
    const badList = list.filter(function (x) { return !x.ok; });
    let html = '<section class="card"><div class="card-title-row"><div><h3 class="card-title">信号中心</h3><span class="card-note">' + (R.scanAt ? '扫描 ' + Q.esc(R.scanAt) : '技术面评分') + ' · 成功 ' + okList.length + ' / ' + list.length + '</span></div>' +
      '<button class="btn btn-soft btn-sm" data-action="research-scan"' + (R.scanning ? ' disabled' : '') + '>' + ICONS.refresh + (R.scanning ? '扫描中' : '重新扫描') + '</button></div>' +
      '<div class="card-note">口径：MA5/10/20/60 + MACD + RSI14 简化版；持仓基金用对应 ETF/指数代理 K 线并明确标注。评分偏多 ≥70、偏空 ≤40；仅作研究提示，不自动下单。</div>' +
      (R.scanError ? '<div class="warn-box">' + Q.esc(R.scanError) + '</div>' : '') + '</section>';
    if (!list.length && !R.scanError) return html + '<section class="card"><div class="empty-state">自选与代理标的为空<br><span class="faint">先在行情页添加自选或在持仓里配置 ETF 代理</span></div></section>';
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
    const strats = ['趋势波段', '20日突破', '回踩均线'];
    const seg = '<div class="segmented bt-strat" role="group" aria-label="回测策略">' + strats.map(function (s) {
      return '<button class="' + (B.strategy === s ? 'active' : '') + '" data-action="research-backtest" data-strategy="' + s + '" aria-pressed="' + (B.strategy === s) + '">' + s + '</button>';
    }).join('') + '</div>';
    let html = '<section class="card"><div class="card-title-row"><div><h3 class="card-title">策略回测</h3><span class="card-note">沪深300 日线 · 固定参数 · T+1</span></div>' +
      '<button class="btn btn-soft btn-sm" data-action="research-bt-run"' + (B.loading ? ' disabled' : '') + '>' + ICONS.refresh + (B.loading ? '加载中' : '重新回测') + '</button></div>' +
      seg +
      '<div class="note-box note-top"><b>防过拟合：</b>三套预设策略参数写死，不做参数寻优；前 70% 样本内、后 30% 样本外单独看。每次改动规则后都重新做样本外验证，不要只看总收益。历史回测不代表未来。</div></section>';
    if (B.loading) return html + '<section class="card"><div class="empty-state">正在获取沪深300 K线并回测…<br><span class="faint">最多 320 根日K · 腾讯/东财/新浪兜底</span></div></section>';
    if (B.error) return html + '<section class="card"><div class="empty-state"><div class="empty-icon">' + ICONS.alert + '</div>' + Q.esc(B.error) + '<div class="sheet-actions"><button class="btn btn-primary" data-action="research-bt-run">' + ICONS.refresh + '重试</button></div></div></section>';
    const r = B.cache[B.strategy];
    if (!r) return html + '<section class="card"><div class="empty-state">点击「重新回测」获取数据</div></section>';
    if (!r.ok) return html + '<section class="card"><div class="empty-state"><div class="empty-icon">' + ICONS.alert + '</div>' + Q.esc(r.error || '回测失败') + '</div></section>';
    const oosDiff = r.hasOos ? r.oosReturn - r.oosBenchReturn : NaN;
    const cells = [
      ['策略总收益', pctMetric(r.totalReturn), r.totalReturn],
      ['沪深300 同期', pctMetric(r.benchReturn), r.benchReturn],
      ['策略年化', pctMetric(r.annReturn), r.annReturn],
      ['最大回撤（策略）', pctMetric(-r.maxDrawdown), -r.maxDrawdown],
      ['最大回撤（基准）', pctMetric(-r.benchMaxDrawdown), -r.benchMaxDrawdown],
      ['夏普（rf 1.5%）', fmtMetric(r.sharpe, 2), r.sharpe],
      ['胜率 / 交易次数', (Q.finite(r.winRate) ? r.winRate.toFixed(0) + '%' : '—') + ' / ' + r.trades, r.winRate],
      ['样本交易日', r.days + ' 天', 0]
    ];
    html += '<section class="card"><div class="card-title-row"><h3 class="card-title">' + Q.esc(r.strategy) + ' · 回测结果</h3><span class="card-note">费用双边各 0.25%</span></div>' +
      '<div class="quote-grid">' + cells.map(function (c) {
        const cls = c[0] === '最大回撤（策略）' || c[0] === '最大回撤（基准）' ? 'fall' : (c[0].indexOf('收益') >= 0 || c[0] === '沪深300 同期' || c[0] === '策略年化' ? Q.clsOf(c[2]) : '');
        return '<div class="quote-cell"><div class="k">' + c[0] + '</div><div class="v ' + cls + '">' + c[1] + '</div></div>';
      }).join('') + '</div>' +
      '<div class="note-box note-top">区间：' + Q.esc(r.range || '—') + ' · 数据源 ' + Q.esc(B.barsSource || '—') + ' · 固定切分，无参数寻优</div></section>';
    if (r.hasOos) {
      html += '<section class="card"><div class="card-title-row"><h3 class="card-title">样本外检验（后 30%）</h3><span class="pill small ' + (oosDiff >= 0 ? 'pass' : 'warn') + '">' + (oosDiff >= 0 ? '跑赢基准' : '跑输基准') + '</span></div>' +
        '<div class="mini-stats">' +
          '<div class="mini-stat"><div class="k"><span>样本内前 70%</span></div><div class="v ' + Q.clsOf(r.isReturn) + '">' + pctMetric(r.isReturn) + '</div><div class="s">最大回撤 ' + pctMetric(-r.isMaxDrawdown) + ' · 基准 ' + pctMetric(r.isBenchReturn) + '</div></div>' +
          '<div class="mini-stat"><div class="k"><span>样本外后 30%</span></div><div class="v ' + Q.clsOf(r.oosReturn) + '">' + pctMetric(r.oosReturn) + '</div><div class="s">最大回撤 ' + pctMetric(-r.oosMaxDrawdown) + ' · 基准 ' + pctMetric(r.oosBenchReturn) + '</div></div>' +
          '<div class="mini-stat"><div class="k"><span>样本外超额</span></div><div class="v ' + Q.clsOf(oosDiff) + '">' + pctMetric(oosDiff) + '</div><div class="s">相对沪深300（第 ' + r.splitDay + ' 根切分）</div></div>' +
        '</div>' +
        (r.oosReturn < 0 && r.isReturn > 0 ? '<div class="warn-box">样本内盈利、样本外转亏：典型不稳定信号，优先视为过拟合风险，不要直接用于实盘。</div>' : '') +
        '<div class="card-note note-top">样本外段从未参与规则判断；若样本外明显弱于样本内，应降低仓位或放弃该策略，而不是回头调参数。</div></section>';
    }
    html += '<section class="card"><div class="card-title-row"><h3 class="card-title">资金曲线（起始 = 1.0）</h3><span class="card-note">策略 vs 沪深300</span></div>' +
      (backtestSvg(r) || '<div class="empty-state">暂无曲线</div>') +
      '<div class="bt-legend"><span><i class="lg-dot accent"></i>策略</span><span><i class="lg-dot muted"></i>沪深300</span>' + (r.hasOos ? '<span><i class="lg-dot warn"></i>样本切分线</span>' : '') + '</div>' +
      '<div class="card-note note-top">执行口径：日线收盘出信号 → 次日收盘执行（T+1），避免未来函数；双边各 0.25% 费用估算。场外基金还有 15:00 截止、T+1/QDII T+2 确认与赎回费约束。</div></section>';
    return html;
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
      html += '<div class="note-box note-top"><b>纪律核对：</b>' + (pr.dataStatus === 'PASS' ? '数据审计通过；' : '数据审计 ' + Q.esc(pr.dataStatus) + '，' + (reasons.length ? Q.esc(reasons[0]) : '请先核对数据') + '；') +
        (pr.actionable ? '可按清单逐笔手动复核；' : '当前不可直接执行，先核对原因；') + '不自动下单。</div>';
    }
    html += '</section>';
    html += '<section class="card"><div class="card-title-row"><h3 class="card-title">操作轨迹</h3><span class="card-note">' + logs.length + ' 条</span></div>';
    if (!logs.length) html += '<div class="empty-state">暂无操作记录<br><span class="faint">在操作页对订单标记「已核对 / 已执行 / 已跳过」后会汇总到这里</span></div>';
    else html += logs.map(function (x) {
      const o = x.order, lg = x.log;
      const st = ORDER_LOG_LABEL[lg.status] || lg.status || '—';
      const cls = lg.status === 'done' ? 'pass' : (lg.status === 'skipped' ? 'warn' : 'neutral');
      return '<div class="setting-row"><div class="setting-main"><div class="setting-title">' + (o.side === 'sell' ? '卖出' : '买入') + ' ' + Q.esc(o.name || '') + ' <span class="row-code">' + Q.esc(o.code || '') + '</span> <span class="pill small ' + cls + '">' + Q.esc(st) + '</span></div>' +
        '<div class="setting-desc">' + Q.fmtMoney(o.amount) + ' · ' + (lg.tradeId ? '已记一笔流水' : '未记流水') + ' · ' + Q.esc(lg.at ? fmtLocalTime(lg.at) : '') + '</div></div></div>';
    }).join('') + '</section>';
    html += '<section class="card"><div class="card-title-row"><h3 class="card-title">账本与数据质量</h3><span class="pill small ' + (s.dataComplete >= 5 ? 'pass' : 'warn') + '">完整度 ' + Q.esc(String(s.dataComplete == null ? '—' : s.dataComplete)) + '/5</span></div>' +
      '<div class="quote-grid">' +
        '<div class="quote-cell"><div class="k">持仓 / 流水</div><div class="v">' + ((cfg.holdings || []).length) + ' 只 · ' + trades.length + ' 笔</div></div>' +
        '<div class="quote-cell"><div class="k">累计持有收益</div><div class="v ' + Q.clsOf(Q.num(s.fundsProfit)) + '">' + Q.fmtSignedMoney(Q.num(s.fundsProfit)) + '</div></div>' +
        '<div class="quote-cell"><div class="k">代理K线覆盖</div><div class="v">' + (pr && pr.klineCoverage ? pr.klineCoverage.covered + ' / ' + pr.klineCoverage.total : '—') + '</div></div>' +
        '<div class="quote-cell"><div class="k">数据来源</div><div class="v">' + Q.esc(s.sourceSummary || '—') + '</div></div>' +
      '</div>' +
      (s.dataMissing ? '<div class="warn-box">缺失项：' + Q.esc(s.dataMissing) + '</div>' : '') +
      '<div class="card-note note-top">复盘只读本机操作记录与当前账本；每次修改账本前会自动留一个回滚点，可在设置页撤销最近一次修改。</div></section>';
    return html;
  }

  function renderNews() {
    const R = state.research;
    let html = '<section class="card"><div class="card-title-row"><div><h3 class="card-title">财经快讯</h3><span class="card-note">' + Q.esc((R.news && R.news.source) || '东方财富 / 新浪') + (R.newsAt ? ' · ' + Q.esc(R.newsAt) : '') + '</span></div>' +
      '<button class="btn btn-soft btn-sm" data-action="research-news-refresh"' + (R.newsLoading ? ' disabled' : '') + '>' + ICONS.refresh + (R.newsLoading ? '加载中' : '刷新') + '</button></div>' +
      '<div class="card-note">消息面只影响大盘评分中的 ±15 偏置项；快讯标题与摘要来自公开接口，点击条目在浏览器查看原文。</div></section>';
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
    const tradeCount = (pf.trades || []).length;
    const tsum = L.targetSum(plan.targets || []);
    const tSumOk = Math.abs(tsum - 100) <= 0.05 && (holdCount > 0);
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
          '<div class="mini-stat"><div class="k"><span>目标权重合计</span><span class="' + (tSumOk ? 'up' : 'accent') + '">' + (holdCount ? Q.fmtFixed(tsum, 1) + '%' : '—') + '</span></div><div class="v ' + (tSumOk ? '' : 'accent') + '">' + (holdCount ? (tSumOk ? '已平衡' : '需归一') : '未设置') + '</div><div class="s">持仓后合计应为 100%</div></div>' +
          '<div class="mini-stat"><div class="k"><span>最近回滚点</span></div><div class="v sm-val">' + (rb ? Q.esc(fmtLocalTime(rb.at).slice(5, 16)) : '暂无') + '</div><div class="s">' + (rb ? Q.esc(rb.reason || '') : '修改前自动留存') + '</div></div>' +
        '</div>' +
        '<div class="setting-row note-top"><div class="setting-main"><div class="setting-title">规则、目标权重与可用现金</div><div class="setting-desc">再平衡带宽、持有期保护、风险预算、单基/簇上限与每只基金的目标权重与策略类型</div></div>' +
        '<button class="btn btn-soft btn-sm" data-action="open-plan-settings">编辑</button></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">持仓与交易流水</div><div class="setting-desc">添加 / 加仓 / 卖出 / 分红 / 校准，全部在本机维护并自动重算</div></div>' +
        '<button class="btn btn-ghost btn-sm" data-action="go" data-tab="holdings">查看</button></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">撤销最近一次修改</div><div class="setting-desc">' + (rb ? '回滚点时间 ' + Q.esc(fmtLocalTime(rb.at)) + ' · 修改：' + Q.esc(rb.reason || '') : '还没有可撤销的修改') + '</div></div>' +
        '<button class="btn btn-ghost btn-sm" data-action="undo-last"' + (rb ? '' : ' disabled') + '>撤销</button></div>' +
      '</section>' +

      '<section class="card"><div class="card-title-row"><h3 class="card-title">与桌面同步</h3><span class="pill small ' + (syncInfo ? 'pass' : 'neutral') + '">' + (syncInfo ? '等待桌面连接' : '局域网直连') + '</span></div>' +
        '<div class="card-note">在同一 Wi-Fi 下与桌面端「枢机 QuantPivot」双向同步账本、目标权重、规则与自选；只走局域网，不上传云端，不同步 API Key。</div>' +
        (syncInfo ? '<div class="note-box note-top">同步服务已开启：<b>' + Q.esc(syncInfo.url || '') + '</b> · 配对码 <b>' + Q.esc(syncInfo.code || '') + '</b> · 约 ' + Math.max(0, Math.ceil((state.sync.expiresAt - Date.now()) / 1000)) + ' 秒后自动关闭</div>' : '') +
        '<div class="setting-row note-top"><div class="setting-main"><div class="setting-title">' + (syncInfo ? '查看配对码 / 关闭同步' : '开启同步') + '</div><div class="setting-desc">手机开临时端口并显示 6 位配对码（2 分钟自动关闭）；桌面端点「手机同步」输入配对码，先预览差异再确认合并</div></div>' +
        '<button class="btn ' + (syncInfo ? 'btn-soft' : 'btn-primary') + ' btn-sm" data-action="open-sync">' + (syncInfo ? '查看' : '开启') + '</button></div>' +
      '</section>' +

      '<section class="card"><div class="card-title-row"><h3 class="card-title">消息面与量能目标</h3><span class="card-note">进入大盘评分卡</span></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">消息面偏置（±15）</div><div class="setting-desc">' + (Q.num(cfg.newsBias) > 0 ? '+' : '') + Q.num(cfg.newsBias) + ' · 按国际/国内与行业消息主观修正，0 为中性</div></div>' +
        '<select class="mini-select" id="news-bias-select" data-change-action="news-bias-change" aria-label="消息面偏置">' +
          [-15, -10, -5, 0, 5, 10, 15].map(function (v) { return '<option value="' + v + '"' + ((Q.num(cfg.newsBias) || 0) === v ? ' selected' : '') + '>' + (v > 0 ? '+' : '') + v + '</option>'; }).join('') +
        '</select></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">量能目标（万亿）</div><div class="setting-desc">当前 ' + (Q.num(cfg.targetAmount) / 1e12).toFixed(2) + ' 万亿 · 用于量能维度打分</div></div>' +
        '<div class="inline-save"><input class="mini-input" id="target-amount-input" type="number" inputmode="decimal" step="0.05" min="0.1" max="100" value="' + (Q.num(cfg.targetAmount) / 1e12).toFixed(2) + '" aria-label="量能目标（万亿）"><button class="btn btn-soft btn-sm" data-action="save-target-amount">保存</button></div></div>' +
        '<div class="card-note note-top">评分为趋势/量能/宽度/情绪/均线五项加上消息面偏置；修改后立即重算总览与操作单。</div>' +
      '</section>' +

      '<section class="card"><div class="card-title-row"><h3 class="card-title">外观</h3><span class="card-note">当前：' + (state.themeResolved === 'dark' ? '深色' : '浅色') + '</span></div>' +
        '<div class="segmented" role="group" aria-label="主题模式">' +
          [['system', '跟随系统'], ['light', '浅色'], ['dark', '深色']].map(function (t) {
            return '<button class="' + (theme === t[0] ? 'active' : '') + '" data-action="set-theme" data-theme="' + t[0] + '" aria-pressed="' + (theme === t[0]) + '">' + t[1] + '</button>';
          }).join('') +
        '</div>' +
        '<div class="card-note note-top">浅 / 深色沿用桌面端「枢机」视觉：浅色毛玻璃卡片 + 橙色强调；A股红涨绿跌并带 +/- 号。</div>' +
      '</section>' +

      '<section class="card"><div class="card-title-row"><h3 class="card-title">行情与数据源</h3><span class="pill small ' + (state.refreshing ? 'warn' : 'pass') + '">' + (state.refreshing ? '刷新中' : '可刷新') + '</span></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">行情快照</div><div class="setting-desc">' + Q.esc(phase) + ' · 更新 ' + Q.esc(lastTime) + (state.fromCache ? ' · 缓存' : '') + '</div></div>' +
        '<button class="btn btn-soft btn-sm" data-action="refresh">' + ICONS.refresh + '刷新</button></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">自动刷新间隔</div><div class="setting-desc">仅前台可见时按间隔自动刷新；含大盘、持仓估值与代理 K 线</div></div>' +
        '<select class="mini-select" id="refresh-sec-select" data-change-action="refresh-sec-change" aria-label="自动刷新间隔">' +
          [30, 60, 120, 300].map(function (v) { return '<option value="' + v + '"' + ((Q.num(cfg.refreshSec) || 60) === v ? ' selected' : '') + '>' + (v < 60 ? v + ' 秒' : (v / 60) + ' 分钟') + '</option>'; }).join('') +
        '</select></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">数据完整度</div><div class="setting-desc">' + (s ? Q.fmtInt(s.dataComplete) + '/5' + (s.dataMissing ? ' · 缺 ' + Q.esc(s.dataMissing) : ' · 五项齐全') : '尚未获取') + '</div></div>' +
        (pr ? '<span class="pill small ' + dataCls(pr.dataStatus) + '">' + pr.dataStatus + '</span>' : '') + '</div>' +
        (s && s.warnings ? '<div class="warn-box">' + Q.esc(s.warnings) + '</div>' : '') +
        '<div class="source-list">' +
          '<div class="source-item"><span class="source-badge">东方财富</span><span>指数 / 板块 / 日K线 / 涨跌停池 / 涨跌分布（主数据源）</span></div>' +
          '<div class="source-item"><span class="source-badge">腾讯</span><span>场内 ETF 报价 / 持仓代理K线 / 自选与搜索 / 美股指数 / 场外基金最新净值</span></div>' +
          '<div class="source-item"><span class="source-badge">新浪</span><span>纳指100 / 行业概念兜底 / 指数行情兜底</span></div>' +
        '</div>' +
        '<div class="card-note note-top">接口限流或失败时自动降级并提示；代理K线用于数据审计与短线止损止盈，不足 60 根只阻止该基金买入。</div>' +
      '</section>' +

      '<section class="card"><div class="card-title-row"><h3 class="card-title">备份与恢复</h3><span class="card-note">JSON · 仅本机 / 换机迁移</span></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">导出本机备份</div><div class="setting-desc">完整账本（基金档案、期初快照、买卖/分红/校准流水）、目标权重、规则、自选与外观；不含任何 API Key</div></div>' +
        '<button class="btn btn-soft btn-sm" data-action="export-backup">' + ICONS.download + '导出</button></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">导入备份</div><div class="setting-desc">经系统文件选择器读取 JSON；导入前自动留存回滚点，导入后立即重算账本与操作单</div></div>' +
        '<button class="btn btn-ghost btn-sm" data-action="import-backup">' + ICONS.upload + '导入</button></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">恢复内置初始账本</div><div class="setting-desc">用安装包内置的 2026-12-30 示例账本（3 只示例持仓、目标权重、自选与规则）覆盖本机；可撤销</div></div>' +
        '<button class="btn btn-danger btn-sm" data-action="ask-reset">' + ICONS.trash + '恢复</button></div>' +
        '<div class="setting-row"><div class="setting-main"><div class="setting-title">清空账本重新开始</div><div class="setting-desc">清空持仓、流水、目标权重、自选与现金，回到空白建账；可撤销</div></div>' +
        '<button class="btn btn-danger btn-sm" data-action="ask-clear">清空</button></div>' +
        '<div class="card-note note-top">日常不需要导入导出：数据直接保存在应用私有目录，退出后保留；备份仅用于换机迁移或额外留存。</div>' +
      '</section>' +

      '<section class="card"><div class="card-title-row"><h3 class="card-title">高级数据源 Key</h3><span class="card-note">Keystore 加密</span></div>' +
        '<div class="card-note">同花顺 / Tushare Key 为可选进阶数据源预留。Key 使用 Android Keystore（AES-GCM）加密保存在本机，不写入备份、不参与同步、不上传；当前版本行情与操作单不依赖它们。</div>' +
        '<div class="secret-list">' + secretRow('ths', '同花顺金融数据 Key') + secretRow('tushare', 'Tushare Token') + '</div>' +
      '</section>' +

      '<section class="card"><div class="about-head"><img class="about-logo" src="logo.png" alt="QuantPivot"><div><div class="about-title">枢机 QuantPivot</div><div class="about-sub">Android 独立版 v' + APP_VERSION + ' · 构建 ' + Q.esc(String(dev.versionCode || '1')) + '</div></div></div>' +
        '<div class="about-desc">独立离线 WebView 壳 + Java 数据桥 + 移动端 H5；账本、规则与操作单全部在手机本机完成，不依赖桌面端或导入导出。与桌面端 v3.7 同口径复算大盘评分卡、持仓代理K线审计、止损止盈矩阵与规则 v3.6 操作单（含目标配置校验、最低保留现金、回撤/日周月亏损预算闸门、回撤 15% 熔断与 5 个交易日冷静期、分批止盈记档）。新增研究页：信号中心、固定参数防过拟合回测、复盘与财经快讯，以及交互日K线和基金前十大穿透。</div>' +
        '<div class="rules-list note-top">' +
          '<div class="rule-row"><div class="rule-k">设备</div><div class="rule-v">' + Q.esc([dev.manufacturer, dev.model].filter(Boolean).join(' ') || 'Android') + ' · Android ' + Q.esc(dev.android || '—') + '</div></div>' +
          '<div class="rule-row"><div class="rule-k">版本</div><div class="rule-v">v' + Q.esc(dev.versionName || APP_VERSION) + '（versionCode ' + Q.esc(String(dev.versionCode || '1')) + '）</div></div>' +
          '<div class="rule-row"><div class="rule-k">桌面仓库</div><div class="rule-v">github.com/XMLRXXX/quant-pivot</div></div>' +
          '<div class="rule-row"><div class="rule-k">数据与隐私</div><div class="rule-v">持仓 / 流水 / 规则 / 自选仅保存在本机；无账号、无云端上传；局域网同步由你手动发起；不会自动下单</div></div>' +
        '</div>' +
        '<div class="fineprint">本软件仅用于个人研究与决策参考，不构成投资建议。市场有风险，交易请以支付宝 / 基金公司最终确认结果为准。</div>' +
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
      '<div class="card-note note-top">点击任意 K 线或使用按钮切换日期；只展示最近 60 根，数据源 ' + Q.esc(K.source || '—') + '；前复权日K，仅供研究。</div></section>' +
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
    state.sheet = { type: 'confirm-reset', kind: kind || 'reset', id: id || '' };
    renderSheet();
  }
  function isWatched(item) {
    const list = state.data.watchlist || [];
    return list.some(function (x) { return x.market === item.market && String(x.code).toUpperCase() === String(item.code).toUpperCase(); });
  }
  function renderSheet() {
    const root = $('sheet-root');
    if (!state.sheet) { root.innerHTML = ''; return; }
    const sh = state.sheet;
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
      '<section class="card tight note-top"><div class="note-box">' + (isFund ? '场外基金展示最新已披露净值，非实时估值；申赎以 15:00 前提交及基金公司确认净值为准。' : '行情来自公开接口，可能存在延迟；红涨绿跌并带 +/- 号，仅供研究参考。') + '</div></section>' +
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
        '<div class="card-note note-top">来源：天天基金季报 · 截止 ' + Q.esc(top.cutoff || '最新披露') + (top.proxyEtf ? ' · 该基金通过对应 ETF 持有股票，此处展示 ETF 前十大' : '') + (feeder ? ' · 本基金直接持股占比过低，请以对应 ETF 披露为准' : '') + '；季报披露有滞后，非实时持仓，不构成投资建议。</div></section>';
    } else top10Html = '<section class="card tight note-top"><div class="card-title-row"><h3 class="card-title">前十大股票穿透</h3><span class="pill small neutral">暂无</span></div><div class="card-note">' + Q.esc(top ? (top.error || '基金季报尚未披露前十大持仓') : '打开持仓后自动获取') + '</div></section>';
    const html = '<div class="quote-hero"><div class="quote-name-line"><span class="quote-name">' + Q.esc(f.name) + '</span><span class="tag ' + (f.quoteKind === '场内ETF' ? 'info' : (f.quoteKind === '不估值' ? '' : 'accent')) + '">' + Q.esc(f.basis || f.quoteKind || '估算') + '</span></div>' +
        '<div class="quote-code">' + Q.esc(f.code) + ' · ' + Q.esc(f.group || '未分组') + ' · 流水 ' + trades.length + ' 笔</div>' +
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
        '<div class="quote-cell"><div class="k">目标配置 / 差额</div><div class="v">' + (tr ? Q.fmtMoney(tr.targetAmount) + ' · ' + Q.fmtSignedMoney(diff) : '未配置') + '</div></div>' +
        '<div class="quote-cell"><div class="k">代理K线（≥60根）</div><div class="v">' + Q.esc(klineText) + '</div></div>' +
        '<div class="quote-cell"><div class="k">持有成本估算</div><div class="v">' + Q.fmtMoney(cost > 0 ? cost : 0) + '</div></div>' +
      '</div>' +
      top10Html +
      '<div class="fund-actions">' +
        '<button class="btn btn-soft btn-sm" data-action="open-kline" data-market="jj" data-code="' + Q.esc(f.code) + '" data-name="' + Q.esc(f.name || '') + '">查看代理K线</button>' +
        '<button class="btn btn-soft btn-sm" data-action="open-trade-form" data-mode="buy" data-code="' + Q.esc(f.code) + '">＋ 加仓</button>' +
        '<button class="btn btn-ghost btn-sm" data-action="open-trade-form" data-mode="sell" data-code="' + Q.esc(f.code) + '">卖出 / 减仓</button>' +
        '<button class="btn btn-ghost btn-sm" data-action="open-trade-form" data-mode="dividend" data-code="' + Q.esc(f.code) + '">分红再投</button>' +
        '<button class="btn btn-ghost btn-sm" data-action="open-trade-form" data-mode="calibrate" data-code="' + Q.esc(f.code) + '">校准持仓</button>' +
        '<button class="btn btn-ghost btn-sm" data-action="open-holding-edit" data-mode="edit" data-code="' + Q.esc(f.code) + '">' + ICONS.settings + '编辑资料 / 估值映射</button>' +
        '<button class="btn btn-ghost btn-sm" data-action="toggle-watch-fund" data-code="' + Q.esc(f.code) + '">' + (watched ? '移出自选' : '加入自选') + '</button>' +
      '</div>' +
      '<section class="card tight note-top"><div class="note-box"><b>账本口径：</b>加仓 / 卖出 / 分红 / 校准都会生成交易流水并立即重算持仓与操作单；卖出按比例结转持有收益，回款到账后请手动校准可用现金。今日估算按估值映射计算，非官方净值。</div></section>';
    return { title: '持仓详情', sub: f.code + ' · ' + (f.group || '未分组'), html: html };
  }
  function renderConfirmSheet(sh) {
    const kind = (sh && sh.kind) || 'reset';
    if (kind === 'clear') {
      return {
        title: '清空账本重新开始？', sub: '清空本机持仓 / 流水 / 目标 / 自选 / 现金',
        html: '<div class="confirm-body">将清空本机的持仓、交易流水、目标权重、自选与可用现金，回到空白建账；规则参数保留默认值。<br><br>清空前会自动留存回滚点，可在设置中<b>撤销</b>。</div>' +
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
        html: '<div class="confirm-body">日期 <b>' + Q.esc(t.date) + '</b> · 金额 <b>' + Q.fmtMoney(t.amount) + '</b>' + (t.type === 'calibrate' ? ' · 收益 ' + Q.fmtSignedMoney(t.profit) : '') + (t.note ? '<br>备注：' + Q.esc(t.note) : '') + '<br><br>删除后会按剩余流水重新计算持仓与操作单；删除前自动留存回滚点。</div>' +
          '<div class="sheet-actions"><button class="btn btn-ghost" data-action="close-sheet">取消</button><button class="btn btn-danger" data-action="confirm-delete-trade" data-id="' + Q.esc(t.id) + '">确认删除</button></div>'
      };
    }
    return {
      title: '恢复内置初始账本？',
      sub: '将覆盖本机持仓 / 流水 / 规则 / 自选',
      html: '<div class="confirm-body">将使用安装包内置的 <b>2026-12-30 示例账本</b>（3 只示例持仓、目标权重、6 个自选与默认规则）覆盖本机账本，并刷新行情重算。<br><br>恢复前会自动留存回滚点，可在设置中撤销。</div>' +
        '<div class="sheet-actions"><button class="btn btn-ghost" data-action="close-sheet">取消</button><button class="btn btn-danger" data-action="confirm-reset">确认恢复</button></div>'
    };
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
      title: '欢迎使用枢机 QuantPivot', sub: '首次启动 · 选择本机账本的起点',
      html: '<div class="onboard-hero"><img src="logo.png" alt="QuantPivot" class="about-logo"><div><b>独立运行的安卓基金决策台</b><br><span class="faint">账本、规则、操作单都在手机本机完成，不依赖桌面端或导入导出；只计算，不自动下单。</span></div></div>' +
        '<div class="onboard-option"><div class="onboard-t">载入内置示例账本</div><div class="onboard-d">载入 2026-12-30 的演示期初快照：3 只示例持仓（¥10,000.00）、目标权重合计 100%、现金 ¥8,000、6 个自选与默认规则。之后可随时增删改，也可在设置里一笔清空。</div>' +
        '<button class="btn btn-primary btn-block" data-action="onboard-seed">载入内置示例账本</button></div>' +
        '<div class="onboard-option"><div class="onboard-t">从空白开始建账</div><div class="onboard-d">不载入任何示例持仓、流水、目标与自选；只保留默认规则。按总览「开始建账」三步：设现金与目标权重 → 添加第一只持仓 → 刷新行情生成操作单。</div>' +
        '<button class="btn btn-ghost btn-block" data-action="onboard-blank">从空白开始</button></div>' +
        '<div class="card-note note-top">选择后立即写入本机；两种方式之后都可以在「设置 → 恢复内置初始账本 / 清空账本」互相切换。数据只保存在本机，不上传。</div>'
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
    if (vt === 'board') vtOpts.push(['board', '板块均值近似（旧版映射）']);
    const html = '<div class="form-grid">' +
        (isEdit ? '<div class="form-field"><div class="form-label">基金代码</div><div class="form-static">' + Q.esc(h.code) + '</div></div>' :
          fld('基金代码（6 位）', 'hf-code', h.code || '', 'inputmode="numeric" maxlength="6" placeholder="如 016452"')) +
        fld('基金名称', 'hf-name', h.name || '', 'placeholder="如 南方纳指100A"') +
        fld('分组 / 行业簇', 'hf-group', h.group || '', 'placeholder="如 纳指、电网设备、有色"') +
        '<div class="form-field"><label class="form-label" for="hf-valtype">今日估算方式</label><select class="form-input" id="hf-valtype" data-change-action="holding-val-change">' +
          vtOpts.map(function (o) { return '<option value="' + o[0] + '"' + (vt === o[0] ? ' selected' : '') + '>' + o[1] + '</option>'; }).join('') +
        '</select></div>' +
        '<div class="form-field vt-etf' + (vt === 'etf' ? '' : ' hidden') + '"><label class="form-label" for="hf-etfcode">跟踪场内 ETF 代码（6 位）</label><input class="form-input" id="hf-etfcode" inputmode="numeric" maxlength="6" placeholder="如 562720" value="' + Q.esc(h.etfCode || '') + '"></div>' +
        '<div class="form-field vt-etf' + (vt === 'etf' ? '' : ' hidden') + '"><label class="form-label" for="hf-etfname">ETF 名称（可选）</label><input class="form-input" id="hf-etfname" placeholder="如 电网设备ETF天弘" value="' + Q.esc(h.etfName || '') + '"></div>' +
        '<div class="form-field vt-board' + (vt === 'board' ? '' : ' hidden') + '"><label class="form-label" for="hf-boardname">板块名称</label><input class="form-input" id="hf-boardname" value="' + Q.esc(h.valuationName || '') + '" placeholder="如 科技均值"></div>' +
        fld('跟踪指数 / 业绩基准（可选）', 'hf-index', h.indexName || '', 'placeholder="如 纳斯达克100、中证电网设备主题"') +
        fld('代理 K 线代码（可选，6 位 ETF）', 'hf-proxy', h.proxyCode || '', 'inputmode="numeric" maxlength="6" placeholder="留空默认用跟踪 ETF；016452/011630 有内置代理"') +
        '<div class="form-hint">代理 K 线用于 ≥60 根数据审计、短线止损止盈与买入入场判断；不填则仅阻止该基金的可执行买入，不影响卖出。</div>' +
      '</div>' +
      (isEdit ? '' :
        '<div class="form-section"><div class="form-section-title">初始持仓（记入本机账本）</div><div class="form-grid">' +
          fld('持仓金额（元）', 'hf-amount', '', 'inputmode="decimal" placeholder="如 1000"') +
          fld('持有收益（元，可负）', 'hf-profit', '0', 'inputmode="decimal" placeholder="亏损填负数"') +
          fld('昨日收益（元，可选）', 'hf-yesterday', '0', 'inputmode="decimal"') +
        '</div><div class="form-hint">新持仓按今天作为真实建仓日（持有天数从今天起算）；已有持仓请用「加仓 / 校准」。若填写的代码在账本中已存在，将按加仓并校准处理。</div></div>') +
      '<div class="form-section"><div class="form-section-title">目标配置（可选）</div><div class="form-grid">' +
        fld('目标权重（%）', 'hf-target', tr ? Q.num(tr.weight) : '', 'inputmode="decimal" placeholder="留空暂不设目标"') +
        '<div class="form-field"><label class="form-label" for="hf-strategy">策略类型</label><select class="form-input" id="hf-strategy">' +
          [['', '自动判断'], ['core', '核心（不做价格硬止损）'], ['trend', '趋势（MA20/MACD 止损止盈）'], ['value', '价值/主动（逻辑复核）'], ['reversal', '反转（ATR 宽止损）']].map(function (o) {
            return '<option value="' + o[0] + '"' + (((tr && tr.strategyType) || '') === o[0] ? ' selected' : '') + '>' + o[1] + '</option>';
          }).join('') +
        '</select></div></div><div class="form-hint">已设目标权重时，全部持仓的权重合计应为 100%，可在「规则与目标」里一键归一。</div></div>' +
      '<div class="sheet-actions"><button class="btn btn-ghost" data-action="close-sheet">取消</button><button class="btn btn-primary" data-action="save-holding" data-mode="' + (isEdit ? 'edit' : 'new') + '" data-code="' + Q.esc(isEdit ? h.code : '') + '" data-board="' + Q.esc((sh.board || (isEdit && h.valuationType === 'board') ? (h.valuationBoard || '') : '')) + '">' + (isEdit ? '保存修改' : '添加到账本') + '</button></div>';
    return { title: isEdit ? '编辑持仓资料' : '添加持仓', sub: isEdit ? (h.code + ' · 名称、分组、估值映射与代理K线') : '录入基金资料、估值映射与初始持仓', html: html };
  }

  function renderTradeForm(sh) {
    const mode = sh.mode || 'buy';
    const pf = state.data.portfolio || {};
    const cfg = state.data.config || {};
    const today = L.todayStr();
    const titleMap = { buy: '加仓 / 买入', sell: '卖出 / 减仓', dividend: '分红再投', calibrate: '校准持仓' };
    let code = sh.code || '';
    const h = (cfg.holdings || []).filter(function (x) { return x.code === code; })[0];
    const pickHtml = code ? '<div class="form-field"><div class="form-label">基金</div><div class="form-static">' + Q.esc(h ? h.name : code) + ' <span class="row-code">' + Q.esc(code) + '</span></div></div>'
      : '<div class="form-field"><label class="form-label" for="trade-code">选择持仓基金</label><select class="form-input" id="trade-code">' + (cfg.holdings || []).map(function (x) { return '<option value="' + Q.esc(x.code) + '">' + Q.esc(x.name) + ' ' + Q.esc(x.code) + '</option>'; }).join('') + '</select></div>';
    const cur = h ? Q.num(h.amount) : 0;
    let amountLabel = '金额（元）';
    let amountVal = '';
    let extra = '';
    if (mode === 'sell') { amountLabel = '卖出金额（元）'; amountVal = cur.toFixed(2); }
    else if (mode === 'calibrate') {
      amountLabel = '校准后持仓金额（元）'; amountVal = cur.toFixed(2);
      extra = fld('校准后持有收益（元，可负）', 'trade-profit', h ? Q.num(h.holdingProfit).toFixed(2) : '0', 'inputmode="decimal"') +
        fld('校准后昨日收益（元，可选）', 'trade-yesterday', h ? Q.num(h.yesterdayPnl).toFixed(2) : '0', 'inputmode="decimal"');
    }
    let hint = '';
    if (mode === 'buy') hint = '加仓会增加持仓金额并记录一笔买入流水，持有收益不变；新增份额从今天起计算真实持有天数。';
    else if (mode === 'sell') {
      const plan = state.data.plan || {};
      hint = '当前持仓 ¥' + cur.toFixed(2) + '；卖出按比例结转持有收益，卖出回款<b>不自动计入可用现金</b>（到账后请到「规则与目标」手动校准现金）。' +
        (Q.num(plan.feeGuardDays) > 0 ? '当前持有期硬保护 ' + Q.num(plan.feeGuardDays) + ' 天：未满期的份额会在操作单中被冻结。' : '当前持有期保护已关闭（0 天）：卖单不冻结，仅提示赎回费。');
    } else if (mode === 'dividend') hint = '分红再投填正数（增加持仓金额）；现金分红转出填负数（减少持仓金额）。';
    else if (mode === 'calibrate') hint = '直接按支付宝实际持仓金额与持有收益校准本机账本；当天/历史流水保留，校准作为一笔独立流水记录。';
    const quick = mode === 'sell' ? '<div class="quick-chips note-top"><button class="chip-btn" data-action="fill-sell" data-ratio="0.333333">卖 1/3</button><button class="chip-btn" data-action="fill-sell" data-ratio="0.5">卖 1/2</button><button class="chip-btn" data-action="fill-sell" data-ratio="1">全部卖出</button></div>' : '';
    const html = '<div class="form-grid">' + pickHtml +
      '<div class="form-field"><label class="form-label" for="trade-date">日期</label><input class="form-input" id="trade-date" type="date" max="' + today + '" value="' + today + '"></div>' +
      fld(amountLabel, 'trade-amount', amountVal, 'inputmode="decimal" placeholder="' + (mode === 'dividend' ? '正数再投 / 负数转出' : '输入金额') + '"') +
      extra + '</div>' + quick +
      fld('备注（可选）', 'trade-note', '', 'placeholder="如 支付宝实际成交、分红到账"') +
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
    const html =
      '<div class="form-section"><div class="form-section-title">现金与目标权重</div>' +
        fld('可用现金（元）', 'plan-cash', Q.num(plan.cash).toFixed(2), 'inputmode="decimal"') +
        fld('最低保留现金（元，默认 0）', 'plan-mincash', Q.num(plan.minCashReserve).toFixed(2), 'inputmode="decimal"') +
        '<div class="form-hint">只填已结算可用现金；卖出回款到账后再手动改这里。最低保留现金不参与目标权益：目标权益 = (总资产 − 最低保留现金) × 档位比例，默认 0。</div>' +
        (holdings.length ? '<div class="target-edit-head"><span>持仓目标配置</span><span class="weight-sum ' + (Math.abs(sum - 100) <= 0.05 ? 'ok' : 'warn') + '" id="plan-weight-sum">合计 ' + Q.fmtFixed(sum, 2) + '%</span></div>' +
          '<div class="quick-chips"><button class="chip-btn" type="button" data-action="plan-weight" data-kind="normalize">一键归一 100%</button><button class="chip-btn" type="button" data-action="plan-weight" data-kind="equal">等权</button><button class="chip-btn" type="button" data-action="plan-weight" data-kind="market">按当前市值</button></div>' +
          '<div class="target-edit-list">' + rows + '</div>' :
          '<div class="empty-state">暂无持仓，添加持仓后可在这里设置目标权重与策略类型。</div>') +
      '</div>' +
      '<div class="form-section"><div class="form-section-title">再平衡与费用</div><div class="form-grid">' +
        fld('再平衡带宽（百分点）', 'plan-band', plan.band, 'inputmode="decimal"') +
        fld('最小差额（元）', 'plan-mindiff', plan.minDiff, 'inputmode="decimal"') +
        fld('单笔最低（元）', 'plan-mintrade', plan.minTrade, 'inputmode="decimal"') +
        fld('单日最多笔数', 'plan-maxorders', plan.maxOrders, 'inputmode="numeric"') +
        fld('持有期硬保护（天，0=关闭）', 'plan-feeguard', plan.feeGuardDays, 'inputmode="numeric"') +
      '</div><div class="form-hint">持有期保护 = 0 时不冻结卖单，仅提示赎回费；设为 7 等正数后，未满期的卖单会冻结。卖单优先，不因单日笔数上限被丢弃。</div></div>' +
      '<div class="form-section"><div class="form-section-title">档位权益比例（%）</div><div class="form-grid three">' +
        fld('进攻档', 'plan-attack', pctVal(plan.attackRatio, '100'), 'inputmode="decimal"') +
        fld('中性档', 'plan-neutral', pctVal(plan.neutralRatio, '85'), 'inputmode="decimal"') +
        fld('防守档', 'plan-defense', pctVal(plan.defenseRatio, '70'), 'inputmode="decimal"') +
      '</div><label class="check-row"><input type="checkbox" id="plan-defense-nobuy"' + (plan.defenseNoBuy !== false ? ' checked' : '') + '><span>防守档禁止主动买入（含低配补齐）</span></label></div>' +
      '<div class="form-section"><div class="form-section-title">止损止盈与风险预算</div>' +
        '<label class="check-row"><input type="checkbox" id="plan-short"' + (plan.enableShortTerm !== false ? ' checked' : '') + '><span>启用短线止损/止盈矩阵（趋势/反转硬止损，+1R/+2R 分批止盈）</span></label>' +
        '<label class="check-row"><input type="checkbox" id="plan-takeprofit"' + (plan.takeProfitEnabled !== false ? ' checked' : '') + '><span>开启分批止盈（+1R 卖 1/3、+2R 再卖剩余 1/2，按档记档不重复；MA10/高点回撤移动止盈）</span></label>' +
        '<div class="form-grid">' +
          fld('单笔风险上限（%）', 'plan-risk-trade', pctVal(plan.riskPerTradePct, '0.75'), 'inputmode="decimal"') +
          fld('单日风险上限（%）', 'plan-risk-day', pctVal(plan.maxDailyRiskPct, '2'), 'inputmode="decimal"') +
          fld('单基金上限（%）', 'plan-maxfund', Q.finite(Q.num(plan.maxFundPct)) ? Q.num(plan.maxFundPct) : '25', 'inputmode="decimal"') +
          fld('簇群上限（%）', 'plan-maxcluster', Q.finite(Q.num(plan.maxClusterPct)) ? Q.num(plan.maxClusterPct) : '35', 'inputmode="decimal"') +
        '</div><div class="form-hint">单笔风险 = 止损幅度 + 申购费 + 赎回费 + 1.5% 跳空缓冲；风险预算不足会阻止买入并标明 RISK Gate。回撤≥5% 买入预算减半、≥10% 暂停买入、≥15% 熔断 5 个交易日；日/周/月亏损限额按本机每日总资产点计算。</div></div>' +
      '<div class="sheet-actions sticky-actions"><button class="btn btn-ghost" data-action="close-sheet">取消</button><button class="btn btn-primary" data-action="save-plan-settings">保存全部修改</button></div>';
    return { title: '规则与目标', sub: '修改后立即重算操作单；保存前自动留回滚点', html: html };
  }

  function renderOrderExecForm(sh) {
    const o = findOrderById(sh.id);
    if (!o) return { title: '执行订单', sub: '', html: '<div class="empty-state">订单已失效，请关闭后刷新重算</div>' };
    const log = orderLogOf(o);
    const sideLabel = o.side === 'sell' ? '卖出' : '买入';
    const today = L.todayStr();
    const alreadyRecorded = log && log.tradeId;
    const actionLabel = sideLabel + ' ' + o.name + ' ' + o.code + ' · 操作单执行';
    return {
      title: alreadyRecorded ? '已执行并记一笔' : '确认已执行', sub: sideLabel + ' ' + o.name + ' ' + o.code + ' · 约 ¥' + Q.fmtFixed(o.amount, 2),
      html: '<div class="confirm-body">操作单金额 <b>¥' + Q.fmtFixed(o.amount, 2) + '</b>（' + Q.esc(ORDER_STATUS[o.status] ? ORDER_STATUS[o.status].label : o.status) + '）。本软件不会自动下单；请先到支付宝完成操作，再回来记录实际结果。</div>' +
        (alreadyRecorded ? '<div class="note-box note-top">已同步记入交易流水（流水 ID ' + Q.esc(log.tradeId) + '，' + Q.esc(fmtLocalTime(log.at)) + '）。</div>' +
          '<div class="sheet-actions"><button class="btn btn-primary" data-action="close-sheet">关闭</button></div>' :
        '<div class="form-grid note-top">' +
          '<div class="form-field"><label class="form-label" for="exec-date">实际日期</label><input class="form-input" id="exec-date" type="date" max="' + today + '" value="' + today + '"></div>' +
          fld('实际金额（元）', 'exec-amount', Q.num(o.amount).toFixed(2), 'inputmode="decimal"') +
          '</div>' + fld('备注（可选）', 'exec-note', actionLabel, '') +
          '<div class="form-hint">「标记并同步记一笔」会按实际金额与日期写入本机账本（' + sideLabel + '），自动重算持仓；「仅标记已执行」只记录状态，不改账本。</div>' +
          '<div class="sheet-actions"><button class="btn btn-ghost" data-action="order-exec-mark" data-order="' + Q.esc(o.id) + '">仅标记已执行</button><button class="btn btn-primary" data-action="order-exec-record" data-order="' + Q.esc(o.id) + '">标记并同步记一笔</button></div>') +
        '<div class="sheet-actions"><button class="btn btn-ghost btn-block" data-action="close-sheet">' + (alreadyRecorded ? '' : '取消') + '</button></div>'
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
      '<div class="card-note note-top">记录只保存在本机，用来标记「已核对 / 已执行 / 已跳过」，不会自动下单；标记「已执行并同步记一笔」后会生成对应的买入/卖出流水。</div>' +
      '<div class="sheet-actions"><button class="btn btn-primary" data-action="close-sheet">关闭</button></div>' };
  }

  // ---------------- 与桌面局域网同步（手机端作为临时服务端） ----------------
  let syncTicker = null;
  function syncIsActive() {
    const sy = state.sync || {};
    return !!(sy.info && !sy.done && !sy.stopped && sy.expiresAt && sy.expiresAt > Date.now());
  }
  function buildSyncState() {
    return {
      appVersion: APP_VERSION, exportedAt: new Date().toISOString(),
      config: state.data.config, portfolio: state.data.portfolio, plan: state.data.plan, watchlist: state.data.watchlist
    };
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
          '<div class="sync-row"><span class="k">本机账本</span><span class="v">' + (state.data.config.holdings || []).length + ' 只持仓 · ' + (state.data.portfolio.trades || []).length + ' 笔流水</span></div>' +
          '<div class="sync-row"><span class="k">同步时间</span><span class="v">' + Q.esc(fmtLocalTime(sy.appliedAt || Date.now())) + '</span></div>' +
          '<div class="sync-row"><span class="k">已留回滚点</span><span class="v">设置 → 撤销最近一次修改</span></div></div>' +
          '<div class="card-note note-top">同步只交换账本、目标权重、规则与自选（含最低保留现金、止盈记档、风控历史），不同步 API Key；两边的本机外观/刷新等偏好保持各自不变。若需撤销本次同步，可在设置里点「撤销」。</div>' +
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
    const tc = (state.data.portfolio.trades || []).length;
    return {
      title: '与桌面同步', sub: '仅局域网 · 2 分钟临时配对 · 不上传云端',
      html: '<div class="sync-card"><div class="sync-row"><span class="k">桌面端输入配对码</span><span class="v"></span></div>' +
          '<div class="sync-code" id="sync-code">' + Q.esc(info.code || '------') + '</div>' +
          '<div class="sync-url">' + Q.esc(info.url || '') + '</div>' +
          '<div style="text-align:center;margin:-4px 0 10px"><button class="link-btn" data-action="copy-sync-info">复制地址与配对码</button></div>' +
          '<div class="sync-row"><span class="k">倒计时</span><span class="v accent" id="sync-countdown">' + left + ' 秒后自动关闭</span></div>' +
          '<div class="sync-row"><span class="k">本机待同步</span><span class="v">' + hc + ' 只持仓 · ' + tc + ' 笔流水 · 目标/规则/自选</span></div>' +
          (info.udp ? '<div class="sync-row"><span class="k">自动发现</span><span class="v">已开启（UDP ' + Q.esc(String(info.udpPort || 39527)) + '）</span></div>' : '<div class="sync-row"><span class="k">自动发现</span><span class="v">未开启，请手动输入上方地址</span></div>') +
        '</div>' +
        '<div class="form-section"><div class="form-section-title">操作步骤</div>' +
          '<ol class="sync-steps"><li>手机和电脑连接同一 Wi-Fi（不要开 AP 隔离/访客网络）。</li><li>电脑打开「枢机 QuantPivot」→ 设置 → <b>手机同步…</b> → 点「自动发现」（或手动填入上方地址）。</li><li>输入上方 6 位配对码，连接后先看差异预览，再选择冲突处理并确认同步。</li><li>桌面合并完成后，手机会自动应用结果并留回滚点；本页显示「同步完成」即结束。</li></ol>' +
          '<div class="form-hint">只走局域网直连，不经过云端；只同步账本、目标权重、规则与自选，不同步 API Key。若电脑防火墙弹窗，请允许专用网络访问。</div></div>' +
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
        if (d.config.holdingsBaseDate) state.data.config.holdingsBaseDate = d.config.holdingsBaseDate;
      }
      L.ensureLedger(state.data);
      L.recalculate(state.data);
      saveAllData();
      let baseObj = null;
      try { baseObj = baseJson ? JSON.parse(baseJson) : null; } catch (e) { baseObj = null; }
      writeLocalJson('sync_base.json', { savedAt: new Date().toISOString(), data: baseObj || d });
      applyTheme();
      rebaseSnapshot();
      recomputePlan();
      state.sync = state.sync || {};
      state.sync.done = true; state.sync.stopped = true; state.sync.expiresAt = 0;
      state.sync.appliedAt = Date.now();
      state.sync.summary = (state.data.config.holdings || []).length + ' 只持仓 · ' + (state.data.portfolio.trades || []).length + ' 笔流水';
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

  function renderExtraSheet(sh) {
    if (sh.type === 'onboarding') return renderOnboardingSheet(sh);
    if (sh.type === 'holding-form') return renderHoldingForm(sh);
    if (sh.type === 'trade-form') return renderTradeForm(sh);
    if (sh.type === 'plan-settings') return renderPlanSettingsForm(sh);
    if (sh.type === 'order-exec') return renderOrderExecForm(sh);
    if (sh.type === 'order-log') return renderOrderLogSheet(sh);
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
      config: state.data.config, portfolio: state.data.portfolio, plan: state.data.plan, watchlist: state.data.watchlist
    };
    const content = JSON.stringify(payload, null, 2);
    try {
      Bridge.exportBackup('QuantPivot-backup-' + Q.dateStr(new Date()) + '.json', content);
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
      if (!hasPortfolio) {
        // 兼容 P0 只读版备份：仅有 config.holdings，没有账本 → 自动迁移为期初快照
        state.data.portfolio = L.blankData().portfolio;
        L.ensureLedger(state.data);
      } else {
        L.ensureLedger(state.data);
      }
      L.recalculate(state.data);
      saveAllData();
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
  async function resetToSeed() {
    try {
      closeSheet();
      const seed = await loadSeedData();
      pushRollback('恢复内置初始账本');
      state.data.config = normalizeConfig(seed.config);
      state.data.portfolio = normalizePortfolio(seed.portfolio);
      state.data.plan = normalizePlan(seed.plan);
      state.data.watchlist = normalizeWatchlist(seed.watchlist);
      L.ensureLedger(state.data); L.recalculate(state.data);
      saveAllData();
      applyTheme(); rebaseSnapshot(); recomputePlan(); renderAll(false);
      state.rollbackInfo = state.rollbackInfo || null;
      toast('已恢复内置初始账本');
      refresh();
    } catch (e) { toast('恢复失败：' + (e && e.message ? e.message : '未知错误')); }
  }
  function clearLedger() {
    closeSheet();
    pushRollback('清空账本');
    state.data = L.blankData();
    saveAllData(); applyTheme();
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
    const meta = {
      code: code, name: name, group: group, etfCode: etfCode, etfName: etfName, indexName: indexName,
      valuationType: vt, valuationBoard: valuationBoard, valuationName: valuationName,
      proxyCode: proxyCode, proxyLabel: proxyLabel
    };
    if (isEdit) {
      const f = pf.funds.filter(function (x) { return x.code === code; })[0];
      if (!f) throw new Error('账本中未找到该基金');
      pushRollback('编辑持仓 ' + name);
      Object.assign(f, meta, { lookthroughCode: f.lookthroughCode || '' });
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
    const amount = numVal('trade-amount', mode === 'calibrate' ? '校准后持仓金额' : '金额', mode === 'calibrate' ? { min: 0 } : (mode === 'dividend' ? {} : { min: 0.01 }));
    if (mode === 'dividend' && Math.abs(amount) < 0.01) throw new Error('分红金额不能为 0');
    if (mode === 'sell' && amount > Q.num(h.amount) + 0.005) throw new Error('卖出金额不能超过当前持仓 ¥' + Q.fmtMoney(Q.num(h.amount)));
    const note = strVal('trade-note');
    const tr = { id: L.uid('tr'), date: date, code: code, type: mode, amount: Q.round2(amount), profit: 0, note: note, createdAt: Date.now() };
    if (mode === 'calibrate') {
      tr.profit = numVal('trade-profit', '校准后持有收益', { optional: true, def: 0 });
      tr.yesterdayPnl = numVal('trade-yesterday', '校准后昨日收益', { optional: true, def: 0 });
    }
    pushRollback(tradeTypeLabel(mode) + ' ' + h.name);
    pf.trades.push(tr);
    L.recalculate(state.data); saveAllData(); rebaseSnapshot(); recomputePlan();
    closeSheet(); renderAll(false);
    toast(tradeTypeLabel(mode) + '已记入账本，持仓与操作单已重算');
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
    el.textContent = '合计 ' + (bad ? '—' : sum.toFixed(2) + '%');
    el.className = 'weight-sum ' + (bad || Math.abs(sum - 100) > 0.05 ? 'warn' : 'ok');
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
    if (minCash > cash + 0.005) throw new Error('最低保留现金 ¥' + minCash.toFixed(2) + ' 不能高于可用现金 ¥' + cash.toFixed(2));
    const weights = readPlanWeightsFromDom();
    if (holdings.length) {
      const sum = weights.reduce(function (a, w) { return a + w.weight; }, 0);
      if (Math.abs(sum - 100) > 0.05) throw new Error('目标权重合计 ' + sum.toFixed(2) + '%，需等于 100%（可点「一键归一 100%」）');
    }
    const band = numVal('plan-band', '再平衡带宽', { min: 0, max: 20 });
    const minDiff = numVal('plan-mindiff', '最小差额', { min: 0 });
    const minTrade = numVal('plan-mintrade', '单笔最低', { min: 1 });
    const maxOrders = numVal('plan-maxorders', '单日最多笔数', { min: 1, max: 50, int: true });
    const feeGuard = numVal('plan-feeguard', '持有期硬保护', { min: 0, max: 365, int: true });
    const attack = numVal('plan-attack', '进攻档比例', { min: 10, max: 120 }) / 100;
    const neutral = numVal('plan-neutral', '中性档比例', { min: 10, max: 120 }) / 100;
    const defense = numVal('plan-defense', '防守档比例', { min: 10, max: 120 }) / 100;
    const riskTrade = numVal('plan-risk-trade', '单笔风险上限', { min: 0.01, max: 5 }) / 100;
    const riskDay = numVal('plan-risk-day', '单日风险上限', { min: 0.01, max: 20 }) / 100;
    const maxFund = numVal('plan-maxfund', '单基金上限', { min: 1, max: 100 });
    const maxCluster = numVal('plan-maxcluster', '簇群上限', { min: 1, max: 100 });
    if (riskDay < riskTrade) throw new Error('单日风险上限不能小于单笔风险上限');
    if (maxCluster < maxFund) throw new Error('簇群上限不能小于单基金上限');
    pushRollback('修改规则与目标');
    plan.cash = Q.round2(cash); plan.minCashReserve = Q.round2(minCash); plan.band = band; plan.minDiff = minDiff; plan.minTrade = minTrade; plan.maxOrders = maxOrders;
    plan.feeGuardDays = feeGuard; plan.attackRatio = attack; plan.neutralRatio = neutral; plan.defenseRatio = defense;
    plan.defenseNoBuy = checkedVal('plan-defense-nobuy'); plan.enableShortTerm = checkedVal('plan-short'); plan.takeProfitEnabled = checkedVal('plan-takeprofit');
    plan.riskPerTradePct = riskTrade; plan.maxDailyRiskPct = riskDay; plan.maxFundPct = maxFund; plan.maxClusterPct = maxCluster;
    plan.targets = weights.map(function (w) {
      const t = { code: w.code, weight: Q.round2(w.weight) };
      if (w.strategyType) t.strategyType = w.strategyType;
      return t;
    });
    plan.isDefault = false;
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
      if (amount > Q.num(h.amount) + 0.005) throw new Error('卖出金额不能超过当前持仓 ¥' + Q.fmtMoney(Q.num(h.amount)));
    }
    const date = strVal('exec-date') || L.todayStr();
    if (!/^\d{4}-\d{2}-\d{2}$/.test(date)) throw new Error('日期格式应为 YYYY-MM-DD');
    if (date > L.todayStr()) throw new Error('日期不能晚于今天');
    const note = strVal('exec-note') || ('操作单' + (o.side === 'sell' ? '卖出 ' : '买入 ') + o.name);
    pushRollback('操作单同步记一笔：' + o.name);
    const tradeId = L.uid('tr');
    state.data.portfolio.trades.push({ id: tradeId, date: date, code: o.code, type: o.side, amount: Q.round2(amount), profit: 0, note: note, createdAt: Date.now() });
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
  function onboardSeed() {
    closeSheet();
    const seed = state.data; // boot 已载入种子到内存
    state.data.config = normalizeConfig(seed.config); state.data.portfolio = normalizePortfolio(seed.portfolio);
    state.data.plan = normalizePlan(seed.plan); state.data.watchlist = normalizeWatchlist(seed.watchlist);
    L.recalculate(state.data); saveAllData(); applyTheme();
    state.needsOnboarding = false; state.loaded = true;
    rebaseSnapshot(); recomputePlan(); renderAll(true);
    refresh();
    toast('已载入内置初始账本，正在获取行情');
  }
  function onboardBlank() {
    closeSheet();
    state.data = L.blankData(); L.recalculate(state.data); saveAllData(); applyTheme();
    state.needsOnboarding = false; state.loaded = true; state.snapshot = null; state.lastFetchAt = 0;
    state.tab = 'holdings'; state.holdView = 'holdings';
    recomputePlan(); renderAll(true);
    refresh();
    toast('空白账本已建立：先添加第一只持仓，再设目标权重与现金');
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
      const h = (state.data.config.holdings || []).filter(function (x) { return x.code === code; })[0];
      const inp = $('trade-amount');
      if (h && inp) inp.value = (Q.num(h.amount) * Number(el.getAttribute('data-ratio') || 1)).toFixed(2);
      return true;
    }
    if (action === 'ask-delete-trade') { openConfirmSheet('delete-trade', el.getAttribute('data-id')); return true; }
    if (action === 'confirm-delete-trade') { deleteTrade(el.getAttribute('data-id')); return true; }
    if (action === 'set-hold-view') { state.holdView = el.getAttribute('data-view') === 'trades' ? 'trades' : 'holdings'; renderAll(false); return true; }
    if (action === 'ask-clear') { openConfirmSheet('clear'); return true; }
    if (action === 'confirm-clear') { clearLedger(); return true; }
    if (action === 'undo-last') { restoreRollback(); return true; }
    if (action === 'onboard-seed') { onboardSeed(); return true; }
    if (action === 'onboard-blank') { onboardBlank(); return true; }
    if (action === 'open-plan-settings') { openSheet({ type: 'plan-settings' }); return true; }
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
      if (['signals', 'backtest', 'review', 'news'].indexOf(m) >= 0) { state.research.mode = m; renderAll(false); ensureResearch(); }
      return true;
    }
    if (action === 'research-scan') { startSignalScan(); return true; }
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
    if (action === 'research-news-refresh') { state.research.news = null; loadNews(true); return true; }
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
      const f = ((state.snapshot && state.snapshot.funds) || []).filter(function (x) { return x.code === code; })[0];
      if (f) toggleWatch({ market: 'jj', code: f.code, name: f.name, kind: 'fund', typeLabel: '场外基金', label: '场外基金' });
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
    if (action === 'confirm-reset') { resetToSeed(); return; }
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
    if (ev.target && ev.target.hasAttribute && ev.target.hasAttribute('data-target-weight')) {
      updatePlanWeightSum();
    }
  });
  document.addEventListener('change', function (ev) {
    const t = ev.target;
    if (!t || !t.getAttribute) return;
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
    if (state.sheet) { closeSheet(); return true; }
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
  async function loadSeedData() {
    const [cfgTxt, pfTxt, planTxt, wlTxt] = await Promise.all([
      loadAssetText('seed/config.json'), loadAssetText('seed/portfolio.json'),
      loadAssetText('seed/plan.json'), loadAssetText('seed/watchlist.json')
    ]);
    if (!cfgTxt || !pfTxt || !planTxt || !wlTxt) throw new Error('安装包种子文件缺失');
    return { config: JSON.parse(cfgTxt), portfolio: JSON.parse(pfTxt), plan: JSON.parse(planTxt), watchlist: JSON.parse(wlTxt) };
  }
  async function boot() {
    try {
      setSplashText('正在载入本机账本与规则…');
      refreshDevice(); refreshSecrets(); loadOrderState(); refreshRollbackInfo();
      const hasLocal = !!readLocalJson('config.json');
      if (!hasLocal) {
        // 全新安装：先展示「沿用内置初始账本 / 从空白建账」选择，不自动写入种子
        const seed = await loadSeedData();
        state.data = { config: normalizeConfig(seed.config), portfolio: normalizePortfolio(seed.portfolio), plan: normalizePlan(seed.plan), watchlist: normalizeWatchlist(seed.watchlist) };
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
      const [config, portfolio, plan, watchlist] = await Promise.all([
        loadSeedOrLocal('config.json', 'seed/config.json'),
        loadSeedOrLocal('portfolio.json', 'seed/portfolio.json'),
        loadSeedOrLocal('plan.json', 'seed/plan.json'),
        loadSeedOrLocal('watchlist.json', 'seed/watchlist.json')
      ]);
      state.data = { config: config, portfolio: portfolio, plan: plan, watchlist: watchlist };
      normalizeData();
      const migrated = L.ensureLedger(state.data);
      L.recalculate(state.data);
      saveAllData();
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
