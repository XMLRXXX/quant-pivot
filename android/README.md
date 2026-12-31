# 枢机 QuantPivot · Android 端 v1.0.0

独立运行的安卓 WebView 基金账本与决策台：持仓、期初快照、流水、目标权重、操作单规则、现金与自选均保存在手机本机（`localStorage` 键前缀 `qp_file_`），只计算、不自动下单。

## 目录

- `app/src/main/assets/www/`：H5 界面与计算引擎（`index.html`、`style.css`、`core.js`、`ledger.js`、`app.js`）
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

## 与桌面端同步

桌面端 v3.5 设置页「手机同步…」或托盘菜单可连接同一 Wi-Fi 下的手机：手机设置页点「开启同步」显示临时地址与配对码，桌面先预览合并结果，确认后自动备份并写回；同步只交换账本、目标权重、规则与自选，不传输 API Key。手机端同步前自动保留回滚点。
