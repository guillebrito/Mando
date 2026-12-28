package com.guillebrito.pcmonitor;

import android.Manifest;
import android.app.Activity;
import android.app.AlarmManager;
import android.app.PendingIntent;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.content.SharedPreferences;
import android.content.pm.PackageManager;
import android.hardware.ConsumerIrManager;
import android.hardware.camera2.CameraCharacteristics;
import android.hardware.camera2.CameraManager;
import android.net.ConnectivityManager;
import android.net.LinkProperties;
import android.net.Network;
import android.net.RouteInfo;
import android.os.BatteryManager;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.PowerManager;
import android.os.SystemClock;
import android.os.VibrationAttributes;
import android.os.VibrationEffect;
import android.os.Vibrator;
import android.os.VibratorManager;
import android.speech.RecognitionListener;
import android.speech.RecognizerIntent;
import android.speech.SpeechRecognizer;
import android.view.WindowManager;
import android.webkit.JavascriptInterface;
import android.webkit.WebView;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.Inet4Address;
import java.net.InetAddress;
import java.net.NetworkInterface;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Collections;
import java.util.Comparator;
import java.util.Enumeration;
import java.util.HashSet;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Locale;
import java.util.Set;
import java.util.concurrent.Callable;
import java.util.concurrent.CompletionService;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.ExecutorCompletionService;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;
import java.util.concurrent.LinkedBlockingQueue;
import java.util.concurrent.RejectedExecutionException;
import java.util.concurrent.ThreadPoolExecutor;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicBoolean;
import java.util.concurrent.atomic.AtomicInteger;
import java.util.zip.GZIPInputStream;

/**
 * JavascriptInterface exposed to WebView as window.PCMonitorNative.
 */
public class PCMonitorBridge {

    static final String PREFS_NAME = "pcmonitor_prefs";
    private static final String KEY_SERVER_URL = "server_url";
    private static final String KEY_BRIGHTNESS = "screen_brightness";
    private static final String KEY_AUTO_BRIGHT_SCALE = "auto_brightness_scale";
    private static final String KEY_DISCONNECT_SLEEP = "disconnect_sleep_sec";
    private static final String KEY_TV_AUTO_OFF_PENDING_WAKE = "tv_auto_off_pending_wake";
    private static final String KEY_TV_SUPPRESS_OFF = "tv_suppress_off_until_reconnect";
    private static final String KEY_VOICE_PROXIMITY = "voice_proximity_enabled";
    private static final String KEY_VOICE_DOUBLE_TAP = "voice_doubletap_enabled";
    static final String KEY_AC_TIMER_TRIGGER = "ac_timer_trigger_ms";
    static final String KEY_AC_TIMER_ACTION = "ac_timer_action";
    static final String KEY_AC_TIMER_MODE = "ac_timer_mode";
    static final String KEY_AC_TIMER_TEMP = "ac_timer_temp";
    static final String KEY_AC_TIMER_FAN = "ac_timer_fan";
    static final String KEY_AC_TIMER_SWING = "ac_timer_swing";
    static final String KEY_AC_TIMER_TURBO = "ac_timer_turbo";
    static final String KEY_AC_TIMER_LIGHT = "ac_timer_light";
    static final String KEY_AC_TIMER_XFAN = "ac_timer_xfan";
    static final String KEY_AC_TIMERS_JSON = "ac_timers_json";
    static final String EXTRA_TIMER_ID = "ac_timer_id";
    static final int MAX_AC_TIMERS = 6;
    private static final long AC_TIMER_PRUNE_GRACE_MS = 20000L;
    static final int AC_TIMER_REQ_CODE_MIN = 4100;
    static final int AC_TIMER_REQ_CODE_MAX = 4199;
    static final Object acTimersLock = new Object();
    static final String KEY_AC_LAST_POWER = "ac_last_power";
    static final String KEY_AC_LAST_MODE = "ac_last_mode";
    static final String KEY_AC_LAST_TEMP = "ac_last_temp";
    static final String KEY_AC_LAST_FAN = "ac_last_fan";
    static final String KEY_AC_LAST_SWING = "ac_last_swing";
    static final String KEY_AC_LAST_TURBO = "ac_last_turbo";
    static final String KEY_AC_LAST_LIGHT = "ac_last_light";
    static final String KEY_AC_LAST_XFAN = "ac_last_xfan";
    private static final int AC_TIMER_REQ_CODE = 4071;
    private static final String DEFAULT_SERVER_URL = "http://127.0.0.1:8080";
    private static final String USER_AGENT = "PCMonitor-Android/1.0";
    private static final int MAX_RESPONSE_BYTES = 10 * 1024 * 1024;

    private static final long[] PATTERN_LOW20 = new long[]{0, 260, 120, 260, 120, 360};
    private static final long[] PATTERN_CRITICAL10 = new long[]{0, 400, 100, 400, 100, 500, 120, 500};
    private static final long[] PATTERN_GOAL = new long[]{0, 90, 40, 120, 40, 160};
    private static final long[] PATTERN_CHAMPION = new long[]{0, 120, 60, 120, 60, 260, 80, 320};
    private static final long[] PATTERN_DEFAULT = new long[]{0, 100};

    private static final long[] PATTERN_SPECIAL_GOAL = new long[]{0, 440};
    private static final int[]  AMPS_SPECIAL_GOAL    = new int[]{0, 255};
    private static final long[] PATTERN_SPECIAL_YELLOW = new long[]{0, 85};
    private static final int[]  AMPS_SPECIAL_YELLOW    = new int[]{0, 90};
    private static final long[] PATTERN_SPECIAL_RED = new long[]{0, 90, 90, 90};
    private static final int[]  AMPS_SPECIAL_RED    = new int[]{0, 90, 0, 90};
    private static final long[] PATTERN_SPECIAL_FINAL = new long[]{0, 420, 140, 460};
    private static final int[]  AMPS_SPECIAL_FINAL    = new int[]{0, 255, 0, 255};
    private static final long[] PATTERN_SPECIAL_KICKOFF = new long[]{0, 75};
    private static final int[]  AMPS_SPECIAL_KICKOFF    = new int[]{0, 85};
    private static final long[] PATTERN_VOICE_SOFT      = new long[]{0, 45};
    private static final int[]  AMPS_VOICE_SOFT         = new int[]{0, 110};

    private final Activity activity;
    private final Object torchLock = new Object();
    static final Object irTransmitLock = new Object();
    private final Context appContext;
    private final WebView webView;
    private final SharedPreferences prefs;
    private final ThreadPoolExecutor httpPool;
    private final AtomicBoolean luxPushInFlight = new AtomicBoolean(false);
    private final ExecutorService discoverPool = Executors.newSingleThreadExecutor();
    private final ExecutorService irPool = Executors.newSingleThreadExecutor();
    private final AtomicInteger irBurstGen = new AtomicInteger(0);
    private final Object irAutoLock = new Object();
    private String lastAutoIrAction = "";
    private long lastAutoIrElapsedMs = 0L;
    private final Handler mainHandler = new Handler(Looper.getMainLooper());
    private SpeechRecognizer speechRecognizer;
    private PhoneMicStreamer phoneMicStreamer;
    private volatile boolean voiceListening = false;
    private volatile Runnable pendingVoiceStartRunnable = null;
    private volatile String activeVoiceSource = "";
    private volatile boolean resumePhoneMicAfterVoice = false;
    private volatile boolean suppressNextPhoneMicToast = false;
    private final Runnable resumePhoneMicRunnable = new Runnable() {
        @Override
        public void run() {
            if (destroyed || voiceListening || !resumePhoneMicAfterVoice) return;
            resumePhoneMicAfterVoice = false;
            suppressNextPhoneMicToast = true;
            startPhoneMic();
        }
    };

    private void scheduleResumePhoneMicIfNeeded() {
        if (destroyed || !resumePhoneMicAfterVoice) return;
        mainHandler.removeCallbacks(resumePhoneMicRunnable);
        mainHandler.postDelayed(resumePhoneMicRunnable, 300L);
    }
    private volatile boolean destroyed = false;
    private volatile boolean flashlightOn = false;
    private static boolean tvIrToggle = false;
    private CameraManager cameraManager;
    private volatile String torchCameraId;
    private boolean torchCallbackRegistered = false;
    private final CameraManager.TorchCallback torchCallback = new CameraManager.TorchCallback() {
        @Override
        public void onTorchModeChanged(String cameraId, boolean enabled) {
            if (torchCameraId != null && torchCameraId.equals(cameraId)) {
                flashlightOn = enabled;
            }
        }

        @Override
        public void onTorchModeUnavailable(String cameraId) {
            if (torchCameraId != null && torchCameraId.equals(cameraId)) {
                flashlightOn = false;
            }
        }
    };

    public PCMonitorBridge(Activity activity, WebView webView) {
        this.activity = activity;
        this.appContext = activity.getApplicationContext();
        this.webView = webView;
        this.prefs = appContext.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE);
        this.httpPool = new ThreadPoolExecutor(
                4, 4, 25L, TimeUnit.SECONDS, new LinkedBlockingQueue<Runnable>());
        this.httpPool.allowCoreThreadTimeOut(true);
        this.phoneMicStreamer = new PhoneMicStreamer(new PhoneMicStreamer.Listener() {
            @Override
            public void onState(String state, String message) {
                if ("streaming".equals(state) && suppressNextPhoneMicToast) {
                    suppressNextPhoneMicToast = false;
                    emitPhoneMicEvent(state, "resumed");
                    return;
                }
                if ("error".equals(state) || "stopped".equals(state)) {
                    suppressNextPhoneMicToast = false;
                }
                emitPhoneMicEvent(state, message);
            }
        });
        try {
            this.cameraManager = (CameraManager) appContext.getSystemService(Context.CAMERA_SERVICE);
            if (this.cameraManager != null) {
                this.torchCameraId = resolveTorchCameraId(this.cameraManager);
                this.cameraManager.registerTorchCallback(torchCallback, this.mainHandler);
                this.torchCallbackRegistered = true;
            }
        } catch (Exception ignored) {
        }
    }

    public void shutdown() {
        destroyed = true;
        cancelPendingVoiceStart();
        stopPhoneMic();
        voiceListening = false;
        mainHandler.removeCallbacksAndMessages(null);
        if (Looper.myLooper() == Looper.getMainLooper()) {
            destroySpeechRecognizerInternal();
        } else {
            mainHandler.post(new Runnable() {
                @Override
                public void run() {
                    destroySpeechRecognizerInternal();
                }
            });
        }
        if (torchCallbackRegistered && cameraManager != null) {
            try {
                cameraManager.unregisterTorchCallback(torchCallback);
            } catch (Exception ignored) {
            }
            torchCallbackRegistered = false;
        }
        httpPool.shutdownNow();
        discoverPool.shutdownNow();
        irBurstGen.incrementAndGet();
        irPool.shutdownNow();
    }

    @JavascriptInterface
    public String getBatteryJson() {
        try {
            IntentFilter filter = new IntentFilter(Intent.ACTION_BATTERY_CHANGED);
            Intent statusIntent = appContext.registerReceiver(null, filter);
            return buildBatteryJson(statusIntent);
        } catch (Exception e) {
            return "{\"pct\":-1,\"charging\":false}";
        }
    }

    @JavascriptInterface
    public String getBatteryDetailsJson() {
        try {
            IntentFilter filter = new IntentFilter(Intent.ACTION_BATTERY_CHANGED);
            Intent statusIntent = appContext.registerReceiver(null, filter);
            return buildBatteryDetailsJson(statusIntent);
        } catch (Exception e) {
            return emptyBatteryDetailsJson();
        }
    }

    private static String emptyBatteryDetailsJson() {
        return "{\"pct\":-1,\"charging\":false,\"status\":\"unknown\",\"source\":\"none\","
                + "\"health\":\"unknown\",\"tempC\":null,\"voltageMv\":-1,\"currentMa\":null,"
                + "\"chargeCounterMah\":-1,\"chargeTimeMin\":-1,\"tech\":\"\"}";
    }

    private String buildBatteryDetailsJson(Intent batteryIntent) {
        if (batteryIntent == null) {
            return emptyBatteryDetailsJson();
        }
        int pct = extractBatteryPct(batteryIntent);
        boolean charging = isBatteryCharging(batteryIntent);

        int rawStatus = batteryIntent.getIntExtra(BatteryManager.EXTRA_STATUS, -1);
        String statusStr;
        switch (rawStatus) {
            case BatteryManager.BATTERY_STATUS_CHARGING:
                statusStr = "charging";
                break;
            case BatteryManager.BATTERY_STATUS_FULL:
                statusStr = "full";
                break;
            case BatteryManager.BATTERY_STATUS_DISCHARGING:
                statusStr = "discharging";
                break;
            case BatteryManager.BATTERY_STATUS_NOT_CHARGING:
                statusStr = "not_charging";
                break;
            default:
                statusStr = "unknown";
                break;
        }

        int rawPlugged = batteryIntent.getIntExtra(BatteryManager.EXTRA_PLUGGED, 0);
        String sourceStr;
        switch (rawPlugged) {
            case BatteryManager.BATTERY_PLUGGED_AC:
                sourceStr = "ac";
                break;
            case BatteryManager.BATTERY_PLUGGED_USB:
                sourceStr = "usb";
                break;
            case BatteryManager.BATTERY_PLUGGED_WIRELESS:
                sourceStr = "wireless";
                break;
            default:
                sourceStr = "none";
                break;
        }

        int rawHealth = batteryIntent.getIntExtra(BatteryManager.EXTRA_HEALTH, BatteryManager.BATTERY_HEALTH_UNKNOWN);
        String healthStr;
        switch (rawHealth) {
            case BatteryManager.BATTERY_HEALTH_GOOD:
                healthStr = "good";
                break;
            case BatteryManager.BATTERY_HEALTH_OVERHEAT:
                healthStr = "overheat";
                break;
            case BatteryManager.BATTERY_HEALTH_DEAD:
                healthStr = "dead";
                break;
            case BatteryManager.BATTERY_HEALTH_OVER_VOLTAGE:
                healthStr = "over_voltage";
                break;
            case BatteryManager.BATTERY_HEALTH_COLD:
                healthStr = "cold";
                break;
            case BatteryManager.BATTERY_HEALTH_UNSPECIFIED_FAILURE:
                healthStr = "failure";
                break;
            default:
                healthStr = "unknown";
                break;
        }

        int rawTemp = batteryIntent.getIntExtra(BatteryManager.EXTRA_TEMPERATURE, Integer.MIN_VALUE);
        String tempJson = "null";
        if (rawTemp != Integer.MIN_VALUE && rawTemp > -500 && rawTemp < 1500) {
            tempJson = String.format(Locale.US, "%.1f", rawTemp / 10.0);
        }

        int rawVolt = batteryIntent.getIntExtra(BatteryManager.EXTRA_VOLTAGE, -1);
        int voltageMv = -1;
        if (rawVolt > 0 && rawVolt < 100) {
            voltageMv = rawVolt * 1000;
        } else if (rawVolt > 0) {
            voltageMv = rawVolt;
        }

        String tech = batteryIntent.getStringExtra(BatteryManager.EXTRA_TECHNOLOGY);
        if (tech == null) tech = "";

        String currentMaJson = "null";
        int chargeCounterMah = -1;
        int chargeTimeMin = -1;
        try {
            BatteryManager bm = (BatteryManager) appContext.getSystemService(Context.BATTERY_SERVICE);
            if (bm != null) {
                int rawUa = bm.getIntProperty(BatteryManager.BATTERY_PROPERTY_CURRENT_NOW);
                if (rawUa == Integer.MIN_VALUE) {
                    rawUa = bm.getIntProperty(BatteryManager.BATTERY_PROPERTY_CURRENT_AVERAGE);
                }
                if (rawUa != Integer.MIN_VALUE) {
                    int ma = (int) Math.round(rawUa / 1000.0);
                    if ("charging".equals(statusStr) && ma < 0) {
                        ma = -ma;
                    } else if ("discharging".equals(statusStr) && ma > 0) {
                        ma = -ma;
                    }
                    currentMaJson = String.valueOf(ma);
                }

                int cc = bm.getIntProperty(BatteryManager.BATTERY_PROPERTY_CHARGE_COUNTER);
                if (cc > 0 && cc != Integer.MIN_VALUE) {
                    chargeCounterMah = (int) Math.round(cc / 1000.0);
                }

                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P && "charging".equals(statusStr)) {
                    long remMs = bm.computeChargeTimeRemaining();
                    if (remMs > 0L) {
                        chargeTimeMin = (int) Math.max(1L, Math.round(remMs / 60000.0));
                    }
                }
            }
        } catch (Exception ignored) {
        }

        return "{\"pct\":" + pct
                + ",\"charging\":" + charging
                + ",\"status\":" + jsonEscape(statusStr)
                + ",\"source\":" + jsonEscape(sourceStr)
                + ",\"health\":" + jsonEscape(healthStr)
                + ",\"tempC\":" + tempJson
                + ",\"voltageMv\":" + voltageMv
                + ",\"currentMa\":" + currentMaJson
                + ",\"chargeCounterMah\":" + chargeCounterMah
                + ",\"chargeTimeMin\":" + chargeTimeMin
                + ",\"tech\":" + jsonEscape(tech)
                + "}";
    }

    public static String buildBatteryJson(Intent batteryIntent) {
        if (batteryIntent == null) {
            return "{\"pct\":-1,\"charging\":false}";
        }
        int pct = extractBatteryPct(batteryIntent);
        boolean charging = isBatteryCharging(batteryIntent);
        return "{\"pct\":" + pct + ",\"charging\":" + charging + "}";
    }

    public static int extractBatteryPct(Intent batteryIntent) {
        if (batteryIntent == null) return -1;
        int level = batteryIntent.getIntExtra(BatteryManager.EXTRA_LEVEL, -1);
        int scale = batteryIntent.getIntExtra(BatteryManager.EXTRA_SCALE, -1);
        if (level < 0 || scale <= 0) return -1;
        int pct = (int) Math.round((level * 100.0) / scale);
        return Math.max(0, Math.min(100, pct));
    }

    public static boolean isBatteryCharging(Intent batteryIntent) {
        if (batteryIntent == null) return false;
        int status = batteryIntent.getIntExtra(BatteryManager.EXTRA_STATUS, -1);
        int plugged = batteryIntent.getIntExtra(BatteryManager.EXTRA_PLUGGED, 0);
        return status == BatteryManager.BATTERY_STATUS_CHARGING
                || status == BatteryManager.BATTERY_STATUS_FULL
                || plugged > 0;
    }

    @JavascriptInterface
    public void vibrate(String level) {
        try {
            Vibrator vibrator = getVibrator();
            if (vibrator == null || !vibrator.hasVibrator()) return;

            long[] pattern = selectVibrationPattern(level);
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                VibrationEffect effect;
                int[] amps = selectVibrationAmplitudes(level);
                if (amps != null && amps.length == pattern.length && vibrator.hasAmplitudeControl()) {
                    effect = VibrationEffect.createWaveform(pattern, amps, -1);
                } else {
                    effect = VibrationEffect.createWaveform(pattern, -1);
                }
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                    VibrationAttributes attrs = new VibrationAttributes.Builder()
                            .setUsage(VibrationAttributes.USAGE_NOTIFICATION)
                            .build();
                    vibrator.vibrate(effect, attrs);
                } else {
                    vibrator.vibrate(effect);
                }
            } else {
                vibrateLegacy(vibrator, pattern);
            }
        } catch (Exception ignored) {
        }
    }

    static void vibrateWidgetTapStatic(Context context) {
        if (context == null) return;
        try {
            Context appCtx = context.getApplicationContext();
            if (appCtx == null) appCtx = context;
            Vibrator vibrator = getVibratorStatic(appCtx);
            if (vibrator == null || !vibrator.hasVibrator()) return;
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                int amp = vibrator.hasAmplitudeControl() ? 90 : VibrationEffect.DEFAULT_AMPLITUDE;
                VibrationEffect effect = VibrationEffect.createOneShot(20L, amp);
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                    VibrationAttributes attrs = new VibrationAttributes.Builder()
                            .setUsage(VibrationAttributes.USAGE_TOUCH)
                            .build();
                    vibrator.vibrate(effect, attrs);
                } else {
                    vibrator.vibrate(effect);
                }
            } else {
                vibrateOneShotLegacy(vibrator, 20L);
            }
        } catch (Exception ignored) {
        }
    }

    @SuppressWarnings("deprecation")
    private static Vibrator getVibratorStatic(Context context) {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
            VibratorManager vm = (VibratorManager) context.getSystemService(Context.VIBRATOR_MANAGER_SERVICE);
            return vm != null ? vm.getDefaultVibrator() : null;
        }
        return (Vibrator) context.getSystemService(Context.VIBRATOR_SERVICE);
    }

    private Vibrator getVibrator() {
        return getVibratorStatic(appContext);
    }

    @SuppressWarnings("deprecation")
    private static void vibrateOneShotLegacy(Vibrator vibrator, long ms) {
        vibrator.vibrate(ms);
    }

    @SuppressWarnings("deprecation")
    private void vibrateLegacy(Vibrator vibrator, long[] pattern) {
        vibrator.vibrate(pattern, -1);
    }

    private long[] selectVibrationPattern(String level) {
        if ("low20".equals(level)) return PATTERN_LOW20;
        if ("critical10".equals(level)) return PATTERN_CRITICAL10;
        if ("goal".equals(level)) return PATTERN_GOAL;
        if ("champion".equals(level)) return PATTERN_CHAMPION;
        if ("special_goal".equals(level)) return PATTERN_SPECIAL_GOAL;
        if ("special_yellow".equals(level)) return PATTERN_SPECIAL_YELLOW;
        if ("special_red".equals(level)) return PATTERN_SPECIAL_RED;
        if ("special_final".equals(level)) return PATTERN_SPECIAL_FINAL;
        if ("special_kickoff".equals(level)) return PATTERN_SPECIAL_KICKOFF;
        if ("voice_soft".equals(level)) return PATTERN_VOICE_SOFT;
        return PATTERN_DEFAULT;
    }

    private int[] selectVibrationAmplitudes(String level) {
        if ("special_goal".equals(level)) return AMPS_SPECIAL_GOAL;
        if ("special_yellow".equals(level)) return AMPS_SPECIAL_YELLOW;
        if ("special_red".equals(level)) return AMPS_SPECIAL_RED;
        if ("special_final".equals(level)) return AMPS_SPECIAL_FINAL;
        if ("special_kickoff".equals(level)) return AMPS_SPECIAL_KICKOFF;
        if ("voice_soft".equals(level)) return AMPS_VOICE_SOFT;
        return null;
    }

    static String getSavedServerUrlStatic(Context context) {
        if (context == null) return DEFAULT_SERVER_URL;
        try {
            Context appCtx = context.getApplicationContext();
            if (appCtx == null) appCtx = context;
            SharedPreferences sp = appCtx.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE);
            String saved = sp.getString(KEY_SERVER_URL, null);
            if (saved == null || saved.trim().isEmpty()) {
                return DEFAULT_SERVER_URL;
            }
            return normalizeServerUrl(saved);
        } catch (Exception ignored) {
            return DEFAULT_SERVER_URL;
        }
    }

    @JavascriptInterface
    public String getServerUrl() {
        String saved = prefs.getString(KEY_SERVER_URL, null);
        if (saved == null || saved.trim().isEmpty()) {
            return DEFAULT_SERVER_URL;
        }
        return normalizeServerUrl(saved);
    }

    @JavascriptInterface
    public boolean hasSavedServerUrl() {
        String saved = prefs.getString(KEY_SERVER_URL, null);
        return saved != null && !saved.trim().isEmpty();
    }

    @JavascriptInterface
    public void setServerUrl(String url) {
        String normalized = normalizeServerUrl(url);
        prefs.edit().putString(KEY_SERVER_URL, normalized).apply();
    }

    public static String normalizeServerUrl(String raw) {
        if (raw == null) return "";
        String s = raw.trim();
        if (s.isEmpty()) return "";
        if (!s.startsWith("http://") && !s.startsWith("https://")) {
            s = "http://" + s;
        }
        while (s.endsWith("/")) {
            s = s.substring(0, s.length() - 1);
        }
        int schemeIdx = s.indexOf("://");
        String afterScheme = schemeIdx >= 0 ? s.substring(schemeIdx + 3) : s;
        if (!afterScheme.contains(":") && !afterScheme.contains("/")) {
            s = s + ":8080";
        }
        return s;
    }

    @JavascriptInterface
    public float getScreenBrightness() {
        return prefs.getFloat(KEY_BRIGHTNESS, -1.0f);
    }

    @JavascriptInterface
    public float getAutoBrightnessScale() {
        float raw = prefs.getFloat(KEY_AUTO_BRIGHT_SCALE, 1.0f);
        if (Float.isNaN(raw) || Float.isInfinite(raw)) return 1.0f;
        return Math.max(0.25f, Math.min(1.40f, raw));
    }

    @JavascriptInterface
    public void setAutoBrightnessScale(final float scale) {
        final float clamped = (Float.isNaN(scale) || Float.isInfinite(scale))
                ? 1.0f
                : Math.max(0.25f, Math.min(1.40f, scale));
        prefs.edit().putFloat(KEY_AUTO_BRIGHT_SCALE, clamped).apply();
        if (destroyed || activity == null) return;
        activity.runOnUiThread(new Runnable() {
            @Override
            public void run() {
                if (destroyed || activity.isFinishing()) return;
                if (activity instanceof MainActivity) {
                    ((MainActivity) activity).onAutoCurveScaleChanged(clamped);
                }
            }
        });
    }

    public boolean isAutoBrightnessEnabled() {
        return getScreenBrightness() < 0f;
    }

    @JavascriptInterface
    public String getAutoBrightnessStatus() {
        boolean auto = isAutoBrightnessEnabled();
        boolean hasSensor = false;
        float lux = -1f;
        float bri = -1f;
        float scale = getAutoBrightnessScale();
        if (activity instanceof MainActivity) {
            MainActivity ma = (MainActivity) activity;
            hasSensor = ma.hasLightSensor();
            lux = ma.getLastAmbientLux();
            bri = ma.getCurrentAutoBrightness();
        }
        try {
            JSONObject obj = new JSONObject();
            obj.put("auto", auto);
            obj.put("hasLightSensor", hasSensor);
            obj.put("lux", (double) lux);
            obj.put("brightness", (double) bri);
            obj.put("scale", (double) scale);
            return obj.toString();
        } catch (Exception e) {
            return "{\"auto\":" + auto + ",\"hasLightSensor\":" + hasSensor + ",\"lux\":-1,\"brightness\":-1,\"scale\":" + scale + "}";
        }
    }

    @JavascriptInterface
    public void setScreenBrightness(final float level) {
        float normalized = (level < 0f) ? -1.0f : Math.max(0.03f, Math.min(1.0f, level));
        prefs.edit().putFloat(KEY_BRIGHTNESS, normalized).apply();
        applyScreenBrightness(normalized);
    }

    public void applySavedBrightness() {
        applyScreenBrightness(getScreenBrightness());
    }

    private void applyScreenBrightness(final float level) {
        if (destroyed || activity == null) return;
        activity.runOnUiThread(new Runnable() {
            @Override
            public void run() {
                if (destroyed || activity.isFinishing()) return;
                try {
                    if (level < 0f) {
                        if (activity instanceof MainActivity && ((MainActivity) activity).hasLightSensor()) {
                            ((MainActivity) activity).syncLightSensor();
                            return;
                        }
                        WindowManager.LayoutParams lp = activity.getWindow().getAttributes();
                        lp.screenBrightness = WindowManager.LayoutParams.BRIGHTNESS_OVERRIDE_NONE;
                        activity.getWindow().setAttributes(lp);
                    } else {
                        if (activity instanceof MainActivity) {
                            ((MainActivity) activity).stopAutoBrightnessForManual();
                        }
                        WindowManager.LayoutParams lp = activity.getWindow().getAttributes();
                        lp.screenBrightness = level;
                        activity.getWindow().setAttributes(lp);
                    }
                } catch (Exception ignored) {
                }
            }
        });
    }

    @JavascriptInterface
    public void discoverPcUrlAsync(final String reqId) {
        runDiscoverAsync(reqId, true);
    }

    @JavascriptInterface
    public void discoverPcUrlFastAsync(final String reqId) {
        runDiscoverAsync(reqId, false);
    }

    private void runDiscoverAsync(final String reqId, final boolean deepScan) {
        if (destroyed) return;
        try {
            discoverPool.execute(new Runnable() {
                @Override
                public void run() {
                    final String found = discoverPcUrlInternal(deepScan);
                    postJs("if(window.__onNativeDiscover){window.__onNativeDiscover("
                            + quoteJs(reqId) + "," + quoteJs(found) + ");}");
                }
            });
        } catch (RejectedExecutionException ignored) {
        }
    }

    @JavascriptInterface
    public int getDisconnectSleepSeconds() {
        return prefs.getInt(KEY_DISCONNECT_SLEEP, 20);
    }

    @JavascriptInterface
    public void setDisconnectSleepSeconds(int sec) {
        int clamped = Math.max(5, Math.min(300, sec));
        prefs.edit().putInt(KEY_DISCONNECT_SLEEP, clamped).apply();
    }

    @JavascriptInterface
    public void cancelDisconnectSleep() {
        if (destroyed || activity == null) return;
        activity.runOnUiThread(new Runnable() {
            @Override
            public void run() {
                if (activity instanceof MainActivity) {
                    ((MainActivity) activity).cancelDisconnectSleep();
                }
            }
        });
    }

    @JavascriptInterface
    public void enterStandbySleep() {
        if (destroyed || activity == null || activity.isFinishing()) return;
        activity.runOnUiThread(new Runnable() {
            @Override
            public void run() {
                if (destroyed || activity.isFinishing()) return;
                if (activity instanceof MainActivity) {
                    ((MainActivity) activity).enterStandbySleep();
                }
            }
        });
    }

    private String discoverPcUrlInternal(boolean deepScan) {
        // Priority 0: fixed USB ADB reverse tunnel (never changes with DHCP)
        if (probePcStats(DEFAULT_SERVER_URL, 450)) {
            return DEFAULT_SERVER_URL;
        }

        Set<String> phase1 = new LinkedHashSet<>();
        String saved = getServerUrl();
        if (!saved.isEmpty() && !DEFAULT_SERVER_URL.equalsIgnoreCase(saved)) {
            phase1.add(saved);
        }

        List<String> gateways = getActiveGateways();
        for (String gw : gateways) {
            phase1.add("http://" + gw + ":8080");
        }

        List<String> localIpv4s = getLocalIpv4Addresses();
        List<String> subnets = new ArrayList<>();
        for (String ip : localIpv4s) {
            int lastDot = ip.lastIndexOf('.');
            if (lastDot > 0) {
                String prefix = ip.substring(0, lastDot);
                phase1.add("http://" + prefix + ".1:8080");
                if (!subnets.contains(prefix)) {
                    subnets.add(prefix);
                }
            }
        }

        String found = probeUrlsParallel(new ArrayList<>(phase1), 700, 6);
        if (found != null) {
            if (!DEFAULT_SERVER_URL.equals(found)) {
                setServerUrl(found);
            }
            return found;
        }

        // Phase 2: explicit deep scan of active private /24 subnets (up to 2)
        if (deepScan && !subnets.isEmpty()) {
            List<String> subnetCandidates = new ArrayList<>();
            int maxSubnets = Math.min(2, subnets.size());
            for (int sIdx = 0; sIdx < maxSubnets; sIdx++) {
                String prefix = subnets.get(sIdx);
                for (int host = 2; host <= 254; host++) {
                    String candidate = "http://" + prefix + "." + host + ":8080";
                    if (!phase1.contains(candidate)) {
                        subnetCandidates.add(candidate);
                    }
                }
            }
            found = probeUrlsParallel(subnetCandidates, 320, 32);
            if (found != null) {
                setServerUrl(found);
                return found;
            }
        }

        return "";
    }

    private String probeUrlsParallel(List<String> candidates, final int timeoutMs, int threads) {
        if (destroyed || candidates.isEmpty()) return null;
        ExecutorService pool = Executors.newFixedThreadPool(Math.min(threads, candidates.size()));
        CompletionService<String> ecs = new ExecutorCompletionService<>(pool);
        List<Future<String>> futures = new ArrayList<>(candidates.size());
        try {
            for (final String candidate : candidates) {
                if (destroyed) break;
                futures.add(ecs.submit(new Callable<String>() {
                    @Override
                    public String call() {
                        return probePcStats(candidate, timeoutMs) ? candidate : null;
                    }
                }));
            }
            int submitted = futures.size();
            for (int i = 0; i < submitted; i++) {
                if (destroyed) break;
                try {
                    String res = ecs.take().get();
                    if (res != null) {
                        return res;
                    }
                } catch (InterruptedException ie) {
                    Thread.currentThread().interrupt();
                    break;
                } catch (Exception ignored) {
                }
            }
        } catch (RejectedExecutionException ignored) {
        } finally {
            for (Future<String> f : futures) {
                f.cancel(true);
            }
            pool.shutdownNow();
        }
        return null;
    }

    private boolean probePcStats(String baseUrl, int timeoutMs) {
        HttpURLConnection conn = null;
        try {
            URL url = new URL(baseUrl + "/api/stats");
            conn = (HttpURLConnection) url.openConnection();
            conn.setRequestMethod("GET");
            conn.setConnectTimeout(timeoutMs);
            conn.setReadTimeout(timeoutMs);
            conn.setUseCaches(false);
            conn.setRequestProperty("User-Agent", USER_AGENT);
            conn.setRequestProperty("Accept-Encoding", "gzip");
            conn.setRequestProperty("Connection", "close");
            int code = conn.getResponseCode();
            if (code != 200) {
                InputStream err = conn.getErrorStream();
                if (err != null) {
                    try { err.close(); } catch (Exception ignored) {}
                }
                return false;
            }
            String body = readResponseStream(conn);
            return body != null && (body.contains("\"cpu\"") || body.contains("\"ram\""));
        } catch (Exception e) {
            return false;
        } finally {
            if (conn != null) conn.disconnect();
        }
    }

    private List<String> getActiveGateways() {
        List<String> gateways = new ArrayList<>();
        try {
            ConnectivityManager cm = (ConnectivityManager) appContext.getSystemService(Context.CONNECTIVITY_SERVICE);
            if (cm == null) return gateways;
            Network active = cm.getActiveNetwork();
            if (active != null) {
                LinkProperties lp = cm.getLinkProperties(active);
                if (lp != null) {
                    for (RouteInfo route : lp.getRoutes()) {
                        InetAddress gw = route.getGateway();
                        if (gw instanceof Inet4Address && !gw.isLoopbackAddress() && !gw.isAnyLocalAddress()) {
                            String addr = gw.getHostAddress();
                            if (addr != null && !gateways.contains(addr)) {
                                gateways.add(addr);
                            }
                        }
                    }
                }
            }
        } catch (Exception ignored) {
        }
        return gateways;
    }

    private List<String> getLocalIpv4Addresses() {
        List<String> lan192 = new ArrayList<>();
        List<String> otherPrivate = new ArrayList<>();
        try {
            Enumeration<NetworkInterface> ifaces = NetworkInterface.getNetworkInterfaces();
            if (ifaces == null) return lan192;
            for (NetworkInterface iface : Collections.list(ifaces)) {
                if (!iface.isUp() || iface.isLoopback()) continue;
                String name = iface.getName() != null ? iface.getName().toLowerCase(Locale.US) : "";
                if (name.startsWith("rmnet") || name.startsWith("ccmni")
                        || name.startsWith("tun") || name.startsWith("ppp")) {
                    continue;
                }
                for (InetAddress addr : Collections.list(iface.getInetAddresses())) {
                    if (addr instanceof Inet4Address && !addr.isLoopbackAddress() && addr.isSiteLocalAddress()) {
                        String host = addr.getHostAddress();
                        if (host == null || host.startsWith("169.254.")) continue;
                        if (host.startsWith("192.168.")) {
                            lan192.add(host);
                        } else {
                            otherPrivate.add(host);
                        }
                    }
                }
            }
        } catch (Exception ignored) {
        }
        lan192.addAll(otherPrivate);
        return lan192;
    }

    public void pushAmbientLuxToPc(final float lux) {
        if (destroyed || lux < 0f || Float.isNaN(lux) || Float.isInfinite(lux)) return;
        if (!luxPushInFlight.compareAndSet(false, true)) return;
        try {
            httpPool.execute(new Runnable() {
                @Override
                public void run() {
                    HttpURLConnection conn = null;
                    try {
                        if (destroyed) return;
                        String base = getServerUrl();
                        if (base == null || base.isEmpty()) return;
                        String luxStr = String.format(Locale.US, "%.1f", lux);
                        URL url = new URL(base + "/api/display/lux?lux=" + luxStr);
                        conn = (HttpURLConnection) url.openConnection();
                        conn.setRequestMethod("POST");
                        conn.setConnectTimeout(1500);
                        conn.setReadTimeout(1500);
                        conn.setUseCaches(false);
                        conn.setDoOutput(false);
                        conn.setRequestProperty("Content-Length", "0");
                        conn.setRequestProperty("Connection", "close");
                        conn.setRequestProperty("User-Agent", USER_AGENT);
                        int code = conn.getResponseCode();
                        try {
                            InputStream is = (code >= 200 && code < 400) ? conn.getInputStream() : conn.getErrorStream();
                            if (is != null) is.close();
                        } catch (Exception ignored) {
                        }
                    } catch (Exception ignored) {
                        // Quietly ignore when PC is unreachable
                    } finally {
                        luxPushInFlight.set(false);
                        if (conn != null) {
                            try {
                                conn.disconnect();
                            } catch (Exception ignored) {
                            }
                        }
                    }
                }
            });
        } catch (RejectedExecutionException ignored) {
            luxPushInFlight.set(false);
        }
    }

    @JavascriptInterface
    public void httpGetAsync(final String reqId, final String url) {
        if (destroyed) return;
        try {
            httpPool.execute(new Runnable() {
                @Override
                public void run() {
                    HttpResult res = executeHttpGet(url, 7000);
                    postJs("if(window.__onNativeHttp){window.__onNativeHttp("
                            + quoteJs(reqId) + "," + (res.ok ? "true" : "false") + "," + quoteJs(res.body) + ");}");
                }
            });
        } catch (RejectedExecutionException ignored) {
        }
    }

    private static final class HttpResult {
        final boolean ok;
        final String body;

        HttpResult(boolean ok, String body) {
            this.ok = ok;
            this.body = body != null ? body : "";
        }
    }

    private HttpResult executeHttpGet(String rawUrl, int timeoutMs) {
        if (rawUrl == null || rawUrl.trim().isEmpty()) {
            return new HttpResult(false, "");
        }
        String resolvedUrl = rawUrl.trim();
        if (resolvedUrl.startsWith("/")) {
            String base = getServerUrl();
            if (base.isEmpty()) return new HttpResult(false, "");
            resolvedUrl = base + resolvedUrl;
        }

        HttpURLConnection conn = null;
        try {
            URL url = new URL(resolvedUrl);
            conn = (HttpURLConnection) url.openConnection();
            conn.setRequestMethod("GET");
            conn.setInstanceFollowRedirects(true);
            conn.setConnectTimeout(timeoutMs);
            conn.setReadTimeout(timeoutMs);
            conn.setRequestProperty("Accept-Encoding", "gzip");
            conn.setRequestProperty("User-Agent", USER_AGENT);

            int code = conn.getResponseCode();
            String body = readResponseStream(conn);
            return new HttpResult(code >= 200 && code < 300, body);
        } catch (Exception e) {
            return new HttpResult(false, "");
        } finally {
            if (conn != null) conn.disconnect();
        }
    }

    private String readResponseStream(HttpURLConnection conn) throws IOException {
        InputStream stream = null;
        try {
            int code = conn.getResponseCode();
            InputStream rawStream = (code >= 200 && code < 400) ? conn.getInputStream() : conn.getErrorStream();
            if (rawStream == null) return "";

            stream = rawStream;
            String encoding = conn.getContentEncoding();
            if (encoding != null && encoding.toLowerCase(Locale.US).contains("gzip")) {
                stream = new GZIPInputStream(rawStream);
            }

            ByteArrayOutputStream out = new ByteArrayOutputStream();
            byte[] buf = new byte[8192];
            int total = 0;
            int n;
            while ((n = stream.read(buf)) != -1) {
                total += n;
                if (total > MAX_RESPONSE_BYTES) {
                    throw new IOException("Response exceeds max allowed size (" + MAX_RESPONSE_BYTES + " bytes)");
                }
                out.write(buf, 0, n);
            }
            return out.toString(StandardCharsets.UTF_8.name());
        } finally {
            if (stream != null) {
                try {
                    stream.close();
                } catch (IOException ignored) {
                }
            }
        }
    }

    public void notifyVisibility(boolean visible) {
        if (destroyed) return;
        postJs("if(window.__onAppVisibility){window.__onAppVisibility(" + (visible ? "true" : "false") + ");}");
    }

    public void notifyVisibilityImmediate(boolean visible) {
        if (destroyed || webView == null) return;
        final String script = "if(window.__onAppVisibility){window.__onAppVisibility(" + (visible ? "true" : "false") + ");}";
        if (Looper.myLooper() == Looper.getMainLooper()) {
            try {
                webView.evaluateJavascript(script, null);
            } catch (Exception ignored) {
            }
        } else {
            postJs(script);
        }
    }

    public void notifyUsbConnection(boolean connected, int countdownSec) {
        if (destroyed) return;
        postJs("if(window.__onUsbConnection){window.__onUsbConnection("
                + (connected ? "true" : "false") + "," + countdownSec + ");}");
    }

    public void notifyStandbyBlackout(boolean active) {
        if (destroyed) return;
        postJs("if(window.__onStandbyBlackout){window.__onStandbyBlackout("
                + (active ? "true" : "false") + ");}");
    }

    public void pushBatteryToWebView(Intent batteryIntent) {
        if (destroyed || batteryIntent == null) return;
        int pct = extractBatteryPct(batteryIntent);
        if (pct < 0) return;
        boolean charging = isBatteryCharging(batteryIntent);
        postJs("if(window.__onNativeBattery){window.__onNativeBattery(" + pct + "," + charging + ");}");
        String details = buildBatteryDetailsJson(batteryIntent);
        postJs("if(window.__onNativeBatteryDetails){window.__onNativeBatteryDetails(" + details + ");}");
    }

    private void postJs(final String script) {
        if (destroyed || webView == null) return;
        webView.post(new Runnable() {
            @Override
            public void run() {
                if (!destroyed) {
                    try {
                        webView.evaluateJavascript(script, null);
                    } catch (Exception ignored) {
                    }
                }
            }
        });
    }

    @JavascriptInterface
    public boolean isFlashlightOn() {
        return flashlightOn;
    }

    private String resolveTorchCameraId(CameraManager cm) {
        try {
            String targetId = null;
            for (String cid : cm.getCameraIdList()) {
                CameraCharacteristics cc = cm.getCameraCharacteristics(cid);
                Boolean hasFlash = cc.get(CameraCharacteristics.FLASH_INFO_AVAILABLE);
                Integer facing = cc.get(CameraCharacteristics.LENS_FACING);
                if (Boolean.TRUE.equals(hasFlash)) {
                    if (facing != null && facing == CameraCharacteristics.LENS_FACING_BACK) {
                        return cid;
                    }
                    if (targetId == null) targetId = cid;
                }
            }
            return targetId;
        } catch (Exception ignored) {
            return null;
        }
    }

    @JavascriptInterface
    public boolean toggleFlashlight() {
        synchronized (torchLock) {
            try {
                CameraManager cm = (cameraManager != null)
                        ? cameraManager
                        : (CameraManager) appContext.getSystemService(Context.CAMERA_SERVICE);
                if (cm == null) return flashlightOn;
                cameraManager = cm;
                String targetId = (torchCameraId != null) ? torchCameraId : resolveTorchCameraId(cm);
                if (targetId != null) {
                    torchCameraId = targetId;
                    boolean next = !flashlightOn;
                    cm.setTorchMode(targetId, next);
                    flashlightOn = next;
                    return next;
                }
            } catch (Exception ignored) {
            }
            return flashlightOn;
        }
    }

    @JavascriptInterface
    public boolean hasIrEmitter() {
        try {
            ConsumerIrManager ir = (ConsumerIrManager) appContext.getSystemService(Context.CONSUMER_IR_SERVICE);
            return ir != null && ir.hasIrEmitter();
        } catch (Exception ignored) {
            return false;
        }
    }

    @JavascriptInterface
    public void suppressTvAutoOff() {
        try {
            prefs.edit()
                    .putBoolean(KEY_TV_SUPPRESS_OFF, true)
                    .putBoolean(KEY_TV_AUTO_OFF_PENDING_WAKE, false)
                    .apply();
        } catch (Exception ignored) {
        }
        irBurstGen.incrementAndGet();
        synchronized (irAutoLock) {
            lastAutoIrAction = "";
            lastAutoIrElapsedMs = 0L;
        }
    }

    @JavascriptInterface
    public void clearTvAutoOffSuppression() {
        try {
            if (prefs.getBoolean(KEY_TV_SUPPRESS_OFF, false)) {
                prefs.edit().putBoolean(KEY_TV_SUPPRESS_OFF, false).apply();
            }
        } catch (Exception ignored) {
        }
    }

    @JavascriptInterface
    public boolean sendTvAutoPower(String action) {
        return sendTvAutoPower(action, true);
    }

    public boolean sendTvAutoPower(String action, boolean forceExplicit) {
        if (destroyed || action == null) return false;
        final String act = action.trim().toLowerCase(Locale.US);
        if (!"off".equals(act) && !"on".equals(act)) return false;
        if (!hasIrEmitter()) return false;

        if ("off".equals(act)) {
            if (!forceExplicit) {
                try {
                    if (prefs.getBoolean(KEY_TV_SUPPRESS_OFF, false)) return false;
                } catch (Exception ignored) {
                }
            } else {
                clearTvAutoOffSuppression();
            }
        } else {
            clearTvAutoOffSuppression();
        }

        long now = SystemClock.elapsedRealtime();
        synchronized (irAutoLock) {
            if (act.equals(lastAutoIrAction) && (now - lastAutoIrElapsedMs) < 12000L) {
                return true;
            }
            lastAutoIrAction = act;
            lastAutoIrElapsedMs = now;
        }

        try {
            prefs.edit().putBoolean(KEY_TV_AUTO_OFF_PENDING_WAKE, "off".equals(act)).apply();
        } catch (Exception ignored) {
        }

        final String irMode = "off".equals(act) ? "rc6_off" : "on";
        final int count = "off".equals(act) ? 3 : 4;
        final long intervalMs = "off".equals(act) ? 650L : 700L;
        final int gen = irBurstGen.incrementAndGet();

        try {
            irPool.execute(new Runnable() {
                @Override
                public void run() {
                    PowerManager.WakeLock wl = null;
                    try {
                        PowerManager pm = (PowerManager) appContext.getSystemService(Context.POWER_SERVICE);
                        if (pm != null) {
                            wl = pm.newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "pcmonitor:tv_ir_burst");
                            wl.setReferenceCounted(false);
                            wl.acquire(6500L);
                        }
                        for (int i = 0; i < count; i++) {
                            if (destroyed || irBurstGen.get() != gen) break;
                            sendTvIr(irMode);
                            if (i < count - 1) {
                                try {
                                    Thread.sleep(intervalMs);
                                } catch (InterruptedException ie) {
                                    break;
                                }
                            }
                        }
                    } catch (Exception ignored) {
                    } finally {
                        if (wl != null && wl.isHeld()) {
                            try { wl.release(); } catch (Exception ignored) {}
                        }
                    }
                }
            });
            return true;
        } catch (RejectedExecutionException ignored) {
            return false;
        }
    }

    @JavascriptInterface
    public boolean consumePendingTvWake() {
        try {
            if (prefs.getBoolean(KEY_TV_AUTO_OFF_PENDING_WAKE, false)) {
                return sendTvAutoPower("on", true);
            }
        } catch (Exception ignored) {
        }
        return false;
    }

    static boolean sendTvIrStatic(Context context, String mode) {
        if (context == null) return false;
        Context appCtx = context.getApplicationContext();
        if (appCtx == null) appCtx = context;
        synchronized (irTransmitLock) {
            try {
                ConsumerIrManager ir = (ConsumerIrManager) appCtx.getSystemService(Context.CONSUMER_IR_SERVICE);
                if (ir == null || !ir.hasIrEmitter()) return false;

                String m = (mode != null) ? mode.trim().toLowerCase(Locale.US) : "toggle";
                int[] pattern;
                if (m.startsWith("rc6:")) {
                    String[] parts = m.split(":");
                    if (parts.length != 3) return false;
                    int addr = parseIrByte(parts[1]);
                    int cmd = parseIrByte(parts[2]);
                    pattern = buildRc6Mode0Pattern(addr, cmd, tvIrToggle);
                } else if (m.startsWith("rc5:")) {
                    String[] parts = m.split(":");
                    if (parts.length != 3) return false;
                    int addr = parseIrByte(parts[1]);
                    int cmd = parseIrByte(parts[2]);
                    pattern = buildRc5Pattern(addr, cmd, tvIrToggle);
                } else if ("vol_up".equals(m)) {
                    pattern = buildRc6Mode0Pattern(0x00, 0x10, tvIrToggle, 1);
                } else if ("vol_down".equals(m)) {
                    pattern = buildRc6Mode0Pattern(0x00, 0x11, tvIrToggle, 1);
                } else if ("tv_mute".equals(m)) {
                    pattern = buildRc6Mode0Pattern(0x00, 0x0D, tvIrToggle, 1);
                } else if ("ch_up".equals(m)) {
                    pattern = buildRc6Mode0Pattern(0x00, 0x20, tvIrToggle, 1);
                } else if ("ch_down".equals(m)) {
                    pattern = buildRc6Mode0Pattern(0x00, 0x21, tvIrToggle, 1);
                } else if ("tv_source".equals(m)) {
                    pattern = buildRc6Mode0Pattern(0x00, 0x38, tvIrToggle, 1);
                } else if ("tv_home".equals(m)) {
                    pattern = buildRc6Mode0Pattern(0x00, 0x54, tvIrToggle, 1);
                } else if ("tv_back".equals(m)) {
                    pattern = buildRc6Mode0Pattern(0x00, 0x0A, tvIrToggle, 1);
                } else if ("tv_options".equals(m)) {
                    pattern = buildRc6Mode0Pattern(0x00, 0x40, tvIrToggle, 1);
                } else if ("tv_up".equals(m)) {
                    pattern = buildRc6Mode0Pattern(0x00, 0x58, tvIrToggle, 1);
                } else if ("tv_down".equals(m)) {
                    pattern = buildRc6Mode0Pattern(0x00, 0x59, tvIrToggle, 1);
                } else if ("tv_left".equals(m)) {
                    pattern = buildRc6Mode0Pattern(0x00, 0x5A, tvIrToggle, 1);
                } else if ("tv_right".equals(m)) {
                    pattern = buildRc6Mode0Pattern(0x00, 0x5B, tvIrToggle, 1);
                } else if ("tv_ok".equals(m)) {
                    pattern = buildRc6Mode0Pattern(0x00, 0x5C, tvIrToggle, 1);
                } else if ("tv_info".equals(m)) {
                    pattern = buildRc6Mode0Pattern(0x00, 0x0F, tvIrToggle, 1);
                } else if ("off".equals(m)) {
                    pattern = buildRc5Pattern(0x00, 0x3D, tvIrToggle);
                } else if ("on".equals(m)) {
                    pattern = buildRc5Pattern(0x00, 0x3F, tvIrToggle);
                } else if ("rc6_off".equals(m)) {
                    pattern = buildRc6Mode0Pattern(0x00, 0x3D, tvIrToggle);
                } else if ("rc6_on".equals(m)) {
                    pattern = buildRc6Mode0Pattern(0x00, 0x3F, tvIrToggle);
                } else if ("rc5_toggle".equals(m)) {
                    pattern = buildRc5Pattern(0x00, 0x0C, tvIrToggle);
                } else {
                    pattern = buildRc6Mode0Pattern(0x00, 0x0C, tvIrToggle);
                }

                ir.transmit(36000, pattern);
                tvIrToggle = !tvIrToggle;
                return true;
            } catch (Exception ignored) {
                return false;
            }
        }
    }

    @JavascriptInterface
    public boolean sendTvIr(String mode) {
        return sendTvIrStatic(appContext, mode);
    }

    private static int parseIrByte(String s) {
        if (s == null) throw new IllegalArgumentException("empty");
        String t = s.trim().toLowerCase(Locale.US);
        if (t.startsWith("0x")) {
            return Integer.parseInt(t.substring(2), 16) & 0xFF;
        }
        boolean hasHex = false;
        for (int i = 0; i < t.length(); i++) {
            char c = t.charAt(i);
            if (c >= 'a' && c <= 'f') { hasHex = true; break; }
        }
        return Integer.parseInt(t, hasHex ? 16 : 10) & 0xFF;
    }

    private static void appendIrSegment(List<Integer> list, boolean mark, int us) {
        if (us <= 0) return;
        if (list.isEmpty()) {
            if (!mark) return;
            list.add(us);
            return;
        }
        boolean lastIsMark = (list.size() % 2 == 1);
        if (lastIsMark == mark) {
            int lastIdx = list.size() - 1;
            list.set(lastIdx, list.get(lastIdx) + us);
        } else {
            list.add(us);
        }
    }

    private static int[] toIntArray(List<Integer> list) {
        int[] out = new int[list.size()];
        for (int i = 0; i < list.size(); i++) {
            out[i] = list.get(i);
        }
        return out;
    }

    static int[] buildKelvinator128Pattern(
            boolean powerOn,
            int mode,
            int tempC,
            int fan,
            boolean swing,
            boolean turbo,
            boolean sleep,
            boolean light,
            boolean xfan) {
        int m = Math.max(0, Math.min(4, mode));
        int t = Math.max(16, Math.min(30, tempC));
        int f = Math.max(0, Math.min(3, fan));
        boolean turboOk = turbo && (m == 1 || m == 4);
        boolean xfanOk = xfan && (m == 1 || m == 2);

        int[] b1 = new int[8];
        b1[0] = (m & 0x07) | (powerOn ? 0x08 : 0x00) | ((f & 0x03) << 4) | (swing ? 0x40 : 0x00) | (sleep ? 0x80 : 0x00);
        b1[1] = (t - 16) & 0x0F;
        b1[2] = (turboOk ? 0x10 : 0x00) | (light ? 0x20 : 0x00) | (xfanOk ? 0x80 : 0x00);
        b1[3] = 0x50;
        b1[4] = swing ? 0x01 : 0x00;
        b1[5] = 0x00;
        b1[6] = 0x00;
        b1[7] = calcGreeChecksum(b1);

        int[] b2 = new int[8];
        b2[0] = b1[0];
        b2[1] = b1[1];
        b2[2] = b1[2];
        b2[3] = 0x70;
        b2[4] = 0x00;
        b2[5] = 0x00;
        b2[6] = (f & 0x07) << 4;
        b2[7] = calcGreeChecksum(b2);

        List<Integer> segs = new ArrayList<Integer>(300);
        appendGreeBlock(segs, b1, 9010, 4505, 680, 1530, 510, 19975, 39950);
        appendGreeBlock(segs, b2, 9010, 4505, 680, 1530, 510, 19975, 39950);
        return toIntArray(segs);
    }

    @JavascriptInterface
    public boolean sendAcGreeFull(
            boolean powerOn,
            int mode,
            int tempC,
            int fan,
            boolean swing,
            boolean turbo,
            boolean sleep,
            boolean light,
            boolean xfan) {
        synchronized (irTransmitLock) {
            try {
                ConsumerIrManager ir = (ConsumerIrManager) appContext.getSystemService(Context.CONSUMER_IR_SERVICE);
                if (ir == null || !ir.hasIrEmitter()) return false;
                int[] pattern = buildKelvinator128Pattern(powerOn, mode, tempC, fan, swing, turbo, sleep, light, xfan);
                ir.transmit(38000, pattern);
                prefs.edit()
                        .putBoolean(KEY_AC_LAST_POWER, powerOn)
                        .putInt(KEY_AC_LAST_MODE, Math.max(0, Math.min(4, mode)))
                        .putInt(KEY_AC_LAST_TEMP, Math.max(16, Math.min(30, tempC)))
                        .putInt(KEY_AC_LAST_FAN, Math.max(0, Math.min(3, fan)))
                        .putBoolean(KEY_AC_LAST_SWING, swing)
                        .putBoolean(KEY_AC_LAST_TURBO, turbo)
                        .putBoolean(KEY_AC_LAST_LIGHT, light)
                        .putBoolean(KEY_AC_LAST_XFAN, xfan)
                        .apply();
                return true;
            } catch (Exception ignored) {
                return false;
            }
        }
    }

    static boolean toggleAcFromWidgetStatic(Context context) {
        if (context == null) return false;
        Context appCtx = context.getApplicationContext();
        if (appCtx == null) appCtx = context;
        synchronized (irTransmitLock) {
            try {
                ConsumerIrManager ir = (ConsumerIrManager) appCtx.getSystemService(Context.CONSUMER_IR_SERVICE);
                if (ir == null || !ir.hasIrEmitter()) return false;
                SharedPreferences sp = appCtx.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE);
                boolean lastPower = sp.getBoolean(KEY_AC_LAST_POWER, false);
                int mode = sp.getInt(KEY_AC_LAST_MODE, 1);
                int tempC = sp.getInt(KEY_AC_LAST_TEMP, 24);
                int fan = sp.getInt(KEY_AC_LAST_FAN, 0);
                boolean swing = sp.getBoolean(KEY_AC_LAST_SWING, false);
                boolean turbo = sp.getBoolean(KEY_AC_LAST_TURBO, false);
                boolean light = sp.getBoolean(KEY_AC_LAST_LIGHT, true);
                boolean xfan = sp.getBoolean(KEY_AC_LAST_XFAN, false);
                boolean powerOn = !lastPower;
                int[] pattern = buildKelvinator128Pattern(powerOn, mode, tempC, fan, swing, turbo, false, light, xfan);
                ir.transmit(38000, pattern);
                sp.edit().putBoolean(KEY_AC_LAST_POWER, powerOn).commit();
                return true;
            } catch (Exception ignored) {
                return false;
            }
        }
    }

    static boolean isLastAcPowerOnStatic(Context context) {
        if (context == null) return false;
        try {
            Context appCtx = context.getApplicationContext();
            if (appCtx == null) appCtx = context;
            SharedPreferences sp = appCtx.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE);
            return sp.getBoolean(KEY_AC_LAST_POWER, false);
        } catch (Exception ignored) {
            return false;
        }
    }

    static String getLastAcStatusLabelStatic(Context context) {
        if (context == null) return "Aire OFF";
        try {
            Context appCtx = context.getApplicationContext();
            if (appCtx == null) appCtx = context;
            SharedPreferences sp = appCtx.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE);
            boolean on = sp.getBoolean(KEY_AC_LAST_POWER, false);
            if (!on) return "Aire OFF";
            int temp = Math.max(16, Math.min(30, sp.getInt(KEY_AC_LAST_TEMP, 24)));
            return "Aire ON · " + temp + "°C";
        } catch (Exception ignored) {
            return "Aire OFF";
        }
    }

    private static PendingIntent buildAcTimerPendingIntentStatic(
            Context ctx, int reqCode, String timerId) {
        Intent intent = new Intent(ctx, AcTimerReceiver.class);
        if (timerId != null && !timerId.isEmpty()) {
            intent.putExtra(EXTRA_TIMER_ID, timerId);
        }
        int flags = PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE;
        return PendingIntent.getBroadcast(ctx, reqCode, intent, flags);
    }

    private static PendingIntent buildLegacyAcTimerPendingIntentStatic(Context ctx) {
        Intent intent = new Intent(ctx, AcTimerReceiver.class);
        int flags = PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE;
        return PendingIntent.getBroadcast(ctx, AC_TIMER_REQ_CODE, intent, flags);
    }

    private static void scheduleAlarmStatic(AlarmManager am, Context ctx, long triggerAt, PendingIntent pi) {
        try {
            Intent showIntent = new Intent(ctx, MainActivity.class);
            int showFlags = PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE;
            PendingIntent showPi = PendingIntent.getActivity(ctx, AC_TIMER_REQ_CODE + 1, showIntent, showFlags);
            am.setAlarmClock(new AlarmManager.AlarmClockInfo(triggerAt, showPi), pi);
        } catch (SecurityException se) {
            try {
                am.setExactAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, triggerAt, pi);
            } catch (SecurityException se2) {
                am.setAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, triggerAt, pi);
            }
        }
    }

    private static int pickUnusedAcTimerReqCode(List<JSONObject> timers) {
        Set<Integer> used = new HashSet<Integer>();
        for (int i = 0; i < timers.size(); i++) {
            used.add(timers.get(i).optInt("reqCode", -1));
        }
        for (int code = AC_TIMER_REQ_CODE_MIN; code <= AC_TIMER_REQ_CODE_MAX; code++) {
            if (!used.contains(code)) {
                return code;
            }
        }
        return AC_TIMER_REQ_CODE_MIN;
    }

    private static void sortAcTimersAsc(List<JSONObject> timers) {
        Collections.sort(timers, new Comparator<JSONObject>() {
            @Override
            public int compare(JSONObject a, JSONObject b) {
                long ta = a.optLong("triggerAt", 0L);
                long tb = b.optLong("triggerAt", 0L);
                if (ta < tb) return -1;
                if (ta > tb) return 1;
                return a.optString("id", "").compareTo(b.optString("id", ""));
            }
        });
    }

    static void clearLegacyAcTimerKeysLocked(SharedPreferences sp) {
        sp.edit()
                .remove(KEY_AC_TIMER_TRIGGER)
                .remove(KEY_AC_TIMER_ACTION)
                .remove(KEY_AC_TIMER_MODE)
                .remove(KEY_AC_TIMER_TEMP)
                .remove(KEY_AC_TIMER_FAN)
                .remove(KEY_AC_TIMER_SWING)
                .remove(KEY_AC_TIMER_TURBO)
                .remove(KEY_AC_TIMER_LIGHT)
                .remove(KEY_AC_TIMER_XFAN)
                .commit();
    }

    static List<JSONObject> loadAcTimersRawLocked(SharedPreferences sp) {
        List<JSONObject> list = new ArrayList<JSONObject>();
        String raw = sp.getString(KEY_AC_TIMERS_JSON, null);
        if (raw == null || raw.trim().isEmpty()) {
            return list;
        }
        try {
            JSONArray arr = new JSONArray(raw);
            for (int i = 0; i < arr.length(); i++) {
                JSONObject obj = arr.optJSONObject(i);
                if (obj != null && obj.optLong("triggerAt", 0L) > 0L) {
                    list.add(obj);
                }
            }
        } catch (Exception ignored) {
        }
        return list;
    }

    static void saveAcTimersLocked(SharedPreferences sp, List<JSONObject> timers) {
        JSONArray arr = new JSONArray();
        for (int i = 0; i < timers.size(); i++) {
            arr.put(timers.get(i));
        }
        sp.edit().putString(KEY_AC_TIMERS_JSON, arr.toString()).commit();
    }

    private static int countFutureAcTimers(List<JSONObject> timers, long now) {
        int count = 0;
        for (int i = 0; i < timers.size(); i++) {
            if (timers.get(i).optLong("triggerAt", 0L) > now) {
                count++;
            }
        }
        return count;
    }

    private static List<JSONObject> loadPruneAndMigrateAcTimersLocked(Context ctx, SharedPreferences sp, long now) {
        List<JSONObject> rawList = loadAcTimersRawLocked(sp);
        List<JSONObject> stored = new ArrayList<JSONObject>();
        boolean dirty = false;
        long pruneCutoff = now - AC_TIMER_PRUNE_GRACE_MS;

        for (int i = 0; i < rawList.size(); i++) {
            JSONObject obj = rawList.get(i);
            long trig = obj.optLong("triggerAt", 0L);
            if (trig > pruneCutoff) {
                stored.add(obj);
            } else {
                dirty = true;
            }
        }

        long legacyTrigger = sp.getLong(KEY_AC_TIMER_TRIGGER, 0L);
        if (legacyTrigger != 0L) {
            if (legacyTrigger > now && countFutureAcTimers(stored, now) < MAX_AC_TIMERS) {
                try {
                    int reqCode = pickUnusedAcTimerReqCode(stored);
                    String id = "t_" + legacyTrigger + "_" + reqCode;
                    String act = "on".equalsIgnoreCase(sp.getString(KEY_AC_TIMER_ACTION, "off")) ? "on" : "off";
                    JSONObject migrated = new JSONObject();
                    migrated.put("id", id);
                    migrated.put("reqCode", reqCode);
                    migrated.put("triggerAt", legacyTrigger);
                    migrated.put("action", act);
                    migrated.put("mode", Math.max(0, Math.min(4, sp.getInt(KEY_AC_TIMER_MODE, 1))));
                    migrated.put("temp", Math.max(16, Math.min(30, sp.getInt(KEY_AC_TIMER_TEMP, 24))));
                    migrated.put("fan", Math.max(0, Math.min(3, sp.getInt(KEY_AC_TIMER_FAN, 0))));
                    migrated.put("swing", sp.getBoolean(KEY_AC_TIMER_SWING, false));
                    migrated.put("turbo", sp.getBoolean(KEY_AC_TIMER_TURBO, false));
                    migrated.put("light", sp.getBoolean(KEY_AC_TIMER_LIGHT, true));
                    migrated.put("xfan", sp.getBoolean(KEY_AC_TIMER_XFAN, false));

                    AlarmManager am = (AlarmManager) ctx.getSystemService(Context.ALARM_SERVICE);
                    if (am != null) {
                        am.cancel(buildLegacyAcTimerPendingIntentStatic(ctx));
                        PendingIntent pi = buildAcTimerPendingIntentStatic(ctx, reqCode, id);
                        scheduleAlarmStatic(am, ctx, legacyTrigger, pi);
                    }
                    stored.add(migrated);
                    dirty = true;
                } catch (Exception ignored) {
                }
            }
            clearLegacyAcTimerKeysLocked(sp);
        }

        sortAcTimersAsc(stored);
        if (dirty) {
            saveAcTimersLocked(sp, stored);
        }
        return stored;
    }

    private static JSONObject buildAcTimerStateJsonLocked(List<JSONObject> stored, long now) {
        JSONObject root = new JSONObject();
        JSONArray arr = new JSONArray();
        try {
            for (int i = 0; i < stored.size(); i++) {
                JSONObject src = stored.get(i);
                long trig = src.optLong("triggerAt", 0L);
                if (trig <= now) continue;
                JSONObject copy = new JSONObject(src.toString());
                long remSec = Math.max(0L, (trig - now) / 1000L);
                copy.put("remainingSec", remSec);
                arr.put(copy);
            }
            root.put("timers", arr);
            root.put("count", arr.length());
            if (arr.length() > 0) {
                JSONObject soonest = arr.getJSONObject(0);
                root.put("active", true);
                root.put("id", soonest.optString("id", ""));
                root.put("reqCode", soonest.optInt("reqCode", 0));
                root.put("action", soonest.optString("action", "off"));
                root.put("triggerAt", soonest.optLong("triggerAt", 0L));
                root.put("remainingSec", soonest.optLong("remainingSec", 0L));
                root.put("mode", soonest.optInt("mode", 1));
                root.put("temp", soonest.optInt("temp", 24));
                root.put("fan", soonest.optInt("fan", 0));
                root.put("swing", soonest.optBoolean("swing", false));
                root.put("turbo", soonest.optBoolean("turbo", false));
                root.put("light", soonest.optBoolean("light", true));
                root.put("xfan", soonest.optBoolean("xfan", false));
            } else {
                root.put("active", false);
            }
        } catch (Exception ignored) {
        }
        return root;
    }

    @JavascriptInterface
    public String setAcTimer(
            String action,
            int minutes,
            int mode,
            int tempC,
            int fan,
            boolean swing,
            boolean turbo,
            boolean light,
            boolean xfan) {
        try {
            String act = (action != null && "on".equalsIgnoreCase(action.trim())) ? "on" : "off";
            int mins = Math.max(1, Math.min(720, minutes));
            int clampedMode = Math.max(0, Math.min(4, mode));
            int clampedTemp = Math.max(16, Math.min(30, tempC));
            int clampedFan = Math.max(0, Math.min(3, fan));
            if (!hasIrEmitter()) {
                return "{\"ok\":false,\"message\":\"Sin emisor IR disponible\"}";
            }
            AlarmManager am = (AlarmManager) appContext.getSystemService(Context.ALARM_SERVICE);
            if (am == null) {
                return "{\"ok\":false,\"message\":\"AlarmManager no disponible\"}";
            }

            synchronized (acTimersLock) {
                long now = System.currentTimeMillis();
                List<JSONObject> stored = loadPruneAndMigrateAcTimersLocked(appContext, prefs, now);
                if (countFutureAcTimers(stored, now) >= MAX_AC_TIMERS) {
                    JSONObject err = buildAcTimerStateJsonLocked(stored, now);
                    err.put("ok", false);
                    err.put("message", "Máximo " + MAX_AC_TIMERS + " timers simultáneos");
                    return err.toString();
                }

                int reqCode = pickUnusedAcTimerReqCode(stored);
                long triggerAt = now + (mins * 60000L);
                String id = "t_" + now + "_" + reqCode;

                JSONObject timer = new JSONObject();
                timer.put("id", id);
                timer.put("reqCode", reqCode);
                timer.put("triggerAt", triggerAt);
                timer.put("action", act);
                timer.put("mode", clampedMode);
                timer.put("temp", clampedTemp);
                timer.put("fan", clampedFan);
                timer.put("swing", swing);
                timer.put("turbo", turbo);
                timer.put("light", light);
                timer.put("xfan", xfan);

                PendingIntent pi = buildAcTimerPendingIntentStatic(appContext, reqCode, id);
                scheduleAlarmStatic(am, appContext, triggerAt, pi);

                stored.add(timer);
                sortAcTimersAsc(stored);
                saveAcTimersLocked(prefs, stored);

                JSONObject resp = buildAcTimerStateJsonLocked(stored, now);
                resp.put("ok", true);
                resp.put("id", id);
                resp.put("reqCode", reqCode);
                resp.put("action", act);
                resp.put("triggerAt", triggerAt);
                resp.put("remainingSec", Math.max(0L, (triggerAt - now) / 1000L));
                return resp.toString();
            }
        } catch (Exception e) {
            return "{\"ok\":false,\"message\":\"No se pudo programar el temporizador\"}";
        }
    }

    @JavascriptInterface
    public String cancelAcTimerById(String id) {
        if (id == null || id.trim().isEmpty()) {
            return "{\"ok\":false,\"message\":\"ID inválido\"}";
        }
        String targetId = id.trim();
        try {
            synchronized (acTimersLock) {
                long now = System.currentTimeMillis();
                List<JSONObject> stored = loadPruneAndMigrateAcTimersLocked(appContext, prefs, now);
                AlarmManager am = (AlarmManager) appContext.getSystemService(Context.ALARM_SERVICE);
                boolean removed = false;
                for (int i = stored.size() - 1; i >= 0; i--) {
                    JSONObject obj = stored.get(i);
                    if (targetId.equals(obj.optString("id", ""))) {
                        int reqCode = obj.optInt("reqCode", -1);
                        if (reqCode >= 0) {
                            PendingIntent pi = buildAcTimerPendingIntentStatic(appContext, reqCode, targetId);
                            if (am != null) {
                                am.cancel(pi);
                            }
                            try { pi.cancel(); } catch (Exception ignored) {}
                        }
                        stored.remove(i);
                        removed = true;
                    }
                }
                if (removed) {
                    saveAcTimersLocked(prefs, stored);
                }
                JSONObject resp = buildAcTimerStateJsonLocked(stored, now);
                resp.put("ok", true);
                resp.put("removed", removed);
                return resp.toString();
            }
        } catch (Exception e) {
            return "{\"ok\":false,\"message\":\"No se pudo cancelar el temporizador\"}";
        }
    }

    @JavascriptInterface
    public String cancelAcTimer() {
        try {
            synchronized (acTimersLock) {
                AlarmManager am = (AlarmManager) appContext.getSystemService(Context.ALARM_SERVICE);
                List<JSONObject> all = loadAcTimersRawLocked(prefs);
                for (int i = 0; i < all.size(); i++) {
                    JSONObject obj = all.get(i);
                    int reqCode = obj.optInt("reqCode", -1);
                    String id = obj.optString("id", "");
                    if (reqCode >= 0) {
                        PendingIntent pi = buildAcTimerPendingIntentStatic(appContext, reqCode, id);
                        if (am != null) {
                            am.cancel(pi);
                        }
                        try { pi.cancel(); } catch (Exception ignored) {}
                    }
                }
                PendingIntent legacyPi = buildLegacyAcTimerPendingIntentStatic(appContext);
                if (am != null) {
                    am.cancel(legacyPi);
                }
                try { legacyPi.cancel(); } catch (Exception ignored) {}

                prefs.edit().remove(KEY_AC_TIMERS_JSON).commit();
                clearLegacyAcTimerKeysLocked(prefs);
                return "{\"ok\":true,\"active\":false,\"count\":0,\"timers\":[]}";
            }
        } catch (Exception ignored) {
            return "{\"ok\":false,\"active\":false,\"count\":0,\"timers\":[]}";
        }
    }

    @JavascriptInterface
    public String getAcTimerState() {
        try {
            synchronized (acTimersLock) {
                long now = System.currentTimeMillis();
                List<JSONObject> active = loadPruneAndMigrateAcTimersLocked(appContext, prefs, now);
                return buildAcTimerStateJsonLocked(active, now).toString();
            }
        } catch (Exception ignored) {
            return "{\"active\":false,\"count\":0,\"timers\":[]}";
        }
    }

    private static int calcGreeChecksum(int[] b) {
        int sum = 10;
        for (int i = 0; i < 4; i++) sum += (b[i] & 0x0F);
        for (int i = 4; i < 7; i++) sum += ((b[i] >> 4) & 0x0F);
        return (sum & 0x0F) << 4;
    }

    private static void appendGreeBlock(
            List<Integer> segs,
            int[] block8,
            int hdrM,
            int hdrS,
            int bitM,
            int oneS,
            int zeroS,
            int midGap,
            int endGap) {
        segs.add(hdrM);
        segs.add(hdrS);
        for (int i = 0; i < 4; i++) {
            int val = block8[i] & 0xFF;
            for (int b = 0; b < 8; b++) {
                segs.add(bitM);
                segs.add(((val >> b) & 1) != 0 ? oneS : zeroS);
            }
        }
        int midFooter = 0b010;
        for (int b = 0; b < 3; b++) {
            segs.add(bitM);
            segs.add(((midFooter >> b) & 1) != 0 ? oneS : zeroS);
        }
        segs.add(bitM);
        segs.add(midGap);
        for (int i = 4; i < 8; i++) {
            int val = block8[i] & 0xFF;
            for (int b = 0; b < 8; b++) {
                segs.add(bitM);
                segs.add(((val >> b) & 1) != 0 ? oneS : zeroS);
            }
        }
        segs.add(bitM);
        segs.add(endGap);
    }

    private static int[] buildRc6Mode0Pattern(int address, int command, boolean toggle) {
        return buildRc6Mode0Pattern(address, command, toggle, 2);
    }

    private static int[] buildRc6Mode0Pattern(int address, int command, boolean toggle, int frames) {
        final int T = 444;
        int nFrames = Math.max(1, frames);
        List<Integer> segs = new ArrayList<Integer>(48 * nFrames);
        for (int frame = 0; frame < nFrames; frame++) {
            // Leader: 6T mark, 2T space
            appendIrSegment(segs, true, 6 * T);
            appendIrSegment(segs, false, 2 * T);
            // Start bit (1): mark, space
            appendIrSegment(segs, true, T);
            appendIrSegment(segs, false, T);
            // Mode bits (0, 0, 0): 3x space, mark
            for (int i = 0; i < 3; i++) {
                appendIrSegment(segs, false, T);
                appendIrSegment(segs, true, T);
            }
            // Trailer / Toggle bit (double width 2T)
            if (toggle) {
                appendIrSegment(segs, true, 2 * T);
                appendIrSegment(segs, false, 2 * T);
            } else {
                appendIrSegment(segs, false, 2 * T);
                appendIrSegment(segs, true, 2 * T);
            }
            // Address (8 bits MSB -> LSB)
            for (int b = 7; b >= 0; b--) {
                boolean one = ((address >> b) & 1) != 0;
                appendIrSegment(segs, one, T);
                appendIrSegment(segs, !one, T);
            }
            // Command (8 bits MSB -> LSB)
            for (int b = 7; b >= 0; b--) {
                boolean one = ((command >> b) & 1) != 0;
                appendIrSegment(segs, one, T);
                appendIrSegment(segs, !one, T);
            }
            // Frame gap / trailing silence
            appendIrSegment(segs, false, (frame < nFrames - 1) ? 75000 : (6 * T));
        }
        return toIntArray(segs);
    }

    private static int[] buildRc5Pattern(int address, int command, boolean toggle) {
        final int T = 889;
        List<Integer> segs = new ArrayList<Integer>(64);
        int s2 = (command < 64) ? 1 : 0;
        int t = toggle ? 1 : 0;
        int data = (1 << 13) | (s2 << 12) | (t << 11) | ((address & 0x1F) << 6) | (command & 0x3F);
        for (int frame = 0; frame < 2; frame++) {
            for (int b = 13; b >= 0; b--) {
                boolean one = ((data >> b) & 1) != 0;
                if (one) {
                    appendIrSegment(segs, false, T);
                    appendIrSegment(segs, true, T);
                } else {
                    appendIrSegment(segs, true, T);
                    appendIrSegment(segs, false, T);
                }
            }
            appendIrSegment(segs, false, (frame == 0) ? 89000 : (6 * T));
        }
        return toIntArray(segs);
    }

    private static String quoteJs(String s) {
        String quoted = JSONObject.quote(s != null ? s : "");
        return quoted.replace("\u2028", "\\u2028").replace("\u2029", "\\u2029");
    }

    private static String jsonEscape(String s) {
        return quoteJs(s);
    }

    boolean isVoiceProximityEnabled() {
        return prefs.getBoolean(KEY_VOICE_PROXIMITY, true);
    }

    boolean isVoiceListening() {
        return voiceListening;
    }

    void notifyVoiceError(String message, String source) {
        emitVoiceState("error", message, "[]", source);
    }

    void notifyPhoneMicError(String message) {
        emitPhoneMicEvent("error", message);
    }

    private void emitPhoneMicEvent(String state, String message) {
        if (destroyed || webView == null) return;
        String script = "if (typeof window.onNativePhoneMicEvent === 'function') { window.onNativePhoneMicEvent("
                + quoteJs(state != null ? state : "") + ", "
                + quoteJs(message != null ? message : "") + "); }";
        postJs(script);
    }

    private void cancelPendingVoiceStart() {
        Runnable r = pendingVoiceStartRunnable;
        pendingVoiceStartRunnable = null;
        if (r != null) {
            mainHandler.removeCallbacks(r);
        }
    }

    @JavascriptInterface
    public boolean startPhoneMic() {
        if (destroyed) return false;
        cancelPendingVoiceStart();
        resumePhoneMicAfterVoice = false;
        mainHandler.removeCallbacks(resumePhoneMicRunnable);
        if (appContext.checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) {
            if (activity instanceof MainActivity) {
                ((MainActivity) activity).requestRecordAudioPermission("phonemic");
            } else {
                emitPhoneMicEvent("error", "Falta permiso de micrófono");
            }
            return false;
        }
        if (voiceListening) {
            final String prevSource = activeVoiceSource;
            voiceListening = false;
            if (Looper.myLooper() == Looper.getMainLooper()) {
                destroySpeechRecognizerInternal();
                emitVoiceState("idle", "", "[]", prevSource);
            } else {
                final CountDownLatch latch = new CountDownLatch(1);
                mainHandler.post(new Runnable() {
                    @Override
                    public void run() {
                        try {
                            destroySpeechRecognizerInternal();
                            emitVoiceState("idle", "", "[]", prevSource);
                        } finally {
                            latch.countDown();
                        }
                    }
                });
                try {
                    latch.await(300L, TimeUnit.MILLISECONDS);
                } catch (InterruptedException ignored) {
                }
            }
        }
        if (phoneMicStreamer == null) {
            emitPhoneMicEvent("error", "No se pudo iniciar micrófono");
            return false;
        }
        return phoneMicStreamer.start(getServerUrl());
    }

    @JavascriptInterface
    public void stopPhoneMic() {
        resumePhoneMicAfterVoice = false;
        suppressNextPhoneMicToast = false;
        mainHandler.removeCallbacks(resumePhoneMicRunnable);
        if (phoneMicStreamer != null) {
            phoneMicStreamer.stop();
        }
    }

    @JavascriptInterface
    public boolean isPhoneMicActive() {
        return phoneMicStreamer != null && phoneMicStreamer.isActive();
    }

    private void emitVoiceState(String state, String text, String candidatesJsonArray, String source) {
        if (destroyed) return;
        String cands = (candidatesJsonArray != null && !candidatesJsonArray.isEmpty()) ? candidatesJsonArray : "[]";
        postJs("if(window.__onVoiceState)window.__onVoiceState("
                + jsonEscape(state) + ","
                + jsonEscape(text) + ","
                + cands + ","
                + jsonEscape(source) + ");");
    }

    private void destroySpeechRecognizerInternal() {
        SpeechRecognizer sr = speechRecognizer;
        speechRecognizer = null;
        if (sr != null) {
            try {
                sr.cancel();
            } catch (Exception ignored) {
            }
            try {
                sr.destroy();
            } catch (Exception ignored) {
            }
        }
    }

    private static String mapVoiceError(int error) {
        switch (error) {
            case SpeechRecognizer.ERROR_NO_MATCH:
                return "No se entendió el comando";
            case SpeechRecognizer.ERROR_SPEECH_TIMEOUT:
                return "No se escuchó voz";
            case SpeechRecognizer.ERROR_NETWORK:
            case SpeechRecognizer.ERROR_NETWORK_TIMEOUT:
                return "Sin conexión para reconocimiento de voz";
            case SpeechRecognizer.ERROR_INSUFFICIENT_PERMISSIONS:
                return "Falta permiso de micrófono";
            case SpeechRecognizer.ERROR_AUDIO:
                return "Error de micrófono";
            case SpeechRecognizer.ERROR_RECOGNIZER_BUSY:
                return "Reconocedor de voz ocupado";
            case SpeechRecognizer.ERROR_SERVER:
                return "Error del servicio de voz";
            case SpeechRecognizer.ERROR_CLIENT:
                return "Reconocimiento cancelado";
            default:
                return "Error de reconocimiento de voz";
        }
    }

    @JavascriptInterface
    public boolean isVoiceAvailable() {
        try {
            return SpeechRecognizer.isRecognitionAvailable(appContext);
        } catch (Exception ignored) {
            return false;
        }
    }

    @JavascriptInterface
    public void setVoiceTriggers(boolean proximityEnabled, boolean doubleTapEnabled) {
        prefs.edit()
                .putBoolean(KEY_VOICE_PROXIMITY, proximityEnabled)
                .putBoolean(KEY_VOICE_DOUBLE_TAP, doubleTapEnabled)
                .apply();
        if (destroyed || activity == null) return;
        activity.runOnUiThread(new Runnable() {
            @Override
            public void run() {
                if (destroyed || activity.isFinishing()) return;
                if (activity instanceof MainActivity) {
                    ((MainActivity) activity).syncProximitySensor();
                }
            }
        });
    }

    @JavascriptInterface
    public String getVoiceTriggersJson() {
        boolean prox = isVoiceProximityEnabled();
        boolean dbl = prefs.getBoolean(KEY_VOICE_DOUBLE_TAP, true);
        return "{\"proximity\":" + prox + ",\"doubleTap\":" + dbl + "}";
    }

    @JavascriptInterface
    public boolean startVoiceCommand(String source) {
        final String src = (source != null && !source.trim().isEmpty()) ? source.trim() : "manual";
        if (destroyed) return false;
        if (!isVoiceAvailable()) {
            emitVoiceState("error", "Reconocimiento de voz no disponible", "[]", src);
            return false;
        }
        if (appContext.checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) {
            if (activity instanceof MainActivity) {
                ((MainActivity) activity).requestRecordAudioPermission(src);
            } else {
                emitVoiceState("error", "Falta permiso de micrófono", "[]", src);
            }
            return false;
        }
        cancelPendingVoiceStart();
        final boolean pausedPhoneMic = isPhoneMicActive() || resumePhoneMicAfterVoice;
        if (pausedPhoneMic) {
            mainHandler.removeCallbacks(resumePhoneMicRunnable);
            resumePhoneMicAfterVoice = true;
            suppressNextPhoneMicToast = false;
            if (phoneMicStreamer != null) {
                phoneMicStreamer.stop();
            }
        }

        final Runnable startTask = new Runnable() {
            @Override
            public void run() {
                if (pendingVoiceStartRunnable == this) {
                    pendingVoiceStartRunnable = null;
                }
                if (destroyed) return;
                destroySpeechRecognizerInternal();
                activeVoiceSource = src;
                voiceListening = true;
                final SpeechRecognizer sr;
                try {
                    sr = SpeechRecognizer.createSpeechRecognizer(appContext);
                } catch (Exception e) {
                    voiceListening = false;
                    emitVoiceState("error", "No se pudo iniciar el micrófono", "[]", src);
                    scheduleResumePhoneMicIfNeeded();
                    return;
                }
                speechRecognizer = sr;
                sr.setRecognitionListener(new RecognitionListener() {
                    @Override
                    public void onReadyForSpeech(Bundle params) {
                        if (destroyed || sr != speechRecognizer) return;
                        emitVoiceState("listening", "", "[]", activeVoiceSource);
                    }

                    @Override
                    public void onBeginningOfSpeech() {
                    }

                    @Override
                    public void onRmsChanged(float rmsdB) {
                    }

                    @Override
                    public void onBufferReceived(byte[] buffer) {
                    }

                    @Override
                    public void onEndOfSpeech() {
                    }

                    @Override
                    public void onError(int error) {
                        if (destroyed || sr != speechRecognizer) return;
                        String s = activeVoiceSource;
                        voiceListening = false;
                        destroySpeechRecognizerInternal();
                        emitVoiceState("error", mapVoiceError(error), "[]", s);
                        scheduleResumePhoneMicIfNeeded();
                    }

                    @Override
                    public void onResults(Bundle results) {
                        if (destroyed || sr != speechRecognizer) return;
                        String s = activeVoiceSource;
                        ArrayList<String> matches = (results != null)
                                ? results.getStringArrayList(SpeechRecognizer.RESULTS_RECOGNITION)
                                : null;
                        JSONArray arr = new JSONArray();
                        String top = "";
                        if (matches != null) {
                            for (int i = 0; i < matches.size() && arr.length() < 6; i++) {
                                String item = matches.get(i);
                                if (item == null) continue;
                                String trimmed = item.trim();
                                if (trimmed.isEmpty()) continue;
                                if (top.isEmpty()) top = trimmed;
                                arr.put(trimmed);
                            }
                        }
                        voiceListening = false;
                        destroySpeechRecognizerInternal();
                        if (top.isEmpty()) {
                            emitVoiceState("error", "No se entendió el comando", "[]", s);
                        } else {
                            String arrJson = arr.toString()
                                    .replace("\u2028", "\\u2028")
                                    .replace("\u2029", "\\u2029");
                            emitVoiceState("result", top, arrJson, s);
                        }
                        scheduleResumePhoneMicIfNeeded();
                    }

                    @Override
                    public void onPartialResults(Bundle partialResults) {
                        if (destroyed || sr != speechRecognizer) return;
                        ArrayList<String> matches = (partialResults != null)
                                ? partialResults.getStringArrayList(SpeechRecognizer.RESULTS_RECOGNITION)
                                : null;
                        if (matches != null && !matches.isEmpty()) {
                            String first = matches.get(0);
                            if (first != null && !first.trim().isEmpty()) {
                                emitVoiceState("partial", first.trim(), "[]", activeVoiceSource);
                            }
                        }
                    }

                    @Override
                    public void onEvent(int eventType, Bundle params) {
                    }
                });

                vibrate("voice_soft");

                Intent intent = new Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH);
                intent.putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL, RecognizerIntent.LANGUAGE_MODEL_FREE_FORM);
                intent.putExtra(RecognizerIntent.EXTRA_LANGUAGE, "es-AR");
                intent.putExtra(RecognizerIntent.EXTRA_LANGUAGE_PREFERENCE, "es-AR");
                intent.putExtra(RecognizerIntent.EXTRA_PARTIAL_RESULTS, true);
                intent.putExtra(RecognizerIntent.EXTRA_MAX_RESULTS, 6);
                intent.putExtra(RecognizerIntent.EXTRA_SPEECH_INPUT_COMPLETE_SILENCE_LENGTH_MILLIS, 1300L);
                intent.putExtra(RecognizerIntent.EXTRA_SPEECH_INPUT_POSSIBLY_COMPLETE_SILENCE_LENGTH_MILLIS, 1100L);

                try {
                    sr.startListening(intent);
                } catch (Exception e) {
                    voiceListening = false;
                    destroySpeechRecognizerInternal();
                    emitVoiceState("error", "Error al iniciar reconocimiento de voz", "[]", src);
                    scheduleResumePhoneMicIfNeeded();
                }
            }
        };

        if (pausedPhoneMic) {
            pendingVoiceStartRunnable = startTask;
            mainHandler.postDelayed(startTask, 220L);
        } else if (Looper.myLooper() == Looper.getMainLooper()) {
            startTask.run();
        } else {
            pendingVoiceStartRunnable = startTask;
            mainHandler.post(startTask);
        }
        return true;
    }

    @JavascriptInterface
    public void stopVoiceCommand() {
        final boolean hadPending = (pendingVoiceStartRunnable != null);
        cancelPendingVoiceStart();
        Runnable stopTask = new Runnable() {
            @Override
            public void run() {
                boolean wasActive = voiceListening || hadPending || speechRecognizer != null;
                String s = activeVoiceSource;
                voiceListening = false;
                destroySpeechRecognizerInternal();
                if (!destroyed && wasActive) {
                    emitVoiceState("idle", "", "[]", s);
                }
                scheduleResumePhoneMicIfNeeded();
            }
        };
        if (Looper.myLooper() == Looper.getMainLooper()) {
            stopTask.run();
        } else {
            mainHandler.post(stopTask);
        }
    }
}
