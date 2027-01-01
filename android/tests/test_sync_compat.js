#!/usr/bin/env node
/* 枢机 QuantPivot Android v1.4.0 — 同步字段兼容回归测试（零依赖，Node 18+）
 * 运行：cd android && node tests/test_sync_compat.js
 */
'use strict';
const fs = require('fs');
const path = require('path');
const vm = require('vm');
const assert = require('assert');

const root = path.resolve(__dirname, '..');
const fixture = JSON.parse(fs.readFileSync(path.join(__dirname, 'fixtures', 'desktop_v430_sync_state.json'), 'utf8'));
const ledgerSrc = fs.readFileSync(path.join(root, 'app/src/main/assets/www/ledger.js'), 'utf8');
const appSrc = fs.readFileSync(path.join(root, 'app/src/main/assets/www/app.js'), 'utf8');

const sandbox = { window: {} };
vm.createContext(sandbox);
vm.runInContext(ledgerSrc, sandbox, { filename: 'ledger.js' });
const L = sandbox.window.QPLedger;
assert.ok(L && typeof L.normalizePlan === 'function', 'ledger.js 未导出 QPLedger');

const clone = (x) => JSON.parse(JSON.stringify(x));
const checks = [];
function check(name, fn) {
  try { fn(); checks.push({ name, ok: true }); }
  catch (e) { checks.push({ name, ok: false, error: e && e.message ? e.message : String(e) }); }
}
function deepEq(actual, expected, label) {
  assert.deepStrictEqual(JSON.parse(JSON.stringify(actual)), expected, label);
}

check('plan.json v4.3 全字段与嵌套扩展字段原样保留', () => {
  const out = L.normalizePlan(clone(fixture.plan));
  deepEq(out, fixture.plan, 'normalizePlan 改写了桌面 v4.3 字段');
});

check('plan.targets 保留 benchmark 与未来字段', () => {
  const out = L.normalizePlan(clone(fixture.plan));
  assert.strictEqual(out.targets[0].benchmark, '沪深300');
  assert.strictEqual(out.targets[0].futureTargetField, 'keep-target');
  assert.strictEqual(out.targets[0].strategyType, 'core');
  assert.strictEqual(out.targets[0].weight, 50);
});

check('plan 归一化保留 v4.0 现金/分批/风控状态字段', () => {
  const out = L.normalizePlan(clone(fixture.plan));
  const keys = ['configVersion', 'cashMode', 'cashRatioAttack', 'cashRatioNeutral', 'cashRatioDefense',
    'batchMode', 'batchFixedDays', 'batchPlannedDays', 'batchStartDate', 'coreBand', 'stableBand',
    'pendingBand', 'pendingBandDays', 'pendingBandDate', 'rebalanceSellStart', 'trailingDrawdownPct',
    'cashUpdatedAt', 'cashStaleDays', 'maxFundPct', 'coreMaxFundPct', 'satMaxFundPct', 'top2MaxPct',
    'riskContribMaxPct', 'coreMinPct', 'coreMaxPct', 'satMinPct', 'satMaxPct', 'stopCooldownDays',
    'rebalanceCooldownDays', 'futurePlanField'];
  keys.forEach(k => assert.deepStrictEqual(JSON.parse(JSON.stringify(out[k])), fixture.plan[k], '丢失 ' + k));
});

check('plan 重复归一化幂等（同步往返不丢字段）', () => {
  const once = L.normalizePlan(clone(fixture.plan));
  const twice = L.normalizePlan(once);
  deepEq(twice, fixture.plan, '二次归一化不稳定');
});

check('portfolio/config 归一化保留基金、期初、流水、持仓与配置扩展字段', () => {
  const p = L.normalizePortfolio(clone(fixture.portfolio));
  assert.strictEqual(p.futurePortfolioField.keep, true);
  assert.deepStrictEqual(JSON.parse(JSON.stringify(p.funds[0].futureFundField)), [1, 2, 3]);
  assert.strictEqual(p.openings[0].futureOpeningField, 'keep-opening');
  assert.strictEqual(p.trades[0].futureTradeField, 'keep-trade');
  const c = L.normalizeConfig(clone(fixture.config));
  assert.strictEqual(c.futureConfigField, 'keep-config');
  assert.deepStrictEqual(JSON.parse(JSON.stringify(c.holdings[0].futureHoldingField)), { keep: true });
  assert.strictEqual(c.holdings[0].code, '999901');
});

check('watchlist 归一化保留扩展字段', () => {
  const w = L.normalizeWatchlist(clone(fixture.watchlist));
  assert.strictEqual(w[0].futureWatchField, 'keep-watch');
  assert.strictEqual(w[0].market, 'sh');
});

check('同步负载声明 syncSchemaVersion 与 v1.4.0 版本号', () => {
  assert.ok(/const APP_VERSION = '1\.4\.0';/.test(appSrc), 'APP_VERSION 不是 1.4.0');
  assert.ok(/const SYNC_SCHEMA_VERSION = 1;/.test(appSrc), '缺少 SYNC_SCHEMA_VERSION');
  assert.ok(/appVersion: APP_VERSION, syncSchemaVersion: SYNC_SCHEMA_VERSION/.test(appSrc), 'buildSyncState 未携带 syncSchemaVersion');
  assert.ok(/renderPlanSettingsForm/.test(appSrc) && /cashRatioAttack/.test(appSrc), '规则设置页缺少 v4 现金比例字段');
});

let failed = 0;
for (const c of checks) {
  console.log((c.ok ? 'PASS ' : 'FAIL ') + c.name + (c.ok ? '' : ' :: ' + c.error));
  if (!c.ok) failed++;
}
console.log('---- ' + (checks.length - failed) + ' PASS / ' + failed + ' FAIL ----');
process.exit(failed ? 1 : 0);
