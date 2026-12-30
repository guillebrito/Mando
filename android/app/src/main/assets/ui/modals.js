    const MOD_SPEAKER_ON_SVG = '<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><polygon points="11 5 6 9 2 9 2 15 6 15 11 19 11 5"/><path d="M15.54 8.46a5 5 0 0 1 0 7.07"/><path d="M19.07 4.93a10 10 0 0 1 0 14.14"/></svg>';
    const MOD_SPEAKER_OFF_SVG = '<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><polygon points="11 5 6 9 2 9 2 15 6 15 11 19 11 5"/><line x1="23" y1="9" x2="17" y2="15"/><line x1="17" y1="9" x2="23" y2="15"/></svg>';
    const MOD_SEARCH_SVG = '<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><circle cx="11" cy="11" r="8"/><line x1="21" y1="21" x2="16.65" y2="16.65"/></svg>';
    // ==================== SCREEN 4: CHROME PIP CONTROLLER ====================
    const PIP_QUAL_KEY = 'mando_pip_quality_v2';
    let pipQuality = (function () {
      try {
        const q = localStorage.getItem(PIP_QUAL_KEY);
        return (q === 'eco' || q === 'normal' || q === 'hd') ? q : 'normal';
      } catch (e) { return 'normal'; }
    })();
    let pipAvailable = false;
    let pageBeforePip = 2;
    let pipAbsentStreak = 0;
    let pipHidePageTimer = null;
    let pipActiveMode = false;
    let pipStreaming = false;
    let pipHiddenOnPc = false;
    let pipAutoHideDone = false;
    let pipPollTimer = null;
    let pipPollInFlight = false;
    let pipHudTimer = null;
    let pipMediaDuration = 0;

    function setPipScreenVisible(visible) {
      const pg = document.getElementById('pipPage');
      const d3 = document.getElementById('dot3');
      if (pg) pg.classList.toggle('pip-unavailable', !visible);
      if (d3) d3.classList.toggle('pip-unavailable', !visible);
    }

    function syncPipAvailability(active) {
      if (active) {
        pipAbsentStreak = 0;
        clearTimeout(pipHidePageTimer);
        if (!pipAvailable) {
          pipAvailable = true;
          setPipScreenVisible(true);
          if (currentPageIdx !== 3) {
            pageBeforePip = currentPageIdx;
            requestAnimationFrame(() => goPage(3));
            showToast('PiP detectado');
          }
        }
      } else {
        pipAbsentStreak++;
        if (pipAbsentStreak >= 2 && pipAvailable) {
          pipAvailable = false;
          if (currentPageIdx === 3) {
            stopPipMode(false);
            const back = (pageBeforePip >= 0 && pageBeforePip <= 2) ? pageBeforePip : 2;
            goPage(back);
            clearTimeout(pipHidePageTimer);
            pipHidePageTimer = setTimeout(() => {
              if (!pipAvailable && currentPageIdx !== 3) setPipScreenVisible(false);
            }, 600);
          } else {
            setPipScreenVisible(false);
          }
        }
      }
    }

    function syncPipButtonsUI() {
      document.querySelectorAll('.pip-qual-btn').forEach(b => {
        b.classList.toggle('active', b.getAttribute('data-q') === pipQuality);
      });
      const hideBtn = document.getElementById('pipHideBtn');
      if (hideBtn) {
        hideBtn.classList.toggle('warn-on', pipHiddenOnPc);
        hideBtn.textContent = pipHiddenOnPc ? 'Oculto PC' : 'Ocultar PC';
      }
    }

    let lastPipPlaying = null;
    function updatePipMediaUI(media) {
      const pBtn = document.getElementById('pipPlayBtn');
      if (pBtn && media && !!media.playing !== lastPipPlaying) {
        lastPipPlaying = !!media.playing;
        pBtn.innerHTML = lastPipPlaying
          ? '<svg width="40" height="40" viewBox="0 0 24 24" fill="currentColor"><path d="M6 5h4v14H6zm8 0h4v14h-4z"/></svg>'
          : '<svg width="42" height="42" viewBox="0 0 24 24" fill="currentColor"><path d="M8 5v14l11-7z"/></svg>';
      }
      if (media && media.active && media.title) {
        const tEl = document.getElementById('pipTitle');
        const sEl = document.getElementById('pipSub');
        if (tEl) tEl.textContent = media.title;
        if (sEl) sEl.textContent = media.artist || media.source || 'Chrome PiP';
        pipMediaDuration = Number(media.duration) || 0;
        if (typeof renderMediaProgressDOM === 'function') {
          renderMediaProgressDOM(false);
        } else {
          const tmEl = document.getElementById('pipTime');
          const curEl = document.getElementById('pipTimeCur');
          const barEl = document.getElementById('pipScrubFill');
          const pos = Number(media.position) || 0;
          if (tmEl) tmEl.textContent = `${fmtTime(pos)} / ${fmtTime(pipMediaDuration)}`;
          if (curEl) curEl.textContent = fmtTime(pos);
          if (barEl) {
            const pct = pipMediaDuration > 0 ? Math.min(100, Math.max(0, (pos / pipMediaDuration) * 100)) : 0;
            barEl.style.width = pct.toFixed(2) + '%';
          }
        }
        if (typeof syncMediaClockLoop === 'function') syncMediaClockLoop();
      }
    }

    function showPipHud(autoHide) {
      const hud = document.getElementById('pipHud');
      if (!hud) return;
      hud.classList.add('visible');
      clearTimeout(pipHudTimer);
      if (autoHide !== false) {
        pipHudTimer = setTimeout(() => {
          hud.classList.remove('visible');
        }, 3500);
      }
    }

    function togglePipHud() {
      const hud = document.getElementById('pipHud');
      if (!hud) return;
      if (hud.classList.contains('visible')) {
        clearTimeout(pipHudTimer);
        hud.classList.remove('visible');
      } else {
        showPipHud(true);
      }
    }

    function connectPipStream() {
      const img = document.getElementById('pipStreamImg');
      const wait = document.getElementById('pipWaiting');
      if (!img || !pipActiveMode) return;
      const streamUrl = apiUrl(`/api/pip/stream?mode=${encodeURIComponent(pipQuality)}&t=${Date.now()}`);
      if (!streamUrl) return;
      pipStreaming = true;
      img.src = streamUrl;
      img.style.display = 'block';
      if (wait) wait.style.display = 'none';
    }

    function disconnectPipStream(waitLabel) {
      const img = document.getElementById('pipStreamImg');
      const wait = document.getElementById('pipWaiting');
      const lbl = document.getElementById('pipWaitStatus');
      pipStreaming = false;
      if (img) {
        img.style.display = 'none';
        img.removeAttribute('src');
      }
      if (wait) wait.style.display = 'flex';
      if (lbl && waitLabel) lbl.textContent = waitLabel;
    }

    async function pollPipStatus() {
      if (!pipActiveMode || pipPollInFlight || appHidden || document.hidden) return;
      pipPollInFlight = true;
      try {
        const res = await apiFetch('/api/pip/status', { cache: 'no-store' });
        if (!res.ok || !pipActiveMode) return;
        const st = await res.json();
        if (!pipActiveMode) return;
        pipHiddenOnPc = !!st.hidden;
        const resEl = document.getElementById('pipRes');
        if (resEl) {
          resEl.textContent = (st.found && st.width > 0) ? `${st.width}×${st.height}` : '';
        }
        syncPipButtonsUI();
        if (st.found) {
          if (!pipAutoHideDone) {
            pipAutoHideDone = true;
            if (!st.hidden) {
              try {
                const hRes = await apiFetch('/api/pip/hide?state=1', { method: 'POST', cache: 'no-store' });
                if (hRes.ok) {
                  const hSt = await hRes.json();
                  pipHiddenOnPc = !!hSt.hidden;
                  syncPipButtonsUI();
                }
              } catch (e) {}
            }
          }
          if (!pipStreaming) {
            connectPipStream();
            showPipHud(true);
          } else {
            const img = document.getElementById('pipStreamImg');
            if (img && img.complete && img.naturalWidth === 0) {
              connectPipStream();
            }
          }
        } else {
          pipAutoHideDone = false;
          if (pipStreaming) {
            disconnectPipStream('Buscando PiP en Chrome...');
          }
        }
      } catch (e) {
      } finally {
        pipPollInFlight = false;
      }
    }

    function startPipMode() {
      if (pipActiveMode) return;
      pipActiveMode = true;
      pipAutoHideDone = false;
      syncPipButtonsUI();
      showPipHud(true);
      if (typeof renderMediaProgressDOM === 'function') renderMediaProgressDOM(true);
      if (typeof syncMediaClockLoop === 'function') syncMediaClockLoop();
      pollPipStatus();
      clearInterval(pipPollTimer);
      pipPollTimer = setInterval(pollPipStatus, 3500);
    }

    function stopPipMode(restoreWindow) {
      pipActiveMode = false;
      pipAutoHideDone = false;
      clearInterval(pipPollTimer);
      pipPollTimer = null;
      clearTimeout(pipHudTimer);
      disconnectPipStream('Buscando PiP en Chrome...');
      if (typeof syncMediaClockLoop === 'function') syncMediaClockLoop();
      if (restoreWindow) {
        pipHiddenOnPc = false;
        syncPipButtonsUI();
        apiFetch('/api/pip/stop?restore=1', { method: 'POST', cache: 'no-store' }).catch(() => {});
      }
    }

    function setPipQuality(mode) {
      if (mode !== 'eco' && mode !== 'normal' && mode !== 'hd') return;
      pipQuality = mode;
      try { localStorage.setItem(PIP_QUAL_KEY, mode); } catch (e) {}
      syncPipButtonsUI();
      showPipHud(true);
      if (pipActiveMode && pipStreaming) {
        connectPipStream();
      }
      showToast('PiP: ' + mode.toUpperCase());
    }

    async function togglePipHidePc() {
      showPipHud(true);
      const next = !pipHiddenOnPc;
      try {
        const res = await apiFetch('/api/pip/hide?state=' + (next ? '1' : '0'), { method: 'POST', cache: 'no-store' });
        const st = await res.json();
        pipHiddenOnPc = !!st.hidden;
        syncPipButtonsUI();
        if (st.found) {
          showToast(pipHiddenOnPc ? 'PiP oculto en PC' : 'PiP visible en PC');
        } else {
          showToast('Abrí primero Imagen en Imagen en Chrome');
        }
      } catch (e) {}
    }

    function pipMediaToggle() {
      showPipHud(true);
      apiFetch('/api/media/playpause', { method: 'POST', cache: 'no-store' }).catch(() => {});
    }

    function pipMediaCmd(cmd) {
      showPipHud(true);
      if (cmd !== 'next' && cmd !== 'prev') return;
      apiFetch('/api/media/' + cmd, { method: 'POST', cache: 'no-store' }).catch(() => {});
    }

    function pipSeekBy(delta) {
      showPipHud(true);
      if (typeof applyOptimisticMediaSeek === 'function' && typeof getMediaLocalPositionSec === 'function') {
        applyOptimisticMediaSeek(getMediaLocalPositionSec() + Number(delta || 0));
      }
      apiFetch('/api/media/seek?delta=' + delta, { method: 'POST', cache: 'no-store' }).catch(() => {});
    }

    function pipSeekTo(ev) {
      showPipHud(true);
      const track = document.getElementById('pipScrubTrack');
      if (!track || pipMediaDuration <= 0) return;
      const rect = track.getBoundingClientRect();
      if (!rect.width) return;
      const clientX = (ev.touches && ev.touches[0]) ? ev.touches[0].clientX : ev.clientX;
      const ratio = Math.max(0, Math.min(1, (clientX - rect.left) / rect.width));
      const targetSec = Math.round(ratio * pipMediaDuration);
      if (typeof applyOptimisticMediaSeek === 'function') {
        applyOptimisticMediaSeek(targetSec);
      } else {
        const barEl = document.getElementById('pipScrubFill');
        if (barEl) barEl.style.width = (ratio * 100).toFixed(2) + '%';
      }
      apiFetch('/api/media/seek?pos=' + targetSec, { method: 'POST', cache: 'no-store' }).catch(() => {});
    }

    // Swipe-safe tap on Screen 4 stage + stream error recovery
    (function () {
      const stage = document.getElementById('pipStage');
      const img = document.getElementById('pipStreamImg');
      let sx = 0, sy = 0;
      if (stage) {
        let pipSwiped = false;
        stage.addEventListener('touchstart', (e) => {
          pipSwiped = false;
          if (e.touches && e.touches[0]) {
            sx = e.touches[0].clientX;
            sy = e.touches[0].clientY;
          }
        }, { passive: true });
        stage.addEventListener('click', (e) => {
          if (pipSwiped) { pipSwiped = false; return; }
          if (e.target && e.target.closest && e.target.closest('.pip-top-bar, .pip-center-ctrls, .pip-bot-wrap')) return;
          togglePipHud();
        });
        stage.addEventListener('touchend', (e) => {
          if (e.changedTouches && e.changedTouches[0]) {
            const dx = Math.abs(e.changedTouches[0].clientX - sx);
            const dy = Math.abs(e.changedTouches[0].clientY - sy);
            if (dx > 18 || dy > 18) pipSwiped = true; // Swipe gesture, don't toggle
          }
        }, { passive: true });
      }
      if (img) {
        img.addEventListener('error', () => {
          if (pipActiveMode) disconnectPipStream('Reconectando PiP...');
        });
      }
      if (currentPageIdx === 3) {
        handlePageChange(3);
      }
      syncPipButtonsUI();
    })();

    // ==================== POWER, BACKLIGHT BRIGHTNESS, ECO & PIXEL SHIFT ====================
    const OLED_DIM_KEY = 'mando_oled_dim';
    const ECO_MODE_KEY = 'mando_eco_mode';
    const HW_BRIGHT_KEY = 'mando_hw_brightness';
    const HW_AUTO_CURVE_KEY = 'mando_hw_auto_curve_v1';

    let oledDimOn = (function () {
      try { return localStorage.getItem(OLED_DIM_KEY) === '1'; } catch (e) { return false; }
    })();
    let ecoModeOn = (function () {
      try { return localStorage.getItem(ECO_MODE_KEY) === '1'; } catch (e) { return false; }
    })();
    let userBrightnessPref = (function () {
      try {
        const raw = parseFloat(localStorage.getItem(HW_BRIGHT_KEY));
        return (!isNaN(raw) && ((raw >= 0.03 && raw <= 1) || raw < 0)) ? raw : -1;
      } catch (e) { return -1; }
    })();
    let autoBrightnessScale = (function () {
      try {
        const raw = parseFloat(localStorage.getItem(HW_AUTO_CURVE_KEY));
        if (!isNaN(raw) && raw >= 0.25 && raw <= 1.4) {
          return Math.round(raw * 20) / 20;
        }
      } catch (e) {}
      return 1.0;
    })();
    let autoCurveUiRefreshTimer = null;
    let autoCurveLivePollTimer = null;

    function startAutoCurveLivePoll() {
      stopAutoCurveLivePoll();
      if (!IS_NATIVE_APK) return;
      syncAutoCurveUI();
      autoCurveLivePollTimer = setInterval(function () {
        const pm = document.getElementById('powerModal');
        if (!pm || !pm.classList.contains('open')) {
          stopAutoCurveLivePoll();
          return;
        }
        syncAutoCurveUI();
      }, 650);
    }

    function stopAutoCurveLivePoll() {
      if (autoCurveLivePollTimer) {
        clearInterval(autoCurveLivePollTimer);
        autoCurveLivePollTimer = null;
      }
    }

    function applyNativeBrightness(val) {
      if (IS_NATIVE_APK && typeof window.MandoNative.setScreenBrightness === 'function') {
        try { window.MandoNative.setScreenBrightness(val); } catch (e) {}
      }
    }

    function applyNativeAutoCurve(scale) {
      if (IS_NATIVE_APK && typeof window.MandoNative.setAutoBrightnessScale === 'function') {
        try { window.MandoNative.setAutoBrightnessScale(scale); } catch (e) {}
      }
    }

    function syncAutoCurveUI() {
      const row = document.getElementById('hwAutoCurveRow');
      if (row) {
        row.style.display = IS_NATIVE_APK ? 'flex' : 'none';
        row.classList.toggle('is-dimmed', oledDimOn || userBrightnessPref >= 0);
      }
      const pct = Math.round(autoBrightnessScale * 100);
      const slider = document.getElementById('autoBrightCurveSlider');
      if (slider && String(slider.value) !== String(pct)) {
        slider.value = String(pct);
      }
      const valEl = document.getElementById('hwAutoCurveVal');
      if (!valEl) return;
      let txt = (!oledDimOn && userBrightnessPref < 0)
        ? ('AUTO ' + pct + '%')
        : ('FIJO (mové para volver a Auto) · ' + pct + '%');
      if (!oledDimOn && userBrightnessPref < 0 && IS_NATIVE_APK && window.MandoNative && typeof window.MandoNative.getAutoBrightnessStatus === 'function') {
        try {
          const st = JSON.parse(window.MandoNative.getAutoBrightnessStatus() || '{}');
          if (st && typeof st.lux === 'number' && st.lux >= 0 && typeof st.brightness === 'number' && st.brightness >= 0) {
            txt = 'AUTO ' + pct + '% · ' + Math.round(st.lux) + ' lx → ' + Math.round(st.brightness * 100) + '%';
          }
        } catch (e) {}
      }
      valEl.textContent = txt;
    }

    function setAutoBrightnessScale(val, liveDrag) {
      const num = Number(val);
      const rounded = isNaN(num) ? 1.0 : Math.round(num * 20) / 20;
      autoBrightnessScale = Math.max(0.25, Math.min(1.4, rounded));
      try { localStorage.setItem(HW_AUTO_CURVE_KEY, String(autoBrightnessScale)); } catch (e) {}
      if (oledDimOn || userBrightnessPref >= 0) {
        oledDimOn = false;
        userBrightnessPref = -1;
        try {
          localStorage.setItem(OLED_DIM_KEY, '0');
          localStorage.setItem(HW_BRIGHT_KEY, '-1');
        } catch (e) {}
        applyOledDimUI();
        syncBrightDeckLabel();
      }
      applyNativeAutoCurve(autoBrightnessScale);
      syncHwBrightnessUI();
      clearTimeout(autoCurveUiRefreshTimer);
      autoCurveUiRefreshTimer = setTimeout(function () {
        syncAutoCurveUI();
      }, 120);
      if (!liveDrag && typeof schedulePrefsBackupUpload === 'function') {
        schedulePrefsBackupUpload();
      }
    }

    function nudgeAutoBrightnessScale(delta) {
      setAutoBrightnessScale(autoBrightnessScale + Number(delta || 0), false);
      showToast('Curva Auto: ' + Math.round(autoBrightnessScale * 100) + '%');
    }

    function syncHwBrightnessUI() {
      const row = document.getElementById('hwBrightRow');
      if (row) row.style.display = IS_NATIVE_APK ? 'flex' : 'none';
      document.querySelectorAll('.hw-bright-btn[data-b]').forEach(b => {
        const bv = parseFloat(b.getAttribute('data-b'));
        const isMatch = (userBrightnessPref < 0 && bv < 0) || (userBrightnessPref >= 0 && Math.abs(bv - userBrightnessPref) < 0.02);
        b.classList.toggle('active', !oledDimOn && isMatch);
      });
      syncAutoCurveUI();
    }

    function getBrightLabel() {
      return userBrightnessPref < 0 ? 'Auto' : (Math.round(userBrightnessPref * 100) + '%');
    }

    function syncBrightDeckLabel() {
      const span = document.querySelector('#btn-phone_bright span');
      if (span) span.textContent = 'Brillo · ' + getBrightLabel();
    }

    function setHardwareBrightness(val) {
      userBrightnessPref = val < 0 ? -1 : Math.max(0.03, Math.min(1, Number(val) || 1));
      try { localStorage.setItem(HW_BRIGHT_KEY, String(userBrightnessPref)); } catch (e) {}
      if (oledDimOn) {
        oledDimOn = false;
        try { localStorage.setItem(OLED_DIM_KEY, '0'); } catch (e) {}
        applyOledDimUI();
      } else {
        applyNativeBrightness(userBrightnessPref);
        syncHwBrightnessUI();
      }
      syncBrightDeckLabel();
      if (userBrightnessPref < 0) {
        let autoMsg = 'Brillo: Automático';
        if (IS_NATIVE_APK && window.MandoNative && typeof window.MandoNative.getAutoBrightnessStatus === 'function') {
          try {
            const st = JSON.parse(window.MandoNative.getAutoBrightnessStatus() || '{}');
            if (st && st.hasLightSensor) autoMsg = 'Brillo: Automático (sensor de luz)';
          } catch (e) {}
        }
        showToast(autoMsg);
      } else {
        showToast(`Brillo: ${Math.round(userBrightnessPref * 100)}%`);
      }
    }

    function applyOledDimUI() {
      const ov = document.getElementById('oledDimOverlay');
      const btn = document.getElementById('oledDimBtn');
      if (ov) {
        ov.style.background = IS_NATIVE_APK ? 'rgba(0, 0, 0, 0.22)' : 'rgba(0, 0, 0, 0.48)';
        ov.classList.toggle('on', oledDimOn);
      }
      if (btn) btn.textContent = oledDimOn ? 'Atenuado Nocturno: ON' : 'Atenuado Nocturno: OFF';
      const dimDeckBtn = document.getElementById('btn-phone_dim');
      if (dimDeckBtn) dimDeckBtn.classList.toggle('is-open', oledDimOn);
      if (IS_NATIVE_APK) {
        applyNativeBrightness(oledDimOn ? 0.06 : userBrightnessPref);
      }
      syncHwBrightnessUI();
    }

    function toggleOledDim() {
      oledDimOn = !oledDimOn;
      try { localStorage.setItem(OLED_DIM_KEY, oledDimOn ? '1' : '0'); } catch (e) {}
      applyOledDimUI();
      showToast(oledDimOn ? 'Atenuado nocturno activado' : 'Brillo normal');
    }

    function applyEcoModeUI() {
      document.body.classList.toggle('eco-mode', ecoModeOn);
      if (ecoModeOn) {
        const pg = document.getElementById('pager');
        if (pg) pg.style.transform = 'translate(0px, 0px)';
      }
      const btn = document.getElementById('ecoModeBtn');
      if (btn) {
        btn.classList.toggle('on', ecoModeOn);
        btn.textContent = ecoModeOn ? 'Modo Ahorro (Eco): ON' : 'Modo Ahorro (Eco): OFF';
      }
      const ecoDeckBtn = document.getElementById('btn-phone_eco');
      if (ecoDeckBtn) ecoDeckBtn.classList.toggle('is-open', ecoModeOn);
    }

    function toggleEcoMode() {
      ecoModeOn = !ecoModeOn;
      try { localStorage.setItem(ECO_MODE_KEY, ecoModeOn ? '1' : '0'); } catch (e) {}
      applyEcoModeUI();
      if (typeof schedulePoll === 'function') schedulePoll(false);
      showToast(ecoModeOn ? 'Modo Ahorro activado' : 'Modo Ahorro desactivado');
    }

    applyNativeAutoCurve(autoBrightnessScale);
    applyOledDimUI();
    applyEcoModeUI();
    syncBrightDeckLabel();

    const OLED_SHIFT_PTS = [[0, 0], [1, 0], [2, 1], [1, 2], [0, 1], [-1, 1], [-2, 0], [-1, -1]];
    let oledShiftIdx = 0;
    setInterval(() => {
      if (appHidden || document.hidden) return;
      const pg = document.getElementById('pager');
      if (!pg) return;
      if (ecoModeOn || currentPageIdx === 3) {
        pg.style.transform = 'translate(0px, 0px)';
        return;
      }
      oledShiftIdx = (oledShiftIdx + 1) % OLED_SHIFT_PTS.length;
      const pt = OLED_SHIFT_PTS[oledShiftIdx];
      pg.style.transform = `translate(${pt[0]}px, ${pt[1]}px)`;
    }, 240000);

    // ==================== ADAPTIVE STATS POLLING & VISIBILITY ====================
    let pollTimerId = null;
    function isHeavyModalOpen() {
      const g = document.getElementById('gamesModal');
      const s = document.getElementById('sessionsModal');
      return !!((g && g.classList.contains('open')) || (s && s.classList.contains('open')));
    }

    function getPollIntervalMs(forceHttp) {
      if (appHidden || document.hidden || (typeof standbyBlackoutActive !== 'undefined' && standbyBlackoutActive)) return null;
      if (!forceHttp && typeof isSseHealthy === 'function' && isSseHealthy()) return null;
      if (IS_NATIVE_APK && pcOfflineMode) {
        if (pcConsecutiveFailures <= 3) return 8000;
        if (pcConsecutiveFailures <= 6) return 15000;
        if (pcConsecutiveFailures <= 10) return 22000;
        return 30000;
      }
      if (isHeavyModalOpen()) return 3000;
      if (currentPageIdx === 0) return ecoModeOn ? 1100 : (lastFpsActive ? 500 : 850);
      if (currentPageIdx === 1) return ecoModeOn ? 1800 : 1200;
      return ecoModeOn ? 3500 : 2500;
    }

    function schedulePoll(immediate, forceHttp) {
      clearTimeout(pollTimerId);
      pollTimerId = null;
      if (!forceHttp && typeof isSseHealthy === 'function' && isSseHealthy()) return;
      const nextMs = getPollIntervalMs(forceHttp);
      if (nextMs === null && !forceHttp) return;
      if (immediate) {
        poll().finally(() => {
          clearTimeout(pollTimerId);
          pollTimerId = null;
          const ms = getPollIntervalMs(false);
          if (ms !== null) {
            pollTimerId = setTimeout(() => schedulePoll(true), ms);
          }
        });
      } else {
        pollTimerId = setTimeout(() => schedulePoll(true), nextMs);
      }
    }

    function setAppVisibility(hidden) {
      appHidden = !!hidden;
      document.body.classList.toggle('app-hidden', appHidden);
      if (typeof syncWeatherAnimState === 'function') syncWeatherAnimState();
      if (typeof window.syncHiveLoopState === 'function') window.syncHiveLoopState();
      if (appHidden) {
        if (typeof closeSse === 'function') closeSse();
        if (typeof syncMediaClockLoop === 'function') syncMediaClockLoop();
        if (typeof stopStadiumLiveLoop === 'function') stopStadiumLiveLoop();
        clearTimeout(pollTimerId);
        pollTimerId = null;
        clearTimeout(widgetsPollTimer);
        widgetsPollTimer = null;
        if (typeof stopClockTimer === 'function') stopClockTimer();
        if (typeof stopAutoRotateTimer === 'function') stopAutoRotateTimer();
        if (pipActiveMode) stopPipMode(true);
      } else if (!standbyBlackoutActive) {
        if (typeof startClockTimer === 'function') startClockTimer();
        else if (currentPageIdx === 2 && typeof updateClock === 'function') updateClock();
        if (typeof syncAutoRotateUI === 'function') syncAutoRotateUI();
        if (currentPageIdx === 3) startPipMode();
        if (typeof resumeStatsTransport === 'function') resumeStatsTransport();
        else schedulePoll(true);
        if (typeof pollWidgets === 'function') pollWidgets();
        if (typeof syncStadiumLiveLoopState === 'function') syncStadiumLiveLoopState();
        if (typeof renderMediaProgressDOM === 'function') renderMediaProgressDOM(true);
        if (typeof syncMediaClockLoop === 'function') syncMediaClockLoop();
      }
    }

    window.__onAppVisibility = function (visible) {
      setAppVisibility(!visible);
    };

    document.addEventListener('visibilitychange', () => {
      setAppVisibility(document.hidden);
    });

    // ==================== FEATURE #3: DYNAMIC CUSTOM DECK BUTTONS ====================
    const DECK_BUILTIN_ID_MAP = {
      games: 'btn-games',
      steam: 'btn-games',
      stremio: 'btn-stremio',
      ytmusic: 'btn-ytmusic',
      discord: 'btn-discord',
      mutemic: 'micBtn',
      taskmgr: 'btn-taskmgr',
      audiohub: 'btn-audiohub',
      screenshot: 'btn-screenshot',
      power: 'btn-power'
    };
    const builtinDeckNodes = {};
    let lastCustomButtonsSig = '';
    let lastCustomButtonsList = [];

    function renderDeckButtonsForCurrentMode() {
      lastCustomButtonsSig = '';
      if (Array.isArray(lastCustomButtonsList) && lastCustomButtonsList.length) {
        applyCustomButtons(lastCustomButtonsList, true);
      }
    }

    (function cacheBuiltinDeckNodes() {
      Object.keys(DECK_BUILTIN_ID_MAP).forEach(key => {
        const el = document.getElementById(DECK_BUILTIN_ID_MAP[key]);
        if (el) builtinDeckNodes[key] = el;
      });
    })();

    function bindDiscordLongPress() {
      const btn = document.getElementById('btn-discord');
      if (!btn) return;
      bindLongPress(btn, {
        key: 'discord',
        duration: 520,
        moveThreshold: 12,
        suppressClick: true,
        useCaptureClick: true,
        stopImmediate: true,
        onLongPress: () => {
          nativeVibrate('special_kickoff', [45]);
          openDiscordModal();
        }
      });
    }
    bindDiscordLongPress();

    const PRESET_ICON_SVGS = {
      snip: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="6" cy="6" r="3"/><circle cx="6" cy="18" r="3"/><line x1="20" y1="4" x2="8.12" y2="15.88"/><line x1="14.47" y1="14.48" x2="20" y2="20"/><line x1="8.12" y1="8.12" x2="12" y2="12"/></svg>',
      desktop: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="2" y="3" width="20" height="14" rx="2"/><line x1="8" y1="21" x2="16" y2="21"/><line x1="12" y1="17" x2="12" y2="21"/></svg>',
      project: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="2" y="4" width="10" height="14" rx="2"/><rect x="14" y="6" width="8" height="12" rx="2"/></svg>',
      monitoroff: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M17 17H4a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2"/><path d="M8.5 3H20a2 2 0 0 1 2 2v10a2 2 0 0 1-.5 1.3"/><line x1="2" y1="2" x2="22" y2="22"/><line x1="8" y1="21" x2="16" y2="21"/><line x1="12" y1="17" x2="12" y2="21"/></svg>',
      lock: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="11" width="18" height="11" rx="2"/><path d="M7 11V7a5 5 0 0 1 10 0v4"/></svg>',
      clipboard: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M16 4h2a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h2"/><rect x="8" y="2" width="8" height="4" rx="1"/></svg>',
      alttab: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="2" y="6" width="13" height="12" rx="2"/><path d="M17 9h3a2 2 0 0 1 2 2v6a2 2 0 0 1-2 2h-8"/></svg>',
      closewin: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="3" width="18" height="18" rx="3"/><line x1="9" y1="9" x2="15" y2="15"/><line x1="15" y1="9" x2="9" y2="15"/></svg>',
      explorer: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M22 19a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h5l2 3h9a2 2 0 0 1 2 2z"/></svg>',
      downloads: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><polyline points="7 10 12 15 17 10"/><line x1="12" y1="15" x2="12" y2="3"/></svg>',
      calc: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="4" y="2" width="16" height="20" rx="2"/><line x1="8" y1="6" x2="16" y2="6"/><line x1="8" y1="11" x2="8.01" y2="11"/><line x1="12" y1="11" x2="12.01" y2="11"/><line x1="16" y1="11" x2="16.01" y2="11"/><line x1="8" y1="15" x2="8.01" y2="15"/><line x1="12" y1="15" x2="12.01" y2="15"/><line x1="16" y1="15" x2="16" y2="19"/></svg>',
      notepad: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z"/><polyline points="14 2 14 8 20 8"/><line x1="8" y1="13" x2="16" y2="13"/><line x1="8" y1="17" x2="14" y2="17"/></svg>',
      settings: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="3"/><path d="M19.4 15a1.65 1.65 0 0 0 .33 1.82l.06.06a2 2 0 1 1-2.83 2.83l-.06-.06a1.65 1.65 0 0 0-1.82-.33 1.65 1.65 0 0 0-1 1.51V21a2 2 0 1 1-4 0v-.09a1.65 1.65 0 0 0-1-1.51 1.65 1.65 0 0 0-1.82.33l-.06.06a2 2 0 1 1-2.83-2.83l.06-.06a1.65 1.65 0 0 0 .33-1.82 1.65 1.65 0 0 0-1.51-1H3a2 2 0 1 1 0-4h.09a1.65 1.65 0 0 0 1.51-1 1.65 1.65 0 0 0-.33-1.82l-.06-.06a2 2 0 1 1 2.83-2.83l.06.06a1.65 1.65 0 0 0 1.82.33H9a1.65 1.65 0 0 0 1-1.51V3a2 2 0 1 1 4 0v.09a1.65 1.65 0 0 0 1 1.51 1.65 1.65 0 0 0 1.82-.33l.06-.06a2 2 0 1 1 2.83 2.83l-.06.06a1.65 1.65 0 0 0-.33 1.82V9c.26.6.85 1 1.51 1H21a2 2 0 1 1 0 4h-.09a1.65 1.65 0 0 0-1.51 1z"/></svg>',
      switchaudio: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="16 3 21 3 21 8"/><line x1="4" y1="20" x2="21" y2="3"/><polyline points="21 16 21 21 16 21"/><line x1="15" y1="15" x2="21" y2="21"/><line x1="4" y1="4" x2="9" y2="9"/></svg>',
      volmute: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polygon points="11 5 6 9 2 9 2 15 6 15 11 19 11 5"/><line x1="23" y1="9" x2="17" y2="15"/><line x1="17" y1="9" x2="23" y2="15"/></svg>',
      playpause: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polygon points="5 4 14 12 5 20 5 4"/><line x1="17" y1="5" x2="17" y2="19"/><line x1="21" y1="5" x2="21" y2="19"/></svg>',
      nexttrack: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polygon points="5 4 15 12 5 20 5 4"/><line x1="19" y1="5" x2="19" y2="19"/></svg>',
      prevtrack: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polygon points="19 20 9 12 19 4 19 20"/><line x1="5" y1="19" x2="5" y2="5"/></svg>',
      discordvoice: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M17 21v-2a4 4 0 0 0-4-4H5a4 4 0 0 0-4 4v2"/><circle cx="9" cy="7" r="4"/><path d="M23 21v-2a4 4 0 0 0-3-3.87"/><path d="M16 3.13a4 4 0 0 1 0 7.75"/></svg>',
      pip: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="2" y="4" width="20" height="16" rx="2"/><rect x="12" y="11" width="7" height="6" rx="1" fill="currentColor" stroke="none"/></svg>',
      demo: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polygon points="13 2 3 14 12 14 11 22 21 10 12 10 13 2"/></svg>',
      chrome: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="10"/><circle cx="12" cy="12" r="4"/><line x1="21.17" y1="8" x2="12" y2="8"/><line x1="3.95" y1="6.06" x2="8.54" y2="14"/><line x1="10.88" y1="21.94" x2="15.46" y2="14"/></svg>',
      spotify: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="10"/><path d="M8 15c2.5-1 5.5-1 8 0"/><path d="M7 12c3.2-1.2 6.8-1.2 10 0"/><path d="M6.5 9c3.8-1.4 7.2-1.4 11 0"/></svg>',
      youtube: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="2" y="5" width="20" height="14" rx="4"/><polygon points="10 9 16 12 10 15 10 9" fill="currentColor" stroke="none"/></svg>',
      twitch: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M21 2H3v16h5v4l4-4h5l4-4V2z"/><line x1="11" y1="7" x2="11" y2="11"/><line x1="16" y1="7" x2="16" y2="11"/></svg>',
      whatsapp: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M21 11.5a8.38 8.38 0 0 1-.9 3.8 8.5 8.5 0 0 1-7.6 4.7 8.38 8.38 0 0 1-3.8-.9L3 21l1.9-5.7a8.38 8.38 0 0 1-.9-3.8 8.5 8.5 0 0 1 4.7-7.6 8.38 8.38 0 0 1 3.8-.9h.5a8.48 8.48 0 0 1 8 8v.5z"/></svg>',
      gemini: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 2c0 6-4 10-10 10 6 0 10 4 10 10 0-6 4-10 10-10-6 0-10-4-10-10z"/></svg>',
      steam: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="9.5"/><circle cx="15.2" cy="9.2" r="2.6"/><circle cx="15.2" cy="9.2" r="1.0" fill="currentColor" stroke="none"/><circle cx="10.5" cy="15.2" r="1.9"/><circle cx="10.5" cy="15.2" r="0.75" fill="currentColor" stroke="none"/><line x1="13.5" y1="11.2" x2="11.8" y2="13.6"/><line x1="3.1" y1="12.4" x2="8.7" y2="14.7"/></svg>',
      xbox: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="9.5"/><path d="M6.8 6.8c2.2 1.2 4.1 3.1 5.2 5.2 1.1-2.1 3-4 5.2-5.2"/><path d="M6.2 17.5c1.3-2.6 3.3-4.6 5.8-5.5 2.5.9 4.5 2.9 5.8 5.5"/></svg>',
      epic: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M4 4h16v11l-8 5-8-5V4z"/><path d="M9 8h6M9 12h4M9 8v8"/></svg>',
      ea: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="9.5"/><path d="M6.5 15h4M7.5 12h3.5M8.5 9h3.5"/><path d="M13 15l2.5-6 2.5 6"/><path d="M14 13h3"/></svg>',
      games: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.65" stroke-linecap="round" stroke-linejoin="round"><path d="M6.4 6C4.5 6 3.2 7.5 2.7 9.7L1.7 15.2C1.3 17.3 2.5 19 4.4 19C5.6 19 6.5 18.1 7.2 16.9L8.4 14.9C9.4 14.6 10.6 14.5 12 14.5C13.4 14.5 14.6 14.6 15.6 14.9L16.8 16.9C17.5 18.1 18.4 19 19.6 19C21.5 19 22.7 17.3 22.3 15.2L21.3 9.7C20.8 7.5 19.5 6 17.6 6C16.1 6 15.2 6.6 14.6 6.8H9.4C8.8 6.6 7.9 6 6.4 6Z"/><rect x="9.6" y="7.1" width="4.8" height="2.4" rx="0.6" stroke-width="1.25"/><line x1="4.8" y1="10.2" x2="7.4" y2="10.2" stroke-width="1.5"/><line x1="6.1" y1="8.9" x2="6.1" y2="11.5" stroke-width="1.5"/><circle cx="17.9" cy="8.9" r="0.62" fill="currentColor" stroke="none"/><circle cx="17.9" cy="11.5" r="0.62" fill="currentColor" stroke="none"/><circle cx="16.6" cy="10.2" r="0.62" fill="currentColor" stroke="none"/><circle cx="19.2" cy="10.2" r="0.62" fill="currentColor" stroke="none"/><circle cx="9.2" cy="12.6" r="1.35" stroke-width="1.4"/><circle cx="14.8" cy="12.6" r="1.35" stroke-width="1.4"/></svg>',
      swgoh: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="9"/><polygon points="12 7 13.6 10.6 17.5 11 14.5 13.6 15.4 17.4 12 15.3 8.6 17.4 9.5 13.6 6.5 11 10.4 10.6 12 7" fill="currentColor" stroke="none"/></svg>',
      free: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><line x1="12" y1="5" x2="12" y2="19"/><line x1="5" y1="12" x2="19" y2="12"/></svg>',
      discordmute: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><line x1="1" y1="1" x2="23" y2="23"/><path d="M9 9v3a3 3 0 0 0 5.12 2.12M15 9.34V4a3 3 0 0 0-5.94-.6"/><path d="M17 16.95A7 7 0 0 1 5 12v-2m14 0v2a7 7 0 0 1-.11 1.23"/><line x1="12" y1="19" x2="12" y2="23"/></svg>',
      discorddeafen: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><line x1="1" y1="1" x2="23" y2="23"/><path d="M3 18v-6a9 9 0 0 1 13.5-7.8M21 12v6"/><path d="M21 19a2 2 0 0 1-2 2h-1a2 2 0 0 1-2-2v-3"/><path d="M3 19a2 2 0 0 0 2 2h1a2 2 0 0 0 2-2v-3a2 2 0 0 0-2-2H3z"/></svg>',
      ubisoft: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="9.5"/><path d="M7.5 13.5c.6-3.2 3.3-5 6-4.2 2 .6 2.8 2.7 1.6 4.4-1.1 1.6-3.6 1.6-4.2.1"/><circle cx="12.3" cy="12.4" r="1.1" fill="currentColor" stroke="none"/></svg>',
      macro: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="2" y="6" width="20" height="12" rx="2.5"/><line x1="6" y1="10" x2="6.01" y2="10"/><line x1="10" y1="10" x2="10.01" y2="10"/><line x1="14" y1="10" x2="14.01" y2="10"/><line x1="18" y1="10" x2="18.01" y2="10"/><line x1="7.5" y1="14.5" x2="16.5" y2="14.5"/></svg>',
      phone_usbtether: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="19.5" r="1.8"/><line x1="12" y1="17.7" x2="12" y2="3.2"/><polyline points="9.4 5.8 12 3.2 14.6 5.8"/><path d="M12 15.2L5.5 12V9.5"/><rect x="4" y="6.6" width="3" height="3" rx="0.6"/><path d="M12 13.6L18.5 10.6V9"/><circle cx="18.5" cy="7.5" r="1.5"/></svg>',
      phone_wifi: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M5 12.55a11 11 0 0 1 14.08 0"/><path d="M1.42 9a16 16 0 0 1 21.16 0"/><path d="M8.53 16.11a6 6 0 0 1 6.95 0"/><line x1="12" y1="20" x2="12.01" y2="20"/></svg>',
      phone_data: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="17 8 21 12 17 16"/><line x1="3" y1="12" x2="21" y2="12"/><polyline points="7 16 3 12 7 8"/></svg>',
      phone_bt: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="6.5 6.5 17.5 17.5 12 23 12 1 17.5 6.5 6.5 17.5"/></svg>',
      phone_flashlight: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M18 6c0 2-2 2-2 4v10a2 2 0 0 1-2 2h-4a2 2 0 0 1-2-2V10c0-2-2-2-2-4V2h12z"/><line x1="6" y1="6" x2="18" y2="6"/><line x1="12" y1="12" x2="12" y2="12.01"/></svg>',
      phone_bright: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="4"/><line x1="12" y1="2" x2="12" y2="4"/><line x1="12" y1="20" x2="12" y2="22"/><line x1="4.93" y1="4.93" x2="6.34" y2="6.34"/><line x1="17.66" y1="17.66" x2="19.07" y2="19.07"/><line x1="2" y1="12" x2="4" y2="12"/><line x1="20" y1="12" x2="22" y2="12"/><line x1="4.93" y1="19.07" x2="6.34" y2="17.66"/><line x1="17.66" y1="6.34" x2="19.07" y2="4.93"/></svg>',
      phone_dim: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M21 12.79A9 9 0 1 1 11.21 3 7 7 0 0 0 21 12.79z"/></svg>',
      phone_eco: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M11 20A7 7 0 0 1 9.8 6.1C15.5 5 17 4.48 19 2c1 2 2 4.18 2 8 0 5.5-4.78 10-10 10z"/><path d="M2 21c0-3 1.85-5.36 5.08-6C9.5 14.52 12 13 13 12"/></svg>',
      phone_screenoff: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="5" y="2" width="14" height="20" rx="2"/><line x1="2" y1="2" x2="22" y2="22"/></svg>',
      phone_screenshot: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M23 19a2 2 0 0 1-2 2H3a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h4l2-3h6l2 3h4a2 2 0 0 1 2 2z"/><circle cx="12" cy="13" r="4"/></svg>',
      phone_notifs: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M18 8A6 6 0 0 0 6 8c0 7-3 9-3 9h18s-3-2-3-9"/><path d="M13.73 21a2 2 0 0 1-3.46 0"/></svg>',
      phone_tv_power: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"><path d="M8.4 4.2a5.8 5.8 0 0 1 7.2 0"/><rect x="6.5" y="7" width="11" height="15" rx="3"/><circle cx="12" cy="11.2" r="1.35"/><circle cx="10" cy="15.8" r="0.85" fill="currentColor" stroke="none"/><circle cx="14" cy="15.8" r="0.85" fill="currentColor" stroke="none"/><circle cx="10" cy="18.8" r="0.85" fill="currentColor" stroke="none"/><circle cx="14" cy="18.8" r="0.85" fill="currentColor" stroke="none"/></svg>',
      bluetooth: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="6.5 6.5 17.5 17.5 12 23 12 1 17.5 6.5 6.5 17.5"/></svg>'
    };

    const APP_FALLBACK_SVG = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="3" width="18" height="18" rx="3"/><line x1="3" y1="9" x2="21" y2="9"/><line x1="9" y1="21" x2="9" y2="9"/></svg>';

    let lastGamesBtnIconKey = 'games';
    let lastGamesBtnRenderSig = '';
    let lastGamesBtnRunningList = [];
    let lastGamesBtnFallbackPlat = '';

    function createGameCoverTileEl(gameEntry, tileClass) {
      const gid = String((gameEntry && gameEntry.id) || '');
      const plat = String((gameEntry && gameEntry.platform) || '').toLowerCase();
      const allowedPlat = (plat === 'steam' || plat === 'xbox' || plat === 'epic' || plat === 'ea' || plat === 'ubisoft') ? plat : '';
      const tile = document.createElement('div');
      tile.className = tileClass + ' plat-' + (allowedPlat || 'default');

      const fb = document.createElement('div');
      fb.className = 'sd-games-tile-fb';
      fb.innerHTML = PRESET_ICON_SVGS[allowedPlat || 'games'] || PRESET_ICON_SVGS.games;
      fb.style.display = 'none';

      const img = document.createElement('img');
      img.className = 'sd-games-tile-img';
      img.alt = '';
      img.draggable = false;

      const coverUrl = gid ? safeHttpUrl(apiUrl('/api/games/cover?id=' + encodeURIComponent(gid))) : '';
      const cachedPlat = (allowedPlat && typeof getCachedIconDataUrl === 'function') ? getCachedIconDataUrl(allowedPlat) : '';
      const platUrl = allowedPlat ? safeHttpUrl(apiUrl('/api/icon/custom?id=' + encodeURIComponent(allowedPlat))) : '';

      let stage = 0; // 0: cover, 1: launcher cached, 2: launcher direct, 3: svg fallback
      const tryNextFallback = () => {
        stage++;
        if (stage === 1 && cachedPlat) {
          img.classList.add('is-launcher-fb');
          img.src = cachedPlat;
          return;
        }
        if (stage <= 2 && platUrl) {
          stage = 2;
          img.classList.add('is-launcher-fb');
          img.src = platUrl;
          return;
        }
        img.style.display = 'none';
        fb.style.display = 'flex';
      };

      img.onerror = tryNextFallback;
      if (coverUrl) {
        img.src = coverUrl;
      } else {
        tryNextFallback();
      }

      tile.appendChild(img);
      tile.appendChild(fb);
      return tile;
    }

    function syncGamesButtonIcon(runningGamesList, fallbackLauncherPlat) {
      const gamesBtn = document.getElementById('btn-games');
      if (!gamesBtn) return;

      let gamesList = [];
      let fallbackPlat = '';
      if (Array.isArray(runningGamesList)) {
        gamesList = runningGamesList.filter(g => g && g.id);
        fallbackPlat = String(fallbackLauncherPlat || '').toLowerCase();
      } else if (typeof runningGamesList === 'string') {
        fallbackPlat = runningGamesList.toLowerCase();
      }
      const allowedFb = (fallbackPlat === 'steam' || fallbackPlat === 'xbox' || fallbackPlat === 'epic' || fallbackPlat === 'ea' || fallbackPlat === 'ubisoft') ? fallbackPlat : '';
      lastGamesBtnRunningList = gamesList.slice();
      lastGamesBtnFallbackPlat = allowedFb;

      const sig = gamesList.map(g => String(g.id) + ':' + String(g.platform || '')).join('|') + '#' + allowedFb;
      const existingMedia = gamesBtn.querySelector('.sd-games-stack, .sd-games-single');
      if (sig === lastGamesBtnRenderSig && (gamesList.length === 0 || existingMedia)) {
        return;
      }
      lastGamesBtnRenderSig = sig;

      const oldStack = gamesBtn.querySelector('.sd-games-stack');
      if (oldStack) oldStack.remove();
      const oldSingle = gamesBtn.querySelector('.sd-games-single');
      if (oldSingle) oldSingle.remove();
      const oldBadge = gamesBtn.querySelector('.sd-games-count-badge');
      if (oldBadge) oldBadge.remove();

      let curSvg = gamesBtn.querySelector(':scope > svg');
      let img = gamesBtn.querySelector(':scope > img.sd-games-launcher-icon');
      const labelSpan = gamesBtn.querySelector(':scope > span');

      if (gamesList.length >= 2) {
        gamesBtn.classList.add('has-running-game', 'has-running-stack');
        const topRawPlat = String((gamesList[gamesList.length - 1] && gamesList[gamesList.length - 1].platform) || '').toLowerCase();
        const topPlat = (topRawPlat === 'steam' || topRawPlat === 'xbox' || topRawPlat === 'epic' || topRawPlat === 'ea' || topRawPlat === 'ubisoft') ? topRawPlat : 'default';
        gamesBtn.setAttribute('data-top-plat', topPlat);
        if (curSvg) curSvg.style.display = 'none';
        if (img) img.style.display = 'none';

        // Last opened game is at the end of gamesList -> highest z-index on top
        const visibleGames = gamesList.slice(-3);
        const stack = document.createElement('div');
        stack.className = 'sd-games-stack stack-n-' + visibleGames.length;
        visibleGames.forEach((g, idx) => {
          const isTop = (idx === visibleGames.length - 1);
          const tile = createGameCoverTileEl(g, 'sd-games-stack-tile layer-' + idx + (isTop ? ' is-top' : ''));
          tile.style.zIndex = String(idx + 1);
          stack.appendChild(tile);
        });
        gamesBtn.insertBefore(stack, labelSpan || gamesBtn.firstChild);

        const countBadge = document.createElement('div');
        countBadge.className = 'sd-games-count-badge';
        countBadge.textContent = String(gamesList.length);
        gamesBtn.appendChild(countBadge);
        gamesBtn.setAttribute('data-icon-key', 'stack');
        lastGamesBtnIconKey = 'stack';
        return;
      }

      if (gamesList.length === 1) {
        gamesBtn.classList.add('has-running-game');
        gamesBtn.classList.remove('has-running-stack');
        const singleRawPlat = String((gamesList[0] && gamesList[0].platform) || '').toLowerCase();
        const singlePlat = (singleRawPlat === 'steam' || singleRawPlat === 'xbox' || singleRawPlat === 'epic' || singleRawPlat === 'ea' || singleRawPlat === 'ubisoft') ? singleRawPlat : 'default';
        gamesBtn.setAttribute('data-top-plat', singlePlat);
        if (curSvg) curSvg.style.display = 'none';
        if (img) img.style.display = 'none';

        const singleWrap = createGameCoverTileEl(gamesList[0], 'sd-games-single');
        gamesBtn.insertBefore(singleWrap, labelSpan || gamesBtn.firstChild);
        gamesBtn.setAttribute('data-icon-key', 'game_' + String(gamesList[0].id));
        lastGamesBtnIconKey = 'game_' + String(gamesList[0].id);
        return;
      }

      // 0 running games: default rounded Juegos icon or active launcher icon
      gamesBtn.classList.remove('has-running-game', 'has-running-stack');
      gamesBtn.removeAttribute('data-top-plat');
      const nextKey = (allowedFb && PRESET_ICON_SVGS[allowedFb]) ? allowedFb : 'games';

      if (gamesBtn.getAttribute('data-icon-key') !== nextKey || !curSvg) {
        const svgHtml = PRESET_ICON_SVGS[nextKey] || PRESET_ICON_SVGS.games;
        const tmp = document.createElement('div');
        tmp.innerHTML = svgHtml;
        const newSvg = tmp.firstElementChild;
        if (newSvg) {
          if (curSvg && curSvg.parentNode) {
            curSvg.parentNode.replaceChild(newSvg, curSvg);
          } else {
            gamesBtn.insertBefore(newSvg, labelSpan || gamesBtn.firstChild);
          }
          curSvg = newSvg;
        }
        gamesBtn.setAttribute('data-icon-key', nextKey);
        lastGamesBtnIconKey = nextKey;
      }

      if (nextKey === 'games') {
        if (img) img.style.display = 'none';
        if (curSvg) curSvg.style.display = '';
        return;
      }

      if (!img) {
        img = document.createElement('img');
        img.className = 'sd-app-icon sd-games-launcher-icon';
        img.alt = '';
        img.style.display = 'none';
        gamesBtn.insertBefore(img, curSvg || gamesBtn.firstChild);
      }

      const cached = (typeof getCachedIconDataUrl === 'function') ? getCachedIconDataUrl(nextKey) : '';
      const desiredUrl = (typeof apiUrl === 'function') ? apiUrl('/api/icon/custom?id=' + encodeURIComponent(nextKey)) : ('/api/icon/custom?id=' + encodeURIComponent(nextKey));
      const desiredSrc = cached || desiredUrl;
      const samePlat = (img.getAttribute('data-icon-id') === nextKey);

      img.setAttribute('data-icon-id', nextKey);
      img.onload = function () {
        if (img.getAttribute('data-icon-id') !== lastGamesBtnIconKey) return;
        img.style.display = '';
        const s = gamesBtn.querySelector(':scope > svg');
        if (s) s.style.display = 'none';
      };
      img.onerror = function () {
        if (img.dataset.iconMode === 'cache' && desiredUrl) {
          img.dataset.iconMode = 'direct';
          img.src = desiredUrl;
          return;
        }
        img.style.display = 'none';
        const s = gamesBtn.querySelector(':scope > svg');
        if (s) s.style.display = '';
      };

      if (!samePlat || img.getAttribute('src') !== desiredSrc) {
        if (cached) {
          img.dataset.iconMode = 'cache';
          if (typeof applyButtonIconImgState === 'function') {
            applyButtonIconImgState(img, cached);
          } else {
            img.src = cached;
            img.style.display = '';
            if (curSvg) curSvg.style.display = 'none';
          }
        } else if (desiredUrl) {
          img.dataset.iconMode = 'direct';
          img.style.display = 'none';
          if (curSvg) curSvg.style.display = '';
          img.src = desiredUrl;
        } else {
          img.style.display = 'none';
          if (curSvg) curSvg.style.display = '';
        }
      } else if (img.complete && img.naturalWidth > 0) {
        img.style.display = '';
        if (curSvg) curSvg.style.display = 'none';
      }
    }

    function clearButtonColor(el) {
      el.classList.remove('has-color');
      ['--bc', '--bc-border', '--bc-text', '--bc-bg', '--bc-glow'].forEach(p => el.style.removeProperty(p));
    }

    const AC_STATE_KEY = 'mando_ac_state_v1';
    const AC_MODE_NAMES = { 0: 'Auto', 1: 'Frío', 2: 'Seco', 3: 'Vent', 4: 'Calor' };
    const AC_FAN_NAMES = { 0: 'Auto', 1: 'Bajo', 2: 'Medio', 3: 'Alto' };

    function loadAcState() {
      const def = { power: false, temp: 24, mode: 1, fan: 0, swing: false, turbo: false, sleep: false, light: true, xfan: false };
      try {
        const raw = localStorage.getItem(AC_STATE_KEY);
        if (!raw) return def;
        const p = JSON.parse(raw);
        if (!p || typeof p !== 'object') return def;
        return {
          power: !!p.power,
          temp: Math.max(16, Math.min(30, parseInt(p.temp, 10) || 24)),
          mode: [0, 1, 2, 3, 4].includes(Number(p.mode)) ? Number(p.mode) : 1,
          fan: [0, 1, 2, 3].includes(Number(p.fan)) ? Number(p.fan) : 0,
          swing: !!p.swing,
          turbo: !!p.turbo,
          sleep: !!p.sleep,
          light: (p.light !== undefined) ? !!p.light : true,
          xfan: !!p.xfan
        };
      } catch (e) {
        return def;
      }
    }

    let acState = loadAcState();

    function saveAcState() {
      try { localStorage.setItem(AC_STATE_KEY, JSON.stringify(acState)); } catch (e) {}
      if (typeof renderHeaderAcStatus === 'function') renderHeaderAcStatus(acState);
      if (typeof schedulePrefsBackupUpload === 'function') schedulePrefsBackupUpload();
    }

    function syncAcStateFromNativeAndRender() {
      if (IS_NATIVE_APK && window.MandoNative && typeof window.MandoNative.getAcStateJson === 'function') {
        try {
          const nst = JSON.parse(window.MandoNative.getAcStateJson() || '{}');
          if (nst && typeof nst === 'object' && typeof nst.power === 'boolean') {
            const next = {
              power: !!nst.power,
              mode: [0, 1, 2, 3, 4].includes(Number(nst.mode)) ? Number(nst.mode) : 1,
              temp: Math.max(16, Math.min(30, parseInt(nst.temp, 10) || 24)),
              fan: [0, 1, 2, 3].includes(Number(nst.fan)) ? Number(nst.fan) : 0,
              swing: !!nst.swing,
              turbo: !!nst.turbo,
              sleep: !!nst.sleep,
              light: (nst.light !== undefined) ? !!nst.light : true,
              xfan: !!nst.xfan
            };
            const changed = (
              acState.power !== next.power ||
              acState.mode !== next.mode ||
              acState.temp !== next.temp ||
              acState.fan !== next.fan ||
              acState.swing !== next.swing ||
              acState.turbo !== next.turbo ||
              acState.sleep !== next.sleep ||
              acState.light !== next.light ||
              acState.xfan !== next.xfan
            );
            if (changed) {
              acState = next;
              try { localStorage.setItem(AC_STATE_KEY, JSON.stringify(acState)); } catch (e) {}
              const irModal = document.getElementById('irRemoteModal');
              if (irModal && irModal.classList.contains('open')) renderAcRemoteUI();
            }
          }
        } catch (e) {}
      }
      if (typeof renderHeaderAcStatus === 'function') renderHeaderAcStatus(acState);
    }

    if (typeof renderHeaderAcStatus === 'function') renderHeaderAcStatus(acState);
    syncAcStateFromNativeAndRender();

    function renderAcRemoteUI() {
      const tempEl = document.getElementById('acTempDisplay');
      const subEl = document.getElementById('acModeLabel');
      const rowEl = document.getElementById('acTempRow');
      if (tempEl) tempEl.textContent = acState.temp + '°C';
      if (subEl) subEl.textContent = (AC_MODE_NAMES[acState.mode] || 'Frío') + ' · Fan ' + (AC_FAN_NAMES[acState.fan] || 'Auto');
      if (rowEl) {
        rowEl.classList.remove('mode-cool', 'mode-heat', 'mode-dry', 'mode-fan');
        if (acState.mode === 4) rowEl.classList.add('mode-heat');
        else if (acState.mode === 2) rowEl.classList.add('mode-dry');
        else if (acState.mode === 3) rowEl.classList.add('mode-fan');
        else rowEl.classList.add('mode-cool');
      }
      document.querySelectorAll('#irRemoteModal [data-ac-mode]').forEach(el => {
        el.classList.toggle('is-active', Number(el.getAttribute('data-ac-mode')) === acState.mode);
      });
      document.querySelectorAll('#irRemoteModal [data-ac-fan]').forEach(el => {
        el.classList.toggle('is-active', Number(el.getAttribute('data-ac-fan')) === acState.fan);
      });
      document.querySelectorAll('#irRemoteModal [data-ac-flag]').forEach(el => {
        const flag = el.getAttribute('data-ac-flag');
        el.classList.toggle('is-active', !!acState[flag]);
      });
      if (typeof renderHeaderAcStatus === 'function') renderHeaderAcStatus(acState);
    }

    let irTimerTarget = 'ac';
    let acTimerAction = 'off';
    let acTimerMinutes = 60;
    let irTimerScheduleMode = 'duration';
    let irTimerClockHour = 23;
    let irTimerClockMin = 0;
    let irTimerClockTouched = false;
    let acTimerUiInterval = null;
    let headerTimerBgInterval = null;

    function pad2(n) {
      const v = Math.floor(Number(n) || 0);
      return (v < 10 ? '0' : '') + v;
    }

    function isTomorrowTimestamp(ts) {
      const now = new Date();
      const target = new Date(ts);
      return target.getFullYear() !== now.getFullYear() ||
        target.getMonth() !== now.getMonth() ||
        target.getDate() !== now.getDate();
    }

    function initDefaultClockTarget() {
      const d = new Date(Date.now() + 60 * 60000);
      const totalMin = d.getHours() * 60 + d.getMinutes();
      const rounded = (Math.round(totalMin / 5) * 5) % 1440;
      irTimerClockHour = Math.floor(rounded / 60);
      irTimerClockMin = rounded % 60;
    }

    function computeClockTriggerAtMs(hour, min) {
      const h = ((Math.floor(Number(hour) || 0) % 24) + 24) % 24;
      const m = ((Math.floor(Number(min) || 0) % 60) + 60) % 60;
      const nowMs = Date.now();
      const d = new Date(nowMs);
      d.setHours(h, m, 0, 0);
      let isTomorrow = false;
      if (d.getTime() <= nowMs + 30000) {
        d.setDate(d.getDate() + 1);
        isTomorrow = true;
      }
      const triggerAt = d.getTime();
      const remainingMin = Math.max(1, Math.round((triggerAt - nowMs) / 60000));
      return { triggerAt: triggerAt, remainingMin: remainingMin, isTomorrow: isTomorrow };
    }

    function fmtAcTimerDuration(mins) {
      const m = Math.max(0, Math.round(mins));
      const h = Math.floor(m / 60);
      const r = m % 60;
      if (h <= 0) return r + 'm';
      if (r === 0) return h + 'h 00m';
      return h + 'h ' + pad2(r) + 'm';
    }

    function fmtAcTimerCountdown(sec) {
      const s = Math.max(0, Math.floor(sec || 0));
      const h = Math.floor(s / 3600);
      const m = Math.floor((s % 3600) / 60);
      const r = s % 60;
      if (h > 0) return h + ':' + pad2(m) + ':' + pad2(r);
      return pad2(m) + ':' + pad2(r);
    }

    function fmtAcTimerRowCountdown(sec) {
      const s = Math.max(0, Math.floor(sec || 0));
      const h = Math.floor(s / 3600);
      const m = Math.floor((s % 3600) / 60);
      const r = s % 60;
      if (h > 0) return 'en ' + h + 'h ' + pad2(m) + 'm';
      if (m > 0) return 'en ' + m + 'm ' + pad2(r) + 's';
      return 'en ' + r + 's';
    }

    function fmtAcClock(ts) {
      const d = new Date(ts);
      return pad2(d.getHours()) + ':' + pad2(d.getMinutes());
    }

    function readNativeIrTimersState() {
      var empty = {
        active: false, count: 0, acCount: 0, tvCount: 0,
        timers: [], acSoonest: null, tvSoonest: null,
        triggerAt: 0, remainingSec: 0, action: 'off', target: 'ac'
      };
      if (!IS_NATIVE_APK || !window.MandoNative) return empty;
      const fn = (typeof window.MandoNative.getIrTimersState === 'function')
        ? window.MandoNative.getIrTimersState
        : (typeof window.MandoNative.getAcTimerState === 'function' ? window.MandoNative.getAcTimerState : null);
      if (!fn) return empty;
      try {
        const raw = fn.call(window.MandoNative);
        const st = JSON.parse(raw || '{}');
        if (!st || typeof st !== 'object') return empty;
        const now = Date.now();
        let timers = [];
        if (Array.isArray(st.timers)) {
          for (let i = 0; i < st.timers.length; i++) {
            const t = st.timers[i];
            if (!t || typeof t !== 'object') continue;
            const trig = Number(t.triggerAt) || 0;
            if (trig <= now) continue;
            const tgt = (String(t.target || 'ac').toLowerCase() === 'tv') ? 'tv' : 'ac';
            timers.push({
              id: String(t.id || ('t_' + i + '_' + trig)),
              reqCode: Number(t.reqCode) || 0,
              target: tgt,
              triggerAt: trig,
              remainingSec: Math.max(0, Math.floor((trig - now) / 1000)),
              action: (String(t.action || 'off').toLowerCase() === 'on') ? 'on' : 'off',
              mode: (t.mode !== undefined && t.mode !== null) ? t.mode : 1,
              temp: (t.temp !== undefined && t.temp !== null) ? Number(t.temp) : 24,
              fan: (t.fan !== undefined && t.fan !== null) ? t.fan : 0,
              swing: !!t.swing,
              turbo: !!t.turbo,
              light: (t.light !== undefined) ? !!t.light : true,
              xfan: !!t.xfan
            });
          }
          timers.sort(function (a, b) { return a.triggerAt - b.triggerAt; });
        } else if (st.active && Number(st.triggerAt) > now) {
          const trig = Number(st.triggerAt) || 0;
          const tgt = (String(st.target || 'ac').toLowerCase() === 'tv') ? 'tv' : 'ac';
          timers.push({
            id: String(st.id || ('legacy_' + trig)),
            reqCode: Number(st.reqCode) || 0,
            target: tgt,
            triggerAt: trig,
            remainingSec: Math.max(0, Math.floor((trig - now) / 1000)),
            action: (String(st.action || 'off').toLowerCase() === 'on') ? 'on' : 'off',
            mode: (st.mode !== undefined && st.mode !== null) ? st.mode : acState.mode,
            temp: (st.temp !== undefined && st.temp !== null) ? Number(st.temp) : acState.temp,
            fan: (st.fan !== undefined && st.fan !== null) ? st.fan : acState.fan,
            swing: !!st.swing,
            turbo: !!st.turbo,
            light: (st.light !== undefined) ? !!st.light : true,
            xfan: !!st.xfan
          });
        }
        if (timers.length === 0) return empty;
        let acCount = 0, tvCount = 0, acSoonest = null, tvSoonest = null;
        for (let i = 0; i < timers.length; i++) {
          if (timers[i].target === 'tv') {
            tvCount++;
            if (!tvSoonest) tvSoonest = timers[i];
          } else {
            acCount++;
            if (!acSoonest) acSoonest = timers[i];
          }
        }
        const soonest = timers[0];
        return {
          active: true,
          count: timers.length,
          acCount: acCount,
          tvCount: tvCount,
          acSoonest: acSoonest,
          tvSoonest: tvSoonest,
          timers: timers,
          target: soonest.target,
          triggerAt: soonest.triggerAt,
          remainingSec: soonest.remainingSec,
          action: soonest.action
        };
      } catch (e) {
        return empty;
      }
    }

    function readNativeAcTimerState() {
      return readNativeIrTimersState();
    }

    function fmtAcTimerModeSummary(t) {
      if (!t) return '';
      if (t.target === 'tv') {
        return t.action === 'on' ? 'Encender TV Philips' : 'Apagar TV Philips';
      }
      if (t.action === 'off') return 'Apagar aire';
      let modeTxt = '';
      if (typeof t.mode === 'number' || /^\d+$/.test(String(t.mode))) {
        modeTxt = AC_MODE_NAMES[Number(t.mode)] || 'Frío';
      } else {
        const ms = String(t.mode || '').toLowerCase();
        if (ms.indexOf('heat') >= 0 || ms.indexOf('calor') >= 0) modeTxt = 'Calor';
        else if (ms.indexOf('dry') >= 0 || ms.indexOf('seco') >= 0) modeTxt = 'Seco';
        else if (ms.indexOf('fan') >= 0 || ms.indexOf('vent') >= 0) modeTxt = 'Vent';
        else if (ms.indexOf('auto') >= 0) modeTxt = 'Auto';
        else modeTxt = 'Frío';
      }
      const tempTxt = (!isNaN(t.temp) && t.temp >= 16 && t.temp <= 30) ? (Math.round(t.temp) + '°C') : '';
      let fanTxt = '';
      if (typeof t.fan === 'number' || /^\d+$/.test(String(t.fan))) {
        const fn = AC_FAN_NAMES[Number(t.fan)];
        if (fn && Number(t.fan) > 0) fanTxt = ' · ' + fn;
      }
      return modeTxt + (tempTxt ? (' · ' + tempTxt) : '') + fanTxt;
    }

    function renderAcTimersList(st) {
      const wrap = document.getElementById('acTimersWrap');
      const banner = document.getElementById('acTimerActiveBanner');
      const emptyEl = document.getElementById('acTimersEmpty');
      const txt = document.getElementById('acTimerActiveText');
      const cancelAllBtn = document.getElementById('acTimerCancelAllBtn');
      const list = document.getElementById('acTimersList');
      if (!wrap && !banner && !list && !emptyEl) return;

      const count = st && st.count ? st.count : 0;
      if (wrap) wrap.style.display = 'flex';
      if (banner) banner.style.display = 'flex';
      if (emptyEl) emptyEl.style.display = count === 0 ? 'flex' : 'none';
      if (txt) {
        txt.textContent = count === 0
          ? 'Sin timers activos'
          : (count === 1 ? '1 timer activo' : (count + ' timers activos'));
      }
      if (cancelAllBtn) {
        cancelAllBtn.style.display = count >= 2 ? '' : 'none';
      }
      if (!list) return;
      if (count <= 0) {
        list.innerHTML = '';
        return;
      }

      const htmlParts = [];
      for (let i = 0; i < st.timers.length; i++) {
        const t = st.timers[i];
        const isOn = t.action === 'on';
        const isTv = t.target === 'tv';
        const actCls = isOn ? 'is-on' : 'is-off';
        const actLbl = isOn ? 'Encender' : 'Apagar';
        const tgtCls = isTv ? 'is-tv' : 'is-ac';
        const tgtLbl = isTv ? 'TV' : 'AIRE';
        const dayLbl = isTomorrowTimestamp(t.triggerAt) ? 'Mañana' : 'Hoy';
        const summary = fmtAcTimerModeSummary(t);
        const safeId = escMd(t.id);
        htmlParts.push(
          '<div class="ac-timer-row ' + actCls + '">' +
            '<div class="ac-timer-row-info">' +
              '<div class="ac-timer-row-top">' +
                '<span class="ac-timer-row-day">' + dayLbl + '</span>' +
                '<span class="ac-timer-row-clock">' + escMd(fmtAcClock(t.triggerAt)) + '</span>' +
                '<span class="ac-timer-row-cd">' + escMd(fmtAcTimerRowCountdown(t.remainingSec)) + '</span>' +
              '</div>' +
              '<div class="ac-timer-row-badges">' +
                '<span class="ac-timer-row-target ' + tgtCls + '">' + tgtLbl + '</span>' +
                '<span class="ac-timer-row-badge ' + actCls + '">' + actLbl + '</span>' +
                '<span class="ac-timer-row-sub">' + escMd(summary) + '</span>' +
              '</div>' +
            '</div>' +
            '<button type="button" class="ac-timer-row-del" data-timer-id="' + safeId + '" aria-label="Cancelar timer" title="Cancelar">&#10005;</button>' +
          '</div>'
        );
      }
      list.innerHTML = htmlParts.join('');
      list.querySelectorAll('.ac-timer-row-del[data-timer-id]').forEach(function (delBtn) {
        delBtn.onclick = function () {
          cancelAcTimerByIdUi(delBtn.getAttribute('data-timer-id'));
        };
      });
    }

    function applySingleTimerBtn(btn, count, soonest) {
      if (!btn) return;
      btn.classList.remove('is-armed-off', 'is-armed-on');
      if (count > 0 && soonest) {
        const isOff = soonest.action !== 'on';
        btn.classList.add(isOff ? 'is-armed-off' : 'is-armed-on');
        if (count >= 2) {
          btn.textContent = count + ' Timers';
        } else {
          const minsLeft = Math.max(1, Math.ceil((soonest.remainingSec || 0) / 60));
          const shortLbl = minsLeft >= 60
            ? (Math.floor(minsLeft / 60) + 'h' + (minsLeft % 60 > 0 ? (minsLeft % 60) : ''))
            : (minsLeft + 'm');
          btn.textContent = (isOff ? 'Apagar ' : 'Prender ') + shortLbl;
        }
      } else {
        btn.textContent = 'Timer';
      }
    }

    function syncHeaderTimerBgLoop(hasActiveTimers) {
      if (hasActiveTimers) {
        if (!headerTimerBgInterval) {
          headerTimerBgInterval = setInterval(function () {
            if ((typeof appHidden !== 'undefined' && appHidden) || document.hidden) return;
            refreshAcTimerBadge();
          }, 10000);
        }
      } else if (headerTimerBgInterval) {
        clearInterval(headerTimerBgInterval);
        headerTimerBgInterval = null;
      }
    }

    function refreshAcTimerBadge() {
      const st = readNativeIrTimersState();
      const unifiedBtn = document.getElementById('irTimersUnifiedBtn');
      const unifiedCnt = document.getElementById('irTimersUnifiedCnt');
      if (unifiedBtn) unifiedBtn.classList.toggle('has-timers', st.count > 0);
      if (unifiedCnt) unifiedCnt.textContent = st.count > 0 ? String(st.count) : '';
      applySingleTimerBtn(document.getElementById('acTimerOpenBtn'), st.acCount, st.acSoonest);
      applySingleTimerBtn(document.getElementById('tvTimerOpenBtn'), st.tvCount, st.tvSoonest);
      renderAcTimersList(st);
      if (typeof window.updateHeaderTimerBadges === 'function') {
        window.updateHeaderTimerBadges(st);
      }
      syncAcStateFromNativeAndRender();
      syncHeaderTimerBgLoop(st.count > 0);
    }

    function updateAcTimerClockPreview() {
      const prevEl = document.getElementById('irTimerClockPreview');
      if (!prevEl) return;
      const info = computeClockTriggerAtMs(irTimerClockHour, irTimerClockMin);
      prevEl.textContent = (info.isTomorrow ? 'Mañana · ' : 'Hoy · ') +
        pad2(irTimerClockHour) + ':' + pad2(irTimerClockMin) +
        ' (en ' + fmtAcTimerDuration(info.remainingMin) + ')';
    }

    function startAcTimerUiTick() {
      clearInterval(acTimerUiInterval);
      acTimerUiInterval = setInterval(() => {
        if ((typeof appHidden !== 'undefined' && appHidden) || document.hidden) return;
        const irEl = document.getElementById('irRemoteModal');
        const tmEl = document.getElementById('acTimerModal');
        const irOpen = !!(irEl && irEl.classList.contains('open'));
        const tmOpen = !!(tmEl && tmEl.classList.contains('open'));
        if (!irOpen && !tmOpen) {
          clearInterval(acTimerUiInterval);
          acTimerUiInterval = null;
          return;
        }
        refreshAcTimerBadge();
        if (tmOpen) {
          const eta = document.getElementById('acTimerTargetTime');
          if (eta) {
            const targetTs = Date.now() + acTimerMinutes * 60000;
            eta.textContent = (isTomorrowTimestamp(targetTs) ? '→ Mañana ' : '→ ') + fmtAcClock(targetTs);
          }
          updateAcTimerClockPreview();
        }
      }, 1000);
    }

    function renderAcTimerModal() {
      const isTv = irTimerTarget === 'tv';
      const isClock = irTimerScheduleMode === 'clock';
      const titleEl = document.getElementById('irTimerModalTitle');
      if (titleEl) titleEl.textContent = 'Temporizadores · Aire y TV';
      document.querySelectorAll('#acTimerModal [data-timer-target]').forEach(el => {
        el.classList.toggle('active', el.getAttribute('data-timer-target') === irTimerTarget);
      });
      const offBtn = document.getElementById('irTimerActOffBtn');
      const onBtn = document.getElementById('irTimerActOnBtn');
      if (offBtn) offBtn.textContent = 'Apagar';
      if (onBtn) onBtn.textContent = 'Encender';

      document.querySelectorAll('#acTimerModal [data-timer-act]').forEach(el => {
        el.classList.toggle('active', el.getAttribute('data-timer-act') === acTimerAction);
      });
      document.querySelectorAll('#acTimerModal [data-timer-sched]').forEach(el => {
        el.classList.toggle('active', el.getAttribute('data-timer-sched') === irTimerScheduleMode);
      });

      const durPane = document.getElementById('irTimerDurationPane');
      const clkPane = document.getElementById('irTimerClockPane');
      if (durPane) durPane.style.display = isClock ? 'none' : '';
      if (clkPane) clkPane.style.display = isClock ? '' : 'none';

      document.querySelectorAll('#acTimerModal [data-timer-min]').forEach(el => {
        el.classList.toggle('is-active', Number(el.getAttribute('data-timer-min')) === acTimerMinutes);
      });
      const dur = document.getElementById('acTimerDurLabel');
      const eta = document.getElementById('acTimerTargetTime');
      const confirmBtn = document.getElementById('acTimerConfirmBtn');
      const durTxt = fmtAcTimerDuration(acTimerMinutes);
      const targetTs = Date.now() + acTimerMinutes * 60000;
      if (dur) dur.textContent = durTxt;
      if (eta) eta.textContent = (isTomorrowTimestamp(targetTs) ? '→ Mañana ' : '→ ') + fmtAcClock(targetTs);

      const hVal = document.getElementById('irTimerClockHourVal');
      const mVal = document.getElementById('irTimerClockMinVal');
      if (hVal) hVal.textContent = pad2(irTimerClockHour);
      if (mVal) mVal.textContent = pad2(irTimerClockMin);
      const clkKey = irTimerClockHour + ':' + irTimerClockMin;
      document.querySelectorAll('#acTimerModal [data-timer-clock]').forEach(el => {
        el.classList.toggle('is-active', el.getAttribute('data-timer-clock') === clkKey);
      });
      updateAcTimerClockPreview();

      if (confirmBtn) {
        confirmBtn.classList.toggle('is-off', acTimerAction === 'off');
        const actWord = acTimerAction === 'off' ? 'Apagar ' : 'Encender ';
        const tgtWord = isTv ? 'TV' : 'aire';
        if (isClock) {
          const info = computeClockTriggerAtMs(irTimerClockHour, irTimerClockMin);
          const whenStr = (info.isTomorrow ? 'mañana ' : 'a las ') + pad2(irTimerClockHour) + ':' + pad2(irTimerClockMin);
          confirmBtn.textContent = 'Programar · ' + actWord + tgtWord + ' ' + whenStr;
        } else {
          confirmBtn.textContent = 'Programar · ' + actWord + tgtWord + ' (' + durTxt + ')';
        }
      }
      refreshAcTimerBadge();
    }

    function setIrTimerTarget(target) {
      irTimerTarget = (target === 'tv') ? 'tv' : 'ac';
      renderAcTimerModal();
    }

    function setIrTimerScheduleMode(mode) {
      irTimerScheduleMode = (mode === 'clock') ? 'clock' : 'duration';
      renderAcTimerModal();
    }

    function stepIrTimerClockHour(delta) {
      irTimerClockHour = ((irTimerClockHour + Math.round(Number(delta) || 0)) % 24 + 24) % 24;
      irTimerClockTouched = true;
      renderAcTimerModal();
    }

    function stepIrTimerClockMin(delta) {
      let total = irTimerClockHour * 60 + irTimerClockMin + Math.round(Number(delta) || 0);
      total = ((total % 1440) + 1440) % 1440;
      irTimerClockHour = Math.floor(total / 60);
      irTimerClockMin = total % 60;
      irTimerClockTouched = true;
      renderAcTimerModal();
    }

    function setIrTimerClock(h, m) {
      irTimerClockHour = ((Math.floor(Number(h) || 0) % 24) + 24) % 24;
      irTimerClockMin = ((Math.floor(Number(m) || 0) % 60) + 60) % 60;
      irTimerClockTouched = true;
      renderAcTimerModal();
    }

    function openIrTimerModal(target) {
      const st = readNativeIrTimersState();
      if (target === 'tv') irTimerTarget = 'tv';
      else if (target === 'ac') irTimerTarget = 'ac';
      else irTimerTarget = (st.acCount === 0 && st.tvCount > 0) ? 'tv' : 'ac';
      if (!irTimerClockTouched) initDefaultClockTarget();
      renderAcTimerModal();
      const modal = document.getElementById('acTimerModal');
      if (modal) modal.classList.add('open');
      startAcTimerUiTick();
    }

    function openAcTimerModal() {
      openIrTimerModal('ac');
    }

    function closeAcTimerModal() {
      const modal = document.getElementById('acTimerModal');
      if (modal) modal.classList.remove('open');
    }

    function setAcTimerAction(action) {
      acTimerAction = (action === 'on') ? 'on' : 'off';
      renderAcTimerModal();
    }

    function stepAcTimerMinutes(delta) {
      acTimerMinutes = Math.max(15, Math.min(1440, acTimerMinutes + delta));
      renderAcTimerModal();
    }

    function setAcTimerMinutes(mins) {
      acTimerMinutes = Math.max(15, Math.min(1440, Number(mins) || 60));
      renderAcTimerModal();
    }

    function confirmAcTimer() {
      const isTv = irTimerTarget === 'tv';
      const isClock = irTimerScheduleMode === 'clock';
      if (!IS_NATIVE_APK || !window.MandoNative) {
        showToast('Disponible solo en la App Android (IR)');
        return;
      }
      if (isTv && typeof window.MandoNative.setTvTimer !== 'function' && typeof window.MandoNative.setTvTimerAt !== 'function') {
        showToast('Actualizá la app para timers de TV');
        return;
      }
      if (!isTv && typeof window.MandoNative.setAcTimer !== 'function' && typeof window.MandoNative.setAcTimerAt !== 'function') {
        showToast('Disponible solo en la App Android (IR)');
        return;
      }
      const curState = readNativeIrTimersState();
      if (curState.count >= 10) {
        showToast('Máximo 10 timers simultáneos', 'warn');
        return;
      }
      try {
        let raw;
        if (isClock) {
          const info = computeClockTriggerAtMs(irTimerClockHour, irTimerClockMin);
          if (isTv) {
            raw = (typeof window.MandoNative.setTvTimerAt === 'function')
              ? window.MandoNative.setTvTimerAt(acTimerAction, info.triggerAt)
              : window.MandoNative.setTvTimer(acTimerAction, Math.max(1, info.remainingMin));
          } else {
            raw = (typeof window.MandoNative.setAcTimerAt === 'function')
              ? window.MandoNative.setAcTimerAt(
                  acTimerAction, info.triggerAt,
                  acState.mode, acState.temp, acState.fan,
                  !!acState.swing, !!acState.turbo, !!acState.light, !!acState.xfan
                )
              : window.MandoNative.setAcTimer(
                  acTimerAction, Math.max(1, info.remainingMin),
                  acState.mode, acState.temp, acState.fan,
                  !!acState.swing, !!acState.turbo, !!acState.light, !!acState.xfan
                );
          }
        } else {
          raw = isTv
            ? window.MandoNative.setTvTimer(acTimerAction, acTimerMinutes)
            : window.MandoNative.setAcTimer(
                acTimerAction, acTimerMinutes,
                acState.mode, acState.temp, acState.fan,
                !!acState.swing, !!acState.turbo, !!acState.light, !!acState.xfan
              );
        }
        const res = JSON.parse(raw || '{}');
        if (res && res.ok) {
          nativeVibrate('default', [35]);
          const verb = acTimerAction === 'on' ? 'Encender' : 'Apagar';
          const whenStr = isTomorrowTimestamp(res.triggerAt)
            ? (' mañana ' + fmtAcClock(res.triggerAt))
            : (' a las ' + fmtAcClock(res.triggerAt));
          showToast('Timer: ' + verb + (isTv ? ' TV' : ' aire') + whenStr);
          renderAcTimerModal();
        } else {
          showToast((res && res.message) ? res.message : 'No se pudo programar el timer');
        }
      } catch (e) {
        showToast('Error al programar el temporizador');
      }
    }

    function cancelAcTimerByIdUi(timerId) {
      const id = String(timerId || '').trim();
      if (!id || !IS_NATIVE_APK || !window.MandoNative) return;
      if (typeof window.MandoNative.cancelAcTimerById !== 'function') {
        showToast('Actualizá la app para cancelar individualmente');
        return;
      }
      try {
        const raw = window.MandoNative.cancelAcTimerById(id);
        let res = null;
        try { res = JSON.parse(raw || '{}'); } catch (err) {}
        if (!res || res.ok !== false) {
          nativeVibrate('default', [22]);
          showToast('Timer cancelado');
        } else {
          showToast(res.message || 'No se pudo cancelar el timer');
        }
        renderAcTimerModal();
      } catch (e) {
        showToast('Error al cancelar el timer');
      }
    }

    function cancelAllAcTimersUi() {
      if (!IS_NATIVE_APK || !window.MandoNative) return;
      try {
        if (typeof window.MandoNative.cancelIrTimersByTarget === 'function') {
          window.MandoNative.cancelIrTimersByTarget('all');
        } else if (typeof window.MandoNative.cancelAcTimer === 'function') {
          window.MandoNative.cancelAcTimer();
        } else {
          return;
        }
        nativeVibrate('default', [25]);
        showToast('Todos los timers cancelados');
        renderAcTimerModal();
      } catch (e) {}
    }

    function openIrRemoteModal() {
      acState = loadAcState();
      syncAcStateFromNativeAndRender();
      renderAcRemoteUI();
      refreshAcTimerBadge();
      const modal = document.getElementById('irRemoteModal');
      if (modal) modal.classList.add('open');
      startAcTimerUiTick();
    }

    function closeIrRemoteModal() {
      closeAcCalibrateModal();
      closeAcTimerModal();
      const modal = document.getElementById('irRemoteModal');
      if (modal) modal.classList.remove('open');
      clearInterval(acTimerUiInterval);
      acTimerUiInterval = null;
    }

    (function initHeaderTimerSync() {
      if (typeof document === 'undefined') return;
      refreshAcTimerBadge();
      document.addEventListener('visibilitychange', function () {
        if (!document.hidden) {
          refreshAcTimerBadge();
          syncAcStateFromNativeAndRender();
        }
      });
      if (IS_NATIVE_APK) {
        setInterval(function () {
          if (document.hidden || (typeof appHidden !== 'undefined' && appHidden)) return;
          syncAcStateFromNativeAndRender();
        }, 5000);
      }
    })();

    function pulseIrBtn(btnEl) {
      if (!btnEl) return;
      btnEl.classList.remove('ir-pulse');
      void btnEl.offsetWidth;
      btnEl.classList.add('ir-pulse');
      clearTimeout(btnEl._irPulseTimer);
      btnEl._irPulseTimer = setTimeout(() => btnEl.classList.remove('ir-pulse'), 240);
    }

    function sendIrTvCmd(cmd, btnEl) {
      if (IS_NATIVE_APK && typeof window.MandoNative.sendTvIr === 'function') {
        try {
          const ok = !!window.MandoNative.sendTvIr(cmd);
          if (ok) {
            nativeVibrate('default', [25]);
            pulseIrBtn(btnEl);
            if (cmd === 'toggle') showToast('TV: Encender / Apagar');
            else if (cmd === 'tv_mute') showToast('TV: Silenciar');
            else if (cmd === 'tv_source') showToast('TV: Fuente / HDMI');
          } else {
            showToast('Sin emisor IR disponible en este celular');
          }
        } catch (e) { showToast('No se pudo enviar la señal IR'); }
      } else {
        showToast('Disponible solo en la App Android (IR)');
      }
    }

    let acSendHideTimer = null;

    function hideAcSendBanner() {
      const el = document.getElementById('acSendBanner');
      if (el) {
        el.classList.remove('show', 'is-sending', 'is-ok', 'is-error');
      }
    }

    function cancelAcSendUi(ev) {
      if (ev && typeof ev.stopPropagation === 'function') ev.stopPropagation();
      if (IS_NATIVE_APK && window.MandoNative && typeof window.MandoNative.cancelAcSend === 'function') {
        try { window.MandoNative.cancelAcSend(); } catch (e) {}
      }
      if (acSendHideTimer) {
        clearTimeout(acSendHideTimer);
        acSendHideTimer = null;
      }
      const el = document.getElementById('acSendBanner');
      const txt = document.getElementById('acSendText');
      const btn = document.getElementById('acSendCancelBtn');
      if (el) {
        el.classList.remove('is-sending', 'is-ok', 'is-error');
        el.classList.add('show');
      }
      if (txt) txt.textContent = 'Envío cancelado';
      if (btn) btn.style.display = 'none';
      acSendHideTimer = setTimeout(hideAcSendBanner, 1300);
    }

    window.__onAcSendState = function (state, attempt, maxAttempts, label, powerOn) {
      if (acSendHideTimer) {
        clearTimeout(acSendHideTimer);
        acSendHideTimer = null;
      }
      const el = document.getElementById('acSendBanner');
      const txt = document.getElementById('acSendText');
      const btn = document.getElementById('acSendCancelBtn');
      const lbl = label || (powerOn ? 'Encender aire' : 'Apagar aire');
      const maxA = Number(maxAttempts) || 4;
      const att = Number(attempt) || 1;

      if (state === 'sending') {
        if (el) {
          el.classList.remove('is-ok', 'is-error');
          el.classList.add('show', 'is-sending');
        }
        if (txt) {
          txt.textContent = att <= 1
            ? (lbl + ' · Escuchando pitido (1/' + maxA + ')')
            : ('Sin pitido · Reintentando (' + att + '/' + maxA + ')');
        }
        if (btn) btn.style.display = '';
        return;
      }

      syncAcStateFromNativeAndRender();
      if (state === 'confirmed') {
        if (typeof renderHeaderAcStatus === 'function') renderHeaderAcStatus(acState);
        if (el) {
          el.classList.remove('is-sending', 'is-error');
          el.classList.add('show', 'is-ok');
        }
        if (txt) txt.textContent = lbl + ' · Confirmado ✓';
        if (btn) btn.style.display = 'none';
        acSendHideTimer = setTimeout(hideAcSendBanner, 1800);
        return;
      }

      if (state === 'sent_no_mic') {
        hideAcSendBanner();
        showToast(lbl + ' (mic ocupado)');
        return;
      }

      if (state === 'failed') {
        if (el) {
          el.classList.remove('is-sending', 'is-ok');
          el.classList.add('show', 'is-error');
        }
        if (txt) txt.textContent = 'Sin pitido tras ' + maxA + ' intentos';
        if (btn) btn.style.display = 'none';
        acSendHideTimer = setTimeout(hideAcSendBanner, 3200);
        return;
      }

      if (state === 'cancelled') {
        if (el) {
          el.classList.remove('is-sending', 'is-ok', 'is-error');
          el.classList.add('show');
        }
        if (txt) txt.textContent = 'Envío cancelado';
        if (btn) btn.style.display = 'none';
        acSendHideTimer = setTimeout(hideAcSendBanner, 1300);
      }
    };

    function transmitAcState(powerOn, btnEl, toastText) {
      if (IS_NATIVE_APK && window.MandoNative && typeof window.MandoNative.sendAcGreeConfirmed === 'function') {
        try {
          const ok = !!window.MandoNative.sendAcGreeConfirmed(
            !!powerOn, acState.mode, acState.temp, acState.fan,
            !!acState.swing, !!acState.turbo, !!acState.sleep, !!acState.light, !!acState.xfan,
            toastText || (powerOn ? 'Encender aire' : 'Apagar aire')
          );
          if (ok) {
            nativeVibrate('default', [22]);
            pulseIrBtn(btnEl);
          } else {
            showToast('Sin emisor IR disponible en este celular');
          }
        } catch (e) { showToast('No se pudo enviar la señal IR del aire'); }
        return;
      }
      if (IS_NATIVE_APK && typeof window.MandoNative.sendAcGreeFull === 'function') {
        try {
          const ok = !!window.MandoNative.sendAcGreeFull(
            !!powerOn, acState.mode, acState.temp, acState.fan,
            !!acState.swing, !!acState.turbo, !!acState.sleep, !!acState.light, !!acState.xfan
          );
          if (ok) {
            acState.power = !!powerOn;
            saveAcState();
            if (typeof renderHeaderAcStatus === 'function') renderHeaderAcStatus(acState);
            nativeVibrate('default', [30]);
            pulseIrBtn(btnEl);
            if (toastText) showToast(toastText);
          } else {
            showToast('Sin emisor IR disponible en este celular');
          }
        } catch (e) { showToast('No se pudo enviar la señal IR del aire'); }
      } else {
        showToast('Disponible solo en la App Android (IR)');
      }
    }

    function sendIrAcPower(powerOn, btnEl) {
      transmitAcState(
        powerOn,
        btnEl,
        powerOn ? ('Aire ON · ' + (AC_MODE_NAMES[acState.mode] || 'Frío') + ' ' + acState.temp + '°C') : 'Aire: Apagar'
      );
    }

    function stepIrAcTemp(delta, btnEl) {
      const next = Math.max(16, Math.min(30, acState.temp + delta));
      acState.temp = next;
      saveAcState();
      renderAcRemoteUI();
      transmitAcState(true, btnEl, '');
    }

    function setIrAcMode(mode, btnEl) {
      acState.mode = mode;
      if (mode !== 1 && mode !== 4) acState.turbo = false;
      saveAcState();
      renderAcRemoteUI();
      transmitAcState(true, btnEl, 'Aire: ' + (AC_MODE_NAMES[mode] || 'Frío') + ' ' + acState.temp + '°C');
    }

    function setIrAcFan(fan, btnEl) {
      acState.fan = fan;
      acState.turbo = false;
      saveAcState();
      renderAcRemoteUI();
      transmitAcState(true, btnEl, 'Aire Fan: ' + (AC_FAN_NAMES[fan] || 'Auto'));
    }

    function toggleIrAcFlag(flag, btnEl) {
      const next = !acState[flag];
      acState[flag] = next;
      if (flag === 'turbo' && next && acState.mode !== 1 && acState.mode !== 4) {
        acState.mode = 1;
      }
      saveAcState();
      renderAcRemoteUI();
      const labels = { swing: 'Swing', turbo: 'Turbo', sleep: 'Sleep', light: 'Luz' };
      transmitAcState(true, btnEl, 'Aire ' + (labels[flag] || flag) + ': ' + (next ? 'ON' : 'OFF'));
    }

    const AC_CAL_INTERVAL_MS = 1200;
    const AC_CAL_MAX_MS = 45000;
    let acCalActive = false;
    let acCalTimer = null;
    let acCalCountdownTimer = null;
    let acCalCount = 0;
    let acCalEndsAt = 0;
    let acCalPowerOn = false;

    function triggerAcCalRadarPulse() {
      const radar = document.getElementById('acCalRadar');
      if (!radar) return;
      radar.classList.remove('is-pulsing');
      void radar.offsetWidth;
      radar.classList.add('is-pulsing');
      clearTimeout(radar._calPulseTimer);
      radar._calPulseTimer = setTimeout(function () {
        radar.classList.remove('is-pulsing');
      }, 760);
    }

    function renderAcCalibrateUI() {
      const btnMini = document.getElementById('acCalibrateBtn');
      const radar = document.getElementById('acCalRadar');
      const titleEl = document.getElementById('acCalStatusTitle');
      const subEl = document.getElementById('acCalStatusSub');
      const toggleBtn = document.getElementById('acCalToggleBtn');

      if (btnMini) btnMini.classList.toggle('is-running', acCalActive);
      if (radar) radar.classList.toggle('is-running', acCalActive);
      if (toggleBtn) {
        toggleBtn.classList.toggle('is-running', acCalActive);
        toggleBtn.textContent = acCalActive ? 'Detener · Listo' : 'Iniciar';
      }
      document.querySelectorAll('#acCalibrateModal [data-cal-power]').forEach(function (el) {
        const isOn = el.getAttribute('data-cal-power') === 'on';
        el.classList.toggle('active', isOn === !!acCalPowerOn);
      });

      if (acCalActive) {
        const remSec = Math.max(0, Math.ceil((acCalEndsAt - Date.now()) / 1000));
        if (titleEl) titleEl.textContent = 'Enviando señal #' + acCalCount;
        if (subEl) subEl.textContent = 'Mové el celular hasta oír el pitido · ' + fmtAcTimerCountdown(remSec);
      } else {
        if (titleEl) titleEl.textContent = acCalCount > 0 ? ('Detenido (' + acCalCount + ' pulsos)') : 'Listo para calibrar';
        if (subEl) subEl.textContent = 'Elegí cómo está el aire ahora para no prenderlo ni apagarlo';
      }
    }

    function transmitAcNeutralPing(keepPowerOn, btnEl, silentToast) {
      if (!IS_NATIVE_APK || !window.MandoNative) {
        showToast('Disponible solo en la App Android (IR)');
        return false;
      }
      try {
        let ok = false;
        if (typeof window.MandoNative.sendAcGreePing === 'function') {
          ok = !!window.MandoNative.sendAcGreePing(!!keepPowerOn);
        } else if (typeof window.MandoNative.sendAcGreeFull === 'function') {
          ok = !!window.MandoNative.sendAcGreeFull(
            !!keepPowerOn, acState.mode, acState.temp, acState.fan,
            !!acState.swing, !!acState.turbo, !!acState.sleep, !!acState.light, !!acState.xfan
          );
        } else {
          showToast('Actualizá la app para usar prueba IR');
          return false;
        }
        if (ok) {
          nativeVibrate('default', [18]);
          pulseIrBtn(btnEl);
          if (!silentToast) {
            showToast(keepPowerOn ? 'Señal de prueba IR · Aire encendido' : 'Señal de prueba IR · Aire apagado');
          }
          return true;
        }
        showToast('Sin emisor IR disponible en este celular');
        return false;
      } catch (e) {
        showToast('No se pudo enviar la señal IR de prueba');
        return false;
      }
    }

    function sendIrAcPing(btnEl, overridePower) {
      const targetPower = (typeof overridePower === 'boolean') ? overridePower : !!acState.power;
      const ok = transmitAcNeutralPing(targetPower, btnEl, false);
      if (ok) {
        const calModal = document.getElementById('acCalibrateModal');
        if (calModal && calModal.classList.contains('open')) {
          triggerAcCalRadarPulse();
        }
      }
      return ok;
    }

    function setAcCalPower(isOn) {
      acCalPowerOn = !!isOn;
      renderAcCalibrateUI();
    }

    function stopAcCalibrateLoop(quiet) {
      if (acCalTimer) {
        clearInterval(acCalTimer);
        acCalTimer = null;
      }
      if (acCalCountdownTimer) {
        clearInterval(acCalCountdownTimer);
        acCalCountdownTimer = null;
      }
      const wasActive = acCalActive;
      acCalActive = false;
      renderAcCalibrateUI();
      if (wasActive && !quiet) {
        showToast('Calibración detenida');
      }
    }

    function emitAcCalibrateStep() {
      if (!acCalActive) return;
      if (Date.now() >= acCalEndsAt) {
        stopAcCalibrateLoop(true);
        showToast('Calibración finalizada');
        return;
      }
      acCalCount++;
      const ok = transmitAcNeutralPing(acCalPowerOn, null, true);
      if (!ok) {
        stopAcCalibrateLoop(true);
        return;
      }
      triggerAcCalRadarPulse();
      renderAcCalibrateUI();
    }

    function startAcCalibrateLoop() {
      stopAcCalibrateLoop(true);
      acCalActive = true;
      acCalCount = 0;
      acCalEndsAt = Date.now() + AC_CAL_MAX_MS;
      renderAcCalibrateUI();
      emitAcCalibrateStep();
      if (!acCalActive) return;
      acCalTimer = setInterval(emitAcCalibrateStep, AC_CAL_INTERVAL_MS);
      acCalCountdownTimer = setInterval(function () {
        if (!acCalActive) return;
        if (Date.now() >= acCalEndsAt) {
          stopAcCalibrateLoop(true);
          showToast('Calibración finalizada');
          return;
        }
        renderAcCalibrateUI();
      }, 250);
    }

    function toggleAcCalibrateLoop() {
      if (acCalActive) stopAcCalibrateLoop(false);
      else startAcCalibrateLoop();
    }

    function openAcCalibrateModal() {
      acCalPowerOn = !!acState.power;
      acCalCount = 0;
      const modal = document.getElementById('acCalibrateModal');
      if (modal) modal.classList.add('open');
      startAcCalibrateLoop();
    }

    function closeAcCalibrateModal() {
      stopAcCalibrateLoop(true);
      const modal = document.getElementById('acCalibrateModal');
      if (modal) modal.classList.remove('open');
    }

    if (typeof document !== 'undefined') {
      document.addEventListener('visibilitychange', function () {
        if (document.hidden && acCalActive) {
          stopAcCalibrateLoop(true);
        }
      });
    }

    async function handlePhoneDeckAction(key, btnEl) {
      if (btnEl) flashBtn(btnEl);
      if (key === 'phone_tv_power') {
        openIrRemoteModal();
        return;
      }
      if (key === 'phone_flashlight') {
        if (IS_NATIVE_APK && typeof window.MandoNative.toggleFlashlight === 'function') {
          try {
            const on = !!window.MandoNative.toggleFlashlight();
            if (btnEl) btnEl.classList.toggle('is-open', on);
            showToast(on ? 'Linterna encendida' : 'Linterna apagada');
          } catch (e) { showToast('No se pudo controlar la linterna'); }
        } else {
          showToast('Disponible solo en la App Android');
        }
        return;
      }
      if (key === 'phone_bright') {
        const steps = [0.15, 0.5, 1.0, -1];
        let nextIdx = 0;
        for (let i = 0; i < steps.length; i++) {
          if ((steps[i] < 0 && userBrightnessPref < 0) || (steps[i] >= 0 && Math.abs(userBrightnessPref - steps[i]) < 0.05)) {
            nextIdx = (i + 1) % steps.length;
            break;
          }
        }
        setHardwareBrightness(steps[nextIdx]);
        return;
      }
      if (key === 'phone_dim') {
        toggleOledDim();
        if (btnEl) btnEl.classList.toggle('is-open', oledDimOn);
        return;
      }
      if (key === 'phone_eco') {
        toggleEcoMode();
        if (btnEl) btnEl.classList.toggle('is-open', ecoModeOn);
        return;
      }
      if (key === 'phone_usbtether') {
        if (pcOfflineMode) {
          showToast('Conectá la PC por USB para cambiar USB Internet');
          return;
        }
        try {
          const res = await apiFetch('/api/action?id=phone_usbtether', { method: 'POST' });
          const d = await res.json();
          if (d && d.ok) {
            if (btnEl && typeof d.active === 'boolean') btnEl.classList.toggle('is-open', d.active);
            if (typeof renderUsbTetherIndicator === 'function' && typeof d.active === 'boolean') renderUsbTetherIndicator(d.active);
            if (d.message) showToast(d.message);
            setTimeout(() => { if (typeof schedulePoll === 'function') schedulePoll(true); }, 2500);
            setTimeout(() => { if (typeof schedulePoll === 'function') schedulePoll(true); }, 4500);
          } else {
            showToast((d && d.message) ? d.message : 'Sin conexión con PC/ADB');
          }
        } catch (e) {
          showToast('Cambiando USB Internet...');
          setTimeout(() => { if (typeof schedulePoll === 'function') schedulePoll(true); }, 2500);
          setTimeout(() => { if (typeof schedulePoll === 'function') schedulePoll(true); }, 4500);
        }
        return;
      }
      if (key === 'phone_screenoff') {
        if (IS_NATIVE_APK && pcOfflineMode) {
          if (typeof window.MandoNative.enterStandbySleep === 'function') {
            try { window.MandoNative.enterStandbySleep(); } catch (e) {}
          }
          window.__onStandbyBlackout(true);
          return;
        }
        runAction('phone_screenoff');
        return;
      }
      runAction(key);
    }

    const BUILTIN_NATIVE_ICON_IDS = new Set(['stremio', 'ytmusic', 'discord', 'taskmgr', 'explorer', 'calc', 'notepad', 'whatsapp', 'preset_whatsapp']);
    const DECK_BUTTONS_CACHE_KEY = 'mando_deck_buttons_v1';
    let lastCustomIconsSig = '';

    function ensureBuiltinNativeIcon(el, key) {
      if (!el || !BUILTIN_NATIVE_ICON_IDS.has(key)) return;
      const existingImg = el.querySelector('img.sd-builtin-icon');
      const svg = el.querySelector('svg');
      const cached = (typeof getCachedIconDataUrl === 'function') ? getCachedIconDataUrl(key) : '';
      if (existingImg) {
        if (cached && existingImg.getAttribute('src') !== cached) {
          if (typeof applyButtonIconImgState === 'function') {
            applyButtonIconImgState(existingImg, cached);
          } else {
            existingImg.dataset.iconMode = 'cache';
            existingImg.src = cached;
            existingImg.style.display = '';
            if (svg) svg.style.display = 'none';
          }
        } else if (existingImg.complete && existingImg.naturalWidth > 0) {
          existingImg.style.display = '';
          if (svg) svg.style.display = 'none';
        }
        return;
      }
      const img = document.createElement('img');
      img.className = 'sd-app-icon sd-builtin-icon';
      img.setAttribute('data-icon-id', key);
      img.alt = '';
      if (cached) {
        img.dataset.iconMode = 'cache';
        img.src = cached;
        img.style.display = '';
        if (svg) svg.style.display = 'none';
      } else {
        img.style.display = 'none';
        if (svg) svg.style.display = '';
      }
      img.onload = function () {
        img.style.display = '';
        if (svg) svg.style.display = 'none';
      };
      img.onerror = function () {
        if (typeof handleButtonIconError === 'function') {
          handleButtonIconError(img);
          return;
        }
        img.style.display = 'none';
        if (svg) svg.style.display = '';
      };
      el.insertBefore(img, svg || el.firstChild);
    }

    function applyButtonColor(el, hex) {
      const m = /^#?([0-9a-f]{6})$/i.exec(String(hex || '').trim());
      if (!m) return;
      const cleanHex = '#' + m[1].toUpperCase();
      const n = parseInt(m[1], 16);
      const r = (n >> 16) & 255, g = (n >> 8) & 255, b = n & 255;
      const lr = Math.round(r + (225 - r) * 0.35), lg = Math.round(g + (229 - g) * 0.35), lb = Math.round(b + (235 - b) * 0.35);
      el.classList.add('has-color');
      el.style.setProperty('--bc', cleanHex);
      el.style.setProperty('--bc-border', `rgba(${r}, ${g}, ${b}, 0.24)`);
      el.style.setProperty('--bc-text', `rgb(${lr}, ${lg}, ${lb})`);
      el.style.setProperty('--bc-bg', `rgba(${r}, ${g}, ${b}, 0.08)`);
      el.style.setProperty('--bc-glow', `rgba(${r}, ${g}, ${b}, 0.10)`);
    }

    function buildCachedAppIconHtml(iconId, extraClass, fallbackSvg) {
      const safeId = escMd(iconId);
      const cached = (typeof getCachedIconDataUrl === 'function') ? getCachedIconDataUrl(iconId) : '';
      const cls = extraClass ? ('sd-app-icon ' + extraClass) : 'sd-app-icon';
      const onLoadJs = "this.style.display=''; const n=this.nextElementSibling; if(n && n.tagName && n.tagName.toLowerCase()==='svg') n.style.display='none';";
      const onErrJs = "if(typeof handleButtonIconError==='function'){handleButtonIconError(this);}else{this.style.display='none'; const n=this.nextElementSibling; if(n && n.tagName && n.tagName.toLowerCase()==='svg') n.style.display='';}";
      if (cached) {
        const hiddenSvg = fallbackSvg.replace('<svg ', '<svg style="display:none;" ');
        return `<img class="${cls}" data-icon-id="${safeId}" data-icon-mode="cache" src="${cached}" alt="" onload="${onLoadJs}" onerror="${onErrJs}" />${hiddenSvg}`;
      }
      return `<img class="${cls}" data-icon-id="${safeId}" alt="" style="display:none;" onload="${onLoadJs}" onerror="${onErrJs}" />${fallbackSvg}`;
    }

    function buildCustomButtonIconHtml(btn) {
      const rawIcon = String(btn.icon || '').trim().replace(/^["']+|["']+$/g, '');
      const iconKey = String(rawIcon || btn.id || '').trim().toLowerCase();
      const kindLc = String(btn.kind || '').toLowerCase();
      if (BUILTIN_NATIVE_ICON_IDS.has(iconKey)) {
        const fallbackSvg = PRESET_ICON_SVGS[iconKey] || (iconKey === 'preset_whatsapp' ? PRESET_ICON_SVGS.whatsapp : APP_FALLBACK_SVG);
        return buildCachedAppIconHtml(iconKey, 'sd-builtin-icon', fallbackSvg);
      }
      if (PRESET_ICON_SVGS[iconKey]) return PRESET_ICON_SVGS[iconKey];
      if (rawIcon && (/^[a-z]:[\\/]/i.test(rawIcon) || /\.(exe|ico|png|dll|lnk)$/i.test(rawIcon))) {
        const fallbackSvg = (kindLc === 'macro') ? PRESET_ICON_SVGS.macro : APP_FALLBACK_SVG;
        return buildCachedAppIconHtml(btn.id, '', fallbackSvg);
      }
      if (rawIcon && rawIcon.length <= 4) {
        return `<span style="font-size:clamp(18px,5.2vh,24px); line-height:1; color:inherit;">${escMd(rawIcon)}</span>`;
      }
      if (kindLc === 'macro') return PRESET_ICON_SVGS.macro;
      if (kindLc === 'app') {
        return buildCachedAppIconHtml(btn.id, '', APP_FALLBACK_SVG);
      }
      if (btn.kind === 'url') {
        return '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="10"/><line x1="2" y1="12" x2="22" y2="12"/><path d="M12 2a15.3 15.3 0 0 1 4 10 15.3 15.3 0 0 1-4 10 15.3 15.3 0 0 1-4-10 15.3 15.3 0 0 1 4-10z"/></svg>';
      }
      return '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="3" width="18" height="18" rx="3"/><line x1="3" y1="9" x2="21" y2="9"/><line x1="9" y1="21" x2="9" y2="9"/></svg>';
    }

    function applyCustomButtons(buttons, fromLocalCache) {
      if (!Array.isArray(buttons) || !buttons.length) return;
      lastCustomButtonsList = buttons;
      if (!fromLocalCache) {
        try { localStorage.setItem(DECK_BUTTONS_CACHE_KEY, JSON.stringify(buttons)); } catch (e) {}
      }
      const container = document.getElementById('deckButtons');
      if (!container) return;
      const iconSig = buttons.map(b => [b.id, b.kind, b.target, b.icon || ''].join(':')).join('|');
      const iconsChanged = !fromLocalCache && !!lastCustomIconsSig && iconSig !== lastCustomIconsSig;
      if (!fromLocalCache) lastCustomIconsSig = iconSig;
      const isCollapsed = (typeof playerCollapsed !== 'undefined' && !!playerCollapsed);
      const sig = buttons.map(b => [b.id, b.label, b.kind, b.target, b.enabled ? 1 : 0, b.icon || '', b.monitor || '', b.color || '', b.collapsedOnly ? 1 : 0].join(':')).join('|') + '#' + (isCollapsed ? 'C' : 'E');
      if (sig === lastCustomButtonsSig) {
        if (iconsChanged && typeof syncSwgohIconSrc === 'function') syncSwgohIconSrc(true);
        return;
      }
      lastCustomButtonsSig = sig;

      const enabledList = buttons.filter(b => b && b.id && b.enabled !== false);
      const visibleList = enabledList.filter(b => isCollapsed || !b.collapsedOnly);
      const frag = document.createDocumentFragment();
      visibleList.forEach(b => {
        const key = String(b.id);
        const kind = String(b.kind || '').toLowerCase();
        if (builtinDeckNodes[key] && kind !== 'free') {
          const el = builtinDeckNodes[key];
          if (key === 'games' || key === 'steam') el.onclick = () => openGamesModal();
          else if (key === 'discord') el.onclick = () => openDiscordModal();
          else if (key === 'audiohub') el.onclick = function () { flashBtn(this); openAudioHubModal(); };
          else if (key === 'power') el.onclick = () => openPowerModal();
          else if (key === 'screenshot') el.onclick = function () { flashBtn(this); runAction('screenshot'); };
          else el.onclick = () => runAction(key);

          const labelSpan = (key === 'mutemic') ? null : el.querySelector('span');
          if (labelSpan && b.label) labelSpan.textContent = b.label;
          ensureBuiltinNativeIcon(el, key);
          if (b.color) applyButtonColor(el, b.color);
          else clearButtonColor(el);
          frag.appendChild(el);
        } else {
          const btnEl = document.createElement('button');
          const isFree = (kind === 'free' || key === 'free_1' || key === 'free_2' || key.startsWith('free_'));
          btnEl.className = 'sd-btn ' + (isFree ? 'sd-free' : 'sd-custom');
          btnEl.id = 'btn-' + key;
          btnEl.innerHTML = (isFree ? PRESET_ICON_SVGS.free : buildCustomButtonIconHtml(b)) + `<span>${escMd(b.label || (isFree ? 'Libre' : key))}</span>`;
          if (!isFree && b.color) applyButtonColor(btnEl, b.color);
          if (isFree) {
            btnEl.onclick = function () { showToast('Botón libre · Configuralo desde la PC (Personalización → Botonera)'); };
          } else if (key === 'discordvoice') {
            btnEl.onclick = function () { flashBtn(this); openDiscordModal(); };
          } else if (key === 'pip') {
            btnEl.onclick = function () { flashBtn(this); goPage(3); };
          } else if (key === 'bluetooth') {
            btnEl.onclick = function () { flashBtn(this); openBluetoothModal(); };
          } else if (key.startsWith('phone_')) {
            btnEl.onclick = function () { handlePhoneDeckAction(key, btnEl); };
            if (key === 'phone_bright' && typeof bindLongPress === 'function') {
              bindLongPress(btnEl, {
                key: 'phoneBrightCurve',
                duration: 480,
                moveThreshold: 12,
                suppressClick: true,
                useCaptureClick: true,
                stopImmediate: true,
                onLongPress: function () {
                  nativeVibrate('special_kickoff', [35]);
                  openPowerModal();
                }
              });
            }
            if (key === 'phone_dim') btnEl.classList.toggle('is-open', oledDimOn);
            else if (key === 'phone_eco') btnEl.classList.toggle('is-open', ecoModeOn);
            else if (key === 'phone_flashlight' && IS_NATIVE_APK && typeof window.MandoNative.isFlashlightOn === 'function') {
              try { btnEl.classList.toggle('is-open', !!window.MandoNative.isFlashlightOn()); } catch (e) {}
            }
          } else {
            btnEl.onclick = function () { flashBtn(this); runAction(key); };
          }
          frag.appendChild(btnEl);
        }
      });

      container.innerHTML = '';
      container.appendChild(frag);
      const vmBtn = document.getElementById('btn-volmute');
      if (vmBtn) vmBtn.classList.toggle('active-mute', !!(typeof lastStatsData !== 'undefined' && lastStatsData && lastStatsData.audio && lastStatsData.audio.muted));
      syncBrightDeckLabel();
      lastGamesBtnRenderSig = '';
      syncGamesButtonIcon(lastGamesBtnRunningList, lastGamesBtnFallbackPlat);
      // Adjust grid cleanly for expanded (4 cols) vs collapsed rail (6 cols)
      container.style.gridTemplateColumns = '';
      const cols = isCollapsed ? 6 : 4;
      const rows = Math.max(3, Math.ceil(visibleList.length / cols));
      container.style.gridTemplateRows = `repeat(${rows}, 1fr)`;
      bindDiscordLongPress();
      if (typeof syncSwgohIconSrc === 'function') {
        syncSwgohIconSrc(iconsChanged);
      }
      if (lastStatsData && currentPageIdx === 1) renderPage1Stats(lastStatsData);
    }

    (function bootCachedDeckButtons() {
      try {
        const raw = localStorage.getItem(DECK_BUTTONS_CACHE_KEY);
        if (raw) {
          const parsed = JSON.parse(raw);
          if (Array.isArray(parsed) && parsed.length) {
            applyCustomButtons(parsed, true);
            return;
          }
        }
      } catch (e) {}
      Object.keys(builtinDeckNodes).forEach(function (key) {
        ensureBuiltinNativeIcon(builtinDeckNodes[key], key);
      });
      if (typeof syncSwgohIconSrc === 'function') syncSwgohIconSrc(false);
    })();

    // ==================== FEATURE #5: HOLD-TO-CONFIRM POWER ACTIONS ====================
    (function initPowerHoldButtons() {
      const HOLD_MS = 1200;
      const btns = document.querySelectorAll('#powerModal .pwr-opt.hold-required');
      btns.forEach(btn => {
        const fill = btn.querySelector('.hold-fill');
        const titleEl = btn.querySelector('.hold-title');
        const subEl = btn.querySelector('.hold-sub');
        const origTitle = btn.getAttribute('data-power-label') || (titleEl ? titleEl.textContent : '');
        const actionId = btn.getAttribute('data-power-action');
        let rafId = null;
        let startTs = 0;
        let holding = false;

        const cancelHold = () => {
          holding = false;
          if (rafId) { cancelAnimationFrame(rafId); rafId = null; }
          btn.classList.remove('is-holding');
          if (fill) fill.style.width = '0%';
          if (titleEl) titleEl.textContent = origTitle;
          if (subEl) subEl.textContent = 'Mantené 1.2s';
        };

        const tick = (now) => {
          if (!holding) return;
          const pct = Math.min(1, (now - startTs) / HOLD_MS);
          if (fill) fill.style.width = (pct * 100).toFixed(1) + '%';
          if (pct >= 1) {
            cancelHold();
            nativeVibrate('low20', [90, 40, 120]);
            if (actionId) execPower(actionId);
            return;
          }
          rafId = requestAnimationFrame(tick);
        };

        btn.addEventListener('pointerdown', (e) => {
          if (e.button !== undefined && e.button !== 0) return;
          e.preventDefault();
          holding = true;
          startTs = performance.now();
          btn.classList.add('is-holding');
          if (titleEl) titleEl.textContent = 'Mantené presionado...';
          if (subEl) subEl.textContent = 'Soltá para cancelar';
          rafId = requestAnimationFrame(tick);
        });
        btn.addEventListener('pointerup', cancelHold);
        btn.addEventListener('pointerleave', cancelHold);
        btn.addEventListener('pointercancel', cancelHold);
        btn.addEventListener('contextmenu', (e) => e.preventDefault());
      });
    })();

    // ==================== FEATURE #6: DISCORD AVANZADO (HUB) ====================
    let lastDiscordData = null;
    let dcIpcDragging = false;
    let dcIpcDragTimer = null;
    let dcUserDraggingId = null;
    let dcUserDragTimer = null;
    let dcInputVolTimer = null;
    let dcOutputVolTimer = null;
    const dcUserVolTimers = {};

    (function bindDiscordIpcSliders() {
      const outS = document.getElementById('dcOutputVolSlider');
      const outP = document.getElementById('dcOutputVolPct');
      const inS = document.getElementById('dcInputVolSlider');
      const inP = document.getElementById('dcInputVolPct');
      const startDrag = () => { dcIpcDragging = true; clearTimeout(dcIpcDragTimer); };
      const endDrag = () => { clearTimeout(dcIpcDragTimer); dcIpcDragTimer = setTimeout(() => { dcIpcDragging = false; }, 1100); };
      if (outS) {
        outS.addEventListener('pointerdown', startDrag);
        outS.addEventListener('pointerup', endDrag);
        outS.addEventListener('pointercancel', endDrag);
        outS.addEventListener('input', () => {
          startDrag();
          const v = Math.max(0, Math.min(200, parseInt(outS.value, 10) || 0));
          if (outP) outP.textContent = v + '%';
          clearTimeout(dcOutputVolTimer);
          dcOutputVolTimer = setTimeout(() => {
            apiFetch('/api/discord/action?cmd=outputvol&level=' + v, { method: 'POST' }).catch(() => {});
          }, 70);
        });
      }
      if (inS) {
        inS.addEventListener('pointerdown', startDrag);
        inS.addEventListener('pointerup', endDrag);
        inS.addEventListener('pointercancel', endDrag);
        inS.addEventListener('input', () => {
          startDrag();
          const v = Math.max(0, Math.min(100, parseInt(inS.value, 10) || 0));
          if (inP) inP.textContent = v + '%';
          clearTimeout(dcInputVolTimer);
          dcInputVolTimer = setTimeout(() => {
            apiFetch('/api/discord/action?cmd=inputvol&level=' + v, { method: 'POST' }).catch(() => {});
          }, 70);
        });
      }
    })();

    function updateDiscordVoiceUI(dc) {
      if (dc) lastDiscordData = dc;
      const bar = document.getElementById('discordVoiceBar');
      const chEl = document.getElementById('dvChanName');
      const cntEl = document.getElementById('dvCount');
      const hasChannel = !!(dc && dc.channelName);
      if (bar) bar.classList.toggle('show', hasChannel);
      if (hasChannel) {
        const parts = Array.isArray(dc.participants) ? dc.participants : [];
        if (chEl) chEl.textContent = dc.channelName;
        if (cntEl) cntEl.textContent = String(parts.length) + (parts.length === 1 ? ' usuario' : ' usuarios');
      }
      const modal = document.getElementById('discordModal');
      if (modal && modal.classList.contains('open')) renderDiscordModal(dc || lastDiscordData);
    }

    function sendUserVoice(uid, volume, mute) {
      clearTimeout(dcUserVolTimers[uid]);
      dcUserVolTimers[uid] = setTimeout(() => {
        apiFetch('/api/discord/action?cmd=uservoice&uid=' + encodeURIComponent(uid) + '&volume=' + volume + '&mute=' + (mute ? '1' : '0'), { method: 'POST' }).catch(() => {});
      }, 75);
    }

    function toggleDiscordAudioDrawer() {
      const drawer = document.getElementById('dcAudioDrawer');
      const btn = document.getElementById('dcAudioToggleBtn');
      if (!drawer) return;
      const open = drawer.style.display === 'none' || !drawer.style.display;
      drawer.style.display = open ? 'flex' : 'none';
      if (btn) {
        btn.classList.toggle('active', open);
        btn.textContent = open ? 'Audio IPC ▴' : 'Audio IPC ▾';
      }
    }

    let dcLastParticipantsKey = '';
    let dcLastFreqKey = '';

    function renderDiscordFrequentChannels(dc) {
      const strip = document.getElementById('dcFrequentStrip');
      if (!strip) return;
      const chans = (dc && Array.isArray(dc.frequentChannels)) ? dc.frequentChannels : [];
      if (!chans.length) {
        strip.style.display = 'none';
        dcLastFreqKey = '';
        return;
      }
      const activeId = String((dc && dc.channelId) || '');
      const key = chans.map(c => c.id + ':' + c.name + ':' + (c.guildName || '')).join('|') + '#' + activeId;
      strip.style.display = 'flex';
      if (key === dcLastFreqKey) return;
      dcLastFreqKey = key;
      strip.innerHTML = '';
      chans.forEach(c => {
        const chip = document.createElement('button');
        chip.className = 'dc-freq-chip' + (String(c.id) === activeId ? ' active' : '');
        const chSpan = document.createElement('span');
        chSpan.className = 'dc-freq-ch';
        chSpan.textContent = c.name || c.id;
        chip.appendChild(chSpan);
        if (c.guildName) {
          const gSpan = document.createElement('span');
          gSpan.className = 'dc-freq-guild';
          gSpan.textContent = c.guildName;
          chip.appendChild(gSpan);
        }
        chip.onclick = () => joinDiscordChannel(c.id);
        strip.appendChild(chip);
      });
    }

    async function joinDiscordChannel(cid) {
      try {
        const res = await apiFetch('/api/discord/action?cmd=join&cid=' + encodeURIComponent(cid), { method: 'POST' });
        const d = await res.json();
        showToast(d.message || (d.ok ? 'Uniéndote al canal...' : 'No se pudo unir al canal'));
        setTimeout(refreshDiscordDetails, 450);
      } catch (e) {
        showToast('Error al unirse al canal');
      }
    }

    function renderDiscordModal(dc) {
      const chTitle = document.getElementById('dcChannelTitle');
      const pill = document.getElementById('dcStatusPill');
      const toggleAppBtn = document.getElementById('dcToggleAppBtn');
      const muteBtn = document.getElementById('dcMuteBtn');
      const deafBtn = document.getElementById('dcDeafBtn');
      const leaveBtn = document.getElementById('dcLeaveBtn');
      const noiseBtn = document.getElementById('dcNoiseBtn');
      const partCount = document.getElementById('dcPartCount');
      const list = document.getElementById('dcParticipants');
      if (!chTitle || !list) return;

      const isOpen = !!(lastStatsData && lastStatsData.apps && lastStatsData.apps.discord);
      if (toggleAppBtn) {
        toggleAppBtn.textContent = isOpen ? 'Minimizar' : 'Abrir';
        toggleAppBtn.classList.toggle('is-open', isOpen);
      }

      const connected = !!(dc && dc.connected);
      const inVoice = !!(dc && dc.channelName);
      if (pill) {
        pill.className = 'dc-status-pill' + (inVoice ? ' voice' : (connected ? ' connected' : ''));
        pill.textContent = inVoice ? 'EN VOZ' : (connected ? 'CONECTADO' : 'SOLO ATAJOS');
      }
      if (muteBtn) {
        muteBtn.classList.toggle('active', !!(dc && dc.muted));
        muteBtn.textContent = (dc && dc.muted) ? 'Mic silenciado' : 'Silenciar mic';
      }
      if (deafBtn) {
        deafBtn.classList.toggle('active', !!(dc && dc.deafened));
        deafBtn.textContent = (dc && dc.deafened) ? 'Ensordecido' : 'Ensordecer';
      }
      if (leaveBtn) leaveBtn.disabled = !inVoice;
      renderDiscordFrequentChannels(dc);

      if (noiseBtn) {
        const nsOn = !!(dc && dc.noiseSuppression);
        noiseBtn.classList.toggle('on', nsOn);
        noiseBtn.textContent = 'Supresión de ruido: ' + (nsOn ? 'ON' : 'OFF');
      }
      if (!dcIpcDragging && dc) {
        const outS = document.getElementById('dcOutputVolSlider');
        const outP = document.getElementById('dcOutputVolPct');
        const inS = document.getElementById('dcInputVolSlider');
        const inP = document.getElementById('dcInputVolPct');
        const ov = (typeof dc.outputVolume === 'number') ? dc.outputVolume : 100;
        const iv = (typeof dc.inputVolume === 'number') ? dc.inputVolume : 100;
        if (outS) outS.value = ov;
        if (outP) outP.textContent = ov + '%';
        if (inS) inS.value = iv;
        if (inP) inP.textContent = iv + '%';
      }

      if (!inVoice) {
        chTitle.textContent = connected ? 'Conectado · Sin canal de voz' : 'Discord IPC no conectado';
        if (partCount) partCount.textContent = '0';
        dcLastParticipantsKey = 'none';
        if (!dcUserDraggingId) {
          list.innerHTML = '<div style="font-size:12px; color:var(--muted); text-align:center; padding:14px;">No estás en ningún canal de voz ahora.</div>';
        }
        return;
      }

      chTitle.textContent = dc.channelName + (dc.guildName ? (' · ' + dc.guildName) : '');
      const parts = Array.isArray(dc.participants) ? dc.participants : [];
      if (partCount) partCount.textContent = String(parts.length);
      if (dcUserDraggingId) return;

      if (!parts.length) {
        dcLastParticipantsKey = 'empty';
        list.innerHTML = '<div style="font-size:12px; color:var(--muted); text-align:center; padding:14px;">Canal vacío</div>';
        return;
      }

      const rosterKey = parts.map(p => String(p.id || '') + ':' + String(p.avatar || '')).join('|');
      if (rosterKey === dcLastParticipantsKey && list.children.length === parts.length) {
        // In-place update prevents avatar <img> flicker on every poll tick
        parts.forEach((p, i) => {
          const row = list.children[i];
          if (!row) return;
          const speaking = !!p.speaking;
          const vol = (typeof p.volume === 'number') ? p.volume : 100;
          const localMute = !!p.localMute;
          row.classList.toggle('speaking', speaking);
          const nameEl = row.querySelector('.dc-name');
          if (nameEl) {
            const nextName = String(p.name || 'Usuario');
            if (nameEl.textContent !== nextName) nameEl.textContent = nextName;
          }
          const badgesEl = row.querySelector('.dc-badges');
          if (badgesEl) {
            const badges = [];
            if (speaking) badges.push('<span class="dc-badge live">Hablando</span>');
            if (p.deafened) badges.push('<span class="dc-badge">Ensord.</span>');
            else if (p.muted) badges.push('<span class="dc-badge">Mute</span>');
            badgesEl.innerHTML = badges.join('');
          }
          const mBtn = row.querySelector('.dc-user-mute');
          if (mBtn) {
            mBtn.classList.toggle('muted', localMute);
            mBtn.innerHTML = localMute ? MOD_SPEAKER_OFF_SVG : MOD_SPEAKER_ON_SVG;
            mBtn.dataset.muted = localMute ? '1' : '0';
          }
          const sl = row.querySelector('.dc-ipc-slider');
          const pct = row.querySelector('.dc-ipc-pct');
          if (sl) sl.value = String(vol);
          if (pct) pct.textContent = vol + '%';
        });
        return;
      }

      dcLastParticipantsKey = rosterKey;
      list.innerHTML = '';
      parts.forEach(p => {
        const uid = String(p.id || '');
        const name = String(p.name || 'Usuario');
        const initial = name.charAt(0).toUpperCase();
        const avatarUrl = safeHttpUrl(p.avatar);
        const speaking = !!p.speaking;
        const vol = (typeof p.volume === 'number') ? p.volume : 100;
        const localMute = !!p.localMute;
        const badges = [];
        if (speaking) badges.push('<span class="dc-badge live">Hablando</span>');
        if (p.deafened) badges.push('<span class="dc-badge">Ensord.</span>');
        else if (p.muted) badges.push('<span class="dc-badge">Mute</span>');

        const row = document.createElement('div');
        row.className = 'dc-user-row' + (speaking ? ' speaking' : '');

        const left = document.createElement('div');
        left.className = 'dc-user-left';

        const av = document.createElement('div');
        av.className = 'dc-avatar';
        if (avatarUrl) {
          const img = document.createElement('img');
          img.src = avatarUrl;
          img.alt = '';
          img.onerror = function () { av.textContent = initial; };
          av.appendChild(img);
        } else {
          av.textContent = initial;
        }
        left.appendChild(av);

        const meta = document.createElement('div');
        meta.className = 'dc-user-meta';
        meta.innerHTML = `<div class="dc-name">${escMd(name)}</div><div class="dc-badges">${badges.join('')}</div>`;
        left.appendChild(meta);
        row.appendChild(left);

        const ctrl = document.createElement('div');
        ctrl.className = 'dc-user-ctrl';
        ctrl.setAttribute('ontouchstart', 'event.stopPropagation()');
        ctrl.setAttribute('ontouchmove', 'event.stopPropagation()');

        const mBtn = document.createElement('button');
        mBtn.className = 'dc-user-mute' + (localMute ? ' muted' : '');
        mBtn.innerHTML = localMute ? MOD_SPEAKER_OFF_SVG : MOD_SPEAKER_ON_SVG;
        mBtn.dataset.muted = localMute ? '1' : '0';

        const sl = document.createElement('input');
        sl.type = 'range';
        sl.className = 'dc-ipc-slider';
        sl.min = '0';
        sl.max = '200';
        sl.value = String(vol);

        const pct = document.createElement('span');
        pct.className = 'dc-ipc-pct';
        pct.textContent = vol + '%';

        const sDrag = () => { dcUserDraggingId = uid; clearTimeout(dcUserDragTimer); };
        const eDrag = () => { clearTimeout(dcUserDragTimer); dcUserDragTimer = setTimeout(() => { dcUserDraggingId = null; }, 1100); };
        sl.addEventListener('pointerdown', sDrag);
        sl.addEventListener('pointerup', eDrag);
        sl.addEventListener('pointercancel', eDrag);
        sl.addEventListener('input', () => {
          sDrag();
          const v = Math.max(0, Math.min(200, parseInt(sl.value, 10) || 0));
          pct.textContent = v + '%';
          if (uid) sendUserVoice(uid, v, mBtn.dataset.muted === '1');
        });
        mBtn.onclick = () => {
          const nextMute = (mBtn.dataset.muted !== '1');
          mBtn.dataset.muted = nextMute ? '1' : '0';
          mBtn.classList.toggle('muted', nextMute);
          mBtn.innerHTML = nextMute ? MOD_SPEAKER_OFF_SVG : MOD_SPEAKER_ON_SVG;
          const v = Math.max(0, Math.min(200, parseInt(sl.value, 10) || 0));
          if (uid) sendUserVoice(uid, v, nextMute);
        };

        ctrl.appendChild(mBtn);
        ctrl.appendChild(sl);
        ctrl.appendChild(pct);
        row.appendChild(ctrl);
        list.appendChild(row);
      });
    }

    async function refreshDiscordDetails() {
      try {
        const res = await apiFetch('/api/discord/details', { cache: 'no-store' });
        if (!res.ok) return;
        const dc = await res.json();
        updateDiscordVoiceUI(dc);
      } catch (e) {}
    }

    function openDiscordModal() {
      const modal = document.getElementById('discordModal');
      if (!modal) return;
      modal.classList.add('open');
      renderDiscordModal(lastDiscordData);
      refreshDiscordDetails();
    }

    function closeDiscordModal() {
      const modal = document.getElementById('discordModal');
      if (modal) modal.classList.remove('open');
      dcUserDraggingId = null;
      dcIpcDragging = false;
    }

    async function discordVoiceAction(cmd) {
      try {
        const res = await apiFetch('/api/discord/action?cmd=' + encodeURIComponent(cmd), { method: 'POST' });
        const d = await res.json();
        if (d.message) showToast(d.message);
        else if (d.error) showToast(d.error);
        if (cmd === 'leave') closeDiscordModal();
        setTimeout(refreshDiscordDetails, 320);
      } catch (e) {
        showToast('Error al enviar comando a Discord');
      }
    }

    // ==================== FEATURE #7: DEMO MODE BADGE & CONTROLS ====================
    let isDemoModeActive = false;

    function updateDemoBadge(isDemo) {
      isDemoModeActive = !!isDemo;
      const badge = document.getElementById('demoBadge');
      if (badge) badge.classList.toggle('show', isDemoModeActive);
    }

    function openDemoModal() {
      const modal = document.getElementById('demoModal');
      if (modal) modal.classList.add('open');
    }

    function closeDemoModal() {
      const modal = document.getElementById('demoModal');
      if (modal) modal.classList.remove('open');
    }

    function openDemoStadium() {
      closeDemoModal();
      if (typeof openStadiumById === 'function') openStadiumById('99000101');
    }

    async function triggerDemoEvent(type) {
      try {
        const res = await apiFetch('/api/demo/event?type=' + encodeURIComponent(type), { method: 'POST' });
        const d = await res.json();
        if (d.message) showToast(d.message);
        else if (d.error) showToast(d.error);
        if (type === 'game_end') {
          pendingDemoGameEnd = true;
        }
        closeDemoModal();
        setTimeout(() => {
          if (typeof pollWidgets === 'function') pollWidgets();
          if (typeof schedulePoll === 'function') schedulePoll(true);
        }, 250);
      } catch (e) {
        showToast('Error en evento demo');
      }
    }

    async function exitDemoMode() {
      try {
        await apiFetch('/api/demo/toggle?state=0', { method: 'POST' });
        updateDemoBadge(false);
        closeDemoModal();
        showToast('Modo Demo desactivado');
        setTimeout(() => {
          if (typeof pollWidgets === 'function') pollWidgets();
          if (typeof schedulePoll === 'function') schedulePoll(true);
        }, 300);
      } catch (e) {
        showToast('Error al salir de Demo');
      }
    }

    // ==================== FEATURE #8: STEAM + NON-STEAM GAME LAUNCHER ====================
    const GAMES_SORT_KEY = 'mando_games_sort_v1';
    const GAMES_FAV_KEY = 'mando_games_favs_v1';
    const GAMES_CACHE_KEY = 'mando_games_cache_v1';
    let gamesLibraryData = (function () {
      try {
        const raw = localStorage.getItem(GAMES_CACHE_KEY);
        if (!raw) return null;
        const parsed = JSON.parse(raw);
        if (parsed && Array.isArray(parsed.games) && parsed.games.length > 0) {
          return { ok: true, games: parsed.games };
        }
      } catch (e) {}
      return null;
    })();
    let gamesPreloadStarted = false;
    let gamesLibraryPromise = null;
    let activeGamesPlatform = 'all';
    let runningGameIdSet = new Set();
    let gamesSortMode = (function () {
      try {
        const s = localStorage.getItem(GAMES_SORT_KEY);
        return (s === 'recent' || s === 'alpha') ? s : 'alpha';
      } catch (e) { return 'alpha'; }
    })();
    function loadFavoriteGameIds() {
      try {
        const raw = JSON.parse(localStorage.getItem(GAMES_FAV_KEY) || '[]');
        if (!Array.isArray(raw)) return [];
        const out = [];
        raw.forEach(x => {
          const s = String(x || '');
          if (s && out.indexOf(s) === -1) out.push(s);
        });
        return out;
      } catch (e) { return []; }
    }
    let favoriteGameIds = loadFavoriteGameIds();

    function saveFavoriteGameIds() {
      try { localStorage.setItem(GAMES_FAV_KEY, JSON.stringify(favoriteGameIds)); } catch (e) {}
      if (typeof schedulePrefsBackupUpload === 'function') schedulePrefsBackupUpload();
    }

    function toggleFavoriteGame(id) {
      const sid = String(id || '');
      if (!sid) return;
      let title = 'Juego';
      if (gamesLibraryData && Array.isArray(gamesLibraryData.games)) {
        const found = gamesLibraryData.games.find(x => String(x.id) === sid);
        if (found && found.title) title = String(found.title);
      }
      const idx = favoriteGameIds.indexOf(sid);
      if (idx >= 0) {
        favoriteGameIds.splice(idx, 1);
        showToast(title + ' quitado de favoritos');
      } else {
        favoriteGameIds.push(sid);
        showToast('★ ' + title + ' agregado a favoritos');
      }
      saveFavoriteGameIds();
      nativeVibrate('special_kickoff', [35]);
      renderGamesView();
    }

    function updateGamesSortBtn() {
      const btn = document.getElementById('gamesSortBtn');
      if (!btn) return;
      const isRecent = (gamesSortMode === 'recent');
      btn.textContent = isRecent ? 'Recientes' : 'A–Z';
      btn.title = isRecent ? 'Orden: Recientes (tocá para A–Z)' : 'Orden: A–Z (tocá para Recientes)';
      btn.classList.toggle('is-recent', isRecent);
    }

    function toggleGamesSort() {
      gamesSortMode = (gamesSortMode === 'recent') ? 'alpha' : 'recent';
      try { localStorage.setItem(GAMES_SORT_KEY, gamesSortMode); } catch (e) {}
      updateGamesSortBtn();
      renderGamesView();
    }

    function openGamesModal() {
      const modal = document.getElementById('gamesModal');
      if (!modal) return;
      updateGamesSortBtn();
      modal.classList.add('open');
      if (lastStatsData && lastStatsData.apps) updateLauncherIndicators(lastStatsData.apps);
      loadGamesLibrary();
    }

    function closeGamesModal() {
      const modal = document.getElementById('gamesModal');
      if (modal) modal.classList.remove('open');
    }

    function setGamesPlatform(plat) {
      activeGamesPlatform = (plat === 'recent') ? 'all' : plat;
      document.querySelectorAll('#gamesPlatPills .games-pill').forEach(p => {
        p.classList.toggle('active', p.getAttribute('data-plat') === activeGamesPlatform);
      });
      renderGamesView();
    }

    function loadGamesLibrary(silent) {
      const scroll = document.getElementById('gamesScroll');
      if (!silent && !gamesLibraryData && scroll) {
        scroll.innerHTML = '<div class="sk-stack"><div class="sk-line lg"></div><div class="sk-line"></div><div class="sk-line sm"></div><div class="sk-line lg"></div><div class="sk-line"></div></div>';
      }
      if (gamesLibraryPromise) {
        if (!silent) {
          return gamesLibraryPromise.then(function () {
            renderGamesView();
          });
        }
        return gamesLibraryPromise;
      }
      gamesLibraryPromise = (async function () {
        try {
          const res = await apiFetch('/api/games', { cache: 'no-store' });
          if (!res.ok) throw new Error('HTTP ' + res.status);
          const data = await res.json();
          if (data && Array.isArray(data.games)) {
            gamesLibraryData = data;
            const nextRun = new Set();
            data.games.forEach(g => { if (g && g.running) nextRun.add(String(g.id)); });
            runningGameIdSet = nextRun;
            try {
              const compact = {
                ok: true,
                games: data.games.map(g => ({
                  id: g.id,
                  title: g.title,
                  platform: g.platform,
                  lastPlayed: g.lastPlayed || 0
                }))
              };
              localStorage.setItem(GAMES_CACHE_KEY, JSON.stringify(compact));
            } catch (e) {}
          }
          const gm = document.getElementById('gamesModal');
          if (!silent || (gm && gm.classList.contains('open'))) {
            renderGamesView();
          }
        } catch (e) {
          if (!silent && scroll) {
            scroll.innerHTML = '<div class="empty-state"><div class="empty-state-title">Sin conexión con la PC</div><div class="empty-state-sub">Verificá que Mando Desktop esté abierto en tu equipo.</div></div>';
          }
        } finally {
          gamesLibraryPromise = null;
        }
      })();
      return gamesLibraryPromise;
    }

    function preloadGamesLibraryOnConnect() {
      if (gamesPreloadStarted || pcOfflineMode) return;
      gamesPreloadStarted = true;
      loadGamesLibrary(true);
    }

    function ensureGamesLibraryLoaded() {
      if (gamesLibraryData && Array.isArray(gamesLibraryData.games) && gamesLibraryData.games.length > 0) {
        return Promise.resolve(gamesLibraryData);
      }
      return loadGamesLibrary(true).then(function () {
        return gamesLibraryData;
      });
    }

    function clearGamesLpTimer() {
      if (typeof cancelLongPressGroup === 'function') cancelLongPressGroup('gamesCard');
    }

    function renderGamesView() {
      clearGamesLpTimer();
      const scroll = document.getElementById('gamesScroll');
      if (!scroll) return;
      if (!gamesLibraryData || !gamesLibraryData.ok) {
        scroll.innerHTML = '<div class="sk-stack"><div class="sk-line lg"></div><div class="sk-line"></div><div class="sk-line sm"></div></div>';
        return;
      }

      const all = Array.isArray(gamesLibraryData.games) ? gamesLibraryData.games : [];
      const filtered = all.filter(g => {
        const sid = String(g.id || '');
        const plat = String(g.platform || '').toLowerCase();
        if (activeGamesPlatform === 'fav') {
          if (favoriteGameIds.indexOf(sid) === -1) return false;
        } else if (activeGamesPlatform !== 'all' && plat !== activeGamesPlatform) {
          return false;
        }
        return true;
      });
      if (!filtered.length) {
        const emptyMsg = activeGamesPlatform === 'fav'
          ? 'Mantené apretada la carátula de un juego para agregarlo a favoritos.'
          : 'No hay juegos que coincidan con el filtro.';
        scroll.innerHTML = `<div class="empty-state"><div class="empty-state-title">Sin juegos</div><div class="empty-state-sub">${emptyMsg}</div></div>`;
        return;
      }

      const runOrderRank = {};
      if (typeof runningGamesOrder !== 'undefined' && Array.isArray(runningGamesOrder)) {
        for (let i = 0; i < runningGamesOrder.length; i++) {
          const entry = runningGamesOrder[i];
          if (entry && entry.id) runOrderRank[String(entry.id)] = i;
        }
        lastRunningGamesModalSig = runningGamesOrder.map(x => String(x.id || '')).join(',');
      } else {
        lastRunningGamesModalSig = Array.from(runningGameIdSet).sort().join(',');
      }

      filtered.sort((a, b) => {
        const aid = String(a.id || '');
        const bid = String(b.id || '');
        const aRun = runningGameIdSet.has(aid);
        const bRun = runningGameIdSet.has(bid);
        if (aRun !== bRun) return aRun ? -1 : 1;
        if (aRun && bRun) {
          const ra = Object.prototype.hasOwnProperty.call(runOrderRank, aid) ? runOrderRank[aid] : -1;
          const rb = Object.prototype.hasOwnProperty.call(runOrderRank, bid) ? runOrderRank[bid] : -1;
          if (ra !== rb) return rb - ra; // Last opened game first
        }
        const fa = favoriteGameIds.indexOf(aid);
        const fb = favoriteGameIds.indexOf(bid);
        const aFav = (fa !== -1);
        const bFav = (fb !== -1);
        if (aFav && bFav) return fa - fb;
        if (aFav !== bFav) return aFav ? -1 : 1;
        if (gamesSortMode === 'recent') {
          const diff = (Number(b.lastPlayed) || 0) - (Number(a.lastPlayed) || 0);
          if (diff !== 0) return diff;
        }
        return String(a.title || '').localeCompare(String(b.title || ''), 'es', { sensitivity: 'base' });
      });

      scroll.innerHTML = `<div class="games-grid">${filtered.map(g => {
        const plat = String(g.platform || 'pc').toLowerCase();
        const safePlat = plat.replace(/[^a-z0-9_-]/g, '');
        const coverSrc = safeHttpUrl(apiUrl('/api/games/cover?id=' + encodeURIComponent(g.id)));
        const safeCover = escMd(coverSrc);
        const safeTitle = escMd(g.title || 'Juego');
        const safeId = escMd(g.id);
        const isFav = (favoriteGameIds.indexOf(String(g.id || '')) !== -1);
        const isRun = runningGameIdSet.has(String(g.id || ''));
        return `<div class="game-card plat-${safePlat}${isFav ? ' is-fav' : ''}${isRun ? ' is-running' : ''}" data-game-id="${safeId}">
          <div class="game-cover-wrap">
            ${safeCover ? `<img src="${safeCover}" alt="${safeTitle}" loading="lazy" draggable="false" onerror="this.style.display='none'; this.nextElementSibling.style.display='block';" />` : ''}
            <div class="game-cover-fallback" style="display:${safeCover ? 'none' : 'block'};">${safeTitle}</div>
            <span class="game-plat-badge ${safePlat}">${escMd(plat)}</span>
            ${isFav ? '<span class="game-fav-badge">★</span>' : ''}
            <span class="game-running-pill">JUGANDO</span>
          </div>
          <div class="game-title">${safeTitle}</div>
        </div>`;
      }).join('')}</div>`;
      bindLongPress(scroll, {
        key: 'gamesCard',
        group: 'gamesCard',
        delegate: '.game-card[data-game-id]',
        duration: 480,
        moveThreshold: 10,
        suppressClick: true,
        onLongPress: (card) => {
          const gid = card ? card.getAttribute('data-game-id') : null;
          if (gid) toggleFavoriteGame(gid);
        },
        onTap: (card) => {
          const gid = card ? card.getAttribute('data-game-id') : null;
          if (gid !== null && gid !== undefined) launchGameById(gid);
        }
      });
    }

    async function launchGameById(id) {
      if (gamesLibraryData && Array.isArray(gamesLibraryData.games)) {
        const g = gamesLibraryData.games.find(x => String(x.id) === String(id));
        if (g) g.lastPlayed = Math.floor(Date.now() / 1000);
        renderGamesView();
      }
      try {
        showToast('Iniciando juego...');
        const res = await apiFetch('/api/games/launch?id=' + encodeURIComponent(id), { method: 'POST' });
        const d = await res.json();
        showToast(d.message || (d.ok ? 'Juego iniciado' : 'No se pudo iniciar'));
        if (d.ok) closeGamesModal();
      } catch (e) {
        showToast('Error al iniciar el juego');
      }
    }

    // ==================== FEATURE #9: POST-SESSION GAMING CARD ====================
    let pendingDemoGameEnd = false;
    const postGameTracker = {
      active: false,
      isDemo: false,
      appName: '',
      startTs: 0,
      fpsSamples: [],
      peakGpuTemp: 0,
      peakCpuTemp: 0,
      gpuUsageSum: 0,
      gpuUsageCnt: 0,
      offTicks: 0
    };

    function isExcludedPostGameApp(name) {
      return /swgoh|galaxy of heroes/i.test(String(name || ''));
    }

    function resetPostGameTracker() {
      postGameTracker.active = false;
      postGameTracker.isDemo = false;
      postGameTracker.appName = '';
      postGameTracker.startTs = 0;
      postGameTracker.fpsSamples = [];
      postGameTracker.peakGpuTemp = 0;
      postGameTracker.peakCpuTemp = 0;
      postGameTracker.gpuUsageSum = 0;
      postGameTracker.gpuUsageCnt = 0;
      postGameTracker.offTicks = 0;
    }

    function fmtSessionDuration(ms) {
      const totalSec = Math.max(0, Math.round(ms / 1000));
      const h = Math.floor(totalSec / 3600);
      const m = Math.floor((totalSec % 3600) / 60);
      const s = totalSec % 60;
      if (h > 0) return `${h}h ${m}m`;
      if (m > 0) return `${m}m ${s}s`;
      return `${s}s`;
    }

    function showPostGameCard(summary) {
      const el = document.getElementById('postGameCard');
      if (!el) return;
      document.getElementById('pgTitle').textContent = summary.appName || 'Sesión de juego';
      document.getElementById('pgDuration').textContent = 'Duración: ' + fmtSessionDuration(summary.durationMs);
      document.getElementById('pgFpsAvg').textContent = summary.avgFps !== null ? summary.avgFps : '--';
      document.getElementById('pgFpsMax').textContent = summary.maxFps !== null ? summary.maxFps : '--';
      document.getElementById('pgFpsLow').textContent = summary.low1 !== null ? summary.low1 : '--';
      document.getElementById('pgGpuTemp').textContent = summary.peakGpuTemp > 0 ? (Math.round(summary.peakGpuTemp) + '°C') : '--';
      document.getElementById('pgCpuTemp').textContent = summary.peakCpuTemp > 0 ? (Math.round(summary.peakCpuTemp) + '°C') : '--';
      document.getElementById('pgGpuUsage').textContent = summary.avgGpuUsage !== null ? (Math.round(summary.avgGpuUsage) + '%') : '--';
      el.classList.add('open');
    }

    function closePostGameCard() {
      const el = document.getElementById('postGameCard');
      if (el) el.classList.remove('open');
    }

    function finalizePostGameSession(forceDemo) {
      const durMs = Date.now() - postGameTracker.startTs;
      const appName = postGameTracker.appName;
      if ((!forceDemo && durMs < 20000) || isExcludedPostGameApp(appName) || !postGameTracker.fpsSamples.length) {
        resetPostGameTracker();
        return;
      }
      const sorted = postGameTracker.fpsSamples.slice().sort((a, b) => a - b);
      const sum = sorted.reduce((acc, v) => acc + v, 0);
      const avgFps = Math.round(sum / sorted.length);
      const maxFps = Math.round(sorted[sorted.length - 1]);
      const lowIdx = Math.max(0, Math.floor(sorted.length * 0.01));
      const low1 = Math.round(sorted[lowIdx]);
      const avgGpuUsage = postGameTracker.gpuUsageCnt > 0 ? (postGameTracker.gpuUsageSum / postGameTracker.gpuUsageCnt) : null;
      if (!forceDemo && !postGameTracker.isDemo) {
        postSessionToPc({
          game: appName,
          endedAt: Date.now(),
          durationSec: Math.round(durMs / 1000),
          avgFps: avgFps,
          maxFps: maxFps,
          low1Fps: low1,
          peakGpuTemp: Math.round(postGameTracker.peakGpuTemp || 0),
          peakCpuTemp: Math.round(postGameTracker.peakCpuTemp || 0),
          avgGpuUsage: avgGpuUsage !== null ? Math.round(avgGpuUsage) : 0
        });
      }
      showPostGameCard({
        appName,
        durationMs: durMs,
        avgFps,
        maxFps,
        low1,
        peakGpuTemp: postGameTracker.peakGpuTemp,
        peakCpuTemp: postGameTracker.peakCpuTemp,
        avgGpuUsage
      });
      resetPostGameTracker();
    }

    function trackPostGameSession(d) {
      if (!d) return;
      const hasFps = (d.fps !== null && d.fps > 0 && !!d.activeApp);
      const isDemoNow = !!d.demoMode;
      if (hasFps) {
        if (isExcludedPostGameApp(d.activeApp)) {
          resetPostGameTracker();
          return;
        }
        if (postGameTracker.active && postGameTracker.isDemo !== isDemoNow) {
          resetPostGameTracker();
        }
        // Auto-dismiss post-game card if a new game starts
        if (!postGameTracker.active) {
          closePostGameCard();
          postGameTracker.active = true;
          postGameTracker.isDemo = isDemoNow;
          postGameTracker.appName = d.activeApp;
          postGameTracker.startTs = Date.now();
          postGameTracker.fpsSamples = [];
          postGameTracker.peakGpuTemp = 0;
          postGameTracker.peakCpuTemp = 0;
          postGameTracker.gpuUsageSum = 0;
          postGameTracker.gpuUsageCnt = 0;
        } else if (postGameTracker.appName !== d.activeApp) {
          postGameTracker.appName = d.activeApp;
        }
        postGameTracker.offTicks = 0;
        postGameTracker.fpsSamples.push(Number(d.fps));
        if (postGameTracker.fpsSamples.length > 3600) postGameTracker.fpsSamples.shift();
        if (d.gpu && d.gpu.temp !== null && d.gpu.temp > postGameTracker.peakGpuTemp) postGameTracker.peakGpuTemp = d.gpu.temp;
        if (d.cpu && d.cpu.temp !== null && d.cpu.temp > postGameTracker.peakCpuTemp) postGameTracker.peakCpuTemp = d.cpu.temp;
        if (d.gpu && d.gpu.usage !== null) {
          postGameTracker.gpuUsageSum += Number(d.gpu.usage);
          postGameTracker.gpuUsageCnt++;
        }
      } else if (postGameTracker.active) {
        if (postGameTracker.isDemo && !isDemoNow && !pendingDemoGameEnd) {
          resetPostGameTracker();
          return;
        }
        postGameTracker.offTicks++;
        if (pendingDemoGameEnd || postGameTracker.offTicks >= 6) {
          const force = pendingDemoGameEnd || isDemoNow || !!postGameTracker.isDemo;
          pendingDemoGameEnd = false;
          finalizePostGameSession(force);
        }
      } else if (pendingDemoGameEnd) {
        pendingDemoGameEnd = false;
        showPostGameCard({
          appName: 'Cyberpunk 2077 (Demo)',
          durationMs: 42 * 60000 + 18000,
          avgFps: 118,
          maxFps: 144,
          low1: 89,
          peakGpuTemp: 72,
          peakCpuTemp: 66,
          avgGpuUsage: 94
        });
      }
    }

    // ==================== FEATURE #10: STADIUM MODE OVERLAY ====================
    let stadiumMatchId = null;
    let stadiumLastScoreSig = '';
    let stadiumLastRenderSig = '';
    let stadiumControlsTimer = null;
    let stadiumLiveTimer = null;
    let stadiumLiveInFlight = false;
    let stadiumLiveSnapshot = null;

    function stopStadiumLiveLoop() {
      if (stadiumLiveTimer) {
        clearTimeout(stadiumLiveTimer);
        stadiumLiveTimer = null;
      }
    }

    function isStadiumMatchCurrentlyLive() {
      if (!stadiumMatchId) return false;
      if (stadiumLiveSnapshot && String(stadiumLiveSnapshot.id || '') === String(stadiumMatchId)) {
        const snapState = String(stadiumLiveSnapshot.state || '').toLowerCase();
        if (snapState === 'in') return true;
        if (snapState === 'post' || snapState === 'pre') return false;
      }
      if (lastWidgetsData) {
        const found = findMatchByIdInWidgets(lastWidgetsData, stadiumMatchId);
        if (found && found.ev) {
          return getEventStatus(found.ev).state === 'in';
        }
      }
      return false;
    }

    function syncStadiumLiveLoopState() {
      const overlay = document.getElementById('stadiumOverlay');
      const open = !!(overlay && overlay.classList.contains('open') && stadiumMatchId);
      if (!open || appHidden || document.hidden || (typeof standbyBlackoutActive !== 'undefined' && standbyBlackoutActive) || pcOfflineMode) {
        stopStadiumLiveLoop();
        return;
      }
      if (isStadiumMatchCurrentlyLive()) {
        startStadiumLiveLoop(true);
      } else {
        stopStadiumLiveLoop();
      }
    }

    function startStadiumLiveLoop(immediate) {
      stopStadiumLiveLoop();
      const overlay = document.getElementById('stadiumOverlay');
      if (!overlay || !overlay.classList.contains('open') || !stadiumMatchId) return;
      if (appHidden || document.hidden || (typeof standbyBlackoutActive !== 'undefined' && standbyBlackoutActive) || pcOfflineMode) return;
      if (!isStadiumMatchCurrentlyLive()) return;
      if (immediate) {
        pollStadiumLiveMatch();
      } else {
        stadiumLiveTimer = setTimeout(pollStadiumLiveMatch, 1500);
      }
    }

    function applyStadiumLiveSnapshotToMatch(snap) {
      if (!snap || !snap.ok || !stadiumMatchId) return;
      const sid = String(snap.id || stadiumMatchId);
      if (sid !== String(stadiumMatchId)) return;
      stadiumLiveSnapshot = snap;

      if (lastWidgetsData) {
        const found = findMatchByIdInWidgets(lastWidgetsData, sid);
        if (found && found.ev) {
          const ev = found.ev;
          const comp = ev.competitions && ev.competitions[0];
          const snapState = String(snap.state || '').toLowerCase();
          const snapShort = String(snap.shortDetail || snap.clock || '');
          if (snapState) {
            if (!ev.status) ev.status = {};
            if (!ev.status.type) ev.status.type = {};
            ev.status.type.state = snapState;
            if (snapShort) ev.status.type.shortDetail = snapShort;
            if (snap.clock) ev.status.displayClock = String(snap.clock);
            if (comp) {
              if (!comp.status) comp.status = {};
              if (!comp.status.type) comp.status.type = {};
              comp.status.type.state = snapState;
              if (snapShort) comp.status.type.shortDetail = snapShort;
            }
          }
          if (comp && Array.isArray(comp.competitors) && comp.competitors.length >= 2) {
            const home = comp.competitors.find(c => c.homeAway === 'home') || comp.competitors[0];
            const away = comp.competitors.find(c => c.homeAway === 'away') || comp.competitors[1];
            if (snap.homeScore !== undefined && snap.homeScore !== null && String(snap.homeScore) !== '') {
              home.score = String(snap.homeScore);
            }
            if (snap.awayScore !== undefined && snap.awayScore !== null && String(snap.awayScore) !== '') {
              away.score = String(snap.awayScore);
            }
            if (snap.homeShootout !== undefined && snap.homeShootout !== null && String(snap.homeShootout) !== '') {
              home.shootoutScore = String(snap.homeShootout);
            } else if (snap.homeShootout === '') {
              delete home.shootoutScore;
            }
            if (snap.awayShootout !== undefined && snap.awayShootout !== null && String(snap.awayShootout) !== '') {
              away.shootoutScore = String(snap.awayShootout);
            } else if (snap.awayShootout === '') {
              delete away.shootoutScore;
            }
            if (Array.isArray(snap.details) && snap.details.length > 0) {
              comp.details = snap.details;
            }
          }
        }
      }
      syncStadiumOverlay(lastWidgetsData, snap);
    }

    async function pollStadiumLiveMatch() {
      if (stadiumLiveInFlight || !stadiumMatchId) return;
      const overlay = document.getElementById('stadiumOverlay');
      if (!overlay || !overlay.classList.contains('open')) {
        stopStadiumLiveLoop();
        return;
      }
      if (appHidden || document.hidden || (typeof standbyBlackoutActive !== 'undefined' && standbyBlackoutActive) || pcOfflineMode) {
        stopStadiumLiveLoop();
        return;
      }
      const reqId = String(stadiumMatchId);
      stadiumLiveInFlight = true;
      let reqTimer = null;
      let stillLive = true;
      try {
        const fetchOpts = { cache: 'no-store' };
        if (typeof AbortController !== 'undefined') {
          const ac = new AbortController();
          reqTimer = setTimeout(() => { try { ac.abort(); } catch (_) {} }, 4000);
          fetchOpts.signal = ac.signal;
        }
        const res = await apiFetch('/api/match/live?event=' + encodeURIComponent(reqId), fetchOpts);
        if (reqTimer) { clearTimeout(reqTimer); reqTimer = null; }
        if (res && res.ok) {
          const d = await res.json();
          if (d && d.ok && String(stadiumMatchId || '') === reqId && overlay.classList.contains('open')) {
            applyStadiumLiveSnapshotToMatch(d);
            const stNow = String(d.state || '').toLowerCase();
            stillLive = (stNow === 'in');
            if (!stillLive && typeof pollWidgets === 'function') {
              clearTimeout(widgetsPollTimer);
              widgetsPollTimer = setTimeout(pollWidgets, 150);
            }
          }
        }
      } catch (e) {
      } finally {
        if (reqTimer) { clearTimeout(reqTimer); reqTimer = null; }
        stadiumLiveInFlight = false;
      }
      stopStadiumLiveLoop();
      if (stillLive && String(stadiumMatchId || '') === reqId && overlay.classList.contains('open') &&
          !appHidden && !document.hidden && !(typeof standbyBlackoutActive !== 'undefined' && standbyBlackoutActive) && !pcOfflineMode) {
        stadiumLiveTimer = setTimeout(pollStadiumLiveMatch, 1500);
      }
    }

    function findMatchByIdInWidgets(w, matchId) {
      if (!w || !w.futbolLists || !matchId) return null;
      const keys = Object.keys(w.futbolLists);
      for (let k = 0; k < keys.length; k++) {
        const arr = w.futbolLists[keys[k]];
        if (!Array.isArray(arr)) continue;
        for (let i = 0; i < arr.length; i++) {
          const grp = arr[i];
          const evs = grp && grp.data && grp.data.events;
          if (!Array.isArray(evs)) continue;
          for (let j = 0; j < evs.length; j++) {
            const ev = evs[j];
            if (String(ev.id || '') === String(matchId)) {
              return { id: String(ev.id), tag: grp.tag || 'PARTIDO', ev: ev };
            }
          }
        }
      }
      return null;
    }

    function openStadiumFromDetailModal() {
      if (!currentDetailMatch) return;
      const id = currentDetailMatch.eventId || currentDetailMatch.id;
      closeMatchDetailModal();
      openStadiumById(id);
    }

    function openStadiumById(matchId) {
      if (!matchId) return;
      stadiumMatchId = String(matchId);
      stadiumLastScoreSig = '';
      stadiumLastRenderSig = '';
      stadiumLiveSnapshot = null;
      const overlay = document.getElementById('stadiumOverlay');
      if (!overlay) return;
      overlay.classList.add('open');
      overlay.classList.remove('show-controls');
      syncStadiumOverlay(lastWidgetsData);
      if (isStadiumMatchCurrentlyLive()) {
        startStadiumLiveLoop(true);
        if (typeof pollWidgets === 'function' && !pcOfflineMode) {
          clearTimeout(widgetsPollTimer);
          widgetsPollTimer = setTimeout(pollWidgets, 120);
        }
      } else {
        stopStadiumLiveLoop();
      }
    }

    function closeStadiumMode() {
      stopStadiumLiveLoop();
      stadiumMatchId = null;
      stadiumLastScoreSig = '';
      stadiumLastRenderSig = '';
      stadiumLiveSnapshot = null;
      stadiumEventsOpen = false;
      const drawer = document.getElementById('stadiumEventsDrawer');
      if (drawer) drawer.classList.remove('open');
      const overlay = document.getElementById('stadiumOverlay');
      if (overlay) {
        overlay.classList.remove('open');
        overlay.classList.remove('show-controls');
      }
      clearTimeout(stadiumControlsTimer);
    }

    function toggleStadiumControls() {
      const overlay = document.getElementById('stadiumOverlay');
      if (!overlay) return;
      const show = !overlay.classList.contains('show-controls');
      overlay.classList.toggle('show-controls', show);
      clearTimeout(stadiumControlsTimer);
      if (show) {
        stadiumControlsTimer = setTimeout(() => overlay.classList.remove('show-controls'), 4000);
      }
    }

    function toggleStadiumWatch() {
      if (!stadiumMatchId || !lastWidgetsData) return;
      const found = findMatchByIdInWidgets(lastWidgetsData, stadiumMatchId);
      if (!found) return;
      toggleWatchMatch(found);
      syncStadiumOverlay(lastWidgetsData);
    }

    function stadiumTeamGlowRgba(teamObj, fallbackRgba) {
      if (!teamObj || !teamObj.color) return fallbackRgba;
      const hex = String(teamObj.color).trim().replace(/^#/, '');
      if (!/^[0-9a-f]{6}$/i.test(hex)) return fallbackRgba;
      const n = parseInt(hex, 16);
      const r = (n >> 16) & 255;
      const g = (n >> 8) & 255;
      const b = n & 255;
      const lum = 0.2126 * r + 0.7152 * g + 0.0722 * b;
      if (lum < 32) return fallbackRgba;
      return 'rgba(' + r + ', ' + g + ', ' + b + ', 0.34)';
    }

    function syncStadiumOverlay(w, liveOverride) {
      const overlay = document.getElementById('stadiumOverlay');
      if (!overlay || !overlay.classList.contains('open') || !stadiumMatchId || !w) return;
      const found = findMatchByIdInWidgets(w, stadiumMatchId);
      if (!found) return;
      const ev = found.ev;
      const comp = ev.competitions && ev.competitions[0];
      if (!comp || !comp.competitors || comp.competitors.length < 2) return;
      const home = comp.competitors.find(c => c.homeAway === 'home') || comp.competitors[0];
      const away = comp.competitors.find(c => c.homeAway === 'away') || comp.competitors[1];
      const st = getEventStatus(ev);
      const snap = (liveOverride && String(liveOverride.id || '') === String(stadiumMatchId)) ? liveOverride : null;
      const effectiveState = (snap && snap.state) ? String(snap.state).toLowerCase() : String(st.state || '').toLowerCase();
      const effectiveDetail = (snap && (snap.shortDetail || snap.clock)) ? String(snap.shortDetail || snap.clock) : String(st.shortDetail || '');
      const isLive = effectiveState === 'in';
      const isPost = effectiveState === 'post';

      const hScore = (isLive || isPost)
        ? ((snap && snap.homeScore !== undefined && snap.homeScore !== null && String(snap.homeScore) !== '') ? String(snap.homeScore) : String(getCompScore(home)))
        : '-';
      const aScore = (isLive || isPost)
        ? ((snap && snap.awayScore !== undefined && snap.awayScore !== null && String(snap.awayScore) !== '') ? String(snap.awayScore) : String(getCompScore(away)))
        : '-';
      const hPenRaw = (snap && snap.homeShootout !== undefined && snap.homeShootout !== null)
        ? String(snap.homeShootout)
        : ((home && home.shootoutScore !== undefined && home.shootoutScore !== null) ? String(home.shootoutScore) : '');
      const aPenRaw = (snap && snap.awayShootout !== undefined && snap.awayShootout !== null)
        ? String(snap.awayShootout)
        : ((away && away.shootoutScore !== undefined && away.shootoutScore !== null) ? String(away.shootoutScore) : '');
      const hasPen = (hPenRaw !== '' && aPenRaw !== '');
      const scoreSig = hScore + '-' + aScore + (hasPen ? ('(' + hPenRaw + '-' + aPenRaw + ')') : '');
      const watched = isMatchWatched(stadiumMatchId, ev);
      const detailsArr = (snap && Array.isArray(snap.details) && snap.details.length > 0)
        ? snap.details
        : (Array.isArray(comp.details) ? comp.details : []);
      const detailsSig = detailsArr.slice(-8).map(dt => {
        const c = (dt && dt.clock && dt.clock.displayValue) ? dt.clock.displayValue : (typeof dt.clock === 'string' ? dt.clock : '');
        const a = (dt && dt.athletesInvolved && dt.athletesInvolved[0] && (dt.athletesInvolved[0].shortName || dt.athletesInvolved[0].displayName)) || (dt && dt.athlete) || '';
        const t = (dt && dt.type && dt.type.text) || (typeof dt.type === 'string' ? dt.type : '');
        return c + ':' + a + ':' + t;
      }).join(';');
      const renderSig = String(found.id) + '|' + String(found.tag || '') + '|' + scoreSig + '|' + effectiveState + '|' + effectiveDetail + '|' + (watched ? '1' : '0') + '|' + detailsArr.length + '|' + detailsSig;
      if (renderSig === stadiumLastRenderSig) {
        if (stadiumEventsOpen) refreshStadiumEventsDrawer(found, comp);
        return;
      }
      stadiumLastRenderSig = renderSig;

      overlay.classList.toggle('is-live', isLive);
      overlay.classList.toggle('is-post', isPost);
      overlay.style.setProperty('--st-home-glow', stadiumTeamGlowRgba(home.team, 'rgba(77, 179, 136, 0.30)'));
      overlay.style.setProperty('--st-away-glow', stadiumTeamGlowRgba(away.team, 'rgba(90, 155, 246, 0.30)'));

      document.getElementById('stadiumTourneyTag').textContent = found.tag || 'PARTIDO';
      document.getElementById('stadiumHomeName').textContent = (home.team && (home.team.shortDisplayName || home.team.displayName)) || 'Local';
      document.getElementById('stadiumAwayName').textContent = (away.team && (away.team.shortDisplayName || away.team.displayName)) || 'Visitante';
      const scoreEl = document.getElementById('stadiumScore');
      if (scoreEl) {
        scoreEl.innerHTML =
          '<span class="stadium-score-num">' + escMd(hScore) + '</span>' +
          '<span class="stadium-score-sep">–</span>' +
          '<span class="stadium-score-num">' + escMd(aScore) + '</span>';
      }
      const penEl = document.getElementById('stadiumPenalties');
      if (penEl) {
        if (hasPen) {
          penEl.textContent = 'PEN ' + hPenRaw + ' – ' + aPenRaw;
          penEl.style.display = 'inline-flex';
        } else {
          penEl.textContent = '';
          penEl.style.display = 'none';
        }
      }

      const hLogo = safeHttpUrl(getCompLogo(home));
      const aLogo = safeHttpUrl(getCompLogo(away));
      const hImg = document.getElementById('stadiumHomeLogo');
      const aImg = document.getElementById('stadiumAwayLogo');
      const hHalo = document.getElementById('stadiumHomeHalo');
      const aHalo = document.getElementById('stadiumAwayHalo');
      if (hImg) {
        const nextH = hLogo || '';
        if (hImg.getAttribute('data-src') !== nextH) {
          hImg.setAttribute('data-src', nextH);
          hImg.src = nextH;
        }
        hImg.style.display = nextH ? 'block' : 'none';
      }
      if (hHalo) hHalo.classList.toggle('has-logo', !!hLogo);
      if (aImg) {
        const nextA = aLogo || '';
        if (aImg.getAttribute('data-src') !== nextA) {
          aImg.setAttribute('data-src', nextA);
          aImg.src = nextA;
        }
        aImg.style.display = nextA ? 'block' : 'none';
      }
      if (aHalo) aHalo.classList.toggle('has-logo', !!aLogo);

      const pill = document.getElementById('stadiumClockPill');
      if (pill) {
        if (isLive) {
          pill.className = 'stadium-clock-pill is-live';
          pill.textContent = 'EN VIVO' + (effectiveDetail ? (' · ' + effectiveDetail) : '');
        } else if (isPost) {
          pill.className = 'stadium-clock-pill post';
          pill.textContent = 'FINAL';
        } else {
          pill.className = 'stadium-clock-pill pre';
          pill.textContent = effectiveDetail || 'PRÓXIMO';
        }
      }

      const wBtn = document.getElementById('stadiumWatchBtn');
      if (wBtn) {
        wBtn.classList.toggle('on', watched);
        wBtn.textContent = watched ? 'Alertas ON' : 'Alertas';
      }

      const evStrip = document.getElementById('stadiumEvents');
      if (evStrip) {
        const details = detailsArr.slice(-8);
        const homeId = (home.team && home.team.id !== undefined) ? String(home.team.id) : '';
        const awayId = (away.team && away.team.id !== undefined) ? String(away.team.id) : '';
        const buildChip = function (dt) {
          const clk = (dt.clock && dt.clock.displayValue) ? dt.clock.displayValue : (typeof dt.clock === 'string' ? dt.clock : '');
          const ath = (dt.athletesInvolved && dt.athletesInvolved[0] && (dt.athletesInvolved[0].shortName || dt.athletesInvolved[0].displayName)) || (dt.athlete || '');
          const typeTxt = (dt.type && dt.type.text) || (typeof dt.type === 'string' ? dt.type : '');
          let icon = '•';
          let chipCls = 'stadium-ev-chip';
          if (dt.scoringPlay || /goal|gol/i.test(typeTxt)) {
            icon = dt.ownGoal ? '⚽ (EC)' : (dt.penaltyKick ? '⚽ (P)' : '⚽');
            chipCls += ' is-goal';
          } else if (dt.redCard || /red/i.test(typeTxt)) {
            icon = '🟥';
            chipCls += ' is-red';
          } else if (dt.yellowCard || /yellow/i.test(typeTxt)) {
            icon = '🟨';
            chipCls += ' is-yellow';
          }
          return '<span class="' + chipCls + '">' +
            '<span>' + icon + '</span>' +
            (clk ? ('<span class="stadium-ev-min">' + escMd(clk) + '</span>') : '') +
            '<span class="stadium-ev-name">' + escMd(ath || typeTxt) + '</span>' +
          '</span>';
        };
        const homeChips = [];
        const awayChips = [];
        const unaligned = [];
        for (let i = 0; i < details.length; i++) {
          const dt = details[i];
          const dtTeamId = (dt && dt.team && dt.team.id !== undefined)
            ? String(dt.team.id)
            : ((dt && dt.teamId !== undefined && dt.teamId !== null) ? String(dt.teamId) : '');
          if (homeId && dtTeamId === homeId) homeChips.push(buildChip(dt));
          else if (awayId && dtTeamId === awayId) awayChips.push(buildChip(dt));
          else unaligned.push(buildChip(dt));
        }
        if (homeChips.length || awayChips.length) {
          evStrip.innerHTML =
            '<div class="stadium-ev-grid">' +
              '<div class="stadium-ev-col home">' + homeChips.join('') + '</div>' +
              '<div class="stadium-ev-col away">' + awayChips.join('') + '</div>' +
            '</div>' +
            (unaligned.length ? ('<div class="stadium-ev-wrap" style="margin-top:6px;">' + unaligned.join('') + '</div>') : '');
        } else {
          evStrip.innerHTML = '<div class="stadium-ev-wrap">' + unaligned.join('') + '</div>';
        }
      }

      if (stadiumLastScoreSig && scoreSig !== stadiumLastScoreSig && isLive) {
        overlay.classList.remove('goal-flash');
        void overlay.offsetWidth;
        overlay.classList.add('goal-flash');
      }
      stadiumLastScoreSig = scoreSig;
      if (isLive && !stadiumLiveTimer && !stadiumLiveInFlight && !pcOfflineMode) {
        startStadiumLiveLoop(false);
      } else if (!isLive) {
        stopStadiumLiveLoop();
      }
      refreshStadiumEventsDrawer(found, comp);
    }

    // ---- Stadium "Todos los Eventos" drawer ----
    let stadiumEventsOpen = false;
    let stadiumEventsLastFetch = 0;
    let stadiumEventsSummary = null;
    let stadiumEventsSummaryId = '';
    let stadiumEventsBusy = false;

    function classifyTimelineEvent(typeText, d) {
      const t = String(typeText || '').toLowerCase();
      if (/own goal|autogol/.test(t)) return { cls: 'goal', icon: '\u26BD', label: 'Gol en contra' };
      if (/penalty.*(miss|saved)|miss.*penalty|penalti.*(err|ataj)/.test(t)) return { cls: 'red', icon: '\u274C', label: 'Penal errado' };
      if (/penalty|penal/.test(t)) return { cls: 'goal', icon: '\u26BD', label: 'Gol de penal' };
      if (/goal|gol/.test(t) || (d && d.scoringPlay)) return { cls: 'goal', icon: '\u26BD', label: 'Gol' };
      if (/red card|roja/.test(t) || (d && d.redCard)) return { cls: 'red', icon: '\u{1F7E5}', label: 'Roja' };
      if (/yellow|amarilla/.test(t) || (d && d.yellowCard)) return { cls: '', icon: '\u{1F7E8}', label: 'Amarilla' };
      if (/substitution|sustituci/.test(t)) return { cls: '', icon: '\u{1F504}', label: 'Cambio' };
      if (/var/.test(t)) return { cls: 'red', icon: '\u{1F4FA}', label: 'VAR' };
      return null;
    }

    function buildStadiumTimeline(comp, summary) {
      const out = [];
      const keyEvs = (summary && Array.isArray(summary.keyEvents)) ? summary.keyEvents : [];
      if (keyEvs.length) {
        keyEvs.forEach((e, idx) => {
          const typeText = (e.type && e.type.text) || '';
          const meta = classifyTimelineEvent(typeText, null);
          if (!meta) return;
          const clk = (e.clock && e.clock.displayValue) ? e.clock.displayValue : '';
          const parts = Array.isArray(e.participants) ? e.participants : [];
          const pA = parts[0] && parts[0].athlete ? (parts[0].athlete.shortName || parts[0].athlete.displayName) : '';
          const pB = parts[1] && parts[1].athlete ? (parts[1].athlete.shortName || parts[1].athlete.displayName) : '';
          let txt = pA || e.shortText || e.text || meta.label;
          if (meta.label === 'Cambio') txt = '\u25B2 ' + (pA || '?') + (pB ? '  \u25BC ' + pB : '');
          else if (pB && meta.cls === 'goal') txt = txt + ' (as. ' + pB + ')';
          out.push({ order: parseClockOrder(clk), seq: idx, clk: clk, meta: meta, txt: txt, team: (e.team && e.team.displayName) || '' });
        });
      } else {
        const details = Array.isArray(comp.details) ? comp.details : [];
        details.forEach((dt, idx) => {
          const typeText = (dt.type && dt.type.text) || '';
          const meta = classifyTimelineEvent(typeText, dt);
          if (!meta) return;
          const clk = (dt.clock && dt.clock.displayValue) ? dt.clock.displayValue : '';
          const ath = (dt.athletesInvolved && dt.athletesInvolved[0] && (dt.athletesInvolved[0].shortName || dt.athletesInvolved[0].displayName)) || '';
          out.push({ order: parseClockOrder(clk), seq: idx, clk: clk, meta: meta, txt: ath || meta.label, team: '' });
        });
      }
      out.sort((a, b) => (a.order - b.order) || (a.seq - b.seq));
      return out;
    }

    function renderStadiumEventsDrawer(comp) {
      const list = document.getElementById('sedList');
      const btn = document.getElementById('stadiumEventsBtn');
      if (!list) return;
      const tl = buildStadiumTimeline(comp, stadiumEventsSummary);
      if (btn) btn.textContent = tl.length ? ('Eventos (' + tl.length + ')') : 'Eventos';
      if (!stadiumEventsOpen) return;
      if (!tl.length) {
        list.innerHTML = '<div style="font-size:12px; color:var(--muted); text-align:center; padding:18px;">Sin eventos registrados todavía</div>';
        return;
      }
      const stick = (list.scrollHeight - list.scrollTop - list.clientHeight) < 40;
      list.innerHTML = tl.map(x => {
        const cls = x.meta.cls || (x.meta.label === 'Amarilla' ? 'yellow' : '');
        return `<div class="sed-ev ${cls}"><span class="sed-min">${escMd(x.clk)}</span><span class="sed-ico">${x.meta.icon}</span><span class="sed-txt">${escMd(x.txt)}${x.team ? `<span class="sed-team">${escMd(x.team)}</span>` : ''}</span></div>`;
      }).join('');
      if (stick) list.scrollTop = list.scrollHeight;
    }

    async function fetchStadiumSummary(evId, isLive, isPost) {
      const id = String(evId || '');
      if (stadiumEventsBusy || !/^\d{4,16}$/.test(id)) return;
      stadiumEventsBusy = true;
      try {
        const result = await fetchMatchSummaryShared(id, { isLive: !!isLive, isPost: !!isPost });
        if (result && result.ok && result.summary) {
          stadiumEventsSummary = result.summary;
          stadiumEventsSummaryId = id;
          stadiumEventsLastFetch = result.ts || Date.now();
        } else {
          stadiumEventsLastFetch = Date.now();
        }
      } catch (e) {
        stadiumEventsLastFetch = Date.now();
      } finally {
        stadiumEventsBusy = false;
      }
      if (stadiumMatchId && lastWidgetsData) {
        const f = findMatchByIdInWidgets(lastWidgetsData, stadiumMatchId);
        const c = f && f.ev.competitions && f.ev.competitions[0];
        if (c) renderStadiumEventsDrawer(c);
      }
    }

    function refreshStadiumEventsDrawer(found, comp) {
      const id = String(found.id || '');
      const state = getEventStatus(found.ev).state;
      const live = state === 'in';
      const post = state === 'post';
      const cached = (typeof getCachedMatchSummary === 'function')
        ? getCachedMatchSummary(id, live, post)
        : null;
      if (cached) {
        stadiumEventsSummary = cached.summary;
        stadiumEventsSummaryId = id;
        stadiumEventsLastFetch = cached.ts;
      } else {
        if (stadiumEventsSummaryId !== id) {
          stadiumEventsSummary = null;
          stadiumEventsSummaryId = '';
          stadiumEventsLastFetch = 0;
        }
        const ttl = (typeof getMatchSummaryTtl === 'function')
          ? getMatchSummaryTtl(live, post)
          : (post ? Infinity : (live ? 45000 : 180000));
        const retryTtl = (ttl === Infinity)
          ? (typeof MATCH_SUMMARY_PRE_TTL_MS === 'number' ? MATCH_SUMMARY_PRE_TTL_MS : 180000)
          : ttl;
        if (!stadiumEventsLastFetch || (Date.now() - stadiumEventsLastFetch > retryTtl)) {
          fetchStadiumSummary(id, live, post);
        }
      }
      renderStadiumEventsDrawer(comp);
    }

    function toggleStadiumEventsDrawer(force) {
      const drawer = document.getElementById('stadiumEventsDrawer');
      if (!drawer) return;
      stadiumEventsOpen = (typeof force === 'boolean') ? force : !stadiumEventsOpen;
      drawer.classList.toggle('open', stadiumEventsOpen);
      if (stadiumEventsOpen && stadiumMatchId) {
        stadiumEventsLastFetch = 0;
        if (lastWidgetsData) syncStadiumOverlay(lastWidgetsData);
      }
    }

    // ==================== GAME SESSIONS HISTORY ====================
    function postSessionToPc(sess) {
      try {
        apiFetch('/api/sessions', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify(sess)
        }).catch(() => {});
      } catch (e) {}
    }

    function openSessionsModal() {
      const modal = document.getElementById('sessionsModal');
      if (!modal) return;
      modal.classList.add('open');
      loadSessionsHistory();
      if (typeof schedulePoll === 'function') schedulePoll(false);
    }

    function closeSessionsModal() {
      const modal = document.getElementById('sessionsModal');
      if (modal) modal.classList.remove('open');
      if (typeof schedulePoll === 'function') schedulePoll(false);
    }

    function fmtSessionWhen(ms) {
      const dt = new Date(Number(ms) || 0);
      if (isNaN(dt.getTime()) || !ms) return '--';
      return `${String(dt.getDate()).padStart(2, '0')}/${String(dt.getMonth() + 1).padStart(2, '0')} ${String(dt.getHours()).padStart(2, '0')}:${String(dt.getMinutes()).padStart(2, '0')}`;
    }

    async function loadSessionsHistory() {
      const list = document.getElementById('sessionsList');
      if (!list) return;
      try {
        const res = await apiFetch('/api/sessions', { cache: 'no-store' });
        const d = await res.json();
        const arr = (d && Array.isArray(d.sessions)) ? d.sessions : [];
        if (!arr.length) {
          list.innerHTML = '<div class="empty-state"><div class="empty-state-title">Sin sesiones registradas</div><div class="empty-state-sub">Se guardan solas al terminar un juego (mín. 20 s).</div></div>';
          return;
        }
        list.innerHTML = arr.map(s => {
          const gRaw = String(s.game || 'Juego');
          const g = escMd(gRaw);
          const endedAt = Number(s.endedAt) || 0;
          const dur = fmtSessionDuration((Number(s.durationSec) || 0) * 1000);
          const gpuT = Number(s.peakGpuTemp) > 0 ? Math.round(s.peakGpuTemp) + '°' : '--';
          const cpuT = Number(s.peakCpuTemp) > 0 ? Math.round(s.peakCpuTemp) + '°' : '--';
          return `<div class="sess-row" data-ended-at="${endedAt}" data-game="${g}">
            <div class="sess-row-top"><span class="sess-game">${g}</span><span class="sess-when">${escMd(fmtSessionWhen(s.endedAt))} · ${escMd(dur)}</span></div>
            <div class="sess-stats">
              <div class="sess-stat"><b class="fps">${Math.round(Number(s.avgFps) || 0)}</b><span>FPS prom</span></div>
              <div class="sess-stat"><b class="fps">${Math.round(Number(s.low1Fps) || 0)}</b><span>1% low</span></div>
              <div class="sess-stat"><b class="temp">${gpuT}</b><span>GPU pico</span></div>
              <div class="sess-stat"><b class="temp">${cpuT}</b><span>CPU pico</span></div>
            </div>
            <div class="sess-del-confirm" onclick="event.stopPropagation()">
              <span class="sess-del-txt">¿Eliminar esta sesión?</span>
              <div class="sess-del-actions">
                <button type="button" class="sess-del-btn cancel" onclick="cancelSessionDelete(this, event)">Cancelar</button>
                <button type="button" class="sess-del-btn danger" onclick="confirmSessionDelete(this, event)">Eliminar</button>
              </div>
            </div>
          </div>`;
        }).join('');
        bindSessionRowLongPress(list);
      } catch (e) {
        list.innerHTML = '<div class="empty-state"><div class="empty-state-title">Sin conexión con la PC</div></div>';
      }
    }

    function bindSessionRowLongPress(list) {
      if (!list) return;
      list.querySelectorAll('.sess-row').forEach(row => {
        bindLongPress(row, {
          key: 'sessionRow',
          duration: 550,
          moveThreshold: 10,
          pressClass: 'is-pressing',
          pressDelay: 0,
          ignoreSelector: '.sess-del-confirm',
          suppressClick: true,
          onLongPress: () => {
            nativeVibrate('default', [28]);
            list.querySelectorAll('.sess-row.confirm-del').forEach(other => {
              if (other !== row) other.classList.remove('confirm-del');
            });
            row.classList.add('confirm-del');
          }
        });
      });
    }

    function cancelSessionDelete(btnEl, ev) {
      if (ev && ev.stopPropagation) ev.stopPropagation();
      const row = btnEl && btnEl.closest ? btnEl.closest('.sess-row') : null;
      if (row) row.classList.remove('confirm-del');
    }

    async function confirmSessionDelete(btnEl, ev) {
      if (ev && ev.stopPropagation) ev.stopPropagation();
      const row = btnEl && btnEl.closest ? btnEl.closest('.sess-row') : null;
      if (!row) return;
      const endedAt = row.getAttribute('data-ended-at') || '0';
      const game = row.getAttribute('data-game') || '';
      if (btnEl) btnEl.disabled = true;
      try {
        const res = await apiFetch('/api/sessions/delete?endedAt=' + encodeURIComponent(endedAt) + '&game=' + encodeURIComponent(game), { method: 'POST' });
        const d = await res.json();
        if (d && d.ok) {
          showToast('Sesión eliminada', 'success');
          loadSessionsHistory();
        } else {
          showToast((d && d.error) ? d.error : 'No se pudo eliminar la sesión', 'error');
          if (btnEl) btnEl.disabled = false;
        }
      } catch (e) {
        showToast('No se pudo eliminar la sesión', 'error');
        if (btnEl) btnEl.disabled = false;
      }
    }

    async function clearSessionsHistory() {
      try {
        await apiFetch('/api/sessions/clear', { method: 'POST' });
        showToast('Historial borrado');
      } catch (e) {
        showToast('No se pudo borrar el historial');
      }
      loadSessionsHistory();
    }

    // ==================== HARDWARE ALERTS (CPU/GPU TEMP, LOW DISK) ====================
    const hwAlertLast = {};
    const btBattAlertState = {};
    let hwAlertTimer = null;

    function dismissHwAlert() {
      clearTimeout(hwAlertTimer);
      hwAlertTimer = null;
      const b = document.getElementById('hwAlertBanner');
      if (b) b.classList.remove('show');
    }

    function showHwAlert(msg) {
      const b = document.getElementById('hwAlertBanner');
      const m = document.getElementById('hwAlertMsg');
      if (!b || !m) return;
      m.textContent = msg;
      b.classList.add('show');
      nativeVibrate('low20', [220, 110, 220]);
      clearTimeout(hwAlertTimer);
      hwAlertTimer = setTimeout(dismissHwAlert, 10000);
    }

    function checkBluetoothBatteryAlerts(d) {
      if (hwAlertCfg && hwAlertCfg.enabled === false) return;
      if (!d || !Array.isArray(d.btBatteries)) return;
      for (let i = 0; i < d.btBatteries.length; i++) {
        const dev = d.btBatteries[i];
        if (!dev) continue;
        const key = dev.mac || dev.name;
        if (!key) continue;
        const pct = Math.round(Number(dev.battery));
        if (isNaN(pct) || pct < 0 || pct > 100) continue;
        let st = btBattAlertState[key];
        if (!st) {
          st = { low20: false, crit10: false };
          btBattAlertState[key] = st;
        }
        const name = dev.name || 'Dispositivo Bluetooth';
        if (dev.charging === true) {
          st.low20 = false;
          st.crit10 = false;
          continue;
        }
        if (pct <= 10 && !st.crit10) {
          st.crit10 = true;
          st.low20 = true;
          showHwAlert('⚠️ ' + name + ': batería crítica (' + pct + '%)');
        } else if (pct <= 20 && !st.low20) {
          st.low20 = true;
          showHwAlert('🔋 ' + name + ': batería baja (' + pct + '%)');
        }
        if (pct >= 26) {
          st.low20 = false;
          st.crit10 = false;
        }
      }
    }

    let lastRemoteHwTestSeq = -1;

    function checkHardwareAlerts(d) {
      checkBluetoothBatteryAlerts(d);
      if (d && d.remoteHwTestAlert && typeof d.remoteHwTestAlert.seq === 'number') {
        const seq = d.remoteHwTestAlert.seq;
        if (lastRemoteHwTestSeq < 0) {
          lastRemoteHwTestSeq = seq;
        } else if (seq > lastRemoteHwTestSeq) {
          lastRemoteHwTestSeq = seq;
          showHwAlert(d.remoteHwTestAlert.msg || '🔔 Alerta de prueba desde Mando');
        }
      }
      const cfg = hwAlertCfg;
      if (!cfg || !cfg.enabled || !d) return;
      const now = Date.now();
      const fire = (key, msg) => {
        if (now - (hwAlertLast[key] || 0) < 300000) return;
        hwAlertLast[key] = now;
        showHwAlert(msg);
      };
      if (d.cpu && d.cpu.temp !== null && cfg.cpuTempC > 0 && Number(d.cpu.temp) >= cfg.cpuTempC) {
        fire('cpu', `\u{1F321}\uFE0F CPU a ${Math.round(d.cpu.temp)}°C (límite ${cfg.cpuTempC}°C)`);
      }
      if (d.gpu && d.gpu.temp !== null && cfg.gpuTempC > 0 && Number(d.gpu.temp) >= cfg.gpuTempC) {
        fire('gpu', `\u{1F321}\uFE0F GPU a ${Math.round(d.gpu.temp)}°C (límite ${cfg.gpuTempC}°C)`);
      }
      if (Array.isArray(d.disks) && cfg.diskLowGB > 0) {
        d.disks.forEach(dk => {
          if (dk && typeof dk.freeGB === 'number' && dk.freeGB < cfg.diskLowGB) {
            fire('disk_' + dk.drive, `\u{1F4BE} Disco ${dk.drive} con poco espacio: ${Math.round(dk.freeGB)} GB libres`);
          }
        });
      }
    }

    // ==================== LAUNCHER ACTIVE INDICATORS (GAMES MODAL) ====================
    function updateLauncherIndicators(apps) {
      const modal = document.getElementById('gamesModal');
      if (!modal || !modal.classList.contains('open')) return;
      document.querySelectorAll('#gamesModal .gl-btn[data-app]').forEach(btn => {
        const k = btn.getAttribute('data-app');
        btn.classList.toggle('is-active', !!(apps && apps[k]));
      });
    }

    let lastRunningGamesModalSig = '';

    function updateRunningGameIndicators(runningGames) {
      const next = new Set();
      if (Array.isArray(runningGames)) {
        runningGames.forEach(item => {
          if (item && item.id) next.add(String(item.id));
        });
      }
      runningGameIdSet = next;
      const modal = document.getElementById('gamesModal');
      if (!modal || !modal.classList.contains('open')) return;
      const orderSig = (typeof runningGamesOrder !== 'undefined' && Array.isArray(runningGamesOrder))
        ? runningGamesOrder.map(x => String(x.id || '')).join(',')
        : Array.from(next).sort().join(',');
      if (orderSig !== lastRunningGamesModalSig) {
        lastRunningGamesModalSig = orderSig;
        renderGamesView();
        return;
      }
      document.querySelectorAll('#gamesScroll .game-card[data-game-id]').forEach(card => {
        const gid = card.getAttribute('data-game-id');
        card.classList.toggle('is-running', !!(gid && runningGameIdSet.has(gid)));
      });
    }

    // ==================== FEATURE #11: AUTOMATIC PHONE PREFS BACKUP ====================
    const PREFS_BACKUP_KEYS = [
      FAV_TEAMS_KEY,
      FUTBOL_TAB_KEY,
      FUTBOL_AUTO_KEY,
      HIDDEN_MATCHES_KEY,
      WATCHED_MATCHES_KEY,
      UNWATCHED_AUTO_KEY,
      MD_SUBS_KEY,
      GEO_CACHE_KEY,
      GAMES_FAV_KEY,
      AC_STATE_KEY,
      HW_AUTO_CURVE_KEY,
      'mando_player_collapsed_v1',
      'mando_voice_proximity_v1'
    ];
    const PREFS_UPDATED_AT_KEY = 'mando_prefs_updated_at';
    let prefsBackupLoadedOnce = false;
    let prefsBackupInFlight = false;
    let prefsBackupUploadTimer = null;

    function collectTrackedPhonePrefs() {
      const prefs = {};
      PREFS_BACKUP_KEYS.forEach(k => {
        try {
          const v = localStorage.getItem(k);
          if (v !== null) prefs[k] = v;
        } catch (e) {}
      });
      return prefs;
    }

    async function uploadPrefsBackupNow() {
      try {
        const updatedAt = Date.now();
        try { localStorage.setItem(PREFS_UPDATED_AT_KEY, String(updatedAt)); } catch (e) {}
        const payload = {
          updatedAt: updatedAt,
          prefs: collectTrackedPhonePrefs()
        };
        await apiFetch('/api/prefs/backup', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify(payload)
        });
      } catch (e) {}
    }

    function schedulePrefsBackupUpload() {
      try { localStorage.setItem(PREFS_UPDATED_AT_KEY, String(Date.now())); } catch (e) {}
      if (pcOfflineMode) return;
      clearTimeout(prefsBackupUploadTimer);
      prefsBackupUploadTimer = setTimeout(() => {
        uploadPrefsBackupNow();
      }, 5000);
    }

    async function syncPrefsBackupOnConnect() {
      if (prefsBackupLoadedOnce || prefsBackupInFlight || pcOfflineMode) return;
      prefsBackupInFlight = true;
      try {
        const res = await apiFetch('/api/prefs/backup', { cache: 'no-store' });
        if (!res.ok) return;
        const remote = await res.json();
        prefsBackupLoadedOnce = true;
        const localUpdated = parseInt(localStorage.getItem(PREFS_UPDATED_AT_KEY) || '0', 10) || 0;
        const localPrefs = collectTrackedPhonePrefs();
        const localEmpty = Object.keys(localPrefs).length === 0;

        if (remote && remote.exists !== false && remote.prefs && typeof remote.prefs === 'object') {
          const remoteUpdated = Number(remote.updatedAt || 0);
          if (localEmpty || remoteUpdated > localUpdated) {
            let changed = false;
            PREFS_BACKUP_KEYS.forEach(k => {
              if (Object.prototype.hasOwnProperty.call(remote.prefs, k) && typeof remote.prefs[k] === 'string') {
                if (localStorage.getItem(k) !== remote.prefs[k]) {
                  try { localStorage.setItem(k, remote.prefs[k]); changed = true; } catch (e) {}
                }
              }
            });
            try { localStorage.setItem(PREFS_UPDATED_AT_KEY, String(remoteUpdated)); } catch (e) {}
            if (changed) {
              configuredFavTeams = loadConfiguredFavTeams();
              configuredFavTeamsNorm = configuredFavTeams.map(normTeamText).filter(Boolean);
              hiddenMatchesByTab = loadHiddenMatchesByTab();
              acState = loadAcState();
              renderAcRemoteUI();
              try {
                const rawTab = localStorage.getItem(FUTBOL_TAB_KEY);
                const validTabs = (typeof ALL_FUTBOL_TABS !== 'undefined' && Array.isArray(ALL_FUTBOL_TABS))
                  ? ALL_FUTBOL_TABS : ['arg', 'boca', 'selecciones', 'europa', 'otros', 'torneos'];
                const nextTab = validTabs.includes(rawTab) ? rawTab : 'arg';
                if (typeof selectFutbolTab === 'function') selectFutbolTab(nextTab, false);
                else activeFutbolTab = nextTab;
              } catch (e) {}
              try {
                autoRotateOn = (localStorage.getItem(FUTBOL_AUTO_KEY) === '1');
                if (typeof syncAutoRotateUI === 'function') syncAutoRotateUI();
              } catch (e) {}
              try {
                const rawW = JSON.parse(localStorage.getItem(WATCHED_MATCHES_KEY) || '[]');
                watchedMatchIds.clear();
                if (Array.isArray(rawW)) rawW.slice(-30).forEach(x => watchedMatchIds.add(String(x)));
              } catch (e) {}
              try {
                const rawU = JSON.parse(localStorage.getItem(UNWATCHED_AUTO_KEY) || '[]');
                unwatchedAutoMatchIds.clear();
                if (Array.isArray(rawU)) rawU.slice(-40).forEach(x => unwatchedAutoMatchIds.add(String(x)));
              } catch (e) {}
              try {
                const rawSub = localStorage.getItem(MD_SUBS_KEY);
                mdShowSubs = (rawSub === null ? true : rawSub === '1');
              } catch (e) {}
              favoriteGameIds = loadFavoriteGameIds();
              if (typeof renderGamesView === 'function') {
                const gm = document.getElementById('gamesModal');
                if (gm && gm.classList.contains('open')) renderGamesView();
              }
              if (typeof syncPlayerCollapsedFromStorage === 'function') syncPlayerCollapsedFromStorage();
              if (typeof syncVoiceTriggersFromStorage === 'function') syncVoiceTriggersFromStorage();
              try {
                const rawCurve = parseFloat(localStorage.getItem(HW_AUTO_CURVE_KEY));
                if (!isNaN(rawCurve) && rawCurve >= 0.25 && rawCurve <= 1.4) {
                  autoBrightnessScale = Math.round(rawCurve * 20) / 20;
                  applyNativeAutoCurve(autoBrightnessScale);
                  syncHwBrightnessUI();
                }
              } catch (e) {}
              if (typeof syncMdWatchBtnUI === 'function') syncMdWatchBtnUI();
              if (typeof lastWidgetsData !== 'undefined' && lastWidgetsData && typeof renderFutbolSection === 'function') {
                renderFutbolSection(lastWidgetsData);
              }
            }
            return;
          }
        }
        if (!localEmpty) {
          schedulePrefsBackupUpload();
        }
      } catch (e) {
      } finally {
        prefsBackupInFlight = false;
      }
    }

    // ==================== TEMPERATURE HISTORY (MAINTENANCE) ====================
    let thSensor = 'both';
    let thPeriod = 'recent';
    let thData = null;
    const thVisibleTiers = { idle: true, medium: true, high: true };
    let thClearArmed = false;
    let thClearTimer = null;

    const TH_TIER_META = {
      idle:   { label: 'Reposo', color: '#4DB388', hint: '<15%' },
      medium: { label: 'Medio',  color: '#D49B4B', hint: '15–49%' },
      high:   { label: 'Alto',   color: '#E57B84', hint: '≥50%' }
    };

    const TH_PERIOD_NAMES = {
      monthly: 'Mes',
      weekly: 'Semana',
      daily: 'Día',
      recent: '5m'
    };

    function openTempDataModal() {
      const modal = document.getElementById('tempDataModal');
      if (!modal) return;
      thClearArmed = false;
      clearTimeout(thClearTimer);
      const cb = document.getElementById('thClearBtn');
      if (cb) cb.textContent = 'Limpiar';
      const titleEl = document.getElementById('thDataTitle');
      if (titleEl) {
        const pLbl = TH_PERIOD_NAMES[thPeriod] || thPeriod;
        const sLbl = thSensor === 'both' ? 'Ambos' : thSensor.toUpperCase();
        titleEl.textContent = 'Datos · ' + pLbl + ' · ' + sLbl;
      }
      if (thData) renderTempHistoryTableOnly();
      modal.classList.add('open');
    }

    function closeTempDataModal() {
      const modal = document.getElementById('tempDataModal');
      if (modal) modal.classList.remove('open');
      thClearArmed = false;
      clearTimeout(thClearTimer);
      const cb = document.getElementById('thClearBtn');
      if (cb) cb.textContent = 'Limpiar';
    }

    function openTempHistoryModal(sensor) {
      thSensor = (sensor === 'gpu' || sensor === 'cpu' || sensor === 'both') ? sensor : 'both';
      const modal = document.getElementById('tempHistoryModal');
      if (!modal) return;
      closeTempDataModal();
      syncTempHistoryPills();
      modal.classList.add('open');
      loadTempHistory(true);
    }

    function closeTempHistoryModal() {
      const modal = document.getElementById('tempHistoryModal');
      if (modal) modal.classList.remove('open');
      closeTempDataModal();
    }

    function syncTempHistoryPills() {
      document.querySelectorAll('#tempHistoryModal .th-pill[data-sensor]').forEach(b => {
        b.classList.toggle('active', b.getAttribute('data-sensor') === thSensor);
      });
      document.querySelectorAll('#tempHistoryModal .th-pill[data-period]').forEach(b => {
        b.classList.toggle('active', b.getAttribute('data-period') === thPeriod);
      });
    }

    function setTempHistorySensor(sensor) {
      if (sensor !== 'both' && sensor !== 'cpu' && sensor !== 'gpu') return;
      thSensor = sensor;
      syncTempHistoryPills();
      renderTempHistory();
    }

    function setTempHistoryPeriod(period) {
      if (period !== 'monthly' && period !== 'weekly' && period !== 'daily' && period !== 'recent') return;
      thPeriod = period;
      syncTempHistoryPills();
      renderTempHistory();
    }

    function toggleTempHistoryTier(tier) {
      if (!Object.prototype.hasOwnProperty.call(thVisibleTiers, tier)) return;
      const activeCount = (thVisibleTiers.idle ? 1 : 0) + (thVisibleTiers.medium ? 1 : 0) + (thVisibleTiers.high ? 1 : 0);
      if (thVisibleTiers[tier] && activeCount <= 1) return;
      thVisibleTiers[tier] = !thVisibleTiers[tier];
      renderTempHistory();
    }

    let _thResizeRaf = null;
    window.addEventListener('resize', () => {
      if (_thResizeRaf) return;
      _thResizeRaf = requestAnimationFrame(() => {
        _thResizeRaf = null;
        const modal = document.getElementById('tempHistoryModal');
        if (modal && modal.classList.contains('open') && thData) {
          renderTempHistory();
        }
      });
    });

    async function loadTempHistory(deferRaf) {
      const chart = document.getElementById('thChartWrap');
      const table = document.getElementById('thTableWrap');
      if (!thData && chart) {
        chart.innerHTML = '<div class="sk-stack"><div class="sk-line lg"></div><div class="sk-line"></div><div class="sk-line sm"></div></div>';
      }
      try {
        const res = await apiFetch('/api/temps/history', { cache: 'no-store' });
        const d = await res.json();
        if (d && d.ok) {
          thData = d;
          if (deferRaf) {
            requestAnimationFrame(() => { if (thData) renderTempHistory(); });
          } else {
            renderTempHistory();
          }
        } else if (chart) {
          chart.innerHTML = '<div class="th-empty">No se pudo leer el historial térmico.</div>';
        }
      } catch (e) {
        if (chart) chart.innerHTML = '<div class="th-empty">Sin conexión con la PC</div>';
        if (table) table.innerHTML = '';
      }
    }

    function fmtThTemp(v) {
      return (typeof v === 'number' && !isNaN(v) && v > 0) ? (v.toFixed(1).replace(/\.0$/, '') + '°') : '--';
    }

    function layoutThEndLabels(labels, minY, maxY, minGap) {
      if (!labels.length) return labels;
      labels.sort((a, b) => a.y - b.y);
      for (let i = 1; i < labels.length; i++) {
        if (labels[i].y - labels[i - 1].y < minGap) {
          labels[i].y = labels[i - 1].y + minGap;
        }
      }
      if (labels[labels.length - 1].y > maxY) {
        labels[labels.length - 1].y = maxY;
        for (let i = labels.length - 2; i >= 0; i--) {
          if (labels[i + 1].y - labels[i].y < minGap) {
            labels[i].y = labels[i + 1].y - minGap;
          }
        }
      }
      for (let i = 0; i < labels.length; i++) {
        if (labels[i].y < minY) labels[i].y = minY;
      }
      return labels;
    }

    function getThChartSize(wrap) {
      const rect = wrap.getBoundingClientRect();
      const W = Math.max(280, Math.round((rect.width || 620) - 12));
      const H = Math.max(120, Math.round((rect.height || 210) - 8));
      return { W, H };
    }

    function renderTempHistoryChart(items, sensorMode) {
      const wrap = document.getElementById('thChartWrap');
      if (!wrap) return;
      const showGpu = (sensorMode === 'both' || sensorMode === 'gpu');
      const showCpu = (sensorMode === 'both' || sensorMode === 'cpu');
      const abOn = !!(lastStatsData && lastStatsData.afterburner);

      if (!items || !items.length) {
        wrap.innerHTML = '<div class="empty-state"><div class="empty-state-title">Sin mediciones todavía</div><div class="empty-state-sub">Se guarda una cada 5 min o usá el botón de muestreo manual.</div></div>';
        return;
      }

      const tiers = ['idle', 'medium', 'high'].filter(t => thVisibleTiers[t]);
      let minV = Infinity, maxV = -Infinity;
      let totalPoints = 0;

      const sz = getThChartSize(wrap);
      const W = sz.W, H = sz.H;
      const pL = 34, pR = 40, pT = 14, pB = 22;

      if (thPeriod === 'recent') {
        const ordered = items.slice().reverse();
        ordered.forEach(s => {
          const gTr = s.gpuTier || s.tier || 'medium';
          const cTr = s.cpuTier || s.tier || 'medium';
          if (showGpu && typeof s.gpuTemp === 'number' && s.gpuTemp > 0 && thVisibleTiers[gTr]) {
            if (s.gpuTemp < minV) minV = s.gpuTemp;
            if (s.gpuTemp > maxV) maxV = s.gpuTemp;
            totalPoints++;
          }
          if (showCpu && typeof s.cpuTemp === 'number' && s.cpuTemp > 0 && thVisibleTiers[cTr]) {
            if (s.cpuTemp < minV) minV = s.cpuTemp;
            if (s.cpuTemp > maxV) maxV = s.cpuTemp;
            totalPoints++;
          }
        });
        if (totalPoints === 0) {
          wrap.innerHTML = '<div class="th-empty">' + (sensorMode === 'cpu' && !abOn ? 'Sin lecturas de CPU · Abrí MSI Afterburner' : 'Sin lecturas para los filtros activos.') + '</div>';
          return;
        }

        const lo = Math.floor((minV - 3) / 5) * 5;
        const hi = Math.ceil((maxV + 3) / 5) * 5;
        const spanY = Math.max(5, hi - lo);
        const spanX = Math.max(1, ordered.length - 1);
        const toX = (i) => ordered.length === 1 ? (W + pL - pR) / 2 : pL + (i / spanX) * (W - pL - pR);
        const toY = (v) => pT + (1 - (v - lo) / spanY) * (H - pT - pB);

        let svg = '';
        [lo, lo + spanY / 2, hi].forEach(gv => {
          const y = toY(gv).toFixed(1);
          svg += `<line x1="${pL}" y1="${y}" x2="${W - pR}" y2="${y}" stroke="#2A2F3A" stroke-dasharray="3,3"/>`;
          svg += `<text x="${pL - 6}" y="${(parseFloat(y) + 4).toFixed(1)}" fill="#8B94A6" font-size="10.5" text-anchor="end">${Math.round(gv)}°</text>`;
        });

        const spansMultiDay = ordered.length > 1 && ordered[0].date && ordered[ordered.length - 1].date && ordered[0].date !== ordered[ordered.length - 1].date;
        const xStep = Math.max(1, Math.ceil(ordered.length / 8));
        ordered.forEach((s, i) => {
          if (i % xStep === 0 || i === ordered.length - 1) {
            let lbl = s.time || '';
            if (spansMultiDay && s.date && s.date.length >= 10) {
              lbl = s.date.slice(8, 10) + '/' + s.date.slice(5, 7) + ' ' + (s.time || '');
            }
            svg += `<text x="${toX(i).toFixed(1)}" y="${H - 5}" fill="#8B94A6" font-size="10" text-anchor="middle">${escMd(lbl)}</text>`;
          }
        });

        const dense = ordered.length > 80;
        const dotStep = dense ? Math.max(1, Math.ceil(ordered.length / 80)) : 1;
        const dotR = dense ? '2.4' : '4.2';

        const endLabels = [];
        const drawRecentSensor = (isGpu) => {
          const tempKey = isGpu ? 'gpuTemp' : 'cpuTemp';
          const tierKey = isGpu ? 'gpuTier' : 'cpuTier';
          const lineCol = isGpu ? '#5A9BF6' : '#A6AEBD';
          const dash = isGpu ? '' : ' stroke-dasharray="5,3"';
          const pts = [];
          let dots = '';
          let lastPt = null;
          ordered.forEach((s, i) => {
            const v = s[tempKey];
            const tr = s[tierKey] || s.tier || 'medium';
            if (typeof v === 'number' && v > 0 && thVisibleTiers[tr]) {
              const x = toX(i);
              const y = toY(v);
              const tierCol = (TH_TIER_META[tr] && TH_TIER_META[tr].color) || '#5A9BF6';
              pts.push(`${x.toFixed(1)},${y.toFixed(1)}`);
              if (!dense || i % dotStep === 0 || i === ordered.length - 1) {
                dots += `<circle cx="${x.toFixed(1)}" cy="${y.toFixed(1)}" r="${dotR}" fill="${tierCol}" stroke="${isGpu ? '#111317' : '#A6AEBD'}" stroke-width="1.3"/>`;
              }
              lastPt = { x, y };
            }
          });
          if (pts.length >= 2) {
            svg += `<polyline fill="none" stroke="${lineCol}" stroke-width="2.2" stroke-linejoin="round" stroke-linecap="round"${dash} points="${pts.join(' ')}"/>`;
          }
          svg += dots;
          if (lastPt) {
            endLabels.push({ x: lastPt.x + 8, y: lastPt.y + 4, text: isGpu ? 'GPU' : 'CPU', color: isGpu ? '#78B0F8' : '#A6AEBD' });
          }
        };

        if (showGpu) drawRecentSensor(true);
        if (showCpu) drawRecentSensor(false);

        layoutThEndLabels(endLabels, pT + 8, H - pB - 2, 13).forEach(lb => {
          svg += `<text x="${Math.min(W - 4, lb.x).toFixed(1)}" y="${lb.y.toFixed(1)}" fill="${lb.color}" font-size="10.5" font-weight="600">${lb.text}</text>`;
        });

        wrap.innerHTML = `<svg width="${W}" height="${H}" viewBox="0 0 ${W} ${H}">${svg}</svg>`;
        return;
      }

      // Aggregated views: monthly / weekly / daily
      items.forEach(it => {
        tiers.forEach(t => {
          if (showGpu) {
            const gv = it[t] && it[t].gpu;
            if (typeof gv === 'number' && gv > 0) {
              if (gv < minV) minV = gv;
              if (gv > maxV) maxV = gv;
              totalPoints++;
            }
          }
          if (showCpu) {
            const cv = it[t] && it[t].cpu;
            if (typeof cv === 'number' && cv > 0) {
              if (cv < minV) minV = cv;
              if (cv > maxV) maxV = cv;
              totalPoints++;
            }
          }
        });
      });

      if (totalPoints === 0) {
        wrap.innerHTML = '<div class="th-empty">' + (sensorMode === 'cpu' && !abOn ? 'Sin lecturas de CPU · Abrí MSI Afterburner' : 'Sin lecturas para los filtros activos.') + '</div>';
        return;
      }

      const lo = Math.floor((minV - 3) / 5) * 5;
      const hi = Math.ceil((maxV + 3) / 5) * 5;
      const spanY = Math.max(5, hi - lo);
      const spanX = Math.max(1, items.length - 1);
      const toX = (i) => items.length === 1 ? (W + pL - pR) / 2 : pL + (i / spanX) * (W - pL - pR);
      const toY = (v) => pT + (1 - (v - lo) / spanY) * (H - pT - pB);

      let svg = '';
      [lo, lo + spanY / 2, hi].forEach(gv => {
        const y = toY(gv).toFixed(1);
        svg += `<line x1="${pL}" y1="${y}" x2="${W - pR}" y2="${y}" stroke="#2A2F3A" stroke-dasharray="3,3"/>`;
        svg += `<text x="${pL - 6}" y="${(parseFloat(y) + 4).toFixed(1)}" fill="#8B94A6" font-size="10.5" text-anchor="end">${Math.round(gv)}°</text>`;
      });

      const xStep = Math.max(1, Math.ceil(items.length / 8));
      items.forEach((it, i) => {
        if (i % xStep === 0 || i === items.length - 1) {
          svg += `<text x="${toX(i).toFixed(1)}" y="${H - 5}" fill="#8B94A6" font-size="10" text-anchor="middle">${escMd(it.label || it.key || '')}</text>`;
        }
      });

      const endLabels = [];
      tiers.forEach(t => {
        const tierCol = TH_TIER_META[t].color;
        const drawTierSensor = (sensorKey, isGpu) => {
          const pts = [];
          let circles = '';
          let lastPt = null;
          items.forEach((it, i) => {
            const v = it[t] && it[t][sensorKey];
            if (typeof v === 'number' && v > 0) {
              const x = toX(i);
              const y = toY(v);
              pts.push(`${x.toFixed(1)},${y.toFixed(1)}`);
              circles += `<circle cx="${x.toFixed(1)}" cy="${y.toFixed(1)}" r="4.2" fill="${tierCol}" stroke="${isGpu ? '#111317' : '#A6AEBD'}" stroke-width="1.4"/>`;
              lastPt = { x, y };
            }
          });
          if (pts.length >= 2) {
            const dash = isGpu ? '' : ' stroke-dasharray="5,3"';
            const op = isGpu ? '1' : '0.9';
            svg += `<polyline fill="none" stroke="${tierCol}" stroke-opacity="${op}" stroke-width="${isGpu ? '2.3' : '2.0'}" stroke-linejoin="round" stroke-linecap="round"${dash} points="${pts.join(' ')}"/>`;
          }
          svg += circles;
          if (lastPt) {
            endLabels.push({ x: lastPt.x + 8, y: lastPt.y + 4, text: isGpu ? 'GPU' : 'CPU', color: isGpu ? '#78B0F8' : '#A6AEBD' });
          }
        };

        if (showGpu) drawTierSensor('gpu', true);
        if (showCpu) drawTierSensor('cpu', false);
      });

      layoutThEndLabels(endLabels, pT + 8, H - pB - 2, 13).forEach(lb => {
        svg += `<text x="${Math.min(W - 4, lb.x).toFixed(1)}" y="${lb.y.toFixed(1)}" fill="${lb.color}" font-size="10.2" font-weight="600">${lb.text}</text>`;
      });

      wrap.innerHTML = `<svg width="${W}" height="${H}" viewBox="0 0 ${W} ${H}">${svg}</svg>`;
    }

    function getActiveTempHistoryList() {
      if (!thData) return [];
      return thPeriod === 'monthly' ? (thData.monthly || [])
           : thPeriod === 'weekly'  ? (thData.weekly || [])
           : thPeriod === 'daily'   ? (thData.daily || [])
           : (thData.recent || []);
    }

    function renderTempHistoryTableOnly() {
      const tblEl = document.getElementById('thTableWrap');
      if (!tblEl) return;
      const list = getActiveTempHistoryList();
      if (!list.length) {
        tblEl.innerHTML = '<div class="th-empty">Sin datos registrados aún.</div>';
        return;
      }
      if (thPeriod === 'recent') {
        const rows = list.map(s => {
          const cTier = s.cpuTier || s.tier || 'medium';
          const gTier = s.gpuTier || s.tier || 'medium';
          const cMeta = TH_TIER_META[cTier] || TH_TIER_META.medium;
          const gMeta = TH_TIER_META[gTier] || TH_TIER_META.medium;
          const dtShort = s.date ? s.date.slice(8, 10) + '/' + s.date.slice(5, 7) + ' ' : '';
          const cLoad = (typeof s.cpuLoad === 'number' && s.cpuLoad >= 0) ? `<span class="th-sub">(${Math.round(s.cpuLoad)}%)</span>` : '';
          const gLoad = (typeof s.gpuLoad === 'number' && s.gpuLoad >= 0) ? `<span class="th-sub">(${Math.round(s.gpuLoad)}%)</span>` : '';
          return `<tr>
            <td>${escMd(dtShort + (s.time || ''))}</td>
            <td>${fmtThTemp(s.gpuTemp)}${gLoad} <span class="th-tier-badge ${escMd(gTier)}">${gMeta.label}</span></td>
            <td>${fmtThTemp(s.cpuTemp)}${cLoad} <span class="th-tier-badge ${escMd(cTier)}">${cMeta.label}</span></td>
          </tr>`;
        }).join('');
        tblEl.innerHTML = `<table class="th-table"><thead><tr><th>Fecha</th><th>GPU (carga indep.)</th><th>CPU (carga indep.)</th></tr></thead><tbody>${rows}</tbody></table>`;
      } else {
        const rev = list.slice().reverse();
        const unitLbl = thPeriod === 'daily' ? 'n' : 'd';
        const rows = rev.map(it => {
          const cell = (t) => {
            const o = it[t];
            if (!o) return '<span style="color:#6C7688;">--</span>';
            if (thSensor === 'both') {
              const hasG = (typeof o.gpu === 'number' && o.gpu > 0);
              const hasC = (typeof o.cpu === 'number' && o.cpu > 0);
              if (!hasG && !hasC) return '<span style="color:#6C7688;">--</span>';
              return `<span class="th-g">G ${fmtThTemp(hasG ? o.gpu : null)}</span> <span style="color:#6C7688;">/</span> <span class="th-c">C ${fmtThTemp(hasC ? o.cpu : null)}</span>`;
            }
            const maxKey = thSensor === 'cpu' ? 'cpuMax' : 'gpuMax';
            if (typeof o[thSensor] !== 'number' || o[thSensor] <= 0) return '<span style="color:#6C7688;">--</span>';
            const mx = (typeof o[maxKey] === 'number' && o[maxKey] > 0) ? `<span class="th-sub">máx ${Math.round(o[maxKey])}° · ${o.cnt}${unitLbl}</span>` : '';
            return `${fmtThTemp(o[thSensor])}${mx}`;
          };
          return `<tr>
            <td>${escMd(it.label || it.key)}</td>
            <td style="color:#4DB388;">${cell('idle')}</td>
            <td style="color:#D49B4B;">${cell('medium')}</td>
            <td style="color:#E57B84;">${cell('high')}</td>
          </tr>`;
        }).join('');
        tblEl.innerHTML = `<table class="th-table"><thead><tr><th>${thPeriod === 'monthly' ? 'Mes' : (thPeriod === 'weekly' ? 'Semana' : 'Día')}</th><th>Reposo</th><th>Medio</th><th>Alto</th></tr></thead><tbody>${rows}</tbody></table>`;
      }
    }

    function renderTempHistory() {
      if (!thData) return;
      const kpiEl = document.getElementById('thKpiStrip');
      const list = getActiveTempHistoryList();
      const kpiSource = (thPeriod === 'recent') ? (thData.monthly || []) : list;
      if (kpiEl) {
        kpiEl.innerHTML = ['idle', 'medium', 'high'].map(tier => {
          const meta = TH_TIER_META[tier];
          const offCls = thVisibleTiers[tier] ? '' : ' off';
          if (thSensor === 'both') {
            const gVals = kpiSource.map(x => x[tier] && x[tier].gpu).filter(v => typeof v === 'number' && v > 0);
            const cVals = kpiSource.map(x => x[tier] && x[tier].cpu).filter(v => typeof v === 'number' && v > 0);
            const gLatest = gVals.length ? gVals[gVals.length - 1] : null;
            const cLatest = cVals.length ? cVals[cVals.length - 1] : null;
            return `<button class="th-kpi ${tier}${offCls}" onclick="toggleTempHistoryTier('${tier}')">
              <span class="th-kpi-lbl"><span class="th-kpi-dot"></span>${meta.label}</span>
              <span class="th-kpi-dual"><span class="th-g">G ${fmtThTemp(gLatest)}</span><span style="color:#6C7688;">·</span><span class="th-c">C ${fmtThTemp(cLatest)}</span></span>
            </button>`;
          }
          const vals = kpiSource.map(x => x[tier] && x[tier][thSensor]).filter(v => typeof v === 'number' && v > 0);
          const latest = vals.length ? vals[vals.length - 1] : null;
          const first = vals.length >= 2 ? vals[0] : null;
          let deltaHtml = '<span class="th-kpi-delta">Base</span>';
          if (latest !== null && first !== null) {
            const diff = latest - first;
            const sign = diff > 0 ? '+' : '';
            const cls = diff >= 1.5 ? ' up' : (diff <= -1.5 ? ' down' : '');
            deltaHtml = `<span class="th-kpi-delta${cls}">${sign}${diff.toFixed(1)}°</span>`;
          }
          return `<button class="th-kpi ${tier}${offCls}" onclick="toggleTempHistoryTier('${tier}')">
            <span class="th-kpi-lbl"><span class="th-kpi-dot"></span>${meta.label}</span>
            <span style="display:flex; align-items:center; gap:5px;">
              <span class="th-kpi-val">${fmtThTemp(latest)}</span>
              ${deltaHtml}
            </span>
          </button>`;
        }).join('');
      }

      renderTempHistoryChart(list, thSensor);
      const dataModal = document.getElementById('tempDataModal');
      if (dataModal && dataModal.classList.contains('open')) {
        renderTempHistoryTableOnly();
      }
    }

    async function triggerManualTempSample() {
      const btn = document.getElementById('thSampleBtn');
      if (btn) { btn.disabled = true; btn.textContent = '…'; }
      try {
        const res = await apiFetch('/api/temps/sample', { method: 'POST' });
        const d = await res.json();
        if (d && d.ok) {
          showToast('Temperatura registrada');
          await loadTempHistory();
        } else {
          showToast((d && d.error) ? d.error : 'Sin lectura térmica');
        }
      } catch (e) {
        showToast('Sin conexión con la PC');
      } finally {
        if (btn) { btn.disabled = false; btn.innerHTML = MOD_SEARCH_SVG; }
      }
    }

    async function clearTempHistoryTwoStep() {
      const btn = document.getElementById('thClearBtn');
      if (!thClearArmed) {
        thClearArmed = true;
        if (btn) btn.textContent = '¿Seguro?';
        clearTimeout(thClearTimer);
        thClearTimer = setTimeout(() => {
          thClearArmed = false;
          if (btn) btn.textContent = 'Limpiar';
        }, 3500);
        return;
      }
      thClearArmed = false;
      clearTimeout(thClearTimer);
      if (btn) btn.textContent = 'Limpiar';
      try {
        await apiFetch('/api/temps/clear', { method: 'POST' });
        showToast('Historial térmico borrado');
        await loadTempHistory();
      } catch (e) {
        showToast('No se pudo borrar');
      }
    }

    // ==================== BLUETOOTH DEVICES MODAL ====================
    const BT_CATEGORY_SVGS = {
      audio: '<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.85" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M3 18v-6a9 9 0 0 1 18 0v6"/><path d="M21 19a2 2 0 0 1-2 2h-1a2 2 0 0 1-2-2v-3a2 2 0 0 1 2-2h3zM3 19a2 2 0 0 0 2 2h1a2 2 0 0 0 2-2v-3a2 2 0 0 0-2-2H3z"/></svg>',
      gamepad: '<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M6.4 6C4.5 6 3.2 7.5 2.7 9.7L1.7 15.2C1.3 17.3 2.5 19 4.4 19C5.6 19 6.5 18.1 7.2 16.9L8.4 14.9C9.4 14.6 10.6 14.5 12 14.5C13.4 14.5 14.6 14.6 15.6 14.9L16.8 16.9C17.5 18.1 18.4 19 19.6 19C21.5 19 22.7 17.3 22.3 15.2L21.3 9.7C20.8 7.5 19.5 6 17.6 6C16.1 6 15.2 6.6 14.6 6.8H9.4C8.8 6.6 7.9 6 6.4 6Z"/><rect x="9.6" y="7.2" width="4.8" height="2.2" rx="0.5" stroke-width="1.35"/><line x1="4.8" y1="10.2" x2="7.4" y2="10.2" stroke-width="1.65"/><line x1="6.1" y1="8.9" x2="6.1" y2="11.5" stroke-width="1.65"/><circle cx="17.9" cy="8.9" r="0.7" fill="currentColor" stroke="none"/><circle cx="17.9" cy="11.5" r="0.7" fill="currentColor" stroke="none"/><circle cx="16.6" cy="10.2" r="0.7" fill="currentColor" stroke="none"/><circle cx="19.2" cy="10.2" r="0.7" fill="currentColor" stroke="none"/><circle cx="9.2" cy="12.6" r="1.35" stroke-width="1.5"/><circle cx="14.8" cy="12.6" r="1.35" stroke-width="1.5"/></svg>',
      phone: '<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.85" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><rect x="6" y="2" width="12" height="20" rx="2"/><line x1="12" y1="18" x2="12.01" y2="18"/></svg>',
      input: '<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.85" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><rect x="2" y="5" width="20" height="14" rx="2"/><line x1="6" y1="9" x2="6.01" y2="9"/><line x1="10" y1="9" x2="10.01" y2="9"/><line x1="14" y1="9" x2="14.01" y2="9"/><line x1="18" y1="9" x2="18.01" y2="9"/><line x1="8" y1="14" x2="16" y2="14"/></svg>',
      device: '<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.85" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><polyline points="6.5 6.5 17.5 17.5 12 23 12 1 17.5 6.5 6.5 17.5"/></svg>'
    };
    let _btRadioOn = null;
    let _btReloadTimer = null;

    function _syncBtRadioBtn(radioOn) {
      _btRadioOn = (typeof radioOn === 'boolean') ? radioOn : null;
      const deckBt = document.getElementById('btn-bluetooth');
      if (deckBt && _btRadioOn !== null) {
        deckBt.classList.toggle('is-open', _btRadioOn);
      }
      const btn = document.getElementById('btRadioToggle');
      if (!btn) return;
      if (_btRadioOn === null) {
        btn.classList.remove('is-on');
        btn.textContent = '--';
        btn.title = 'Estado Bluetooth';
      } else {
        btn.classList.toggle('is-on', _btRadioOn);
        btn.textContent = _btRadioOn ? 'Activo' : 'Apagado';
        btn.title = _btRadioOn ? 'Apagar Bluetooth en la PC' : 'Encender Bluetooth en la PC';
      }
    }

    const BT_AUTO_REFRESH_MS = 4000;
    let _btScanOpen = false;
    let _btScanInFlight = false;
    let _btScanAbort = null;
    let _btLoadAbort = null;
    let _btLoadInFlight = false;
    let _btLoadSeq = 0;
    let _btAutoRefreshTimer = null;
    let _btActionInFlightCount = 0;
    let _btLastSignature = null;

    function _isBtModalOpen() {
      const modal = document.getElementById('bluetoothModal');
      return !!(modal && modal.classList.contains('open'));
    }

    function _stopBtAutoRefresh() {
      if (_btAutoRefreshTimer) {
        clearInterval(_btAutoRefreshTimer);
        _btAutoRefreshTimer = null;
      }
    }

    function _startBtAutoRefresh() {
      _stopBtAutoRefresh();
      if (document.hidden) return;
      _btAutoRefreshTimer = setInterval(() => {
        if (!_isBtModalOpen()) {
          _stopBtAutoRefresh();
          return;
        }
        loadBluetoothDevices(true);
      }, BT_AUTO_REFRESH_MS);
    }

    function _computeBtSignature(radioOn, devs) {
      const r = (typeof radioOn === 'boolean') ? (radioOn ? '1' : '0') : 'n';
      if (!devs.length) return r + '|empty';
      const parts = devs.map(dev => {
        const addr = String(dev.address || '');
        const name = String(dev.name || '');
        const conn = dev.connected ? '1' : '0';
        const batt = (typeof dev.battery === 'number' && isFinite(dev.battery))
          ? Math.max(0, Math.min(100, Math.round(dev.battery)))
          : '';
        const chg = dev.charging ? '1' : '0';
        const cat = String(dev.category || 'device').toLowerCase();
        return addr + '\x1f' + name + '\x1f' + conn + '\x1f' + batt + '\x1f' + chg + '\x1f' + cat;
      });
      return r + '|' + parts.join('\x1e');
    }

    document.addEventListener('visibilitychange', () => {
      if (!_isBtModalOpen()) return;
      if (document.hidden) {
        _stopBtAutoRefresh();
      } else {
        _startBtAutoRefresh();
        loadBluetoothDevices(true);
      }
    });

    function _syncBtScanSectionUI() {
      const sec = document.getElementById('btScanSection');
      const rescanBtn = document.getElementById('btRescanBtn');
      if (sec) sec.classList.toggle('open', _btScanOpen);
      if (rescanBtn) rescanBtn.style.display = _btScanOpen ? '' : 'none';
    }

    function toggleBluetoothDiscovery() {
      _btScanOpen = !_btScanOpen;
      _syncBtScanSectionUI();
      if (_btScanOpen) {
        scanUnknownBluetoothDevices();
      } else if (_btScanAbort) {
        try { _btScanAbort.abort(); } catch (e) {}
        _btScanAbort = null;
      }
    }

    async function scanUnknownBluetoothDevices() {
      const list = document.getElementById('btDiscoveredList');
      const rescanBtn = document.getElementById('btRescanBtn');
      if (!list || _btScanInFlight) return;
      _btScanInFlight = true;
      if (rescanBtn) rescanBtn.disabled = true;
      list.innerHTML = '<div class="empty-state" style="padding:10px 0;">Buscando dispositivos cercanos...</div>';
      const ac = (typeof AbortController !== 'undefined') ? new AbortController() : null;
      _btScanAbort = ac;
      try {
        const opts = { cache: 'no-store' };
        if (ac) opts.signal = ac.signal;
        const res = await apiFetch('/api/bluetooth/discover', opts);
        if (!res.ok) throw new Error('HTTP ' + res.status);
        const d = await res.json();
        const modal = document.getElementById('bluetoothModal');
        if (!_btScanOpen || (modal && !modal.classList.contains('open'))) return;
        if (d && d.radioOn === false) {
          list.innerHTML = '<div class="empty-state" style="padding:10px 0;">Bluetooth apagado en la PC</div>';
          return;
        }
        const devs = (d && Array.isArray(d.devices)) ? d.devices : [];
        if (!devs.length) {
          list.innerHTML = '<div class="empty-state" style="padding:10px 0;">No se encontraron equipos nuevos cerca</div>';
          return;
        }
        list.innerHTML = '';
        devs.forEach(dev => {
          const cat = String(dev.category || 'device').toLowerCase();
          const kind = String(dev.kind || 'classic').toLowerCase();
          const addr = String(dev.address || '');
          const row = document.createElement('div');
          row.className = 'bt-row bt-unknown';
          row.setAttribute('data-bt-addr', addr);

          const icon = document.createElement('div');
          icon.className = 'bt-icon';
          icon.innerHTML = BT_CATEGORY_SVGS[cat] || BT_CATEGORY_SVGS.device;

          const meta = document.createElement('div');
          meta.className = 'bt-meta';

          const name = document.createElement('div');
          name.className = 'bt-name';
          name.textContent = dev.name || addr || 'Dispositivo';

          const sub = document.createElement('div');
          sub.className = 'bt-sub';
          const status = document.createElement('span');
          status.className = 'bt-status';
          status.textContent = 'Sin vincular';
          sub.appendChild(status);

          const kindTag = document.createElement('span');
          kindTag.className = 'bt-kind-tag';
          kindTag.textContent = (kind === 'ble') ? 'BLE' : 'BT';
          sub.appendChild(kindTag);

          meta.appendChild(name);
          meta.appendChild(sub);

          const actBtn = document.createElement('button');
          actBtn.className = 'bt-act-btn';
          actBtn.type = 'button';
          actBtn.textContent = 'Vincular';
          actBtn.onclick = function () {
            pairUnknownBluetoothDevice(addr, kind, actBtn, row);
          };

          row.appendChild(icon);
          row.appendChild(meta);
          row.appendChild(actBtn);
          list.appendChild(row);
        });
      } catch (e) {
        if (!e || e.name !== 'AbortError') {
          list.innerHTML = '<div class="empty-state" style="padding:10px 0;">No se pudo escanear Bluetooth</div>';
        }
      } finally {
        if (_btScanAbort === ac) _btScanAbort = null;
        _btScanInFlight = false;
        if (rescanBtn) rescanBtn.disabled = false;
      }
    }

    async function pairUnknownBluetoothDevice(addr, kind, btnEl, rowEl) {
      if (!addr) return;
      if (btnEl) {
        btnEl.disabled = true;
        btnEl.textContent = 'Vinculando...';
      }
      _btActionInFlightCount++;
      try {
        const url = '/api/bluetooth/pair?addr=' + encodeURIComponent(addr) + '&kind=' + encodeURIComponent(kind || 'classic');
        const res = await apiFetch(url, { method: 'POST' });
        const d = await res.json().catch(() => null);
        if (res.ok && d && d.ok) {
          showToast(d.message || 'Dispositivo vinculado', 'success');
          if (rowEl && rowEl.parentNode) rowEl.parentNode.removeChild(rowEl);
          const list = document.getElementById('btDiscoveredList');
          if (list && !list.querySelector('.bt-row')) {
            list.innerHTML = '<div class="empty-state" style="padding:10px 0;">No quedan equipos nuevos</div>';
          }
          if (_btReloadTimer) clearTimeout(_btReloadTimer);
          _btReloadTimer = setTimeout(() => {
            const modal = document.getElementById('bluetoothModal');
            if (modal && modal.classList.contains('open')) loadBluetoothDevices();
          }, 700);
        } else {
          showToast((d && d.message) ? d.message : 'No se pudo vincular el equipo', 'error');
          if (btnEl) {
            btnEl.disabled = false;
            btnEl.textContent = 'Vincular';
          }
        }
      } catch (e) {
        showToast('Sin conexión con la PC', 'error');
        if (btnEl) {
          btnEl.disabled = false;
          btnEl.textContent = 'Vincular';
        }
      } finally {
        _btActionInFlightCount = Math.max(0, _btActionInFlightCount - 1);
      }
    }

    function openBluetoothModal() {
      const modal = document.getElementById('bluetoothModal');
      if (!modal) return;
      _btScanOpen = false;
      _btLastSignature = null;
      _syncBtScanSectionUI();
      modal.classList.add('open');
      loadBluetoothDevices(false);
      _startBtAutoRefresh();
    }

    function closeBluetoothModal() {
      const modal = document.getElementById('bluetoothModal');
      if (modal) modal.classList.remove('open');
      _stopBtAutoRefresh();
      _btScanOpen = false;
      _btLastSignature = null;
      _btLoadSeq++;
      _btLoadInFlight = false;
      _syncBtScanSectionUI();
      if (_btScanAbort) {
        try { _btScanAbort.abort(); } catch (e) {}
        _btScanAbort = null;
      }
      if (_btLoadAbort) {
        try { _btLoadAbort.abort(); } catch (e) {}
        _btLoadAbort = null;
      }
      if (_btReloadTimer) {
        clearTimeout(_btReloadTimer);
        _btReloadTimer = null;
      }
    }

    async function openPcBluetoothPanel() {
      try {
        const res = await apiFetch('/api/action?id=bluetooth', { method: 'POST' });
        const d = await res.json().catch(() => null);
        if (res.ok && (!d || d.ok !== false)) {
          showToast((d && d.message) ? d.message : 'Configuración Bluetooth abierta en la PC', 'success');
        } else {
          showToast((d && d.message) ? d.message : 'No se pudo abrir la configuración Bluetooth', 'error');
        }
      } catch (e) {
        showToast('Sin conexión con la PC', 'error');
      }
    }

    async function loadBluetoothDevices(silent) {
      const isSilent = (silent === true);
      const list = document.getElementById('btDeviceList');
      if (!list) return;
      if (isSilent) {
        if (!_isBtModalOpen() || document.hidden || _btScanOpen || _btScanInFlight || _btLoadInFlight || _btLoadAbort || _btActionInFlightCount > 0 || _btReloadTimer) {
          return;
        }
      } else {
        if (_btReloadTimer) {
          clearTimeout(_btReloadTimer);
          _btReloadTimer = null;
        }
        if (_btLoadAbort) {
          try { _btLoadAbort.abort(); } catch (e) {}
          _btLoadAbort = null;
        }
      }
      const loadToken = ++_btLoadSeq;
      _btLoadInFlight = true;
      const ac = (typeof AbortController !== 'undefined') ? new AbortController() : null;
      _btLoadAbort = ac;
      if (!isSilent) {
        _btLastSignature = null;
        list.innerHTML = '<div class="sk-stack"><div class="sk-line lg"></div><div class="sk-line"></div><div class="sk-line sm"></div></div>';
      }
      try {
        const opts = { cache: 'no-store' };
        if (ac) opts.signal = ac.signal;
        const res = await apiFetch('/api/bluetooth/devices', opts);
        if (!res.ok) throw new Error('HTTP ' + res.status);
        const d = await res.json();
        if (loadToken !== _btLoadSeq || !_isBtModalOpen()) return;
        if (isSilent && (document.hidden || _btScanOpen || _btActionInFlightCount > 0)) return;
        const radioOn = !!(d && d.radioOn);
        _syncBtRadioBtn(radioOn);
        const devs = (d && Array.isArray(d.devices)) ? d.devices : [];
        devs.sort((a, b) => {
          if (!!a.connected !== !!b.connected) return a.connected ? -1 : 1;
          return String(a.name || '').localeCompare(String(b.name || ''), 'es', { sensitivity: 'base' });
        });
        const sig = _computeBtSignature(radioOn, devs);
        if (isSilent && sig === _btLastSignature) {
          return;
        }
        _btLastSignature = sig;
        if (!devs.length) {
          const msg = (d && d.radioOn === false)
            ? 'Bluetooth apagado en la PC'
            : 'No hay dispositivos Bluetooth emparejados';
          list.innerHTML = `<div class="empty-state">${escMd(msg)}</div>`;
          return;
        }
        const prevScrollTop = list.scrollTop;
        list.innerHTML = '';
        devs.forEach(dev => {
          const isConn = !!dev.connected;
          const cat = String(dev.category || 'device').toLowerCase();
          const row = document.createElement('div');
          row.className = 'bt-row' + (isConn ? ' is-connected' : '');

          const icon = document.createElement('div');
          icon.className = 'bt-icon';
          icon.innerHTML = BT_CATEGORY_SVGS[cat] || BT_CATEGORY_SVGS.device;

          const meta = document.createElement('div');
          meta.className = 'bt-meta';

          const name = document.createElement('div');
          name.className = 'bt-name';
          name.textContent = dev.name || dev.address || 'Dispositivo';

          const sub = document.createElement('div');
          sub.className = 'bt-sub';
          const status = document.createElement('span');
          status.className = 'bt-status';
          status.textContent = isConn ? 'Conectado' : 'No conectado';
          sub.appendChild(status);

          if (typeof dev.battery === 'number' && isFinite(dev.battery)) {
            const pct = Math.max(0, Math.min(100, Math.round(dev.battery)));
            const batt = document.createElement('span');
            batt.className = 'bt-batt' + (pct <= 20 && !dev.charging ? ' low' : '');
            batt.textContent = (dev.charging ? '⚡ ' : '') + pct + '%';
            sub.appendChild(batt);
          }

          meta.appendChild(name);
          meta.appendChild(sub);

          const actBtn = document.createElement('button');
          actBtn.className = 'bt-act-btn';
          actBtn.type = 'button';
          actBtn.textContent = isConn ? 'Desconectar' : 'Conectar';
          const addr = String(dev.address || '');
          actBtn.onclick = function () {
            toggleBluetoothDevice(addr, !isConn, actBtn);
          };

          row.appendChild(icon);
          row.appendChild(meta);
          row.appendChild(actBtn);
          list.appendChild(row);
        });
        if (isSilent) list.scrollTop = prevScrollTop;
      } catch (e) {
        if (e && e.name === 'AbortError') return;
        if (loadToken !== _btLoadSeq || isSilent) return;
        _btLastSignature = null;
        _syncBtRadioBtn(null);
        list.innerHTML = '<div class="empty-state">No se pudo leer Bluetooth de la PC</div>';
      } finally {
        if (_btLoadAbort === ac) _btLoadAbort = null;
        if (loadToken === _btLoadSeq) _btLoadInFlight = false;
      }
    }

    async function togglePcBluetoothRadio() {
      const btn = document.getElementById('btRadioToggle');
      const nextOn = (_btRadioOn === null) ? true : !_btRadioOn;
      if (btn) btn.disabled = true;
      _btActionInFlightCount++;
      try {
        const res = await apiFetch('/api/bluetooth/radio?on=' + (nextOn ? '1' : '0'), { method: 'POST' });
        const d = await res.json().catch(() => null);
        if (res.ok && d && d.ok) {
          _syncBtRadioBtn(typeof d.radioOn === 'boolean' ? d.radioOn : nextOn);
          showToast(d.message || (nextOn ? 'Bluetooth encendido' : 'Bluetooth apagado'), 'success');
        } else {
          showToast((d && d.message) ? d.message : 'No se pudo cambiar Bluetooth', 'error');
        }
        if (_btReloadTimer) clearTimeout(_btReloadTimer);
        _btReloadTimer = setTimeout(() => {
          const modal = document.getElementById('bluetoothModal');
          if (modal && modal.classList.contains('open')) loadBluetoothDevices();
        }, 900);
      } catch (e) {
        showToast('Sin conexión con la PC', 'error');
      } finally {
        _btActionInFlightCount = Math.max(0, _btActionInFlightCount - 1);
        if (btn) btn.disabled = false;
      }
    }

    async function toggleBluetoothDevice(addr, connect, btnEl) {
      if (!addr) return;
      const wantConnect = !!connect;
      if (btnEl) {
        btnEl.disabled = true;
        btnEl.textContent = wantConnect ? 'Conectando...' : 'Quitando...';
      }
      _btActionInFlightCount++;
      try {
        const url = '/api/bluetooth/toggle?addr=' + encodeURIComponent(addr) + '&connect=' + (wantConnect ? '1' : '0');
        const res = await apiFetch(url, { method: 'POST' });
        const d = await res.json().catch(() => null);
        if (res.ok && d && d.ok) {
          showToast(d.message || (wantConnect ? 'Dispositivo conectado' : 'Dispositivo desconectado'), 'success');
        } else {
          showToast((d && d.message) ? d.message : (wantConnect ? 'No se pudo conectar' : 'No se pudo desconectar'), 'error');
        }
        if (_btReloadTimer) clearTimeout(_btReloadTimer);
        _btReloadTimer = setTimeout(() => {
          const modal = document.getElementById('bluetoothModal');
          if (modal && modal.classList.contains('open')) loadBluetoothDevices();
        }, 900);
      } catch (e) {
        showToast('Sin conexión con la PC', 'error');
        if (btnEl) {
          btnEl.disabled = false;
          btnEl.textContent = wantConnect ? 'Conectar' : 'Desconectar';
        }
      } finally {
        _btActionInFlightCount = Math.max(0, _btActionInFlightCount - 1);
      }
    }

    if (typeof resumeStatsTransport === 'function') resumeStatsTransport();
    else schedulePoll(true);
