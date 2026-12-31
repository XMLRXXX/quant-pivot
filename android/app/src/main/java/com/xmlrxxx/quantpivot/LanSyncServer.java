package com.xmlrxxx.quantpivot;

import android.os.Handler;
import android.os.Looper;
import android.util.Log;

import org.json.JSONObject;

import java.io.BufferedInputStream;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.DatagramPacket;
import java.net.DatagramSocket;
import java.net.Inet4Address;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.NetworkInterface;
import java.net.ServerSocket;
import java.net.Socket;
import java.net.SocketTimeoutException;
import java.nio.charset.StandardCharsets;
import java.security.SecureRandom;
import java.util.ArrayList;
import java.util.Enumeration;
import java.util.List;
import java.util.Locale;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.atomic.AtomicBoolean;

/**
 * 临时局域网同步服务（只监听本机 Wi-Fi/局域网，2 分钟自动关闭，仅内存中保存本次同步数据，不落盘）。
 * 端点（均需 6 位配对码 code）：
 *   GET  /qp/ping?code=   → 存活与版本
 *   GET  /qp/data?code=   → {ok,data,base}
 *   POST /qp/apply?code=  → 桌面提交合并后的 {data,base}，写入内存并回调 H5 应用
 * UDP 39527 应答 QPSYNC_DISCOVER_V1 广播，方便桌面端自动发现。
 */
class LanSyncServer {
    interface Listener {
        void onApplied(String dataJson, String baseJson);
        void onStopped(String reason);
    }

    static final int UDP_PORT = 39527;
    static final String DISCOVER_MAGIC = "QPSYNC_DISCOVER_V1";
    static final long TTL_MS = 120000L;
    static final int MAX_BODY = 8 * 1024 * 1024;

    private final Listener listener;
    private final String version;
    private final String deviceName;
    private final String hostIp;
    private final int port;
    private final String code;
    private final long expiresAt;
    private final ServerSocket serverSocket;
    private final DatagramSocket udpSocket;
    private final ExecutorService pool = Executors.newCachedThreadPool();
    private final AtomicBoolean running = new AtomicBoolean(true);
    private final Handler mainHandler = new Handler(Looper.getMainLooper());
    private volatile JSONObject data;
    private volatile JSONObject base;
    private volatile String lastAppliedSummary = "";
    private int syncAppliedCount = 0;

    private LanSyncServer(String payloadJson, String version, String deviceName, Listener listener) throws Exception {
        this.listener = listener;
        this.version = version == null ? "" : version;
        this.deviceName = deviceName == null ? "Android" : deviceName;
        JSONObject root = new JSONObject(payloadJson == null ? "{}" : payloadJson);
        JSONObject d = root.optJSONObject("data");
        if (d == null) throw new IllegalArgumentException("同步负载缺少 data");
        this.data = d;
        this.base = root.optJSONObject("base");
        this.hostIp = findLanIp();
        if (hostIp == null || hostIp.isEmpty()) throw new IllegalStateException("未找到局域网地址，请先连接 Wi-Fi");
        ServerSocket ss = new ServerSocket(0);
        ss.setReuseAddress(true);
        this.serverSocket = ss;
        this.port = ss.getLocalPort();
        SecureRandom rnd = new SecureRandom();
        this.code = String.format(Locale.US, "%06d", rnd.nextInt(1000000));
        this.expiresAt = System.currentTimeMillis() + TTL_MS;
        DatagramSocket udp = null;
        try {
            udp = new DatagramSocket(null);
            udp.setReuseAddress(true);
            udp.bind(new InetSocketAddress(UDP_PORT));
            udp.setBroadcast(true);
        } catch (Exception e) {
            Log.w("QuantPivotSync", "udp bind failed: " + e.getMessage());
            if (udp != null) { try { udp.close(); } catch (Exception ignored) { } }
            udp = null;
        }
        this.udpSocket = udp;
    }

    static LanSyncServer start(String payloadJson, String version, String deviceName, Listener listener) throws Exception {
        LanSyncServer s = new LanSyncServer(payloadJson, version, deviceName, listener);
        s.startThreads();
        return s;
    }

    private void startThreads() {
        Thread httpThread = new Thread(new Runnable() {
            @Override public void run() { acceptLoop(); }
        }, "qp-sync-http");
        httpThread.setDaemon(true);
        httpThread.start();
        if (udpSocket != null) {
            Thread udpThread = new Thread(new Runnable() {
                @Override public void run() { udpLoop(); }
            }, "qp-sync-udp");
            udpThread.setDaemon(true);
            udpThread.start();
        }
        mainHandler.postDelayed(new Runnable() {
            @Override public void run() { stop("expired"); }
        }, TTL_MS + 50);
    }

    String infoJson() {
        JSONObject o = new JSONObject();
        try {
            o.put("ok", true);
            o.put("host", hostIp);
            o.put("port", port);
            o.put("url", "http://" + hostIp + ":" + port);
            o.put("code", code);
            o.put("ttl", TTL_MS / 1000);
            o.put("expiresAt", expiresAt);
            o.put("udp", udpSocket != null);
            o.put("udpPort", UDP_PORT);
            o.put("version", version);
            o.put("applied", syncAppliedCount);
            o.put("lastSummary", lastAppliedSummary);
        } catch (Exception e) {
            try { o.put("ok", false); o.put("error", e.getMessage()); } catch (Exception ignored) { }
        }
        return o.toString();
    }

    boolean isRunning() { return running.get(); }

    void stop(String reason) {
        if (!running.compareAndSet(true, false)) return;
        mainHandler.removeCallbacksAndMessages(null);
        try { serverSocket.close(); } catch (Exception ignored) { }
        if (udpSocket != null) { try { udpSocket.close(); } catch (Exception ignored) { } }
        pool.shutdownNow();
        if (listener != null) listener.onStopped(reason == null ? "stopped" : reason);
    }

    private void acceptLoop() {
        while (running.get()) {
            try {
                final Socket sock = serverSocket.accept();
                pool.execute(new Runnable() {
                    @Override public void run() { handleSocket(sock); }
                });
            } catch (Exception e) {
                if (running.get()) Log.w("QuantPivotSync", "accept: " + e.getMessage());
                if (!running.get() || serverSocket.isClosed()) break;
            }
        }
    }

    private void udpLoop() {
        byte[] buf = new byte[512];
        while (running.get()) {
            try {
                DatagramPacket p = new DatagramPacket(buf, buf.length);
                udpSocket.receive(p);
                String msg = new String(p.getData(), p.getOffset(), p.getLength(), StandardCharsets.UTF_8).trim();
                if (!DISCOVER_MAGIC.equals(msg)) continue;
                JSONObject o = new JSONObject();
                o.put("ok", true);
                o.put("app", "QuantPivot Android");
                o.put("name", deviceName);
                o.put("host", hostIp);
                o.put("port", port);
                o.put("version", version);
                byte[] out = o.toString().getBytes(StandardCharsets.UTF_8);
                DatagramPacket r = new DatagramPacket(out, out.length, p.getAddress(), p.getPort());
                udpSocket.send(r);
            } catch (Exception e) {
                if (running.get()) Log.w("QuantPivotSync", "udp: " + e.getMessage());
                if (!running.get() || udpSocket.isClosed()) break;
            }
        }
    }

    private void handleSocket(Socket sock) {
        try {
            sock.setSoTimeout(10000);
            InputStream in = new BufferedInputStream(sock.getInputStream());
            String head = readHeader(in);
            if (head == null) { sendJson(sock, 400, "Bad Request", "{\"ok\":false,\"error\":\"bad request\"}"); return; }
            String[] lines = head.split("\r\n");
            if (lines.length == 0) { sendJson(sock, 400, "Bad Request", "{\"ok\":false,\"error\":\"bad request\"}"); return; }
            String[] p1 = lines[0].split(" ");
            if (p1.length < 2) { sendJson(sock, 400, "Bad Request", "{\"ok\":false,\"error\":\"bad request\"}"); return; }
            String method = p1[0].toUpperCase(Locale.US);
            String target = p1[1];
            int q = target.indexOf('?');
            String path = q >= 0 ? target.substring(0, q) : target;
            String query = q >= 0 ? target.substring(q + 1) : "";
            int contentLen = 0;
            for (int i = 1; i < lines.length; i++) {
                int c = lines[i].indexOf(':');
                if (c > 0 && lines[i].substring(0, c).trim().equalsIgnoreCase("Content-Length")) {
                    try { contentLen = Integer.parseInt(lines[i].substring(c + 1).trim()); } catch (Exception ignored) { }
                }
            }
            if (contentLen < 0 || contentLen > MAX_BODY) { sendJson(sock, 413, "Payload Too Large", "{\"ok\":false,\"error\":\"body too large\"}"); return; }
            String reqCode = queryParam(query, "code");
            if (!code.equals(reqCode)) {
                sendJson(sock, 403, "Forbidden", "{\"ok\":false,\"error\":\"配对码不正确\"}");
                return;
            }
            if ("GET".equals(method) && "/qp/ping".equals(path)) {
                JSONObject o = new JSONObject();
                o.put("ok", true); o.put("app", "QuantPivot Android"); o.put("version", version);
                o.put("name", deviceName); o.put("ttlMs", Math.max(0, expiresAt - System.currentTimeMillis()));
                sendJson(sock, 200, "OK", o.toString());
                return;
            }
            if ("GET".equals(method) && "/qp/data".equals(path)) {
                JSONObject resp = new JSONObject();
                resp.put("ok", true);
                JSONObject d = data;
                JSONObject b = base;
                if (d != null) resp.put("data", d);
                if (b != null) resp.put("base", b);
                resp.put("sentAt", System.currentTimeMillis());
                sendJson(sock, 200, "OK", resp.toString());
                return;
            }
            if ("POST".equals(method) && "/qp/apply".equals(path)) {
                byte[] body = readBody(in, contentLen);
                if (body == null) { sendJson(sock, 400, "Bad Request", "{\"ok\":false,\"error\":\"读取请求失败\"}"); return; }
                JSONObject root;
                try { root = new JSONObject(new String(body, StandardCharsets.UTF_8)); }
                catch (Exception e) { sendJson(sock, 400, "Bad Request", "{\"ok\":false,\"error\":\"不是有效 JSON\"}"); return; }
                JSONObject newData = root.optJSONObject("data");
                if (newData == null || newData.optJSONObject("portfolio") == null || newData.optJSONObject("plan") == null) {
                    sendJson(sock, 400, "Bad Request", "{\"ok\":false,\"error\":\"缺少 portfolio / plan\"}");
                    return;
                }
                JSONObject newBase = root.optJSONObject("base");
                if (newBase == null) newBase = newData;
                String summary = root.optString("summary", "");
                synchronized (this) {
                    data = newData;
                    base = newBase;
                    lastAppliedSummary = summary;
                    syncAppliedCount++;
                }
                final String dataJson = newData.toString();
                final String baseJson = newBase.toString();
                sendJson(sock, 200, "OK", "{\"ok\":true}");
                mainHandler.post(new Runnable() {
                    @Override public void run() {
                        if (listener != null) listener.onApplied(dataJson, baseJson);
                    }
                });
                mainHandler.postDelayed(new Runnable() {
                    @Override public void run() { stop("applied"); }
                }, 900);
                return;
            }
            sendJson(sock, 404, "Not Found", "{\"ok\":false,\"error\":\"not found\"}");
        } catch (SocketTimeoutException e) {
            try { sendJson(sock, 408, "Request Timeout", "{\"ok\":false,\"error\":\"timeout\"}"); } catch (Exception ignored) { }
        } catch (Exception e) {
            Log.w("QuantPivotSync", "handle: " + e.getMessage());
        } finally {
            try { sock.close(); } catch (Exception ignored) { }
        }
    }

    private static String readHeader(InputStream in) throws IOException {
        ByteArrayOutputStream bos = new ByteArrayOutputStream();
        int state = 0;
        int b;
        while ((b = in.read()) != -1) {
            bos.write(b);
            if (bos.size() > 32768) throw new IOException("header too large");
            if (b == '\r') state = 1;
            else if (b == '\n' && state == 1) { state = 2; if (bos.toString("UTF-8").endsWith("\r\n\r\n")) break; }
            else state = 0;
        }
        if (bos.size() == 0) return null;
        return bos.toString("UTF-8");
    }

    private static byte[] readBody(InputStream in, int len) throws IOException {
        if (len <= 0) return new byte[0];
        byte[] out = new byte[len];
        int off = 0;
        while (off < len) {
            int n = in.read(out, off, len - off);
            if (n < 0) return null;
            off += n;
        }
        return out;
    }

    private static String queryParam(String query, String name) {
        if (query == null || query.isEmpty()) return "";
        String[] parts = query.split("&");
        for (String p : parts) {
            int eq = p.indexOf('=');
            String k = eq >= 0 ? p.substring(0, eq) : p;
            if (!name.equals(k)) continue;
            String v = eq >= 0 ? p.substring(eq + 1) : "";
            try { return java.net.URLDecoder.decode(v, "UTF-8"); } catch (Exception e) { return v; }
        }
        return "";
    }

    private static void sendJson(Socket sock, int status, String reason, String body) throws IOException {
        byte[] bytes = (body == null ? "" : body).getBytes(StandardCharsets.UTF_8);
        OutputStream out = sock.getOutputStream();
        String head = "HTTP/1.1 " + status + " " + reason + "\r\n"
                + "Content-Type: application/json; charset=utf-8\r\n"
                + "Content-Length: " + bytes.length + "\r\n"
                + "Cache-Control: no-store\r\n"
                + "Access-Control-Allow-Origin: *\r\n"
                + "Connection: close\r\n\r\n";
        out.write(head.getBytes(StandardCharsets.UTF_8));
        out.write(bytes);
        out.flush();
    }

    static String findLanIp() {
        List<String> preferred = new ArrayList<String>();
        List<String> others = new ArrayList<String>();
        try {
            Enumeration<NetworkInterface> ifs = NetworkInterface.getNetworkInterfaces();
            while (ifs != null && ifs.hasMoreElements()) {
                NetworkInterface nif = ifs.nextElement();
                if (nif == null || !nif.isUp() || nif.isLoopback()) continue;
                String name = nif.getName() == null ? "" : nif.getName().toLowerCase(Locale.US);
                boolean pref = name.startsWith("wlan") || name.contains("wifi") || name.contains("wi-fi") || name.startsWith("ap") || name.contains("softap");
                Enumeration<InetAddress> addrs = nif.getInetAddresses();
                while (addrs != null && addrs.hasMoreElements()) {
                    InetAddress a = addrs.nextElement();
                    if (!(a instanceof Inet4Address)) continue;
                    if (a.isLoopbackAddress() || a.isLinkLocalAddress()) continue;
                    if (!a.isSiteLocalAddress()) continue;
                    String ip = a.getHostAddress();
                    if (ip == null || ip.isEmpty()) continue;
                    if (pref) preferred.add(ip); else others.add(ip);
                }
            }
        } catch (Exception ignored) { }
        if (!preferred.isEmpty()) return preferred.get(0);
        if (!others.isEmpty()) return others.get(0);
        return null;
    }
}
