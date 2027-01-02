package com.guillebrito.mando.hub;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.os.PowerManager;

import org.json.JSONObject;

import java.util.List;

/**
 * Fires discrete Kelvinator/Gree 128-bit AC IR bursts even when the phone is locked or in Doze.
 */
public class AcTimerReceiver extends BroadcastReceiver {

    @Override
    public void onReceive(final Context context, final Intent intent) {
        if (context == null) return;
        final PendingResult pending = goAsync();
        final Context appCtx = context.getApplicationContext();
        final String timerId = (intent != null) ? intent.getStringExtra(MandoBridge.EXTRA_TIMER_ID) : null;

        try {
            new Thread(new Runnable() {
                @Override
                public void run() {
                    PowerManager.WakeLock wl = null;
                    try {
                        PowerManager pm = (PowerManager) appCtx.getSystemService(Context.POWER_SERVICE);
                        if (pm != null) {
                            wl = pm.newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "mando:ac_timer_ir");
                            wl.setReferenceCounted(false);
                            wl.acquire(10000L);
                        }

                        SharedPreferences prefs = appCtx.getSharedPreferences(
                                MandoBridge.PREFS_NAME, Context.MODE_PRIVATE);

                        boolean found = false;
                        String target = "ac";
                        boolean powerOn = false;
                        int mode = 1;
                        int temp = 24;
                        int fan = 0;
                        boolean swing = false;
                        boolean turbo = false;
                        boolean light = true;
                        boolean xfan = false;

                        synchronized (MandoBridge.acTimersLock) {
                            if (timerId != null && !timerId.isEmpty()) {
                                List<JSONObject> timers = MandoBridge.loadAcTimersRawLocked(prefs);
                                boolean removed = false;
                                for (int i = timers.size() - 1; i >= 0; i--) {
                                    JSONObject obj = timers.get(i);
                                    if (timerId.equals(obj.optString("id", ""))) {
                                        if (!found) {
                                            found = true;
                                            target = obj.optString("target", "ac");
                                            powerOn = "on".equalsIgnoreCase(obj.optString("action", "off"));
                                            mode = obj.optInt("mode", 1);
                                            temp = obj.optInt("temp", 24);
                                            fan = obj.optInt("fan", 0);
                                            swing = obj.optBoolean("swing", false);
                                            turbo = obj.optBoolean("turbo", false);
                                            light = obj.optBoolean("light", true);
                                            xfan = obj.optBoolean("xfan", false);
                                        }
                                        timers.remove(i);
                                        removed = true;
                                    }
                                }
                                if (removed) {
                                    MandoBridge.saveAcTimersLocked(prefs, timers);
                                }
                            } else {
                                // Legacy single-timer fallback
                                long triggerAt = prefs.getLong(MandoBridge.KEY_AC_TIMER_TRIGGER, 0L);
                                if (triggerAt > 0L) {
                                    found = true;
                                    String action = prefs.getString(MandoBridge.KEY_AC_TIMER_ACTION, "off");
                                    powerOn = "on".equalsIgnoreCase(action);
                                    mode = prefs.getInt(MandoBridge.KEY_AC_TIMER_MODE, 1);
                                    temp = prefs.getInt(MandoBridge.KEY_AC_TIMER_TEMP, 24);
                                    fan = prefs.getInt(MandoBridge.KEY_AC_TIMER_FAN, 0);
                                    swing = prefs.getBoolean(MandoBridge.KEY_AC_TIMER_SWING, false);
                                    turbo = prefs.getBoolean(MandoBridge.KEY_AC_TIMER_TURBO, false);
                                    light = prefs.getBoolean(MandoBridge.KEY_AC_TIMER_LIGHT, true);
                                    xfan = prefs.getBoolean(MandoBridge.KEY_AC_TIMER_XFAN, false);
                                    MandoBridge.clearLegacyAcTimerKeysLocked(prefs);
                                }
                            }
                        }

                        if (!found) {
                            return;
                        }

                        if ("tv".equalsIgnoreCase(target)) {
                            MandoBridge.sendTvAutoPowerStatic(appCtx, powerOn ? "on" : "off");
                            return;
                        }

                        MandoBridge.AcSendResult res = MandoBridge.sendAcGreeWithBeepRetrySync(
                                appCtx, powerOn, mode, temp, fan, swing, turbo, false, light, xfan,
                                4, powerOn ? "Timer: Encender aire" : "Timer: Apagar aire", true);
                        // If mic confirmation wasn't available (e.g. background Doze restriction),
                        // follow up with 2 extra bursts @ 700ms (total 3x Kelvinator 128-bit).
                        if (res.irSent && res.noMic && !res.cancelled) {
                            for (int i = 0; i < 2; i++) {
                                try {
                                    Thread.sleep(700L);
                                } catch (InterruptedException ie) {
                                    break;
                                }
                                MandoBridge.sendAcGreeFullStatic(
                                        appCtx, powerOn, mode, temp, fan, swing, turbo, false, light, xfan);
                            }
                        }
                    } catch (Throwable ignored) {
                    } finally {
                        if (wl != null && wl.isHeld()) {
                            try { wl.release(); } catch (Exception ignored) {}
                        }
                        try { pending.finish(); } catch (Exception ignored) {}
                    }
                }
            }, "ac_timer_ir").start();
        } catch (Throwable ignored) {
            try { pending.finish(); } catch (Exception ignored2) {}
        }
    }
}
