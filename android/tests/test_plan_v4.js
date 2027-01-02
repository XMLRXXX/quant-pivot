#!/usr/bin/env node
/* 枢机 QuantPivot Android v1.4.0 — 交易内核 v4.0 共享回归测试（零依赖，Node 18+）
 * 覆盖：现金独立仓位、自动/固定/一次性分批、两日档位确认、覆盖度硬闸门、风控历史、冷静期、集中度上限、大额卖出分批、配置迁移。
 * 运行：cd android && node tests/test_plan_v4.js
 */
'use strict';
const fs = require('fs');
const path = require('path');
const vm = require('vm');
const assert = require('assert');

const root = path.resolve(__dirname, '..');
const sandbox = { window: {}, console };
vm.createContext(sandbox);
vm.runInContext(fs.readFileSync(path.join(root, 'app/src/main/assets/www/core.js'), 'utf8'), sandbox, { filename: 'core.js' });
vm.runInContext(fs.readFileSync(path.join(root, 'app/src/main/assets/www/ledger.js'), 'utf8'), sandbox, { filename: 'ledger.js' });
const QP = sandbox.window.QP;
const L = sandbox.window.QPLedger;
const T = QP.__test;
assert.ok(QP && L && T, 'core/ledger 未正确导出');

const clone = (x) => JSON.parse(JSON.stringify(x));
const approx = (a, b, tol, msg) => assert.ok(Math.abs(a - b) <= (tol == null ? 0.011 : tol), (msg || '') + ' 实际=' + a + ' 期望=' + b);
const checks = [];
function check(name, fn) {
  try { fn(); checks.push({ name, ok: true }); }
  catch (e) { checks.push({ name, ok: false, error: e && e.stack ? e.stack.split('\n').slice(0, 3).join(' | ') : String(e) }); }
}
const d = (y, m, day, hh, mm) => new Date(y, m - 1, day, hh == null ? 14 : hh, mm == null ? 45 : mm, 0);

function goodTech(over) {
  return Object.assign({ ok: true, close: 1.0, ma10: 0.99, ma20: 0.98, ma60: 0.90, ma60Prev: 0.89, mom20: 5, rsi14: 55, high60: 1.2, low60: 0.8, atrPct: 2, macdDif: 0.1, macdDea: 0.05, macdHist: 0.05 }, over || {});
}
function makeSnapshot(opts) {
  opts = opts || {};
  const codes = opts.codes || ['999001'];
  const klines = {};
  codes.forEach((c) => { klines[c] = { ok: true, bars: opts.bars || 120, tech: goodTech(opts.tech || {}) }; });
  return {
    tradeDate: opts.tradeDate || '2027-01-04', tradingDay: true, band: opts.band || '中性', scTotal: opts.scTotal == null ? 60 : opts.scTotal,
    dataComplete: opts.dataComplete == null ? 5 : opts.dataComplete, dataMissing: opts.dataMissing || '', warnings: opts.warnings || '',
    scoreCoverage: opts.scoreCoverage == null ? 80 : opts.scoreCoverage,
    klines: Object.assign(klines, { '__bench_hs300': { ok: opts.benchOk !== false, bars: 120, tech: goodTech({ mom20: opts.benchMom20 == null ? 1 : opts.benchMom20 }) } })
  };
}
function basePlan(over) {
  const p = L.normalizePlan(L.blankData().plan);
  p.cash = 5000; p.minCashReserve = 0; p.configVersion = 4; p.cashMode = 'custom'; p.cashRatioAttack = 0.10; p.cashRatioNeutral = 0.20; p.cashRatioDefense = 0.35;
  p.batchMode = 'auto'; p.batchFixedDays = 3; p.band = 3; p.coreBand = 5; p.minDiff = 200; p.minTrade = 100; p.maxOrders = 4; p.feeGuardDays = 0;
  p.defenseNoBuy = true; p.enableShortTerm = true; p.takeProfitEnabled = true; p.riskPerTradePct = 0.0075; p.maxDailyRiskPct = 0.02;
  p.coreMaxFundPct = 80; p.satMaxFundPct = 20; p.top2MaxPct = 60; p.riskContribMaxPct = 35; p.maxClusterPct = 100; p.maxFundPct = 80;
  p.stopCooldownDays = 5; p.rebalanceCooldownDays = 2; p.stableBand = ''; p.pendingBand = ''; p.pendingBandDays = 0; p.pendingBandDate = '';
  p.rebalanceSellStart = {}; p.cashUpdatedAt = '2026-12-31'; p.cashStaleDays = 15; p.assetHistory = [];
  return Object.assign(p, over || {});
}
function makeData(opts) {
  opts = opts || {};
  const plan = opts.plan || basePlan();
  const holdings = opts.holdings || [{ code: '999001', name: '测试核心基金', amount: 6000, holdingProfit: 0, group: '科技', strategyType: 'core' }];
  if (!plan.targets || !plan.targets.length) {
    plan.targets = holdings.map((h, i) => ({ code: h.code, weight: i === holdings.length - 1 ? 100 - 50 * (holdings.length - 1) : 50, strategyType: h.strategyType || '' }));
  }
  return {
    config: { holdings: holdings, customHolidays: [] },
    portfolio: { trades: opts.trades || [], openings: opts.openings || [] },
    plan: plan,
    openingDate: opts.openingDate || '2026-01-01'
  };
}

check('ChooseAutoDays 与 FixedDaysFromPct 对齐桌面自检口径', () => {
  assert.strictEqual(T.chooseAutoDays(100, 10000), 1);
  assert.strictEqual(T.chooseAutoDays(300, 10000), 1);
  assert.strictEqual(T.chooseAutoDays(301, 10000), 2);
  assert.strictEqual(T.chooseAutoDays(1000, 10000), 2);
  assert.strictEqual(T.chooseAutoDays(1001, 10000), 3);
  assert.strictEqual(T.fixedDaysFromPct(33), 3);
  assert.strictEqual(T.fixedDaysFromPct(100), 1);
});

check('BuildBuyBudget v4：auto/once/fixed/回撤 5%/回撤 10%/日亏损/熔断', () => {
  const cfg = basePlan();
  approx(T.buildBuyBudgetV4(1000, 0, 1000, 0, cfg, NaN, NaN, NaN, NaN, false, 3), 333.33);
  approx(T.buildBuyBudgetV4(1000, 0, 1000, 0, Object.assign({}, cfg, { batchMode: 'once' }), NaN, NaN, NaN, NaN, false, 1), 1000);
  approx(T.buildBuyBudgetV4(1000, 0, 1000, 0, Object.assign({}, cfg, { batchMode: 'fixed', batchFixedDays: 4 }), NaN, NaN, NaN, NaN, false, 4), 250);
  approx(T.buildBuyBudgetV4(1000, 0, 1000, 0, cfg, 5, NaN, NaN, NaN, false, 3), 166.67);
  approx(T.buildBuyBudgetV4(1000, 0, 1000, 0, cfg, 10, NaN, NaN, NaN, false, 3), 0);
  approx(T.buildBuyBudgetV4(1000, 0, 1000, 0, cfg, NaN, -2.1, NaN, NaN, false, 3), 0);
  approx(T.buildBuyBudgetV4(1000, 0, 1000, 0, cfg, NaN, NaN, NaN, NaN, true, 3), 0);
});

check('ResolveBatch：固定 3 日跨日到第 2 日（2026-12-30 → 2026-12-31）', () => {
  const cfg = basePlan({ batchMode: 'fixed', batchFixedDays: 3, batchStartDate: '2026-12-30', batchPlannedDays: 3 });
  const bi = T.resolveBatch(cfg, d(2026, 12, 31), 10000, 1000);
  assert.strictEqual(bi.days, 3);
  assert.strictEqual(bi.day, 2);
  assert.strictEqual(bi.remainDays, 2);
  assert.strictEqual(bi.startDate, '2026-12-30');
});

check('ResolveConfirmedBand：中性→进攻需两日确认', () => {
  const cfg = basePlan({ stableBand: '中性' });
  const ctx = { hasSnapshot: true, scTotal: 80, dataComplete: 5, scoreCoverage: 80 };
  const a = T.resolveConfirmedBand(cfg, '进攻', ctx, d(2027, 1, 4));
  assert.strictEqual(a.band, '中性');
  assert.strictEqual(cfg.pendingBand, '进攻');
  assert.strictEqual(cfg.pendingBandDays, 1);
  assert.ok(a.note.indexOf('两日确认') < 0, '首日文案不应包含两日确认');
  const b = T.resolveConfirmedBand(cfg, '进攻', ctx, d(2027, 1, 5));
  assert.strictEqual(b.band, '进攻');
  assert.strictEqual(cfg.stableBand, '进攻');
  assert.ok(b.note.indexOf('两日确认') >= 0, '第二日文案应包含两日确认');
});

check('ResolveConfirmedBand：覆盖度/趋势总闸立即硬降', () => {
  let cfg = basePlan({ stableBand: '进攻' });
  let r = T.resolveConfirmedBand(cfg, '进攻', { hasSnapshot: true, scTotal: 80, dataComplete: 5, scoreCoverage: 50 }, d(2027, 1, 4));
  assert.strictEqual(r.band, '中性'); assert.strictEqual(cfg.stableBand, '中性'); assert.ok(r.note.indexOf('覆盖') >= 0);
  cfg = basePlan({ stableBand: '进攻' });
  r = T.resolveConfirmedBand(cfg, '进攻', { hasSnapshot: true, scTotal: 80, dataComplete: 5, scoreCoverage: 45 }, d(2027, 1, 4));
  assert.strictEqual(r.band, '中性'); assert.strictEqual(cfg.stableBand, '中性');
  cfg = basePlan({ stableBand: '中性' });
  r = T.resolveConfirmedBand(cfg, '进攻', { hasSnapshot: true, scTotal: 80, dataComplete: 1, scoreCoverage: 30 }, d(2027, 1, 4));
  assert.strictEqual(r.band, '防守'); assert.strictEqual(cfg.stableBand, '防守');
  cfg = basePlan({ stableBand: '进攻' });
  r = T.resolveConfirmedBand(cfg, '中性', { hasSnapshot: true, scTotal: 78, dataComplete: 5, scoreCoverage: 80 }, d(2027, 1, 4));
  assert.strictEqual(r.band, '中性'); assert.ok(r.note.indexOf('趋势总闸') >= 0);
});

check('evaluateEntry：核心 MA60/偏离 MA20≤8%，卫星 20日RS>0 与沪深300基准', () => {
  const k = { ok: true, bars: 120, tech: goodTech() };
  const bench = { ok: true, bars: 120, tech: goodTech({ mom20: 1 }) };
  let e = T.evaluateEntry('core', k, 0.0015, 0.015, bench);
  assert.strictEqual(e.ok, true, e.reason);
  e = T.evaluateEntry('core', { ok: true, bars: 120, tech: goodTech({ close: 1.09, ma20: 1.0, ma60: 0.9 }) }, 0.0015, 0.015, bench);
  assert.strictEqual(e.ok, false); assert.ok(/不追涨/.test(e.reason));
  e = T.evaluateEntry('trend', k, 0.0015, 0.015, { ok: true, tech: goodTech({ mom20: 10 }) });
  assert.strictEqual(e.ok, false); assert.ok(/相对沪深300/.test(e.reason));
  e = T.evaluateEntry('trend', k, 0.0015, 0.015, bench);
  assert.strictEqual(e.ok, true, e.reason);
});

check('配置迁移：旧 attack/neutral/defense 比例迁移到 v4 现金比例（1/0.85/0.70 → 0/15/30）', () => {
  const old = { configVersion: 0, attackRatio: 1, neutralRatio: 0.85, defenseRatio: 0.70, dailyBuyPct: 33 };
  const out = L.normalizePlan(old);
  assert.strictEqual(out.configVersion, 4);
  approx(out.cashRatioAttack, 0, 0.0001); approx(out.cashRatioNeutral, 0.15, 0.0001); approx(out.cashRatioDefense, 0.30, 0.0001);
  assert.strictEqual(out.attackRatio, 1); assert.strictEqual(out.neutralRatio, 0.85); assert.strictEqual(out.defenseRatio, 0.70);
  assert.strictEqual(out.batchMode, 'fixed');
  assert.strictEqual(out.batchFixedDays, 3);
});

check('buildPlan v4：核心低配买入按现金档位 + 自动 3 日分批 + 风险预算裁剪', () => {
  const data = makeData();
  const snap = makeSnapshot();
  const r = QP.buildPlan(snap, data, d(2027, 1, 4));
  assert.strictEqual(r.ok, true, r.error);
  assert.strictEqual(r.ruleVersion, '4.0');
  assert.strictEqual(r.band, '中性');
  assert.strictEqual(r.totalAssets, 11000);
  assert.strictEqual(r.cash, 5000);
  assert.strictEqual(r.targetCash, 2200);
  assert.strictEqual(r.targetEquity, 8800);
  approx(r.cashRatio, 0.20, 1e-9);
  assert.strictEqual(r.batchDays, 3);
  assert.strictEqual(r.batchDay, 1);
  approx(r.rawBuyBudget, 2800);
  approx(r.buyBudget, 933.33);
  assert.strictEqual(r.executableCount, 1, JSON.stringify(r.blockedOrders));
  const o = r.orders[0];
  assert.strictEqual(o.side, 'buy'); assert.strictEqual(o.code, '999001');
  assert.ok(o.amount > 0 && o.amount <= 933.33 + 0.01, '买入金额应受当日预算约束: ' + o.amount);
  assert.ok(o.batchNote && o.batchNote.indexOf('第1/3批') >= 0, '缺少分批备注: ' + o.batchNote);
  assert.strictEqual(data.plan.cash, 5000, 'plan.cash 不应被待确认或预算扣减');
});

check('buildPlan v4：待确认买入占用可用现金，不改写账本现金', () => {
  const data = makeData({ trades: [{ id: 't1', date: '2027-01-04', code: '999001', type: 'buy', amount: 1000, status: 'pending' }] });
  const r = QP.buildPlan(makeSnapshot(), data, d(2027, 1, 4));
  assert.strictEqual(r.ok, true, r.error);
  assert.strictEqual(r.cash, 4000);
  approx(r.rawBuyBudget, 1800);
  approx(r.buyBudget, 600);
  assert.strictEqual(data.plan.cash, 5000);
});

check('buildPlan v4：自动现金模式按持仓市值占比计算且保留手工目标权重', () => {
  const plan = basePlan({ cashMode: 'auto', targets: [{ code: '999001', weight: 50, strategyType: 'core' }] });
  const data = makeData({ plan });
  const r = QP.buildPlan(makeSnapshot(), data, d(2027, 1, 4));
  assert.strictEqual(r.ok, true, r.error);
  approx(r.targetWeightSum, 100, 0.001);
  assert.strictEqual(r.targetRows[0].configWeight, 100);
  assert.strictEqual(r.targetRows[0].manualWeight, 50);
  assert.strictEqual(data.plan.targets[0].weight, 50, '自动模式不得覆盖手工目标权重');
});

check('buildPlan v4：自定义模式权重合计≠100% 报错；最低保留现金可高于可用现金', () => {
  const bad = makeData({ plan: basePlan({ cashMode: 'custom', targets: [{ code: '999001', weight: 50, strategyType: 'core' }] }) });
  const r1 = QP.buildPlan(makeSnapshot(), bad, d(2027, 1, 4));
  assert.strictEqual(r1.ok, false); assert.ok(r1.configError.indexOf('需等于 100%') >= 0);
  const data = makeData({ plan: basePlan({ minCashReserve: 6000 }) });
  const r2 = QP.buildPlan(makeSnapshot(), data, d(2027, 1, 4));
  assert.strictEqual(r2.ok, true, r2.error);
  assert.strictEqual(r2.targetCash, 6000);
  assert.strictEqual(r2.targetEquity, 5000);
  approx(r2.rawBuyBudget, 0);
});

check('buildPlan v4：组合回撤 ≥5% 买入预算减半，回撤历史只读今天之前', () => {
  const base = makeData();
  const baseR = QP.buildPlan(makeSnapshot(), base, d(2027, 1, 4));
  const data = makeData({ plan: basePlan({ assetHistory: [
    { date: '2026-12-29', totalAssets: 11000 }, { date: '2026-12-30', totalAssets: 12000 }, { date: '2026-12-31', totalAssets: 11000 }
  ] }) });
  const r = QP.buildPlan(makeSnapshot(), data, d(2027, 1, 4));
  assert.ok(r.drawdownPct > 8 && r.drawdownPct < 9, 'drawdown=' + r.drawdownPct);
  approx(r.buyBudget, baseR.buyBudget * 0.5, 0.02);
  assert.ok(r.budgetReduced, '应标记预算减半');
  assert.ok(data.plan.assetHistory.some((p) => p.date === '2027-01-04' && p.totalAssets === 11000));
});

check('buildPlan v4：档位两日确认在操作单中生效并持久化', () => {
  const plan = basePlan({ stableBand: '中性' });
  const data = makeData({ plan });
  const snapA = makeSnapshot({ tradeDate: '2027-01-04', band: '进攻', scTotal: 80 });
  const rA = QP.buildPlan(snapA, data, d(2027, 1, 4));
  assert.strictEqual(rA.band, '中性');
  assert.ok(rA.confirmNote.indexOf('档位确认中') >= 0, rA.confirmNote);
  assert.strictEqual(data.plan.pendingBand, '进攻');
  assert.strictEqual(data.plan.pendingBandDays, 1);
  assert.strictEqual(rA.planMutated, true);
  const snapB = makeSnapshot({ tradeDate: '2027-01-05', band: '进攻', scTotal: 80 });
  const rB = QP.buildPlan(snapB, data, d(2027, 1, 5));
  assert.strictEqual(rB.band, '进攻');
  assert.ok(rB.confirmNote.indexOf('两日确认') >= 0, rB.confirmNote);
  assert.strictEqual(data.plan.stableBand, '进攻');
});

check('buildPlan v4：止损/止盈后冷静期 5 个交易日拦截买回', () => {
  const data = makeData({ trades: [{ id: 's1', date: '2026-12-31', code: '999001', type: 'sell', amount: 1000, status: 'confirmed', note: '计划卖出·止盈' }] });
  const r = QP.buildPlan(makeSnapshot(), data, d(2027, 1, 4));
  assert.strictEqual(r.executableCount, 0, '冷静期内不应生成可执行买单');
  const b = r.blockedOrders.find((x) => x.code === '999001');
  assert.ok(b && b.gate === 'COOLDOWN', b ? b.gate + ' ' + b.blockReason : 'missing blocked');
  assert.ok(/止损\/止盈后冷静期 5 个交易日/.test(b.blockReason), b.blockReason);
});

check('buildPlan v4：再平衡卖出冷却期 2 个交易日拦截买回', () => {
  const data = makeData({ trades: [{ id: 's2', date: '2026-12-31', code: '999001', type: 'sell', amount: 1000, status: 'confirmed', note: '计划再平衡卖出' }] });
  const r = QP.buildPlan(makeSnapshot(), data, d(2027, 1, 4));
  const b = r.blockedOrders.find((x) => x.code === '999001');
  assert.ok(b && b.gate === 'COOLDOWN', b ? b.gate + ' ' + b.blockReason : 'missing blocked');
  assert.ok(/再平衡卖出后冷静期 2 个交易日/.test(b.blockReason), b.blockReason);
});

check('buildPlan v4：核心单只上限 40% 已满时触发 CAP 只减不增', () => {
  const plan = basePlan({ cash: 9000, coreMaxFundPct: 40, maxFundPct: 40, targets: [{ code: '999001', weight: 100, strategyType: 'core' }] });
  const data = makeData({ plan, holdings: [{ code: '999001', name: '测试核心基金', amount: 6000, holdingProfit: 0, group: '科技', strategyType: 'core' }] });
  const r = QP.buildPlan(makeSnapshot(), data, d(2027, 1, 4));
  assert.strictEqual(r.ok, true, r.error);
  const b = r.blockedOrders.find((x) => x.code === '999001');
  assert.ok(b && b.gate === 'CAP', b ? b.gate + ' ' + b.blockReason : 'missing blocked');
  assert.ok(/核心单只上限 40\.00%/.test(b.blockReason), b.blockReason);
});

check('buildPlan v4：大额再平衡卖出分 2 个交易日（第 1 日先卖 50%，第 2 日卖剩余）', () => {
  const holdings = [
    { code: '999001', name: '核心基金A', amount: 9000, holdingProfit: 0, group: '科技', strategyType: 'core' },
    { code: '999002', name: '核心基金B', amount: 1000, holdingProfit: 0, group: '消费', strategyType: 'core' }
  ];
  const plan = basePlan({ cash: 0, targets: [{ code: '999001', weight: 50, strategyType: 'core' }, { code: '999002', weight: 50, strategyType: 'core' }] });
  const data = makeData({ plan, holdings });
  const snapA = makeSnapshot({ codes: ['999001', '999002'], tradeDate: '2027-01-04' });
  const rA = QP.buildPlan(snapA, data, d(2027, 1, 4));
  assert.strictEqual(rA.ok, true, rA.error);
  const sA = rA.orders.find((o) => o.side === 'sell' && o.code === '999001');
  assert.ok(sA, '缺少第1日卖单: ' + JSON.stringify(rA.blockedOrders.map((b) => b.gate + ':' + b.blockReason)));
  approx(sA.amount, 2500, 0.02);
  assert.ok(sA.reason.indexOf('第 1/2 个交易日') >= 0, sA.reason);
  assert.strictEqual(data.plan.rebalanceSellStart['999001'], '2027-01-04');
  const snapB = makeSnapshot({ codes: ['999001', '999002'], tradeDate: '2027-01-05' });
  const rB = QP.buildPlan(snapB, data, d(2027, 1, 5));
  const sB = rB.orders.find((o) => o.side === 'sell' && o.code === '999001');
  assert.ok(sB, '缺少第2日卖单: ' + JSON.stringify(rB.blockedOrders.map((b) => b.gate + ':' + b.blockReason)));
  approx(sB.amount, 5000, 0.02);
  assert.ok(sB.reason.indexOf('第 2/2 个交易日') >= 0, sB.reason);
  assert.ok(!data.plan.rebalanceSellStart['999001'], '第2日应清除分批记录');
});

check('北京时间状态：日期/时间/休市判断按 UTC+8，不受设备时区影响', () => {
  const sat = Date.parse('2027-01-02T08:14:52Z'); // 北京时间 2027-01-02 16:14:52 周六
  assert.strictEqual(QP.beijingDateStr(sat), '2027-01-02');
  assert.strictEqual(QP.timeStr(QP.beijingNow(sat)), '16:14:52');
  assert.strictEqual(QP.phaseOf(QP.beijingNow(sat)), '休市');
  const mon = Date.parse('2027-01-04T01:31:00Z'); // 北京时间 2027-01-04 09:31 周一
  assert.strictEqual(QP.beijingDateStr(mon), '2027-01-04');
  assert.strictEqual(QP.phaseOf(QP.beijingNow(mon)), '交易中');
  const ledgerDay = vm.runInContext('(function(){const old=Date.now;Date.now=function(){return Date.parse("2027-01-01T17:30:00Z");};const s=window.QPLedger.todayStr();Date.now=old;return s;})()', sandbox);
  assert.strictEqual(ledgerDay, '2027-01-02'); // 账本默认日期同样取北京时间，而非设备本地日期
});

let failed = 0;
for (const c of checks) {
  console.log((c.ok ? 'PASS ' : 'FAIL ') + c.name + (c.ok ? '' : ' :: ' + c.error));
  if (!c.ok) failed++;
}
console.log('---- ' + (checks.length - failed) + ' PASS / ' + failed + ' FAIL ----');
process.exit(failed ? 1 : 0);
