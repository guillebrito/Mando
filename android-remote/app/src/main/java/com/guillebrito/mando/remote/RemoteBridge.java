package com.guillebrito.mando.remote;

import android.app.Activity;
import android.content.Context;
import android.content.SharedPreferences;
import android.net.nsd.NsdManager;
import android.net.nsd.NsdServiceInfo;
import android.net.wifi.WifiManager;
import android.os.Build;
import android.os.Handler;
import android.os.Looper;
import android.os.VibrationAttributes;
import android.os.VibrationEffect;
import android.os.Vibrator;
import android.os.VibratorManager;
import android.webkit.JavascriptInterface;
import android.webkit.WebView;

import org.json.JSONObject;

import java.net.Inet4Address;
import java.net.InetAddress;
import java.net.URI;
import java.util.List;
import java.util.Locale;
import java.util.concurrent.LinkedBlockingQueue;
import java.util.concurrent.ThreadFactory;
import java.util.concurrent.ThreadPoolExecutor;
import java.util.concurrent.TimeUnit;

/**
 * JavascriptInterface exposed to WebView as window.MandoRemote.
 * Handles mDNS discovery of the Mi A1 Hub (_mando-hub._tcp.), URL persistence,
 * safe-area insets and native haptic feedback.
 */
public class RemoteBridge {

    private static final String PREFS_NAME = "mando_remote_prefs";
    private static final String KEY_HUB_URL = "hub_url";
    private static final String KEY_HUB_NAME = "hub_name";
    private static final String SERVICE_TYPE = "_mando-hub._tcp.";
    private static final int DEFAULT_HUB_PORT = 8765;
    private static final long SCAN_TIMEOUT_MS = 12000L;

    private final Activity activity;
    private final Context appContext;
    private final WebView webView;
    private final SharedPreferences prefs;
    private final Handler mainHandler = new Handler(Looper.getMainLooper());
    private final ThreadPoolExecutor nsdExecutor;
    private final Object nsdLock = new Object();

    private NsdManager nsdManager;
    private NsdManager.DiscoveryListener discoveryListener;
    private Object serviceInfoCallback; // NsdManager.ServiceInfoCallback on API 34+
    private WifiManager.MulticastLock multicastLock;

    private volatile boolean destroyed = false;
    private volatile boolean isScanning = false;
    private volatile boolean resolveInFlight = false;
    private volatile String cachedHubUrl = "";
    private volatile String cachedHubName = "Mi A1 Hub";
    private volatile String discoveredUrl = "";
    private volatile String lastError = "";
    private volatile int safeTopDp = 0;
    private volatile int safeBottomDp = 0;

    private final Runnable scanTimeoutRunnable = new Runnable() {
        @Override
        public void run() {
            stopDiscoveryInternal(true);
        }
    };

    public RemoteBridge(Activity activity, WebView webView) {
        this.activity = activity;
        this.appContext = activity.getApplicationContext();
        this.webView = webView;
        this.prefs = appContext.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE);
        this.nsdExecutor = new ThreadPoolExecutor(
                1, 1, 20L, TimeUnit.SECONDS,
                new LinkedBlockingQueue<Runnable>(8),
                new ThreadFactory() {
                    @Override
                    public Thread newThread(Runnable r) {
                        Thread t = new Thread(r, "RemoteNsd");
                        t.setDaemon(true);
                        return t;
                    }
                });
        this.nsdExecutor.allowCoreThreadTimeOut(true);
        this.cachedHubUrl = normalizeHubUrl(prefs.getString(KEY_HUB_URL, ""));
        String savedName = prefs.getString(KEY_HUB_NAME, "");
        if (savedName != null && !savedName.trim().isEmpty()) {
            this.cachedHubName = savedName.trim();
        }
        try {
            this.nsdManager = (NsdManager) appContext.getSystemService(Context.NSD_SERVICE);
        } catch (Exception ignored) {
            this.nsdManager = null;
        }
    }

    public void onHostResume() {
        pushVisibilityToJs(true);
        if (cachedHubUrl == null || cachedHubUrl.isEmpty()) {
            startDiscoveryInternal();
        }
    }

    public void onHostPause() {
        pushVisibilityToJs(false);
        stopDiscoveryInternal(false);
    }

    public void destroy() {
        destroyed = true;
        stopDiscoveryInternal(false);
        mainHandler.removeCallbacksAndMessages(null);
        try {
            nsdExecutor.shutdownNow();
        } catch (Exception ignored) {
        }
    }

    public void updateSafeInsets(int topDp, int bottomDp) {
        this.safeTopDp = Math.max(0, topDp);
        this.safeBottomDp = Math.max(0, bottomDp);
        evalJs("if(window.onRemoteSafeInsets){window.onRemoteSafeInsets("
                + this.safeTopDp + "," + this.safeBottomDp + ");}");
    }

    public void pushDiscoveryStateToJs() {
        evalJs("if(window.onHubDiscoveryEvent){window.onHubDiscoveryEvent("
                + buildDiscoveryStateJson("sync") + ");}");
    }

    private void pushVisibilityToJs(boolean visible) {
        final String js = "if(window.onRemoteVisibilityChange){window.onRemoteVisibilityChange("
                + (visible ? "true" : "false") + ");}";
        if (Looper.myLooper() == Looper.getMainLooper()) {
            if (!destroyed && activity != null && !activity.isFinishing()
                    && !activity.isDestroyed() && webView != null) {
                try {
                    webView.evaluateJavascript(js, null);
                } catch (Exception ignored) {
                }
            }
        } else {
            evalJs(js);
        }
    }

    @JavascriptInterface
    public String getHubUrl() {
        return cachedHubUrl != null ? cachedHubUrl : "";
    }

    @JavascriptInterface
    public String setHubUrl(String rawUrl) {
        String normalized = normalizeHubUrl(rawUrl);
        if (normalized.isEmpty()) {
            return "";
        }
        cachedHubUrl = normalized;
        lastError = "";
        prefs.edit().putString(KEY_HUB_URL, normalized).apply();
        stopDiscoveryInternal(false);
        notifyDiscoveryEvent("manual");
        return normalized;
    }

    @JavascriptInterface
    public void rescanHub() {
        if (destroyed) return;
        startDiscoveryInternal();
    }

    @JavascriptInterface
    public String getDiscoveryState() {
        return buildDiscoveryStateJson("state");
    }

    @JavascriptInterface
    public String getSafeInsets() {
        try {
            JSONObject obj = new JSONObject();
            obj.put("top", safeTopDp);
            obj.put("bottom", safeBottomDp);
            return obj.toString()
                    .replace("\u2028", "\\u2028")
                    .replace("\u2029", "\\u2029");
        } catch (Exception ignored) {
            return "{\"top\":0,\"bottom\":0}";
        }
    }

    @SuppressWarnings("deprecation")
    @JavascriptInterface
    public void vibrate(String style) {
        try {
            Vibrator vibrator = getVibrator();
            if (vibrator == null || !vibrator.hasVibrator()) return;
            String s = (style == null) ? "light" : style.trim().toLowerCase(Locale.US);
            boolean hasAmp = vibrator.hasAmplitudeControl();
            VibrationEffect effect;
            if ("double".equals(s) || "warn".equals(s)) {
                long[] timings = new long[]{0L, 28L, 48L, 38L};
                effect = hasAmp
                        ? VibrationEffect.createWaveform(timings, new int[]{0, 175, 0, 220}, -1)
                        : VibrationEffect.createWaveform(timings, -1);
            } else if ("error".equals(s)) {
                long[] timings = new long[]{0L, 42L, 48L, 42L, 48L, 58L};
                effect = hasAmp
                        ? VibrationEffect.createWaveform(timings, new int[]{0, 195, 0, 195, 0, 235}, -1)
                        : VibrationEffect.createWaveform(timings, -1);
            } else if ("heavy".equals(s) || "confirm".equals(s)) {
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                    effect = VibrationEffect.createPredefined(VibrationEffect.EFFECT_HEAVY_CLICK);
                } else {
                    effect = VibrationEffect.createOneShot(36L, hasAmp ? 210 : VibrationEffect.DEFAULT_AMPLITUDE);
                }
            } else if ("medium".equals(s) || "click".equals(s) || "success".equals(s)) {
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                    effect = VibrationEffect.createPredefined(VibrationEffect.EFFECT_CLICK);
                } else {
                    effect = VibrationEffect.createOneShot(20L, hasAmp ? 140 : VibrationEffect.DEFAULT_AMPLITUDE);
                }
            } else {
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                    effect = VibrationEffect.createPredefined(VibrationEffect.EFFECT_TICK);
                } else {
                    effect = VibrationEffect.createOneShot(12L, hasAmp ? 80 : VibrationEffect.DEFAULT_AMPLITUDE);
                }
            }
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                VibrationAttributes attrs = new VibrationAttributes.Builder()
                        .setUsage(VibrationAttributes.USAGE_TOUCH)
                        .build();
                vibrator.vibrate(effect, attrs);
            } else {
                vibrator.vibrate(effect);
            }
        } catch (Exception ignored) {
        }
    }

    private Vibrator getVibrator() {
        try {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                VibratorManager vm = (VibratorManager) appContext.getSystemService(Context.VIBRATOR_MANAGER_SERVICE);
                return vm != null ? vm.getDefaultVibrator() : null;
            }
            return (Vibrator) appContext.getSystemService(Context.VIBRATOR_SERVICE);
        } catch (Exception ignored) {
            return null;
        }
    }

    private void startDiscoveryInternal() {
        if (destroyed || nsdManager == null) {
            lastError = "mDNS no disponible en este dispositivo";
            isScanning = false;
            notifyDiscoveryEvent("error");
            return;
        }

        synchronized (nsdLock) {
            stopDiscoveryLocked();
            acquireMulticastLockLocked();
            lastError = "";
            isScanning = true;
            resolveInFlight = false;

            NsdManager.DiscoveryListener listener = new NsdManager.DiscoveryListener() {
                @Override
                public void onStartDiscoveryFailed(String serviceType, int errorCode) {
                    synchronized (nsdLock) {
                        if (discoveryListener != this) return;
                        lastError = "No se pudo iniciar búsqueda mDNS (" + errorCode + ")";
                    }
                    stopDiscoveryInternal(true);
                }

                @Override
                public void onStopDiscoveryFailed(String serviceType, int errorCode) {
                    synchronized (nsdLock) {
                        if (discoveryListener == this) {
                            discoveryListener = null;
                            isScanning = false;
                            releaseMulticastLockLocked();
                        }
                    }
                }

                @Override
                public void onDiscoveryStarted(String regType) {
                    synchronized (nsdLock) {
                        if (discoveryListener != this || destroyed) return;
                        isScanning = true;
                    }
                    notifyDiscoveryEvent("scanning");
                }

                @Override
                public void onDiscoveryStopped(String serviceType) {
                    synchronized (nsdLock) {
                        if (discoveryListener != this) return;
                        discoveryListener = null;
                        isScanning = false;
                        releaseMulticastLockLocked();
                    }
                    notifyDiscoveryEvent("stopped");
                }

                @Override
                public void onServiceFound(NsdServiceInfo service) {
                    synchronized (nsdLock) {
                        if (discoveryListener != this || destroyed) return;
                    }
                    if (service == null) return;
                    String type = service.getServiceType();
                    if (type == null || !type.toLowerCase(Locale.US).contains("_mando-hub._tcp")) {
                        return;
                    }
                    resolveFoundService(service);
                }

                @Override
                public void onServiceLost(NsdServiceInfo service) {
                    // Keep last resolved URL; HTTP health check validates reachability.
                }
            };

            discoveryListener = listener;
            try {
                nsdManager.discoverServices(SERVICE_TYPE, NsdManager.PROTOCOL_DNS_SD, listener);
                mainHandler.removeCallbacks(scanTimeoutRunnable);
                mainHandler.postDelayed(scanTimeoutRunnable, SCAN_TIMEOUT_MS);
            } catch (Exception ex) {
                discoveryListener = null;
                isScanning = false;
                releaseMulticastLockLocked();
                lastError = "Error mDNS: " + ex.getMessage();
                notifyDiscoveryEvent("error");
            }
        }
    }

    @SuppressWarnings("deprecation")
    private void resolveFoundService(NsdServiceInfo service) {
        synchronized (nsdLock) {
            if (destroyed || nsdManager == null || resolveInFlight) return;
            resolveInFlight = true;

            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE) {
                unregisterServiceInfoCallbackLocked();
                NsdManager.ServiceInfoCallback cb = new NsdManager.ServiceInfoCallback() {
                    @Override
                    public void onServiceInfoCallbackRegistrationFailed(int errorCode) {
                        synchronized (nsdLock) {
                            if (serviceInfoCallback == this) {
                                serviceInfoCallback = null;
                                resolveInFlight = false;
                            }
                        }
                    }

                    @Override
                    public void onServiceUpdated(NsdServiceInfo info) {
                        synchronized (nsdLock) {
                            if (serviceInfoCallback != this || destroyed) return;
                        }
                        if (info == null) return;
                        String host = pickBestHostAddress(info.getHostAddresses());
                        if (host == null || host.isEmpty()) return;
                        int port = info.getPort() > 0 ? info.getPort() : DEFAULT_HUB_PORT;
                        String name = info.getServiceName();
                        onHubResolved(host, port, name);
                    }

                    @Override
                    public void onServiceLost() {
                        synchronized (nsdLock) {
                            if (serviceInfoCallback == this) {
                                resolveInFlight = false;
                            }
                        }
                    }

                    @Override
                    public void onServiceInfoCallbackUnregistered() {
                        synchronized (nsdLock) {
                            if (serviceInfoCallback == this) {
                                serviceInfoCallback = null;
                                resolveInFlight = false;
                            }
                        }
                    }
                };
                serviceInfoCallback = cb;
                try {
                    nsdManager.registerServiceInfoCallback(service, nsdExecutor, cb);
                } catch (Exception ignored) {
                    serviceInfoCallback = null;
                    resolveInFlight = false;
                }
            } else {
                try {
                    nsdManager.resolveService(service, new NsdManager.ResolveListener() {
                        @Override
                        public void onResolveFailed(NsdServiceInfo serviceInfo, int errorCode) {
                            resolveInFlight = false;
                        }

                        @Override
                        public void onServiceResolved(NsdServiceInfo info) {
                            resolveInFlight = false;
                            if (info == null || info.getHost() == null) return;
                            InetAddress addr = info.getHost();
                            String host = addr.getHostAddress();
                            if (host == null || host.isEmpty()) return;
                            int port = info.getPort() > 0 ? info.getPort() : DEFAULT_HUB_PORT;
                            String name = info.getServiceName();
                            onHubResolved(host, port, name);
                        }
                    });
                } catch (Exception ignored) {
                    resolveInFlight = false;
                }
            }
        }
    }

    private void onHubResolved(String host, int port, String serviceName) {
        String cleanHost = stripIpv6Zone(host);
        if (cleanHost.isEmpty()) return;
        String formattedHost = cleanHost.contains(":") ? ("[" + cleanHost + "]") : cleanHost;
        String url = "http://" + formattedHost + ":" + (port > 0 ? port : DEFAULT_HUB_PORT);
        String name = (serviceName != null && !serviceName.trim().isEmpty())
                ? serviceName.trim() : "Mi A1 Hub";

        discoveredUrl = url;
        cachedHubUrl = url;
        cachedHubName = name;
        lastError = "";
        prefs.edit()
                .putString(KEY_HUB_URL, url)
                .putString(KEY_HUB_NAME, name)
                .apply();

        stopDiscoveryInternal(false);
        notifyDiscoveryEvent("found");
    }

    private void stopDiscoveryInternal(boolean notifyJs) {
        synchronized (nsdLock) {
            stopDiscoveryLocked();
        }
        if (notifyJs && !destroyed) {
            notifyDiscoveryEvent("stopped");
        }
    }

    private void stopDiscoveryLocked() {
        mainHandler.removeCallbacks(scanTimeoutRunnable);
        unregisterServiceInfoCallbackLocked();
        if (nsdManager != null && discoveryListener != null) {
            try {
                nsdManager.stopServiceDiscovery(discoveryListener);
            } catch (Exception ignored) {
            }
            discoveryListener = null;
        }
        isScanning = false;
        resolveInFlight = false;
        releaseMulticastLockLocked();
    }

    private void unregisterServiceInfoCallbackLocked() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE
                && nsdManager != null
                && serviceInfoCallback instanceof NsdManager.ServiceInfoCallback) {
            try {
                nsdManager.unregisterServiceInfoCallback((NsdManager.ServiceInfoCallback) serviceInfoCallback);
            } catch (Exception ignored) {
            }
        }
        serviceInfoCallback = null;
    }

    private void acquireMulticastLockLocked() {
        try {
            if (multicastLock == null) {
                WifiManager wm = (WifiManager) appContext.getSystemService(Context.WIFI_SERVICE);
                if (wm != null) {
                    multicastLock = wm.createMulticastLock("mando_remote_mdns");
                    multicastLock.setReferenceCounted(false);
                }
            }
            if (multicastLock != null && !multicastLock.isHeld()) {
                multicastLock.acquire();
            }
        } catch (Exception ignored) {
        }
    }

    private void releaseMulticastLockLocked() {
        try {
            if (multicastLock != null && multicastLock.isHeld()) {
                multicastLock.release();
            }
        } catch (Exception ignored) {
        }
    }

    private static String pickBestHostAddress(List<InetAddress> addresses) {
        if (addresses == null || addresses.isEmpty()) return "";
        for (InetAddress addr : addresses) {
            if (addr instanceof Inet4Address && !addr.isLoopbackAddress()) {
                String h = addr.getHostAddress();
                if (h != null && !h.isEmpty()) return h;
            }
        }
        for (InetAddress addr : addresses) {
            if (addr != null && !addr.isLoopbackAddress() && !addr.isLinkLocalAddress()) {
                String h = addr.getHostAddress();
                if (h != null && !h.isEmpty()) return h;
            }
        }
        return "";
    }

    private static String stripIpv6Zone(String host) {
        if (host == null) return "";
        int pct = host.indexOf('%');
        return (pct >= 0 ? host.substring(0, pct) : host).trim();
    }

    static String normalizeHubUrl(String raw) {
        if (raw == null) return "";
        String s = raw.trim();
        if (s.isEmpty()) return "";
        if (!s.regionMatches(true, 0, "http://", 0, 7)
                && !s.regionMatches(true, 0, "https://", 0, 8)) {
            s = "http://" + s;
        }
        while (s.endsWith("/")) {
            s = s.substring(0, s.length() - 1);
        }
        try {
            URI uri = URI.create(s);
            String scheme = uri.getScheme();
            String host = uri.getHost();
            if (scheme == null || host == null || host.trim().isEmpty()) {
                return "";
            }
            int port = uri.getPort();
            if (port <= 0) {
                port = DEFAULT_HUB_PORT;
            }
            String cleanScheme = "https".equalsIgnoreCase(scheme) ? "https" : "http";
            return cleanScheme + "://" + host.trim() + ":" + port;
        } catch (Exception ignored) {
            return "";
        }
    }

    private String buildDiscoveryStateJson(String event) {
        try {
            JSONObject obj = new JSONObject();
            obj.put("event", event != null ? event : "state");
            obj.put("scanning", isScanning);
            obj.put("hubUrl", cachedHubUrl != null ? cachedHubUrl : "");
            obj.put("hubName", cachedHubName != null ? cachedHubName : "Mi A1 Hub");
            obj.put("discoveredUrl", discoveredUrl != null ? discoveredUrl : "");
            obj.put("lastError", lastError != null ? lastError : "");
            return obj.toString()
                    .replace("\u2028", "\\u2028")
                    .replace("\u2029", "\\u2029");
        } catch (Exception ignored) {
            return "{\"event\":\"state\",\"scanning\":false,\"hubUrl\":\"\"}";
        }
    }

    private void notifyDiscoveryEvent(String event) {
        if (destroyed) return;
        final String payload = buildDiscoveryStateJson(event);
        evalJs("if(window.onHubDiscoveryEvent){window.onHubDiscoveryEvent(" + payload + ");}");
    }

    private void evalJs(final String js) {
        if (destroyed || activity == null || webView == null) return;
        mainHandler.post(new Runnable() {
            @Override
            public void run() {
                if (destroyed || activity.isFinishing() || activity.isDestroyed() || webView == null) {
                    return;
                }
                try {
                    webView.evaluateJavascript(js, null);
                } catch (Exception ignored) {
                }
            }
        });
    }
}
