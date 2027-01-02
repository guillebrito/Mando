package com.guillebrito.mando.hub;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.content.pm.ServiceInfo;
import android.net.ConnectivityManager;
import android.net.LinkProperties;
import android.net.Network;
import android.net.NetworkCapabilities;
import android.net.NetworkRequest;
import android.net.nsd.NsdManager;
import android.net.nsd.NsdServiceInfo;
import android.os.Build;
import android.os.IBinder;
import android.os.SystemClock;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.BufferedInputStream;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.Inet4Address;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.NetworkInterface;
import java.net.ServerSocket;
import java.net.Socket;
import java.net.URL;
import java.net.URLDecoder;
import java.net.URLEncoder;
import java.nio.charset.StandardCharsets;
import java.util.Collections;
import java.util.Enumeration;
import java.util.HashMap;
import java.util.Locale;
import java.util.Map;
import java.util.concurrent.LinkedBlockingQueue;
import java.util.concurrent.RejectedExecutionException;
import java.util.concurrent.ThreadFactory;
import java.util.concurrent.ThreadPoolExecutor;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicInteger;
import java.util.zip.GZIPInputStream;

/**
 * Lightweight embedded Wi-Fi HTTP Hub running on the Mi A1 (:8765) with mDNS (_mando-hub._tcp.).
 * Handles IR (TV Philips + AC + timers) and Mi A1 battery locally (even when PC is off),
 * and proxies PC media/audio/status/power requests over the USB ADB loopback tunnel (127.0.0.1:8080).
 */
public class HubServerService extends Service {

    public static final int HUB_PORT = 8765;
    public static final String MDNS_SERVICE_TYPE = "_mando-hub._tcp.";
    public static final String MDNS_SERVICE_NAME = "Mando-Hub";
    public static final long REMOTE_ACTIVE_TTL_MS = 12000L;

    private static volatile long lastRemoteSeenMs = 0L;

    private static final String CHANNEL_ID = "mando_hub";
    private static final String CHANNEL_NAME = "Mando Hub Wi-Fi";
    private static final int NOTIF_ID = 4103;
    private static final String ACTION_START = "com.guillebrito.mando.hub.HUB_START";
    private static final String ACTION_STOP = "com.guillebrito.mando.hub.HUB_STOP";

    private static final String PC_BASE_URL = "http://127.0.0.1:8080";
    private static final String HUB_USER_AGENT = "Mando-Hub/1.0";

    private static final int WORKER_THREADS = 6;
    private static final int WORKER_QUEUE_CAPACITY = 32;
    private static final int SOCKET_READ_TIMEOUT_MS = 4000;
    private static final int PROXY_CONNECT_TIMEOUT_MS = 1500;
    private static final int PROXY_READ_TIMEOUT_MS = 2500;
    private static final int PING_CONNECT_TIMEOUT_MS = 800;
    private static final int PING_READ_TIMEOUT_MS = 1200;

    private static final int MAX_HEADER_BYTES = 16 * 1024;
    private static final int MAX_BODY_BYTES = 64 * 1024;
    private static final int MAX_PROXY_BYTES = 4 * 1024 * 1024;

    private final Object serverLifecycleLock = new Object();
    private volatile boolean running = false;
    private ServerSocket serverSocket = null;
    private Thread acceptThread = null;
    private ThreadPoolExecutor workerPool = null;

    private final Object mdnsLock = new Object();
    private NsdManager nsdManager = null;
    private NsdManager.RegistrationListener nsdRegistrationListener = null;
    private volatile boolean mdnsRegistered = false;
    private final Object wifiCallbackLock = new Object();
    private ConnectivityManager.NetworkCallback wifiNetworkCallback = null;
    private volatile String lastNotifiedIp = "";

    public static boolean isRemoteClientActive() {
        long last = lastRemoteSeenMs;
        return last > 0L && (SystemClock.elapsedRealtime() - last) <= REMOTE_ACTIVE_TTL_MS;
    }

    public static void start(Context ctx) {
        if (ctx == null) return;
        try {
            Intent intent = new Intent(ctx, HubServerService.class);
            intent.setAction(ACTION_START);
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                ctx.startForegroundService(intent);
            } else {
                ctx.startService(intent);
            }
        } catch (Throwable ignored) {
        }
    }

    public static void stop(Context ctx) {
        if (ctx == null) return;
        try {
            Intent intent = new Intent(ctx, HubServerService.class);
            intent.setAction(ACTION_STOP);
            ctx.startService(intent);
        } catch (Throwable ignored) {
            try {
                ctx.stopService(new Intent(ctx, HubServerService.class));
            } catch (Throwable ignored2) {
            }
        }
    }

    @Override
    public IBinder onBind(Intent intent) {
        return null;
    }

    @Override
    public int onStartCommand(Intent intent, int flags, int startId) {
        String action = (intent != null && intent.getAction() != null) ? intent.getAction() : ACTION_START;
        if (ACTION_STOP.equals(action)) {
            unregisterWifiNetworkCallback();
            stopHubServer();
            unregisterMdns();
            stopForegroundCompat();
            stopSelf();
            return START_NOT_STICKY;
        }

        ensureNotificationChannel();
        startForegroundCompat(buildNotification());
        startHubServerIfNeeded();
        registerWifiNetworkCallback();
        if (!mdnsRegistered) {
            registerMdnsAsync();
        }
        return START_STICKY;
    }

    @Override
    public void onDestroy() {
        unregisterWifiNetworkCallback();
        stopHubServer();
        unregisterMdns();
        super.onDestroy();
    }

    private void registerWifiNetworkCallback() {
        synchronized (wifiCallbackLock) {
            if (wifiNetworkCallback != null) return;
            try {
                ConnectivityManager cm = (ConnectivityManager) getApplicationContext()
                        .getSystemService(Context.CONNECTIVITY_SERVICE);
                if (cm == null) return;
                NetworkRequest req = new NetworkRequest.Builder()
                        .addTransportType(NetworkCapabilities.TRANSPORT_WIFI)
                        .build();
                ConnectivityManager.NetworkCallback cb = new ConnectivityManager.NetworkCallback() {
                    @Override
                    public void onAvailable(Network network) {
                        onWifiStateChanged(true);
                    }

                    @Override
                    public void onLinkPropertiesChanged(Network network, LinkProperties linkProperties) {
                        onWifiStateChanged(true);
                    }

                    @Override
                    public void onLost(Network network) {
                        onWifiStateChanged(false);
                    }
                };
                cm.registerNetworkCallback(req, cb);
                wifiNetworkCallback = cb;
            } catch (Throwable ignored) {
                wifiNetworkCallback = null;
            }
        }
    }

    private void unregisterWifiNetworkCallback() {
        synchronized (wifiCallbackLock) {
            ConnectivityManager.NetworkCallback cb = wifiNetworkCallback;
            wifiNetworkCallback = null;
            if (cb != null) {
                try {
                    ConnectivityManager cm = (ConnectivityManager) getApplicationContext()
                            .getSystemService(Context.CONNECTIVITY_SERVICE);
                    if (cm != null) {
                        cm.unregisterNetworkCallback(cb);
                    }
                } catch (Throwable ignored) {
                }
            }
        }
    }

    private void onWifiStateChanged(boolean wifiAvailable) {
        if (!running) return;
        if (wifiAvailable) {
            String ip = getLocalWifiIp();
            boolean ipChanged = !ip.equals(lastNotifiedIp);
            if (ipChanged) {
                updateForegroundNotification();
            }
            if (!mdnsRegistered || (ipChanged && !ip.isEmpty())) {
                unregisterMdns();
                registerMdnsAsync();
            }
        } else {
            unregisterMdns();
            if (!lastNotifiedIp.isEmpty()) {
                updateForegroundNotification();
            }
        }
    }

    private void updateForegroundNotification() {
        try {
            NotificationManager nm = (NotificationManager) getSystemService(Context.NOTIFICATION_SERVICE);
            if (nm != null) {
                nm.notify(NOTIF_ID, buildNotification());
            }
        } catch (Throwable ignored) {
        }
    }

    private void startForegroundCompat(Notification notif) {
        try {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                startForeground(NOTIF_ID, notif, ServiceInfo.FOREGROUND_SERVICE_TYPE_DATA_SYNC);
            } else {
                startForeground(NOTIF_ID, notif);
            }
        } catch (Throwable ignored) {
            try {
                startForeground(NOTIF_ID, notif);
            } catch (Throwable ignored2) {
            }
        }
    }

    private void stopForegroundCompat() {
        try {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.N) {
                stopForeground(STOP_FOREGROUND_REMOVE);
            } else {
                stopForeground(true);
            }
        } catch (Throwable ignored) {
        }
    }

    private void ensureNotificationChannel() {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.O) return;
        try {
            NotificationManager nm = (NotificationManager) getSystemService(Context.NOTIFICATION_SERVICE);
            if (nm == null) return;
            NotificationChannel existing = nm.getNotificationChannel(CHANNEL_ID);
            if (existing != null) return;
            NotificationChannel ch = new NotificationChannel(CHANNEL_ID, CHANNEL_NAME, NotificationManager.IMPORTANCE_LOW);
            ch.setDescription("Servidor local Wi-Fi del Mi A1 para Mando Remote (IR y proxy PC).");
            ch.setSound(null, null);
            ch.enableVibration(false);
            ch.setShowBadge(false);
            nm.createNotificationChannel(ch);
        } catch (Throwable ignored) {
        }
    }

    private Notification buildNotification() {
        int piFlags = PendingIntent.FLAG_UPDATE_CURRENT;
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.M) {
            piFlags |= PendingIntent.FLAG_IMMUTABLE;
        }
        Intent openIntent = new Intent(this, MainActivity.class);
        openIntent.addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP | Intent.FLAG_ACTIVITY_CLEAR_TOP);
        PendingIntent contentPi = PendingIntent.getActivity(this, 10, openIntent, piFlags);

        Notification.Builder builder;
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            builder = new Notification.Builder(this, CHANNEL_ID);
        } else {
            builder = new Notification.Builder(this);
            builder.setPriority(Notification.PRIORITY_LOW);
        }

        String ip = getLocalWifiIp();
        lastNotifiedIp = ip;
        String subText = !ip.isEmpty()
                ? ("Escuchando en " + ip + ":" + HUB_PORT)
                : "Esperando red Wi-Fi";

        builder.setSmallIcon(R.drawable.ic_notif_hub)
                .setContentTitle("Mando Hub activo (Wi-Fi :" + HUB_PORT + ")")
                .setContentText(subText)
                .setOngoing(true)
                .setOnlyAlertOnce(true)
                .setContentIntent(contentPi);

        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
            builder.setForegroundServiceBehavior(Notification.FOREGROUND_SERVICE_IMMEDIATE);
        }
        return builder.build();
    }

    private void startHubServerIfNeeded() {
        synchronized (serverLifecycleLock) {
            if (running && ((serverSocket != null && !serverSocket.isClosed())
                    || (acceptThread != null && acceptThread.isAlive()))) {
                return;
            }
            running = true;
            if (workerPool == null || workerPool.isShutdown()) {
                final AtomicInteger workerSeq = new AtomicInteger(1);
                workerPool = new ThreadPoolExecutor(
                        WORKER_THREADS,
                        WORKER_THREADS,
                        30L,
                        TimeUnit.SECONDS,
                        new LinkedBlockingQueue<Runnable>(WORKER_QUEUE_CAPACITY),
                        new ThreadFactory() {
                            @Override
                            public Thread newThread(Runnable r) {
                                Thread t = new Thread(r, "HubWorker-" + workerSeq.getAndIncrement());
                                t.setDaemon(true);
                                return t;
                            }
                        });
                workerPool.allowCoreThreadTimeOut(true);
            }
            acceptThread = new Thread(new Runnable() {
                @Override
                public void run() {
                    runAcceptLoop();
                }
            }, "HubServerAccept");
            acceptThread.setDaemon(true);
            acceptThread.start();
        }
    }

    private void stopHubServer() {
        lastRemoteSeenMs = 0L;
        MandoBridge.onRemoteClientHeartbeatStatic(0L);
        synchronized (serverLifecycleLock) {
            running = false;
            ServerSocket ss = serverSocket;
            serverSocket = null;
            if (ss != null) {
                try {
                    ss.close();
                } catch (IOException ignored) {
                }
            }
            Thread at = acceptThread;
            acceptThread = null;
            if (at != null) {
                at.interrupt();
            }
            ThreadPoolExecutor pool = workerPool;
            workerPool = null;
            if (pool != null) {
                try {
                    pool.shutdownNow();
                } catch (Throwable ignored) {
                }
            }
        }
    }

    private void runAcceptLoop() {
        ServerSocket ss = null;
        for (int attempt = 0; attempt < 3 && running; attempt++) {
            try {
                ServerSocket candidate = new ServerSocket();
                candidate.setReuseAddress(true);
                candidate.bind(new InetSocketAddress("0.0.0.0", HUB_PORT), 32);
                ss = candidate;
                break;
            } catch (IOException e) {
                try {
                    Thread.sleep(300L);
                } catch (InterruptedException ie) {
                    return;
                }
            }
        }
        if (ss == null) {
            synchronized (serverLifecycleLock) {
                running = false;
            }
            return;
        }
        synchronized (serverLifecycleLock) {
            if (!running) {
                try { ss.close(); } catch (IOException ignored) {}
                return;
            }
            serverSocket = ss;
        }

        while (running && !ss.isClosed()) {
            try {
                final Socket client = ss.accept();
                ThreadPoolExecutor pool = workerPool;
                if (!running || pool == null || pool.isShutdown()) {
                    closeQuietly(client);
                    break;
                }
                try {
                    pool.execute(new Runnable() {
                        @Override
                        public void run() {
                            handleClientSocket(client);
                        }
                    });
                } catch (RejectedExecutionException rex) {
                    try {
                        writeJsonResponse(client.getOutputStream(), 503, "Service Unavailable",
                                "{\"ok\":false,\"error\":\"hub_busy\"}");
                    } catch (Throwable ignored) {
                    }
                    closeQuietly(client);
                }
            } catch (IOException e) {
                if (!running || ss.isClosed()) {
                    break;
                }
            }
        }
    }

    private void registerMdnsAsync() {
        Thread t = new Thread(new Runnable() {
            @Override
            public void run() {
                registerMdnsInternal();
            }
        }, "HubMdnsRegister");
        t.setDaemon(true);
        t.start();
    }

    private void registerMdnsInternal() {
        synchronized (mdnsLock) {
            if (mdnsRegistered || !running) return;
            try {
                NsdManager mgr = (NsdManager) getApplicationContext().getSystemService(Context.NSD_SERVICE);
                if (mgr == null) return;
                nsdManager = mgr;

                NsdServiceInfo info = new NsdServiceInfo();
                info.setServiceName(MDNS_SERVICE_NAME);
                info.setServiceType(MDNS_SERVICE_TYPE);
                info.setPort(HUB_PORT);

                NsdManager.RegistrationListener listener = new NsdManager.RegistrationListener() {
                    @Override
                    public void onServiceRegistered(NsdServiceInfo serviceInfo) {
                        synchronized (mdnsLock) {
                            if (nsdRegistrationListener == this) {
                                mdnsRegistered = true;
                            }
                        }
                    }

                    @Override
                    public void onRegistrationFailed(NsdServiceInfo serviceInfo, int errorCode) {
                        synchronized (mdnsLock) {
                            if (nsdRegistrationListener == this) {
                                nsdRegistrationListener = null;
                                mdnsRegistered = false;
                            }
                        }
                    }

                    @Override
                    public void onServiceUnregistered(NsdServiceInfo serviceInfo) {
                        synchronized (mdnsLock) {
                            if (nsdRegistrationListener == this) {
                                nsdRegistrationListener = null;
                                mdnsRegistered = false;
                            }
                        }
                    }

                    @Override
                    public void onUnregistrationFailed(NsdServiceInfo serviceInfo, int errorCode) {
                        synchronized (mdnsLock) {
                            if (nsdRegistrationListener == this) {
                                nsdRegistrationListener = null;
                                mdnsRegistered = false;
                            }
                        }
                    }
                };
                nsdRegistrationListener = listener;
                mgr.registerService(info, NsdManager.PROTOCOL_DNS_SD, listener);
                mdnsRegistered = true;
            } catch (Throwable ignored) {
                mdnsRegistered = false;
                nsdRegistrationListener = null;
            }
        }
    }

    private void unregisterMdns() {
        synchronized (mdnsLock) {
            NsdManager mgr = nsdManager;
            NsdManager.RegistrationListener listener = nsdRegistrationListener;
            nsdRegistrationListener = null;
            mdnsRegistered = false;
            if (mgr != null && listener != null) {
                try {
                    mgr.unregisterService(listener);
                } catch (Throwable ignored) {
                }
            }
        }
    }

    private static final class HttpRequest {
        final String method;
        final String path;
        final String rawQuery;
        final Map<String, String> queryParams;
        final String body;
        final JSONObject bodyJson;

        HttpRequest(String method, String path, String rawQuery, Map<String, String> queryParams, String body) {
            this.method = method;
            this.path = path;
            this.rawQuery = rawQuery;
            this.queryParams = queryParams;
            this.body = body;
            JSONObject parsed = null;
            if (body != null) {
                String trimmed = body.trim();
                if (trimmed.startsWith("{")) {
                    try {
                        parsed = new JSONObject(trimmed);
                    } catch (Exception ignored) {
                    }
                }
            }
            this.bodyJson = parsed;
        }
    }

    private void handleClientSocket(Socket socket) {
        try {
            socket.setTcpNoDelay(true);
            socket.setSoTimeout(SOCKET_READ_TIMEOUT_MS);
            BufferedInputStream in = new BufferedInputStream(socket.getInputStream(), 4096);
            OutputStream out = socket.getOutputStream();

            HttpRequest req = readHttpRequest(in);
            if (req == null) {
                return;
            }

            if ("OPTIONS".equals(req.method)) {
                writeEmptyResponse(out, 204, "No Content");
                return;
            }

            if (req.path != null && req.path.startsWith("/hub/")) {
                InetAddress remoteAddr = socket.getInetAddress();
                if (remoteAddr != null && !remoteAddr.isLoopbackAddress()) {
                    long nowMs = SystemClock.elapsedRealtime();
                    lastRemoteSeenMs = nowMs;
                    MandoBridge.onRemoteClientHeartbeatStatic(nowMs);
                }
            }

            routeRequest(req, out);
        } catch (Throwable ignored) {
        } finally {
            closeQuietly(socket);
        }
    }

    private HttpRequest readHttpRequest(BufferedInputStream in) throws IOException {
        ByteArrayOutputStream headerBuf = new ByteArrayOutputStream(1024);
        int state = 0;
        boolean headersComplete = false;
        int b;
        while ((b = in.read()) != -1) {
            headerBuf.write(b);
            if (headerBuf.size() > MAX_HEADER_BYTES) {
                return null;
            }
            if (state == 0 && b == '\r') state = 1;
            else if (state == 1 && b == '\n') state = 2;
            else if (state == 2 && b == '\r') state = 3;
            else if (state == 3 && b == '\n') {
                headersComplete = true;
                break;
            } else {
                state = (b == '\r') ? 1 : 0;
            }
        }
        if (!headersComplete || headerBuf.size() == 0) {
            return null;
        }

        String headerStr = new String(headerBuf.toByteArray(), StandardCharsets.ISO_8859_1);
        String[] lines = headerStr.split("\r\n");
        if (lines.length == 0 || lines[0].trim().isEmpty()) {
            return null;
        }
        String[] parts = lines[0].split(" ");
        if (parts.length < 2) {
            return null;
        }
        String method = parts[0].trim().toUpperCase(Locale.US);
        String target = parts[1].trim();
        String path = target;
        String rawQuery = "";
        int qIdx = target.indexOf('?');
        if (qIdx >= 0) {
            path = target.substring(0, qIdx);
            rawQuery = target.substring(qIdx + 1);
        }

        int contentLength = 0;
        for (int i = 1; i < lines.length; i++) {
            String ln = lines[i];
            int colon = ln.indexOf(':');
            if (colon > 0) {
                String k = ln.substring(0, colon).trim().toLowerCase(Locale.US);
                if ("content-length".equals(k)) {
                    try {
                        contentLength = Integer.parseInt(ln.substring(colon + 1).trim());
                    } catch (NumberFormatException ignored) {
                        contentLength = 0;
                    }
                }
            }
        }

        String body = "";
        if (contentLength > 0) {
            if (contentLength > MAX_BODY_BYTES) {
                return null;
            }
            byte[] bodyBytes = new byte[contentLength];
            int readTotal = 0;
            while (readTotal < contentLength) {
                int n = in.read(bodyBytes, readTotal, contentLength - readTotal);
                if (n == -1) break;
                readTotal += n;
            }
            body = new String(bodyBytes, 0, readTotal, StandardCharsets.UTF_8);
        }

        Map<String, String> qMap = parseQuery(rawQuery);
        return new HttpRequest(method, path, rawQuery, qMap, body);
    }

    private void routeRequest(HttpRequest req, OutputStream out) throws IOException {
        String path = req.path;
        String method = req.method;

        if ("/hub/ping".equals(path) && "GET".equals(method)) {
            handlePing(out);
            return;
        }
        if ("/hub/pc/status".equals(path) && "GET".equals(method)) {
            handlePcStatus(out);
            return;
        }
        if ("/hub/pc/media/cover".equals(path) && "GET".equals(method)) {
            handlePcMediaCover(out);
            return;
        }
        if ("/hub/pc/media/playpause".equals(path) && "POST".equals(method)) {
            handleProxySimplePost("/api/media/playpause", out);
            return;
        }
        if ("/hub/pc/media/next".equals(path) && "POST".equals(method)) {
            handleProxySimplePost("/api/media/next", out);
            return;
        }
        if ("/hub/pc/media/prev".equals(path) && "POST".equals(method)) {
            handleProxySimplePost("/api/media/prev", out);
            return;
        }
        if ("/hub/pc/media/seek".equals(path) && "POST".equals(method)) {
            handlePcMediaSeek(req, out);
            return;
        }
        if ("/hub/pc/audio/devices".equals(path) && "GET".equals(method)) {
            handlePcAudioDevices(out);
            return;
        }
        if ("/hub/pc/audio/volume".equals(path) && "POST".equals(method)) {
            handlePcAudioVolume(req, out);
            return;
        }
        if ("/hub/pc/audio/mute".equals(path) && "POST".equals(method)) {
            handleProxySimplePost("/api/volume/mute", out);
            return;
        }
        if ("/hub/pc/audio/output".equals(path) && "POST".equals(method)) {
            handlePcAudioOutput(req, out);
            return;
        }
        if ("/hub/pc/power".equals(path) && "POST".equals(method)) {
            handlePcPower(req, out);
            return;
        }
        if ("/hub/ir/state".equals(path) && "GET".equals(method)) {
            handleIrState(out);
            return;
        }
        if ("/hub/ir/ac".equals(path) && "POST".equals(method)) {
            handleIrAc(req, out);
            return;
        }
        if ("/hub/ir/ac/ping".equals(path) && "POST".equals(method)) {
            handleIrAcPing(req, out);
            return;
        }
        if ("/hub/ir/ac/cancel".equals(path) && "POST".equals(method)) {
            MandoBridge.cancelAcSendStatic();
            writeJsonResponse(out, 200, "OK", "{\"ok\":true}");
            return;
        }
        if ("/hub/ir/ac/timer/add".equals(path) && "POST".equals(method)) {
            handleIrAcTimerAdd(req, out);
            return;
        }
        if ("/hub/ir/ac/timer/cancel".equals(path) && "POST".equals(method)) {
            handleIrAcTimerCancel(req, out);
            return;
        }
        if ("/hub/ir/tv".equals(path) && "POST".equals(method)) {
            handleIrTv(req, out);
            return;
        }

        writeJsonResponse(out, 404, "Not Found", "{\"ok\":false,\"error\":\"not_found\"}");
    }

    private void handlePing(OutputStream out) throws IOException {
        Context appCtx = getApplicationContext();
        boolean pcOnline = probePcOnline();
        boolean hasIr = MandoBridge.hasIrEmitterStatic(appCtx);
        JSONObject bat = MandoBridge.getHubBatteryJsonObject(appCtx);
        JSONObject resp = new JSONObject();
        try {
            resp.put("ok", true);
            resp.put("name", MDNS_SERVICE_NAME);
            resp.put("port", HUB_PORT);
            resp.put("ip", getLocalWifiIp());
            resp.put("pcOnline", pcOnline);
            resp.put("hasIr", hasIr);
            resp.put("hubBattery", bat);
        } catch (Exception ignored) {
        }
        writeJsonResponse(out, 200, "OK", resp.toString());
    }

    private void handlePcStatus(OutputStream out) throws IOException {
        Context appCtx = getApplicationContext();
        boolean hasIr = MandoBridge.hasIrEmitterStatic(appCtx);
        JSONObject bat = MandoBridge.getHubBatteryJsonObject(appCtx);
        ProxyResult pr = proxyToPc("GET", "/api/stats", PROXY_CONNECT_TIMEOUT_MS, PROXY_READ_TIMEOUT_MS);

        boolean pcOnline = false;
        JSONObject pcObj = null;
        if (pr.reachable && pr.code >= 200 && pr.code < 300 && pr.bytes != null && pr.bytes.length > 0) {
            try {
                pcObj = new JSONObject(new String(pr.bytes, StandardCharsets.UTF_8));
                pcOnline = true;
            } catch (Exception ignored) {
            }
        }

        JSONObject resp = new JSONObject();
        try {
            resp.put("ok", true);
            resp.put("pcOnline", pcOnline);
            resp.put("hubBattery", bat);
            resp.put("hasIr", hasIr);
            resp.put("pc", pcObj != null ? pcObj : JSONObject.NULL);
        } catch (Exception ignored) {
        }
        writeJsonResponse(out, 200, "OK", resp.toString());
    }

    private void handlePcMediaCover(OutputStream out) throws IOException {
        ProxyResult pr = proxyToPc("GET", "/api/media/cover", PROXY_CONNECT_TIMEOUT_MS, PROXY_READ_TIMEOUT_MS);
        if (!pr.reachable) {
            writeJsonResponse(out, 503, "Service Unavailable",
                    "{\"ok\":false,\"pcOnline\":false,\"error\":\"pc_offline\"}");
            return;
        }
        if (pr.code == 204 || pr.code == 404 || pr.bytes == null || pr.bytes.length == 0) {
            writeEmptyResponse(out, 204, "No Content");
            return;
        }
        String ctype = (pr.contentType != null && !pr.contentType.trim().isEmpty())
                ? pr.contentType
                : "image/jpeg";
        writeBinaryResponse(out, 200, "OK", ctype, pr.bytes);
    }

    private void handleProxySimplePost(String pcPath, OutputStream out) throws IOException {
        ProxyResult pr = proxyToPc("POST", pcPath, PROXY_CONNECT_TIMEOUT_MS, PROXY_READ_TIMEOUT_MS);
        if (!pr.reachable) {
            writeJsonResponse(out, 503, "Service Unavailable",
                    "{\"ok\":false,\"pcOnline\":false,\"error\":\"pc_offline\",\"message\":\"PC desconectada\"}");
            return;
        }
        String body = (pr.bytes != null && pr.bytes.length > 0)
                ? new String(pr.bytes, StandardCharsets.UTF_8)
                : "{\"ok\":" + (pr.code >= 200 && pr.code < 300) + "}";
        int outCode = (pr.code >= 200 && pr.code < 600) ? pr.code : 200;
        writeJsonResponse(out, outCode, statusReason(outCode), body);
    }

    private void handlePcMediaSeek(HttpRequest req, OutputStream out) throws IOException {
        String delta = getParamString(req, "delta", null);
        String pos = getParamString(req, "pos", null);
        String pcPath;
        if (delta != null && !delta.isEmpty()) {
            pcPath = "/api/media/seek?delta=" + urlEncode(delta);
        } else if (pos != null && !pos.isEmpty()) {
            pcPath = "/api/media/seek?pos=" + urlEncode(pos);
        } else {
            writeJsonResponse(out, 400, "Bad Request",
                    "{\"ok\":false,\"error\":\"missing_seek_param\"}");
            return;
        }
        handleProxySimplePost(pcPath, out);
    }

    private void handlePcAudioDevices(OutputStream out) throws IOException {
        ProxyResult pr = proxyToPc("GET", "/api/audio/devices", PROXY_CONNECT_TIMEOUT_MS, PROXY_READ_TIMEOUT_MS);
        if (!pr.reachable || pr.code < 200 || pr.code >= 300) {
            writeJsonResponse(out, 503, "Service Unavailable",
                    "{\"ok\":false,\"pcOnline\":false,\"devices\":[]}");
            return;
        }
        JSONArray devices = new JSONArray();
        if (pr.bytes != null && pr.bytes.length > 0) {
            try {
                devices = new JSONArray(new String(pr.bytes, StandardCharsets.UTF_8));
            } catch (Exception ignored) {
            }
        }
        JSONObject resp = new JSONObject();
        try {
            resp.put("ok", true);
            resp.put("pcOnline", true);
            resp.put("devices", devices);
        } catch (Exception ignored) {
        }
        writeJsonResponse(out, 200, "OK", resp.toString());
    }

    private void handlePcAudioVolume(HttpRequest req, OutputStream out) throws IOException {
        String deltaStr = getParamString(req, "delta", null);
        String levelStr = getParamString(req, "level", null);

        if (deltaStr != null && !deltaStr.isEmpty()) {
            int delta;
            try {
                delta = (int) Math.round(Double.parseDouble(deltaStr));
            } catch (NumberFormatException e) {
                writeJsonResponse(out, 400, "Bad Request", "{\"ok\":false,\"error\":\"invalid_delta\"}");
                return;
            }
            handleProxySimplePost("/api/volume/step?delta=" + delta, out);
            return;
        }

        if (levelStr != null && !levelStr.isEmpty()) {
            int level;
            try {
                level = (int) Math.round(Double.parseDouble(levelStr));
            } catch (NumberFormatException e) {
                writeJsonResponse(out, 400, "Bad Request", "{\"ok\":false,\"error\":\"invalid_level\"}");
                return;
            }
            level = Math.max(0, Math.min(100, level));
            ProxyResult pr = proxyToPc("POST", "/api/volume?level=" + level, PROXY_CONNECT_TIMEOUT_MS, PROXY_READ_TIMEOUT_MS);
            if (!pr.reachable) {
                writeJsonResponse(out, 503, "Service Unavailable",
                        "{\"ok\":false,\"pcOnline\":false,\"error\":\"pc_offline\",\"message\":\"PC desconectada\"}");
                return;
            }
            boolean ok = pr.code >= 200 && pr.code < 300;
            writeJsonResponse(out, ok ? 200 : pr.code, statusReason(ok ? 200 : pr.code),
                    "{\"ok\":" + ok + ",\"volume\":" + level + "}");
            return;
        }

        writeJsonResponse(out, 400, "Bad Request", "{\"ok\":false,\"error\":\"missing_volume_param\"}");
    }

    private void handlePcAudioOutput(HttpRequest req, OutputStream out) throws IOException {
        String devId = getParamString(req, "id", null);
        if (devId == null || devId.isEmpty()) {
            writeJsonResponse(out, 400, "Bad Request", "{\"ok\":false,\"error\":\"missing_device_id\"}");
            return;
        }
        handleProxySimplePost("/api/audio/select?id=" + urlEncode(devId), out);
    }

    private void handlePcPower(HttpRequest req, OutputStream out) throws IOException {
        String action = getParamString(req, "action", "id");
        if (action == null || action.isEmpty()) {
            writeJsonResponse(out, 400, "Bad Request", "{\"ok\":false,\"error\":\"missing_action\"}");
            return;
        }
        String norm = action.trim().toLowerCase(Locale.US);
        String pcActionId;
        if ("lock".equals(norm)) {
            pcActionId = "lock";
        } else if ("sleep".equals(norm)) {
            pcActionId = "sleep";
        } else if ("shutdown".equals(norm)) {
            pcActionId = "shutdown";
        } else if ("restart".equals(norm)) {
            pcActionId = "restart";
        } else if ("monitor_off".equals(norm) || "monitoroff".equals(norm)) {
            pcActionId = "monitoroff";
        } else if ("cancel_shutdown".equals(norm)) {
            writeJsonResponse(out, 200, "OK",
                    "{\"ok\":false,\"message\":\"Apagado inmediato sin cola cancelable\"}");
            return;
        } else {
            writeJsonResponse(out, 400, "Bad Request", "{\"ok\":false,\"error\":\"invalid_action\"}");
            return;
        }
        handleProxySimplePost("/api/action?id=" + urlEncode(pcActionId), out);
    }

    private void handleIrState(OutputStream out) throws IOException {
        Context appCtx = getApplicationContext();
        boolean hasIr = MandoBridge.hasIrEmitterStatic(appCtx);
        JSONObject ac = MandoBridge.getAcStateStatic(appCtx);
        JSONObject timersObj;
        try {
            timersObj = new JSONObject(MandoBridge.getAcTimerStateStatic(appCtx));
        } catch (Exception e) {
            timersObj = new JSONObject();
            try {
                timersObj.put("active", false);
                timersObj.put("count", 0);
                timersObj.put("timers", new JSONArray());
            } catch (Exception ignored) {
            }
        }
        JSONObject resp = new JSONObject();
        try {
            resp.put("ok", true);
            resp.put("hasIr", hasIr);
            resp.put("ac", ac);
            resp.put("timers", timersObj);
        } catch (Exception ignored) {
        }
        writeJsonResponse(out, 200, "OK", resp.toString());
    }

    private void handleIrAc(HttpRequest req, OutputStream out) throws IOException {
        Context appCtx = getApplicationContext();
        boolean hasIr = MandoBridge.hasIrEmitterStatic(appCtx);
        JSONObject cur = MandoBridge.getAcStateStatic(appCtx);

        boolean power = getParamBoolean(req, "power", "powerOn", cur.optBoolean("power", false));
        int mode = Math.max(0, Math.min(4, getParamInt(req, "mode", null, cur.optInt("mode", 1))));
        int temp = Math.max(16, Math.min(30, getParamInt(req, "temp", "tempC", cur.optInt("temp", 24))));
        int fan = Math.max(0, Math.min(3, getParamInt(req, "fan", null, cur.optInt("fan", 0))));
        boolean swing = getParamBoolean(req, "swing", null, cur.optBoolean("swing", false));
        boolean turbo = getParamBoolean(req, "turbo", null, cur.optBoolean("turbo", false));
        boolean sleep = getParamBoolean(req, "sleep", null, cur.optBoolean("sleep", false));
        boolean light = getParamBoolean(req, "light", null, cur.optBoolean("light", true));
        boolean xfan = getParamBoolean(req, "xfan", null, cur.optBoolean("xfan", false));

        MandoBridge.AcSendResult res = MandoBridge.sendAcGreeWithBeepRetrySync(
                appCtx, power, mode, temp, fan, swing, turbo, sleep, light, xfan,
                4, power ? "Remote: Aire ON" : "Remote: Aire OFF", true);
        JSONObject saved = MandoBridge.getAcStateStatic(appCtx);

        JSONObject resp = new JSONObject();
        try {
            resp.put("ok", res.irSent);
            resp.put("hasIr", hasIr);
            resp.put("confirmed", res.confirmed);
            resp.put("cancelled", res.cancelled);
            resp.put("noMic", res.noMic);
            resp.put("attempts", res.attempts);
            resp.put("ac", saved);
            if (!res.irSent) {
                resp.put("message", hasIr ? "Error al transmitir señal IR" : "Sin emisor IR disponible");
            } else if (res.cancelled) {
                resp.put("message", "Envío cancelado");
            } else if (!res.confirmed && !res.noMic) {
                resp.put("message", "No se escuchó el pitido tras " + res.attempts + " intentos");
            }
        } catch (Exception ignored) {
        }
        writeJsonResponse(out, 200, "OK", resp.toString());
    }

    private void handleIrAcPing(HttpRequest req, OutputStream out) throws IOException {
        Context appCtx = getApplicationContext();
        boolean hasIr = MandoBridge.hasIrEmitterStatic(appCtx);
        JSONObject cur = MandoBridge.getAcStateStatic(appCtx);
        boolean power = getParamBoolean(req, "power", "powerOn", cur.optBoolean("power", false));
        boolean ok = MandoBridge.sendAcGreePingStatic(appCtx, power);

        JSONObject resp = new JSONObject();
        try {
            resp.put("ok", ok);
            resp.put("hasIr", hasIr);
            resp.put("power", power);
            if (!ok) {
                resp.put("message", hasIr ? "Error al transmitir señal IR" : "Sin emisor IR disponible");
            }
        } catch (Exception ignored) {
        }
        writeJsonResponse(out, 200, "OK", resp.toString());
    }

    private void handleIrAcTimerAdd(HttpRequest req, OutputStream out) throws IOException {
        Context appCtx = getApplicationContext();
        JSONObject cur = MandoBridge.getAcStateStatic(appCtx);

        String action = getParamString(req, "action", null);
        if (action == null || action.isEmpty()) action = "off";
        int minutes = getParamInt(req, "minutes", "mins", 60);
        int mode = getParamInt(req, "mode", null, cur.optInt("mode", 1));
        int temp = getParamInt(req, "temp", "tempC", cur.optInt("temp", 24));
        int fan = getParamInt(req, "fan", null, cur.optInt("fan", 0));
        boolean swing = getParamBoolean(req, "swing", null, cur.optBoolean("swing", false));
        boolean turbo = getParamBoolean(req, "turbo", null, cur.optBoolean("turbo", false));
        boolean light = getParamBoolean(req, "light", null, cur.optBoolean("light", true));
        boolean xfan = getParamBoolean(req, "xfan", null, cur.optBoolean("xfan", false));

        String json = MandoBridge.setAcTimerStatic(
                appCtx, action, minutes, mode, temp, fan, swing, turbo, light, xfan);
        writeJsonResponse(out, 200, "OK", json);
    }

    private void handleIrAcTimerCancel(HttpRequest req, OutputStream out) throws IOException {
        Context appCtx = getApplicationContext();
        String id = getParamString(req, "id", null);
        String json;
        if (id == null || id.isEmpty() || "all".equalsIgnoreCase(id)) {
            json = MandoBridge.cancelAcTimerStatic(appCtx);
        } else {
            json = MandoBridge.cancelAcTimerByIdStatic(appCtx, id);
        }
        writeJsonResponse(out, 200, "OK", json);
    }

    private void handleIrTv(HttpRequest req, OutputStream out) throws IOException {
        String rawCmd = getParamString(req, "cmd", null);
        if (rawCmd == null || rawCmd.isEmpty()) {
            writeJsonResponse(out, 400, "Bad Request", "{\"ok\":false,\"error\":\"missing_cmd\"}");
            return;
        }
        String resolved = normalizeTvCommand(rawCmd);
        Context appCtx = getApplicationContext();
        boolean hasIr = MandoBridge.hasIrEmitterStatic(appCtx);
        boolean ok = MandoBridge.sendTvIrStatic(appCtx, resolved);
        JSONObject resp = new JSONObject();
        try {
            resp.put("ok", ok);
            resp.put("cmd", resolved);
            resp.put("hasIr", hasIr);
            if (!ok) {
                resp.put("message", hasIr ? "Error al transmitir IR TV" : "Sin emisor IR disponible");
            }
        } catch (Exception ignored) {
        }
        writeJsonResponse(out, 200, "OK", resp.toString());
    }

    private static String normalizeTvCommand(String raw) {
        String c = raw.trim().toLowerCase(Locale.US);
        if ("power".equals(c)) return "toggle";
        if ("mute".equals(c)) return "tv_mute";
        if ("source".equals(c) || "input".equals(c)) return "tv_source";
        if ("home".equals(c)) return "tv_home";
        if ("back".equals(c)) return "tv_back";
        if ("options".equals(c) || "menu".equals(c)) return "tv_options";
        if ("info".equals(c)) return "tv_info";
        if ("up".equals(c)) return "tv_up";
        if ("down".equals(c)) return "tv_down";
        if ("left".equals(c)) return "tv_left";
        if ("right".equals(c)) return "tv_right";
        if ("ok".equals(c) || "enter".equals(c)) return "tv_ok";
        return c;
    }

    private boolean probePcOnline() {
        ProxyResult pr = proxyToPc("GET", "/api/stats", PING_CONNECT_TIMEOUT_MS, PING_READ_TIMEOUT_MS);
        return pr.reachable && pr.code >= 200 && pr.code < 300;
    }

    private static final class ProxyResult {
        final boolean reachable;
        final int code;
        final String contentType;
        final byte[] bytes;

        ProxyResult(boolean reachable, int code, String contentType, byte[] bytes) {
            this.reachable = reachable;
            this.code = code;
            this.contentType = contentType;
            this.bytes = bytes;
        }
    }

    private ProxyResult proxyToPc(String method, String pcPath, int connectTimeoutMs, int readTimeoutMs) {
        HttpURLConnection conn = null;
        try {
            URL url = new URL(PC_BASE_URL + pcPath);
            conn = (HttpURLConnection) url.openConnection();
            conn.setRequestMethod(method);
            conn.setConnectTimeout(connectTimeoutMs);
            conn.setReadTimeout(readTimeoutMs);
            conn.setUseCaches(false);
            conn.setInstanceFollowRedirects(false);
            conn.setRequestProperty("Connection", "close");
            conn.setRequestProperty("Accept-Encoding", "identity");
            conn.setRequestProperty("User-Agent", HUB_USER_AGENT);
            if ("POST".equals(method)) {
                conn.setDoOutput(false);
                conn.setRequestProperty("Content-Length", "0");
            }

            int code = conn.getResponseCode();
            String ctype = conn.getContentType();
            byte[] data = readUpstreamBytes(conn, code);
            return new ProxyResult(true, code, ctype, data);
        } catch (Throwable t) {
            return new ProxyResult(false, 0, null, null);
        } finally {
            if (conn != null) {
                try {
                    conn.disconnect();
                } catch (Throwable ignored) {
                }
            }
        }
    }

    private static byte[] readUpstreamBytes(HttpURLConnection conn, int code) throws IOException {
        if (code == 204 || code == 304) {
            return new byte[0];
        }
        InputStream raw = (code >= 200 && code < 400) ? conn.getInputStream() : conn.getErrorStream();
        if (raw == null) {
            return new byte[0];
        }
        InputStream stream = raw;
        try {
            String enc = conn.getContentEncoding();
            if (enc != null && enc.toLowerCase(Locale.US).contains("gzip")) {
                stream = new GZIPInputStream(raw);
            }
            ByteArrayOutputStream out = new ByteArrayOutputStream();
            byte[] buf = new byte[8192];
            int total = 0;
            int n;
            while ((n = stream.read(buf)) != -1) {
                total += n;
                if (total > MAX_PROXY_BYTES) {
                    throw new IOException("Upstream response too large");
                }
                out.write(buf, 0, n);
            }
            return out.toByteArray();
        } finally {
            try {
                stream.close();
            } catch (IOException ignored) {
            }
        }
    }

    private static String getLocalWifiIp() {
        String fallback = "";
        try {
            Enumeration<NetworkInterface> ifaces = NetworkInterface.getNetworkInterfaces();
            if (ifaces == null) return "";
            for (NetworkInterface nif : Collections.list(ifaces)) {
                if (nif == null || !nif.isUp() || nif.isLoopback()) continue;
                String name = nif.getName() != null ? nif.getName().toLowerCase(Locale.US) : "";
                Enumeration<InetAddress> addrs = nif.getInetAddresses();
                while (addrs.hasMoreElements()) {
                    InetAddress addr = addrs.nextElement();
                    if (!(addr instanceof Inet4Address)) continue;
                    if (addr.isLoopbackAddress() || addr.isLinkLocalAddress()) continue;
                    String host = addr.getHostAddress();
                    if (host == null || host.isEmpty()) continue;
                    if (name.startsWith("wlan")) {
                        return host;
                    }
                    if (fallback.isEmpty() && addr.isSiteLocalAddress()) {
                        fallback = host;
                    }
                }
            }
        } catch (Throwable ignored) {
        }
        return fallback;
    }

    private static Map<String, String> parseQuery(String rawQuery) {
        Map<String, String> map = new HashMap<String, String>();
        if (rawQuery == null || rawQuery.isEmpty()) return map;
        String[] pairs = rawQuery.split("&");
        for (int i = 0; i < pairs.length; i++) {
            String pair = pairs[i];
            if (pair.isEmpty()) continue;
            int eq = pair.indexOf('=');
            String k;
            String v;
            if (eq >= 0) {
                k = urlDecode(pair.substring(0, eq));
                v = urlDecode(pair.substring(eq + 1));
            } else {
                k = urlDecode(pair);
                v = "";
            }
            if (!k.isEmpty()) {
                map.put(k, v);
            }
        }
        return map;
    }

    private static String getParamString(HttpRequest req, String key, String alias) {
        if (req.bodyJson != null) {
            if (req.bodyJson.has(key) && !req.bodyJson.isNull(key)) {
                return String.valueOf(req.bodyJson.opt(key)).trim();
            }
            if (alias != null && req.bodyJson.has(alias) && !req.bodyJson.isNull(alias)) {
                return String.valueOf(req.bodyJson.opt(alias)).trim();
            }
        }
        if (req.queryParams.containsKey(key)) {
            return req.queryParams.get(key).trim();
        }
        if (alias != null && req.queryParams.containsKey(alias)) {
            return req.queryParams.get(alias).trim();
        }
        return null;
    }

    private static int getParamInt(HttpRequest req, String key, String alias, int defVal) {
        String raw = getParamString(req, key, alias);
        if (raw == null || raw.isEmpty()) return defVal;
        try {
            return (int) Math.round(Double.parseDouble(raw));
        } catch (NumberFormatException e) {
            return defVal;
        }
    }

    private static boolean getParamBoolean(HttpRequest req, String key, String alias, boolean defVal) {
        if (req.bodyJson != null) {
            if (req.bodyJson.has(key) && !req.bodyJson.isNull(key)) {
                Object val = req.bodyJson.opt(key);
                if (val instanceof Boolean) return ((Boolean) val).booleanValue();
                if (val instanceof Number) return ((Number) val).intValue() != 0;
                return parseBoolString(String.valueOf(val), defVal);
            }
            if (alias != null && req.bodyJson.has(alias) && !req.bodyJson.isNull(alias)) {
                Object val = req.bodyJson.opt(alias);
                if (val instanceof Boolean) return ((Boolean) val).booleanValue();
                if (val instanceof Number) return ((Number) val).intValue() != 0;
                return parseBoolString(String.valueOf(val), defVal);
            }
        }
        String raw = getParamString(req, key, alias);
        return parseBoolString(raw, defVal);
    }

    private static boolean parseBoolString(String s, boolean defVal) {
        if (s == null || s.isEmpty()) return defVal;
        String t = s.trim().toLowerCase(Locale.US);
        if ("true".equals(t) || "1".equals(t) || "yes".equals(t) || "on".equals(t)) return true;
        if ("false".equals(t) || "0".equals(t) || "no".equals(t) || "off".equals(t)) return false;
        return defVal;
    }

    private static String urlDecode(String s) {
        try {
            return URLDecoder.decode(s, "UTF-8");
        } catch (Exception e) {
            return s;
        }
    }

    private static String urlEncode(String s) {
        try {
            return URLEncoder.encode(s, "UTF-8").replace("+", "%20");
        } catch (Exception e) {
            return s;
        }
    }

    private static void writeJsonResponse(OutputStream out, int code, String reason, String json) throws IOException {
        byte[] bytes = (json != null ? json : "{}").getBytes(StandardCharsets.UTF_8);
        writeBinaryResponse(out, code, reason, "application/json; charset=utf-8", bytes);
    }

    private static void writeBinaryResponse(OutputStream out, int code, String reason, String contentType, byte[] body) throws IOException {
        byte[] payload = (body != null) ? body : new byte[0];
        String headers =
                "HTTP/1.1 " + code + " " + reason + "\r\n" +
                "Content-Type: " + contentType + "\r\n" +
                "Content-Length: " + payload.length + "\r\n" +
                "Access-Control-Allow-Origin: *\r\n" +
                "Access-Control-Allow-Methods: GET, POST, OPTIONS\r\n" +
                "Access-Control-Allow-Headers: Content-Type, Accept\r\n" +
                "Cache-Control: no-cache, no-store, must-revalidate\r\n" +
                "Connection: close\r\n\r\n";
        out.write(headers.getBytes(StandardCharsets.US_ASCII));
        if (payload.length > 0) {
            out.write(payload);
        }
        out.flush();
    }

    private static void writeEmptyResponse(OutputStream out, int code, String reason) throws IOException {
        String headers =
                "HTTP/1.1 " + code + " " + reason + "\r\n" +
                "Access-Control-Allow-Origin: *\r\n" +
                "Access-Control-Allow-Methods: GET, POST, OPTIONS\r\n" +
                "Access-Control-Allow-Headers: Content-Type, Accept\r\n" +
                "Access-Control-Max-Age: 86400\r\n" +
                "Cache-Control: no-cache, no-store, must-revalidate\r\n" +
                "Connection: close\r\n\r\n";
        out.write(headers.getBytes(StandardCharsets.US_ASCII));
        out.flush();
    }

    private static String statusReason(int code) {
        switch (code) {
            case 200: return "OK";
            case 204: return "No Content";
            case 400: return "Bad Request";
            case 403: return "Forbidden";
            case 404: return "Not Found";
            case 405: return "Method Not Allowed";
            case 500: return "Internal Server Error";
            case 503: return "Service Unavailable";
            default: return "OK";
        }
    }

    private static void closeQuietly(Socket s) {
        if (s != null) {
            try {
                s.close();
            } catch (IOException ignored) {
            }
        }
    }
}
