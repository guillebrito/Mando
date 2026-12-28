package com.guillebrito.pcmonitor;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.hardware.ConsumerIrManager;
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
        final String timerId = (intent != null) ? intent.getStringExtra(PCMonitorBridge.EXTRA_TIMER_ID) : null;

        new Thread(new Runnable() {
            @Override
            public void run() {
                PowerManager.WakeLock wl = null;
                try {
                    PowerManager pm = (PowerManager) appCtx.getSystemService(Context.POWER_SERVICE);
                    if (pm != null) {
                        wl = pm.newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "pcmonitor:ac_timer_ir");
                        wl.setReferenceCounted(false);
                        wl.acquire(8000L);
                    }

                    SharedPreferences prefs = appCtx.getSharedPreferences(
                            PCMonitorBridge.PREFS_NAME, Context.MODE_PRIVATE);

                    boolean found = false;
                    boolean powerOn = false;
                    int mode = 1;
                    int temp = 24;
                    int fan = 0;
                    boolean swing = false;
                    boolean turbo = false;
                    boolean light = true;
                    boolean xfan = false;

                    synchronized (PCMonitorBridge.acTimersLock) {
                        if (timerId != null && !timerId.isEmpty()) {
                            List<JSONObject> timers = PCMonitorBridge.loadAcTimersRawLocked(prefs);
                            boolean removed = false;
                            for (int i = timers.size() - 1; i >= 0; i--) {
                                JSONObject obj = timers.get(i);
                                if (timerId.equals(obj.optString("id", ""))) {
                                    if (!found) {
                                        found = true;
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
                                PCMonitorBridge.saveAcTimersLocked(prefs, timers);
                            }
                        } else {
                            // Legacy single-timer fallback
                            long triggerAt = prefs.getLong(PCMonitorBridge.KEY_AC_TIMER_TRIGGER, 0L);
                            if (triggerAt > 0L) {
                                found = true;
                                String action = prefs.getString(PCMonitorBridge.KEY_AC_TIMER_ACTION, "off");
                                powerOn = "on".equalsIgnoreCase(action);
                                mode = prefs.getInt(PCMonitorBridge.KEY_AC_TIMER_MODE, 1);
                                temp = prefs.getInt(PCMonitorBridge.KEY_AC_TIMER_TEMP, 24);
                                fan = prefs.getInt(PCMonitorBridge.KEY_AC_TIMER_FAN, 0);
                                swing = prefs.getBoolean(PCMonitorBridge.KEY_AC_TIMER_SWING, false);
                                turbo = prefs.getBoolean(PCMonitorBridge.KEY_AC_TIMER_TURBO, false);
                                light = prefs.getBoolean(PCMonitorBridge.KEY_AC_TIMER_LIGHT, true);
                                xfan = prefs.getBoolean(PCMonitorBridge.KEY_AC_TIMER_XFAN, false);
                                PCMonitorBridge.clearLegacyAcTimerKeysLocked(prefs);
                            }
                        }
                    }

                    if (!found) {
                        return;
                    }

                    ConsumerIrManager ir = (ConsumerIrManager) appCtx.getSystemService(Context.CONSUMER_IR_SERVICE);
                    if (ir != null && ir.hasIrEmitter()) {
                        int[] pattern = PCMonitorBridge.buildKelvinator128Pattern(
                                powerOn, mode, temp, fan, swing, turbo, false, light, xfan);
                        boolean transmitted = false;
                        for (int i = 0; i < 3; i++) {
                            synchronized (PCMonitorBridge.irTransmitLock) {
                                ir.transmit(38000, pattern);
                            }
                            transmitted = true;
                            if (i < 2) {
                                try {
                                    Thread.sleep(700L);
                                } catch (InterruptedException ie) {
                                    break;
                                }
                            }
                        }
                        if (transmitted) {
                            prefs.edit()
                                    .putBoolean(PCMonitorBridge.KEY_AC_LAST_POWER, powerOn)
                                    .putInt(PCMonitorBridge.KEY_AC_LAST_MODE, Math.max(0, Math.min(4, mode)))
                                    .putInt(PCMonitorBridge.KEY_AC_LAST_TEMP, Math.max(16, Math.min(30, temp)))
                                    .putInt(PCMonitorBridge.KEY_AC_LAST_FAN, Math.max(0, Math.min(3, fan)))
                                    .putBoolean(PCMonitorBridge.KEY_AC_LAST_SWING, swing)
                                    .putBoolean(PCMonitorBridge.KEY_AC_LAST_TURBO, turbo)
                                    .putBoolean(PCMonitorBridge.KEY_AC_LAST_LIGHT, light)
                                    .putBoolean(PCMonitorBridge.KEY_AC_LAST_XFAN, xfan)
                                    .commit();
                            PCMonitorWidgetProvider.refreshCachedUi(appCtx);
                        }
                    }
                } catch (Exception ignored) {
                } finally {
                    if (wl != null && wl.isHeld()) {
                        try { wl.release(); } catch (Exception ignored) {}
                    }
                    try { pending.finish(); } catch (Exception ignored) {}
                }
            }
        }, "ac_timer_ir").start();
    }
}
