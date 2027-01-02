package com.guillebrito.mando.hub;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.content.pm.ServiceInfo;
import android.os.Build;
import android.os.IBinder;
import android.os.PowerManager;

/**
 * Keeps the phone microphone stream alive in the background with an ongoing notification
 * and a partial wake lock while streaming audio to the PC.
 */
public class PhoneMicService extends Service {

    private static final String CHANNEL_ID = "mando_mic";
    private static final String CHANNEL_NAME = "Micrófono Mando";
    private static final int NOTIF_ID = 4102;
    private static final String ACTION_START = "com.guillebrito.mando.hub.MIC_START";
    private static final String ACTION_STOP = "com.guillebrito.mando.hub.MIC_STOP";
    private static final long WAKELOCK_TIMEOUT_MS = 4L * 60L * 60L * 1000L; // 4 hours safety cap

    private static volatile Runnable stopCallback = null;
    private static volatile boolean serviceRunning = false;
    private PowerManager.WakeLock wakeLock = null;
    private boolean stoppingFromAction = false;

    public static void setStopCallback(Runnable cb) {
        stopCallback = cb;
    }

    public static void clearStopCallback(Runnable cb) {
        if (stopCallback == cb) {
            stopCallback = null;
        }
    }

    public static void start(Context ctx) {
        if (ctx == null) return;
        try {
            Intent intent = new Intent(ctx, PhoneMicService.class);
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
        if (ctx == null || !serviceRunning) return;
        serviceRunning = false;
        try {
            ctx.stopService(new Intent(ctx, PhoneMicService.class));
        } catch (Throwable ignored) {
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
            serviceRunning = false;
            stoppingFromAction = true;
            Runnable cb = stopCallback;
            if (cb != null) {
                try {
                    cb.run();
                } catch (Throwable ignored) {
                }
            }
            releaseWakeLock();
            stopForegroundCompat();
            stopSelf();
            return START_NOT_STICKY;
        }

        stoppingFromAction = false;
        serviceRunning = true;
        ensureNotificationChannel();
        Notification notif = buildNotification();
        startForegroundCompat(notif);
        acquireWakeLock();
        return START_NOT_STICKY;
    }

    @Override
    public void onDestroy() {
        boolean wasRunning = serviceRunning;
        serviceRunning = false;
        releaseWakeLock();
        if (wasRunning && !stoppingFromAction) {
            Runnable cb = stopCallback;
            if (cb != null) {
                try {
                    cb.run();
                } catch (Throwable ignored) {
                }
            }
        }
        stoppingFromAction = false;
        super.onDestroy();
    }

    private void startForegroundCompat(Notification notif) {
        try {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                startForeground(NOTIF_ID, notif, ServiceInfo.FOREGROUND_SERVICE_TYPE_MICROPHONE);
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
            ch.setDescription("Mantiene activo el micrófono del celular mientras transmite a la PC.");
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
        PendingIntent contentPi = PendingIntent.getActivity(this, 0, openIntent, piFlags);

        Intent stopIntent = new Intent(this, PhoneMicService.class);
        stopIntent.setAction(ACTION_STOP);
        PendingIntent stopPi = PendingIntent.getService(this, 1, stopIntent, piFlags);

        Notification.Builder builder;
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            builder = new Notification.Builder(this, CHANNEL_ID);
        } else {
            builder = new Notification.Builder(this);
            builder.setPriority(Notification.PRIORITY_LOW);
        }

        builder.setSmallIcon(R.drawable.ic_notif_mic)
                .setContentTitle("Micrófono Mando activo")
                .setContentText("Transmitiendo audio a la PC")
                .setOngoing(true)
                .setOnlyAlertOnce(true)
                .setContentIntent(contentPi)
                .addAction(new Notification.Action.Builder(0, "Detener", stopPi).build());

        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
            builder.setForegroundServiceBehavior(Notification.FOREGROUND_SERVICE_IMMEDIATE);
        }
        return builder.build();
    }

    private void acquireWakeLock() {
        try {
            if (wakeLock == null) {
                PowerManager pm = (PowerManager) getSystemService(Context.POWER_SERVICE);
                if (pm != null) {
                    wakeLock = pm.newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "mando:PhoneMicWakeLock");
                    wakeLock.setReferenceCounted(false);
                }
            }
            if (wakeLock != null && !wakeLock.isHeld()) {
                wakeLock.acquire(WAKELOCK_TIMEOUT_MS);
            }
        } catch (Throwable ignored) {
        }
    }

    private void releaseWakeLock() {
        try {
            if (wakeLock != null && wakeLock.isHeld()) {
                wakeLock.release();
            }
        } catch (Throwable ignored) {
        }
    }
}
