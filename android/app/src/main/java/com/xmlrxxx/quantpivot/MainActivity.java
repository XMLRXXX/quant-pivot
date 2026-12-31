package com.xmlrxxx.quantpivot;

import android.annotation.SuppressLint;
import android.app.Activity;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.PackageInfo;
import android.graphics.Color;
import android.graphics.Insets;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.Base64;
import android.util.Log;
import android.view.View;
import android.view.ViewGroup;
import android.view.Window;
import android.view.WindowManager;
import android.view.WindowInsets;
import android.view.WindowInsetsController;
import android.webkit.ConsoleMessage;
import android.webkit.JavascriptInterface;
import android.webkit.WebChromeClient;
import android.webkit.WebResourceRequest;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.FrameLayout;
import android.widget.Toast;

import org.json.JSONObject;

import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.nio.charset.Charset;
import java.nio.charset.StandardCharsets;
import java.security.KeyStore;
import java.util.Iterator;
import java.util.concurrent.atomic.AtomicInteger;

import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;

public class MainActivity extends Activity {
    private static final String TAG = "QuantPivot";
    private static final int REQ_EXPORT = 4101;
    private static final int REQ_IMPORT = 4102;
    private static final int MAX_BODY_BYTES = 4 * 1024 * 1024;
    private static final String START_URL = "file:///android_asset/www/index.html";
    private static final String SECRET_ALIAS = "quantpivot_secret_master_v1";
    private static final String SECRET_PREFS = "qp_secrets";

    private WebView webView;
    private FrameLayout root;
    private final Handler mainHandler = new Handler(Looper.getMainLooper());
    private final AtomicInteger requestSeq = new AtomicInteger(1);
    private volatile boolean pageReady = false;
    private LanSyncServer syncServer = null;
    private boolean darkChrome = false;

    private String pendingExportName = "";
    private String pendingExportContent = "";
    private boolean exportPending = false;

    @SuppressLint({"SetJavaScriptEnabled", "AddJavascriptInterface"})
    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);

        Window window = getWindow();
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            window.setDecorFitsSystemWindows(false);
        } else {
            window.getDecorView().setSystemUiVisibility(
                    View.SYSTEM_UI_FLAG_LAYOUT_STABLE
                            | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN
                            | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION);
        }
        window.setStatusBarColor(Color.TRANSPARENT);
        window.setNavigationBarColor(Color.TRANSPARENT);
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            window.setStatusBarContrastEnforced(false);
            window.setNavigationBarContrastEnforced(false);
        }

        root = new FrameLayout(this);
        root.setBackgroundColor(Color.parseColor("#F4F7FC"));
        root.setLayoutParams(new ViewGroup.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT));
        root.setFitsSystemWindows(false);

        webView = new WebView(this);
        webView.setLayoutParams(new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT));
        webView.setBackgroundColor(Color.parseColor("#F4F7FC"));
        webView.setOverScrollMode(View.OVER_SCROLL_NEVER);
        webView.setVerticalScrollBarEnabled(false);
        webView.setHorizontalScrollBarEnabled(false);
        webView.setFitsSystemWindows(false);
        root.addView(webView);

        setContentView(root);
        configureWebView();

        // 给 root( FrameLayout ) 内边距，让 WebView 真正缩进到状态栏/导航栏/输入法安全区内；
        // WebView 自身的 setPadding 在 Chromium 中不可靠，内容仍可能画到状态栏下面。
        root.setOnApplyWindowInsetsListener(new View.OnApplyWindowInsetsListener() {
            @Override
            public WindowInsets onApplyWindowInsets(View v, WindowInsets insets) {
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
                    Insets sys = insets.getInsets(
                            WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout());
                    Insets ime = insets.getInsets(WindowInsets.Type.ime());
                    v.setPadding(sys.left, sys.top, sys.right, Math.max(sys.bottom, ime.bottom));
                } else {
                    v.setPadding(insets.getSystemWindowInsetLeft(), insets.getSystemWindowInsetTop(),
                            insets.getSystemWindowInsetRight(),
                            Math.max(insets.getSystemWindowInsetBottom(), insets.getStableInsetBottom()));
                }
                return WindowInsets.CONSUMED;
            }
        });
        root.requestApplyInsets();

        applyChrome(false);
        webView.loadUrl(START_URL);
    }

    private void configureWebView() {
        WebSettings s = webView.getSettings();
        s.setJavaScriptEnabled(true);
        s.setDomStorageEnabled(true);
        s.setDatabaseEnabled(true);
        s.setAllowFileAccess(true);
        s.setAllowContentAccess(true);
        s.setSupportZoom(false);
        s.setBuiltInZoomControls(false);
        s.setDisplayZoomControls(false);
        s.setSupportMultipleWindows(false);
        s.setJavaScriptCanOpenWindowsAutomatically(false);
        s.setUseWideViewPort(false);
        s.setLoadWithOverviewMode(false);
        s.setMediaPlaybackRequiresUserGesture(true);
        s.setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);
        s.setCacheMode(WebSettings.LOAD_DEFAULT);
        String ua = s.getUserAgentString();
        s.setUserAgentString(ua + " QuantPivotAndroid/0.1.0");

        webView.setWebViewClient(new WebViewClient() {
            @Override
            public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
                Uri uri = request.getUrl();
                if (uri == null) return true;
                String scheme = uri.getScheme();
                String path = uri.getPath();
                if ("file".equals(scheme) && path != null && path.startsWith("/android_asset/")) {
                    return false;
                }
                if ("https".equals(scheme) || "http".equals(scheme)) {
                    try {
                        startActivity(new Intent(Intent.ACTION_VIEW, uri));
                    } catch (Exception ignored) { }
                }
                return true;
            }

            @Override
            public void onPageFinished(WebView view, String url) {
                pageReady = true;
            }
        });

        webView.setWebChromeClient(new WebChromeClient() {
            @Override
            public boolean onConsoleMessage(ConsoleMessage cm) {
                Log.d(TAG, "web: " + cm.message() + " (" + cm.sourceId() + ":" + cm.lineNumber() + ")");
                return true;
            }
        });

        webView.addJavascriptInterface(new Bridge(), "QpNative");
    }

    private void applyChrome(boolean dark) {
        darkChrome = dark;
        int bg = Color.parseColor(dark ? "#0A0F1A" : "#F4F7FC");
        if (root != null) root.setBackgroundColor(bg);
        if (webView != null) webView.setBackgroundColor(bg);
        Window window = getWindow();
        window.setStatusBarColor(Color.TRANSPARENT);
        window.setNavigationBarColor(Color.TRANSPARENT);
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            WindowInsetsController c = window.getInsetsController();
            if (c != null) {
                int mask = WindowInsetsController.APPEARANCE_LIGHT_STATUS_BARS
                        | WindowInsetsController.APPEARANCE_LIGHT_NAVIGATION_BARS;
                c.setSystemBarsAppearance(dark ? 0 : mask, mask);
            }
        } else {
            int flags = window.getDecorView().getSystemUiVisibility();
            int light = View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR
                    | (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O
                    ? View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR : 0);
            window.getDecorView().setSystemUiVisibility(dark ? (flags & ~light) : (flags | light));
        }
    }

    private void callJs(String js) {
        if (webView == null) return;
        mainHandler.post(() -> {
            if (webView != null) {
                try {
                    webView.evaluateJavascript(js, null);
                } catch (Exception e) {
                    Log.w(TAG, "callJs failed: " + e.getMessage());
                }
            }
        });
    }

    private static String jsQuote(String s) {
        return JSONObject.quote(s == null ? "" : s);
    }

    private static String readAll(InputStream in, int maxBytes) throws IOException {
        ByteArrayOutputStream out = new ByteArrayOutputStream();
        byte[] buf = new byte[8192];
        int n;
        int total = 0;
        while ((n = in.read(buf)) != -1) {
            total += n;
            if (total > maxBytes) throw new IOException("响应过大");
            out.write(buf, 0, n);
        }
        return new String(out.toByteArray(), StandardCharsets.UTF_8);
    }

    private File safeDataFile(String name) throws IOException {
        if (name == null || !name.matches("[A-Za-z0-9_.-]{1,64}")) {
            throw new IOException("非法数据名");
        }
        File dir = new File(getFilesDir(), "qp");
        if (!dir.exists() && !dir.mkdirs()) throw new IOException("无法创建数据目录");
        File f = new File(dir, name);
        String base = dir.getCanonicalPath();
        if (!f.getCanonicalPath().startsWith(base + File.separator)) throw new IOException("非法路径");
        return f;
    }

    private void startFetch(final String id, final String url, final String headersJson, final String charset) {
        new Thread(() -> {
            boolean ok = false;
            int status = 0;
            String body = "";
            String error = "";
            java.net.HttpURLConnection conn = null;
            try {
                if (url == null || !url.startsWith("https://")) {
                    throw new IOException("仅允许 HTTPS 数据源");
                }
                conn = (java.net.HttpURLConnection) java.net.URI.create(url).toURL().openConnection();
                conn.setRequestMethod("GET");
                conn.setConnectTimeout(12000);
                conn.setReadTimeout(15000);
                conn.setInstanceFollowRedirects(true);
                conn.setRequestProperty("User-Agent",
                        "Mozilla/5.0 (Linux; Android " + Build.VERSION.RELEASE + "; " + Build.MODEL
                                + ") AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Mobile Safari/537.36");
                conn.setRequestProperty("Accept", "*/*");
                conn.setRequestProperty("Accept-Language", "zh-CN,zh;q=0.9");
                if (headersJson != null && !headersJson.isEmpty()) {
                    try {
                        JSONObject h = new JSONObject(headersJson);
                        Iterator<String> keys = h.keys();
                        while (keys.hasNext()) {
                            String k = keys.next();
                            String v = h.optString(k, "");
                            if (v != null && !v.isEmpty()) conn.setRequestProperty(k, v);
                        }
                    } catch (Exception ignored) { }
                }
                status = conn.getResponseCode();
                InputStream in = status >= 200 && status < 400 ? conn.getInputStream() : conn.getErrorStream();
                if (in != null) {
                    ByteArrayOutputStream raw = new ByteArrayOutputStream();
                    byte[] buf = new byte[8192];
                    int n, total = 0;
                    while ((n = in.read(buf)) != -1) {
                        total += n;
                        if (total > MAX_BODY_BYTES) throw new IOException("响应过大");
                        raw.write(buf, 0, n);
                    }
                    in.close();
                    String cs = (charset == null || charset.isEmpty()) ? "UTF-8" : charset;
                    Charset decoded;
                    try {
                        decoded = Charset.forName(cs);
                    } catch (Exception e) {
                        decoded = StandardCharsets.UTF_8;
                    }
                    body = new String(raw.toByteArray(), decoded);
                }
                ok = status >= 200 && status < 300;
            } catch (Exception e) {
                error = e.getClass().getSimpleName() + ": " + e.getMessage();
                Log.w(TAG, "fetch failed " + url + " -> " + error);
            } finally {
                if (conn != null) conn.disconnect();
            }
            final boolean fOk = ok;
            final int fStatus = status;
            final String fBody = body;
            final String fErr = error;
            final String js = "window.__nativeFetch && window.__nativeFetch(" + jsQuote(id) + ","
                    + (fOk ? "true" : "false") + "," + fStatus + "," + jsQuote(fBody) + ","
                    + jsQuote(fErr) + ");";
            mainHandler.post(() -> {
                if (webView != null) {
                    try {
                        webView.evaluateJavascript(js, null);
                    } catch (Exception e) {
                        Log.w(TAG, "fetch callback failed: " + e.getMessage());
                    }
                }
            });
        }, "qp-fetch-" + requestSeq.getAndIncrement()).start();
    }

    // ---------------- Secrets (Android Keystore AES-GCM) ----------------

    private SecretKey getOrCreateSecretKey() throws Exception {
        KeyStore ks = KeyStore.getInstance("AndroidKeyStore");
        ks.load(null);
        if (!ks.containsAlias(SECRET_ALIAS)) {
            KeyGenerator kg = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore");
            KeyGenParameterSpec spec = new KeyGenParameterSpec.Builder(
                    SECRET_ALIAS,
                    KeyProperties.PURPOSE_ENCRYPT | KeyProperties.PURPOSE_DECRYPT)
                    .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
                    .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
                    .setKeySize(256)
                    .build();
            kg.init(spec);
            kg.generateKey();
        }
        KeyStore.SecretKeyEntry entry = (KeyStore.SecretKeyEntry) ks.getEntry(SECRET_ALIAS, null);
        return entry.getSecretKey();
    }

    private boolean saveSecretValue(String name, String value) {
        if (!"ths".equals(name) && !"tushare".equals(name)) return false;
        SharedPreferences sp = getSharedPreferences(SECRET_PREFS, MODE_PRIVATE);
        if (value == null || value.isEmpty()) {
            sp.edit().remove("sec_" + name).apply();
            return true;
        }
        try {
            SecretKey key = getOrCreateSecretKey();
            Cipher c = Cipher.getInstance("AES/GCM/NoPadding");
            c.init(Cipher.ENCRYPT_MODE, key);
            byte[] iv = c.getIV();
            byte[] ct = c.doFinal(value.getBytes(StandardCharsets.UTF_8));
            String packed = Base64.encodeToString(iv, Base64.NO_WRAP) + ":"
                    + Base64.encodeToString(ct, Base64.NO_WRAP);
            sp.edit().putString("sec_" + name, packed).apply();
            return true;
        } catch (Exception e) {
            Log.w(TAG, "save secret failed: " + e.getMessage());
            return false;
        }
    }

    private String readSecretValue(String name) {
        SharedPreferences sp = getSharedPreferences(SECRET_PREFS, MODE_PRIVATE);
        String packed = sp.getString("sec_" + name, "");
        if (packed == null || !packed.contains(":")) return "";
        try {
            String[] parts = packed.split(":", 2);
            byte[] iv = Base64.decode(parts[0], Base64.NO_WRAP);
            byte[] ct = Base64.decode(parts[1], Base64.NO_WRAP);
            KeyStore ks = KeyStore.getInstance("AndroidKeyStore");
            ks.load(null);
            if (!ks.containsAlias(SECRET_ALIAS)) return "";
            KeyStore.SecretKeyEntry entry = (KeyStore.SecretKeyEntry) ks.getEntry(SECRET_ALIAS, null);
            Cipher c = Cipher.getInstance("AES/GCM/NoPadding");
            c.init(Cipher.DECRYPT_MODE, entry.getSecretKey(), new GCMParameterSpec(128, iv));
            return new String(c.doFinal(ct), StandardCharsets.UTF_8);
        } catch (Exception e) {
            Log.w(TAG, "read secret failed: " + e.getMessage());
            return "";
        }
    }

    private String secretStatusJson() {
        JSONObject o = new JSONObject();
        try {
            SharedPreferences sp = getSharedPreferences(SECRET_PREFS, MODE_PRIVATE);
            o.put("ths", sp.contains("sec_ths"));
            o.put("tushare", sp.contains("sec_tushare"));
        } catch (Exception ignored) { }
        return o.toString();
    }

    private String appVersionName() {
        try { return getPackageManager().getPackageInfo(getPackageName(), 0).versionName; }
        catch (Exception e) { return "1.0.0"; }
    }

    private void setKeepScreenOn(final boolean on) {
        runOnUiThread(new Runnable() {
            @Override public void run() {
                try {
                    if (webView == null || webView.getWindowToken() == null) return;
                    Window w = getWindow();
                    if (on) w.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
                    else w.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
                    if (webView != null) webView.setKeepScreenOn(on);
                } catch (Exception ignored) { }
            }
        });
    }

    private synchronized void stopSyncServerInternal(String reason) {
        LanSyncServer s = syncServer;
        syncServer = null;
        if (s != null) {
            try { s.stop(reason); } catch (Exception ignored) { }
            setKeepScreenOn(false);
        }
    }

    private final LanSyncServer.Listener syncListener = new LanSyncServer.Listener() {
        @Override public void onApplied(String dataJson, String baseJson) {
            callJs("window.__qpSyncApplied && window.__qpSyncApplied(" + jsQuote(dataJson) + "," + jsQuote(baseJson) + ");");
        }
        @Override public void onStopped(String reason) {
            setKeepScreenOn(false);
            callJs("window.__qpSyncStopped && window.__qpSyncStopped(" + jsQuote(reason) + ");");
        }
    };

    class Bridge {
        @JavascriptInterface
        public String loadData(String name) {
            try {
                File f = safeDataFile(name);
                if (!f.exists()) return "";
                try (FileInputStream in = new FileInputStream(f)) {
                    return readAll(in, 512 * 1024);
                }
            } catch (Exception e) {
                Log.w(TAG, "loadData: " + e.getMessage());
                return "";
            }
        }

        @JavascriptInterface
        public boolean saveData(String name, String content) {
            try {
                File f = safeDataFile(name);
                File tmp = new File(f.getParentFile(), f.getName() + ".tmp");
                try (FileOutputStream out = new FileOutputStream(tmp)) {
                    out.write((content == null ? "" : content).getBytes(StandardCharsets.UTF_8));
                    out.getFD().sync();
                }
                if (!tmp.renameTo(f)) {
                    try (FileOutputStream out = new FileOutputStream(f)) {
                        out.write((content == null ? "" : content).getBytes(StandardCharsets.UTF_8));
                    }
                    tmp.delete();
                }
                return true;
            } catch (Exception e) {
                Log.w(TAG, "saveData: " + e.getMessage());
                return false;
            }
        }

        @JavascriptInterface
        public String readAsset(String path) {
            try (InputStream in = getAssets().open(path)) {
                ByteArrayOutputStream out = new ByteArrayOutputStream();
                byte[] buf = new byte[8192];
                int n;
                while ((n = in.read(buf)) != -1) out.write(buf, 0, n);
                return new String(out.toByteArray(), StandardCharsets.UTF_8);
            } catch (Exception e) {
                Log.w(TAG, "readAsset: " + path + " " + e.getMessage());
                return "";
            }
        }

        @JavascriptInterface
        public void fetchAsync(String id, String url, String headersJson, String charset) {
            startFetch(id, url, headersJson, charset);
        }

        @JavascriptInterface
        public void exportBackup(String filename, String content) {
            runOnUiThread(() -> {
                if (exportPending) {
                    callJs("window.__nativeExportResult && window.__nativeExportResult(false,'正在导出中');");
                    return;
                }
                exportPending = true;
                pendingExportName = (filename == null || filename.isEmpty()) ? "QuantPivot-backup.json" : filename;
                pendingExportContent = content == null ? "" : content;
                try {
                    Intent i = new Intent(Intent.ACTION_CREATE_DOCUMENT);
                    i.addCategory(Intent.CATEGORY_OPENABLE);
                    i.setType("application/json");
                    i.putExtra(Intent.EXTRA_TITLE, pendingExportName);
                    startActivityForResult(i, REQ_EXPORT);
                } catch (Exception e) {
                    exportPending = false;
                    pendingExportContent = "";
                    callJs("window.__nativeExportResult && window.__nativeExportResult(false," + jsQuote("无法打开系统保存界面") + ");");
                }
            });
        }

        @JavascriptInterface
        public void importBackup() {
            runOnUiThread(() -> {
                try {
                    Intent i = new Intent(Intent.ACTION_OPEN_DOCUMENT);
                    i.addCategory(Intent.CATEGORY_OPENABLE);
                    i.setType("*/*");
                    i.putExtra(Intent.EXTRA_MIME_TYPES, new String[]{
                            "application/json", "text/plain", "application/octet-stream"});
                    startActivityForResult(i, REQ_IMPORT);
                } catch (Exception e) {
                    callJs("window.__nativeImportResult && window.__nativeImportResult(false," + jsQuote("无法打开系统文件界面") + ");");
                }
            });
        }

        @JavascriptInterface
        public void copyText(String text) {
            runOnUiThread(() -> {
                try {
                    ClipboardManager cm = (ClipboardManager) getSystemService(Context.CLIPBOARD_SERVICE);
                    cm.setPrimaryClip(ClipData.newPlainText("QuantPivot", text == null ? "" : text));
                    Toast.makeText(MainActivity.this, "已复制到剪贴板", Toast.LENGTH_SHORT).show();
                    callJs("window.__nativeCopyResult && window.__nativeCopyResult(true);");
                } catch (Exception e) {
                    callJs("window.__nativeCopyResult && window.__nativeCopyResult(false);");
                }
            });
        }

        @JavascriptInterface
        public void setThemeChrome(boolean dark) {
            runOnUiThread(() -> applyChrome(dark));
        }

        @JavascriptInterface
        public String getDeviceInfo() {
            JSONObject o = new JSONObject();
            try {
                PackageInfo pi = getPackageManager().getPackageInfo(getPackageName(), 0);
                o.put("versionName", pi.versionName);
                o.put("versionCode", Build.VERSION.SDK_INT >= Build.VERSION_CODES.P
                        ? pi.getLongVersionCode() : pi.versionCode);
                o.put("model", Build.MODEL);
                o.put("manufacturer", Build.MANUFACTURER);
                o.put("android", Build.VERSION.RELEASE);
                o.put("sdkInt", Build.VERSION.SDK_INT);
            } catch (Exception e) {
                try { o.put("versionName", "0.1.0"); } catch (Exception ignored) { }
            }
            return o.toString();
        }

        @JavascriptInterface
        public String getSecretStatus() {
            return secretStatusJson();
        }

        @JavascriptInterface
        public boolean saveSecret(String name, String value) {
            return saveSecretValue(name, value);
        }

        @JavascriptInterface
        public String getSecret(String name) {
            // 仅用于 P1 接入取数；当前页面只展示是否已配置，不显示明文。
            if (!"ths".equals(name) && !"tushare".equals(name)) return "";
            return readSecretValue(name);
        }

        @JavascriptInterface
        public synchronized String syncStart(String payloadJson) {
            try {
                stopSyncServerInternal("restart");
                syncServer = LanSyncServer.start(payloadJson, appVersionName(), Build.MODEL, syncListener);
                setKeepScreenOn(true);
                return syncServer.infoJson();
            } catch (Exception e) {
                Log.w(TAG, "syncStart: " + e.getMessage());
                JSONObject o = new JSONObject();
                try { o.put("ok", false); o.put("error", e.getMessage() == null ? "开启失败" : e.getMessage()); } catch (Exception ignored) { }
                return o.toString();
            }
        }

        @JavascriptInterface
        public synchronized boolean syncStop() {
            try { stopSyncServerInternal("manual"); return true; } catch (Exception e) { return false; }
        }

        @JavascriptInterface
        public synchronized String syncStatus() {
            if (syncServer != null && syncServer.isRunning()) {
                try { return syncServer.infoJson(); } catch (Exception ignored) { }
            }
            return "{\"ok\":false}";
        }
    }

    @Override
    protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode == REQ_EXPORT) {
            String content = pendingExportContent;
            pendingExportContent = "";
            exportPending = false;
            if (resultCode != RESULT_OK || data == null || data.getData() == null) {
                callJs("window.__nativeExportResult && window.__nativeExportResult(false,'已取消导出');");
                return;
            }
            Uri uri = data.getData();
            try (OutputStream out = getContentResolver().openOutputStream(uri, "w")) {
                if (out == null) throw new IOException("无法写入");
                out.write(content.getBytes(StandardCharsets.UTF_8));
                out.flush();
                callJs("window.__nativeExportResult && window.__nativeExportResult(true,'已导出备份');");
            } catch (Exception e) {
                Log.w(TAG, "export failed: " + e.getMessage());
                callJs("window.__nativeExportResult && window.__nativeExportResult(false," + jsQuote("导出失败：" + e.getMessage()) + ");");
            }
        } else if (requestCode == REQ_IMPORT) {
            if (resultCode != RESULT_OK || data == null || data.getData() == null) {
                callJs("window.__nativeImportResult && window.__nativeImportResult(false,'已取消导入');");
                return;
            }
            Uri uri = data.getData();
            try (InputStream in = getContentResolver().openInputStream(uri)) {
                if (in == null) throw new IOException("无法读取文件");
                String text = readAll(in, 1024 * 1024);
                callJs("window.__nativeImportResult && window.__nativeImportResult(true," + jsQuote(text) + ");");
            } catch (Exception e) {
                Log.w(TAG, "import failed: " + e.getMessage());
                callJs("window.__nativeImportResult && window.__nativeImportResult(false," + jsQuote("导入失败：" + e.getMessage()) + ");");
            }
        }
    }

    @Override
    protected void onResume() {
        super.onResume();
        if (pageReady) callJs("window.__onAppResume && window.__onAppResume();");
    }

    @Override
    protected void onPause() {
        if (pageReady) callJs("window.__onAppPause && window.__onAppPause();");
        super.onPause();
    }

    @Override
    public void onBackPressed() {
        if (webView == null) {
            super.onBackPressed();
            return;
        }
        webView.evaluateJavascript("(window.__handleBack ? window.__handleBack() : false)", value -> {
            if (value != null && value.contains("true")) return;
            MainActivity.super.onBackPressed();
        });
    }

    @Override
    protected void onDestroy() {
        stopSyncServerInternal("destroy");
        if (webView != null) {
            try {
                webView.removeJavascriptInterface("QpNative");
                webView.stopLoading();
                webView.loadUrl("about:blank");
                webView.destroy();
            } catch (Exception ignored) { }
            webView = null;
        }
        super.onDestroy();
    }
}
