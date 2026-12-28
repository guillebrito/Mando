package com.guillebrito.pcmonitor;

import android.app.PendingIntent;
import android.appwidget.AppWidgetManager;
import android.appwidget.AppWidgetProvider;
import android.content.ComponentName;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.widget.RemoteViews;

import org.json.JSONObject;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.text.SimpleDateFormat;
import java.util.Date;
import java.util.Locale;
import java.util.zip.GZIPInputStream;

/**
 * Android home screen widget (4x2 Stealth OLED) with quick telemetry, PC controls, and offline IR.
 */
public class PCMonitorWidgetProvider extends AppWidgetProvider {

    public static final String ACTION_REFRESH = "com.guillebrito.pcmonitor.widget.ACTION_REFRESH";
    public static final String ACTION_MEDIA_PLAYPAUSE = "com.guillebrito.pcmonitor.widget.ACTION_MEDIA_PLAYPAUSE";
    public static final String ACTION_MUTE_PC = "com.guillebrito.pcmonitor.widget.ACTION_MUTE_PC";
    public static final String ACTION_TV_POWER = "com.guillebrito.pcmonitor.widget.ACTION_TV_POWER";
    public static final String ACTION_AC_TOGGLE = "com.guillebrito.pcmonitor.widget.ACTION_AC_TOGGLE";

    private static final String KEY_WIDGET_ONLINE = "widget_online";
    private static final String KEY_WIDGET_CPU = "widget_cpu";
    private static final String KEY_WIDGET_GPU = "widget_gpu";
    private static final String KEY_WIDGET_RAM = "widget_ram";
    private static final String KEY_WIDGET_MUTED = "widget_muted";
    private static final String KEY_WIDGET_STATUS = "widget_status";

    private static final String DEFAULT_SERVER_URL = "http://127.0.0.1:8080";
    private static final String USER_AGENT = "PCMonitor-Android-Widget/1.0";
    private static final int CONNECT_TIMEOUT_MS = 1800;
    private static final int READ_TIMEOUT_MS = 2200;
    private static final int MAX_RESPONSE_BYTES = 512 * 1024;

    private static final int REQ_OPEN_HEADER = 5101;
    private static final int REQ_OPEN_STATS = 5102;
    private static final int REQ_VOICE = 5103;
    private static final int REQ_REFRESH = 5104;
    private static final int REQ_MEDIA = 5105;
    private static final int REQ_MUTE = 5106;
    private static final int REQ_TV = 5107;
    private static final int REQ_AC = 5108;

    public static void requestRefresh(Context context) {
        if (context == null) return;
        try {
            Context appCtx = context.getApplicationContext();
            AppWidgetManager mgr = AppWidgetManager.getInstance(appCtx);
            int[] ids = mgr.getAppWidgetIds(new ComponentName(appCtx, PCMonitorWidgetProvider.class));
            if (ids == null || ids.length == 0) return;

            Intent intent = new Intent(appCtx, PCMonitorWidgetProvider.class);
            intent.setAction(ACTION_REFRESH);
            intent.putExtra(AppWidgetManager.EXTRA_APPWIDGET_IDS, ids);
            appCtx.sendBroadcast(intent);
        } catch (Exception ignored) {
        }
    }

    /**
     * Re-renders all widgets from cached SharedPreferences without performing any network I/O.
     */
    public static void refreshCachedUi(Context context) {
        if (context == null) return;
        try {
            Context appCtx = context.getApplicationContext();
            if (appCtx == null) appCtx = context;
            AppWidgetManager mgr = AppWidgetManager.getInstance(appCtx);
            int[] ids = mgr.getAppWidgetIds(new ComponentName(appCtx, PCMonitorWidgetProvider.class));
            if (ids == null || ids.length == 0) return;
            renderAllWidgets(appCtx, ids, null);
        } catch (Exception ignored) {
        }
    }

    @Override
    public void onUpdate(Context context, AppWidgetManager appWidgetManager, int[] appWidgetIds) {
        if (context == null) return;
        final Context appCtx = context.getApplicationContext();
        final int[] targetIds = getTargetWidgetIds(appCtx, appWidgetManager, appWidgetIds);
        if (targetIds.length == 0) return;

        // Render cached state immediately so buttons and last telemetry are ready right away.
        renderAllWidgets(appCtx, targetIds, null);

        final PendingResult pending = goAsync();
        new Thread(new Runnable() {
            @Override
            public void run() {
                try {
                    refreshStatsAndUpdateWidgets(appCtx, targetIds);
                } catch (Exception ignored) {
                } finally {
                    try {
                        pending.finish();
                    } catch (Exception ignored) {
                    }
                }
            }
        }, "widget_update").start();
    }

    @Override
    public void onReceive(Context context, Intent intent) {
        super.onReceive(context, intent);
        if (context == null || intent == null) return;

        final String action = intent.getAction();
        if (!ACTION_REFRESH.equals(action)
                && !ACTION_MEDIA_PLAYPAUSE.equals(action)
                && !ACTION_MUTE_PC.equals(action)
                && !ACTION_TV_POWER.equals(action)
                && !ACTION_AC_TOGGLE.equals(action)) {
            return;
        }

        final Context appCtx = context.getApplicationContext();
        final int[] requestedIds = intent.getIntArrayExtra(AppWidgetManager.EXTRA_APPWIDGET_IDS);
        final PendingResult pending = goAsync();

        new Thread(new Runnable() {
            @Override
            public void run() {
                try {
                    AppWidgetManager mgr = AppWidgetManager.getInstance(appCtx);
                    int[] ids = getTargetWidgetIds(appCtx, mgr, requestedIds);
                    if (ids.length == 0) return;

                    if (ACTION_REFRESH.equals(action)) {
                        refreshStatsAndUpdateWidgets(appCtx, ids);
                    } else if (ACTION_MEDIA_PLAYPAUSE.equals(action)) {
                        handleMediaPlayPause(appCtx, ids);
                    } else if (ACTION_MUTE_PC.equals(action)) {
                        handleMutePc(appCtx, ids);
                    } else if (ACTION_TV_POWER.equals(action)) {
                        handleTvPower(appCtx, ids);
                    } else if (ACTION_AC_TOGGLE.equals(action)) {
                        handleAcToggle(appCtx, ids);
                    }
                } catch (Exception ignored) {
                } finally {
                    try {
                        pending.finish();
                    } catch (Exception ignored) {
                    }
                }
            }
        }, "widget_action").start();
    }

    private static void refreshStatsAndUpdateWidgets(Context appCtx, int[] ids) {
        SharedPreferences prefs = appCtx.getSharedPreferences(PCMonitorBridge.PREFS_NAME, Context.MODE_PRIVATE);
        String body = executeRequestWithFallback(appCtx, "GET", "/api/stats");
        boolean parsedOk = false;

        if (body != null && body.length() > 0) {
            try {
                JSONObject root = new JSONObject(body);
                JSONObject cpuObj = root.optJSONObject("cpu");
                JSONObject gpuObj = root.optJSONObject("gpu");
                JSONObject ramObj = root.optJSONObject("ram");
                JSONObject audioObj = root.optJSONObject("audio");

                String cpuText = formatUsageTemp(cpuObj);
                String gpuText = formatUsageTemp(gpuObj);
                String ramText = formatRam(ramObj);
                boolean muted = audioObj != null && audioObj.optBoolean("muted", false);
                long nowMs = System.currentTimeMillis();
                String status = formatTime(nowMs);

                SharedPreferences.Editor ed = prefs.edit();
                ed.putBoolean(KEY_WIDGET_ONLINE, true);
                ed.putString(KEY_WIDGET_CPU, cpuText);
                ed.putString(KEY_WIDGET_GPU, gpuText);
                ed.putString(KEY_WIDGET_RAM, ramText);
                ed.putBoolean(KEY_WIDGET_MUTED, muted);
                ed.putString(KEY_WIDGET_STATUS, status);
                ed.commit();
                parsedOk = true;
            } catch (Exception ignored) {
            }
        }

        if (!parsedOk) {
            SharedPreferences.Editor ed = prefs.edit();
            ed.putBoolean(KEY_WIDGET_ONLINE, false);
            ed.putString(KEY_WIDGET_STATUS, "Sin conexión");
            ed.commit();
        }

        renderAllWidgets(appCtx, ids, null);
    }

    private static void handleMediaPlayPause(Context appCtx, int[] ids) {
        PCMonitorBridge.vibrateWidgetTapStatic(appCtx);
        String body = executeRequestWithFallback(appCtx, "POST", "/api/media/playpause");
        boolean ok = body != null;
        String feedback = ok ? "Play / Pausa" : "PC sin conexión";

        SharedPreferences prefs = appCtx.getSharedPreferences(PCMonitorBridge.PREFS_NAME, Context.MODE_PRIVATE);
        SharedPreferences.Editor ed = prefs.edit();
        ed.putBoolean(KEY_WIDGET_ONLINE, ok);
        ed.putString(KEY_WIDGET_STATUS, feedback);
        ed.commit();

        renderAllWidgets(appCtx, ids, feedback);
    }

    private static void handleMutePc(Context appCtx, int[] ids) {
        PCMonitorBridge.vibrateWidgetTapStatic(appCtx);
        String body = executeRequestWithFallback(appCtx, "POST", "/api/volume/mute");
        SharedPreferences prefs = appCtx.getSharedPreferences(PCMonitorBridge.PREFS_NAME, Context.MODE_PRIVATE);
        String feedback;

        if (body != null) {
            try {
                JSONObject json = new JSONObject(body);
                boolean muted = json.optBoolean("muted", false);
                feedback = muted ? "PC silenciada" : "Audio activo";
                SharedPreferences.Editor ed = prefs.edit();
                ed.putBoolean(KEY_WIDGET_ONLINE, true);
                ed.putBoolean(KEY_WIDGET_MUTED, muted);
                ed.putString(KEY_WIDGET_STATUS, feedback);
                ed.commit();
            } catch (Exception e) {
                feedback = "PC sin conexión";
                prefs.edit()
                        .putBoolean(KEY_WIDGET_ONLINE, false)
                        .putString(KEY_WIDGET_STATUS, feedback)
                        .commit();
            }
        } else {
            feedback = "PC sin conexión";
            prefs.edit()
                    .putBoolean(KEY_WIDGET_ONLINE, false)
                    .putString(KEY_WIDGET_STATUS, feedback)
                    .commit();
        }

        renderAllWidgets(appCtx, ids, feedback);
    }

    private static void handleTvPower(Context appCtx, int[] ids) {
        PCMonitorBridge.vibrateWidgetTapStatic(appCtx);
        boolean ok = PCMonitorBridge.sendTvIrStatic(appCtx, "toggle");
        String feedback = ok ? "TV IR enviado" : "Sin emisor IR";

        SharedPreferences prefs = appCtx.getSharedPreferences(PCMonitorBridge.PREFS_NAME, Context.MODE_PRIVATE);
        prefs.edit().putString(KEY_WIDGET_STATUS, feedback).commit();

        renderAllWidgets(appCtx, ids, feedback);
    }

    private static void handleAcToggle(Context appCtx, int[] ids) {
        PCMonitorBridge.vibrateWidgetTapStatic(appCtx);
        boolean ok = PCMonitorBridge.toggleAcFromWidgetStatic(appCtx);
        String feedback = ok ? PCMonitorBridge.getLastAcStatusLabelStatic(appCtx) : "Sin emisor IR";

        SharedPreferences prefs = appCtx.getSharedPreferences(PCMonitorBridge.PREFS_NAME, Context.MODE_PRIVATE);
        prefs.edit().putString(KEY_WIDGET_STATUS, feedback).commit();

        renderAllWidgets(appCtx, ids, feedback);
    }

    private static void renderAllWidgets(Context appCtx, int[] ids, String statusOverride) {
        AppWidgetManager mgr = AppWidgetManager.getInstance(appCtx);
        SharedPreferences prefs = appCtx.getSharedPreferences(PCMonitorBridge.PREFS_NAME, Context.MODE_PRIVATE);

        boolean online = prefs.getBoolean(KEY_WIDGET_ONLINE, false);
        String cpuText = prefs.getString(KEY_WIDGET_CPU, "--");
        String gpuText = prefs.getString(KEY_WIDGET_GPU, "--");
        String ramText = prefs.getString(KEY_WIDGET_RAM, "--");
        boolean muted = prefs.getBoolean(KEY_WIDGET_MUTED, false);
        boolean acOn = PCMonitorBridge.isLastAcPowerOnStatic(appCtx);
        String statusText = statusOverride != null
                ? statusOverride
                : prefs.getString(KEY_WIDGET_STATUS, online ? formatTime(System.currentTimeMillis()) : "Sin conexión");

        for (int appWidgetId : ids) {
            RemoteViews views = new RemoteViews(appCtx.getPackageName(), R.layout.widget_pcmonitor);

            views.setImageViewResource(
                    R.id.widget_status_dot,
                    online ? R.drawable.widget_dot_online : R.drawable.widget_dot_offline);
            views.setTextViewText(R.id.widget_status_text, statusText);
            views.setTextViewText(R.id.widget_cpu_val, cpuText);
            views.setTextViewText(R.id.widget_gpu_val, gpuText);
            views.setTextViewText(R.id.widget_ram_val, ramText);

            views.setInt(
                    R.id.widget_btn_mute,
                    "setBackgroundResource",
                    muted ? R.drawable.widget_btn_active_bg : R.drawable.widget_btn_bg);
            views.setTextViewText(R.id.widget_btn_mute_lbl, muted ? "Muted" : "Mute");

            views.setInt(
                    R.id.widget_btn_ac,
                    "setBackgroundResource",
                    acOn ? R.drawable.widget_btn_active_bg : R.drawable.widget_btn_bg);
            views.setTextViewText(R.id.widget_btn_ac_lbl, acOn ? "Aire ON" : "Aire");

            wirePendingIntents(appCtx, views);

            try {
                mgr.updateAppWidget(appWidgetId, views);
            } catch (Exception ignored) {
            }
        }
    }

    private static void wirePendingIntents(Context appCtx, RemoteViews views) {
        int flags = pendingFlags();

        Intent openHeaderIntent = new Intent(appCtx, MainActivity.class);
        openHeaderIntent.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_SINGLE_TOP | Intent.FLAG_ACTIVITY_CLEAR_TOP);
        PendingIntent openHeaderPi = PendingIntent.getActivity(appCtx, REQ_OPEN_HEADER, openHeaderIntent, flags);
        views.setOnClickPendingIntent(R.id.widget_header_open, openHeaderPi);

        Intent openStatsIntent = new Intent(appCtx, MainActivity.class);
        openStatsIntent.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_SINGLE_TOP | Intent.FLAG_ACTIVITY_CLEAR_TOP);
        PendingIntent openStatsPi = PendingIntent.getActivity(appCtx, REQ_OPEN_STATS, openStatsIntent, flags);
        views.setOnClickPendingIntent(R.id.widget_stats_row, openStatsPi);

        Intent voiceIntent = new Intent(appCtx, MainActivity.class);
        voiceIntent.putExtra("start_voice", "widget");
        voiceIntent.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_SINGLE_TOP | Intent.FLAG_ACTIVITY_CLEAR_TOP);
        PendingIntent voicePi = PendingIntent.getActivity(appCtx, REQ_VOICE, voiceIntent, flags);
        views.setOnClickPendingIntent(R.id.widget_btn_voice, voicePi);

        views.setOnClickPendingIntent(R.id.widget_btn_refresh, buildBroadcastPi(appCtx, ACTION_REFRESH, REQ_REFRESH, flags));
        views.setOnClickPendingIntent(R.id.widget_btn_media, buildBroadcastPi(appCtx, ACTION_MEDIA_PLAYPAUSE, REQ_MEDIA, flags));
        views.setOnClickPendingIntent(R.id.widget_btn_mute, buildBroadcastPi(appCtx, ACTION_MUTE_PC, REQ_MUTE, flags));
        views.setOnClickPendingIntent(R.id.widget_btn_tv, buildBroadcastPi(appCtx, ACTION_TV_POWER, REQ_TV, flags));
        views.setOnClickPendingIntent(R.id.widget_btn_ac, buildBroadcastPi(appCtx, ACTION_AC_TOGGLE, REQ_AC, flags));
    }

    private static PendingIntent buildBroadcastPi(Context appCtx, String action, int requestCode, int flags) {
        Intent intent = new Intent(appCtx, PCMonitorWidgetProvider.class);
        intent.setAction(action);
        return PendingIntent.getBroadcast(appCtx, requestCode, intent, flags);
    }

    private static int pendingFlags() {
        return PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE;
    }

    private static int[] getTargetWidgetIds(Context appCtx, AppWidgetManager mgr, int[] candidateIds) {
        if (candidateIds != null && candidateIds.length > 0) {
            return candidateIds;
        }
        if (mgr == null) return new int[0];
        int[] ids = mgr.getAppWidgetIds(new ComponentName(appCtx, PCMonitorWidgetProvider.class));
        return ids != null ? ids : new int[0];
    }

    private static String executeRequestWithFallback(Context appCtx, String method, String path) {
        String savedUrl = PCMonitorBridge.getSavedServerUrlStatic(appCtx);
        if (savedUrl == null) savedUrl = "";
        savedUrl = savedUrl.trim();
        while (savedUrl.endsWith("/")) {
            savedUrl = savedUrl.substring(0, savedUrl.length() - 1);
        }
        if (savedUrl.isEmpty()) {
            savedUrl = DEFAULT_SERVER_URL;
        }

        String res = executeHttp(method, savedUrl + path);
        if (res == null && !DEFAULT_SERVER_URL.equalsIgnoreCase(savedUrl)) {
            res = executeHttp(method, DEFAULT_SERVER_URL + path);
        }
        return res;
    }

    private static String executeHttp(String method, String fullUrl) {
        HttpURLConnection conn = null;
        try {
            URL url = new URL(fullUrl);
            conn = (HttpURLConnection) url.openConnection();
            conn.setRequestMethod(method);
            conn.setConnectTimeout(CONNECT_TIMEOUT_MS);
            conn.setReadTimeout(READ_TIMEOUT_MS);
            conn.setUseCaches(false);
            conn.setRequestProperty("User-Agent", USER_AGENT);
            conn.setRequestProperty("Accept-Encoding", "gzip");
            conn.setRequestProperty("Connection", "close");

            if ("POST".equals(method)) {
                conn.setDoOutput(true);
                conn.setFixedLengthStreamingMode(0);
            }

            int code = conn.getResponseCode();
            if (code != 200) {
                InputStream err = conn.getErrorStream();
                if (err != null) {
                    try { err.close(); } catch (Exception ignored) {}
                }
                return null;
            }
            return readBody(conn);
        } catch (Exception e) {
            return null;
        } finally {
            if (conn != null) {
                try {
                    conn.disconnect();
                } catch (Exception ignored) {
                }
            }
        }
    }

    private static String readBody(HttpURLConnection conn) throws IOException {
        InputStream raw = conn.getInputStream();
        if (raw == null) return "";

        InputStream in = raw;
        try {
            String encoding = conn.getContentEncoding();
            if (encoding != null && encoding.toLowerCase(Locale.US).contains("gzip")) {
                in = new GZIPInputStream(raw);
            }

            ByteArrayOutputStream out = new ByteArrayOutputStream();
            byte[] buf = new byte[4096];
            int total = 0;
            int n;
            while ((n = in.read(buf)) != -1) {
                total += n;
                if (total > MAX_RESPONSE_BYTES) {
                    throw new IOException("Response too large");
                }
                out.write(buf, 0, n);
            }
            return out.toString(StandardCharsets.UTF_8.name());
        } finally {
            try {
                in.close();
            } catch (Exception ignored) {
            }
        }
    }

    private static String formatUsageTemp(JSONObject obj) {
        if (obj == null) return "--";
        double usage = optValidDouble(obj, "usage");
        double temp = optValidDouble(obj, "temp");
        boolean hasUsage = usage >= 0.0;
        boolean hasTemp = temp >= 0.0;

        if (hasUsage && hasTemp) {
            return Math.round(usage) + "% · " + Math.round(temp) + "°";
        }
        if (hasUsage) {
            return Math.round(usage) + "%";
        }
        if (hasTemp) {
            return Math.round(temp) + "°";
        }
        return "--";
    }

    private static String formatRam(JSONObject obj) {
        if (obj == null) return "--";
        double pct = optValidDouble(obj, "percent");
        if (pct >= 0.0) {
            return Math.round(pct) + "%";
        }
        double used = optValidDouble(obj, "usedGB");
        double total = optValidDouble(obj, "totalGB");
        if (used >= 0.0 && total > 0.0) {
            return String.format(Locale.US, "%.1f/%.0fG", used, total);
        }
        return "--";
    }

    private static double optValidDouble(JSONObject obj, String key) {
        if (obj == null || !obj.has(key) || obj.isNull(key)) return -1.0;
        double v = obj.optDouble(key, -1.0);
        if (Double.isNaN(v) || Double.isInfinite(v) || v < 0.0) return -1.0;
        return v;
    }

    private static String formatTime(long ms) {
        return new SimpleDateFormat("HH:mm", Locale.getDefault()).format(new Date(ms));
    }
}
