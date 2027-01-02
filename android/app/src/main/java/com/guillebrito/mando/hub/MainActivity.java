package com.guillebrito.mando.hub;

import android.Manifest;
import android.annotation.SuppressLint;
import android.app.Activity;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.content.SharedPreferences;
import android.content.pm.ApplicationInfo;
import android.content.pm.PackageManager;
import android.graphics.Color;
import android.hardware.Sensor;
import android.hardware.SensorEvent;
import android.hardware.SensorEventListener;
import android.hardware.SensorManager;
import android.net.ConnectivityManager;
import android.net.Uri;
import android.net.wifi.WifiManager;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.PowerManager;
import android.os.SystemClock;
import android.provider.Settings;
import android.view.MotionEvent;
import android.view.View;
import android.view.ViewGroup;
import android.view.WindowInsets;
import android.view.WindowInsetsController;
import android.view.WindowManager;
import android.webkit.ValueCallback;
import android.webkit.WebResourceRequest;
import android.webkit.WebResourceResponse;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.FrameLayout;
import android.widget.Toast;

import androidx.webkit.WebViewAssetLoader;

import java.io.ByteArrayInputStream;
import java.util.Collections;
import java.util.Locale;

/**
 * Fullscreen OLED WebView host for Mando.
 */
public class MainActivity extends Activity implements SensorEventListener {

    private static final String ASSET_ORIGIN = "appassets.androidplatform.net";
    private static final String START_URL = "http://appassets.androidplatform.net/assets/index.html";
    private static final String PREFS_NAME = "mando_hub_prefs";
    private static final String KEY_SAVED_SCREEN_TIMEOUT = "saved_screen_off_timeout_ms";
    private static final int REQ_RECORD_AUDIO = 4102;
    private static final long PROX_MIN_WAVE_MS = 40L;
    private static final long PROX_MAX_WAVE_MS = 950L;
    private static final long PROX_COOLDOWN_MS = 1800L;
    private static final long LIGHT_BRIGHTEN_DELAY_MS = 5000L;
    private static final long LIGHT_DIM_DELAY_MS = 15000L;
    private static final long LIGHT_TOUCH_DIM_HOLDOFF_MS = 10000L;
    private static final long LIGHT_RAMP_MIN_DURATION_MS = 4000L;
    private static final long LIGHT_RAMP_MAX_DURATION_MS = 12000L;
    private static final float LIGHT_RAMP_MS_PER_UNIT = 32000f;
    private static final long LIGHT_RAMP_STEP_MS = 60L;
    private static final long LUX_PUSH_MIN_INTERVAL_MS = 1500L;
    private static final long LUX_PUSH_HEARTBEAT_MS = 15000L;
    private static final int LIGHT_SENSOR_PERIOD_US = 500000;
    private static final float LUX_PUSH_MIN_REL_CHANGE = 0.12f;
    private static final float LUX_PUSH_MIN_ABS_CHANGE = 3.0f;
    private static final long BACK_EXIT_WINDOW_MS = 2000L;
    private static final long STANDBY_WEBVIEW_PAUSE_DELAY_MS = 280L;

    private WebView webView;
    private MandoBridge bridge;
    private WebViewAssetLoader assetLoader;
    private SensorManager sensorManager;
    private Sensor proximitySensor;
    private Sensor lightSensor;
    private boolean proximityRegistered = false;
    private boolean proxIsNear = false;
    private long proxNearStartMs = 0L;
    private long proxLastTriggerMs = 0L;
    private boolean lightRegistered = false;
    private boolean lightHasAppliedInitial = false;
    private float lightCurrentApplied = -1f;
    private float lightLastRawLux = -1f;
    private float lastPushedLux = -1f;
    private long lastLuxPushMs = 0L;
    private boolean luxFlushScheduled = false;
    private long lastBackPressMs = 0L;
    private int lightPendingDir = 0;
    private long lightPendingSinceMs = 0L;
    private float lightRampStart = -1f;
    private float lightRampEnd = -1f;
    private long lightRampStartMs = 0L;
    private long lightRampDurationMs = LIGHT_RAMP_MIN_DURATION_MS;
    private long lastUserTouchMs = 0L;
    private volatile String pendingVoiceSource = "manual";
    private boolean batteryReceiverRegistered = false;
    private boolean wifiReceiverRegistered = false;
    private boolean powerReceiverRegistered = false;
    private final Handler mainHandler = new Handler(Looper.getMainLooper());
    private PowerManager.WakeLock wakeLock;
    private final Object wakeLockGuard = new Object();
    private boolean inStandbyBlackout = false;
    private boolean sleepScheduled = false;
    private boolean isResumed = false;
    private boolean webViewPaused = false;
    private volatile boolean suppressNextResumeWake = false;

    private final Runnable standbyPauseWebViewRunnable = new Runnable() {
        @Override
        public void run() {
            if (inStandbyBlackout && !isFinishing() && !isDestroyed()) {
                pauseWebViewIfNeeded();
            }
        }
    };

    private final Runnable disconnectSleepRunnable = new Runnable() {
        @Override
        public void run() {
            sleepScheduled = false;
            enterStandbySleep();
        }
    };

    private final Runnable restoreTimeoutRunnable = new Runnable() {
        @Override
        public void run() {
            restoreScreenOffTimeout();
        }
    };

    private final Runnable lightConfirmRunnable = new Runnable() {
        @Override
        public void run() {
            if (!isResumed || isFinishing() || isDestroyed() || inStandbyBlackout
                    || bridge == null || !bridge.isAutoBrightnessEnabled()
                    || lightPendingDir == 0) {
                lightPendingDir = 0;
                return;
            }
            long now = SystemClock.elapsedRealtime();
            if (lightPendingDir < 0 && lastUserTouchMs > 0L
                    && (now - lastUserTouchMs) < LIGHT_TOUCH_DIM_HOLDOFF_MS) {
                long remain = LIGHT_TOUCH_DIM_HOLDOFF_MS - (now - lastUserTouchMs) + 250L;
                mainHandler.postDelayed(this, remain);
                return;
            }
            lightPendingDir = 0;
            if (lightLastRawLux >= 0f) {
                float scale = bridge.getAutoBrightnessScale();
                float target = luxToBrightness(lightLastRawLux, scale);
                float hyst = Math.max(0.012f, 0.02f * scale);
                if (lightCurrentApplied < 0f || Math.abs(target - lightCurrentApplied) >= hyst) {
                    animateWindowBrightness(target, false);
                }
            }
        }
    };

    private final Runnable lightRampRunnable = new Runnable() {
        @Override
        public void run() {
            if (!isResumed || isFinishing() || isDestroyed() || inStandbyBlackout
                    || bridge == null || !bridge.isAutoBrightnessEnabled()) {
                return;
            }
            long elapsed = SystemClock.elapsedRealtime() - lightRampStartMs;
            if (elapsed >= lightRampDurationMs) {
                setWindowBrightnessImmediate(lightRampEnd);
                lightCurrentApplied = lightRampEnd;
                return;
            }
            float u = Math.max(0f, Math.min(1f, (float) elapsed / (float) lightRampDurationMs));
            float eased = u * u * (3f - 2f * u);
            float val = lightRampStart + (lightRampEnd - lightRampStart) * eased;
            setWindowBrightnessImmediate(val);
            lightCurrentApplied = val;
            mainHandler.postDelayed(this, LIGHT_RAMP_STEP_MS);
        }
    };

    private final Runnable luxFlushRunnable = new Runnable() {
        @Override
        public void run() {
            luxFlushScheduled = false;
            if (!isResumed || isFinishing() || isDestroyed() || inStandbyBlackout
                    || bridge == null || !bridge.isPcOnline() || lightLastRawLux < 0f) {
                return;
            }
            maybePushAmbientLuxToPc(lightLastRawLux, true);
        }
    };

    private final Runnable luxHeartbeatRunnable = new Runnable() {
        @Override
        public void run() {
            if (!isResumed || isFinishing() || isDestroyed() || inStandbyBlackout
                    || !lightRegistered || bridge == null || !bridge.isPcOnline() || lightLastRawLux < 0f) {
                return;
            }
            long elapsed = SystemClock.elapsedRealtime() - lastLuxPushMs;
            if (elapsed >= LUX_PUSH_HEARTBEAT_MS - 100L) {
                maybePushAmbientLuxToPc(lightLastRawLux, true);
            } else {
                mainHandler.postDelayed(this, Math.max(250L, LUX_PUSH_HEARTBEAT_MS - elapsed));
            }
        }
    };

    private final BroadcastReceiver batteryReceiver = new BroadcastReceiver() {
        @Override
        public void onReceive(Context context, Intent intent) {
            if (bridge != null && intent != null) {
                bridge.pushBatteryToWebView(intent);
            }
        }
    };

    private final BroadcastReceiver wifiReceiver = new BroadcastReceiver() {
        @Override
        public void onReceive(Context context, Intent intent) {
            if (bridge != null) {
                bridge.pushWifiStateToWebView();
            }
        }
    };

    private final BroadcastReceiver powerReceiver = new BroadcastReceiver() {
        @Override
        public void onReceive(Context context, Intent intent) {
            if (intent == null) return;
            String action = intent.getAction();
            if (Intent.ACTION_POWER_CONNECTED.equals(action)) {
                wakeScreenForConnection();
            } else if (Intent.ACTION_POWER_DISCONNECTED.equals(action)) {
                int sec = (bridge != null) ? bridge.getDisconnectSleepSeconds() : 20;
                scheduleDisconnectSleep(sec);
            } else if (Intent.ACTION_SCREEN_OFF.equals(action)) {
                mainHandler.removeCallbacks(restoreTimeoutRunnable);
                mainHandler.postDelayed(restoreTimeoutRunnable, 500L);
            }
        }
    };

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);

        restoreScreenOffTimeout();
        configureWindow();

        FrameLayout root = new FrameLayout(this);
        root.setBackgroundColor(Color.BLACK);
        root.setLayoutParams(new ViewGroup.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT,
                ViewGroup.LayoutParams.MATCH_PARENT));

        webView = new WebView(this);
        webView.setBackgroundColor(Color.BLACK);
        webView.setOverScrollMode(View.OVER_SCROLL_NEVER);
        webView.setHorizontalScrollBarEnabled(false);
        webView.setVerticalScrollBarEnabled(false);
        root.addView(webView, new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT,
                ViewGroup.LayoutParams.MATCH_PARENT));
        setContentView(root);

        if ((getApplicationInfo().flags & ApplicationInfo.FLAG_DEBUGGABLE) != 0) {
            WebView.setWebContentsDebuggingEnabled(true);
        }

        configureWebViewSettings(webView.getSettings());

        assetLoader = new WebViewAssetLoader.Builder()
                .setHttpAllowed(true)
                .addPathHandler("/assets/", new WebViewAssetLoader.AssetsPathHandler(this))
                .build();

        bridge = new MandoBridge(this, webView);
        try {
            sensorManager = (SensorManager) getSystemService(Context.SENSOR_SERVICE);
            if (sensorManager != null) {
                proximitySensor = sensorManager.getDefaultSensor(Sensor.TYPE_PROXIMITY);
                lightSensor = sensorManager.getDefaultSensor(Sensor.TYPE_LIGHT);
            }
        } catch (Exception ignored) {
        }
        bridge.applySavedBrightness();
        String initAutoIr = handleTvAutoIrIntent(getIntent());
        if ("off".equalsIgnoreCase(initAutoIr) || "suppress".equalsIgnoreCase(initAutoIr)) {
            suppressNextResumeWake = true;
        }
        webView.addJavascriptInterface(bridge, "MandoNative");

        webView.setWebViewClient(new WebViewClient() {
            @Override
            public WebResourceResponse shouldInterceptRequest(WebView view, WebResourceRequest request) {
                Uri uri = (request != null) ? request.getUrl() : null;
                if (uri != null && ASSET_ORIGIN.equalsIgnoreCase(uri.getHost())) {
                    String path = uri.getPath();
                    if (path != null && path.startsWith("/ui/") && !path.contains("..")) {
                        Uri mapped = uri.buildUpon().path("/assets" + path).build();
                        WebResourceResponse resp = assetLoader.shouldInterceptRequest(mapped);
                        return resp != null ? resp : emptyNotFoundResponse();
                    }
                    WebResourceResponse resp = assetLoader.shouldInterceptRequest(uri);
                    return resp != null ? resp : emptyNotFoundResponse();
                }
                return super.shouldInterceptRequest(view, request);
            }

            @Override
            public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
                Uri uri = (request != null) ? request.getUrl() : null;
                if (uri != null && ASSET_ORIGIN.equalsIgnoreCase(uri.getHost())) {
                    return false;
                }
                if (uri != null) {
                    String scheme = uri.getScheme();
                    if ("http".equalsIgnoreCase(scheme) || "https".equalsIgnoreCase(scheme)) {
                        try {
                            startActivity(new Intent(Intent.ACTION_VIEW, uri));
                        } catch (Exception ignored) {
                        }
                    }
                }
                return true;
            }

            @Override
            public void onPageFinished(WebView view, String url) {
                super.onPageFinished(view, url);
                pushStickyBatteryState();
                if (bridge != null) {
                    bridge.pushWifiStateToWebView();
                    bridge.pushRemoteClientStateToWebView();
                }
            }
        });

        if (!powerReceiverRegistered) {
            IntentFilter pf = new IntentFilter();
            pf.addAction(Intent.ACTION_POWER_CONNECTED);
            pf.addAction(Intent.ACTION_POWER_DISCONNECTED);
            pf.addAction(Intent.ACTION_SCREEN_OFF);
            registerLocalReceiver(powerReceiver, pf);
            powerReceiverRegistered = true;
        }

        HubServerService.start(this);
        webView.loadUrl(START_URL);
    }

    private Intent registerLocalReceiver(BroadcastReceiver receiver, IntentFilter filter) {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            return registerReceiver(receiver, filter, Context.RECEIVER_NOT_EXPORTED);
        }
        return registerReceiver(receiver, filter);
    }

    @SuppressWarnings("deprecation")
    @Override
    public void onBackPressed() {
        if (webView == null || webViewPaused || inStandbyBlackout) {
            handleExitBackPress();
            return;
        }
        try {
            webView.evaluateJavascript(
                    "(function(){return !!(window.handleAndroidBackButton && window.handleAndroidBackButton());})()",
                    new ValueCallback<String>() {
                        @Override
                        public void onReceiveValue(String value) {
                            if (isFinishing() || isDestroyed()) return;
                            if ("true".equals(value)) {
                                lastBackPressMs = 0L;
                                return;
                            }
                            handleExitBackPress();
                        }
                    });
            return;
        } catch (Exception ignored) {
        }
        handleExitBackPress();
    }

    private void handleExitBackPress() {
        long now = SystemClock.elapsedRealtime();
        if (lastBackPressMs > 0L && (now - lastBackPressMs) <= BACK_EXIT_WINDOW_MS) {
            lastBackPressMs = 0L;
            finish();
        } else {
            lastBackPressMs = now;
            try {
                Toast.makeText(this, "Tocá Atrás de nuevo para salir", Toast.LENGTH_SHORT).show();
            } catch (Exception ignored) {
            }
        }
    }

    @Override
    protected void onNewIntent(Intent intent) {
        super.onNewIntent(intent);
        setIntent(intent);
        String autoIr = handleTvAutoIrIntent(intent);
        if (!"off".equalsIgnoreCase(autoIr) && !"suppress".equalsIgnoreCase(autoIr)) {
            suppressNextResumeWake = false;
            wakeScreenForConnection();
        } else {
            suppressNextResumeWake = true;
        }
    }

    private String handleTvAutoIrIntent(Intent intent) {
        if (intent == null || bridge == null) return null;
        String suppress = intent.getStringExtra("tv_suppress_off");
        if (suppress != null && !suppress.trim().isEmpty()) {
            intent.removeExtra("tv_suppress_off");
            bridge.suppressTvAutoOff();
            return "suppress";
        }
        String autoIr = intent.getStringExtra("tv_auto_ir");
        if (autoIr != null) {
            String norm = autoIr.trim().toLowerCase(Locale.US);
            if ("off".equals(norm) || "on".equals(norm)) {
                intent.removeExtra("tv_auto_ir");
                bridge.sendTvAutoPower(norm, true);
                return norm;
            }
        }
        return null;
    }

    @SuppressWarnings("deprecation")
    private void configureWindow() {
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O_MR1) {
            setShowWhenLocked(true);
            setTurnScreenOn(true);
        } else {
            getWindow().addFlags(
                    WindowManager.LayoutParams.FLAG_SHOW_WHEN_LOCKED
                            | WindowManager.LayoutParams.FLAG_TURN_SCREEN_ON
                            | WindowManager.LayoutParams.FLAG_DISMISS_KEYGUARD);
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) {
            WindowManager.LayoutParams lp = getWindow().getAttributes();
            lp.layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES;
            getWindow().setAttributes(lp);
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            getWindow().setDecorFitsSystemWindows(false);
        }
        applyImmersiveFullscreen();
    }

    @SuppressWarnings("deprecation")
    public void wakeScreenForConnection() {
        cancelDisconnectSleepInternal(false);
        inStandbyBlackout = false;
        restoreScreenOffTimeout();
        if (bridge != null) {
            bridge.consumePendingTvWake();
        }

        runOnUiThread(new Runnable() {
            @Override
            public void run() {
                if (isFinishing() || isDestroyed()) return;
                mainHandler.removeCallbacks(standbyPauseWebViewRunnable);
                resumeWebViewIfNeeded();
                getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O_MR1) {
                    setShowWhenLocked(true);
                    setTurnScreenOn(true);
                }
                if (bridge != null) {
                    bridge.applySavedBrightness();
                    bridge.notifyStandbyBlackout(false);
                    bridge.notifyUsbConnection(true, 0);
                }
                applyImmersiveFullscreen();
                syncProximitySensor();
                syncLightSensor();
            }
        });

        try {
            PowerManager pm = (PowerManager) getSystemService(Context.POWER_SERVICE);
            if (pm != null) {
                synchronized (wakeLockGuard) {
                    if (wakeLock == null) {
                        wakeLock = pm.newWakeLock(
                                PowerManager.SCREEN_BRIGHT_WAKE_LOCK
                                        | PowerManager.ACQUIRE_CAUSES_WAKEUP
                                        | PowerManager.ON_AFTER_RELEASE,
                                "mando:usb_wake");
                        wakeLock.setReferenceCounted(false);
                    }
                    wakeLock.acquire(8000L);
                }
            }
        } catch (Exception ignored) {
        }
    }

    private boolean isScreenInteractive() {
        try {
            PowerManager pm = (PowerManager) getSystemService(Context.POWER_SERVICE);
            return pm == null || pm.isInteractive();
        } catch (Exception ignored) {
            return true;
        }
    }

    public void scheduleDisconnectSleep(int seconds) {
        if (!isResumed && !isScreenInteractive()) return;
        int sec = Math.max(5, Math.min(300, seconds));
        cancelDisconnectSleepInternal(false);
        sleepScheduled = true;
        if (bridge != null) {
            bridge.notifyUsbConnection(false, sec);
        }
        mainHandler.postDelayed(disconnectSleepRunnable, sec * 1000L);
    }

    public void cancelDisconnectSleep() {
        boolean hadPending = sleepScheduled || inStandbyBlackout;
        cancelDisconnectSleepInternal(hadPending);
        if (hadPending) {
            inStandbyBlackout = false;
            mainHandler.removeCallbacks(standbyPauseWebViewRunnable);
            resumeWebViewIfNeeded();
            restoreScreenOffTimeout();
            getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
            if (bridge != null) {
                bridge.applySavedBrightness();
                bridge.notifyStandbyBlackout(false);
            }
            syncProximitySensor();
            syncLightSensor();
        }
    }

    private void cancelDisconnectSleepInternal(boolean notifyJsCancelled) {
        mainHandler.removeCallbacks(disconnectSleepRunnable);
        sleepScheduled = false;
        if (notifyJsCancelled && bridge != null) {
            bridge.notifyUsbConnection(true, 0);
        }
    }

    private void pauseWebViewIfNeeded() {
        if (webView != null && !webViewPaused) {
            webViewPaused = true;
            try {
                webView.onPause();
                webView.pauseTimers();
            } catch (Exception ignored) {
            }
        }
    }

    private void resumeWebViewIfNeeded() {
        if (webView != null && webViewPaused) {
            webViewPaused = false;
            try {
                webView.resumeTimers();
                webView.onResume();
            } catch (Exception ignored) {
            }
        }
    }

    void enterStandbySleep() {
        if (isFinishing() || isDestroyed()) return;
        if (!isResumed && !isScreenInteractive()) return;
        inStandbyBlackout = true;
        unregisterProximitySensor();
        unregisterLightSensor();
        synchronized (wakeLockGuard) {
            if (wakeLock != null && wakeLock.isHeld()) {
                try { wakeLock.release(); } catch (Exception ignored) {}
            }
        }
        getWindow().clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        try {
            WindowManager.LayoutParams lp = getWindow().getAttributes();
            lp.screenBrightness = 0.005f;
            getWindow().setAttributes(lp);
        } catch (Exception ignored) {
        }
        if (bridge != null) {
            bridge.notifyStandbyBlackoutImmediate(true);
        }
        mainHandler.removeCallbacks(standbyPauseWebViewRunnable);
        mainHandler.postDelayed(standbyPauseWebViewRunnable, STANDBY_WEBVIEW_PAUSE_DELAY_MS);
        try {
            if (Settings.System.canWrite(this)) {
                SharedPreferences prefs = getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE);
                if (!prefs.contains(KEY_SAVED_SCREEN_TIMEOUT)) {
                    int currentTimeout = Settings.System.getInt(
                            getContentResolver(), Settings.System.SCREEN_OFF_TIMEOUT, -1);
                    if (currentTimeout > 1000) {
                        prefs.edit().putInt(KEY_SAVED_SCREEN_TIMEOUT, currentTimeout).apply();
                    }
                }
                Settings.System.putInt(getContentResolver(), Settings.System.SCREEN_OFF_TIMEOUT, 1000);
            }
        } catch (Exception ignored) {
        }
    }

    private void restoreScreenOffTimeout() {
        try {
            SharedPreferences prefs = getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE);
            if (!prefs.contains(KEY_SAVED_SCREEN_TIMEOUT)) return;
            int saved = prefs.getInt(KEY_SAVED_SCREEN_TIMEOUT, -1);
            if (saved <= 1000) {
                prefs.edit().remove(KEY_SAVED_SCREEN_TIMEOUT).apply();
                return;
            }
            if (Settings.System.canWrite(this)) {
                Settings.System.putInt(
                        getContentResolver(), Settings.System.SCREEN_OFF_TIMEOUT, saved);
                prefs.edit().remove(KEY_SAVED_SCREEN_TIMEOUT).apply();
            }
        } catch (Exception ignored) {
        }
    }

    @Override
    public boolean dispatchTouchEvent(MotionEvent ev) {
        if (ev != null) {
            int act = ev.getAction();
            if (act == MotionEvent.ACTION_DOWN || act == MotionEvent.ACTION_UP) {
                lastUserTouchMs = SystemClock.elapsedRealtime();
            }
            if (act == MotionEvent.ACTION_DOWN) {
                boolean wasBlackout = inStandbyBlackout;
                if (wasBlackout || sleepScheduled) {
                    cancelDisconnectSleep();
                    if (wasBlackout) {
                        return true;
                    }
                }
            }
        }
        return super.dispatchTouchEvent(ev);
    }

    @SuppressWarnings("deprecation")
    private void applyImmersiveFullscreen() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            getWindow().getDecorView();
            WindowInsetsController controller = getWindow().getInsetsController();
            if (controller != null) {
                controller.setSystemBarsBehavior(
                        WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE);
                controller.hide(WindowInsets.Type.systemBars());
            }
        } else {
            getWindow().getDecorView().setSystemUiVisibility(
                    View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY
                            | View.SYSTEM_UI_FLAG_FULLSCREEN
                            | View.SYSTEM_UI_FLAG_HIDE_NAVIGATION
                            | View.SYSTEM_UI_FLAG_LAYOUT_STABLE
                            | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN
                            | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION);
        }
    }

    @SuppressLint("SetJavaScriptEnabled")
    private void configureWebViewSettings(WebSettings s) {
        s.setJavaScriptEnabled(true);
        s.setDomStorageEnabled(true);
        s.setMediaPlaybackRequiresUserGesture(false);
        s.setMixedContentMode(WebSettings.MIXED_CONTENT_ALWAYS_ALLOW);
        s.setCacheMode(WebSettings.LOAD_DEFAULT);
        s.setAllowFileAccess(false);
        s.setAllowContentAccess(false);
    }

    private static WebResourceResponse emptyNotFoundResponse() {
        return new WebResourceResponse(
                "text/plain",
                "UTF-8",
                404,
                "Not Found",
                Collections.<String, String>emptyMap(),
                new ByteArrayInputStream(new byte[0]));
    }

    private void pushStickyBatteryState() {
        if (bridge == null) return;
        try {
            Intent sticky = registerReceiver(null, new IntentFilter(Intent.ACTION_BATTERY_CHANGED));
            if (sticky != null) {
                bridge.pushBatteryToWebView(sticky);
            }
        } catch (Exception ignored) {
        }
    }

    @Override
    protected void onResume() {
        super.onResume();
        isResumed = true;
        boolean skipWake = suppressNextResumeWake;
        suppressNextResumeWake = false;
        if (!skipWake) {
            if (inStandbyBlackout || sleepScheduled) {
                cancelDisconnectSleep();
            }
            restoreScreenOffTimeout();
            getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
            if (bridge != null) {
                bridge.applySavedBrightness();
            }
        }
        applyImmersiveFullscreen();
        if (!inStandbyBlackout) {
            mainHandler.removeCallbacks(standbyPauseWebViewRunnable);
            resumeWebViewIfNeeded();
            if (bridge != null) {
                bridge.notifyVisibility(true);
            }
        }
        if (!batteryReceiverRegistered) {
            Intent sticky = registerLocalReceiver(batteryReceiver, new IntentFilter(Intent.ACTION_BATTERY_CHANGED));
            batteryReceiverRegistered = true;
            if (sticky != null && bridge != null) {
                bridge.pushBatteryToWebView(sticky);
            }
        }
        if (!wifiReceiverRegistered) {
            IntentFilter wifiFilter = new IntentFilter();
            wifiFilter.addAction(ConnectivityManager.CONNECTIVITY_ACTION);
            wifiFilter.addAction(WifiManager.WIFI_STATE_CHANGED_ACTION);
            wifiFilter.addAction(WifiManager.NETWORK_STATE_CHANGED_ACTION);
            registerLocalReceiver(wifiReceiver, wifiFilter);
            wifiReceiverRegistered = true;
        }
        if (bridge != null) {
            bridge.pushWifiStateToWebView();
            bridge.pushRemoteClientStateToWebView();
        }
        syncProximitySensor();
        syncLightSensor();
        if (lightRegistered && lightLastRawLux >= 0f && !inStandbyBlackout && bridge != null) {
            maybePushAmbientLuxToPc(lightLastRawLux, true);
        }
    }

    @Override
    protected void onPause() {
        isResumed = false;
        boolean interactive = isScreenInteractive();
        unregisterProximitySensor();
        unregisterLightSensor();
        if (bridge != null) {
            bridge.stopVoiceCommand();
        }
        if (!interactive) {
            mainHandler.removeCallbacks(disconnectSleepRunnable);
            sleepScheduled = false;
        }
        if (bridge != null) {
            bridge.notifyVisibilityImmediate(false);
        }
        if (batteryReceiverRegistered) {
            try {
                unregisterReceiver(batteryReceiver);
            } catch (Exception ignored) {
            }
            batteryReceiverRegistered = false;
        }
        if (wifiReceiverRegistered) {
            try {
                unregisterReceiver(wifiReceiver);
            } catch (Exception ignored) {
            }
            wifiReceiverRegistered = false;
        }
        mainHandler.removeCallbacks(standbyPauseWebViewRunnable);
        pauseWebViewIfNeeded();
        super.onPause();
    }

    @Override
    public void onWindowFocusChanged(boolean hasFocus) {
        super.onWindowFocusChanged(hasFocus);
        if (hasFocus) {
            applyImmersiveFullscreen();
        }
    }

    public void syncProximitySensor() {
        boolean shouldRegister = isResumed
                && !isFinishing()
                && !isDestroyed()
                && isScreenInteractive()
                && !inStandbyBlackout
                && bridge != null
                && bridge.isVoiceProximityEnabled()
                && sensorManager != null
                && proximitySensor != null;
        if (shouldRegister) {
            if (!proximityRegistered) {
                proxIsNear = false;
                proxNearStartMs = 0L;
                try {
                    proximityRegistered = sensorManager.registerListener(
                            this, proximitySensor, SensorManager.SENSOR_DELAY_UI);
                } catch (Exception ignored) {
                    proximityRegistered = false;
                }
            }
        } else {
            unregisterProximitySensor();
        }
    }

    private void unregisterProximitySensor() {
        if (proximityRegistered && sensorManager != null) {
            try {
                if (proximitySensor != null) {
                    sensorManager.unregisterListener(this, proximitySensor);
                } else {
                    sensorManager.unregisterListener(this);
                }
            } catch (Exception ignored) {
            }
        }
        proximityRegistered = false;
        proxIsNear = false;
        proxNearStartMs = 0L;
    }

    private static float luxToBrightness(float lux, float scale) {
        float clampedLux = Math.max(0f, Math.min(2000f, lux));
        float clampedScale = Math.max(0.25f, Math.min(1.40f, scale));
        double t = Math.log10(1.0 + clampedLux) / Math.log10(1501.0);
        if (t < 0.0) t = 0.0;
        if (t > 1.0) t = 1.0;
        float base = 0.03f + 0.82f * (float) Math.pow(t, 1.35);
        float out = base * clampedScale;
        return Math.max(0.03f, Math.min(1.0f, out));
    }

    public boolean hasLightSensor() {
        return lightSensor != null;
    }

    public float getLastAmbientLux() {
        return lightLastRawLux;
    }

    public float getCurrentAutoBrightness() {
        return lightCurrentApplied;
    }

    public void syncLightSensor() {
        boolean shouldRegister = isResumed
                && !isFinishing()
                && !isDestroyed()
                && isScreenInteractive()
                && !inStandbyBlackout
                && bridge != null
                && bridge.isAutoBrightnessEnabled()
                && sensorManager != null
                && lightSensor != null;
        if (shouldRegister) {
            if (!lightRegistered) {
                lightHasAppliedInitial = false;
                lightPendingDir = 0;
                mainHandler.removeCallbacks(lightConfirmRunnable);
                if (lightCurrentApplied >= 0f) {
                    setWindowBrightnessImmediate(lightCurrentApplied);
                }
                try {
                    lightRegistered = sensorManager.registerListener(
                            this, lightSensor, LIGHT_SENSOR_PERIOD_US);
                } catch (Exception ignored) {
                    lightRegistered = false;
                }
            }
        } else {
            unregisterLightSensor();
        }
    }

    public void stopAutoBrightnessForManual() {
        unregisterLightSensor();
    }

    public void onAutoCurveScaleChanged(float scale) {
        mainHandler.removeCallbacks(lightConfirmRunnable);
        mainHandler.removeCallbacks(lightRampRunnable);
        lightPendingDir = 0;
        if (isResumed
                && !isFinishing()
                && !isDestroyed()
                && !inStandbyBlackout
                && bridge != null
                && bridge.isAutoBrightnessEnabled()) {
            if (lightLastRawLux >= 0f) {
                lightHasAppliedInitial = true;
                float target = luxToBrightness(lightLastRawLux, scale);
                animateWindowBrightness(target, true);
            }
            syncLightSensor();
        }
    }

    private void unregisterLightSensor() {
        mainHandler.removeCallbacks(lightConfirmRunnable);
        mainHandler.removeCallbacks(lightRampRunnable);
        mainHandler.removeCallbacks(luxFlushRunnable);
        mainHandler.removeCallbacks(luxHeartbeatRunnable);
        luxFlushScheduled = false;
        lightPendingDir = 0;
        if (lightRegistered && sensorManager != null) {
            try {
                if (lightSensor != null) {
                    sensorManager.unregisterListener(this, lightSensor);
                }
            } catch (Exception ignored) {
            }
        }
        lightRegistered = false;
    }

    private void setWindowBrightnessImmediate(float level) {
        if (isFinishing() || isDestroyed() || inStandbyBlackout) return;
        try {
            WindowManager.LayoutParams lp = getWindow().getAttributes();
            lp.screenBrightness = Math.max(0.03f, Math.min(1.0f, level));
            getWindow().setAttributes(lp);
        } catch (Exception ignored) {
        }
    }

    private void animateWindowBrightness(float target, boolean immediate) {
        mainHandler.removeCallbacks(lightRampRunnable);
        float clamped = Math.max(0.03f, Math.min(1.0f, target));
        if (immediate || lightCurrentApplied < 0f || Math.abs(clamped - lightCurrentApplied) < 0.01f) {
            setWindowBrightnessImmediate(clamped);
            lightCurrentApplied = clamped;
            return;
        }
        lightRampStart = lightCurrentApplied;
        lightRampEnd = clamped;
        float delta = Math.abs(clamped - lightCurrentApplied);
        lightRampDurationMs = Math.max(
                LIGHT_RAMP_MIN_DURATION_MS,
                Math.min(LIGHT_RAMP_MAX_DURATION_MS, (long) (delta * LIGHT_RAMP_MS_PER_UNIT)));
        lightRampStartMs = SystemClock.elapsedRealtime();
        mainHandler.post(lightRampRunnable);
    }

    public void onPcOnlineChanged(boolean online) {
        if (online) {
            if (isResumed && !isFinishing() && !isDestroyed() && !inStandbyBlackout
                    && lightRegistered && lightLastRawLux >= 0f && bridge != null) {
                maybePushAmbientLuxToPc(lightLastRawLux, true);
            }
        } else {
            mainHandler.removeCallbacks(luxFlushRunnable);
            mainHandler.removeCallbacks(luxHeartbeatRunnable);
            luxFlushScheduled = false;
        }
    }

    private void maybePushAmbientLuxToPc(float lux, boolean force) {
        if (bridge == null || !bridge.isPcOnline() || lux < 0f || Float.isNaN(lux) || Float.isInfinite(lux)) {
            return;
        }
        long now = SystemClock.elapsedRealtime();
        boolean shouldSend = force || lastLuxPushMs == 0L || lastPushedLux < 0f;
        long elapsed = now - lastLuxPushMs;
        float absDelta = (lastPushedLux >= 0f) ? Math.abs(lux - lastPushedLux) : 0f;
        float relDelta = (lastPushedLux >= 0f) ? (absDelta / Math.max(1f, lastPushedLux)) : 0f;
        if (!shouldSend) {
            if (elapsed >= LUX_PUSH_HEARTBEAT_MS) {
                shouldSend = true;
            } else if (elapsed >= LUX_PUSH_MIN_INTERVAL_MS) {
                if (absDelta >= LUX_PUSH_MIN_ABS_CHANGE || relDelta >= LUX_PUSH_MIN_REL_CHANGE) {
                    shouldSend = true;
                }
            }
        }
        if (shouldSend) {
            mainHandler.removeCallbacks(luxFlushRunnable);
            luxFlushScheduled = false;
            lastPushedLux = lux;
            lastLuxPushMs = now;
            bridge.pushAmbientLuxToPc(lux);
            mainHandler.removeCallbacks(luxHeartbeatRunnable);
            mainHandler.postDelayed(luxHeartbeatRunnable, LUX_PUSH_HEARTBEAT_MS);
        } else if ((absDelta >= 1.0f || relDelta >= 0.05f) && !luxFlushScheduled) {
            long delayMs = Math.max(50L, LUX_PUSH_MIN_INTERVAL_MS - elapsed);
            luxFlushScheduled = true;
            mainHandler.removeCallbacks(luxFlushRunnable);
            mainHandler.postDelayed(luxFlushRunnable, delayMs);
        }
    }

    private void handleLightEvent(SensorEvent event) {
        if (event.values == null || event.values.length == 0) return;
        float lux = event.values[0];
        if (lux < 0f || Float.isNaN(lux) || Float.isInfinite(lux)) return;
        if (inStandbyBlackout || !isResumed || bridge == null || !bridge.isAutoBrightnessEnabled()) {
            return;
        }
        long now = SystemClock.elapsedRealtime();
        lightLastRawLux = lux;
        maybePushAmbientLuxToPc(lux, false);
        float scale = bridge.getAutoBrightnessScale();
        float target = luxToBrightness(lux, scale);
        if (!lightHasAppliedInitial) {
            lightHasAppliedInitial = true;
            mainHandler.removeCallbacks(lightConfirmRunnable);
            lightPendingDir = 0;
            animateWindowBrightness(target, true);
            return;
        }

        float hyst = Math.max(0.012f, 0.02f * scale);
        if (Math.abs(target - lightCurrentApplied) < hyst) {
            mainHandler.removeCallbacks(lightConfirmRunnable);
            lightPendingDir = 0;
            return;
        }

        int dir = (target > lightCurrentApplied) ? 1 : -1;
        long delay = (dir > 0) ? LIGHT_BRIGHTEN_DELAY_MS : LIGHT_DIM_DELAY_MS;
        long touchRemain = 0L;
        if (dir < 0 && lastUserTouchMs > 0L) {
            long sinceTouch = now - lastUserTouchMs;
            if (sinceTouch < LIGHT_TOUCH_DIM_HOLDOFF_MS) {
                touchRemain = LIGHT_TOUCH_DIM_HOLDOFF_MS - sinceTouch + 250L;
            }
        }
        long effectiveDelay = Math.max(delay, touchRemain);
        if (dir != lightPendingDir) {
            lightPendingDir = dir;
            lightPendingSinceMs = now;
            mainHandler.removeCallbacks(lightConfirmRunnable);
            mainHandler.postDelayed(lightConfirmRunnable, effectiveDelay);
        } else {
            if ((now - lightPendingSinceMs) >= delay && touchRemain == 0L) {
                mainHandler.removeCallbacks(lightConfirmRunnable);
                lightPendingDir = 0;
                animateWindowBrightness(target, false);
            }
        }
    }

    @Override
    public void onSensorChanged(SensorEvent event) {
        if (event == null || event.sensor == null) {
            return;
        }
        int type = event.sensor.getType();
        if (type == Sensor.TYPE_LIGHT) {
            handleLightEvent(event);
            return;
        }
        if (type != Sensor.TYPE_PROXIMITY) {
            return;
        }
        if (event.values == null || event.values.length == 0) {
            return;
        }
        float dist = event.values[0];
        float maxRange = event.sensor.getMaximumRange();
        boolean near;
        if (maxRange > 0f) {
            near = dist < Math.min(maxRange, 3.0f);
        } else {
            near = (dist == 0f);
        }

        long now = SystemClock.elapsedRealtime();
        if (near) {
            if (!proxIsNear) {
                proxIsNear = true;
                proxNearStartMs = now;
            }
            return;
        }

        if (proxIsNear) {
            long elapsed = now - proxNearStartMs;
            proxIsNear = false;
            proxNearStartMs = 0L;
            if (elapsed >= PROX_MIN_WAVE_MS
                    && elapsed <= PROX_MAX_WAVE_MS
                    && (now - proxLastTriggerMs) >= PROX_COOLDOWN_MS
                    && !inStandbyBlackout
                    && bridge != null
                    && !bridge.isVoiceListening()) {
                proxLastTriggerMs = now;
                bridge.startVoiceCommand("proximity");
            }
        }
    }

    @Override
    public void onAccuracyChanged(Sensor sensor, int accuracy) {
        // No-op
    }

    public void requestRecordAudioPermission(final String pendingSource) {
        final String src = (pendingSource != null && !pendingSource.trim().isEmpty())
                ? pendingSource.trim()
                : "manual";
        pendingVoiceSource = src;
        runOnUiThread(new Runnable() {
            @Override
            public void run() {
                if (isFinishing() || isDestroyed()) return;
                if (checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED) {
                    if (bridge != null) {
                        if ("phonemic".equals(src)) {
                            bridge.startPhoneMic();
                        } else {
                            bridge.startVoiceCommand(src);
                        }
                    }
                } else {
                    try {
                        requestPermissions(new String[]{Manifest.permission.RECORD_AUDIO}, REQ_RECORD_AUDIO);
                    } catch (Exception ignored) {
                        if (bridge != null) {
                            if ("phonemic".equals(src)) {
                                bridge.notifyPhoneMicError("Permiso de micrófono denegado");
                            } else {
                                bridge.notifyVoiceError("Permiso de micrófono denegado", src);
                            }
                        }
                    }
                }
            }
        });
    }

    @Override
    public void onRequestPermissionsResult(int requestCode, String[] permissions, int[] grantResults) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode == REQ_RECORD_AUDIO) {
            boolean granted = grantResults != null
                    && grantResults.length > 0
                    && grantResults[0] == PackageManager.PERMISSION_GRANTED;
            if (granted) {
                if (bridge != null) {
                    if ("phonemic".equals(pendingVoiceSource)) {
                        bridge.startPhoneMic();
                    } else {
                        bridge.startVoiceCommand(pendingVoiceSource);
                    }
                }
            } else {
                if (bridge != null) {
                    if ("phonemic".equals(pendingVoiceSource)) {
                        bridge.notifyPhoneMicError("Permiso de micrófono denegado");
                    } else {
                        bridge.notifyVoiceError("Permiso de micrófono denegado", pendingVoiceSource);
                    }
                }
            }
        }
    }

    @Override
    protected void onDestroy() {
        unregisterProximitySensor();
        unregisterLightSensor();
        mainHandler.removeCallbacksAndMessages(null);
        restoreScreenOffTimeout();
        synchronized (wakeLockGuard) {
            if (wakeLock != null) {
                if (wakeLock.isHeld()) {
                    try { wakeLock.release(); } catch (Exception ignored) {}
                }
                wakeLock = null;
            }
        }
        if (batteryReceiverRegistered) {
            try {
                unregisterReceiver(batteryReceiver);
            } catch (Exception ignored) {
            }
            batteryReceiverRegistered = false;
        }
        if (wifiReceiverRegistered) {
            try {
                unregisterReceiver(wifiReceiver);
            } catch (Exception ignored) {
            }
            wifiReceiverRegistered = false;
        }
        if (powerReceiverRegistered) {
            try {
                unregisterReceiver(powerReceiver);
            } catch (Exception ignored) {
            }
            powerReceiverRegistered = false;
        }
        if (bridge != null) {
            bridge.stopVoiceCommand();
            bridge.shutdown();
        }
        if (webView != null) {
            webView.stopLoading();
            webView.removeJavascriptInterface("MandoNative");
            webView.setWebViewClient(null);
            webView.loadUrl("about:blank");
            ViewGroup parent = (ViewGroup) webView.getParent();
            if (parent != null) {
                parent.removeView(webView);
            }
            webView.destroy();
            webView = null;
        }
        super.onDestroy();
    }
}
