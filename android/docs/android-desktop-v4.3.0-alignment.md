# 枢机 QuantPivot · Android 对齐 Windows 桌面 v4.3.0 规格书

- 文档版本：v1.3（2027-01-02）
- Android 基线：`v1.3.8`（`versionCode=23`，规则对齐桌面 v3.7.2 / 规则 3.9）；阶段 0 已交付 `v1.3.9`（`versionCode=24`），阶段 1 已交付 `v1.4.0`（`versionCode=26`，规则 v4.0）
- 最新对齐：桌面 `v4.4.0` 研究快照只读展示 → Android `v1.4.1`（`versionCode=27`），见文末 §v1.4.1
- 对齐目标：Windows 桌面 `v4.3.0`（`plan.json` `configVersion=4`，v4.0 交易内核 + v3.8 指导/纸面模拟 + v4.1–v4.3 研究与监控只读层）
- 本阶段交付：Android `v1.4.0`（`versionCode=26`，含 build 26 真机修复）——阶段 1「对齐桌面 v4.0 现金独立仓位/分批建仓/风控闸门交易内核」；阶段 0 `v1.3.9` 已并入

## 1. 目标、原则与边界

1. **不删功能、不改桌面口径**：Android 逐阶段追平桌面，所有桌面已有功能均保留或按只读快照展示，不因移动端尺寸删减。
2. **交易口径单一来源**：同一份 `plan.json` + 账本 + 行情快照，桌面与 Android 必须算出同一操作单；阶段 1 起用共享 fixtures 逐项比对。
3. **同步向后兼容**：同步负载保持 `{appVersion, exportedAt, config, portfolio, plan, watchlist}` 结构；Android 新增 `syncSchemaVersion`（当前 `1`）。未知字段透传保留，旧版客户端不得把新版字段洗掉。
4. **分阶段交付**：阶段 0 只做契约、字段保留、差异提示与测试，不把 v4.x 字段伪装成已生效规则；阶段 1 才升级交易内核。
5. **真实数据不上公网**：仓库 fixtures 全部使用合成代码（999901 等）与合成名称，不含真实持仓、API Key、keystore。

## 2. 版本与功能差距基线（2027-01-02）

| 模块 | 桌面 v4.3.0 | Android v1.3.8 / v1.3.9 | 目标阶段 |
| --- | --- | --- | --- |
| 底部/侧边导航 | 8 页（含复盘、资讯、今日指导） | 6 Tab（总览、行情、持仓、操作、研究、设置） | 阶段 2 增第 7 Tab「指导」 |
| 规则内核 | `configVersion=4`，规则 4.0 | 旧规则（对齐桌面 v3.7.2 / 规则 3.9） | 阶段 1（v1.4.0） |
| 现金仓位 | 现金独立仓位、`cashMode`、`cashRatio*`、最低保留现金硬底线 | v1.4.0 已对齐（旧比例自动迁移；`auto` 按持仓市值占比） | 已完成 |
| 分批建仓 | `batchMode=auto/fixed/once`，按缺口/总资产自动 1–3 天，固定 1–10 天，跨日按剩余缺口÷剩余交易日 | v1.4.0 已对齐（自动 1–3 天 / 固定 1–10 天 / 一次性；`batchStartDate/batchPlannedDays` 跨日） | 已完成 |
| 风险闸门 | 核/卫单只上限、前二大合计、风险贡献、止损/再平衡冷静期、档位两日确认、大额卖出分两日、移动止盈、现金陈旧校验 | v1.4.0 已对齐（同 `group` 并簇；相关性>0.8 自动并簇未下沉） | 已完成（并簇差异待定） |
| 今日指导 / 纸面模拟盘 | 有（独立指导页、模拟盘不同步手机、不写真实账本） | 无 | 阶段 2（v1.5.0） |
| 因子中心 / 双源核验 / 官方源 / 数据源健康 / 证据卡 3.0 / 策略守护 / 错题本 | 有 | 无（仅基础信号/回测/复盘/资讯/穿透） | 阶段 3（v1.6.0） |
| 因子台账 2.0 / 情绪周期主线 / 统一监控中心 | 有 | 无 | 阶段 3 |
| 非持仓量化推荐、渐进回本、前向统计、压力测算、修订账本、成本看板、完整资讯筛选 | 有 | 无或简化 | 阶段 3–4 |
| K 线 / 美股个股 K 线 / 资讯模块 | 完整（含扩展周期、美股） | 简化（40–600 根日/周/月/分钟，美股缺个股） | 阶段 4 |
| 局域网同步 | 合并 / 直接覆盖（双方向） | 作为临时服务端，接收桌面合并结果；保留回滚点 | 阶段 0 兼容，阶段 1 起扩展字段 |

## 3. 同步契约（v1.3.9 起）

### 3.1 负载结构

```json
{
  "appVersion": "1.3.9",
  "syncSchemaVersion": 1,
  "exportedAt": "2027-01-02T10:00:00.000Z",
  "config": { "holdings": [], "customHolidays": [] },
  "portfolio": { "version": 2, "funds": [], "openings": [], "trades": [] },
  "plan": { "configVersion": 4, "targets": [] },
  "watchlist": []
}
```

- 手机 `GET /qp/data?code=` 返回 `{ok, data, base}`；桌面合并后 `POST /qp/apply?code=` 提交 `{data, base, summary}`。
- 桌面合并会保留新增字段（`MergeScalarDict` 遍历两侧所有 key）；但桌面 `Merge` 仅回写 `appVersion/exportedAt/config/portfolio/plan/watchlist`，Android 的 `syncSchemaVersion` 不会回传，属可接受元数据。
- `base` 用于两边判断是否上次同步基线一致（`SameCore` 比对 portfolio/plan/watchlist）；旧 Android 没有 `syncSchemaVersion` 不影响基线判断。

### 3.2 归一化与字段保留规则

Android 入口：`app.js` `__qpSyncApplied()` → `ledger.js` `normalizePortfolio/normalizePlan/normalizeConfig/normalizeWatchlist` → `saveAllData()` → `recomputePlan()`。

- 已知字段：由 `normalize*` 重新规范类型与默认值（与旧版行为一致）。
- **未知字段：原样透传**（`withExtras(src, x)` = 原对象浅拷贝后覆盖已知字段）；覆盖对象包括持仓、基金档案、期初、流水、目标、定投计划/记录、自选及其根对象。
- `plan.targets[*].benchmark` 不再在归一化或保存规则时丢失；`savePlanSettings()` 通过 `prevTargets[code]` 合并原目标字段。
- 检测到桌面 v4.x 规则（`configVersion >= 4` 或存在 `cashMode/cashRatio*/batchMode/coreBand/stableBand`）时，Android v1.3.9 在同步完成页、操作页、规则设置页提示：「已保留桌面 v4.x 规则字段；当前仍按旧口径复算，操作单以桌面为准（v1.4.0 对齐）」。
- v1.3.9 **不**根据 v4 字段生成操作单；旧 `attackRatio/neutralRatio/defenseRatio` 仍用于旧引擎计算。

### 3.3 兼容矩阵

| 手机端 | 桌面 v4.3.0 同步 | 行为 | 风险控制 |
| --- | --- | --- | --- |
| v1.3.8 及更旧 | 接收桌面数据 | `plan.targets` 丢失 `benchmark`；v4 根字段大多保留但手机不识别；按旧规则显示操作单 | 不硬拦；建议升级到 v1.3.9 及以上 |
| v1.3.9（本版） | 接收桌面数据 | 字段完整保留 + 明确差异提示；操作单仍为旧口径 | 提示用户以桌面端操作单为准，不误导 |
| v1.4.0（阶段 1） | 接收桌面数据 | `configVersion=4` 规则生效；校验 schema 版本，必要时先备份/提示不兼容 | 共享 fixtures 回归，字段不再丢失 |
| v1.3.8/v1.3.9 | 桌面端向手机同步 | 桌面 v4.3.0 现状：无版本硬门槛，直接下发合并结果 | 阶段 1 前评估在桌面 `PhoneSyncForm` 增加旧手机版本提示（非本版范围） |

## 4. `plan.json` 字段清单（桌面 v4.3.0）

状态说明：**生效** = Android 当前参与计算；**透传** = v1.3.9 起归一化/保存保留但不参与计算（阶段 1 生效）；**结构性** = 目标/历史/定投容器字段。

| # | 字段 | 类型/默认 | Android 状态 | 说明与阶段 1 要点 |
| --- | --- | --- | --- | --- |
| 1 | `configVersion` | int，默认 4 | 透传 | v4 统一「现金是独立仓位」口径；旧配置 Load/Normalize 迁移 |
| 2 | `cash` | double，0 | 生效 | 可用现金；v4 作为独立仓位计入总资产 |
| 3 | `minCashReserve` | double，0 | 生效 | 硬底线；目标现金 = max(总资产×档位目标现金比例, 最低保留现金) |
| 4 | `cashMode` | string，`custom`/`auto` | 透传 | custom=手工目标权重；auto=按当前持仓金额占比自动配置，不覆盖手工权重 |
| 5 | `cashRatioAttack` | double，0.10 | 透传 | 进攻档目标现金比例（推荐 10%） |
| 6 | `cashRatioNeutral` | double，0.20 | 透传 | 中性档目标现金比例（推荐 20%） |
| 7 | `cashRatioDefense` | double，0.35 | 透传 | 防守档目标现金比例（推荐 35%） |
| 8 | `attackRatio` | double，0.90 | 生效（旧） | 旧兼容字段；桌面 Normalize 回写为 `1-cashRatioAttack`；阶段 1 起以 `cashRatio*` 为准 |
| 9 | `neutralRatio` | double，0.80 | 生效（旧） | 同上，旧档位权益比例 |
| 10 | `defenseRatio` | double，0.65 | 生效（旧） | 同上，旧档位权益比例 |
| 11 | `batchMode` | string，`auto`/`fixed`/`once` | 透传 | auto=按缺口/总资产自动（≤3% 1 天、3–10% 2 天、>10% 3 天）；fixed=固定天数；once=一次性 |
| 12 | `batchFixedDays` | int，3 | 透传 | fixed 模式固定天数（1–5，1 等价一次性） |
| 13 | `dailyBuyPct` | double，33 | 生效（旧） | 旧分批比例；fixed 模式按 `100/dailyBuyPct` 反推天数 |
| 14 | `batchPlannedDays` | int，0 | 透传 | 本轮分批计划天数（桌面持久化） |
| 15 | `batchStartDate` | string，`YYYY-MM-DD` | 生效 | 跨日分批起始交易日；按剩余缺口÷剩余交易日摊预算 |
| 16 | `assetHistory` | `[{date,totalAssets}]` | 生效 | 总资产历史（最多 500 点）；只记当时持仓+现金 |
| 17 | `takeProfitDone` | `{code:int}` | 生效 | 分批止盈已执行档位：bit1=+1R，bit2=+2R |
| 18 | `band` | double，3 | 生效 | 卫星仓再平衡带宽（百分点） |
| 19 | `coreBand` | double，5 | 透传 | 核心仓再平衡带宽（百分点） |
| 20 | `minDiff` | double，200 | 生效 | 最小差额 |
| 21 | `minTrade` | double，100 | 生效 | 单笔最低买入（基金级 `minBuyAmount` 可覆盖） |
| 22 | `minRedeemAmount` | double，1 | 生效 | 单笔最低赎回金额/份额门槛 |
| 23 | `maxOrders` | int，4 | 生效 | 单日最多操作笔数 |
| 24 | `enableShortTerm` | bool，true | 生效 | 启用短线止损/止盈矩阵 |
| 25 | `feeGuardDays` | int，0 | 生效 | 持有期硬保护天数（0=不冻结，仅提示赎回费） |
| 26 | `targets` | `[{code,weight,strategyType,benchmark}]` | 生效（目标权重）+透传（benchmark） | 目标权重合计 100%；`strategyType`：trend/reversal/core/value；`benchmark` 阶段 1 起用于基准对照 |
| 27 | `isDefault` | bool，true | 生效 | 是否仍为默认规则 |
| 28 | `riskPerTradePct` | double，0.0075 | 生效 | 单笔风险上限（0.75%） |
| 29 | `maxDailyRiskPct` | double，0.02 | 生效 | 单日风险上限（2%） |
| 30 | `maxFundPct` | double，40（旧） | 生效（旧） | 旧单基金上限；新口径用 `coreMaxFundPct`/`satMaxFundPct` |
| 31 | `maxClusterPct` | double，35 | 生效 | 簇群上限 |
| 32 | `coreMaxFundPct` | double，40 | 透传 | 核心单只上限（% 总资产） |
| 33 | `satMaxFundPct` | double，20 | 透传 | 卫星单只上限（% 总资产） |
| 34 | `top2MaxPct` | double，60 | 透传 | 前两大持仓合计上限（% 总资产） |
| 35 | `riskContribMaxPct` | double，35 | 透传 | 单只风险贡献上限（%） |
| 36 | `coreMinPct` | double，50 | 透传 | 核心配置占比参考下限（占目标权益） |
| 37 | `coreMaxPct` | double，60 | 透传 | 核心配置占比参考上限 |
| 38 | `satMinPct` | double，40 | 透传 | 卫星配置占比参考下限 |
| 39 | `satMaxPct` | double，50 | 透传 | 卫星配置占比参考上限 |
| 40 | `stopCooldownDays` | int，5 | 透传 | 止损/止盈后冷静期（交易日） |
| 41 | `rebalanceCooldownDays` | int，2 | 透传 | 普通再平衡卖出后冷静期（交易日） |
| 42 | `stableBand` | string，空 | 透传 | 档位两日确认：已稳定档位 |
| 43 | `pendingBand` | string，空 | 透传 | 待确认档位 |
| 44 | `pendingBandDays` | int，0 | 透传 | 待确认累计交易日数 |
| 45 | `pendingBandDate` | string，空 | 透传 | 上次确认日期 |
| 46 | `rebalanceSellStart` | `{code:date}` | 透传 | 大额目标再平衡卖出分两日：本轮起始交易日 |
| 47 | `defenseNoBuy` | bool，true | 生效 | 防守档禁止主动买入（含低配补齐） |
| 48 | `takeProfitEnabled` | bool，true | 生效 | 开启分批止盈 |
| 49 | `trailingDrawdownPct` | double，空/默认 | 透传 | 移动止盈回撤阈值 |
| 50 | `dailyLossLimitPct` | double，0.02 | 生效 | 单日亏损限额 |
| 51 | `weeklyLossLimitPct` | double，0.05 | 生效 | 单周亏损限额 |
| 52 | `monthlyLossLimitPct` | double，0.10 | 生效 | 单月亏损限额 |
| 53 | `cashUpdatedAt` | string，空 | 透传 | 现金最近更新时间 |
| 54 | `cashStaleDays` | int，7 | 透传 | 现金陈旧阈值（天） |
| 55 | `dcaPlans` | `[{id,code,name,amount,day,startDate,enabled,note,createdAt}]` | 生效 | 独立定投计划；`day` 1–28 |
| 56 | `dcaRuns` | `[{id,planId,period,date,amount,nav,shares,tradeId,note}]` | 生效 | 定投执行记录；`period` 为 `yyyy-MM` |
| 57 | `targets[*].benchmark` | string，空 | 透传 | 目标基准；v1.3.9 起不再丢失 |

> 附：`assetHistory[*] = {date,totalAssets}`；`rebalanceSellStart` 为对象字典；`takeProfitDone` 为对象字典。Android v1.3.9 的 `normalizePlan` 对上述全部字段（含 `futurePlanField` 等嵌套扩展字段）已验证原样保留，见 `tests/test_sync_compat.js`。

## 5. 共享测试样例与验收（阶段 0）

- 样例：`android/tests/fixtures/desktop_v430_sync_state.json`（合成数据；含完整桌面 v4.3 `plan`、基金/期初/流水/持仓/自选及未知扩展字段）。
- 用例：`android/tests/test_sync_compat.js`（Node 18+，零依赖）：
  1. `plan.json` v4.3 全字段与嵌套扩展字段原样保留；
  2. `plan.targets` 保留 `benchmark` 与未来字段；
  3. v4.0 现金/分批/风控状态字段逐项存在；
  4. `normalizePlan` 二次归一化幂等；
  5. `portfolio/config` 归一化保留基金、期初、流水、持仓与配置扩展字段；
  6. `watchlist` 保留扩展字段；
  7. 同步负载声明 `syncSchemaVersion=1` 与版本号 `1.4.0`、规则设置页含 v4 现金比例字段。
- 运行：`cd android && node tests/test_sync_compat.js`，当前结果 **7 PASS / 0 FAIL**。
- 阶段 0 验收口径：
  - [x] Android 接收桌面 v4.3 同步数据后，`plan/portfolio/config/watchlist` 所有已知与未知字段不丢失；
  - [x] 在规则设置页保存目标权重后，`benchmark` 等目标扩展字段仍在；
  - [x] 检测到 v4.x 字段时，同步完成页、操作页、规则设置页有清晰差异提示；
  - [x] `syncSchemaVersion` 写入负载；旧版同步流程（配对码、覆盖/合并、回滚点）不变；
  - [x] 阶段 0：`AndroidManifest.xml` `versionCode=24` / `versionName=1.3.9`、`app.js APP_VERSION='1.3.9'`、启动页版本一致；v1.3.9 APK 已构建；
  - [x] 阶段 1：版本号升至 `versionCode=26` / `versionName=1.4.0`；`tests/test_plan_v4.js` 18 项 + `tests/test_sync_compat.js` 7 项全部通过；无头浏览器已验证规则设置页读写与自动模式保存；
  - [x] 阶段 1 真机 K40 实测（2027-01-02，build 26，192.168.1.4:42425）：总览「防守档 / 2027-01-02 休市 · 行情 2026-12-31」与操作页口径一致；已修复总览档位口径与北京时间/休市日期；持仓 11 只 ¥4,455.13 / 现金 ¥2,000.00 / 总资产 ¥6,455.13 未变；UTC / America/New_York / Asia/Shanghai 测试均 18 PASS；桌面端同步修复 QpClock 北京时间、节假日窗口判断，自测 173 项全部 PASS；
  - [ ] 桌面端旧手机版本提示（阶段 1 前评估补入）。

## 6. 分阶段路线与验收

### 阶段 0 — v1.3.9（本次）
定契约、透传字段、提示差异、共享样例。**不改变操作单计算规则**。

### 阶段 1 — v1.4.0：对齐桌面 v4.0 交易内核
- 移植/对齐 `PlanConfig` `configVersion=4` 归一化：旧配置迁移、`cashMode`、`cashRatio*` 默认 10/20/35、`minCashReserve` 硬底线、`batchMode`（auto/fixed/once）、`batchFixedDays`、`batchPlannedDays`、`batchStartDate` 跨日摊分。
- 对齐新风控闸门：`coreBand`、核心/卫星上限、前二大合计、风险贡献、止损/再平衡冷静期、档位两日确认（`stableBand/pendingBand*`）、大额目标再平衡卖出两日（`rebalanceSellStart`）、`trailingDrawdownPct`、`cashUpdatedAt/cashStaleDays`、`benchmark`。
- Android 规则设置页改版：现金独立仓位/模式/档位现金比例/分批方式编辑；保存时不再写旧 `attackRatio` 为准。
- 共享 fixtures：从桌面 `PlanConfig`/`buildPlan` 生成多组输入（含进攻/中性/防守、现金充足/不足、auto/fixed/once、跨日分批、各类风控闸门），与 Android `core.js` 输出逐项比对（订单方向、金额、冻结原因、未通过订单、规则摘要字段）。
- 验收：同一 fixture 下两端操作单一致（金额误差 ≤0.01 元）；`configVersion=3` 旧数据首次升级自动迁移并留回滚点；与桌面 v4.3.0 双向同步 3 次往返无字段丢失。
- 版本建议：`v1.4.0` / `versionCode=26`；同步 `android/README.md`、站点 `data/tools.yaml` 的 Android 版本。

### 阶段 2 — v1.5.0：对齐 v3.8 今日指导与纸面模拟盘
- 新增底部第 7 个 Tab「指导」（或按移动端信息架构评估放置于总览入口 + 独立页；默认按独立 Tab 设计）。
- 今日指导：按当前持仓/现金/规则生成可读建议卡片；纸面模拟盘：独立虚拟账本、模拟成交、收益统计，默认不同步手机真实账本、不写入真实账本、不参与真实操作单。
- 纸面模拟盘数据独立目录/命名空间（如 `paperPortfolio/paperPlan`），同步负载默认不含或仅桌面端可选导出只读快照；明确与真实账本隔离。
- 验收：模拟盘操作不改变真实 `portfolio.json`/`plan.json`；回滚/清除模拟数据不影响真实账本；与桌面 v4.3.0 指导口径一致（同输入同结论/同风险提示）。

### 阶段 3 — v1.6.0：追平 v4.1–v4.3 研究与监控
- 推荐混合架构：**核心决策本地算，重型研究与告警由桌面生成只读研究快照同步到手机展示**，后续再逐步下沉 JS 本地重算；不删减功能。
- 覆盖：因子中心、双源核验、官方源、数据源健康路由、证据卡 3.0、策略守护、错题本、因子台账 2.0、情绪周期主线、统一监控中心、非持仓量化推荐、渐进回本计划、前向统计、压力测算、修订账本、成本看板、完整资讯筛选。
- 只读快照 schema（草案）：`researchSnapshot.json` 带 `schemaVersion`、`generatedAt`、`desktopVersion`、`sections{factors,monitor,sentiment,ledger,cost,forward,stress,recommendations,guard,mistakes}`；手机展示时标注生成时间与数据来源，不把过期快照误当实时。
- 验收：手机可查看全部研究模块（无空白页）；快照过期/缺失时有明确空状态；不反向覆盖桌面研究数据。

### 阶段 4 — 体验补齐与全量核验（版本另定）
- 扩展 K 线周期/历史范围、美股个股 K 线、资讯模块完整筛选；全量 UI 回归（真机 K40 先测，vivo 只装最新版）、同步往返、离线/弱网与升级迁移测试。
- 验收：Android 与桌面 v4.3.0 功能清单逐项核对无遗漏；发布 APK 到 GitHub Release 并同步站点版本（需用户明确“推送发布”后执行）。

## 7. 待拍板事项（阶段 1 开始前）
1. Android 旧 `plan.json` 首次迁移到 `configVersion=4` 时：是否沿用桌面默认 `cashRatioAttack/Neutral/Defense = 10%/20%/35%` 且保留用户旧比例换算（`cashRatio = 1 - 旧 ratio`）？
2. `cashMode=auto` 的自动现金权重，是否完全按桌面算法（按当前持仓金额占比）在手机端复刻，还是仅同步展示、编辑仍限 `custom`？
3. 阶段 3 研究快照是否纳入局域网同步负载（新增 `researchSnapshot` 字段），还是单独文件导入/导出？
4. 桌面端是否在阶段 1 同步前加入旧手机版本提示（`PhoneSyncForm` 读取 `phoneData.appVersion`，低于 `1.4.0` 提示升级）？

## 8. 阶段 1 交付记录（Android v1.4.0）

- **版本**：`versionCode=26` / `versionName=1.4.0`；`app.js APP_VERSION='1.4.0'`、启动页版本同步；同步负载 `syncSchemaVersion=1` 不变。
- **`ledger.js`**：`normalizePlan` 与桌面 `PlanStore.NormalizeConfig` 同口径重写：`configVersion<4` 旧比例迁移（1/0.85/0.70 → 现金 0/15/30%）、`cashMode`、`cashRatioAttack/Neutral/Defense`、`batchMode/batchFixedDays/batchPlannedDays/batchStartDate`、`coreBand`、`coreMaxFundPct/satMaxFundPct/top2MaxPct/riskContribMaxPct/maxClusterPct`、`coreMinPct/coreMaxPct/satMinPct/satMaxPct`、`stopCooldownDays/rebalanceCooldownDays`、`stableBand/pendingBand*`、`rebalanceSellStart`、`assetHistory` 排序去重限 500、`takeProfitDone` 掩码、`cashUpdatedAt/cashStaleDays`、`trailingDrawdownPct`、日/周/月亏损限额；`blankPlan()` 升级 v4 默认值。
- **`core.js`**：
  - `fetchSnapshot` 增加 `klines['__bench_hs300']` 基准 K 线（沪深300）供卫星仓 RS20 判断；
  - `evaluateEntry`：卫星仓要求 20 日相对沪深300 `RS20>0`；全角色现价高于 MA20 >8% 不追涨；核心/价值仍要求收盘 ≥MA60；
  - 新增 `resolveConfirmedBand`（覆盖度 <40 防守、<60 不得进攻、趋势总闸；两日确认写 `stableBand/pendingBand`）、分批辅助函数（`fixedDaysFromPct/chooseAutoDays/resolveBatch/batchModeLabel`）、`buildBuyBudgetV4`；
  - `buildPlan` 重写为规则 v4.0：现金独立仓位、`cashMode=auto` 有效权重、两日确认、风控历史日/周/月（倒数第1/5/20点）、回撤 5/10/15% 与日/周/月亏损限额、15% 熔断 5 交易日、跨日分批、未通过 Gate（含 COOLDOWN、PAUSED、LIMIT）、核心/卫星/前二/风险贡献/簇群上限、大额目标再平衡卖出分两日、`rebalanceSellStart`、`cashUpdatedAt` 陈旧提示、待确认买入占用可用现金且不改写 `plan.cash`。
- **`app.js`**：规则设置页重写为 v4 字段（现金模式、三档目标现金比例、分批方式/固定天数、核心带宽、核心/卫星/前二/风险贡献/簇群上限、冷静期、最低保留现金硬底线不高于现金限制）；`savePlanSettings()` 回写 `attackRatio=1-cashRatio*` 兼容旧字段、更新 `cashUpdatedAt`、切换模式/天数重置分批起点、保留 `targets` 扩展字段；操作页展示目标现金/现金比例/分批状态；移除旧“桌面 v4 字段未生效”提示；总览兜底比例改用 v4 现金比例；关于页更新 v4.0 说明。
- **测试**：新增 `tests/test_plan_v4.js`（18 项，含北京时间/休市/账本默认日期多时区检查），覆盖桌面 v4 自检硬口径与 `buildPlan` 集成路径；`tests/test_sync_compat.js` 更新版本断言，7 项通过；`node --check` 通过；无头浏览器验证设置页字段、保存回写、自动模式权重保留、操作页无旧提示。
- **构建 26 真机修复与双端同类问题**：
  - Android：总览档位改用计划有效档位 `pr.band`，与操作页防守档一致；新增 `beijingNow/beijingDateStr` 与 `snapshot.phaseDate`，总览顶部显示「2027-01-02 休市 · 行情 2026-12-31」；账本默认日期、操作单、定投/确认日、公告更新时间、备份文件名改用北京时间。
  - 桌面端：新增 `QpClock`（UTC+8，不受系统时区影响）并统一替换 168 处 `DateTime.Now/Today`；`QuoteService.PhaseOf`、刷新间隔、窗口状态、资讯/竞价/后台判断统一接入 `QpTradeCalendar.IsTradingDay`，工作日节假日按休市处理；新增北京时间/节假日自测，自测 173 项 0 失败。
  - K40 实测：build 26 覆盖安装后总览/操作/持仓页正常，持仓 11 只、¥4,455.13、现金 ¥2,000.00、总资产 ¥6,455.13 数据未变，logcat 无 JS 异常。
- **未完成/差异**：未推送 GitHub、未同步站点/私有归档/Windows 文档（需用户明确发布指令）；相关性>0.8 自动并簇仍按 `group` 并簇，未下沉相关系数计算；桌面 `trailingDrawdownPct` 等只读透传字段未在 Android 界面编辑；桌面端旧手机版本提示仍未做。

## 9. 历史变更记录（Android v1.3.9）
- `ledger.js`：新增 `withExtras()`，在 `normalizeHolding/normalizeFund/normalizePortfolio/normalizePlan/normalizeWatchlist` 中透传未知字段；`plan.targets` 保留 `benchmark`；定投计划/记录透传扩展字段。
- `app.js`：`APP_VERSION='1.3.9'`；`SYNC_SCHEMA_VERSION=1` 写入 `buildSyncState()`；新增 `planHasDesktopV4()` 并在同步完成页、操作页、规则设置页提示规则口径差异；`savePlanSettings()` 合并保留目标扩展字段。
- `AndroidManifest.xml`：`versionCode=24` / `versionName=1.3.9`；`index.html` 启动页版本同步。
- 新增 `tests/fixtures/desktop_v430_sync_state.json`、`tests/test_sync_compat.js`、`docs/android-desktop-v4.3.0-alignment.md`；更新 `android/README.md`。
- 未改动：操作单计算规则、`core.js`、`research.js`、原生同步服务 `LanSyncServer.java`、桌面端源码。


## v1.4.1 增补：桌面 v4.4.0 `researchSnapshot` 只读对齐（2027-01-02）

- **范围**：Android 端不承担 v4.4 的 P0–P2 研究计算（组合级回测、多资产稳健性、因子 V3、PBO/DSR、锁箱、参数高原、walk-forward、前向验证、归因、晋升均在桌面 `QpResearchV44Service.UpdateAll` 计算），只做同步字段兼容、本地只读持久化与「研究 → 桌面」Tab 展示。
- **同步契约增量**：同步负载保持 `{appVersion, syncSchemaVersion, exportedAt, config, portfolio, plan, watchlist}` 不变，新增可选 `researchSnapshot`（缺失时不发送）；桌面合并时桌面快照优先、手机旧值兜底；Android 收到后校验 `schemaVersion` 后保存 `research_snapshot.json`，旧桌面不发送时保留既有快照；旧 Android 忽略未知字段。导出备份新增 `researchSnapshot`，导入备份恢复；清空/首次建账保留只读快照。
- **快照模型（`qp.research.v1`）**：顶层含 `generatedAt/appVersion/ruleVersion/universeTotal/universeLoaded/symbols/tradingDays/factorCount/passedCount/pbo/pboCombos/pboStrategies/trialCount/stressReturnHalfFee/stressReturnBaseFee/stressReturnOneHalfFee/stressReturnDoubleFee/portfolio/multiAsset/missingAssets/dsr/plateau/walkForward/lockbox/factorDecisions/clusters/forward/attribution/failures/promotions/notes`；缺失数值由桌面写为 `null`，Android 显示「—」。
- **只读 UI 边界**：Tab 「桌面」固定在分段第 5 项；顶部声明「只读展示 · 不参与本机操作单/策略计算」；不写 `plan.json`、不改目标权重/规则/账本；无快照时显示引导（桌面更新体检 → 设置同步）。
- **验收**：`test_sync_compat.js` 9 项通过（含快照透传、`research_snapshot.json` 读写、`__qpSyncApplied` 接收、Tab 与只读文案、Manifest/index 版本）；`test_plan_v4.js` 18 项 × UTC/America/New_York/Asia/Shanghai 通过；APK build 27 / v1.4.1 资源核对通过。
