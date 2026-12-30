package com.guillebrito.mando.hub;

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
import android.media.AudioAttributes;
import android.media.AudioFormat;
import android.media.AudioManager;
import android.media.AudioRecord;
import android.media.AudioTrack;
import android.media.MediaRecorder;
import android.net.ConnectivityManager;
import android.net.Network;
import android.net.NetworkCapabilities;
import android.net.NetworkInfo;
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
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.net.URLEncoder;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Collections;
import java.util.Comparator;
import java.util.HashSet;
import java.util.List;
import java.util.Locale;
import java.util.Set;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.LinkedBlockingQueue;
import java.util.concurrent.RejectedExecutionException;
import java.util.concurrent.ThreadPoolExecutor;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicBoolean;
import java.util.concurrent.atomic.AtomicInteger;
import java.util.concurrent.atomic.AtomicLong;
import java.util.zip.GZIPInputStream;

/**
 * JavascriptInterface exposed to WebView as window.MandoNative.
 */
public class MandoBridge {

    static final String PREFS_NAME = "mando_hub_prefs";
    private static final String KEY_BRIGHTNESS = "screen_brightness";
    private static final String KEY_AUTO_BRIGHT_SCALE = "auto_brightness_scale";
    private static final String KEY_DISCONNECT_SLEEP = "disconnect_sleep_sec";
    private static final String KEY_TV_AUTO_OFF_PENDING_WAKE = "tv_auto_off_pending_wake";
    private static final String KEY_TV_SUPPRESS_OFF = "tv_suppress_off_until_reconnect";
    private static final String KEY_VOICE_PROXIMITY = "voice_proximity_enabled";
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
    static final String KEY_AC_POWER = "ac_state_power";
    static final String KEY_AC_MODE = "ac_state_mode";
    static final String KEY_AC_TEMP = "ac_state_temp";
    static final String KEY_AC_FAN = "ac_state_fan";
    static final String KEY_AC_SWING = "ac_state_swing";
    static final String KEY_AC_TURBO = "ac_state_turbo";
    static final String KEY_AC_SLEEP = "ac_state_sleep";
    static final String KEY_AC_LIGHT = "ac_state_light";
    static final String KEY_AC_XFAN = "ac_state_xfan";
    static final String EXTRA_TIMER_ID = "ac_timer_id";
    static final int MAX_AC_TIMERS = 10;
    private static final long AC_TIMER_PRUNE_GRACE_MS = 20000L;
    static final int AC_TIMER_REQ_CODE_MIN = 4100;
    static final int AC_TIMER_REQ_CODE_MAX = 4199;
    static final Object acTimersLock = new Object();
    static final Object acStateLock = new Object();
    private static final int AC_TIMER_REQ_CODE = 4071;
    private static final String USB_SERVER_URL = "http://127.0.0.1:8080";
    private static final String USER_AGENT = "Mando-Android/1.0";
    private static final int MAX_RESPONSE_BYTES = 10 * 1024 * 1024;
    private static final long REMOTE_EXPIRY_CHECK_DELAY_MS = HubServerService.REMOTE_ACTIVE_TTL_MS + 500L;

    private static volatile MandoBridge activeInstance = null;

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
    private final ExecutorService irPool = Executors.newSingleThreadExecutor();
    private final AtomicInteger irBurstGen = new AtomicInteger(0);
    private final Object irAutoLock = new Object();
    private String lastAutoIrAction = "";
    private long lastAutoIrElapsedMs = 0L;
    private final Handler mainHandler = new Handler(Looper.getMainLooper());
    private SpeechRecognizer speechRecognizer;
    private PhoneMicStreamer phoneMicStreamer;
    private volatile boolean voiceListening = false;
    private volatile boolean pcOnlineHint = false;
    private final AtomicBoolean pcVoiceCancel = new AtomicBoolean(false);
    private final AtomicInteger pcVoiceGen = new AtomicInteger(0);
    private volatile Thread pcVoiceThread = null;
    private volatile Runnable pendingVoiceStartRunnable = null;
    private volatile String activeVoiceSource = "";
    private volatile boolean resumePhoneMicAfterVoice = false;
    private volatile boolean suppressNextPhoneMicToast = false;
    private final Runnable phoneMicServiceStopCallback = new Runnable() {
        @Override
        public void run() {
            stopPhoneMic();
        }
    };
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
    private volatile boolean lastPushedRemoteConnected = false;
    private final Runnable remoteClientExpiryRunnable = new Runnable() {
        @Override
        public void run() {
            if (destroyed || webView == null) return;
            boolean active = HubServerService.isRemoteClientActive();
            if (!active) {
                if (lastPushedRemoteConnected) {
                    pushRemoteClientStateInternal(false);
                }
            } else {
                mainHandler.removeCallbacks(this);
                mainHandler.postDelayed(this, REMOTE_EXPIRY_CHECK_DELAY_MS);
            }
        }
    };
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

    public MandoBridge(Activity activity, WebView webView) {
        this.activity = activity;
        this.appContext = activity.getApplicationContext();
        this.webView = webView;
        activeInstance = this;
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
                    PhoneMicService.stop(appContext);
                }
                emitPhoneMicEvent(state, message);
            }
        });
        PhoneMicService.setStopCallback(phoneMicServiceStopCallback);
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
        if (activeInstance == this) {
            activeInstance = null;
        }
        cancelPendingVoiceStart();
        pcVoiceCancel.set(true);
        pcVoiceGen.incrementAndGet();
        PhoneMicService.clearStopCallback(phoneMicServiceStopCallback);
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
        String healthStr = mapBatteryHealth(rawHealth);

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

    public static String mapBatteryHealth(int rawHealth) {
        switch (rawHealth) {
            case BatteryManager.BATTERY_HEALTH_GOOD:
                return "good";
            case BatteryManager.BATTERY_HEALTH_OVERHEAT:
                return "overheat";
            case BatteryManager.BATTERY_HEALTH_DEAD:
                return "dead";
            case BatteryManager.BATTERY_HEALTH_OVER_VOLTAGE:
                return "over_voltage";
            case BatteryManager.BATTERY_HEALTH_COLD:
                return "cold";
            case BatteryManager.BATTERY_HEALTH_UNSPECIFIED_FAILURE:
                return "failure";
            default:
                return "unknown";
        }
    }

    public static JSONObject getHubBatteryJsonObject(Context ctx) {
        JSONObject obj = new JSONObject();
        try {
            Intent statusIntent = null;
            if (ctx != null) {
                IntentFilter filter = new IntentFilter(Intent.ACTION_BATTERY_CHANGED);
                statusIntent = ctx.getApplicationContext().registerReceiver(null, filter);
            }
            if (statusIntent == null) {
                obj.put("level", -1);
                obj.put("tempC", JSONObject.NULL);
                obj.put("charging", false);
                obj.put("health", "unknown");
                return obj;
            }
            int level = extractBatteryPct(statusIntent);
            boolean charging = isBatteryCharging(statusIntent);
            int rawHealth = statusIntent.getIntExtra(BatteryManager.EXTRA_HEALTH, BatteryManager.BATTERY_HEALTH_UNKNOWN);
            String health = mapBatteryHealth(rawHealth);
            int rawTemp = statusIntent.getIntExtra(BatteryManager.EXTRA_TEMPERATURE, Integer.MIN_VALUE);
            obj.put("level", level);
            if (rawTemp != Integer.MIN_VALUE && rawTemp > -500 && rawTemp < 1500) {
                obj.put("tempC", rawTemp / 10.0);
            } else {
                obj.put("tempC", JSONObject.NULL);
            }
            obj.put("charging", charging);
            obj.put("health", health);
        } catch (Exception ignored) {
            try {
                obj.put("level", -1);
                obj.put("tempC", JSONObject.NULL);
                obj.put("charging", false);
                obj.put("health", "unknown");
            } catch (Exception ignored2) {
            }
        }
        return obj;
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

    @SuppressWarnings("deprecation")
    private Vibrator getVibrator() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
            VibratorManager vm = (VibratorManager) appContext.getSystemService(Context.VIBRATOR_MANAGER_SERVICE);
            return vm != null ? vm.getDefaultVibrator() : null;
        }
        return (Vibrator) appContext.getSystemService(Context.VIBRATOR_SERVICE);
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

    @JavascriptInterface
    public String getServerUrl() {
        return USB_SERVER_URL;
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

    public static boolean hasIrEmitterStatic(Context ctx) {
        if (ctx == null) return false;
        try {
            ConsumerIrManager ir = (ConsumerIrManager) ctx.getApplicationContext().getSystemService(Context.CONSUMER_IR_SERVICE);
            return ir != null && ir.hasIrEmitter();
        } catch (Exception ignored) {
            return false;
        }
    }

    @JavascriptInterface
    public boolean hasIrEmitter() {
        return hasIrEmitterStatic(appContext);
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
                            wl = pm.newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "mando:tv_ir_burst");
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

    public static boolean sendTvAutoPowerStatic(Context ctx, String action) {
        if (ctx == null || action == null) return false;
        final String act = action.trim().toLowerCase(Locale.US);
        if (!"off".equals(act) && !"on".equals(act)) return false;
        final Context appCtx = ctx.getApplicationContext();
        if (!hasIrEmitterStatic(appCtx)) return false;
        final String irMode = "off".equals(act) ? "rc6_off" : "on";
        final int count = "off".equals(act) ? 3 : 4;
        final long intervalMs = "off".equals(act) ? 650L : 700L;
        for (int i = 0; i < count; i++) {
            sendTvIrStatic(appCtx, irMode);
            if (i < count - 1) {
                try {
                    Thread.sleep(intervalMs);
                } catch (InterruptedException ie) {
                    break;
                }
            }
        }
        return true;
    }

    public static boolean sendTvIrStatic(Context ctx, String mode) {
        if (ctx == null) return false;
        Context appCtx = ctx.getApplicationContext();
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

    public static JSONObject getAcStateStatic(Context ctx) {
        JSONObject obj = new JSONObject();
        try {
            if (ctx == null) {
                obj.put("power", false);
                obj.put("mode", 1);
                obj.put("temp", 24);
                obj.put("fan", 0);
                obj.put("swing", false);
                obj.put("turbo", false);
                obj.put("sleep", false);
                obj.put("light", true);
                obj.put("xfan", false);
                return obj;
            }
            synchronized (acStateLock) {
                SharedPreferences sp = ctx.getApplicationContext().getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE);
                obj.put("power", sp.getBoolean(KEY_AC_POWER, false));
                obj.put("mode", Math.max(0, Math.min(4, sp.getInt(KEY_AC_MODE, 1))));
                obj.put("temp", Math.max(16, Math.min(30, sp.getInt(KEY_AC_TEMP, 24))));
                obj.put("fan", Math.max(0, Math.min(3, sp.getInt(KEY_AC_FAN, 0))));
                obj.put("swing", sp.getBoolean(KEY_AC_SWING, false));
                obj.put("turbo", sp.getBoolean(KEY_AC_TURBO, false));
                obj.put("sleep", sp.getBoolean(KEY_AC_SLEEP, false));
                obj.put("light", sp.getBoolean(KEY_AC_LIGHT, true));
                obj.put("xfan", sp.getBoolean(KEY_AC_XFAN, false));
            }
        } catch (Exception ignored) {
        }
        return obj;
    }

    public static JSONObject saveAcStateStatic(
            Context ctx,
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
        JSONObject obj = new JSONObject();
        try {
            if (ctx != null) {
                synchronized (acStateLock) {
                    SharedPreferences sp = ctx.getApplicationContext().getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE);
                    sp.edit()
                            .putBoolean(KEY_AC_POWER, powerOn)
                            .putInt(KEY_AC_MODE, m)
                            .putInt(KEY_AC_TEMP, t)
                            .putInt(KEY_AC_FAN, f)
                            .putBoolean(KEY_AC_SWING, swing)
                            .putBoolean(KEY_AC_TURBO, turbo)
                            .putBoolean(KEY_AC_SLEEP, sleep)
                            .putBoolean(KEY_AC_LIGHT, light)
                            .putBoolean(KEY_AC_XFAN, xfan)
                            .commit();
                }
            }
            obj.put("power", powerOn);
            obj.put("mode", m);
            obj.put("temp", t);
            obj.put("fan", f);
            obj.put("swing", swing);
            obj.put("turbo", turbo);
            obj.put("sleep", sleep);
            obj.put("light", light);
            obj.put("xfan", xfan);
        } catch (Exception ignored) {
        }
        return obj;
    }

    @JavascriptInterface
    public String getAcStateJson() {
        return getAcStateStatic(appContext).toString();
    }

    public static boolean sendAcGreeFullStatic(
            Context ctx,
            boolean powerOn,
            int mode,
            int tempC,
            int fan,
            boolean swing,
            boolean turbo,
            boolean sleep,
            boolean light,
            boolean xfan) {
        if (ctx == null) return false;
        Context appCtx = ctx.getApplicationContext();
        synchronized (irTransmitLock) {
            try {
                ConsumerIrManager ir = (ConsumerIrManager) appCtx.getSystemService(Context.CONSUMER_IR_SERVICE);
                if (ir == null || !ir.hasIrEmitter()) return false;
                int[] pattern = buildKelvinator128Pattern(powerOn, mode, tempC, fan, swing, turbo, sleep, light, xfan);
                ir.transmit(38000, pattern);
                saveAcStateStatic(appCtx, powerOn, mode, tempC, fan, swing, turbo, sleep, light, xfan);
                return true;
            } catch (Exception ignored) {
                return false;
            }
        }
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
        return sendAcGreeFullStatic(appContext, powerOn, mode, tempC, fan, swing, turbo, sleep, light, xfan);
    }

    public static boolean sendAcGreePingStatic(Context ctx, boolean keepPowerOn) {
        if (ctx == null) return false;
        Context appCtx = ctx.getApplicationContext();
        JSONObject cur = getAcStateStatic(appCtx);
        int mode = Math.max(0, Math.min(4, cur.optInt("mode", 1)));
        int tempC = Math.max(16, Math.min(30, cur.optInt("temp", 24)));
        int fan = Math.max(0, Math.min(3, cur.optInt("fan", 0)));
        boolean swing = cur.optBoolean("swing", false);
        boolean turbo = cur.optBoolean("turbo", false);
        boolean sleep = cur.optBoolean("sleep", false);
        boolean light = cur.optBoolean("light", true);
        boolean xfan = cur.optBoolean("xfan", false);
        synchronized (irTransmitLock) {
            try {
                ConsumerIrManager ir = (ConsumerIrManager) appCtx.getSystemService(Context.CONSUMER_IR_SERVICE);
                if (ir == null || !ir.hasIrEmitter()) return false;
                int[] pattern = buildKelvinator128Pattern(keepPowerOn, mode, tempC, fan, swing, turbo, sleep, light, xfan);
                ir.transmit(38000, pattern);
                return true;
            } catch (Exception ignored) {
                return false;
            }
        }
    }

    @JavascriptInterface
    public boolean sendAcGreePing(boolean keepPowerOn) {
        return sendAcGreePingStatic(appContext, keepPowerOn);
    }

    private static final int AC_CONFIRM_MAX_ATTEMPTS = 4;
    private static final int AC_CONFIRM_SAMPLE_RATE = 44100;
    private static final int AC_CONFIRM_WIN_SAMPLES = 882;  // 20 ms
    private static final int AC_CONFIRM_HOP_SAMPLES = 441;  // 10 ms
    private static final double AC_CONFIRM_COEFF_4K = 2.0 * Math.cos(2.0 * Math.PI * 3998.0 / AC_CONFIRM_SAMPLE_RATE);
    private static final double AC_CONFIRM_COEFF_LO = 2.0 * Math.cos(2.0 * Math.PI * 3400.0 / AC_CONFIRM_SAMPLE_RATE);
    private static final double AC_CONFIRM_COEFF_HI = 2.0 * Math.cos(2.0 * Math.PI * 4600.0 / AC_CONFIRM_SAMPLE_RATE);
    private static final AtomicLong acSendGen = new AtomicLong(0L);
    private static final AtomicBoolean acSendCancel = new AtomicBoolean(false);

    public static class AcSendResult {
        public boolean irSent;
        public boolean confirmed;
        public boolean cancelled;
        public boolean noMic;
        public int attempts;
    }

    private static double goertzelAmp(short[] samples, int offset, int count, double coeff) {
        double q1 = 0.0;
        double q2 = 0.0;
        int end = offset + count;
        for (int i = offset; i < end; i++) {
            double q0 = coeff * q1 - q2 + samples[i];
            q2 = q1;
            q1 = q0;
        }
        double power = q1 * q1 + q2 * q2 - q1 * q2 * coeff;
        return Math.sqrt(Math.max(power, 1.0));
    }

    private static void emitAcSendStateStatic(final String state, final int attempt, final int maxAttempts, final String label, final boolean powerOn) {
        final MandoBridge inst = activeInstance;
        if (inst == null || inst.destroyed) return;
        inst.postJs("if(window.__onAcSendState)window.__onAcSendState("
                + jsonEscape(state) + ","
                + attempt + ","
                + maxAttempts + ","
                + jsonEscape(label != null ? label : "") + ","
                + powerOn + ");");
    }

    private static boolean isActiveMicBusyStatic() {
        MandoBridge inst = activeInstance;
        if (inst == null || inst.destroyed) return false;
        return inst.isPhoneMicActive() || inst.voiceListening;
    }

    public static void cancelAcSendStatic() {
        acSendCancel.set(true);
        acSendGen.incrementAndGet();
        emitAcSendStateStatic("cancelled", 0, AC_CONFIRM_MAX_ATTEMPTS, "", false);
    }

    @JavascriptInterface
    public void cancelAcSend() {
        cancelAcSendStatic();
    }

    public static AcSendResult sendAcGreeWithBeepRetrySync(
            Context ctx,
            boolean powerOn,
            int mode,
            int tempC,
            int fan,
            boolean swing,
            boolean turbo,
            boolean sleep,
            boolean light,
            boolean xfan,
            int maxAttempts,
            String label,
            boolean notifyUi) {
        final AcSendResult res = new AcSendResult();
        if (ctx == null) return res;
        final Context appCtx = ctx.getApplicationContext();
        final int tries = Math.max(1, Math.min(6, maxAttempts));
        final long myGen = acSendGen.incrementAndGet();
        acSendCancel.set(false);

        final ConsumerIrManager ir;
        try {
            ir = (ConsumerIrManager) appCtx.getSystemService(Context.CONSUMER_IR_SERVICE);
        } catch (Exception ignored) {
            return res;
        }
        if (ir == null || !ir.hasIrEmitter()) {
            return res;
        }

        final int[] pattern = buildKelvinator128Pattern(powerOn, mode, tempC, fan, swing, turbo, sleep, light, xfan);
        final String safeLabel = (label != null && !label.trim().isEmpty())
                ? label.trim()
                : (powerOn ? "Encender aire" : "Apagar aire");

        boolean hasMicPerm = appCtx.checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED;
        AudioRecord recorder = null;
        if (hasMicPerm && !isActiveMicBusyStatic()) {
            int minBuf = AudioRecord.getMinBufferSize(
                    AC_CONFIRM_SAMPLE_RATE, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT);
            if (minBuf <= 0) minBuf = 8820;
            int bufSize = Math.max(minBuf * 2, 17640);
            int[] sources = (Build.VERSION.SDK_INT >= Build.VERSION_CODES.N)
                    ? new int[]{ MediaRecorder.AudioSource.UNPROCESSED, MediaRecorder.AudioSource.MIC }
                    : new int[]{ MediaRecorder.AudioSource.MIC };
            for (int s : sources) {
                try {
                    AudioRecord candidate = new AudioRecord(
                            s, AC_CONFIRM_SAMPLE_RATE, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT, bufSize);
                    if (candidate.getState() == AudioRecord.STATE_INITIALIZED) {
                        recorder = candidate;
                        break;
                    }
                    candidate.release();
                } catch (Exception ignored) {
                }
            }
        }

        if (recorder == null) {
            synchronized (irTransmitLock) {
                try {
                    ir.transmit(38000, pattern);
                    saveAcStateStatic(appCtx, powerOn, mode, tempC, fan, swing, turbo, sleep, light, xfan);
                    res.irSent = true;
                    res.noMic = true;
                    res.attempts = 1;
                } catch (Exception ignored) {
                }
            }
            if (notifyUi && res.irSent) {
                emitAcSendStateStatic("sent_no_mic", 1, tries, safeLabel, powerOn);
            }
            return res;
        }

        short[] hopBuf = new short[AC_CONFIRM_HOP_SAMPLES];
        short[] winBuf = new short[AC_CONFIRM_WIN_SAMPLES];
        boolean winFilled = false;
        int samplesReadTotal = 0;

        try {
            recorder.startRecording();

            // 1) Measure ~250 ms baseline (ignore first 80 ms settle)
            List<Double> baseAmps = new ArrayList<Double>(24);
            double baseMax4k = 0.0;
            long baseStartMs = System.currentTimeMillis();
            while (System.currentTimeMillis() - baseStartMs < 260L) {
                if (acSendCancel.get() || acSendGen.get() != myGen) {
                    res.cancelled = true;
                    break;
                }
                int n = recorder.read(hopBuf, 0, hopBuf.length);
                if (n <= 0) break;
                samplesReadTotal += n;
                if (n >= AC_CONFIRM_HOP_SAMPLES) {
                    System.arraycopy(winBuf, AC_CONFIRM_HOP_SAMPLES, winBuf, 0, AC_CONFIRM_HOP_SAMPLES);
                    System.arraycopy(hopBuf, 0, winBuf, AC_CONFIRM_HOP_SAMPLES, AC_CONFIRM_HOP_SAMPLES);
                    if (samplesReadTotal >= AC_CONFIRM_WIN_SAMPLES) winFilled = true;
                }
                long elapsedMs = (samplesReadTotal * 1000L) / AC_CONFIRM_SAMPLE_RATE;
                if (winFilled && elapsedMs >= 80L) {
                    double a4k = goertzelAmp(winBuf, 0, AC_CONFIRM_WIN_SAMPLES, AC_CONFIRM_COEFF_4K);
                    baseAmps.add(a4k);
                    if (a4k > baseMax4k) baseMax4k = a4k;
                }
            }

            double baseMed4k = 600.0;
            if (!baseAmps.isEmpty()) {
                Collections.sort(baseAmps);
                baseMed4k = baseAmps.get(baseAmps.size() / 2);
            }
            double minAmpThresh = Math.max(baseMed4k * 4.0, 2200.0);
            double maxFloorThresh = baseMax4k * 1.9;

            // 2) Attempt IR transmit + Goertzel 3998 Hz confirmation loop
            for (int attempt = 1; attempt <= tries && !res.cancelled; attempt++) {
                if (acSendCancel.get() || acSendGen.get() != myGen) {
                    res.cancelled = true;
                    break;
                }
                res.attempts = attempt;
                if (notifyUi) {
                    emitAcSendStateStatic("sending", attempt, tries, safeLabel, powerOn);
                }

                final boolean[] txDone = new boolean[]{ false };
                Thread txThread = new Thread(new Runnable() {
                    @Override
                    public void run() {
                        try {
                            synchronized (irTransmitLock) {
                                ir.transmit(38000, pattern);
                            }
                            res.irSent = true;
                        } catch (Exception ignored) {
                        } finally {
                            txDone[0] = true;
                        }
                    }
                }, "AcConfirmTx");
                txThread.start();

                int consecutiveHits = 0;
                long listenStartMs = System.currentTimeMillis();
                while ((System.currentTimeMillis() - listenStartMs) < 650L) {
                    if (acSendCancel.get() || acSendGen.get() != myGen) {
                        res.cancelled = true;
                        break;
                    }
                    int n = recorder.read(hopBuf, 0, hopBuf.length);
                    if (n <= 0) break;
                    if (n >= AC_CONFIRM_HOP_SAMPLES) {
                        System.arraycopy(winBuf, AC_CONFIRM_HOP_SAMPLES, winBuf, 0, AC_CONFIRM_HOP_SAMPLES);
                        System.arraycopy(hopBuf, 0, winBuf, AC_CONFIRM_HOP_SAMPLES, AC_CONFIRM_HOP_SAMPLES);
                        winFilled = true;
                    }
                    long postMs = System.currentTimeMillis() - listenStartMs;
                    if (winFilled && postMs >= 100L) {
                        double a4k = goertzelAmp(winBuf, 0, AC_CONFIRM_WIN_SAMPLES, AC_CONFIRM_COEFF_4K);
                        double aLo = goertzelAmp(winBuf, 0, AC_CONFIRM_WIN_SAMPLES, AC_CONFIRM_COEFF_LO);
                        double aHi = goertzelAmp(winBuf, 0, AC_CONFIRM_WIN_SAMPLES, AC_CONFIRM_COEFF_HI);
                        double sideMax = Math.max(aLo, aHi);
                        boolean hit = (a4k >= minAmpThresh)
                                && (a4k >= maxFloorThresh)
                                && (a4k >= sideMax * 2.6);
                        if (hit) {
                            consecutiveHits++;
                            if (consecutiveHits >= 3) {
                                res.confirmed = true;
                                break;
                            }
                        } else {
                            consecutiveHits = 0;
                        }
                    }
                }

                try {
                    txThread.join(400L);
                } catch (InterruptedException ignored) {
                }

                if (res.cancelled) {
                    break;
                }
                if (res.confirmed) {
                    saveAcStateStatic(appCtx, powerOn, mode, tempC, fan, swing, turbo, sleep, light, xfan);
                    break;
                }

                if (attempt < tries) {
                    long pauseStart = System.currentTimeMillis();
                    while ((System.currentTimeMillis() - pauseStart) < 320L) {
                        if (acSendCancel.get() || acSendGen.get() != myGen) {
                            res.cancelled = true;
                            break;
                        }
                        // Drain stale audio chunks during retry gap so next attempt starts fresh.
                        recorder.read(hopBuf, 0, hopBuf.length);
                    }
                }
            }
        } catch (Exception ignored) {
        } finally {
            try {
                recorder.stop();
            } catch (Exception ignored) {
            }
            try {
                recorder.release();
            } catch (Exception ignored) {
            }
        }

        if (notifyUi) {
            if (res.confirmed) {
                emitAcSendStateStatic("confirmed", res.attempts, tries, safeLabel, powerOn);
                MandoBridge inst = activeInstance;
                if (inst != null && !inst.destroyed) {
                    inst.vibrate("voice_soft");
                }
            } else if (res.cancelled) {
                if (acSendCancel.get()) {
                    emitAcSendStateStatic("cancelled", res.attempts, tries, safeLabel, powerOn);
                }
            } else {
                emitAcSendStateStatic("failed", res.attempts, tries, safeLabel, powerOn);
                MandoBridge inst = activeInstance;
                if (inst != null && !inst.destroyed) {
                    inst.vibrate("warn");
                }
            }
        }
        return res;
    }

    @JavascriptInterface
    public boolean sendAcGreeConfirmed(
            final boolean powerOn,
            final int mode,
            final int tempC,
            final int fan,
            final boolean swing,
            final boolean turbo,
            final boolean sleep,
            final boolean light,
            final boolean xfan,
            final String label) {
        if (!hasIrEmitterStatic(appContext)) return false;
        final Context appCtx = appContext;
        new Thread(new Runnable() {
            @Override
            public void run() {
                sendAcGreeWithBeepRetrySync(
                        appCtx, powerOn, mode, tempC, fan, swing, turbo, sleep, light, xfan,
                        AC_CONFIRM_MAX_ATTEMPTS, label, true);
            }
        }, "AcBeepConfirm").start();
        return true;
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

    private static boolean isTvTimerObj(JSONObject obj) {
        return obj != null && "tv".equalsIgnoreCase(obj.optString("target", "ac"));
    }

    private static JSONObject buildIrTimersStateJsonLocked(List<JSONObject> stored, long now, String filterTarget) {
        JSONObject root = new JSONObject();
        JSONArray arr = new JSONArray();
        int acCount = 0;
        int tvCount = 0;
        try {
            for (int i = 0; i < stored.size(); i++) {
                JSONObject src = stored.get(i);
                long trig = src.optLong("triggerAt", 0L);
                if (trig <= now) continue;
                boolean isTv = isTvTimerObj(src);
                if (isTv) tvCount++; else acCount++;
                if (filterTarget != null && !filterTarget.isEmpty()) {
                    if ("ac".equalsIgnoreCase(filterTarget) && isTv) continue;
                    if ("tv".equalsIgnoreCase(filterTarget) && !isTv) continue;
                }
                JSONObject copy = new JSONObject(src.toString());
                copy.put("target", isTv ? "tv" : "ac");
                long remSec = Math.max(0L, (trig - now) / 1000L);
                copy.put("remainingSec", remSec);
                arr.put(copy);
            }
            root.put("timers", arr);
            root.put("count", arr.length());
            root.put("acCount", acCount);
            root.put("tvCount", tvCount);
            if (arr.length() > 0) {
                JSONObject soonest = arr.getJSONObject(0);
                boolean sTv = isTvTimerObj(soonest);
                root.put("active", true);
                root.put("id", soonest.optString("id", ""));
                root.put("reqCode", soonest.optInt("reqCode", 0));
                root.put("target", sTv ? "tv" : "ac");
                root.put("action", soonest.optString("action", "off"));
                root.put("triggerAt", soonest.optLong("triggerAt", 0L));
                root.put("remainingSec", soonest.optLong("remainingSec", 0L));
                if (!sTv) {
                    root.put("mode", soonest.optInt("mode", 1));
                    root.put("temp", soonest.optInt("temp", 24));
                    root.put("fan", soonest.optInt("fan", 0));
                    root.put("swing", soonest.optBoolean("swing", false));
                    root.put("turbo", soonest.optBoolean("turbo", false));
                    root.put("light", soonest.optBoolean("light", true));
                    root.put("xfan", soonest.optBoolean("xfan", false));
                }
            } else {
                root.put("active", false);
            }
        } catch (Exception ignored) {
        }
        return root;
    }

    private static JSONObject buildAcTimerStateJsonLocked(List<JSONObject> stored, long now) {
        return buildIrTimersStateJsonLocked(stored, now, "ac");
    }

    public static String setAcTimerAtStatic(
            Context ctx,
            String action,
            long triggerAtMs,
            int mode,
            int tempC,
            int fan,
            boolean swing,
            boolean turbo,
            boolean light,
            boolean xfan) {
        if (ctx == null) {
            return "{\"ok\":false,\"message\":\"Contexto no disponible\"}";
        }
        Context appCtx = ctx.getApplicationContext();
        try {
            String act = (action != null && "on".equalsIgnoreCase(action.trim())) ? "on" : "off";
            int clampedMode = Math.max(0, Math.min(4, mode));
            int clampedTemp = Math.max(16, Math.min(30, tempC));
            int clampedFan = Math.max(0, Math.min(3, fan));
            if (!hasIrEmitterStatic(appCtx)) {
                return "{\"ok\":false,\"message\":\"Sin emisor IR disponible\"}";
            }
            AlarmManager am = (AlarmManager) appCtx.getSystemService(Context.ALARM_SERVICE);
            if (am == null) {
                return "{\"ok\":false,\"message\":\"AlarmManager no disponible\"}";
            }
            SharedPreferences sp = appCtx.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE);

            synchronized (acTimersLock) {
                long now = System.currentTimeMillis();
                List<JSONObject> stored = loadPruneAndMigrateAcTimersLocked(appCtx, sp, now);
                if (countFutureAcTimers(stored, now) >= MAX_AC_TIMERS) {
                    JSONObject err = buildIrTimersStateJsonLocked(stored, now, null);
                    err.put("ok", false);
                    err.put("message", "Máximo " + MAX_AC_TIMERS + " timers simultáneos");
                    return err.toString();
                }

                int reqCode = pickUnusedAcTimerReqCode(stored);
                long triggerAt = Math.max(now + 30_000L, Math.min(now + 86_400_000L, triggerAtMs));
                String id = "t_" + now + "_" + reqCode;

                JSONObject timer = new JSONObject();
                timer.put("id", id);
                timer.put("reqCode", reqCode);
                timer.put("triggerAt", triggerAt);
                timer.put("target", "ac");
                timer.put("action", act);
                timer.put("mode", clampedMode);
                timer.put("temp", clampedTemp);
                timer.put("fan", clampedFan);
                timer.put("swing", swing);
                timer.put("turbo", turbo);
                timer.put("light", light);
                timer.put("xfan", xfan);

                PendingIntent pi = buildAcTimerPendingIntentStatic(appCtx, reqCode, id);
                scheduleAlarmStatic(am, appCtx, triggerAt, pi);

                stored.add(timer);
                sortAcTimersAsc(stored);
                saveAcTimersLocked(sp, stored);

                JSONObject resp = buildIrTimersStateJsonLocked(stored, now, null);
                resp.put("ok", true);
                resp.put("id", id);
                resp.put("reqCode", reqCode);
                resp.put("target", "ac");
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
    public String setAcTimerAt(
            String action,
            long triggerAtMs,
            int mode,
            int tempC,
            int fan,
            boolean swing,
            boolean turbo,
            boolean light,
            boolean xfan) {
        return setAcTimerAtStatic(appContext, action, triggerAtMs, mode, tempC, fan, swing, turbo, light, xfan);
    }

    public static String setAcTimerStatic(
            Context ctx,
            String action,
            int minutes,
            int mode,
            int tempC,
            int fan,
            boolean swing,
            boolean turbo,
            boolean light,
            boolean xfan) {
        if (ctx == null) {
            return "{\"ok\":false,\"message\":\"Contexto no disponible\"}";
        }
        Context appCtx = ctx.getApplicationContext();
        try {
            String act = (action != null && "on".equalsIgnoreCase(action.trim())) ? "on" : "off";
            int mins = Math.max(1, Math.min(1440, minutes));
            int clampedMode = Math.max(0, Math.min(4, mode));
            int clampedTemp = Math.max(16, Math.min(30, tempC));
            int clampedFan = Math.max(0, Math.min(3, fan));
            if (!hasIrEmitterStatic(appCtx)) {
                return "{\"ok\":false,\"message\":\"Sin emisor IR disponible\"}";
            }
            AlarmManager am = (AlarmManager) appCtx.getSystemService(Context.ALARM_SERVICE);
            if (am == null) {
                return "{\"ok\":false,\"message\":\"AlarmManager no disponible\"}";
            }
            SharedPreferences sp = appCtx.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE);

            synchronized (acTimersLock) {
                long now = System.currentTimeMillis();
                List<JSONObject> stored = loadPruneAndMigrateAcTimersLocked(appCtx, sp, now);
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
                timer.put("target", "ac");
                timer.put("action", act);
                timer.put("mode", clampedMode);
                timer.put("temp", clampedTemp);
                timer.put("fan", clampedFan);
                timer.put("swing", swing);
                timer.put("turbo", turbo);
                timer.put("light", light);
                timer.put("xfan", xfan);

                PendingIntent pi = buildAcTimerPendingIntentStatic(appCtx, reqCode, id);
                scheduleAlarmStatic(am, appCtx, triggerAt, pi);

                stored.add(timer);
                sortAcTimersAsc(stored);
                saveAcTimersLocked(sp, stored);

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
        return setAcTimerStatic(appContext, action, minutes, mode, tempC, fan, swing, turbo, light, xfan);
    }

    public static String cancelAcTimerByIdStatic(Context ctx, String id) {
        if (ctx == null) {
            return "{\"ok\":false,\"message\":\"Contexto no disponible\"}";
        }
        if (id == null || id.trim().isEmpty()) {
            return "{\"ok\":false,\"message\":\"ID inválido\"}";
        }
        Context appCtx = ctx.getApplicationContext();
        String targetId = id.trim();
        try {
            SharedPreferences sp = appCtx.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE);
            synchronized (acTimersLock) {
                long now = System.currentTimeMillis();
                List<JSONObject> stored = loadPruneAndMigrateAcTimersLocked(appCtx, sp, now);
                AlarmManager am = (AlarmManager) appCtx.getSystemService(Context.ALARM_SERVICE);
                boolean removed = false;
                for (int i = stored.size() - 1; i >= 0; i--) {
                    JSONObject obj = stored.get(i);
                    if (targetId.equals(obj.optString("id", ""))) {
                        int reqCode = obj.optInt("reqCode", -1);
                        if (reqCode >= 0) {
                            PendingIntent pi = buildAcTimerPendingIntentStatic(appCtx, reqCode, targetId);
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
                    saveAcTimersLocked(sp, stored);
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
    public String cancelAcTimerById(String id) {
        return cancelAcTimerByIdStatic(appContext, id);
    }

    public static String cancelAcTimerStatic(Context ctx) {
        if (ctx == null) {
            return "{\"ok\":false,\"active\":false,\"count\":0,\"timers\":[]}";
        }
        Context appCtx = ctx.getApplicationContext();
        try {
            SharedPreferences sp = appCtx.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE);
            synchronized (acTimersLock) {
                AlarmManager am = (AlarmManager) appCtx.getSystemService(Context.ALARM_SERVICE);
                List<JSONObject> all = loadAcTimersRawLocked(sp);
                boolean hadAny = !all.isEmpty();
                for (int i = 0; i < all.size(); i++) {
                    JSONObject obj = all.get(i);
                    int reqCode = obj.optInt("reqCode", -1);
                    String id = obj.optString("id", "");
                    if (reqCode >= 0) {
                        PendingIntent pi = buildAcTimerPendingIntentStatic(appCtx, reqCode, id);
                        if (am != null) {
                            am.cancel(pi);
                        }
                        try { pi.cancel(); } catch (Exception ignored) {}
                    }
                }
                PendingIntent legacyPi = buildLegacyAcTimerPendingIntentStatic(appCtx);
                if (am != null) {
                    am.cancel(legacyPi);
                }
                try { legacyPi.cancel(); } catch (Exception ignored) {}

                sp.edit().remove(KEY_AC_TIMERS_JSON).commit();
                clearLegacyAcTimerKeysLocked(sp);
                return "{\"ok\":true,\"removed\":" + hadAny + ",\"active\":false,\"count\":0,\"timers\":[]}";
            }
        } catch (Exception ignored) {
            return "{\"ok\":false,\"removed\":false,\"active\":false,\"count\":0,\"timers\":[]}";
        }
    }

    @JavascriptInterface
    public String cancelAcTimer() {
        return cancelAcTimerStatic(appContext);
    }

    public static String getAcTimerStateStatic(Context ctx) {
        if (ctx == null) {
            return "{\"active\":false,\"count\":0,\"timers\":[]}";
        }
        Context appCtx = ctx.getApplicationContext();
        try {
            SharedPreferences sp = appCtx.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE);
            synchronized (acTimersLock) {
                long now = System.currentTimeMillis();
                List<JSONObject> active = loadPruneAndMigrateAcTimersLocked(appCtx, sp, now);
                return buildAcTimerStateJsonLocked(active, now).toString();
            }
        } catch (Exception ignored) {
            return "{\"active\":false,\"count\":0,\"timers\":[]}";
        }
    }

    @JavascriptInterface
    public String getAcTimerState() {
        return getAcTimerStateStatic(appContext);
    }

    public static String setTvTimerAtStatic(Context ctx, String action, long triggerAtMs) {
        if (ctx == null) {
            return "{\"ok\":false,\"message\":\"Contexto no disponible\"}";
        }
        Context appCtx = ctx.getApplicationContext();
        try {
            String act = (action != null && "on".equalsIgnoreCase(action.trim())) ? "on" : "off";
            if (!hasIrEmitterStatic(appCtx)) {
                return "{\"ok\":false,\"message\":\"Sin emisor IR disponible\"}";
            }
            AlarmManager am = (AlarmManager) appCtx.getSystemService(Context.ALARM_SERVICE);
            if (am == null) {
                return "{\"ok\":false,\"message\":\"AlarmManager no disponible\"}";
            }
            SharedPreferences sp = appCtx.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE);

            synchronized (acTimersLock) {
                long now = System.currentTimeMillis();
                List<JSONObject> stored = loadPruneAndMigrateAcTimersLocked(appCtx, sp, now);
                if (countFutureAcTimers(stored, now) >= MAX_AC_TIMERS) {
                    JSONObject err = buildIrTimersStateJsonLocked(stored, now, null);
                    err.put("ok", false);
                    err.put("message", "Máximo " + MAX_AC_TIMERS + " timers simultáneos");
                    return err.toString();
                }

                int reqCode = pickUnusedAcTimerReqCode(stored);
                long triggerAt = Math.max(now + 30_000L, Math.min(now + 86_400_000L, triggerAtMs));
                String id = "tv_" + now + "_" + reqCode;

                JSONObject timer = new JSONObject();
                timer.put("id", id);
                timer.put("reqCode", reqCode);
                timer.put("triggerAt", triggerAt);
                timer.put("target", "tv");
                timer.put("action", act);

                PendingIntent pi = buildAcTimerPendingIntentStatic(appCtx, reqCode, id);
                scheduleAlarmStatic(am, appCtx, triggerAt, pi);

                stored.add(timer);
                sortAcTimersAsc(stored);
                saveAcTimersLocked(sp, stored);

                JSONObject resp = buildIrTimersStateJsonLocked(stored, now, null);
                resp.put("ok", true);
                resp.put("id", id);
                resp.put("reqCode", reqCode);
                resp.put("target", "tv");
                resp.put("action", act);
                resp.put("triggerAt", triggerAt);
                resp.put("remainingSec", Math.max(0L, (triggerAt - now) / 1000L));
                return resp.toString();
            }
        } catch (Exception e) {
            return "{\"ok\":false,\"message\":\"No se pudo programar el timer de TV\"}";
        }
    }

    @JavascriptInterface
    public String setTvTimerAt(String action, long triggerAtMs) {
        return setTvTimerAtStatic(appContext, action, triggerAtMs);
    }

    public static String setTvTimerStatic(Context ctx, String action, int minutes) {
        if (ctx == null) {
            return "{\"ok\":false,\"message\":\"Contexto no disponible\"}";
        }
        Context appCtx = ctx.getApplicationContext();
        try {
            String act = (action != null && "on".equalsIgnoreCase(action.trim())) ? "on" : "off";
            int mins = Math.max(1, Math.min(1440, minutes));
            if (!hasIrEmitterStatic(appCtx)) {
                return "{\"ok\":false,\"message\":\"Sin emisor IR disponible\"}";
            }
            AlarmManager am = (AlarmManager) appCtx.getSystemService(Context.ALARM_SERVICE);
            if (am == null) {
                return "{\"ok\":false,\"message\":\"AlarmManager no disponible\"}";
            }
            SharedPreferences sp = appCtx.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE);

            synchronized (acTimersLock) {
                long now = System.currentTimeMillis();
                List<JSONObject> stored = loadPruneAndMigrateAcTimersLocked(appCtx, sp, now);
                if (countFutureAcTimers(stored, now) >= MAX_AC_TIMERS) {
                    JSONObject err = buildIrTimersStateJsonLocked(stored, now, null);
                    err.put("ok", false);
                    err.put("message", "Máximo " + MAX_AC_TIMERS + " timers simultáneos");
                    return err.toString();
                }

                int reqCode = pickUnusedAcTimerReqCode(stored);
                long triggerAt = now + (mins * 60000L);
                String id = "tv_" + now + "_" + reqCode;

                JSONObject timer = new JSONObject();
                timer.put("id", id);
                timer.put("reqCode", reqCode);
                timer.put("triggerAt", triggerAt);
                timer.put("target", "tv");
                timer.put("action", act);

                PendingIntent pi = buildAcTimerPendingIntentStatic(appCtx, reqCode, id);
                scheduleAlarmStatic(am, appCtx, triggerAt, pi);

                stored.add(timer);
                sortAcTimersAsc(stored);
                saveAcTimersLocked(sp, stored);

                JSONObject resp = buildIrTimersStateJsonLocked(stored, now, null);
                resp.put("ok", true);
                resp.put("id", id);
                resp.put("reqCode", reqCode);
                resp.put("target", "tv");
                resp.put("action", act);
                resp.put("triggerAt", triggerAt);
                resp.put("remainingSec", Math.max(0L, (triggerAt - now) / 1000L));
                return resp.toString();
            }
        } catch (Exception e) {
            return "{\"ok\":false,\"message\":\"No se pudo programar el timer de TV\"}";
        }
    }

    @JavascriptInterface
    public String setTvTimer(String action, int minutes) {
        return setTvTimerStatic(appContext, action, minutes);
    }

    public static String getIrTimersStateStatic(Context ctx) {
        if (ctx == null) {
            return "{\"active\":false,\"count\":0,\"acCount\":0,\"tvCount\":0,\"timers\":[]}";
        }
        Context appCtx = ctx.getApplicationContext();
        try {
            SharedPreferences sp = appCtx.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE);
            synchronized (acTimersLock) {
                long now = System.currentTimeMillis();
                List<JSONObject> active = loadPruneAndMigrateAcTimersLocked(appCtx, sp, now);
                return buildIrTimersStateJsonLocked(active, now, null).toString();
            }
        } catch (Exception ignored) {
            return "{\"active\":false,\"count\":0,\"acCount\":0,\"tvCount\":0,\"timers\":[]}";
        }
    }

    @JavascriptInterface
    public String getIrTimersState() {
        return getIrTimersStateStatic(appContext);
    }

    public static String cancelIrTimersByTargetStatic(Context ctx, String target) {
        if (ctx == null) {
            return "{\"ok\":false,\"active\":false,\"count\":0,\"acCount\":0,\"tvCount\":0,\"timers\":[]}";
        }
        String norm = (target != null) ? target.trim().toLowerCase(Locale.US) : "all";
        if (!"ac".equals(norm) && !"tv".equals(norm)) norm = "all";
        if ("all".equals(norm)) {
            return cancelAcTimerStatic(ctx);
        }
        Context appCtx = ctx.getApplicationContext();
        try {
            SharedPreferences sp = appCtx.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE);
            synchronized (acTimersLock) {
                long now = System.currentTimeMillis();
                List<JSONObject> stored = loadPruneAndMigrateAcTimersLocked(appCtx, sp, now);
                AlarmManager am = (AlarmManager) appCtx.getSystemService(Context.ALARM_SERVICE);
                boolean removed = false;
                for (int i = stored.size() - 1; i >= 0; i--) {
                    JSONObject obj = stored.get(i);
                    boolean isTv = isTvTimerObj(obj);
                    if (("tv".equals(norm) && isTv) || ("ac".equals(norm) && !isTv)) {
                        int reqCode = obj.optInt("reqCode", -1);
                        String id = obj.optString("id", "");
                        if (reqCode >= 0) {
                            PendingIntent pi = buildAcTimerPendingIntentStatic(appCtx, reqCode, id);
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
                    saveAcTimersLocked(sp, stored);
                }
                JSONObject resp = buildIrTimersStateJsonLocked(stored, now, null);
                resp.put("ok", true);
                resp.put("removed", removed);
                return resp.toString();
            }
        } catch (Exception ignored) {
            return "{\"ok\":false,\"removed\":false,\"active\":false,\"count\":0,\"acCount\":0,\"tvCount\":0,\"timers\":[]}";
        }
    }

    @JavascriptInterface
    public String cancelIrTimersByTarget(String target) {
        return cancelIrTimersByTargetStatic(appContext, target);
    }

    @SuppressWarnings("deprecation")
    public static boolean isWifiConnectedStatic(Context ctx) {
        if (ctx == null) return false;
        try {
            ConnectivityManager cm = (ConnectivityManager) ctx.getApplicationContext()
                    .getSystemService(Context.CONNECTIVITY_SERVICE);
            if (cm == null) return false;
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.M) {
                Network active = cm.getActiveNetwork();
                if (active != null) {
                    NetworkCapabilities caps = cm.getNetworkCapabilities(active);
                    if (caps != null && caps.hasTransport(NetworkCapabilities.TRANSPORT_WIFI)) {
                        return true;
                    }
                }
                Network[] all = cm.getAllNetworks();
                if (all != null) {
                    for (int i = 0; i < all.length; i++) {
                        NetworkCapabilities caps = cm.getNetworkCapabilities(all[i]);
                        if (caps != null && caps.hasTransport(NetworkCapabilities.TRANSPORT_WIFI)) {
                            return true;
                        }
                    }
                }
                return false;
            }
            NetworkInfo info = cm.getNetworkInfo(ConnectivityManager.TYPE_WIFI);
            return info != null && info.isConnected();
        } catch (Exception ignored) {
            return false;
        }
    }

    @JavascriptInterface
    public String getWifiState() {
        boolean connected = isWifiConnectedStatic(appContext);
        return "{\"connected\":" + (connected ? "true" : "false") + "}";
    }

    public void pushWifiStateToWebView() {
        if (destroyed || webView == null) return;
        final boolean connected = isWifiConnectedStatic(appContext);
        final String js = "if(window.onNativeWifiState)window.onNativeWifiState({connected:" + (connected ? "true" : "false") + "});";
        mainHandler.post(new Runnable() {
            @Override
            public void run() {
                if (destroyed || webView == null) return;
                try {
                    webView.evaluateJavascript(js, null);
                } catch (Exception ignored) {
                }
            }
        });
    }

    public static void onRemoteClientHeartbeatStatic(final long seenMs) {
        final MandoBridge inst = activeInstance;
        if (inst == null || inst.destroyed) return;
        inst.onRemoteClientHeartbeat(seenMs);
    }

    private void onRemoteClientHeartbeat(final long seenMs) {
        if (destroyed || webView == null) return;
        mainHandler.post(new Runnable() {
            @Override
            public void run() {
                if (destroyed || webView == null) return;
                mainHandler.removeCallbacks(remoteClientExpiryRunnable);
                if (seenMs <= 0L || !HubServerService.isRemoteClientActive()) {
                    if (lastPushedRemoteConnected) {
                        pushRemoteClientStateInternal(false);
                    }
                    return;
                }
                if (!lastPushedRemoteConnected) {
                    pushRemoteClientStateInternal(true);
                }
                mainHandler.postDelayed(remoteClientExpiryRunnable, REMOTE_EXPIRY_CHECK_DELAY_MS);
            }
        });
    }

    @JavascriptInterface
    public String getRemoteClientState() {
        boolean connected = HubServerService.isRemoteClientActive();
        return "{\"connected\":" + (connected ? "true" : "false") + "}";
    }

    public void pushRemoteClientStateToWebView() {
        if (destroyed || webView == null) return;
        mainHandler.post(new Runnable() {
            @Override
            public void run() {
                if (destroyed || webView == null) return;
                boolean connected = HubServerService.isRemoteClientActive();
                mainHandler.removeCallbacks(remoteClientExpiryRunnable);
                if (connected) {
                    mainHandler.postDelayed(remoteClientExpiryRunnable, REMOTE_EXPIRY_CHECK_DELAY_MS);
                }
                pushRemoteClientStateInternal(connected);
            }
        });
    }

    private void pushRemoteClientStateInternal(boolean connected) {
        if (destroyed || webView == null) return;
        lastPushedRemoteConnected = connected;
        final String js = "if(window.onNativeRemoteState)window.onNativeRemoteState({connected:" + (connected ? "true" : "false") + "});";
        try {
            webView.evaluateJavascript(js, null);
        } catch (Exception ignored) {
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
        if (voiceListening || pcVoiceThread != null) {
            final String prevSource = activeVoiceSource;
            pcVoiceCancel.set(true);
            pcVoiceGen.incrementAndGet();
            Thread activePcThread = pcVoiceThread;
            if (activePcThread != null && activePcThread != Thread.currentThread()) {
                try {
                    activePcThread.join(400L);
                } catch (InterruptedException ignored) {
                }
            }
            voiceListening = false;
            if (Looper.myLooper() == Looper.getMainLooper()) {
                destroySpeechRecognizerInternal();
                emitVoiceState("idle", "", "[]", prevSource, false);
            } else {
                final CountDownLatch latch = new CountDownLatch(1);
                mainHandler.post(new Runnable() {
                    @Override
                    public void run() {
                        try {
                            destroySpeechRecognizerInternal();
                            emitVoiceState("idle", "", "[]", prevSource, false);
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
        PhoneMicService.start(appContext);
        boolean started = phoneMicStreamer.start(getServerUrl());
        if (!started) {
            PhoneMicService.stop(appContext);
        }
        return started;
    }

    @JavascriptInterface
    public void stopPhoneMic() {
        resumePhoneMicAfterVoice = false;
        suppressNextPhoneMicToast = false;
        mainHandler.removeCallbacks(resumePhoneMicRunnable);
        if (phoneMicStreamer != null) {
            phoneMicStreamer.stop();
        }
        PhoneMicService.stop(appContext);
    }

    @JavascriptInterface
    public boolean isPhoneMicActive() {
        return phoneMicStreamer != null && phoneMicStreamer.isActive();
    }

    @JavascriptInterface
    public void setPcOnline(boolean online) {
        this.pcOnlineHint = online;
    }

    private void emitVoiceState(String state, String text, String candidatesJsonArray, String source) {
        emitVoiceState(state, text, candidatesJsonArray, source, false);
    }

    private void emitVoiceState(String state, String text, String candidatesJsonArray, String source, boolean pausedMedia) {
        if (destroyed) return;
        String cands = (candidatesJsonArray != null && !candidatesJsonArray.isEmpty()) ? candidatesJsonArray : "[]";
        postJs("if(window.__onVoiceState)window.__onVoiceState("
                + jsonEscape(state) + ","
                + jsonEscape(text) + ","
                + cands + ","
                + jsonEscape(source) + ","
                + (pausedMedia ? "true" : "false") + ");");
    }

    private HttpResult executeHttpGetWithTimeouts(String fullUrl, int connectTimeoutMs, int readTimeoutMs) {
        HttpURLConnection conn = null;
        try {
            URL url = new URL(fullUrl);
            conn = (HttpURLConnection) url.openConnection();
            conn.setRequestMethod("GET");
            conn.setConnectTimeout(connectTimeoutMs);
            conn.setReadTimeout(readTimeoutMs);
            conn.setUseCaches(false);
            conn.setRequestProperty("Connection", "close");
            conn.setRequestProperty("User-Agent", USER_AGENT);
            int code = conn.getResponseCode();
            String body = readResponseStream(conn);
            return new HttpResult(code >= 200 && code < 300, body);
        } catch (Exception e) {
            return new HttpResult(false, "");
        } finally {
            if (conn != null) {
                try {
                    conn.disconnect();
                } catch (Exception ignored) {
                }
            }
        }
    }

    private HttpResult executeHttpPostEmpty(String fullUrl, int connectTimeoutMs, int readTimeoutMs) {
        HttpURLConnection conn = null;
        try {
            URL url = new URL(fullUrl);
            conn = (HttpURLConnection) url.openConnection();
            conn.setRequestMethod("POST");
            conn.setConnectTimeout(connectTimeoutMs);
            conn.setReadTimeout(readTimeoutMs);
            conn.setUseCaches(false);
            conn.setDoOutput(false);
            conn.setRequestProperty("Content-Length", "0");
            conn.setRequestProperty("Connection", "close");
            conn.setRequestProperty("User-Agent", USER_AGENT);
            int code = conn.getResponseCode();
            String body = readResponseStream(conn);
            return new HttpResult(code >= 200 && code < 300, body);
        } catch (Exception e) {
            return new HttpResult(false, "");
        } finally {
            if (conn != null) {
                try {
                    conn.disconnect();
                } catch (Exception ignored) {
                }
            }
        }
    }

    private HttpResult executeHttpPostBytes(String fullUrl, byte[] payload, String contentType, int connectTimeoutMs, int readTimeoutMs) {
        HttpURLConnection conn = null;
        try {
            URL url = new URL(fullUrl);
            conn = (HttpURLConnection) url.openConnection();
            conn.setRequestMethod("POST");
            conn.setConnectTimeout(connectTimeoutMs);
            conn.setReadTimeout(readTimeoutMs);
            conn.setUseCaches(false);
            conn.setDoOutput(true);
            conn.setFixedLengthStreamingMode(payload.length);
            conn.setRequestProperty("Content-Type", contentType);
            conn.setRequestProperty("Connection", "close");
            conn.setRequestProperty("User-Agent", USER_AGENT);
            OutputStream os = null;
            try {
                os = conn.getOutputStream();
                os.write(payload);
                os.flush();
            } finally {
                if (os != null) {
                    try {
                        os.close();
                    } catch (IOException ignored) {
                    }
                }
            }
            int code = conn.getResponseCode();
            String body = readResponseStream(conn);
            return new HttpResult(code >= 200 && code < 300, body);
        } catch (Exception e) {
            return new HttpResult(false, "");
        } finally {
            if (conn != null) {
                try {
                    conn.disconnect();
                } catch (Exception ignored) {
                }
            }
        }
    }

    private boolean isPcWhisperReady(String baseUrl) {
        HttpResult res = executeHttpGetWithTimeouts(baseUrl + "/api/voice/pc/status", 350, 450);
        if (!res.ok || res.body.isEmpty()) return false;
        try {
            JSONObject obj = new JSONObject(res.body);
            return obj.optBoolean("whisperReady", false);
        } catch (Exception e) {
            return false;
        }
    }

    private boolean postMediaPause(String baseUrl) {
        HttpResult res = executeHttpPostEmpty(baseUrl + "/api/media/pause", 350, 450);
        if (!res.ok || res.body.isEmpty()) return false;
        try {
            JSONObject obj = new JSONObject(res.body);
            return obj.optBoolean("paused", false);
        } catch (Exception e) {
            return false;
        }
    }

    private void postMediaPlay(String baseUrl) {
        executeHttpPostEmpty(baseUrl + "/api/media/play", 400, 600);
    }

    private AudioRecord tryCreateAudioRecord(int audioSource, int sampleRate, int channelConfig, int audioFormat, int bufSize) {
        AudioRecord rec = null;
        try {
            rec = new AudioRecord(audioSource, sampleRate, channelConfig, audioFormat, bufSize);
            if (rec.getState() == AudioRecord.STATE_INITIALIZED) {
                return rec;
            }
            rec.release();
        } catch (Exception ignored) {
            if (rec != null) {
                try {
                    rec.release();
                } catch (Exception ignored2) {
                }
            }
        }
        return null;
    }

    private static double computePcm16Rms(byte[] buf, int len) {
        int samples = len / 2;
        if (samples <= 0) return 0.0;
        double sumSq = 0.0;
        for (int i = 0; i < samples; i++) {
            int lo = buf[i * 2] & 0xFF;
            int hi = buf[i * 2 + 1];
            short s = (short) ((hi << 8) | lo);
            double v = s;
            sumSq += v * v;
        }
        return Math.sqrt(sumSq / samples);
    }

    private static byte[] wrapPcmInWav(byte[] pcm, int sampleRate, int channels, int bitsPerSample) {
        int dataLen = pcm.length;
        int byteRate = sampleRate * channels * (bitsPerSample / 8);
        int blockAlign = channels * (bitsPerSample / 8);
        int totalLen = 36 + dataLen;
        byte[] wav = new byte[44 + dataLen];
        wav[0] = 'R';
        wav[1] = 'I';
        wav[2] = 'F';
        wav[3] = 'F';
        wav[4] = (byte) (totalLen & 0xFF);
        wav[5] = (byte) ((totalLen >> 8) & 0xFF);
        wav[6] = (byte) ((totalLen >> 16) & 0xFF);
        wav[7] = (byte) ((totalLen >> 24) & 0xFF);
        wav[8] = 'W';
        wav[9] = 'A';
        wav[10] = 'V';
        wav[11] = 'E';
        wav[12] = 'f';
        wav[13] = 'm';
        wav[14] = 't';
        wav[15] = ' ';
        wav[16] = 16;
        wav[17] = 0;
        wav[18] = 0;
        wav[19] = 0;
        wav[20] = 1;
        wav[21] = 0;
        wav[22] = (byte) (channels & 0xFF);
        wav[23] = 0;
        wav[24] = (byte) (sampleRate & 0xFF);
        wav[25] = (byte) ((sampleRate >> 8) & 0xFF);
        wav[26] = (byte) ((sampleRate >> 16) & 0xFF);
        wav[27] = (byte) ((sampleRate >> 24) & 0xFF);
        wav[28] = (byte) (byteRate & 0xFF);
        wav[29] = (byte) ((byteRate >> 8) & 0xFF);
        wav[30] = (byte) ((byteRate >> 16) & 0xFF);
        wav[31] = (byte) ((byteRate >> 24) & 0xFF);
        wav[32] = (byte) (blockAlign & 0xFF);
        wav[33] = 0;
        wav[34] = (byte) (bitsPerSample & 0xFF);
        wav[35] = 0;
        wav[36] = 'd';
        wav[37] = 'a';
        wav[38] = 't';
        wav[39] = 'a';
        wav[40] = (byte) (dataLen & 0xFF);
        wav[41] = (byte) ((dataLen >> 8) & 0xFF);
        wav[42] = (byte) ((dataLen >> 16) & 0xFF);
        wav[43] = (byte) ((dataLen >> 24) & 0xFF);
        System.arraycopy(pcm, 0, wav, 44, dataLen);
        return wav;
    }

    private boolean isPcVoiceCancelled(int myGen) {
        return destroyed || pcVoiceCancel.get() || pcVoiceGen.get() != myGen;
    }

    private void runPcWhisperVoiceCapture(String baseUrl, String src, int myGen, Runnable offlineFallback) {
        if (isPcVoiceCancelled(myGen)) {
            scheduleResumePhoneMicIfNeeded();
            return;
        }
        boolean pausedMedia = postMediaPause(baseUrl);
        if (isPcVoiceCancelled(myGen)) {
            if (pausedMedia) postMediaPlay(baseUrl);
            emitVoiceState("idle", "", "[]", src, false);
            scheduleResumePhoneMicIfNeeded();
            return;
        }

        voiceListening = true;
        activeVoiceSource = src;
        pcVoiceThread = Thread.currentThread();
        vibrate("voice_soft");
        emitVoiceState("listening", "", "[]", src, pausedMedia);

        final int sampleRate = 16000;
        final int channelConfig = AudioFormat.CHANNEL_IN_MONO;
        final int audioFormat = AudioFormat.ENCODING_PCM_16BIT;
        int minBuf = AudioRecord.getMinBufferSize(sampleRate, channelConfig, audioFormat);
        if (minBuf <= 0) minBuf = 6400;
        int bufSize = Math.max(minBuf * 2, 6400);

        AudioRecord recorder = tryCreateAudioRecord(MediaRecorder.AudioSource.VOICE_RECOGNITION, sampleRate, channelConfig, audioFormat, bufSize);
        if (recorder == null) {
            recorder = tryCreateAudioRecord(MediaRecorder.AudioSource.MIC, sampleRate, channelConfig, audioFormat, bufSize);
        }
        if (recorder == null) {
            voiceListening = false;
            if (pcVoiceThread == Thread.currentThread()) pcVoiceThread = null;
            if (pausedMedia) postMediaPlay(baseUrl);
            if (!isPcVoiceCancelled(myGen) && isVoiceAvailable()) {
                mainHandler.post(offlineFallback);
            } else {
                emitVoiceState("error", "No se pudo iniciar el micrófono", "[]", src, false);
                scheduleResumePhoneMicIfNeeded();
            }
            return;
        }

        ByteArrayOutputStream pcmOut = new ByteArrayOutputStream(16000 * 2 * 4);
        boolean hasSpeech = false;
        try {
            recorder.startRecording();
            if (recorder.getRecordingState() != AudioRecord.RECORDSTATE_RECORDING) {
                throw new IllegalStateException("AudioRecord not recording");
            }
            byte[] chunk = new byte[3200];
            ArrayList<byte[]> preRoll = new ArrayList<byte[]>(4);
            final int preRollMax = 3;
            double noiseFloor = 220.0;
            long startMs = SystemClock.elapsedRealtime();
            long lastSpeechMs = startMs;
            final long maxMs = 8000L;
            final long noSpeechMs = 4800L;
            final long silenceAfterSpeechMs = 800L;

            while (!isPcVoiceCancelled(myGen)) {
                int n = recorder.read(chunk, 0, chunk.length);
                if (n < 0) break;
                long now = SystemClock.elapsedRealtime();
                if (n > 0) {
                    double rms = computePcm16Rms(chunk, n);
                    double threshold = Math.max(noiseFloor * 2.6, 360.0);
                    if (rms >= threshold) {
                        if (!hasSpeech) {
                            hasSpeech = true;
                            for (int i = 0; i < preRoll.size(); i++) {
                                byte[] pr = preRoll.get(i);
                                pcmOut.write(pr, 0, pr.length);
                            }
                            preRoll.clear();
                        }
                        lastSpeechMs = now;
                        pcmOut.write(chunk, 0, n);
                    } else {
                        if (!hasSpeech) {
                            noiseFloor = noiseFloor * 0.85 + rms * 0.15;
                            byte[] copy = new byte[n];
                            System.arraycopy(chunk, 0, copy, 0, n);
                            if (preRoll.size() >= preRollMax) {
                                preRoll.remove(0);
                            }
                            preRoll.add(copy);
                        } else {
                            pcmOut.write(chunk, 0, n);
                        }
                    }
                }
                if (now - startMs >= maxMs) break;
                if (!hasSpeech && (now - startMs >= noSpeechMs)) break;
                if (hasSpeech && (now - lastSpeechMs >= silenceAfterSpeechMs)) break;
            }
        } catch (Exception ignored) {
        } finally {
            try {
                recorder.stop();
            } catch (Exception ignored) {
            }
            try {
                recorder.release();
            } catch (Exception ignored) {
            }
            if (pcVoiceThread == Thread.currentThread()) {
                pcVoiceThread = null;
            }
            scheduleResumePhoneMicIfNeeded();
        }

        if (isPcVoiceCancelled(myGen)) {
            voiceListening = false;
            if (pausedMedia) postMediaPlay(baseUrl);
            emitVoiceState("idle", "", "[]", src, false);
            scheduleResumePhoneMicIfNeeded();
            return;
        }

        byte[] pcmBytes = pcmOut.toByteArray();
        if (!hasSpeech || pcmBytes.length < 3200) {
            voiceListening = false;
            if (pausedMedia) postMediaPlay(baseUrl);
            emitVoiceState("error", "No se escuchó voz", "[]", src, false);
            scheduleResumePhoneMicIfNeeded();
            return;
        }

        emitVoiceState("partial", "Procesando en PC...", "[]", src, pausedMedia);
        try {
            byte[] wavBytes = wrapPcmInWav(pcmBytes, sampleRate, 1, 16);
            String encodedSrc = URLEncoder.encode(src, "UTF-8");
            HttpResult resp = executeHttpPostBytes(
                    baseUrl + "/api/voice/audio?source=" + encodedSrc,
                    wavBytes,
                    "audio/wav",
                    1500,
                    15000);
            if (isPcVoiceCancelled(myGen)) {
                voiceListening = false;
                if (pausedMedia) postMediaPlay(baseUrl);
                emitVoiceState("idle", "", "[]", src, false);
                return;
            }
            if (resp.body.isEmpty()) {
                if (pausedMedia) postMediaPlay(baseUrl);
                voiceListening = false;
                emitVoiceState("error", "Error de conexión con la PC", "[]", src, false);
                return;
            }
            JSONObject json = new JSONObject(resp.body);
            boolean ok = json.optBoolean("ok", false);
            String text = json.optString("text", "").trim();
            if (resp.ok && ok && !text.isEmpty()) {
                JSONArray candsArr = json.optJSONArray("candidates");
                String candsJson = (candsArr != null)
                        ? candsArr.toString().replace("\u2028", "\\u2028").replace("\u2029", "\\u2029")
                        : "[]";
                voiceListening = false;
                emitVoiceState("result", text, candsJson, src, pausedMedia);
            } else {
                if (pausedMedia) postMediaPlay(baseUrl);
                voiceListening = false;
                String errMsg = json.optString("error", "").trim();
                if (errMsg.isEmpty()) errMsg = "No se entendió el comando";
                emitVoiceState("error", errMsg, "[]", src, false);
            }
        } catch (Exception e) {
            if (pausedMedia) postMediaPlay(baseUrl);
            voiceListening = false;
            emitVoiceState("error", "Error de conexión con la PC", "[]", src, false);
        } finally {
            scheduleResumePhoneMicIfNeeded();
        }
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
    public void setVoiceTriggers(boolean proximityEnabled) {
        prefs.edit()
                .putBoolean(KEY_VOICE_PROXIMITY, proximityEnabled)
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
        return "{\"proximity\":" + prox + "}";
    }

    private static short[] voiceFeedbackOkPcm = null;
    private static short[] voiceFeedbackErrPcm = null;

    private static short[] buildTwoTonePcm16(double freq1, int dur1Ms, int gapMs, double freq2, int dur2Ms, double amp) {
        final int sr = 22050;
        int n1 = (sr * dur1Ms) / 1000;
        int ng = (sr * gapMs) / 1000;
        int n2 = (sr * dur2Ms) / 1000;
        int total = n1 + ng + n2;
        short[] out = new short[total];
        int fadeIn = (sr * 8) / 1000;
        int fadeOut = (sr * 18) / 1000;
        for (int i = 0; i < total; i++) {
            double s = 0.0;
            if (i < n1 || i >= n1 + ng) {
                boolean first = (i < n1);
                double freq = first ? freq1 : freq2;
                int localIdx = first ? i : (i - n1 - ng);
                int localLen = first ? n1 : n2;
                double env = 1.0;
                if (localIdx < fadeIn && fadeIn > 0) env = (double) localIdx / (double) fadeIn;
                else if (localIdx > localLen - fadeOut && fadeOut > 0) env = (double) (localLen - localIdx) / (double) fadeOut;
                if (env < 0.0) env = 0.0;
                if (env > 1.0) env = 1.0;
                double t = (double) localIdx / (double) sr;
                s = Math.sin(2.0 * Math.PI * freq * t) * amp * env;
            }
            int v = (int) Math.round(s * 32767.0);
            if (v > Short.MAX_VALUE) v = Short.MAX_VALUE;
            if (v < Short.MIN_VALUE) v = Short.MIN_VALUE;
            out[i] = (short) v;
        }
        return out;
    }

    @JavascriptInterface
    public void playVoiceFeedbackTone(final boolean ok) {
        if (destroyed) return;
        new Thread(new Runnable() {
            @Override
            public void run() {
                AudioTrack track = null;
                try {
                    final int sr = 22050;
                    short[] pcm;
                    if (ok) {
                        if (voiceFeedbackOkPcm == null) {
                            voiceFeedbackOkPcm = buildTwoTonePcm16(783.99, 65, 35, 1046.50, 95, 0.24);
                        }
                        pcm = voiceFeedbackOkPcm;
                    } else {
                        if (voiceFeedbackErrPcm == null) {
                            voiceFeedbackErrPcm = buildTwoTonePcm16(329.63, 85, 40, 261.63, 125, 0.26);
                        }
                        pcm = voiceFeedbackErrPcm;
                    }
                    int byteLen = pcm.length * 2;
                    AudioAttributes attrs = new AudioAttributes.Builder()
                            .setUsage(AudioAttributes.USAGE_ASSISTANCE_SONIFICATION)
                            .setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION)
                            .build();
                    AudioFormat fmt = new AudioFormat.Builder()
                            .setSampleRate(sr)
                            .setEncoding(AudioFormat.ENCODING_PCM_16BIT)
                            .setChannelMask(AudioFormat.CHANNEL_OUT_MONO)
                            .build();
                    track = new AudioTrack(attrs, fmt, byteLen, AudioTrack.MODE_STATIC, AudioManager.AUDIO_SESSION_ID_GENERATE);
                    if (track.getState() != AudioTrack.STATE_INITIALIZED) {
                        return;
                    }
                    track.write(pcm, 0, pcm.length);
                    track.play();
                    int durMs = (pcm.length * 1000) / sr;
                    Thread.sleep(durMs + 60);
                } catch (Exception ignored) {
                } finally {
                    if (track != null) {
                        try {
                            track.stop();
                        } catch (Exception ignored) {
                        }
                        try {
                            track.release();
                        } catch (Exception ignored) {
                        }
                    }
                }
            }
        }, "VoiceFeedbackTone").start();
    }

    @JavascriptInterface
    public boolean startVoiceCommand(String source) {
        final String src = (source != null && !source.trim().isEmpty()) ? source.trim() : "manual";
        if (destroyed) return false;
        if (appContext.checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) {
            if (activity instanceof MainActivity) {
                ((MainActivity) activity).requestRecordAudioPermission(src);
            } else {
                emitVoiceState("error", "Falta permiso de micrófono", "[]", src, false);
            }
            return false;
        }
        if (!pcOnlineHint && !isVoiceAvailable()) {
            emitVoiceState("error", "Reconocimiento de voz no disponible", "[]", src, false);
            return false;
        }
        cancelPendingVoiceStart();
        final int myGen = pcVoiceGen.incrementAndGet();
        pcVoiceCancel.set(false);
        final boolean pausedPhoneMic = isPhoneMicActive() || resumePhoneMicAfterVoice;
        if (pausedPhoneMic) {
            mainHandler.removeCallbacks(resumePhoneMicRunnable);
            resumePhoneMicAfterVoice = true;
            suppressNextPhoneMicToast = false;
            if (phoneMicStreamer != null) {
                phoneMicStreamer.stop();
            }
        }

        final Runnable offlineStartTask = new Runnable() {
            @Override
            public void run() {
                if (pendingVoiceStartRunnable == this) {
                    pendingVoiceStartRunnable = null;
                }
                if (isPcVoiceCancelled(myGen)) {
                    scheduleResumePhoneMicIfNeeded();
                    return;
                }
                if (!isVoiceAvailable()) {
                    voiceListening = false;
                    emitVoiceState("error", "Reconocimiento de voz no disponible", "[]", src, false);
                    scheduleResumePhoneMicIfNeeded();
                    return;
                }
                destroySpeechRecognizerInternal();
                activeVoiceSource = src;
                voiceListening = true;
                final SpeechRecognizer sr;
                try {
                    sr = SpeechRecognizer.createSpeechRecognizer(appContext);
                } catch (Exception e) {
                    voiceListening = false;
                    emitVoiceState("error", "No se pudo iniciar el micrófono", "[]", src, false);
                    scheduleResumePhoneMicIfNeeded();
                    return;
                }
                speechRecognizer = sr;
                sr.setRecognitionListener(new RecognitionListener() {
                    @Override
                    public void onReadyForSpeech(Bundle params) {
                        if (destroyed || sr != speechRecognizer) return;
                        emitVoiceState("listening", "", "[]", activeVoiceSource, false);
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
                        emitVoiceState("error", mapVoiceError(error), "[]", s, false);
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
                            emitVoiceState("error", "No se entendió el comando", "[]", s, false);
                        } else {
                            String arrJson = arr.toString()
                                    .replace("\u2028", "\\u2028")
                                    .replace("\u2029", "\\u2029");
                            emitVoiceState("result", top, arrJson, s, false);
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
                                emitVoiceState("partial", first.trim(), "[]", activeVoiceSource, false);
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
                    emitVoiceState("error", "Error al iniciar reconocimiento de voz", "[]", src, false);
                    scheduleResumePhoneMicIfNeeded();
                }
            }
        };

        final Runnable dispatchTask = new Runnable() {
            @Override
            public void run() {
                if (pendingVoiceStartRunnable == this) {
                    pendingVoiceStartRunnable = null;
                }
                if (isPcVoiceCancelled(myGen)) {
                    scheduleResumePhoneMicIfNeeded();
                    return;
                }
                final String baseUrl = getServerUrl();
                if (pcOnlineHint && baseUrl != null && !baseUrl.isEmpty()) {
                    try {
                        httpPool.execute(new Runnable() {
                            @Override
                            public void run() {
                                if (isPcVoiceCancelled(myGen)) {
                                    scheduleResumePhoneMicIfNeeded();
                                    return;
                                }
                                if (isPcWhisperReady(baseUrl)) {
                                    if (isPcVoiceCancelled(myGen)) {
                                        scheduleResumePhoneMicIfNeeded();
                                        return;
                                    }
                                    runPcWhisperVoiceCapture(baseUrl, src, myGen, offlineStartTask);
                                } else if (!isPcVoiceCancelled(myGen)) {
                                    mainHandler.post(offlineStartTask);
                                } else {
                                    scheduleResumePhoneMicIfNeeded();
                                }
                            }
                        });
                    } catch (RejectedExecutionException e) {
                        mainHandler.post(offlineStartTask);
                    }
                } else if (Looper.myLooper() == Looper.getMainLooper()) {
                    offlineStartTask.run();
                } else {
                    mainHandler.post(offlineStartTask);
                }
            }
        };

        if (pausedPhoneMic) {
            pendingVoiceStartRunnable = dispatchTask;
            mainHandler.postDelayed(dispatchTask, 220L);
        } else if (pcOnlineHint) {
            dispatchTask.run();
        } else if (Looper.myLooper() == Looper.getMainLooper()) {
            offlineStartTask.run();
        } else {
            pendingVoiceStartRunnable = offlineStartTask;
            mainHandler.post(offlineStartTask);
        }
        return true;
    }

    @JavascriptInterface
    public void stopVoiceCommand() {
        final boolean hadPending = (pendingVoiceStartRunnable != null);
        final boolean hadPcVoice = (pcVoiceThread != null);
        pcVoiceCancel.set(true);
        pcVoiceGen.incrementAndGet();
        cancelPendingVoiceStart();
        Runnable stopTask = new Runnable() {
            @Override
            public void run() {
                boolean wasActive = voiceListening || hadPending || hadPcVoice || speechRecognizer != null;
                String s = activeVoiceSource;
                voiceListening = false;
                destroySpeechRecognizerInternal();
                if (!destroyed && wasActive && !hadPcVoice) {
                    emitVoiceState("idle", "", "[]", s, false);
                }
                if (!hadPcVoice) {
                    scheduleResumePhoneMicIfNeeded();
                }
            }
        };
        if (Looper.myLooper() == Looper.getMainLooper()) {
            stopTask.run();
        } else {
            mainHandler.post(stopTask);
        }
    }
}
