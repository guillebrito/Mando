(() => {
  'use strict';

  const nativeBridge = window.MandoRemote || null;

  const THEME_STORAGE_KEY = 'mando_remote_theme_v1';
  const THEME_META_BG = {
    slate: '#111317',
    moss: '#0F1412',
    stealth: '#090A0D'
  };

  const AC_MODE_META = {
    0: { label: 'Auto', cls: 'mode-auto' },
    1: { label: 'Frío', cls: 'mode-cool' },
    2: { label: 'Seco', cls: 'mode-dry' },
    3: { label: 'Ventilar', cls: 'mode-fan' },
    4: { label: 'Calor', cls: 'mode-heat' }
  };

  const POWER_CONFIRM_COPY = {
    sleep: {
      title: 'Suspender PC',
      message: 'La PC entrará en modo suspensión. Los controles de TV y Aire en el Mi A1 seguirán funcionando.',
      cta: 'Suspender'
    },
    restart: {
      title: 'Reiniciar PC',
      message: 'Se reiniciará tu computadora ahora. Asegurate de no tener trabajo sin guardar.',
      cta: 'Reiniciar'
    },
    shutdown: {
      title: 'Apagar PC',
      message: 'Se apagará tu computadora de inmediato. El Mi A1 seguirá disponible para controlar el TV y el Aire.',
      cta: 'Apagar ahora'
    }
  };

  const state = {
    hubUrl: '',
    hubReachable: false,
    hubScanning: false,
    pcOnline: false,
    hasIr: true,
    hubBattery: null,
    activeTab: 'media',
    irSubTab: 'ac',
    appVisible: true,
    activeSheetId: null,
    pendingPowerAction: null,
    consecutiveHubErrors: 0,
    lastAutoRescanMs: 0,
    lastPcStats: null,
    lastDisksSignature: '',
    acReqGen: 0,
    timersDomSig: '',
    timerSubEls: [],

    // Media smooth interpolation state
    media: {
      active: false,
      playing: false,
      title: '',
      artist: '',
      source: '',
      duration: 0,
      anchorPos: 0,
      anchorTs: 0,
      playbackRate: 1,
      trackKey: '',
      hasCover: false,
      coverVersion: -1,
      renderedCoverKey: '',
      scrubbing: false,
      scrubPos: 0,
      seekHoldUntil: 0,
      lastShownSec: -1
    },

    // Audio state
    audio: {
      volume: 50,
      muted: false,
      dragging: false,
      volHoldUntil: 0,
      devices: [],
      devicesFetchedAt: 0,
      defaultName: 'Salida predeterminada'
    },

    // IR / AC state
    ac: {
      power: false,
      mode: 1,
      temp: 24,
      fan: 0,
      swing: false,
      turbo: false,
      sleep: false,
      light: true,
      xfan: false
    },
    acTimerAction: 'off',
    sheetTimerAction: 'off',
    acTimers: [],
    acTimersSyncedAt: 0,
    irLoaded: false
  };

  const dom = {};
  let statusPollTimer = null;
  let irPollTimer = null;
  let timerCountdownInterval = null;
  let mediaProgressTimer = null;
  let toastTimer = null;
  let volDebounceTimer = null;
  let statusAbort = null;
  let irAbort = null;

  function $(id) {
    return document.getElementById(id);
  }

  function vibrate(style) {
    try {
      if (nativeBridge && typeof nativeBridge.vibrate === 'function') {
        nativeBridge.vibrate(style || 'light');
      } else if (navigator.vibrate) {
        navigator.vibrate(style === 'heavy' ? 32 : 12);
      }
    } catch (_) {
      // ignore
    }
  }

  function showToast(msg) {
    if (!dom.toast || !msg) return;
    dom.toast.textContent = msg;
    dom.toast.classList.add('is-visible');
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => {
      dom.toast.classList.remove('is-visible');
    }, 2300);
  }

  function formatTime(sec) {
    const s = Math.max(0, Math.floor(Number(sec) || 0));
    const h = Math.floor(s / 3600);
    const m = Math.floor((s % 3600) / 60);
    const r = s % 60;
    if (h > 0) {
      return `${h}:${String(m).padStart(2, '0')}:${String(r).padStart(2, '0')}`;
    }
    return `${m}:${String(r).padStart(2, '0')}`;
  }

  function formatCountdown(sec) {
    const total = Math.max(0, Math.floor(Number(sec) || 0));
    const h = Math.floor(total / 3600);
    const m = Math.floor((total % 3600) / 60);
    const s = total % 60;
    if (h > 0) return `${h}h ${String(m).padStart(2, '0')}m`;
    if (m > 0) return `${m}m ${String(s).padStart(2, '0')}s`;
    return `${s}s`;
  }

  function extractHostDisplay(url) {
    if (!url) return 'Sin dirección';
    return url.replace(/^https?:\/\//i, '');
  }

  function normalizeThemeName(raw) {
    const t = String(raw || '').trim().toLowerCase();
    if (t === 'moss' || t === 'stealth' || t === 'slate') return t;
    return 'slate';
  }

  function applyTheme(themeName) {
    const t = normalizeThemeName(themeName);
    if (document.body) {
      document.body.setAttribute('data-theme', t);
    }
    const meta = document.getElementById('themeColorMeta');
    if (meta && THEME_META_BG[t]) {
      meta.setAttribute('content', THEME_META_BG[t]);
    }
    try {
      localStorage.setItem(THEME_STORAGE_KEY, t);
    } catch (_) {
      // ignore storage errors
    }
  }

  function loadSavedTheme() {
    try {
      return normalizeThemeName(localStorage.getItem(THEME_STORAGE_KEY));
    } catch (_) {
      return 'slate';
    }
  }

  function applySafeInsets(topDp, bottomDp) {
    const top = Math.max(12, Number(topDp) || 0);
    const bottom = Math.max(8, Number(bottomDp) || 0);
    document.documentElement.style.setProperty('--safe-top', `${top}px`);
    document.documentElement.style.setProperty('--safe-bottom', `${bottom}px`);
  }

  // ==================== HUB HTTP CLIENT ====================
  async function hubFetchJson(path, options) {
    if (!state.hubUrl) {
      throw new Error('no_hub_url');
    }
    const opts = options || {};
    const timeoutMs = opts.timeoutMs || 3500;
    const ctrl = opts.controller || new AbortController();
    const timer = setTimeout(() => ctrl.abort(), timeoutMs);

    try {
      const fetchOpts = {
        method: opts.method || 'GET',
        signal: ctrl.signal,
        cache: 'no-store'
      };
      if (opts.body !== undefined) {
        fetchOpts.headers = { 'Content-Type': 'application/json' };
        fetchOpts.body = typeof opts.body === 'string' ? opts.body : JSON.stringify(opts.body);
      }
      const res = await fetch(`${state.hubUrl}${path}`, fetchOpts);
      const text = await res.text();
      let data = null;
      if (text) {
        try {
          data = JSON.parse(text);
        } catch (_) {
          data = { raw: text };
        }
      }
      return { ok: res.ok, status: res.status, data };
    } finally {
      clearTimeout(timer);
    }
  }

  // ==================== HEADER & SHEETS ====================
  function updateHubHeaderUI() {
    const pill = dom.hubStatusBtn;
    const lbl = dom.hubStatusLabel;
    if (!pill || !lbl) return;

    pill.classList.remove('is-online', 'is-hub-only', 'is-searching', 'is-offline');

    if (state.hubReachable && state.pcOnline) {
      pill.classList.add('is-online');
      lbl.textContent = 'Mi A1 · PC Online';
    } else if (state.hubReachable && !state.pcOnline) {
      pill.classList.add('is-hub-only');
      lbl.textContent = 'Mi A1 · PC Apagada';
    } else if (state.hubScanning) {
      pill.classList.add('is-searching');
      lbl.textContent = 'Buscando Mi A1...';
    } else {
      pill.classList.add('is-offline');
      lbl.textContent = state.hubUrl ? 'Mi A1 sin respuesta' : 'Configurar Mi A1';
    }

    if (dom.sheetHubStateText) {
      if (state.hubReachable) {
        dom.sheetHubStateText.textContent = state.pcOnline
          ? 'Hub conectado · PC Online'
          : 'Hub conectado · PC Apagada';
      } else if (state.hubScanning) {
        dom.sheetHubStateText.textContent = 'Escaneando red Wi-Fi (mDNS)...';
      } else {
        dom.sheetHubStateText.textContent = 'Sin conexión con Mi A1';
      }
    }
    if (dom.sheetHubUrlText) {
      dom.sheetHubUrlText.textContent = state.hubUrl ? extractHostDisplay(state.hubUrl) : 'No configurada';
    }
    if (dom.rescanSpinner && dom.rescanBtnLabel) {
      dom.rescanSpinner.classList.toggle('is-hidden', !state.hubScanning);
      dom.rescanBtnLabel.textContent = state.hubScanning
        ? 'Buscando Mi A1 en Wi-Fi...'
        : 'Re-escanear Wi-Fi automáticamente (mDNS)';
    }

    // IR warning banner
    if (dom.irHubWarnBanner && dom.irHubWarnText) {
      if (!state.hubReachable) {
        dom.irHubWarnBanner.classList.remove('is-hidden');
        dom.irHubWarnText.textContent = state.hubScanning
          ? 'Buscando Mando Hub en la red Wi-Fi...'
          : 'Sin conexión al Mando Hub. Tocá el estado arriba para conectar.';
      } else if (!state.hasIr) {
        dom.irHubWarnBanner.classList.remove('is-hidden');
        dom.irHubWarnText.textContent = 'El Mando Hub reportó que no tiene emisor IR disponible.';
      } else {
        dom.irHubWarnBanner.classList.add('is-hidden');
      }
    }
  }

  function openSheet(sheetId) {
    closeAllSheets(false);
    const el = $(sheetId);
    if (!el) return;
    state.activeSheetId = sheetId;
    dom.sheetBackdrop.classList.remove('is-hidden');
    el.classList.remove('is-hidden');
    vibrate('light');
  }

  function closeAllSheets(withHaptic) {
    if (!state.activeSheetId) return false;
    const el = $(state.activeSheetId);
    if (el) el.classList.add('is-hidden');
    dom.sheetBackdrop.classList.add('is-hidden');
    state.activeSheetId = null;
    if (withHaptic) vibrate('light');
    return true;
  }

  window.handleAndroidBackButton = function () {
    return closeAllSheets(true);
  };

  // ==================== TABS ====================
  function setActiveTab(tab) {
    if (!tab || tab === state.activeTab) return;
    state.activeTab = tab;
    vibrate('light');

    document.querySelectorAll('.nav-tab').forEach((btn) => {
      btn.classList.toggle('is-active', btn.dataset.tab === tab);
    });
    document.querySelectorAll('.tab-panel').forEach((sec) => {
      sec.classList.toggle('is-active', sec.id === `tab-${tab}`);
    });
    if (dom.mainScroll) dom.mainScroll.scrollTop = 0;

    if (tab === 'ir') {
      fetchIrState();
      scheduleIrPoll();
    } else {
      clearTimeout(irPollTimer);
      if (tab === 'media' && state.pcOnline && Date.now() - state.audio.devicesFetchedAt > 15000) {
        fetchAudioDevices(false);
      } else if (tab === 'pc' && state.pcOnline && state.lastPcStats) {
        renderPcHardwareStats(state.lastPcStats);
      }
    }
    syncTimerCountdownLoop();
    scheduleStatusPoll(150);
    syncMediaRaf();
  }

  function setIrSubTab(sub) {
    if (!sub || sub === state.irSubTab) return;
    state.irSubTab = sub;
    vibrate('light');
    dom.segAcBtn.classList.toggle('is-active', sub === 'ac');
    dom.segAcBtn.setAttribute('aria-selected', sub === 'ac' ? 'true' : 'false');
    dom.segTvBtn.classList.toggle('is-active', sub === 'tv');
    dom.segTvBtn.setAttribute('aria-selected', sub === 'tv' ? 'true' : 'false');
    dom.irSubAc.classList.toggle('is-hidden', sub !== 'ac');
    dom.irSubTv.classList.toggle('is-hidden', sub !== 'tv');
    if (sub === 'ac' && state.acTimers.length > 0) {
      renderAcTimers();
    }
    syncTimerCountdownLoop();
  }

  // ==================== POLLING & STATUS ====================
  function computeStatusPollIntervalMs() {
    if (!state.hubReachable) {
      const errs = Math.max(0, state.consecutiveHubErrors - 1);
      return Math.min(12000, 3000 + errs * 2500);
    }
    if (!state.pcOnline) {
      return state.activeTab === 'ir' ? 8000 : 4500;
    }
    return state.activeTab === 'ir' ? 5000 : 1500;
  }

  function scheduleStatusPoll(delayMs) {
    clearTimeout(statusPollTimer);
    if (!state.appVisible || !state.hubUrl) return;
    const interval = typeof delayMs === 'number'
      ? delayMs
      : computeStatusPollIntervalMs();
    statusPollTimer = setTimeout(pollHubStatus, interval);
  }

  function scheduleIrPoll() {
    clearTimeout(irPollTimer);
    if (!state.appVisible || state.activeTab !== 'ir' || !state.hubUrl) return;
    const delay = state.hubReachable ? 12000 : 18000;
    irPollTimer = setTimeout(() => {
      fetchIrState().finally(scheduleIrPoll);
    }, delay);
  }

  function syncTimerCountdownLoop() {
    const shouldRun = state.appVisible
      && state.activeTab === 'ir'
      && state.irSubTab === 'ac'
      && state.acTimers.length > 0;
    if (shouldRun && !timerCountdownInterval) {
      timerCountdownInterval = setInterval(renderAcTimers, 1000);
    } else if (!shouldRun && timerCountdownInterval) {
      clearInterval(timerCountdownInterval);
      timerCountdownInterval = null;
    }
  }

  async function pollHubStatus() {
    if (!state.appVisible) return;
    if (!state.hubUrl) {
      state.hubReachable = false;
      state.pcOnline = false;
      updateHubHeaderUI();
      renderMediaAvailability();
      renderPcAvailability();
      return;
    }

    if (statusAbort) {
      try { statusAbort.abort(); } catch (_) {}
    }
    const ctrl = new AbortController();
    statusAbort = ctrl;

    try {
      const resp = await hubFetchJson('/hub/pc/status', {
        timeoutMs: 2600,
        controller: ctrl
      });
      if (statusAbort !== ctrl || !state.appVisible) return;

      if (resp.ok && resp.data && resp.data.ok !== false) {
        const d = resp.data;
        const wasOnline = state.pcOnline;
        const wasReachable = state.hubReachable;
        state.consecutiveHubErrors = 0;
        state.hubReachable = true;
        state.pcOnline = Boolean(d.pcOnline && d.pc);
        if (typeof d.hasIr === 'boolean') state.hasIr = d.hasIr;
        if (d.hubBattery) state.hubBattery = d.hubBattery;

        updateHubHeaderUI();
        renderHubHealth();
        renderMediaAvailability();
        renderPcAvailability();

        if (state.pcOnline && d.pc) {
          applyPcStats(d.pc);
          if (!wasOnline || Date.now() - state.audio.devicesFetchedAt > 30000) {
            fetchAudioDevices(false);
          }
        } else {
          state.media.renderedCoverKey = '';
          stopMediaRaf();
        }

        if (!wasReachable && !state.irLoaded) {
          fetchIrState();
        }
      } else {
        handleHubPollFailure();
      }
    } catch (err) {
      if (statusAbort === ctrl && err && err.name !== 'AbortError') {
        handleHubPollFailure();
      }
    } finally {
      if (statusAbort === ctrl) {
        statusAbort = null;
        scheduleStatusPoll();
      }
    }
  }

  function handleHubPollFailure() {
    state.consecutiveHubErrors++;
    if (state.consecutiveHubErrors >= 2) {
      state.hubReachable = false;
      state.pcOnline = false;
      stopMediaRaf();
      updateHubHeaderUI();
      renderMediaAvailability();
      renderPcAvailability();
      renderHubHealth();

      const now = Date.now();
      if (nativeBridge && typeof nativeBridge.rescanHub === 'function'
          && !state.hubScanning
          && state.activeSheetId !== 'hubSheet'
          && (now - state.lastAutoRescanMs) > 20000) {
        state.lastAutoRescanMs = now;
        nativeBridge.rescanHub();
      }
    }
  }

  // ==================== MEDIA + ULTRA-FLUID rAF ====================
  function renderMediaAvailability() {
    const showOffline = !state.hubReachable || !state.pcOnline;
    dom.mediaOfflineCard.classList.toggle('is-hidden', !showOffline);
    dom.mediaLiveWrap.classList.toggle('is-hidden', showOffline);

    if (showOffline) {
      if (!state.hubReachable) {
        dom.mediaOfflineTitle.textContent = state.hubScanning ? 'Buscando Mi A1...' : 'Mando Hub desconectado';
        dom.mediaOfflineDesc.textContent = 'Verificá que el Mi A1 y tu celular estén en el mismo Wi-Fi o configurá su IP.';
      } else {
        dom.mediaOfflineTitle.textContent = 'PC apagada';
        dom.mediaOfflineDesc.textContent = 'El Mi A1 está en línea. Podés controlar el TV y el Aire mientras la PC esté apagada.';
      }
    }
  }

  function getEstimatedMediaPos(nowPerf) {
    const m = state.media;
    if (!m.active || m.duration <= 0) return 0;
    if (m.scrubbing) return m.scrubPos;
    let pos = m.anchorPos;
    if (m.playing) {
      const rate = (Number.isFinite(m.playbackRate) && m.playbackRate > 0) ? m.playbackRate : 1;
      pos += ((nowPerf - m.anchorTs) / 1000) * rate;
    }
    if (pos < 0) pos = 0;
    if (pos > m.duration) pos = m.duration;
    return pos;
  }

  function paintMediaBar(posSec, durSec) {
    const pct = durSec > 0 ? Math.max(0, Math.min(100, (posSec / durSec) * 100)) : 0;
    dom.mediaScrubFill.style.width = `${pct.toFixed(3)}%`;
    dom.mediaScrubThumb.style.left = `${pct.toFixed(3)}%`;
    dom.mediaScrubTrack.setAttribute('aria-valuenow', String(Math.round(pct)));

    const wholeSec = Math.floor(posSec);
    if (wholeSec !== state.media.lastShownSec) {
      state.media.lastShownSec = wholeSec;
      dom.mediaTimeCur.textContent = formatTime(wholeSec);
    }
  }

  function mediaProgressTick() {
    const m = state.media;
    if (!state.appVisible || !state.pcOnline || state.activeTab !== 'media'
        || !m.active || !m.playing || m.duration <= 0 || m.scrubbing) {
      stopMediaRaf();
      return;
    }
    const pos = getEstimatedMediaPos(performance.now());
    paintMediaBar(pos, m.duration);
  }

  function syncMediaRaf() {
    const m = state.media;
    const shouldRun = state.appVisible && state.pcOnline && state.activeTab === 'media'
      && m.active && m.playing && m.duration > 0 && !m.scrubbing;
    if (shouldRun && !mediaProgressTimer) {
      mediaProgressTimer = setInterval(mediaProgressTick, 250);
    } else if (!shouldRun && mediaProgressTimer) {
      clearInterval(mediaProgressTimer);
      mediaProgressTimer = null;
    }
  }

  function stopMediaRaf() {
    if (mediaProgressTimer) {
      clearInterval(mediaProgressTimer);
      mediaProgressTimer = null;
    }
  }

  function applyMediaData(media) {
    const m = state.media;
    const nowPerf = performance.now();
    const nowMs = Date.now();
    const active = Boolean(media && media.active);
    const playing = Boolean(active && media.playing);
    const title = active ? (media.title || 'Sin título') : 'Nada reproduciéndose';
    const artist = active ? (media.artist || 'Mando') : 'Iniciá música o un video en tu PC';
    const source = active ? (media.source || 'REPRODUCTOR') : 'EN ESPERA';
    const duration = active ? Math.max(0, Number(media.duration) || 0) : 0;
    const serverPos = active ? Math.max(0, Math.min(duration || 999999, Number(media.position) || 0)) : 0;
    const rawRate = active ? Number(media.playbackRate) : 1;
    const playbackRate = (Number.isFinite(rawRate) && rawRate > 0)
      ? Math.max(0.25, Math.min(4.0, rawRate))
      : 1;
    const trackKey = active ? `${title}|${artist}|${Math.round(duration)}` : '';
    const trackChanged = trackKey !== m.trackKey;
    const playChanged = playing !== m.playing;
    const rateChanged = Math.abs(playbackRate - m.playbackRate) > 0.01;
    const prevLocalPos = getEstimatedMediaPos(nowPerf);

    m.active = active;
    m.playing = playing;
    m.title = title;
    m.artist = artist;
    m.source = source;
    m.duration = duration;
    m.playbackRate = playbackRate;
    m.trackKey = trackKey;
    m.hasCover = Boolean(active && media.hasCover);
    m.coverVersion = Number(media.coverVersion) || 0;

    if (!m.scrubbing) {
      if (nowMs >= m.seekHoldUntil) {
        const drift = Math.abs(serverPos - prevLocalPos);
        const driftThreshold = Math.max(1.25, 1.25 * m.playbackRate);
        if (trackChanged || playChanged || rateChanged || !playing || drift > driftThreshold || m.anchorTs === 0) {
          m.anchorPos = serverPos;
          m.anchorTs = nowPerf;
        }
      } else if (rateChanged) {
        m.anchorPos = prevLocalPos;
        m.anchorTs = nowPerf;
      }
    }

    dom.mediaSourcePill.textContent = source;
    dom.mediaTitle.textContent = title;
    dom.mediaArtist.textContent = artist;
    dom.iconPlay.classList.toggle('is-hidden', playing);
    dom.iconPause.classList.toggle('is-hidden', !playing);
    dom.mediaScrubTrack.classList.toggle('is-disabled', !active || duration <= 0);
    dom.mediaTimeDur.textContent = formatTime(duration);

    if (!m.scrubbing) {
      const displayPos = active ? getEstimatedMediaPos(nowPerf) : 0;
      if (trackChanged) m.lastShownSec = -1;
      paintMediaBar(displayPos, duration);
    }

    // Cover image via Mando Hub proxy
    const coverKey = (m.hasCover && state.hubUrl) ? `${state.hubUrl}|${m.coverVersion}|${trackKey}` : '';
    if (coverKey !== m.renderedCoverKey) {
      m.renderedCoverKey = coverKey;
      if (coverKey) {
        dom.mediaCoverImg.src = `${state.hubUrl}/hub/pc/media/cover?v=${encodeURIComponent(m.coverVersion)}`;
        dom.mediaCoverImg.classList.remove('is-hidden');
        dom.mediaCoverPlaceholder.classList.add('is-hidden');
      } else {
        dom.mediaCoverImg.removeAttribute('src');
        dom.mediaCoverImg.classList.add('is-hidden');
        dom.mediaCoverPlaceholder.classList.remove('is-hidden');
      }
    }

    syncMediaRaf();
  }

  function applyAudioData(audio) {
    if (!audio) return;
    const now = Date.now();
    const vol = Math.max(0, Math.min(100, Math.round(Number(audio.volume) || 0)));
    const muted = Boolean(audio.muted);

    if (!state.audio.dragging && now >= state.audio.volHoldUntil) {
      state.audio.volume = vol;
      dom.volumeSlider.value = String(vol);
      dom.volumeValPill.textContent = `${vol}%`;
    }
    state.audio.muted = muted;
    dom.btnMute.classList.toggle('is-muted', muted);
    dom.iconVolOn.classList.toggle('is-hidden', muted);
    dom.iconVolMuted.classList.toggle('is-hidden', !muted);
  }

  async function sendMediaCommand(endpoint, query) {
    if (!state.pcOnline) {
      showToast('La PC está apagada');
      return;
    }
    vibrate('light');
    try {
      const path = query ? `/hub/pc/media/${endpoint}?${query}` : `/hub/pc/media/${endpoint}`;
      const res = await hubFetchJson(path, { method: 'POST', timeoutMs: 3000 });
      if (!res.ok) {
        showToast('No se pudo controlar la reproducción');
      } else {
        scheduleStatusPoll(260);
      }
    } catch (_) {
      showToast('Sin respuesta del Mando Hub');
    }
  }

  function seekDelta(deltaSec) {
    const m = state.media;
    if (!state.pcOnline || !m.active) return;
    const nowPerf = performance.now();
    const cur = getEstimatedMediaPos(nowPerf);
    const target = Math.max(0, Math.min(m.duration || cur + deltaSec, cur + deltaSec));
    m.anchorPos = target;
    m.anchorTs = nowPerf;
    m.seekHoldUntil = Date.now() + 1600;
    m.lastShownSec = -1;
    paintMediaBar(target, m.duration);
    sendMediaCommand('seek', `delta=${encodeURIComponent(deltaSec)}`);
  }

  function setupScrubbing() {
    const track = dom.mediaScrubTrack;
    if (!track) return;

    function posFromClientX(clientX) {
      const rect = track.getBoundingClientRect();
      if (rect.width <= 0) return 0;
      const ratio = Math.max(0, Math.min(1, (clientX - rect.left) / rect.width));
      return ratio * state.media.duration;
    }

    track.addEventListener('pointerdown', (e) => {
      if (!state.media.active || state.media.duration <= 0) return;
      track.setPointerCapture(e.pointerId);
      state.media.scrubbing = true;
      stopMediaRaf();
      track.classList.add('is-scrubbing');
      state.media.scrubPos = posFromClientX(e.clientX);
      state.media.lastShownSec = -1;
      paintMediaBar(state.media.scrubPos, state.media.duration);
      vibrate('light');
    });

    track.addEventListener('pointermove', (e) => {
      if (!state.media.scrubbing) return;
      state.media.scrubPos = posFromClientX(e.clientX);
      paintMediaBar(state.media.scrubPos, state.media.duration);
    });

    function finishScrub(commit) {
      if (!state.media.scrubbing) return;
      state.media.scrubbing = false;
      track.classList.remove('is-scrubbing');
      if (commit && state.media.duration > 0) {
        const targetSec = Math.round(state.media.scrubPos);
        state.media.anchorPos = targetSec;
        state.media.anchorTs = performance.now();
        state.media.seekHoldUntil = Date.now() + 1800;
        state.media.lastShownSec = -1;
        paintMediaBar(targetSec, state.media.duration);
        sendMediaCommand('seek', `pos=${encodeURIComponent(targetSec)}`);
      }
      syncMediaRaf();
    }

    track.addEventListener('pointerup', () => finishScrub(true));
    track.addEventListener('pointercancel', () => finishScrub(false));
  }

  async function fetchAudioDevices(renderSheet) {
    if (!state.hubUrl || !state.pcOnline) return;
    try {
      const res = await hubFetchJson('/hub/pc/audio/devices', { timeoutMs: 3000 });
      if (res.ok && res.data && Array.isArray(res.data.devices)) {
        state.audio.devices = res.data.devices;
        state.audio.devicesFetchedAt = Date.now();
        const def = res.data.devices.find((d) => d.isDefault) || res.data.devices[0];
        state.audio.defaultName = def ? def.name : 'Sin dispositivos';
        dom.audioOutputName.textContent = state.audio.defaultName;
        if (renderSheet) renderAudioDevicesSheet();
      }
    } catch (_) {
      if (renderSheet) {
        dom.audioDevicesList.innerHTML = '<p class="timers-empty">No se pudieron cargar las salidas</p>';
      }
    }
  }

  function renderAudioDevicesSheet() {
    const list = state.audio.devices || [];
    if (!list.length) {
      dom.audioDevicesList.innerHTML = '<p class="timers-empty">No hay salidas de audio disponibles</p>';
      return;
    }
    dom.audioDevicesList.innerHTML = '';
    list.forEach((dev) => {
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = `device-item${dev.isDefault ? ' is-default' : ''}`;

      const nameSpan = document.createElement('span');
      nameSpan.textContent = dev.name || dev.id;
      btn.appendChild(nameSpan);

      if (dev.isDefault) {
        const chk = document.createElement('span');
        chk.className = 'device-check';
        chk.textContent = '✓';
        btn.appendChild(chk);
      }

      btn.addEventListener('click', () => selectAudioOutput(dev));
      dom.audioDevicesList.appendChild(btn);
    });
  }

  async function selectAudioOutput(dev) {
    if (!dev || !dev.id) return;
    vibrate('medium');
    try {
      const res = await hubFetchJson(`/hub/pc/audio/output?id=${encodeURIComponent(dev.id)}`, {
        method: 'POST',
        body: { id: dev.id },
        timeoutMs: 3500
      });
      if (res.ok && res.data && res.data.ok !== false) {
        state.audio.defaultName = dev.name;
        dom.audioOutputName.textContent = dev.name;
        state.audio.devices = state.audio.devices.map((d) => ({
          id: d.id,
          name: d.name,
          isDefault: d.id === dev.id
        }));
        closeAllSheets(false);
        showToast(`Salida: ${dev.name}`);
      } else {
        showToast('No se pudo cambiar la salida');
      }
    } catch (_) {
      showToast('Error comunicando con Mando Hub');
    }
  }

  // ==================== IR (AC + TIMERS + TV PHILIPS) ====================
  async function fetchIrState() {
    if (!state.hubUrl) return;
    if (irAbort) {
      try { irAbort.abort(); } catch (_) {}
    }
    const ctrl = new AbortController();
    irAbort = ctrl;
    try {
      const res = await hubFetchJson('/hub/ir/state', {
        timeoutMs: 3000,
        controller: ctrl
      });
      if (irAbort !== ctrl) return;
      if (res.ok && res.data && res.data.ok !== false) {
        state.irLoaded = true;
        if (typeof res.data.hasIr === 'boolean') state.hasIr = res.data.hasIr;
        if (res.data.ac) Object.assign(state.ac, res.data.ac);
        if (res.data.timers && Array.isArray(res.data.timers.timers)) {
          state.acTimers = res.data.timers.timers;
          state.acTimersSyncedAt = Date.now();
        }
        renderAcState();
        renderAcTimers();
        syncTimerCountdownLoop();
        updateHubHeaderUI();
      }
    } catch (_) {
      // ignore transient
    } finally {
      if (irAbort === ctrl) {
        irAbort = null;
      }
    }
  }

  function renderAcState() {
    const ac = state.ac;
    const modeInfo = AC_MODE_META[ac.mode] || AC_MODE_META[1];
    dom.acHeroCard.className = `card ac-hero-card ${modeInfo.cls}${ac.power ? ' is-on' : ''}`;
    dom.btnAcPower.classList.toggle('is-on', Boolean(ac.power));
    dom.acTempValue.textContent = String(Math.max(16, Math.min(30, Number(ac.temp) || 24)));
    dom.acStateBadge.textContent = ac.power ? `Encendido · ${modeInfo.label}` : 'Apagado';
    dom.acStateBadge.classList.toggle('is-on', Boolean(ac.power));

    document.querySelectorAll('[data-ac-mode]').forEach((btn) => {
      btn.classList.toggle('is-active', Number(btn.dataset.acMode) === Number(ac.mode));
    });
    document.querySelectorAll('[data-ac-fan]').forEach((btn) => {
      btn.classList.toggle('is-active', Number(btn.dataset.acFan) === Number(ac.fan));
    });
    document.querySelectorAll('[data-ac-toggle]').forEach((btn) => {
      const key = btn.dataset.acToggle;
      btn.classList.toggle('is-active', Boolean(ac[key]));
    });
  }

  async function sendAcUpdate(patch, hapticStyle) {
    if (!state.hubReachable) {
      showToast('Sin conexión al Mando Hub');
      return;
    }
    const prev = Object.assign({}, state.ac);
    Object.assign(state.ac, patch);
    state.ac.temp = Math.max(16, Math.min(30, Number(state.ac.temp) || 24));
    renderAcState();
    vibrate(hapticStyle || 'light');

    const reqGen = ++state.acReqGen;
    try {
      const res = await hubFetchJson('/hub/ir/ac', {
        method: 'POST',
        body: {
          power: Boolean(state.ac.power),
          mode: Number(state.ac.mode),
          temp: Number(state.ac.temp),
          fan: Number(state.ac.fan),
          swing: Boolean(state.ac.swing),
          turbo: Boolean(state.ac.turbo),
          sleep: Boolean(state.ac.sleep),
          light: Boolean(state.ac.light),
          xfan: Boolean(state.ac.xfan)
        },
        timeoutMs: 8500
      });
      if (reqGen !== state.acReqGen) return;
      if (res.ok && res.data && res.data.ok !== false) {
        if (res.data.ac) {
          Object.assign(state.ac, res.data.ac);
          renderAcState();
        }
        if (res.data.confirmed === false && !res.data.noMic && !res.data.cancelled && res.data.message) {
          showToast(res.data.message);
        }
      } else {
        Object.assign(state.ac, prev);
        renderAcState();
        showToast((res.data && res.data.message) || 'El Mi A1 no pudo enviar la señal IR');
      }
    } catch (_) {
      if (reqGen !== state.acReqGen) return;
      Object.assign(state.ac, prev);
      renderAcState();
      showToast('Sin respuesta del Mando Hub');
    }
  }

  function renderAcTimers() {
    const list = state.acTimers || [];
    const elapsedSec = Math.floor((Date.now() - state.acTimersSyncedAt) / 1000);
    const activeItems = list
      .map((t) => ({
        id: t.id,
        action: t.action === 'on' ? 'on' : 'off',
        remainingSec: Math.max(0, Math.round((Number(t.remainingSec) || 0) - elapsedSec)),
        temp: t.temp,
        mode: t.mode
      }))
      .filter((t) => t.remainingSec > 0);

    if (!activeItems.length) {
      if (state.timersDomSig !== 'empty') {
        state.timersDomSig = 'empty';
        state.timerSubEls = [];
        dom.acTimersList.innerHTML = '<p class="timers-empty">Sin timers programados</p>';
      }
      if (list.length > 0) {
        state.acTimers = [];
        syncTimerCountdownLoop();
      }
      return;
    }

    const sig = activeItems.map((t) => `${t.id}:${t.action}:${t.mode}:${t.temp}`).join('|');
    if (sig === state.timersDomSig && state.timerSubEls.length === activeItems.length) {
      for (let i = 0; i < activeItems.length; i++) {
        state.timerSubEls[i].textContent = `En ${formatCountdown(activeItems[i].remainingSec)}`;
      }
      return;
    }

    state.timersDomSig = sig;
    state.timerSubEls = [];
    dom.acTimersList.innerHTML = '';
    activeItems.forEach((t) => {
      const row = document.createElement('div');
      row.className = 'timer-item';

      const info = document.createElement('div');
      info.className = 'timer-item-info';

      const title = document.createElement('span');
      title.className = 'timer-item-title';
      const modeName = (AC_MODE_META[t.mode] || AC_MODE_META[1]).label;
      title.textContent = t.action === 'on'
        ? `Encender (${modeName} ${t.temp || state.ac.temp}°C)`
        : 'Apagar aire';

      const sub = document.createElement('span');
      sub.className = 'timer-item-sub';
      sub.textContent = `En ${formatCountdown(t.remainingSec)}`;
      state.timerSubEls.push(sub);

      info.appendChild(title);
      info.appendChild(sub);

      const cancelBtn = document.createElement('button');
      cancelBtn.type = 'button';
      cancelBtn.className = 'timer-cancel-btn';
      cancelBtn.setAttribute('aria-label', 'Cancelar timer');
      cancelBtn.textContent = '×';
      cancelBtn.addEventListener('click', () => cancelAcTimer(t.id));

      row.appendChild(info);
      row.appendChild(cancelBtn);
      dom.acTimersList.appendChild(row);
    });
  }

  async function addAcTimer(action, minutes) {
    if (!state.hubReachable) {
      showToast('Sin conexión al Mando Hub');
      return;
    }
    const mins = Math.max(1, Math.min(720, Math.round(Number(minutes) || 60)));
    vibrate('medium');
    try {
      const res = await hubFetchJson('/hub/ir/ac/timer/add', {
        method: 'POST',
        body: {
          action: action === 'on' ? 'on' : 'off',
          minutes: mins,
          mode: Number(state.ac.mode),
          temp: Number(state.ac.temp),
          fan: Number(state.ac.fan),
          swing: Boolean(state.ac.swing),
          turbo: Boolean(state.ac.turbo),
          sleep: Boolean(state.ac.sleep),
          light: Boolean(state.ac.light),
          xfan: Boolean(state.ac.xfan)
        },
        timeoutMs: 3500
      });
      if (res.ok && res.data && res.data.ok !== false) {
        if (Array.isArray(res.data.timers)) {
          state.acTimers = res.data.timers;
          state.acTimersSyncedAt = Date.now();
          renderAcTimers();
          syncTimerCountdownLoop();
        } else {
          fetchIrState();
        }
        showToast(`Timer: ${action === 'on' ? 'Encender' : 'Apagar'} en ${mins} min`);
      } else {
        showToast('No se pudo programar el timer');
      }
    } catch (_) {
      showToast('Sin respuesta del Mando Hub');
    }
  }

  async function cancelAcTimer(id) {
    if (!state.hubReachable) return;
    vibrate('light');
    try {
      const res = await hubFetchJson('/hub/ir/ac/timer/cancel', {
        method: 'POST',
        body: { id: id || 'all' },
        timeoutMs: 3500
      });
      if (res.ok && res.data && res.data.ok !== false) {
        if (Array.isArray(res.data.timers)) {
          state.acTimers = res.data.timers;
          state.acTimersSyncedAt = Date.now();
          renderAcTimers();
          syncTimerCountdownLoop();
        } else {
          fetchIrState();
        }
        showToast('Timer cancelado');
      }
    } catch (_) {
      showToast('No se pudo cancelar el timer');
    }
  }

  async function sendTvCommand(cmd) {
    if (!cmd) return;
    if (!state.hubReachable) {
      showToast('Sin conexión al Mando Hub');
      return;
    }
    vibrate(cmd === 'toggle' || cmd === 'tv_ok' ? 'medium' : 'light');
    try {
      const res = await hubFetchJson(`/hub/ir/tv?cmd=${encodeURIComponent(cmd)}`, {
        method: 'POST',
        body: { cmd },
        timeoutMs: 3000
      });
      if (!res.ok || (res.data && res.data.ok === false)) {
        showToast('El Mi A1 no pudo transmitir IR TV');
      }
    } catch (_) {
      showToast('Sin respuesta del Mando Hub');
    }
  }

  // ==================== PC TELEMETRY + HUB HEALTH + POWER ====================
  function renderPcAvailability() {
    const online = state.hubReachable && state.pcOnline;
    dom.pcOfflineCard.classList.toggle('is-hidden', online);
    dom.pcStatsSection.classList.toggle('is-hidden', !online);
    dom.powerGrid.classList.toggle('is-disabled', !online);
    if (!online) {
      dom.pcActiveBanner.classList.add('is-hidden');
      dom.pcOfflineTitle.textContent = state.hubReachable ? 'PC apagada o desconectada' : 'Mando Hub desconectado';
      dom.pcOfflineSub.textContent = state.hubReachable
        ? 'El Mi A1 sigue activo. Al encender la PC verás CPU, GPU, RAM, discos y acciones de energía.'
        : 'Conectate al Mando Hub en la misma red Wi-Fi para controlar tu PC.';
    }
  }

  function renderHubHealth() {
    dom.hubHealthIp.textContent = state.hubReachable
      ? extractHostDisplay(state.hubUrl)
      : (state.hubUrl ? `${extractHostDisplay(state.hubUrl)} (sin señal)` : 'Sin vincular');

    dom.hubIrPill.textContent = state.hubReachable ? (state.hasIr ? 'IR listo' : 'Sin IR') : 'Offline';
    dom.hubIrPill.classList.toggle('is-on', state.hubReachable && state.hasIr);

    const b = state.hubBattery;
    if (state.hubReachable && b) {
      const lvl = typeof b.level === 'number' ? `${Math.round(b.level)}%` : '--%';
      dom.hubBatLevel.textContent = b.charging ? `⚡ ${lvl}` : lvl;
      dom.hubBatTemp.textContent = typeof b.tempC === 'number' ? `${b.tempC.toFixed(1)}°C` : '--°C';
      dom.hubBatState.textContent = b.charging ? 'Cargando' : (b.health === 'good' ? 'Salud OK' : (b.health || 'OK'));
    } else {
      dom.hubBatLevel.textContent = '--%';
      dom.hubBatTemp.textContent = '--°C';
      dom.hubBatState.textContent = '—';
    }
  }

  function applyPcStats(pc) {
    if (!pc) return;
    state.lastPcStats = pc;
    if (pc.theme) applyTheme(pc.theme);
    if (pc.media) applyMediaData(pc.media);
    if (pc.audio) applyAudioData(pc.audio);
    if (state.activeTab === 'pc') {
      renderPcHardwareStats(pc);
    }
  }

  function renderPcHardwareStats(pc) {
    if (!pc) return;

    // Active game / app
    const runningGames = Array.isArray(pc.runningGames) ? pc.runningGames : [];
    const activeLabel = (pc.activeApp && pc.activeApp.trim())
      ? pc.activeApp.trim()
      : (runningGames.length > 0 ? runningGames.map((g) => g.id).join(' · ') : '');
    const fps = Number(pc.fps) || 0;

    if (activeLabel) {
      dom.pcActiveBanner.classList.remove('is-hidden');
      dom.pcActiveAppName.textContent = activeLabel;
      if (fps > 0) {
        dom.pcFpsPill.textContent = `${Math.round(fps)} FPS`;
        dom.pcFpsPill.classList.remove('is-hidden');
      } else {
        dom.pcFpsPill.classList.add('is-hidden');
      }
    } else {
      dom.pcActiveBanner.classList.add('is-hidden');
    }

    // CPU
    const cpu = pc.cpu || {};
    const cpuUse = Math.max(0, Math.min(100, Math.round(Number(cpu.usage) || 0)));
    dom.cpuUsage.textContent = `${cpuUse}%`;
    dom.cpuBar.style.width = `${cpuUse}%`;
    dom.cpuTemp.textContent = (cpu.temp !== null && cpu.temp !== undefined && Number(cpu.temp) > 0)
      ? `${Math.round(cpu.temp)}°C`
      : '—';
    dom.cpuMeta.textContent = cpu.name || 'Procesador';

    // GPU
    const gpu = pc.gpu || {};
    const gpuUse = Math.max(0, Math.min(100, Math.round(Number(gpu.usage) || 0)));
    dom.gpuUsage.textContent = `${gpuUse}%`;
    dom.gpuBar.style.width = `${gpuUse}%`;
    dom.gpuTemp.textContent = (gpu.temp !== null && gpu.temp !== undefined && Number(gpu.temp) > 0)
      ? `${Math.round(gpu.temp)}°C`
      : '—';
    if (gpu.vramUsedGB !== null && gpu.vramUsedGB !== undefined && gpu.vramTotalGB) {
      dom.gpuMeta.textContent = `VRAM ${Number(gpu.vramUsedGB).toFixed(1)} / ${Number(gpu.vramTotalGB).toFixed(0)} GB`;
    } else {
      dom.gpuMeta.textContent = gpu.name || 'Gráficos';
    }

    // RAM
    const ram = pc.ram || {};
    const ramPct = Math.max(0, Math.min(100, Math.round(Number(ram.percent) || 0)));
    dom.ramPct.textContent = `${ramPct}%`;
    dom.ramBar.style.width = `${ramPct}%`;
    if (ram.usedGB !== undefined && ram.totalGB !== undefined) {
      dom.ramDetail.textContent = `${Number(ram.usedGB).toFixed(1)} / ${Number(ram.totalGB).toFixed(0)} GB`;
    }

    // Dynamic Disks (rebuild DOM only when disk signature changes)
    const disks = Array.isArray(pc.disks) ? pc.disks : [];
    const disksSig = disks
      .map((d) => `${d.drive || ''}:${Math.round(Number(d.freeGB) || 0)}:${Math.round(Number(d.usedPct) || 0)}`)
      .join('|');
    if (disksSig !== state.lastDisksSignature) {
      state.lastDisksSignature = disksSig;
      dom.disksCountPill.textContent = `${disks.length} ${disks.length === 1 ? 'disco' : 'discos'}`;
      if (!disks.length) {
        dom.disksList.innerHTML = '<p class="timers-empty">Sin información de discos</p>';
      } else {
        dom.disksList.innerHTML = '';
        disks.forEach((d) => {
          const pct = Math.max(0, Math.min(100, Math.round(Number(d.usedPct) || 0)));
          const tone = pct >= 90 ? 'fill-danger' : (pct >= 78 ? 'fill-warn' : 'fill-accent');

          const item = document.createElement('div');
          item.className = 'disk-item';

          const top = document.createElement('div');
          top.className = 'disk-row-top';

          const drv = document.createElement('span');
          drv.className = 'disk-drive';
          drv.textContent = d.drive || 'Disco';

          const sp = document.createElement('span');
          sp.className = 'disk-space';
          sp.textContent = `${Math.round(Number(d.freeGB) || 0)}GB · ${pct}%`;

          top.appendChild(drv);
          top.appendChild(sp);

          const track = document.createElement('div');
          track.className = 'bar-track disk-bar-track';
          const fill = document.createElement('div');
          fill.className = `bar-fill disk-bar-fill ${tone}`;
          fill.style.width = `${pct}%`;
          track.appendChild(fill);

          item.appendChild(top);
          item.appendChild(track);
          dom.disksList.appendChild(item);
        });
      }
    }
  }

  async function executePowerAction(action) {
    if (!action || !state.pcOnline) return;
    vibrate('heavy');
    try {
      const res = await hubFetchJson(`/hub/pc/power?action=${encodeURIComponent(action)}`, {
        method: 'POST',
        body: { action },
        timeoutMs: 3500
      });
      if (res.ok && res.data && res.data.ok !== false) {
        showToast(res.data.message || 'Comando enviado a la PC');
      } else {
        showToast((res.data && res.data.message) || 'No se pudo ejecutar la acción');
      }
    } catch (_) {
      showToast('Sin respuesta del Mando Hub');
    }
  }

  // ==================== NATIVE BRIDGE CALLBACKS ====================
  window.onRemoteSafeInsets = function (topDp, bottomDp) {
    applySafeInsets(topDp, bottomDp);
  };

  window.onRemoteVisibilityChange = function (visible) {
    const next = Boolean(visible);
    if (next === state.appVisible) return;
    state.appVisible = next;
    if (state.appVisible) {
      state.consecutiveHubErrors = 0;
      scheduleStatusPoll(80);
      if (state.activeTab === 'ir') {
        fetchIrState();
        scheduleIrPoll();
      }
      syncTimerCountdownLoop();
      syncMediaRaf();
    } else {
      clearTimeout(statusPollTimer);
      clearTimeout(irPollTimer);
      clearTimeout(volDebounceTimer);
      if (statusAbort) {
        try { statusAbort.abort(); } catch (_) {}
        statusAbort = null;
      }
      if (irAbort) {
        try { irAbort.abort(); } catch (_) {}
        irAbort = null;
      }
      syncTimerCountdownLoop();
      stopMediaRaf();
    }
  };

  window.onHubDiscoveryEvent = function (info) {
    if (!info || typeof info !== 'object') return;
    state.hubScanning = Boolean(info.scanning);

    const incomingUrl = info.hubUrl || '';
    const changed = incomingUrl && incomingUrl !== state.hubUrl;
    if (incomingUrl) {
      state.hubUrl = incomingUrl;
      if (dom.manualHubInput && document.activeElement !== dom.manualHubInput) {
        dom.manualHubInput.value = extractHostDisplay(incomingUrl);
      }
    }

    updateHubHeaderUI();
    renderHubHealth();

    if (info.event === 'found' && incomingUrl) {
      showToast(`Mando Hub encontrado (${extractHostDisplay(incomingUrl)})`);
      state.consecutiveHubErrors = 0;
      scheduleStatusPoll(50);
      fetchIrState();
    } else if (changed) {
      state.consecutiveHubErrors = 0;
      scheduleStatusPoll(50);
    }
  };

  // ==================== EVENT BINDINGS ====================
  function cacheDom() {
    const ids = [
      'hubStatusBtn', 'hubStatusLabel', 'mainScroll',
      'mediaOfflineCard', 'mediaOfflineTitle', 'mediaOfflineDesc', 'mediaLiveWrap',
      'btnGoIrFromMedia', 'btnOpenHubFromMedia',
      'mediaCoverImg', 'mediaCoverPlaceholder', 'mediaSourcePill', 'mediaTitle', 'mediaArtist',
      'mediaScrubTrack', 'mediaScrubFill', 'mediaScrubThumb', 'mediaTimeCur', 'mediaTimeDur',
      'btnMediaBack10', 'btnMediaPrev', 'btnMediaPlayPause', 'btnMediaNext', 'btnMediaFwd10',
      'iconPlay', 'iconPause',
      'btnMute', 'iconVolOn', 'iconVolMuted', 'volumeSlider', 'volumeValPill',
      'btnAudioOutput', 'audioOutputName',
      'irHubWarnBanner', 'irHubWarnText', 'segAcBtn', 'segTvBtn',
      'acHeroCard', 'acStateBadge', 'btnAcPower', 'btnAcTempDown', 'btnAcTempUp', 'acTempValue',
      'acTimersList', 'btnAcTimerCustom',
      'pcActiveBanner', 'pcActiveAppName', 'pcFpsPill', 'pcOfflineCard', 'pcOfflineTitle', 'pcOfflineSub',
      'pcStatsSection', 'cpuTemp', 'cpuUsage', 'cpuBar', 'cpuMeta',
      'gpuTemp', 'gpuUsage', 'gpuBar', 'gpuMeta',
      'ramDetail', 'ramPct', 'ramBar', 'disksCountPill', 'disksList',
      'hubHealthIp', 'hubIrPill', 'hubBatLevel', 'hubBatTemp', 'hubBatState', 'powerGrid',
      'toast', 'sheetBackdrop',
      'sheetHubStateText', 'sheetHubUrlText', 'btnRescanHub', 'rescanSpinner', 'rescanBtnLabel',
      'manualHubInput', 'btnSaveHubUrl', 'audioDevicesList',
      'customTimerMinInput', 'btnConfirmCustomTimer',
      'confirmSheetTitle', 'confirmSheetMessage', 'btnConfirmPowerProceed'
    ];
    ids.forEach((id) => { dom[id] = $(id); });
    dom.irSubAc = $('ir-sub-ac');
    dom.irSubTv = $('ir-sub-tv');
  }

  function bindEvents() {
    // Bottom nav
    document.querySelectorAll('.nav-tab').forEach((btn) => {
      btn.addEventListener('click', () => setActiveTab(btn.dataset.tab));
    });

    // Header Hub Pill & shortcuts
    dom.hubStatusBtn.addEventListener('click', () => {
      if (dom.manualHubInput && state.hubUrl) {
        dom.manualHubInput.value = extractHostDisplay(state.hubUrl);
      }
      openSheet('hubSheet');
    });
    dom.btnGoIrFromMedia.addEventListener('click', () => setActiveTab('ir'));
    dom.btnOpenHubFromMedia.addEventListener('click', () => openSheet('hubSheet'));

    // Sheet close triggers
    dom.sheetBackdrop.addEventListener('click', () => closeAllSheets(true));
    document.querySelectorAll('[data-close-sheet]').forEach((btn) => {
      btn.addEventListener('click', () => closeAllSheets(true));
    });

    // Hub Sheet actions
    dom.btnRescanHub.addEventListener('click', () => {
      vibrate('medium');
      if (nativeBridge && typeof nativeBridge.rescanHub === 'function') {
        state.hubScanning = true;
        updateHubHeaderUI();
        nativeBridge.rescanHub();
      } else {
        showToast('mDNS solo disponible en Android');
      }
    });

    dom.btnSaveHubUrl.addEventListener('click', () => {
      const raw = (dom.manualHubInput.value || '').trim();
      if (!raw) {
        showToast('Ingresá una IP válida (ej. 192.168.1.5)');
        return;
      }
      let normalized = raw;
      if (nativeBridge && typeof nativeBridge.setHubUrl === 'function') {
        normalized = nativeBridge.setHubUrl(raw);
      } else {
        if (!/^https?:\/\//i.test(normalized)) normalized = `http://${normalized}`;
        if (!/:\d+$/.test(normalized)) normalized = `${normalized}:8765`;
      }
      if (!normalized) {
        showToast('Dirección inválida');
        return;
      }
      state.hubUrl = normalized;
      state.consecutiveHubErrors = 0;
      vibrate('medium');
      closeAllSheets(false);
      showToast(`Conectando a ${extractHostDisplay(normalized)}`);
      scheduleStatusPoll(40);
      fetchIrState();
    });

    // Media transport
    dom.btnMediaPlayPause.addEventListener('click', () => {
      const nowPerf = performance.now();
      state.media.anchorPos = getEstimatedMediaPos(nowPerf);
      state.media.anchorTs = nowPerf;
      state.media.playing = !state.media.playing;
      dom.iconPlay.classList.toggle('is-hidden', state.media.playing);
      dom.iconPause.classList.toggle('is-hidden', !state.media.playing);
      syncMediaRaf();
      sendMediaCommand('playpause');
    });
    dom.btnMediaPrev.addEventListener('click', () => sendMediaCommand('prev'));
    dom.btnMediaNext.addEventListener('click', () => sendMediaCommand('next'));
    dom.btnMediaBack10.addEventListener('click', () => seekDelta(-10));
    dom.btnMediaFwd10.addEventListener('click', () => seekDelta(10));
    setupScrubbing();

    dom.mediaCoverImg.addEventListener('error', () => {
      dom.mediaCoverImg.classList.add('is-hidden');
      dom.mediaCoverPlaceholder.classList.remove('is-hidden');
    });

    // Volume & Mute & Audio Output
    dom.btnMute.addEventListener('click', async () => {
      if (!state.pcOnline) return;
      vibrate('medium');
      try {
        const res = await hubFetchJson('/hub/pc/audio/mute', { method: 'POST', timeoutMs: 3000 });
        if (res.ok && res.data && typeof res.data.muted === 'boolean') {
          applyAudioData({ volume: state.audio.volume, muted: res.data.muted });
        }
      } catch (_) {
        showToast('Error al silenciar');
      }
    });

    dom.volumeSlider.addEventListener('pointerdown', () => {
      state.audio.dragging = true;
    });
    dom.volumeSlider.addEventListener('input', () => {
      const lvl = Number(dom.volumeSlider.value);
      state.audio.volume = lvl;
      state.audio.volHoldUntil = Date.now() + 1200;
      dom.volumeValPill.textContent = `${lvl}%`;
      clearTimeout(volDebounceTimer);
      volDebounceTimer = setTimeout(() => pushVolumeLevel(lvl), 90);
    });
    function endVolDrag() {
      if (!state.audio.dragging) return;
      state.audio.dragging = false;
      const lvl = Number(dom.volumeSlider.value);
      state.audio.volHoldUntil = Date.now() + 1200;
      clearTimeout(volDebounceTimer);
      pushVolumeLevel(lvl);
    }
    dom.volumeSlider.addEventListener('pointerup', endVolDrag);
    dom.volumeSlider.addEventListener('pointercancel', endVolDrag);
    dom.volumeSlider.addEventListener('change', endVolDrag);

    dom.btnAudioOutput.addEventListener('click', () => {
      if (!state.pcOnline) return;
      openSheet('audioSheet');
      renderAudioDevicesSheet();
      fetchAudioDevices(true);
    });

    // IR Segmented
    dom.segAcBtn.addEventListener('click', () => setIrSubTab('ac'));
    dom.segTvBtn.addEventListener('click', () => setIrSubTab('tv'));

    // AC Controls
    dom.btnAcPower.addEventListener('click', () => {
      sendAcUpdate({ power: !state.ac.power }, 'medium');
    });
    dom.btnAcTempDown.addEventListener('click', () => {
      const next = Math.max(16, (Number(state.ac.temp) || 24) - 1);
      sendAcUpdate({ power: true, temp: next }, 'light');
    });
    dom.btnAcTempUp.addEventListener('click', () => {
      const next = Math.min(30, (Number(state.ac.temp) || 24) + 1);
      sendAcUpdate({ power: true, temp: next }, 'light');
    });

    document.querySelectorAll('[data-ac-mode]').forEach((btn) => {
      btn.addEventListener('click', () => {
        sendAcUpdate({ power: true, mode: Number(btn.dataset.acMode) }, 'light');
      });
    });
    document.querySelectorAll('[data-ac-fan]').forEach((btn) => {
      btn.addEventListener('click', () => {
        sendAcUpdate({ power: true, fan: Number(btn.dataset.acFan) }, 'light');
      });
    });
    document.querySelectorAll('[data-ac-toggle]').forEach((btn) => {
      btn.addEventListener('click', () => {
        const key = btn.dataset.acToggle;
        const patch = {};
        patch[key] = !state.ac[key];
        sendAcUpdate(patch, 'light');
      });
    });

    // AC Timers
    document.querySelectorAll('[data-timer-action]').forEach((btn) => {
      btn.addEventListener('click', () => {
        state.acTimerAction = btn.dataset.timerAction;
        vibrate('light');
        document.querySelectorAll('[data-timer-action]').forEach((b) => {
          b.classList.toggle('is-active', b.dataset.timerAction === state.acTimerAction);
        });
      });
    });

    document.querySelectorAll('[data-timer-min]').forEach((btn) => {
      btn.addEventListener('click', () => {
        addAcTimer(state.acTimerAction, Number(btn.dataset.timerMin));
      });
    });

    dom.btnAcTimerCustom.addEventListener('click', () => {
      state.sheetTimerAction = state.acTimerAction;
      document.querySelectorAll('[data-sheet-timer-action]').forEach((b) => {
        b.classList.toggle('is-active', b.dataset.sheetTimerAction === state.sheetTimerAction);
      });
      openSheet('timerSheet');
    });

    document.querySelectorAll('[data-sheet-timer-action]').forEach((btn) => {
      btn.addEventListener('click', () => {
        state.sheetTimerAction = btn.dataset.sheetTimerAction;
        vibrate('light');
        document.querySelectorAll('[data-sheet-timer-action]').forEach((b) => {
          b.classList.toggle('is-active', b.dataset.sheetTimerAction === state.sheetTimerAction);
        });
      });
    });

    document.querySelectorAll('[data-preset-min]').forEach((btn) => {
      btn.addEventListener('click', () => {
        dom.customTimerMinInput.value = btn.dataset.presetMin;
        vibrate('light');
      });
    });

    dom.btnConfirmCustomTimer.addEventListener('click', () => {
      const mins = Number(dom.customTimerMinInput.value);
      if (!mins || mins < 1 || mins > 720) {
        showToast('Ingresá entre 1 y 720 minutos');
        return;
      }
      closeAllSheets(false);
      addAcTimer(state.sheetTimerAction, mins);
    });

    // TV Philips Buttons
    document.querySelectorAll('[data-tv-cmd]').forEach((btn) => {
      btn.addEventListener('click', () => sendTvCommand(btn.dataset.tvCmd));
    });

    // PC Power Buttons
    document.querySelectorAll('[data-power-action]').forEach((btn) => {
      btn.addEventListener('click', () => {
        const action = btn.dataset.powerAction;
        if (btn.dataset.confirm === 'true') {
          const copy = POWER_CONFIRM_COPY[action] || {
            title: 'Confirmar acción',
            message: '¿Seguro que querés continuar?',
            cta: 'Confirmar'
          };
          state.pendingPowerAction = action;
          dom.confirmSheetTitle.textContent = copy.title;
          dom.confirmSheetMessage.textContent = copy.message;
          dom.btnConfirmPowerProceed.textContent = copy.cta;
          openSheet('confirmSheet');
        } else {
          executePowerAction(action);
        }
      });
    });

    dom.btnConfirmPowerProceed.addEventListener('click', () => {
      const act = state.pendingPowerAction;
      state.pendingPowerAction = null;
      closeAllSheets(false);
      if (act) executePowerAction(act);
    });

    document.addEventListener('visibilitychange', () => {
      window.onRemoteVisibilityChange(!document.hidden);
    });
  }

  async function pushVolumeLevel(lvl) {
    if (!state.pcOnline) return;
    try {
      await hubFetchJson(`/hub/pc/audio/volume?level=${encodeURIComponent(lvl)}`, {
        method: 'POST',
        body: { level: lvl },
        timeoutMs: 2500
      });
    } catch (_) {
      // ignore transient drag error
    }
  }

  // ==================== INIT ====================
  function init() {
    cacheDom();
    applyTheme(loadSavedTheme());
    bindEvents();
    renderAcState();
    renderMediaAvailability();
    renderPcAvailability();
    renderHubHealth();

    if (nativeBridge) {
      try {
        const insets = JSON.parse(nativeBridge.getSafeInsets());
        applySafeInsets(insets.top, insets.bottom);
      } catch (_) {}

      try {
        const disc = JSON.parse(nativeBridge.getDiscoveryState());
        state.hubUrl = disc.hubUrl || nativeBridge.getHubUrl() || '';
        state.hubScanning = Boolean(disc.scanning);
      } catch (_) {
        state.hubUrl = nativeBridge.getHubUrl ? (nativeBridge.getHubUrl() || '') : '';
      }

      if (!state.hubUrl && typeof nativeBridge.rescanHub === 'function') {
        state.hubScanning = true;
        nativeBridge.rescanHub();
      }
    }

    updateHubHeaderUI();
    scheduleStatusPoll(100);
    if (state.hubUrl) {
      fetchIrState();
    }
  }

  document.addEventListener('DOMContentLoaded', init);
})();
