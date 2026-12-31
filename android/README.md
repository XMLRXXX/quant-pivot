# 枢机 QuantPivot · Android 端 v1.2.0

独立运行的安卓 WebView 基金账本与决策台：总览、行情、持仓、操作、研究、设置六个 Tab；持仓、期初快照、流水、目标权重、操作单规则、现金与自选均保存在手机本机（`localStorage` 键前缀 `qp_file_`），只计算、不自动下单。

## 目录

- `app/src/main/assets/www/`：H5 界面与计算引擎（`index.html`、`style.css`、`core.js`、`ledger.js`、`app.js`、`research.js`）
  - `research.js`：信号中心、策略回测（前 70% 样本内 / 后 30% 样本外）、复盘汇总、财经快讯、基金前十大穿透解析
  - `core.js`：K 线抓取（支持 40–600 根）与技术指标（SMA/EMA/MACD/RSI/ATR）
- `app/src/main/assets/seed/`：首次启动可选载入的演示账本（3 只示例基金，公开数据）
- `app/src/main/java/com/xmlrxxx/quantpivot/MainActivity.java`：WebView 容器、原生桥接与同步前端控制
- `app/src/main/java/com/xmlrxxx/quantpivot/LanSyncServer.java`：局域网同步服务（HTTP + UDP 39527 广播发现，6 位配对码，2 分钟有效）
- `tools/build_apk.sh`：无 Gradle 打包脚本（aapt2 + javac + d8 + zipalign + apksigner）
- `tools/preview_server.py`：桌面浏览器预览与自测用静态/代理服务器

## 构建

需要 JDK 17、Android SDK build-tools 35.0.0 与 platform android-35（脚本默认读取 `ANDROID_HOME` / `ANDROID_SDK_ROOT`，或 `~/android-sdk`）。

```bash
cd android
QUANTPIVOT_KEYSTORE=/path/to/your.keystore \
QUANTPIVOT_KS_PASS='your-password' \
bash tools/build_apk.sh
```

输出：`build/QuantPivot-Android-<versionName>.apk`。请使用自己的签名 keystore；不要将 keystore、密码或真实持仓提交到仓库。


## v1.2.0 新增（与桌面端 v3.7.0 同口径，规则 v3.6）

- 交易内核对齐桌面端：目标配置校验（重复/空代码/非持仓/缺目标/权重合计≠100±0.05 阻断）、最低保留现金 `minCashReserve`、基于 `assetHistory` 的回撤/日周月亏损风险闸门与 15% 熔断冷却、买入预算硬约束、+1R/+2R 分批止盈位图记档、持有天数只统计真实买入、反转仓 ATR 止损成本口径、中性技术观察信号。
- 操作页：数据 WARN 去重，告警只拼接一次；目标配置对照改为中性状态（仅可执行订单高亮，未通过显示 Gate 原因，预算类显示低配差额）；规则卡新增最低保留现金、风控历史、回撤/日周月亏损、熔断与亏损限额说明；设置页可编辑最低保留现金。
- 同步：桌面端 v3.7.0 支持「合并同步 / 直接覆盖（桌面→手机 / 手机→桌面）」三选一，直接覆盖不做字段合并；手机端接收/写回包含 `minCashReserve`、`assetHistory`、`takeProfitDone`、`circuitBreakerUntil` 等新字段，并保留同步前回滚点。
- 版本：`versionCode=4` / `versionName=1.2.0`；本版不包含 Android 通知栏/定时提醒。

## v1.1.0 新增

- 底部导航新增「研究」Tab：信号中心（自选与持仓代理 K 线扫描）、策略回测（三套固定预设策略、T+1、双边 0.25%、样本内外对照与资金曲线）、复盘（今日操作/轨迹/账本质量/纪律核对）、资讯（东财快讯，新浪 7×24 兜底）。
- 行情、持仓与基金详情新增「查看日 K 线 / 代理 K 线」弹层：最近 60 根 K 线、MA5/MA20、点击或前后步进查看单日 OHLC 与技术面。
- 基金详情新增前十大股票穿透风险卡：使用最新季报前十大与截止日期；ETF 联接基金自动改用对应 ETF 前十大并标注，季报披露有滞后。
- 设置页新增「消息面与量能目标」卡：消息面偏置（-15%~+15%）与量能目标（万亿）可在手机上直接修改保存。
- 版本号升至 `versionCode=3` / `versionName=1.1.0`；仍只计算、不自动下单。

## 与桌面端同步

桌面端 v3.5 设置页「手机同步…」或托盘菜单可连接同一 Wi-Fi 下的手机：手机设置页点「开启同步」显示临时地址与配对码，桌面先预览合并结果，确认后自动备份并写回；同步只交换账本、目标权重、规则与自选，不传输 API Key。手机端同步前自动保留回滚点。
