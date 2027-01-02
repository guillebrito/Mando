package com.guillebrito.mando.hub;

import android.media.AudioFormat;
import android.media.AudioRecord;
import android.media.MediaRecorder;
import android.media.audiofx.AcousticEchoCanceler;
import android.media.audiofx.AutomaticGainControl;
import android.media.audiofx.NoiseSuppressor;
import android.os.Build;
import android.os.Looper;
import android.os.Process;

import org.json.JSONObject;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.InetSocketAddress;
import java.net.Socket;
import java.net.URI;
import java.net.URLEncoder;
import java.nio.charset.StandardCharsets;
import java.util.Locale;

/**
 * Streams raw mono 16-bit PCM microphone audio to the PC server over a plain HTTP/1.1 TCP socket.
 * Pure Android SDK (API 24+), zero external dependencies.
 */
public class PhoneMicStreamer {

    public interface Listener {
        void onState(String state, String message);
    }

    private static final int CONNECT_TIMEOUT_MS = 4000;
    private static final int HEADER_READ_TIMEOUT_MS = 4000;
    private static final int ERROR_BODY_READ_TIMEOUT_MS = 1000;
    private static final int MAX_HEADER_BYTES = 16 * 1024;
    private static final int MAX_ERROR_BODY_BYTES = 4 * 1024;
    private static final String DEFAULT_ERROR_MSG = "No se pudo iniciar micrófono";

    private static final int[][] AUDIO_CANDIDATES = new int[][]{
            {MediaRecorder.AudioSource.VOICE_COMMUNICATION, 48000},
            {MediaRecorder.AudioSource.VOICE_COMMUNICATION, 44100},
            {MediaRecorder.AudioSource.MIC, 48000},
            {MediaRecorder.AudioSource.MIC, 44100}
    };

    private final Listener listener;
    private final Object lock = new Object();
    private volatile Session currentSession;

    public PhoneMicStreamer(Listener listener) {
        this.listener = listener;
    }

    public boolean start(String serverUrl) {
        final String url = (serverUrl != null) ? serverUrl.trim() : "";
        if (url.isEmpty()) {
            emitState("error", "URL del servidor no configurada");
            return false;
        }

        final Session previous;
        final Session session;
        synchronized (lock) {
            previous = currentSession;
            if (previous != null) {
                previous.stopRequested = true;
            }
            session = new Session(url, previous);
            currentSession = session;
        }

        if (previous != null) {
            previous.abort();
        }

        Thread t = new Thread(new Runnable() {
            @Override
            public void run() {
                runSession(session);
            }
        }, "PhoneMicStreamer");
        t.setPriority(Thread.MAX_PRIORITY);
        session.thread = t;
        t.start();
        return true;
    }

    public void stop() {
        final Session session;
        synchronized (lock) {
            session = currentSession;
            if (session == null) {
                return;
            }
            session.stopRequested = true;
        }
        session.abort();
    }

    public boolean isActive() {
        Session s = currentSession;
        return s != null && s.active && !s.stopRequested;
    }

    private boolean isCurrent(Session session) {
        synchronized (lock) {
            return currentSession == session;
        }
    }

    private void emitIfCurrent(Session session, String state, String message) {
        if (!isCurrent(session)) {
            return;
        }
        if ("error".equals(state)) {
            session.errorEmitted = true;
        }
        emitState(state, message);
    }

    private void emitState(String state, String message) {
        if (listener != null) {
            listener.onState(state, message != null ? message : "");
        }
    }

    private void runSession(Session session) {
        try {
            Process.setThreadPriority(Process.THREAD_PRIORITY_URGENT_AUDIO);
        } catch (Throwable ignored) {
        }

        Session prev = session.previous;
        session.previous = null;
        if (prev != null && prev.thread != null) {
            try {
                prev.thread.join(350L);
            } catch (InterruptedException ignored) {
                if (session.stopRequested) {
                    finishSession(session);
                    return;
                }
            }
        }

        if (session.stopRequested || !isCurrent(session)) {
            finishSession(session);
            return;
        }

        emitIfCurrent(session, "connecting", "");

        URI uri;
        try {
            uri = URI.create(session.serverUrl);
        } catch (Exception e) {
            emitIfCurrent(session, "error", "Dirección del servidor inválida");
            finishSession(session);
            return;
        }

        String scheme = uri.getScheme() != null ? uri.getScheme().toLowerCase(Locale.US) : "http";
        if (!"http".equals(scheme)) {
            emitIfCurrent(session, "error", "Protocolo no soportado para micrófono");
            finishSession(session);
            return;
        }

        String host = uri.getHost();
        if (host == null || host.trim().isEmpty()) {
            emitIfCurrent(session, "error", "Host del servidor inválido");
            finishSession(session);
            return;
        }
        int port = uri.getPort();
        if (port <= 0) {
            port = 80;
        }

        AudioRecord record = null;
        NoiseSuppressor ns = null;
        AcousticEchoCanceler aec = null;
        AutomaticGainControl agc = null;
        Socket socket = null;
        InputStream in = null;
        OutputStream out = null;

        try {
            // Probe and create AudioRecord BEFORE connecting so ?rate=<actualRate>&ch=1 is exact.
            AudioInitResult audioInit = openAudioRecord();
            if (audioInit == null || audioInit.record == null) {
                emitIfCurrent(session, "error", "No se pudo abrir el micrófono");
                return;
            }
            record = audioInit.record;
            int sampleRate = audioInit.sampleRate;
            int frameBytes = audioInit.frameBytes;
            session.record = record;

            if (session.stopRequested || !isCurrent(session)) {
                return;
            }

            socket = new Socket();
            socket.setTcpNoDelay(true);
            try {
                socket.setSendBufferSize(frameBytes * 8);
            } catch (Exception ignored) {
            }
            session.socket = socket;
            socket.connect(new InetSocketAddress(host, port), CONNECT_TIMEOUT_MS);

            if (session.stopRequested || !isCurrent(session)) {
                return;
            }

            socket.setSoTimeout(HEADER_READ_TIMEOUT_MS);
            in = socket.getInputStream();
            out = socket.getOutputStream();

            String hostHeader = host.contains(":") ? ("[" + host + "]:" + port) : (host + ":" + port);
            String rawModel = (Build.MODEL != null && !Build.MODEL.trim().isEmpty()) ? Build.MODEL.trim() : "Celular";
            String encName = URLEncoder.encode(rawModel, "UTF-8");
            String request = "POST /api/audio/phonemic/stream?rate=" + sampleRate + "&ch=1&name=" + encName + " HTTP/1.1\r\n"
                    + "Host: " + hostHeader + "\r\n"
                    + "Connection: close\r\n"
                    + "\r\n";
            out.write(request.getBytes(StandardCharsets.US_ASCII));
            out.flush();

            String headers = readHttpHeaders(in);
            if (headers == null || headers.isEmpty()) {
                if (!session.stopRequested) {
                    emitIfCurrent(session, "error", DEFAULT_ERROR_MSG);
                }
                return;
            }

            int statusCode = parseStatusCode(headers);
            if (statusCode != 200) {
                int contentLength = parseContentLength(headers);
                String errBody = readErrorBody(socket, in, contentLength);
                String errMsg = extractJsonError(errBody, DEFAULT_ERROR_MSG);
                if (!session.stopRequested) {
                    emitIfCurrent(session, "error", errMsg);
                }
                return;
            }

            if (session.stopRequested || !isCurrent(session)) {
                return;
            }

            try {
                socket.setSoTimeout(0);
            } catch (Exception ignored) {
            }

            int audioSessionId = record.getAudioSessionId();
            try {
                if (NoiseSuppressor.isAvailable()) {
                    ns = NoiseSuppressor.create(audioSessionId);
                    if (ns != null) {
                        ns.setEnabled(true);
                    }
                }
            } catch (Throwable ignored) {
            }
            try {
                if (AcousticEchoCanceler.isAvailable()) {
                    aec = AcousticEchoCanceler.create(audioSessionId);
                    if (aec != null) {
                        aec.setEnabled(true);
                    }
                }
            } catch (Throwable ignored) {
            }
            try {
                if (AutomaticGainControl.isAvailable()) {
                    agc = AutomaticGainControl.create(audioSessionId);
                    if (agc != null) {
                        agc.setEnabled(true);
                    }
                }
            } catch (Throwable ignored) {
            }

            if (session.stopRequested || !isCurrent(session)) {
                return;
            }

            record.startRecording();
            if (record.getRecordingState() != AudioRecord.RECORDSTATE_RECORDING) {
                if (!session.stopRequested) {
                    emitIfCurrent(session, "error", "No se pudo grabar audio");
                }
                return;
            }

            session.streaming = true;
            emitIfCurrent(session, "streaming", "");

            byte[] frame = new byte[frameBytes];
            int consecutiveZeroReads = 0;
            while (!session.stopRequested && !Thread.currentThread().isInterrupted() && isCurrent(session)) {
                int read = record.read(frame, 0, frame.length);
                if (read > 0) {
                    consecutiveZeroReads = 0;
                    out.write(frame, 0, read);
                    out.flush();
                } else if (read == 0) {
                    consecutiveZeroReads++;
                    if (consecutiveZeroReads >= 50) {
                        if (!session.stopRequested) {
                            emitIfCurrent(session, "error", "Micrófono sin datos");
                        }
                        break;
                    }
                    try {
                        Thread.sleep(10L);
                    } catch (InterruptedException ie) {
                        break;
                    }
                } else {
                    if (!session.stopRequested) {
                        emitIfCurrent(session, "error", "Error leyendo el micrófono");
                    }
                    break;
                }
            }
        } catch (IOException ioe) {
            if (!session.stopRequested && !session.errorEmitted) {
                emitIfCurrent(session, "error", "Conexión de micrófono interrumpida");
            }
        } catch (SecurityException se) {
            if (!session.stopRequested && !session.errorEmitted) {
                emitIfCurrent(session, "error", "Falta permiso de micrófono");
            }
        } catch (Throwable t) {
            if (!session.stopRequested && !session.errorEmitted) {
                emitIfCurrent(session, "error", DEFAULT_ERROR_MSG);
            }
        } finally {
            session.streaming = false;
            session.socket = null;

            releaseEffect(ns);
            releaseEffect(aec);
            releaseEffect(agc);

            synchronized (session.audioLock) {
                session.recordReleased = true;
                session.record = null;
                if (record != null) {
                    try {
                        if (record.getRecordingState() == AudioRecord.RECORDSTATE_RECORDING) {
                            record.stop();
                        }
                    } catch (Throwable ignored) {
                    }
                    try {
                        record.release();
                    } catch (Throwable ignored) {
                    }
                }
            }

            closeQuietly(out);
            closeQuietly(in);
            closeQuietly(socket);

            finishSession(session);
        }
    }

    private void finishSession(Session session) {
        session.active = false;
        session.streaming = false;
        session.previous = null;
        session.thread = null;
        boolean shouldEmitStopped = false;
        synchronized (lock) {
            if (currentSession == session) {
                currentSession = null;
                shouldEmitStopped = !session.errorEmitted;
            }
        }
        if (shouldEmitStopped) {
            emitState("stopped", "");
        }
    }

    private AudioInitResult openAudioRecord() {
        for (int i = 0; i < AUDIO_CANDIDATES.length; i++) {
            int source = AUDIO_CANDIDATES[i][0];
            int rate = AUDIO_CANDIDATES[i][1];
            int minBuf = AudioRecord.getMinBufferSize(
                    rate, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT);
            if (minBuf <= 0) {
                continue;
            }
            int frameBytes = (rate / 50) * 2;
            int bufferSize = Math.max(minBuf * 2, frameBytes * 4);
            AudioRecord candidate = null;
            try {
                candidate = new AudioRecord(
                        source,
                        rate,
                        AudioFormat.CHANNEL_IN_MONO,
                        AudioFormat.ENCODING_PCM_16BIT,
                        bufferSize);
                if (candidate.getState() == AudioRecord.STATE_INITIALIZED) {
                    return new AudioInitResult(candidate, rate, frameBytes);
                }
                candidate.release();
            } catch (Throwable ignored) {
                if (candidate != null) {
                    try {
                        candidate.release();
                    } catch (Throwable ignored2) {
                    }
                }
            }
        }
        return null;
    }

    private static String readHttpHeaders(InputStream in) throws IOException {
        ByteArrayOutputStream buf = new ByteArrayOutputStream(256);
        int state = 0;
        while (buf.size() < MAX_HEADER_BYTES) {
            int b = in.read();
            if (b == -1) {
                return null;
            }
            buf.write(b);
            if (state == 0 && b == '\r') {
                state = 1;
            } else if (state == 1 && b == '\n') {
                state = 2;
            } else if (state == 2 && b == '\r') {
                state = 3;
            } else if (state == 3 && b == '\n') {
                return buf.toString(StandardCharsets.ISO_8859_1.name());
            } else if (b == '\r') {
                state = 1;
            } else {
                state = 0;
            }
        }
        return null;
    }

    private static int parseStatusCode(String headers) {
        int lineEnd = headers.indexOf("\r\n");
        String statusLine = (lineEnd >= 0) ? headers.substring(0, lineEnd) : headers;
        int firstSpace = statusLine.indexOf(' ');
        if (firstSpace < 0) {
            return -1;
        }
        int start = firstSpace + 1;
        while (start < statusLine.length() && statusLine.charAt(start) == ' ') {
            start++;
        }
        int end = start;
        while (end < statusLine.length() && Character.isDigit(statusLine.charAt(end))) {
            end++;
        }
        if (end == start) {
            return -1;
        }
        try {
            return Integer.parseInt(statusLine.substring(start, end));
        } catch (NumberFormatException e) {
            return -1;
        }
    }

    private static int parseContentLength(String headers) {
        String[] lines = headers.split("\r\n");
        for (int i = 1; i < lines.length; i++) {
            String line = lines[i];
            int colon = line.indexOf(':');
            if (colon <= 0) continue;
            String name = line.substring(0, colon).trim().toLowerCase(Locale.US);
            if ("content-length".equals(name)) {
                try {
                    return Integer.parseInt(line.substring(colon + 1).trim());
                } catch (NumberFormatException ignored) {
                    return -1;
                }
            }
        }
        return -1;
    }

    private static String readErrorBody(Socket socket, InputStream in, int contentLength) {
        if (contentLength == 0) {
            return "";
        }
        try {
            socket.setSoTimeout(ERROR_BODY_READ_TIMEOUT_MS);
        } catch (Exception ignored) {
        }
        int target = (contentLength > 0)
                ? Math.min(contentLength, MAX_ERROR_BODY_BYTES)
                : MAX_ERROR_BODY_BYTES;
        ByteArrayOutputStream out = new ByteArrayOutputStream(Math.min(target, 512));
        byte[] tmp = new byte[512];
        try {
            while (out.size() < target) {
                int toRead = Math.min(tmp.length, target - out.size());
                int n = in.read(tmp, 0, toRead);
                if (n <= 0) {
                    break;
                }
                out.write(tmp, 0, n);
            }
        } catch (IOException ignored) {
        }
        return new String(out.toByteArray(), StandardCharsets.UTF_8);
    }

    private static String extractJsonError(String body, String fallback) {
        if (body == null || body.trim().isEmpty()) {
            return fallback;
        }
        String trimmed = body.trim();
        try {
            JSONObject obj = new JSONObject(trimmed);
            String err = obj.optString("error", "").trim();
            if (!err.isEmpty()) {
                return err;
            }
        } catch (Exception ignored) {
        }
        int start = trimmed.indexOf('{');
        int end = trimmed.lastIndexOf('}');
        if (start >= 0 && end > start) {
            try {
                JSONObject obj = new JSONObject(trimmed.substring(start, end + 1));
                String err = obj.optString("error", "").trim();
                if (!err.isEmpty()) {
                    return err;
                }
            } catch (Exception ignored) {
            }
        }
        return fallback;
    }

    private static void releaseEffect(android.media.audiofx.AudioEffect effect) {
        if (effect != null) {
            try {
                effect.release();
            } catch (Throwable ignored) {
            }
        }
    }

    private static void closeQuietly(OutputStream os) {
        if (os != null) {
            try {
                os.close();
            } catch (IOException ignored) {
            }
        }
    }

    private static void closeQuietly(InputStream is) {
        if (is != null) {
            try {
                is.close();
            } catch (IOException ignored) {
            }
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

    private static final class AudioInitResult {
        final AudioRecord record;
        final int sampleRate;
        final int frameBytes;

        AudioInitResult(AudioRecord record, int sampleRate, int frameBytes) {
            this.record = record;
            this.sampleRate = sampleRate;
            this.frameBytes = frameBytes;
        }
    }

    private static final class Session {
        final String serverUrl;
        final Object audioLock = new Object();
        volatile Session previous;
        volatile boolean active = true;
        volatile boolean streaming = false;
        volatile boolean stopRequested = false;
        volatile boolean errorEmitted = false;
        boolean recordReleased = false;
        volatile Thread thread;
        volatile Socket socket;
        volatile AudioRecord record;

        Session(String serverUrl, Session previous) {
            this.serverUrl = serverUrl;
            this.previous = previous;
        }

        void abort() {
            Thread t = thread;
            if (t != null) {
                t.interrupt();
            }
            final Socket s = socket;
            final AudioRecord r = record;
            if (s != null || r != null) {
                Runnable closer = new Runnable() {
                    @Override
                    public void run() {
                        closeQuietly(s);
                        if (r != null) {
                            synchronized (audioLock) {
                                if (!recordReleased) {
                                    try {
                                        if (r.getRecordingState() == AudioRecord.RECORDSTATE_RECORDING) {
                                            r.stop();
                                        }
                                    } catch (Throwable ignored) {
                                    }
                                }
                            }
                        }
                    }
                };
                if (Looper.myLooper() == Looper.getMainLooper()) {
                    new Thread(closer, "PhoneMicAbort").start();
                } else {
                    closer.run();
                }
            }
        }
    }
}
