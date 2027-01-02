    // ==================== NATIVE ANDROID APK BRIDGE & HYBRID MODE (USB ONLY) ====================
    const IS_NATIVE_APK = !!(typeof window !== 'undefined' && window.MandoNative);
    const USB_SERVER_URL = 'http://127.0.0.1:8080';

    function escMd(s) {
      return String(s || '')
        .replace(/&/g, '&amp;')
        .replace(/</g, '&lt;')
        .replace(/>/g, '&gt;')
        .replace(/"/g, '&quot;')
        .replace(/'/g, '&#39;');
    }

    function safeHttpUrl(u) {
      const s = String(u || '').trim();
      if (!s) return '';
      if (/^(https?:\/\/|\/api\/|\.\/)/i.test(s)) return s;
      return '';
    }

    function safeCssColor(c) {
      const s = String(c || '').trim();
      if (!s) return '';
      if (/^#(?:[0-9a-f]{3}|[0-9a-f]{4}|[0-9a-f]{6}|[0-9a-f]{8})$/i.test(s)) return s;
      if (/^rgba?\(\s*\d{1,3}\s*,\s*\d{1,3}\s*,\s*\d{1,3}(?:\s*,\s*(?:0|1|0?\.\d+))?\s*\)$/i.test(s)) return s;
      return '';
    }

    let pcOfflineMode = false;
    let lastNotifiedPcOnline = null;

    function notifyNativePcOnline(online) {
      const val = !!online;
      if (lastNotifiedPcOnline === val) return;
      lastNotifiedPcOnline = val;
      if (IS_NATIVE_APK && window.MandoNative && typeof window.MandoNative.setPcOnline === 'function') {
        try {
          window.MandoNative.setPcOnline(val);
        } catch (e) {}
      }
    }
    let pcConsecutiveFailures = 0;
    let pcOfflineInitialJumpDone = false;
    let pcSuccessOnce = false;
    let pcWasConnectedOnceForTv = false;
    let manualUsbReconnectPending = false;

    function apiUrl(path) {
      if (!path) return path;
      if (!IS_NATIVE_APK || !String(path).startsWith('/api/')) return path;
      return USB_SERVER_URL + path;
    }

    function apiFetch(path, opts) {
      const target = apiUrl(path);
      if (!target) return Promise.reject(new Error('PC server URL not configured'));
      return fetch(target, opts);
    }

    function nativeVibrate(level, fallbackPattern) {
      if (IS_NATIVE_APK && typeof window.MandoNative.vibrate === 'function') {
        try {
          window.MandoNative.vibrate(level);
          return;
        } catch (e) {}
      }
      if (typeof navigator !== 'undefined' && navigator.vibrate && fallbackPattern) {
        try { navigator.vibrate(fallbackPattern); } catch (_) {}
      }
    }

    const _nativeHttpPending = {};
    let _nativeHttpSeq = 1;
    window.__onNativeHttp = function (reqId, ok, body) {
      const entry = _nativeHttpPending[String(reqId)];
      if (!entry) return;
      delete _nativeHttpPending[String(reqId)];
      clearTimeout(entry.timer);
      if (ok && body) entry.resolve(String(body));
      else entry.reject(new Error('Native HTTP error'));
    };

    function nativeHttpGet(url) {
      if (!IS_NATIVE_APK) return Promise.reject(new Error('Not native APK'));
      if (typeof window.MandoNative.httpGetAsync === 'function') {
        return new Promise((resolve, reject) => {
          const reqId = 'h_' + (_nativeHttpSeq++) + '_' + Date.now();
          const timer = setTimeout(() => {
            if (_nativeHttpPending[reqId]) {
              delete _nativeHttpPending[reqId];
              reject(new Error('Native HTTP timeout'));
            }
          }, 10000);
          _nativeHttpPending[reqId] = { resolve, reject, timer };
          try {
            window.MandoNative.httpGetAsync(reqId, url);
          } catch (e) {
            clearTimeout(timer);
            delete _nativeHttpPending[reqId];
            reject(e);
          }
        });
      }
      return Promise.reject(new Error('No native httpGet available'));
    }

    async function nativeHttpJson(url) {
      const txt = await nativeHttpGet(url);
      return JSON.parse(txt);
    }

    const ICON_CACHE_KEY = 'mando_icon_cache_v1';
    const ICON_DATA_URL_RE = /^data:image\/(?:png|jpeg|webp|gif|x-icon|vnd\.microsoft\.icon);base64,[A-Za-z0-9+/=]+$/i;
    const ICON_MAX_BLOB_BYTES = 524288;
    const ICON_MAX_DATA_URL_LEN = 720000;
    let _iconCacheMap = null;
    const _iconFetchInFlight = {};
    let _firstPollIconRetryDone = false;

    function loadIconCacheMap() {
      if (_iconCacheMap !== null) return _iconCacheMap;
      _iconCacheMap = {};
      try {
        const raw = localStorage.getItem(ICON_CACHE_KEY);
        if (raw) {
          const parsed = JSON.parse(raw);
          if (parsed && typeof parsed === 'object') {
            Object.keys(parsed).forEach(function (k) {
              const v = parsed[k];
              if (typeof v === 'string' && ICON_DATA_URL_RE.test(v)) {
                _iconCacheMap[k] = v;
              }
            });
          }
        }
      } catch (e) {
        _iconCacheMap = {};
      }
      return _iconCacheMap;
    }

    function getCachedIconDataUrl(iconId) {
      const k = String(iconId || '').trim();
      if (!k) return '';
      const map = loadIconCacheMap();
      return map[k] || '';
    }

    function removeCachedIconDataUrl(iconId) {
      const k = String(iconId || '').trim();
      if (!k) return;
      const map = loadIconCacheMap();
      if (!Object.prototype.hasOwnProperty.call(map, k)) return;
      delete map[k];
      try {
        if (Object.keys(map).length === 0) localStorage.removeItem(ICON_CACHE_KEY);
        else localStorage.setItem(ICON_CACHE_KEY, JSON.stringify(map));
      } catch (e) {}
    }

    function saveCachedIconDataUrl(iconId, dataUrl) {
      const k = String(iconId || '').trim();
      if (!k || typeof dataUrl !== 'string' || !ICON_DATA_URL_RE.test(dataUrl) || dataUrl.length > ICON_MAX_DATA_URL_LEN) return false;
      const map = loadIconCacheMap();
      if (map[k] === dataUrl) return true;
      const hadPrev = Object.prototype.hasOwnProperty.call(map, k);
      const prevVal = map[k];
      map[k] = dataUrl;
      try {
        localStorage.setItem(ICON_CACHE_KEY, JSON.stringify(map));
        return true;
      } catch (e) {
        const keys = Object.keys(map).filter(function (x) { return x !== k; });
        while (keys.length > 0) {
          const drop = keys.shift();
          delete map[drop];
          try {
            localStorage.setItem(ICON_CACHE_KEY, JSON.stringify(map));
            return true;
          } catch (_) {}
        }
        if (hadPrev) map[k] = prevVal;
        else delete map[k];
        try {
          if (Object.keys(map).length === 0) localStorage.removeItem(ICON_CACHE_KEY);
          else localStorage.setItem(ICON_CACHE_KEY, JSON.stringify(map));
        } catch (_) {}
        return false;
      }
    }

    function normalizeIconDataUrl(dataUrl, contentType) {
      if (typeof dataUrl !== 'string' || !dataUrl) return '';
      const commaIdx = dataUrl.indexOf(',');
      if (commaIdx <= 0) return '';
      const header = dataUrl.slice(0, commaIdx);
      const b64 = dataUrl.slice(commaIdx + 1).replace(/\s+/g, '');
      if (!b64 || !/^[A-Za-z0-9+/=]+$/.test(b64)) return '';
      const direct = header + ',' + b64;
      if (ICON_DATA_URL_RE.test(direct)) return direct;
      if (/^data:(?:|application\/octet-stream|[^;]*);base64$/i.test(header)) {
        let mime = '';
        const ctMatch = /^image\/(png|jpeg|webp|gif|x-icon|vnd\.microsoft\.icon)\b/i.exec(String(contentType || '').trim());
        if (ctMatch) {
          mime = 'image/' + ctMatch[1].toLowerCase();
        } else if (b64.indexOf('iVBORw0KGgo') === 0) {
          mime = 'image/png';
        } else if (b64.indexOf('/9j/') === 0) {
          mime = 'image/jpeg';
        } else if (b64.indexOf('R0lGOD') === 0) {
          mime = 'image/gif';
        } else if (b64.indexOf('UklGR') === 0) {
          mime = 'image/webp';
        } else if (b64.indexOf('AAABAA') === 0) {
          mime = 'image/x-icon';
        }
        if (mime) {
          const fixed = 'data:' + mime + ';base64,' + b64;
          if (ICON_DATA_URL_RE.test(fixed)) return fixed;
        }
      }
      return '';
    }

    function setButtonIconFallbackVisibility(img, showImg) {
      if (!img) return;
      img.style.display = showImg ? '' : 'none';
      const next = img.nextElementSibling;
      if (next && next.tagName && next.tagName.toLowerCase() === 'svg') {
        next.style.display = showImg ? 'none' : '';
        return;
      }
      const parent = img.parentNode;
      if (parent) {
        const fallbackSvg = parent.querySelector('svg');
        if (fallbackSvg) fallbackSvg.style.display = showImg ? 'none' : '';
      }
    }

    function applyButtonIconImgState(img, dataUrl) {
      if (!img || !dataUrl || !ICON_DATA_URL_RE.test(dataUrl)) return;
      img.dataset.iconMode = 'cache';
      delete img.dataset.directTried;
      if (img.getAttribute('src') !== dataUrl) {
        img.src = dataUrl;
      }
      setButtonIconFallbackVisibility(img, true);
    }

    function applyDirectButtonIconFallbackEl(img, iconId, forceRefresh) {
      if (!img) return;
      const k = String(iconId || img.getAttribute('data-icon-id') || '').trim();
      if (!k) {
        setButtonIconFallbackVisibility(img, false);
        return;
      }
      const rawUrl = apiUrl('/api/icon/custom?id=' + encodeURIComponent(k) + (forceRefresh ? ('&t=' + Date.now()) : ''));
      const directSrc = safeHttpUrl(rawUrl);
      if (!directSrc) {
        setButtonIconFallbackVisibility(img, false);
        return;
      }
      if (!forceRefresh && img.dataset.directTried === directSrc) {
        if (img.complete && img.naturalWidth > 0) setButtonIconFallbackVisibility(img, true);
        else setButtonIconFallbackVisibility(img, false);
        return;
      }
      img.dataset.iconMode = 'direct';
      img.dataset.directTried = directSrc;
      if (img.getAttribute('src') !== directSrc) {
        setButtonIconFallbackVisibility(img, false);
        img.src = directSrc;
      } else if (img.complete && img.naturalWidth > 0) {
        setButtonIconFallbackVisibility(img, true);
      } else {
        setButtonIconFallbackVisibility(img, false);
      }
    }

    function applyDirectButtonIconFallback(iconId, forceRefresh) {
      const k = String(iconId || '').trim();
      if (!k) return;
      document.querySelectorAll('img.sd-app-icon[data-icon-id]').forEach(function (el) {
        if (el.getAttribute('data-icon-id') === k) {
          applyDirectButtonIconFallbackEl(el, k, forceRefresh);
        }
      });
    }

    function handleButtonIconError(img) {
      if (!img) return;
      const iconId = String(img.getAttribute('data-icon-id') || '').trim();
      const mode = img.dataset.iconMode || '';
      if (mode === 'cache') {
        if (iconId) removeCachedIconDataUrl(iconId);
        img.dataset.iconMode = '';
        if (iconId && !pcOfflineMode) {
          applyDirectButtonIconFallbackEl(img, iconId, false);
          return;
        }
      }
      setButtonIconFallbackVisibility(img, false);
    }

    function fetchAndCacheButtonIcon(iconId, forceRefresh) {
      const k = String(iconId || '').trim();
      if (!k) return;
      if (pcOfflineMode && !forceRefresh) return;
      if (_iconFetchInFlight[k]) return;
      const path = '/api/icon/custom?id=' + encodeURIComponent(k) + (forceRefresh ? ('&t=' + Date.now()) : '');
      if (!apiUrl(path)) return;
      _iconFetchInFlight[k] = true;
      let notFound = false;
      let resContentType = '';
      apiFetch(path, { cache: forceRefresh ? 'no-store' : 'reload' })
        .then(function (res) {
          if (!res) return null;
          if (res.status === 404) {
            notFound = true;
            removeCachedIconDataUrl(k);
            return null;
          }
          if (!res.ok) return null;
          resContentType = (res.headers && typeof res.headers.get === 'function' ? res.headers.get('content-type') : '') || '';
          return res.blob();
        })
        .then(function (blob) {
          if (!blob || !blob.size || blob.size > ICON_MAX_BLOB_BYTES) return '';
          return new Promise(function (resolve) {
            try {
              const reader = new FileReader();
              reader.onloadend = function () {
                resolve(typeof reader.result === 'string' ? reader.result : '');
              };
              reader.onerror = function () { resolve(''); };
              reader.readAsDataURL(blob);
            } catch (e) {
              resolve('');
            }
          });
        })
        .then(function (rawDataUrl) {
          if (notFound) {
            document.querySelectorAll('img.sd-app-icon[data-icon-id]').forEach(function (el) {
              if (el.getAttribute('data-icon-id') === k) {
                setButtonIconFallbackVisibility(el, false);
              }
            });
            return;
          }
          const dataUrl = normalizeIconDataUrl(rawDataUrl, resContentType);
          if (dataUrl) {
            saveCachedIconDataUrl(k, dataUrl);
            document.querySelectorAll('img.sd-app-icon[data-icon-id]').forEach(function (el) {
              if (el.getAttribute('data-icon-id') === k) {
                applyButtonIconImgState(el, dataUrl);
              }
            });
            return;
          }
          applyDirectButtonIconFallback(k, !!forceRefresh);
        })
        .catch(function () {
          if (!notFound) applyDirectButtonIconFallback(k, !!forceRefresh);
        })
        .finally(function () {
          delete _iconFetchInFlight[k];
        });
    }

    function syncSwgohIconSrc(forceReload) {
      document.querySelectorAll('img.sd-app-icon[data-icon-id]').forEach(function (appImg) {
        const iconId = appImg.getAttribute('data-icon-id');
        if (!iconId) return;
        const cached = getCachedIconDataUrl(iconId);
        if (cached && !forceReload) {
          applyButtonIconImgState(appImg, cached);
          return;
        }
        if (cached && forceReload) {
          applyButtonIconImgState(appImg, cached);
        }
        if (!pcOfflineMode && (forceReload || !cached)) {
          if (!forceReload && appImg.dataset.iconMode === 'direct' && appImg.complete && appImg.naturalWidth > 0) {
            return;
          }
          fetchAndCacheButtonIcon(iconId, !!forceReload);
        }
      });
    }

    function onConnBadgeClick() {
      manualUsbReconnectPending = true;
      pcConsecutiveFailures = 0;
      lastCoverVersion = -1;
      syncSwgohIconSrc(true);
      if (typeof showToast === 'function') {
        showToast(pcOfflineMode ? 'Reconectando por USB...' : 'Verificando conexión USB...');
      }
      closeSse();
      if (typeof schedulePoll === 'function') {
        schedulePoll(true, true);
      } else {
        poll();
      }
    }

    ['connBadge1', 'connBadge2', 'connBadge3'].forEach(id => {
      const el = document.getElementById(id);
      if (el) el.classList.add('conn-badge-clickable');
    });

    const MAX_PTS = 70;
    const fpsHistory = [];
    const gpuHistory = [];
    const cpuHistory = [];

    let sessionApp = '';
    let sessionFpsSamples = [];
    let noGameTicks = 0;

    let lastCoverVersion = -1;
    let initialUiVersion = null;
    const PLAYER_COLLAPSED_KEY = 'mando_player_collapsed_v1';
    let playerCollapsed = (function () {
      try { return localStorage.getItem(PLAYER_COLLAPSED_KEY) === '1'; } catch (e) { return false; }
    })();

    function syncPlayerCollapsedFromStorage() {
      try { playerCollapsed = (localStorage.getItem(PLAYER_COLLAPSED_KEY) === '1'); } catch (e) { playerCollapsed = false; }
      applyPlayerCollapsedUI();
      if (typeof renderMediaProgressDOM === 'function' && !playerCollapsed) renderMediaProgressDOM(true);
      if (typeof syncMediaClockLoop === 'function') syncMediaClockLoop();
    }

    function applyPlayerCollapsedUI() {
      const grid = document.getElementById('deckGrid');
      if (grid) grid.classList.toggle('player-collapsed', !!playerCollapsed);
      if (typeof renderDeckButtonsForCurrentMode === 'function') renderDeckButtonsForCurrentMode();
    }

    function togglePlayerCollapsed(forceState) {
      playerCollapsed = (typeof forceState === 'boolean') ? forceState : !playerCollapsed;
      try { localStorage.setItem(PLAYER_COLLAPSED_KEY, playerCollapsed ? '1' : '0'); } catch (e) {}
      applyPlayerCollapsedUI();
      if (typeof renderMediaProgressDOM === 'function' && !playerCollapsed) renderMediaProgressDOM(true);
      if (typeof syncMediaClockLoop === 'function') syncMediaClockLoop();
      if (typeof schedulePrefsBackupUpload === 'function') schedulePrefsBackupUpload();
    }
    applyPlayerCollapsedUI();
    let appliedTheme = '';
    let currentPageIdx = 0;
    let lastStatsData = null;
    let lastFpsActive = false;
    let appHidden = false;
    let standbyBlackoutActive = false;
    let lastWeatherAnimActive = null;
    let lastMediaActive = false;
    let lastMediaPlaying = false;
    let lastMediaDurationSec = 0;
    let lastMediaPlaybackRate = 1;
    let lastMediaTrackKey = '';
    let mediaClockAnchorPos = 0;
    let mediaClockAnchorPerfMs = 0;
    let mediaClockLastIntSec = -1;
    let mediaClockLastBarPct = -1;
    let pipClockLastIntSec = -1;
    let pipClockLastBarPct = -1;
    let mediaClockIntervalId = null;
    let mediaClockIntervalMs = 0;
    let mediaScrubbing = false;
    let mediaScrubRatio = 0;
    let mediaScrubCommitUntil = 0;
    document.body.dataset.page = '0';

    function syncWeatherAnimState(force) {
      const pageEl = document.getElementById('pageWeather');
      const active = (currentPageIdx === 2) && !document.hidden && !appHidden && !standbyBlackoutActive;
      if (!force && active === lastWeatherAnimActive) return;
      lastWeatherAnimActive = active;
      if (pageEl) {
        pageEl.classList.toggle('weather-anim-active', active);
      }
      document.body.classList.toggle('weather-anim-active', active);
      const svgScope = document.getElementById('weatherCard') || pageEl;
      if (svgScope && typeof svgScope.querySelectorAll === 'function') {
        const svgs = svgScope.querySelectorAll('svg');
        for (let i = 0; i < svgs.length; i++) {
          const svg = svgs[i];
          try {
            if (active) {
              if (typeof svg.unpauseAnimations === 'function') svg.unpauseAnimations();
            } else {
              if (typeof svg.pauseAnimations === 'function') svg.pauseAnimations();
            }
          } catch (e) {}
        }
      }
    }

    const _longPressGroups = {};
    function cancelLongPressGroup(groupName) {
      if (!groupName) return;
      const fn = _longPressGroups[groupName];
      if (typeof fn === 'function') {
        _longPressGroups[groupName] = null;
        fn();
      }
    }

    function bindLongPress(el, opts) {
      if (!el) return null;
      const o = opts || {};
      const key = o.key || 'default';
      if (!el._lpBindings) el._lpBindings = {};
      if (el._lpBindings[key]) return el._lpBindings[key];

      const duration = (typeof o.duration === 'number') ? o.duration : 550;
      const moveThreshold = (typeof o.moveThreshold === 'number') ? o.moveThreshold : 12;
      const pressClass = o.pressClass || '';
      const pressDelay = (typeof o.pressDelay === 'number') ? o.pressDelay : 0;
      const delegate = o.delegate || '';
      const ignoreSelector = o.ignoreSelector || '';
      const group = o.group || '';
      const suppressClick = o.suppressClick !== false;
      const useCaptureClick = !!o.useCaptureClick;
      const stopImmediate = !!o.stopImmediate;
      const onLongPress = (typeof o.onLongPress === 'function') ? o.onLongPress : null;
      const onTap = (typeof o.onTap === 'function') ? o.onTap : null;

      let lpTimer = null;
      let visualTimer = null;
      let lpFired = false;
      let startX = 0;
      let startY = 0;
      let lastTouchTs = 0;
      let activeTarget = null;

      const resolveTarget = (rawTarget) => {
        if (ignoreSelector && rawTarget && rawTarget.closest && rawTarget.closest(ignoreSelector)) {
          return null;
        }
        if (delegate) {
          const matched = (rawTarget && rawTarget.closest) ? rawTarget.closest(delegate) : null;
          return (matched && el.contains(matched)) ? matched : null;
        }
        return el;
      };

      const clear = () => {
        if (lpTimer) {
          clearTimeout(lpTimer);
          lpTimer = null;
        }
        if (visualTimer) {
          clearTimeout(visualTimer);
          visualTimer = null;
        }
        if (pressClass && activeTarget) {
          activeTarget.classList.remove(pressClass);
        }
        activeTarget = null;
        if (group && _longPressGroups[group] === clear) {
          _longPressGroups[group] = null;
        }
      };

      const start = (rawTarget, x, y) => {
        const target = resolveTarget(rawTarget);
        if (!target) return;
        clear();
        if (group) {
          cancelLongPressGroup(group);
          _longPressGroups[group] = clear;
        }
        lpFired = false;
        activeTarget = target;
        startX = x;
        startY = y;
        if (pressClass) {
          if (pressDelay > 0) {
            visualTimer = setTimeout(() => {
              visualTimer = null;
              if (activeTarget) activeTarget.classList.add(pressClass);
            }, pressDelay);
          } else {
            activeTarget.classList.add(pressClass);
          }
        }
        lpTimer = setTimeout(() => {
          lpTimer = null;
          if (visualTimer) {
            clearTimeout(visualTimer);
            visualTimer = null;
          }
          const firedEl = activeTarget;
          if (pressClass && firedEl) firedEl.classList.remove(pressClass);
          if (group && _longPressGroups[group] === clear) {
            _longPressGroups[group] = null;
          }
          lpFired = true;
          if (onLongPress) onLongPress(firedEl);
        }, duration);
      };

      const move = (x, y) => {
        if (!lpTimer) return;
        if (Math.abs(x - startX) > moveThreshold || Math.abs(y - startY) > moveThreshold) {
          clear();
        }
      };

      el.addEventListener('touchstart', (e) => {
        lastTouchTs = Date.now();
        if (!e.touches || e.touches.length !== 1) return;
        start(e.target, e.touches[0].clientX, e.touches[0].clientY);
      }, { passive: true });

      el.addEventListener('touchmove', (e) => {
        if (!lpTimer || !e.touches || e.touches.length !== 1) return;
        move(e.touches[0].clientX, e.touches[0].clientY);
      }, { passive: true });

      el.addEventListener('touchend', () => {
        lastTouchTs = Date.now();
        clear();
      }, { passive: true });

      el.addEventListener('touchcancel', clear, { passive: true });

      el.addEventListener('mousedown', (e) => {
        if (Date.now() - lastTouchTs < 800 || e.button !== 0) return;
        start(e.target, e.clientX, e.clientY);
      });

      el.addEventListener('mousemove', (e) => {
        if (!lpTimer || Date.now() - lastTouchTs < 800) return;
        move(e.clientX, e.clientY);
      });

      el.addEventListener('mouseup', () => {
        if (Date.now() - lastTouchTs < 800) return;
        clear();
      });

      el.addEventListener('mouseleave', clear);

      el.addEventListener('contextmenu', (e) => {
        if (delegate) {
          if (resolveTarget(e.target)) e.preventDefault();
        } else if (!ignoreSelector || resolveTarget(e.target)) {
          e.preventDefault();
        }
      });

      if (suppressClick || onTap) {
        el.addEventListener('click', (e) => {
          if (lpFired) {
            lpFired = false;
            if (suppressClick) {
              e.preventDefault();
              if (stopImmediate && typeof e.stopImmediatePropagation === 'function') {
                e.stopImmediatePropagation();
              } else if (typeof e.stopPropagation === 'function') {
                e.stopPropagation();
              }
            }
            return;
          }
          if (onTap) {
            const target = resolveTarget(e.target);
            if (target) onTap(target, e);
          }
        }, useCaptureClick);
      }

      const handle = { cancel: clear };
      el._lpBindings[key] = handle;
      return handle;
    }

    const THEME_STORAGE_KEY = 'mando_theme_v1';
    const THEME_SVG_PALETTES = {
      slate:   { stroke: '#5A9BF6', grid: '#2A2F3A', bgMode: 'dots',    fillTop: '0.14', fillBot: '0.01', metaBg: '#111317' },
      moss:    { stroke: '#4FBF8E', grid: '#32413B', bgMode: 'grid',    fillTop: '0.16', fillBot: '0.01', metaBg: '#0F1412' },
      stealth: { stroke: '#D96B78', grid: '#1D222C', bgMode: 'minimal', fillTop: '0',    fillBot: '0',    metaBg: '#090A0D' }
    };

    function normalizeThemeId(themeId) {
      const t = String(themeId || '').trim().toLowerCase();
      if (t === 'moss' || t === 'stealth') return t;
      return 'slate';
    }

    function applyTheme(themeId) {
      const t = normalizeThemeId(themeId);
      if (t === appliedTheme) return;
      appliedTheme = t;
      document.body.setAttribute('data-theme', t);
      try { localStorage.setItem(THEME_STORAGE_KEY, t); } catch (e) {}
      const pal = THEME_SVG_PALETTES[t];
      const metaTheme = document.querySelector('meta[name="theme-color"]');
      if (metaTheme) metaTheme.setAttribute('content', pal.metaBg);
      const setSvgColor = (lineId, gradId, gridId, gw, gh) => {
        const line = document.getElementById(lineId);
        if (line) {
          line.setAttribute('stroke', pal.stroke);
          line.setAttribute('stroke-width', '1.75');
        }
        const grad = document.getElementById(gradId);
        if (grad) {
          const stops = grad.querySelectorAll('stop');
          stops.forEach((s, idx) => {
            s.setAttribute('stop-color', pal.stroke);
            s.setAttribute('stop-opacity', idx === 0 ? pal.fillTop : pal.fillBot);
          });
        }
        const grid = document.getElementById(gridId);
        if (grid) {
          if (pal.bgMode === 'dots') {
            grid.setAttribute('width', '18');
            grid.setAttribute('height', '18');
            grid.innerHTML = `<rect x="8" y="8" width="1.6" height="1.6" fill="${pal.grid}" opacity="0.85" />`;
          } else if (pal.bgMode === 'minimal') {
            grid.setAttribute('width', String(gw));
            grid.setAttribute('height', '33.3');
            grid.innerHTML = `<path d="M 0 33 L ${gw} 33" fill="none" stroke="${pal.grid}" stroke-opacity="0.9" stroke-width="0.8" />`;
          } else {
            grid.setAttribute('width', String(gw));
            grid.setAttribute('height', String(gh));
            grid.innerHTML = `<path d="M ${gw} 0 L 0 0 0 ${gh}" fill="none" stroke="${pal.grid}" stroke-opacity="0.65" stroke-width="0.7" />`;
          }
        }
      };
      setSvgColor('fpsLine', 'fpsGrad', 'gridFps', 25, 17.5);
      setSvgColor('gpuLine', 'gpuGrad', 'gridGpu', 24, 25);
      setSvgColor('cpuLine', 'cpuGrad', 'gridCpu', 24, 25);
    }

    (function bootSavedTheme() {
      let saved = 'slate';
      try { saved = localStorage.getItem(THEME_STORAGE_KEY) || 'slate'; } catch (e) {}
      applyTheme(saved);
    })();

    const DECK_SIZE_STORAGE_KEY = 'mando_deck_size_v1';
    let appliedDeckSize = '';

    function normalizeDeckIconSize(sizeId) {
      const s = String(sizeId || '').trim().toLowerCase();
      if (s === 'small' || s === 'large') return s;
      return 'medium';
    }

    function applyDeckIconSize(sizeId) {
      const s = normalizeDeckIconSize(sizeId);
      if (s === appliedDeckSize) return;
      appliedDeckSize = s;
      document.body.setAttribute('data-deck-size', s);
      try { localStorage.setItem(DECK_SIZE_STORAGE_KEY, s); } catch (e) {}
    }

    (function bootSavedDeckSize() {
      let saved = 'medium';
      try { saved = localStorage.getItem(DECK_SIZE_STORAGE_KEY) || 'medium'; } catch (e) {}
      applyDeckIconSize(saved);
    })();
    let isPlayingState = false;
    let volDragging = false;
    let volDebounce = null;
    let volDragClearTimer = null;
    let toastTimer = null;

    let wakeLock = null;
    let inFlight = false;
    let goalReturnTimer = null;
    let goalReturnPage = null;
    let isGoalAutoScroll = false;
    let goalAutoScrollTimer = null;

    function cancelGoalReturn() {
      if (goalReturnTimer) {
        clearTimeout(goalReturnTimer);
        goalReturnTimer = null;
      }
      goalReturnPage = null;
    }

    function triggerGoalScreenJump() {
      if (currentPageIdx !== 2) {
        // Preserve original screen if a second goal happens during the 10s peek
        if (goalReturnPage === null) {
          goalReturnPage = currentPageIdx;
        }
        isGoalAutoScroll = true;
        clearTimeout(goalAutoScrollTimer);
        goalAutoScrollTimer = setTimeout(() => { isGoalAutoScroll = false; }, 700);
        goPage(2);
      }
      if (goalReturnPage !== null) {
        clearTimeout(goalReturnTimer);
        goalReturnTimer = setTimeout(() => {
          const target = goalReturnPage;
          goalReturnTimer = null;
          goalReturnPage = null;
          if (target !== null && target !== 2 && currentPageIdx === 2) {
            if (target === 3 && (typeof pipAvailable === 'undefined' || !pipAvailable)) return;
            isGoalAutoScroll = true;
            clearTimeout(goalAutoScrollTimer);
            goalAutoScrollTimer = setTimeout(() => { isGoalAutoScroll = false; }, 700);
            goPage(target);
          }
        }, 10000);
      }
    }

    const pager = document.getElementById('pager');
    let lastPageIdxEntered = 0;
    let targetPageIdx = null;
    let scrollSettleTimer = null;
    let lastRemoteNavSeq = null;
    let lastRemoteNavSteps = 0;
    let lastRemoteVoiceSeq = null;
    let lastPcVoiceSeq = null;

    function updatePageDots(idx) {
      for (let i = 0; i < 4; i++) {
        const dot = document.getElementById('dot' + i);
        if (dot) dot.className = (i === idx) ? 'dot active' : (i === 3 && (typeof pipAvailable === 'undefined' || !pipAvailable) ? 'dot pip-unavailable' : 'dot');
      }
    }

    function settlePageScroll(forcedIdx) {
      clearTimeout(scrollSettleTimer);
      scrollSettleTimer = null;
      const idx = (typeof forcedIdx === 'number')
        ? forcedIdx
        : Math.round(pager.scrollLeft / Math.max(1, window.innerWidth));
      targetPageIdx = null;
      currentPageIdx = idx;
      document.body.dataset.page = String(idx);
      updatePageDots(idx);
      handlePageChange(idx);
    }

    function handlePageChange(idx) {
      document.body.dataset.page = String(idx);
      syncWeatherAnimState();
      if (idx === lastPageIdxEntered) return;
      if (typeof closeVolPopover === 'function') closeVolPopover();
      const prev = lastPageIdxEntered;
      lastPageIdxEntered = idx;
      if (lastStatsData) {
        if (idx === 0 && typeof renderPage0Stats === 'function') renderPage0Stats(lastStatsData);
        else if (idx === 1 && typeof renderPage1Stats === 'function') renderPage1Stats(lastStatsData);
        else if (idx === 2) renderBluetoothBatteryPills(lastStatsData.btBatteries);
        else if (idx === 3 && typeof updatePipMediaUI === 'function') updatePipMediaUI(lastStatsData.media, lastStatsData.audio);
      }
      if (idx === 2) {
        if (typeof startClockTimer === 'function') startClockTimer();
        if (typeof syncAutoRotateUI === 'function') syncAutoRotateUI();
        if (typeof flushFutbolRenderIfDirty === 'function') flushFutbolRenderIfDirty();
        if (IS_NATIVE_APK && pcOfflineMode && typeof standaloneState !== 'undefined' && standaloneState.historyTs === 0 && typeof pollWidgets === 'function') {
          pollWidgets();
        }
        if (typeof updateClock === 'function') {
          updateClock();
          if (typeof syncMatchListScrollAnchor === 'function') {
            requestAnimationFrame(() => syncMatchListScrollAnchor());
          }
        }
      } else if (prev === 2) {
        if (typeof startClockTimer === 'function') startClockTimer();
        if (typeof stopAutoRotateTimer === 'function') stopAutoRotateTimer();
      }
      if (typeof syncSsePage === 'function' && typeof isSseHealthy === 'function' && isSseHealthy()) {
        syncSsePage(idx);
      } else if (idx === 0 && typeof schedulePoll === 'function') {
        schedulePoll(true);
      } else if (typeof schedulePoll === 'function') {
        schedulePoll(false);
      }
      if (idx === 3 && typeof startPipMode === 'function') {
        startPipMode();
      } else if (prev === 3 && idx !== 3 && typeof stopPipMode === 'function') {
        stopPipMode(true);
      }
      if ((idx === 1 || idx === 3) && typeof renderMediaProgressDOM === 'function') {
        renderMediaProgressDOM(true);
      }
      if (typeof syncMediaClockLoop === 'function') {
        syncMediaClockLoop();
      }
    }

    function goPage(idx) {
      if (idx === 3 && (typeof pipAvailable === 'undefined' || !pipAvailable)) return;
      if (idx !== currentPageIdx) closeVolPopover();
      if (!isGoalAutoScroll && goalReturnPage !== null) {
        cancelGoalReturn();
      }
      targetPageIdx = idx;
      currentPageIdx = idx;
      document.body.dataset.page = String(idx);
      syncWeatherAnimState();
      updatePageDots(idx);
      const desiredLeft = idx * window.innerWidth;
      clearTimeout(scrollSettleTimer);
      if (Math.abs(pager.scrollLeft - desiredLeft) < 2) {
        settlePageScroll(idx);
        return;
      }
      pager.scrollTo({ left: desiredLeft, behavior: 'smooth' });
      scrollSettleTimer = setTimeout(() => {
        settlePageScroll();
      }, 350);
    }
    pager.addEventListener('scroll', () => {
      const idx = Math.round(pager.scrollLeft / Math.max(1, window.innerWidth));
      if (targetPageIdx !== null) {
        clearTimeout(scrollSettleTimer);
        if (idx === targetPageIdx && Math.abs(pager.scrollLeft - targetPageIdx * window.innerWidth) < 2) {
          settlePageScroll(idx);
          return;
        }
        scrollSettleTimer = setTimeout(() => settlePageScroll(), 180);
        return;
      }
      currentPageIdx = idx;
      document.body.dataset.page = String(idx);
      if (!isGoalAutoScroll && goalReturnPage !== null && idx !== 2) {
        cancelGoalReturn();
      }
      updatePageDots(idx);
      clearTimeout(scrollSettleTimer);
      scrollSettleTimer = setTimeout(() => settlePageScroll(idx), 180);
    }, { passive: true });
    pager.addEventListener('scrollend', () => {
      settlePageScroll();
    }, { passive: true });

    // Restore screen after auto-reload (Screen 4 activates automatically if PiP is open)
    try {
      const savedPage = parseInt(sessionStorage.getItem('mando_page') || '0', 10);
      if (savedPage === 1 || savedPage === 2) {
        sessionStorage.removeItem('mando_page');
        currentPageIdx = savedPage;
        document.body.dataset.page = String(savedPage);
        lastPageIdxEntered = savedPage;
        pager.style.scrollBehavior = 'auto';
        pager.scrollLeft = savedPage * window.innerWidth;
        requestAnimationFrame(() => { pager.style.scrollBehavior = 'smooth'; });
        for (let i = 0; i < 4; i++) {
          const dot = document.getElementById('dot' + i);
          if (dot) dot.className = (i === savedPage) ? 'dot active' : (i === 3 ? 'dot pip-unavailable' : 'dot');
        }
      } else {
        sessionStorage.removeItem('mando_page');
      }
    } catch (e) {}
    syncWeatherAnimState(true);

    function showToast(msg, type) {
      const el = document.getElementById('toast');
      if (!el) return;
      el.textContent = msg;
      el.classList.remove('toast-success', 'toast-warn', 'toast-error');
      const t = String(type || 'info').toLowerCase();
      if (t === 'success' || t === 'warn' || t === 'error') {
        el.classList.add('toast-' + t);
      }
      el.classList.add('show');
      clearTimeout(toastTimer);
      toastTimer = setTimeout(() => el.classList.remove('show'), t === 'error' ? 4500 : 2400);
    }

    function flashBtn(el) {
      if (!el) return;
      el.classList.remove('flash');
      void el.offsetWidth;
      el.classList.add('flash');
      clearTimeout(el._flashTimer);
      el._flashTimer = setTimeout(() => el.classList.remove('flash'), 420);
    }

    function openPowerModal() {
      const pm = document.getElementById('powerModal');
      if (pm) pm.classList.add('open');
      if (typeof syncHwBrightnessUI === 'function') syncHwBrightnessUI();
      if (typeof startAutoCurveLivePoll === 'function') startAutoCurveLivePoll();
    }
    function closePowerModal() {
      const pm = document.getElementById('powerModal');
      if (pm) pm.classList.remove('open');
      if (typeof stopAutoCurveLivePoll === 'function') stopAutoCurveLivePoll();
    }
    function toggleVolPopover(ev) {
      if (ev && ev.stopPropagation) ev.stopPropagation();
      const bg = document.getElementById('volPopoverBg');
      if (!bg) return;
      bg.classList.toggle('open');
    }
    function closeVolPopover() {
      const bg = document.getElementById('volPopoverBg');
      if (bg) bg.classList.remove('open');
    }
    async function execPower(actionId) {
      closePowerModal();
      const res = await runAction(actionId);
      if (IS_NATIVE_APK && res && res.ok !== false &&
          (actionId === 'sleep' || actionId === 'restart' || actionId === 'shutdown')) {
        if (typeof window.MandoNative.sendTvAutoPower === 'function') {
          try { window.MandoNative.sendTvAutoPower('off'); } catch (e) {}
        }
      }
    }

    function updateVolSliderFill(val) {
      const pct = Math.max(0, Math.min(100, Math.round(Number(val) || 0)));
      const fill = document.getElementById('volFill');
      if (fill) fill.style.width = pct + '%';
      const railVol = document.getElementById('railVolVal');
      if (railVol) railVol.textContent = pct + '%';
    }

    async function stepVolume(delta) {
      volDragging = true;
      const slider = document.getElementById('volSlider');
      let next = Math.max(0, Math.min(100, parseInt(slider.value || '50', 10) + delta));
      slider.value = next;
      document.getElementById('volVal').textContent = next + '%';
      updateVolSliderFill(next);
      try {
        const res = await apiFetch('/api/volume/step?delta=' + delta, { method: 'POST' });
        const d = await res.json();
        if (typeof d.volume === 'number') {
          slider.value = d.volume;
          document.getElementById('volVal').textContent = d.volume + '%';
          updateVolSliderFill(d.volume);
        }
      } catch (e) {}
      clearTimeout(volDragClearTimer);
      volDragClearTimer = setTimeout(() => { volDragging = false; }, 350);
    }

    // ==================== BATTERY INDICATOR & FAST-DRAIN ALERTS ====================
    const battAlertState = {
      prevPct: null,
      prevCharging: null,
      fired50: false,
      fired30: false,
      fired15: false,
      currentTier: '',
      timer: null
    };

    const BT_PILL_ICONS = {
      audio: '<svg class="bt-pill-cat" width="11" height="11" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M3 18v-6a9 9 0 0 1 18 0v6"/><path d="M21 19a2 2 0 0 1-2 2h-1a2 2 0 0 1-2-2v-3a2 2 0 0 1 2-2h3zM3 19a2 2 0 0 0 2 2h1a2 2 0 0 0 2-2v-3a2 2 0 0 0-2-2H3z"/></svg>',
      gamepad: '<svg class="bt-pill-cat" width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M6.4 6C4.5 6 3.2 7.5 2.7 9.7L1.7 15.2C1.3 17.3 2.5 19 4.4 19C5.6 19 6.5 18.1 7.2 16.9L8.4 14.9C9.4 14.6 10.6 14.5 12 14.5C13.4 14.5 14.6 14.6 15.6 14.9L16.8 16.9C17.5 18.1 18.4 19 19.6 19C21.5 19 22.7 17.3 22.3 15.2L21.3 9.7C20.8 7.5 19.5 6 17.6 6C16.1 6 15.2 6.6 14.6 6.8H9.4C8.8 6.6 7.9 6 6.4 6Z"/><rect x="9.6" y="7.2" width="4.8" height="2.2" rx="0.5" stroke-width="1.35"/><line x1="4.8" y1="10.2" x2="7.4" y2="10.2" stroke-width="1.65"/><line x1="6.1" y1="8.9" x2="6.1" y2="11.5" stroke-width="1.65"/><circle cx="17.9" cy="8.9" r="0.7" fill="currentColor" stroke="none"/><circle cx="17.9" cy="11.5" r="0.7" fill="currentColor" stroke="none"/><circle cx="16.6" cy="10.2" r="0.7" fill="currentColor" stroke="none"/><circle cx="19.2" cy="10.2" r="0.7" fill="currentColor" stroke="none"/><circle cx="9.2" cy="12.6" r="1.35" stroke-width="1.5"/><circle cx="14.8" cy="12.6" r="1.35" stroke-width="1.5"/></svg>',
      phone: '<svg class="bt-pill-cat" width="11" height="11" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><rect x="6" y="2" width="12" height="20" rx="2"/><line x1="12" y1="18" x2="12.01" y2="18"/></svg>',
      input: '<svg class="bt-pill-cat" width="11" height="11" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><rect x="2" y="5" width="20" height="14" rx="2"/><line x1="6" y1="9" x2="6.01" y2="9"/><line x1="10" y1="9" x2="10.01" y2="9"/><line x1="14" y1="9" x2="14.01" y2="9"/><line x1="18" y1="9" x2="18.01" y2="9"/><line x1="8" y1="14" x2="16" y2="14"/></svg>',
      device: '<svg class="bt-pill-cat" width="11" height="11" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.1" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><polyline points="6.5 6.5 17.5 17.5 12 23 12 1 17.5 6.5 6.5 17.5"/></svg>'
    };
    let lastBtBattGroupSig = '';

    function getPhoneBatteryPillStateClass(pct, charging) {
      const p = Math.max(0, Math.min(100, Math.round(Number(pct) || 0)));
      if (charging) return (p >= 100) ? ' is-full' : ' is-charging';
      if (p <= 15) return ' is-crit15';
      if (p <= 30) return ' is-low30';
      if (p <= 50) return ' is-low50';
      return ' is-unplugged';
    }

    function getBatteryPillStateClass(pct, charging) {
      const p = Math.max(0, Math.min(100, Math.round(Number(pct) || 0)));
      if (charging) return ' charging';
      if (p <= 10) return ' crit';
      if (p <= 20) return ' low';
      if (p <= 50) return ' warn';
      return '';
    }

    function buildBatteryPillInnerHtml(pct, charging, prefixSvg) {
      const p = Math.max(0, Math.min(100, Math.round(Number(pct) || 0)));
      const chg = !!charging;
      const bolt = chg ? '<svg width="10" height="10" viewBox="0 0 24 24" fill="currentColor" aria-hidden="true"><polygon points="13 2 3 14 12 14 11 22 21 10 12 10 13 2"/></svg>' : '';
      const icon = '<svg width="14" height="10" viewBox="0 0 26 14" fill="none" aria-hidden="true"><rect x="1" y="1" width="21" height="12" rx="2.5" stroke="currentColor" stroke-width="1.8"/><rect x="23" y="4.5" width="2" height="5" rx="0.8" fill="currentColor"/><rect x="3.2" y="3.2" width="' + Math.max(1, (16.6 * p / 100)).toFixed(1) + '" height="7.6" rx="1" fill="currentColor"/></svg>';
      return (prefixSvg || '') + bolt + icon + '<span>' + p + '%</span>';
    }

    let lastBattPillSig = '';
    function renderBatteryPills(pct, charging) {
      const p = Math.max(0, Math.min(100, Math.round(Number(pct) || 0)));
      const chg = !!charging;
      const sig = p + ':' + (chg ? 1 : 0);
      if (sig === lastBattPillSig) return;
      lastBattPillSig = sig;
      const cls = 'batt-pill' + getPhoneBatteryPillStateClass(p, chg);
      const showBolt = chg && p < 100;
      const html = buildBatteryPillInnerHtml(p, showBolt, '');
      ['batt1', 'batt2', 'batt3', 'batt4'].forEach(id => {
        const el = document.getElementById(id);
        if (el) {
          el.className = cls;
          el.innerHTML = html;
          el.style.display = 'inline-flex';
        }
      });
    }

    function renderBluetoothBatteryPills(list) {
      const groups = ['btBattGroup1', 'btBattGroup', 'btBattGroup3']
        .map(id => document.getElementById(id))
        .filter(Boolean);
      if (!groups.length) return;
      const items = (!pcOfflineMode && Array.isArray(list))
        ? list.filter(dev => dev && typeof dev.battery === 'number' && isFinite(dev.battery) && dev.battery >= 0 && dev.battery <= 100)
        : [];
      if (!items.length) {
        if (lastBtBattGroupSig !== '') {
          lastBtBattGroupSig = '';
          groups.forEach(group => { group.innerHTML = ''; });
        }
        groups.forEach(group => { group.style.display = 'none'; });
        return;
      }
      const sig = items.map(dev => {
        const key = String(dev.mac || dev.name || '');
        const p = Math.max(0, Math.min(100, Math.round(Number(dev.battery))));
        const cat = String(dev.category || 'device').toLowerCase();
        return key + ':' + p + ':' + (dev.charging ? '1' : '0') + ':' + cat;
      }).join('|');
      if (sig === lastBtBattGroupSig && groups.every(g => g.style.display === 'inline-flex')) return;
      lastBtBattGroupSig = sig;
      groups.forEach(group => {
        group.innerHTML = '';
        for (let i = 0; i < items.length; i++) {
          const dev = items[i];
          const p = Math.max(0, Math.min(100, Math.round(Number(dev.battery))));
          const chg = !!dev.charging;
          const cat = String(dev.category || 'device').toLowerCase();
          const catSvg = BT_PILL_ICONS[cat] || BT_PILL_ICONS.device;
          const devName = String(dev.name || 'Bluetooth');
          const pill = document.createElement('span');
          pill.className = 'batt-pill bt-batt-pill' + getBatteryPillStateClass(p, chg);
          pill.setAttribute('role', 'button');
          pill.setAttribute('tabindex', '0');
          pill.title = devName + ' · ' + p + '%';
          pill.setAttribute('aria-label', devName + ' ' + p + '%');
          pill.innerHTML = buildBatteryPillInnerHtml(p, chg, catSvg);
          pill.onclick = function (ev) {
            if (ev && typeof ev.stopPropagation === 'function') ev.stopPropagation();
            if (typeof openBluetoothModal === 'function') openBluetoothModal();
          };
          group.appendChild(pill);
        }
        group.style.display = 'inline-flex';
      });
    }

    const WIFI_ON_SVG = '<svg width="13" height="13" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.1" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M5 12.55a11 11 0 0 1 14.08 0"/><path d="M1.42 9a16 16 0 0 1 21.16 0"/><path d="M8.53 16.11a6 6 0 0 1 6.95 0"/><line x1="12" y1="20" x2="12.01" y2="20"/></svg>';
    const WIFI_OFF_SVG = '<svg width="13" height="13" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.1" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><line x1="2" y1="2" x2="22" y2="22"/><path d="M8.5 16.5a5 5 0 0 1 7 0"/><path d="M2 8.82a15 15 0 0 1 4.17-2.65"/><path d="M10.66 5c4.01-.36 8.14.9 11.34 3.76"/><path d="M16.85 11.25a10 10 0 0 1 2.22 1.68"/><path d="M5 13a10 10 0 0 1 5.24-2.76"/><line x1="12" y1="20" x2="12.01" y2="20"/></svg>';
    const HDR_ALERT_THERMO_SVG = '<svg width="11" height="11" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M14 14.76V3.5a2.5 2.5 0 0 0-5 0v11.26a4.5 4.5 0 1 0 5 0z"/></svg>';
    const HDR_ALERT_WARN_SVG = '<svg width="11" height="11" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M10.29 3.86 1.82 18a2 2 0 0 0 1.71 3h16.94a2 2 0 0 0 1.71-3L13.71 3.86a2 2 0 0 0-3.42 0z"/><line x1="12" y1="9" x2="12" y2="13"/><line x1="12" y1="17" x2="12.01" y2="17"/></svg>';
    let lastWifiConnectedState = null;
    let lastRemoteConnectedState = null;
    let lastHdrMicMuted = null;
    let lastHdrSpkMuted = null;
    let lastHdrDiscordSig = '';
    let lastHdrAlertSig = '';
    let hdrAlertTarget = '';

    function renderWifiIndicator(connected) {
      const on = !!connected;
      if (lastWifiConnectedState === on) return;
      lastWifiConnectedState = on;
      ['wifiInd1', 'wifiInd2', 'wifiInd3'].forEach(function (id) {
        const el = document.getElementById(id);
        if (!el) return;
        el.classList.toggle('is-off', !on);
        el.innerHTML = on ? WIFI_ON_SVG : WIFI_OFF_SVG;
        el.title = on ? 'Wi-Fi conectado' : 'Sin Wi-Fi';
        el.setAttribute('aria-label', el.title);
      });
    }

    window.onNativeWifiState = function (info) {
      renderWifiIndicator(!!(info && info.connected));
    };

    let lastUsbTetherState = null;
    function renderUsbTetherIndicator(active) {
      const on = !!active;
      if (lastUsbTetherState === on) return;
      lastUsbTetherState = on;
      ['hdrUsbTether1', 'hdrUsbTether2', 'hdrUsbTether3'].forEach(function (id) {
        const el = document.getElementById(id);
        if (!el) return;
        el.classList.toggle('is-off', !on);
        el.classList.toggle('is-on', on);
        el.title = on ? 'USB Internet activo' : 'USB Internet apagado';
        el.setAttribute('aria-label', el.title);
      });
    }

    const HDR_AC_MODE_SVGS = {
      0: '<svg width="11" height="11" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.1" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M21 12a9 9 0 0 0-9-9 9.75 9.75 0 0 0-6.74 2.74L3 8"/><path d="M3 3v5h5"/><path d="M3 12a9 9 0 0 0 9 9 9.75 9.75 0 0 0 6.74-2.74L21 16"/><path d="M16 16h5v5"/></svg>',
      1: '<svg width="11" height="11" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.1" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><line x1="12" y1="2" x2="12" y2="22"/><line x1="2" y1="12" x2="22" y2="12"/><path d="m20 16-4-4 4-4"/><path d="m4 8 4 4-4 4"/><path d="m16 4-4 4-4-4"/><path d="m8 20 4-4 4 4"/></svg>',
      2: '<svg width="11" height="11" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.1" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 2.69l5.66 5.66a8 8 0 1 1-11.31 0z"/></svg>',
      3: '<svg width="11" height="11" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.1" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M17.7 7.7a2.5 2.5 0 1 1 1.8 4.3H2"/><path d="M9.6 4.6A2 2 0 1 1 11 8H2"/><path d="M12.6 19.4A2 2 0 1 0 14 16H2"/></svg>',
      4: '<svg width="11" height="11" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.1" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><circle cx="12" cy="12" r="4"/><path d="M12 2v2"/><path d="M12 20v2"/><path d="m4.93 4.93 1.41 1.41"/><path d="m17.66 17.66 1.41 1.41"/><path d="M2 12h2"/><path d="M20 12h2"/><path d="m6.34 17.66-1.41 1.41"/><path d="m19.07 4.93-1.41 1.41"/></svg>'
    };
    const HDR_AC_MODE_CLASSES = { 0: 'mode-auto', 1: 'mode-cool', 2: 'mode-dry', 3: 'mode-fan', 4: 'mode-heat' };
    const HDR_AC_MODE_NAMES = { 0: 'Auto', 1: 'Frío', 2: 'Seco', 3: 'Vent', 4: 'Calor' };
    const HDR_AC_FAN_NAMES = { 0: 'Auto', 1: 'Bajo', 2: 'Medio', 3: 'Alto' };
    let lastHdrAcKey = '';

    function renderHeaderAcStatus(st) {
      const ids = ['hdrAcBtn1', 'hdrAcBtn2', 'hdrAcBtn3'];
      if (!st || !st.power) {
        if (lastHdrAcKey === 'off') return;
        lastHdrAcKey = 'off';
        ids.forEach(function (id) {
          const el = document.getElementById(id);
          if (el) el.style.display = 'none';
        });
        return;
      }
      const rawMode = Number(st.mode);
      const mode = (rawMode >= 0 && rawMode <= 4 && Number.isInteger(rawMode)) ? rawMode : 1;
      const temp = Number(st.temp) || 24;
      const rawFan = Number(st.fan);
      const fan = (rawFan >= 0 && rawFan <= 3 && Number.isInteger(rawFan)) ? rawFan : 0;
      const key = 'on:' + mode + ':' + temp + ':' + fan;
      if (lastHdrAcKey === key) return;
      lastHdrAcKey = key;
      const modeCls = HDR_AC_MODE_CLASSES[mode] || 'mode-cool';
      const iconSvg = HDR_AC_MODE_SVGS[mode] || HDR_AC_MODE_SVGS[1];
      const fanHtml = (fan === 0)
        ? '<span class="hdr-ac-fan-auto">A</span>'
        : '<span class="hdr-ac-bar b1' + (fan >= 1 ? ' is-lit' : '') + '"></span><span class="hdr-ac-bar b2' + (fan >= 2 ? ' is-lit' : '') + '"></span><span class="hdr-ac-bar b3' + (fan >= 3 ? ' is-lit' : '') + '"></span>';
      const modeName = HDR_AC_MODE_NAMES[mode] || 'Frío';
      const fanName = HDR_AC_FAN_NAMES[fan] || 'Auto';
      const titleText = 'Aire encendido · ' + modeName + ' ' + temp + '°C · Fan ' + fanName;
      ids.forEach(function (id) {
        const el = document.getElementById(id);
        if (!el) return;
        el.style.display = 'inline-flex';
        el.classList.remove('mode-auto', 'mode-cool', 'mode-dry', 'mode-fan', 'mode-heat');
        el.classList.add(modeCls);
        const iconEl = el.querySelector('.hdr-ac-icon');
        if (iconEl) iconEl.innerHTML = iconSvg;
        const tempEl = el.querySelector('.hdr-ac-temp');
        if (tempEl) tempEl.textContent = temp + '°';
        const fanEl = el.querySelector('.hdr-ac-fan');
        if (fanEl) fanEl.innerHTML = fanHtml;
        el.title = titleText;
      });
    }

    function renderRemoteClientIndicator(connected) {
      const on = !!connected;
      if (lastRemoteConnectedState === on) return;
      lastRemoteConnectedState = on;
      ['hdrRemoteInd1', 'hdrRemoteInd2', 'hdrRemoteInd3'].forEach(function (id) {
        const el = document.getElementById(id);
        if (!el) return;
        el.style.display = on ? 'inline-flex' : 'none';
      });
    }

    window.onNativeRemoteState = function (info) {
      renderRemoteClientIndicator(!!(info && info.connected));
    };

    function renderHeaderMicMuteIndicator(muted) {
      const show = !pcOfflineMode && !!muted;
      if (lastHdrMicMuted === show) return;
      lastHdrMicMuted = show;
      ['hdrMicMuteBtn1', 'hdrMicMuteBtn2', 'hdrMicMuteBtn3'].forEach(function (id) {
        const btn = document.getElementById(id);
        if (btn) btn.style.display = show ? 'inline-flex' : 'none';
      });
    }

    function renderHeaderSpkMuteIndicator(muted) {
      const show = !pcOfflineMode && !!muted;
      if (lastHdrSpkMuted === show) return;
      lastHdrSpkMuted = show;
      ['hdrSpkMuteBtn1', 'hdrSpkMuteBtn2', 'hdrSpkMuteBtn3'].forEach(function (id) {
        const btn = document.getElementById(id);
        if (btn) btn.style.display = show ? 'inline-flex' : 'none';
      });
    }

    function renderHeaderAudioMuteIndicators(micMuted, spkMuted) {
      renderHeaderMicMuteIndicator(micMuted);
      renderHeaderSpkMuteIndicator(spkMuted);
    }

    async function onHdrSpkMuteClick(ev) {
      if (ev && typeof ev.stopPropagation === 'function') ev.stopPropagation();
      try {
        const res = await apiFetch('/api/volume/mute', { method: 'POST' });
        if (!res.ok) return;
        const d = await res.json();
        if (typeof d.muted === 'boolean') {
          updateVolMuteUI(d.muted);
          if (typeof showToast === 'function') {
            showToast(d.muted ? 'Audio de PC silenciado' : 'Audio de PC activado');
          }
        }
        setTimeout(() => { if (typeof schedulePoll === 'function') schedulePoll(true); }, 300);
      } catch (e) {
        if (typeof showToast === 'function') showToast('Sin conexión con la PC');
      }
    }

    function renderHeaderDiscordIndicator(dc) {
      const inVoice = !pcOfflineMode && !!(dc && dc.channelName);
      const count = (inVoice && Array.isArray(dc.participants)) ? dc.participants.length : 0;
      const chName = inVoice ? String(dc.channelName || '') : '';
      const sig = (inVoice ? '1' : '0') + '|' + count + '|' + chName;
      if (sig === lastHdrDiscordSig) return;
      lastHdrDiscordSig = sig;
      const tip = inVoice
        ? ('Discord: ' + chName + (count > 0 ? (' (' + count + ')') : ''))
        : 'Discord en canal de voz';
      ['hdrDiscordBtn1', 'hdrDiscordBtn2', 'hdrDiscordBtn3'].forEach(function (id) {
        const btn = document.getElementById(id);
        if (!btn) return;
        btn.style.display = inVoice ? 'inline-flex' : 'none';
        btn.title = tip;
        btn.setAttribute('aria-label', tip);
        const cntEl = btn.querySelector('.hdr-discord-cnt');
        if (cntEl) cntEl.textContent = count > 0 ? String(count) : '';
      });
    }

    function getEffectiveHwAlertCfg() {
      if (typeof hwAlertCfg !== 'undefined' && hwAlertCfg && typeof hwAlertCfg === 'object') {
        return hwAlertCfg;
      }
      if (lastStatsData && lastStatsData.prefs && lastStatsData.prefs.hwAlerts && typeof lastStatsData.prefs.hwAlerts === 'object') {
        return lastStatsData.prefs.hwAlerts;
      }
      return null;
    }

    function updateHeaderAlertIndicator(forcePcOffline) {
      let hwSeverity = '';
      const hwReasons = [];
      if (!forcePcOffline && !pcOfflineMode && lastStatsData) {
        const cfg = getEffectiveHwAlertCfg();
        const hwEnabled = !(cfg && cfg.enabled === false);
        if (hwEnabled) {
          const cpuLim = (cfg && Number(cfg.cpuTempC) > 0) ? Number(cfg.cpuTempC) : 85;
          const gpuLim = (cfg && Number(cfg.gpuTempC) > 0) ? Number(cfg.gpuTempC) : 85;
          const cpuTemp = (lastStatsData.cpu && lastStatsData.cpu.temp !== null && lastStatsData.cpu.temp !== undefined)
            ? Number(lastStatsData.cpu.temp) : null;
          const gpuTemp = (lastStatsData.gpu && lastStatsData.gpu.temp !== null && lastStatsData.gpu.temp !== undefined)
            ? Number(lastStatsData.gpu.temp) : null;
          if (cpuTemp !== null && isFinite(cpuTemp) && cpuLim > 0 && cpuTemp >= cpuLim) {
            hwReasons.push('CPU ' + Math.round(cpuTemp) + '°C');
            hwSeverity = (cpuTemp >= cpuLim + 5) ? 'crit' : (hwSeverity || 'warn');
          }
          if (gpuTemp !== null && isFinite(gpuTemp) && gpuLim > 0 && gpuTemp >= gpuLim) {
            hwReasons.push('GPU ' + Math.round(gpuTemp) + '°C');
            if (gpuTemp >= gpuLim + 5) hwSeverity = 'crit';
            else if (!hwSeverity) hwSeverity = 'warn';
          }
        }
      }

      let battSeverity = '';
      let battThermal = false;
      const battReasons = [];
      const bd = (typeof battDetailsState === 'object' && battDetailsState) ? battDetailsState : {};
      const health = String(bd.health || 'unknown').toLowerCase();
      const tempC = (typeof bd.tempC === 'number' && !isNaN(bd.tempC)) ? bd.tempC : null;
      const tempCfg = (typeof phoneBattTempAlertCfg === 'object' && phoneBattTempAlertCfg)
        ? phoneBattTempAlertCfg
        : { enabled: true, warnC: 40, critC: 45 };
      const tempTier = (typeof battTempAlertState === 'object' && battTempAlertState) ? battTempAlertState.activeTier : '';
      const isFaultHealth = (health === 'overheat' || health === 'dead' || health === 'over_voltage' || health === 'failure');

      if (tempCfg.enabled) {
        if (health === 'overheat' || tempTier === 'crit' || (tempC !== null && tempC >= tempCfg.critC)) {
          battSeverity = 'crit';
          battThermal = true;
          battReasons.push(tempC !== null ? ('Batería ' + tempC.toFixed(1) + ' °C') : 'Batería sobrecalentada');
        } else if (tempTier === 'warn' || (tempC !== null && tempC >= tempCfg.warnC)) {
          battSeverity = 'warn';
          battThermal = true;
          battReasons.push(tempC !== null ? ('Batería ' + tempC.toFixed(1) + ' °C') : 'Batería tibia');
        }
      }
      if (isFaultHealth && health !== 'overheat') {
        battSeverity = 'crit';
        battReasons.push('Salud de batería crítica');
      }

      const pct = (typeof bd.pct === 'number' && bd.pct >= 0)
        ? Math.round(bd.pct)
        : ((typeof battAlertState === 'object' && battAlertState && battAlertState.prevPct !== null) ? battAlertState.prevPct : -1);
      const charging = (typeof bd.pct === 'number' && bd.pct >= 0)
        ? !!bd.charging
        : !!(typeof battAlertState === 'object' && battAlertState && battAlertState.prevCharging);
      if (pct >= 0 && !charging && pct <= 50) {
        if (pct <= 30) {
          battSeverity = 'crit';
          battReasons.push('Batería ' + pct + '%');
        } else {
          if (!battSeverity) battSeverity = 'warn';
          battReasons.push('Batería ' + pct + '%');
        }
      }

      const active = !!(hwSeverity || battSeverity);
      const finalSeverity = (hwSeverity === 'crit' || battSeverity === 'crit') ? 'crit' : (active ? 'warn' : '');
      const target = hwSeverity ? 'hw' : (battSeverity ? 'batt' : '');
      const useThermo = !!(hwSeverity || battThermal);
      const allReasons = hwReasons.concat(battReasons);
      const tip = active
        ? ('Alerta: ' + allReasons.join(' · ') + (target === 'hw' ? ' · Ver historial térmico' : ' · Ver batería'))
        : 'Sin alertas';
      const sig = (active ? '1' : '0') + '|' + finalSeverity + '|' + target + '|' + (useThermo ? 't' : 'w') + '|' + tip;
      hdrAlertTarget = target;
      if (sig === lastHdrAlertSig) return;
      lastHdrAlertSig = sig;

      ['hdrAlertBtn1', 'hdrAlertBtn2', 'hdrAlertBtn3'].forEach(function (id) {
        const btn = document.getElementById(id);
        if (!btn) return;
        btn.style.display = active ? 'inline-flex' : 'none';
        btn.classList.toggle('is-warn', finalSeverity === 'warn');
        btn.classList.toggle('is-crit', finalSeverity === 'crit');
        btn.innerHTML = useThermo ? HDR_ALERT_THERMO_SVG : HDR_ALERT_WARN_SVG;
        btn.title = tip;
        btn.setAttribute('aria-label', tip);
      });
    }

    function onHdrAlertClick(ev) {
      if (ev && typeof ev.stopPropagation === 'function') ev.stopPropagation();
      if (hdrAlertTarget === 'hw') {
        if (typeof openTempHistoryModal === 'function') openTempHistoryModal('both');
      } else if (hdrAlertTarget === 'batt') {
        if (typeof openBatteryHealthModal === 'function') openBatteryHealthModal(ev);
      }
    }

    window.updateHeaderTimerBadges = function (st) {
      const count = (st && Number(st.count) > 0) ? Number(st.count) : 0;
      const acCount = (st && Number(st.acCount) > 0) ? Number(st.acCount) : 0;
      const tvCount = (st && Number(st.tvCount) > 0) ? Number(st.tvCount) : 0;
      let tip = 'Timers programados';
      if (count > 0) {
        const parts = [];
        if (acCount > 0) parts.push(acCount + ' Aire');
        if (tvCount > 0) parts.push(tvCount + ' TV');
        tip = count === 1
          ? ('1 timer activo' + (parts.length ? ' (' + parts[0] + ')' : ''))
          : (count + ' timers activos' + (parts.length ? ' (' + parts.join(' · ') + ')' : ''));
      }
      ['hdrTimerBtn1', 'hdrTimerBtn2', 'hdrTimerBtn3'].forEach(function (id) {
        const btn = document.getElementById(id);
        if (!btn) return;
        btn.style.display = count > 0 ? 'inline-flex' : 'none';
        btn.title = tip;
        btn.setAttribute('aria-label', tip);
        const cntEl = btn.querySelector('.hdr-timer-cnt');
        if (cntEl) cntEl.textContent = count >= 2 ? String(count) : '';
      });
    };

    (function initWifiIndicator() {
      let initial = (typeof navigator !== 'undefined' && typeof navigator.onLine === 'boolean') ? navigator.onLine : true;
      if (IS_NATIVE_APK && window.MandoNative && typeof window.MandoNative.getWifiState === 'function') {
        try {
          const parsed = JSON.parse(window.MandoNative.getWifiState() || '{}');
          if (parsed && typeof parsed.connected === 'boolean') initial = parsed.connected;
        } catch (e) {}
      }
      renderWifiIndicator(initial);
      if (typeof window !== 'undefined') {
        window.addEventListener('online', function () {
          if (!IS_NATIVE_APK) renderWifiIndicator(true);
        });
        window.addEventListener('offline', function () {
          if (!IS_NATIVE_APK) renderWifiIndicator(false);
        });
      }
    })();

    (function initRemoteClientIndicator() {
      let initial = false;
      if (IS_NATIVE_APK && window.MandoNative && typeof window.MandoNative.getRemoteClientState === 'function') {
        try {
          const parsed = JSON.parse(window.MandoNative.getRemoteClientState() || '{}');
          if (parsed && typeof parsed.connected === 'boolean') initial = parsed.connected;
        } catch (e) {}
      }
      renderRemoteClientIndicator(initial);
    })();

    renderUsbTetherIndicator(false);

    function showBatteryAlert(tier, msg, autoDismissMs) {
      const banner = document.getElementById('battAlertBanner');
      const msgEl = document.getElementById('battAlertMsg');
      if (!banner || !msgEl) return;
      clearTimeout(battAlertState.timer);
      battAlertState.currentTier = tier;
      msgEl.textContent = msg;
      banner.className = 'batt-alert-banner show ' + tier;
      if (autoDismissMs > 0) {
        battAlertState.timer = setTimeout(() => {
          dismissBatteryAlert();
        }, autoDismissMs);
      }
    }

    function dismissBatteryAlert() {
      clearTimeout(battAlertState.timer);
      battAlertState.timer = null;
      battAlertState.currentTier = '';
      const banner = document.getElementById('battAlertBanner');
      if (banner) banner.classList.remove('show', 'mild', 'low20', 'crit10');
    }

    function evaluateBatteryAlerts(pct, charging) {
      const p = Math.max(0, Math.min(100, Math.round(Number(pct) || 0)));
      const chg = !!charging;
      const prevP = battAlertState.prevPct;
      const prevChg = battAlertState.prevCharging;

      // Hysteresis resets: reset when charging or +4% above threshold
      if (chg || p >= 54) battAlertState.fired50 = false;
      if (chg || p >= 34) battAlertState.fired30 = false;
      if (chg || p >= 19) battAlertState.fired15 = false;

      if (chg) {
        // Auto-dismiss any active discharging / low / critical alert banner when charger connects
        if (battAlertState.currentTier === 'mild' || battAlertState.currentTier === 'low20' || battAlertState.currentTier === 'crit10') {
          dismissBatteryAlert();
        }
      } else if (prevP === null) {
        // Startup check: fire highest applicable tier once if already unplugged at <= 50%
        if (p <= 15) {
          battAlertState.fired15 = true;
          battAlertState.fired30 = true;
          battAlertState.fired50 = true;
          showBatteryAlert('crit10', '🚨 ¡Batería crítica (' + p + '%)! Conectá el cargador YA', 0);
          nativeVibrate('critical10', [400, 100, 400, 100, 500, 120, 500]);
        } else if (p <= 30) {
          battAlertState.fired30 = true;
          battAlertState.fired50 = true;
          showBatteryAlert('low20', '⚠️ ¡Batería baja (' + p + '%)! Se descarga rápido, conectalo', 14000);
          nativeVibrate('low20', [280, 100, 280, 100, 340]);
        } else if (p <= 50) {
          battAlertState.fired50 = true;
          showBatteryAlert('low20', '⚠️ Batería al ' + p + '% · Conectá el Mi A1 pronto', 10000);
          nativeVibrate('low20', [200, 90, 200]);
        }
      } else {
        if (p <= 15 && !battAlertState.fired15) {
          battAlertState.fired15 = true;
          battAlertState.fired30 = true;
          battAlertState.fired50 = true;
          showBatteryAlert('crit10', '🚨 ¡Batería crítica (' + p + '%)! Conectá el cargador YA', 0);
          nativeVibrate('critical10', [400, 100, 400, 100, 500, 120, 500]);
        } else if (p <= 30 && !battAlertState.fired30) {
          battAlertState.fired30 = true;
          battAlertState.fired50 = true;
          showBatteryAlert('low20', '⚠️ ¡Batería baja (' + p + '%)! Se descarga rápido, conectalo', 14000);
          nativeVibrate('low20', [280, 100, 280, 100, 340]);
        } else if (p <= 50 && !battAlertState.fired50) {
          battAlertState.fired50 = true;
          showBatteryAlert('low20', '⚠️ Batería al ' + p + '% · Conectá el Mi A1 pronto', 10000);
          nativeVibrate('low20', [200, 90, 200]);
        } else if (prevChg === true) {
          showBatteryAlert('mild', '⚡ Celular desconectado · Batería descargándose (' + p + '%)', 6000);
          nativeVibrate('voice_soft', [55]);
        }
      }

      battAlertState.prevPct = p;
      battAlertState.prevCharging = chg;
      updateHeaderAlertIndicator();
    }

    const BATT_TEMP_CFG_KEY = 'mando_batt_temp_alerts_v1';

    function sanitizePhoneBattTempAlertCfg(raw) {
      var src = (raw && typeof raw === 'object') ? raw : {};
      var enabled = (typeof src.enabled === 'boolean') ? src.enabled : true;
      var warn = Number(src.warnC);
      if (isNaN(warn) || !isFinite(warn)) warn = 40;
      warn = Math.max(35, Math.min(55, Math.round(warn)));
      var crit = Number(src.critC);
      if (isNaN(crit) || !isFinite(crit)) crit = 45;
      crit = Math.max(Math.max(40, warn + 2), Math.min(60, Math.round(crit)));
      return { enabled: enabled, warnC: warn, critC: crit };
    }

    function loadPhoneBattTempAlertCfg() {
      try {
        var raw = localStorage.getItem(BATT_TEMP_CFG_KEY);
        if (raw) {
          return sanitizePhoneBattTempAlertCfg(JSON.parse(raw));
        }
      } catch (e) {}
      return { enabled: true, warnC: 40, critC: 45 };
    }

    function savePhoneBattTempAlertCfg(cfg) {
      try {
        localStorage.setItem(BATT_TEMP_CFG_KEY, JSON.stringify(cfg));
      } catch (e) {}
    }

    let phoneBattTempAlertCfg = loadPhoneBattTempAlertCfg();
    const battTempAlertState = {
      activeTier: '',
      firedWarn: false,
      firedCrit: false
    };
    let battTempWatchTimer = null;

    function updateBatteryTempBannerText(tier, tempC, isOverheatHealth) {
      var badgeEl = document.getElementById('battTempAlertBadge');
      var msgEl = document.getElementById('battTempAlertMsg');
      var subEl = document.getElementById('battTempAlertSub');
      var hasTemp = (typeof tempC === 'number' && !isNaN(tempC));
      var tempStr = hasTemp ? (tempC.toFixed(1) + ' °C') : 'alta';
      if (tier === 'crit') {
        if (badgeEl) badgeEl.textContent = '!!';
        if (msgEl) {
          msgEl.textContent = isOverheatHealth
            ? ('¡Batería sobrecalentada (' + tempStr + ')!')
            : ('¡Temperatura peligrosa de batería (' + tempStr + ')!');
        }
        if (subEl) {
          subEl.textContent = 'Alerta crítica (≥ ' + phoneBattTempAlertCfg.critC + ' °C) · Desconectá el cable para proteger la batería';
        }
      } else {
        if (badgeEl) badgeEl.textContent = '!';
        if (msgEl) msgEl.textContent = 'Temperatura de batería elevada (' + tempStr + ')';
        if (subEl) {
          subEl.textContent = 'Alerta leve (≥ ' + phoneBattTempAlertCfg.warnC + ' °C) · Ventilá el celular o bajá el brillo';
        }
      }
    }

    function showBatteryTempAlert(tier, tempC, isOverheatHealth) {
      var banner = document.getElementById('battTempAlertBanner');
      if (!banner) return;
      updateBatteryTempBannerText(tier, tempC, isOverheatHealth);
      banner.className = 'batt-temp-alert-banner show ' + tier;
    }

    window.dismissBatteryTempAlert = function (ev) {
      if (ev && typeof ev.stopPropagation === 'function') {
        ev.stopPropagation();
      }
      battTempAlertState.activeTier = '';
      var banner = document.getElementById('battTempAlertBanner');
      if (banner) banner.classList.remove('show', 'warn', 'crit');
      updateHeaderAlertIndicator();
    };

    function evaluateBatteryTempAlerts(details) {
      if (!phoneBattTempAlertCfg.enabled) {
        if (battTempAlertState.activeTier) window.dismissBatteryTempAlert();
        battTempAlertState.firedWarn = false;
        battTempAlertState.firedCrit = false;
        return;
      }
      if (!details || typeof details !== 'object') return;
      var temp = (typeof details.tempC === 'number' && !isNaN(details.tempC)) ? details.tempC : null;
      var health = (details.health || 'unknown').toLowerCase();
      var isOverheat = (health === 'overheat');
      if (temp === null && !isOverheat) return;

      var warnC = phoneBattTempAlertCfg.warnC;
      var critC = phoneBattTempAlertCfg.critC;

      // Hysteresis resets (2 °C) — does NOT auto-close an already visible banner
      if (temp !== null && temp <= warnC - 2) {
        battTempAlertState.firedWarn = false;
      }
      if (temp !== null && temp <= critC - 2 && !isOverheat) {
        battTempAlertState.firedCrit = false;
      }

      if (isOverheat || (temp !== null && temp >= critC)) {
        if (battTempAlertState.activeTier === 'crit') {
          updateBatteryTempBannerText('crit', temp, isOverheat);
        } else if (!battTempAlertState.firedCrit) {
          battTempAlertState.firedCrit = true;
          battTempAlertState.firedWarn = true;
          battTempAlertState.activeTier = 'crit';
          showBatteryTempAlert('crit', temp, isOverheat);
          nativeVibrate('critical10', [400, 100, 400, 100, 500, 120, 500]);
        }
      } else if (temp !== null && temp >= warnC) {
        if (battTempAlertState.activeTier === 'warn') {
          updateBatteryTempBannerText('warn', temp, false);
        } else if (battTempAlertState.activeTier !== 'crit' && !battTempAlertState.firedWarn) {
          battTempAlertState.firedWarn = true;
          battTempAlertState.activeTier = 'warn';
          showBatteryTempAlert('warn', temp, false);
          nativeVibrate('low20', [240, 120, 240]);
        }
      }
      updateHeaderAlertIndicator();
    }

    window.applyPhoneBattTempAlertConfig = function (cfg) {
      phoneBattTempAlertCfg = sanitizePhoneBattTempAlertCfg(cfg);
      savePhoneBattTempAlertCfg(phoneBattTempAlertCfg);
      if (!phoneBattTempAlertCfg.enabled) {
        window.dismissBatteryTempAlert();
        battTempAlertState.firedWarn = false;
        battTempAlertState.firedCrit = false;
      } else {
        evaluateBatteryTempAlerts(battDetailsState);
      }
      if (isBatteryHealthModalOpen()) {
        renderBatteryHealthModal(battDetailsState);
      }
      updateHeaderAlertIndicator();
    };

    let battDetailsState = {
      pct: -1,
      charging: false,
      status: 'unknown',
      source: 'none',
      health: 'unknown',
      tempC: null,
      voltageMv: -1,
      currentMa: null,
      chargeCounterMah: -1,
      chargeTimeMin: -1,
      tech: '',
      isNative: false
    };
    let battHealthPollTimer = null;

    function isBatteryHealthModalOpen() {
      var modal = document.getElementById('batteryHealthModal');
      return !!(modal && modal.classList && modal.classList.contains('open'));
    }

    function readBatteryDetailsNow() {
      if (IS_NATIVE_APK && window.MandoNative && typeof window.MandoNative.getBatteryDetailsJson === 'function') {
        try {
          var raw = window.MandoNative.getBatteryDetailsJson();
          if (raw) {
            var parsed = JSON.parse(raw);
            if (parsed && typeof parsed === 'object') {
              parsed.isNative = true;
              battDetailsState = parsed;
              return parsed;
            }
          }
        } catch (e) {}
      }
      if (battDetailsState.pct < 0 && battAlertState.prevPct !== null) {
        battDetailsState.pct = battAlertState.prevPct;
        battDetailsState.charging = !!battAlertState.prevCharging;
        battDetailsState.status = battAlertState.prevCharging ? 'charging' : 'discharging';
      }
      return battDetailsState;
    }

    function formatChargeEta(min) {
      var m = Math.round(Number(min) || 0);
      if (m <= 0) return '';
      if (m < 60) return '~' + m + ' min';
      var h = Math.floor(m / 60);
      var r = m % 60;
      return r > 0 ? ('~' + h + 'h ' + r + 'm') : ('~' + h + 'h');
    }

    function formatBatterySubtitle(d) {
      var status = d && d.status ? d.status : (d && d.charging ? 'charging' : 'unknown');
      var src = d && d.source ? d.source : 'none';
      var srcLbl = '';
      if (src === 'ac') srcLbl = 'cargador';
      else if (src === 'usb') srcLbl = 'USB';
      else if (src === 'wireless') srcLbl = 'inalámbrica';

      var main = 'Estado desconocido';
      if (status === 'full') {
        main = srcLbl ? ('Carga completa · ' + srcLbl) : 'Carga completa';
      } else if (status === 'charging' || (d && d.charging)) {
        if (src === 'wireless') main = 'Carga inalámbrica';
        else if (srcLbl) main = 'Cargando por ' + srcLbl;
        else main = 'Cargando';
      } else if (status === 'not_charging') {
        main = srcLbl ? ('Conectado sin cargar · ' + srcLbl) : 'Sin cargar';
      } else if (status === 'discharging') {
        main = 'Descargando';
      }

      var eta = (d && d.chargeTimeMin > 0 && status === 'charging') ? formatChargeEta(d.chargeTimeMin) : '';
      return eta ? (main + ' · ' + eta) : main;
    }

    function renderBatteryHealthModal(d) {
      var data = d || battDetailsState;
      var pct = (typeof data.pct === 'number' && data.pct >= 0) ? Math.max(0, Math.min(100, Math.round(data.pct))) : -1;
      var charging = !!data.charging;
      var temp = (typeof data.tempC === 'number' && !isNaN(data.tempC)) ? data.tempC : null;
      var health = (data.health || 'unknown').toLowerCase();
      var voltMv = (typeof data.voltageMv === 'number' && data.voltageMv > 0) ? data.voltageMv : -1;
      var currMa = (typeof data.currentMa === 'number' && !isNaN(data.currentMa)) ? Math.round(data.currentMa) : null;
      var capMah = (typeof data.chargeCounterMah === 'number' && data.chargeCounterMah > 0) ? Math.round(data.chargeCounterMah) : -1;
      var tech = data.tech ? String(data.tech).trim() : '';

      var subEl = document.getElementById('battHealthSub');
      var pctEl = document.getElementById('battHealthPctVal');
      var barEl = document.getElementById('battHealthBarFill');
      var capEl = document.getElementById('battHealthCapSub');
      var tempEl = document.getElementById('battHealthTempVal');
      var tempBadgeEl = document.getElementById('battHealthTempBadge');
      var stateEl = document.getElementById('battHealthStateVal');
      var voltEl = document.getElementById('battHealthVoltVal');
      var currEl = document.getElementById('battHealthCurrVal');
      var bannerEl = document.getElementById('battHealthBanner');
      var iconEl = document.getElementById('battHealthIcon');

      if (subEl) subEl.textContent = formatBatterySubtitle(data);
      if (pctEl) pctEl.textContent = pct >= 0 ? (pct + '%') : '--%';

      var levelTone = 'is-ok';
      if (!charging && pct >= 0 && pct <= 15) levelTone = 'is-crit';
      else if (!charging && pct >= 0 && pct <= 25) levelTone = 'is-warn';
      if (barEl) {
        barEl.style.width = (pct >= 0 ? pct : 0) + '%';
        barEl.className = 'batt-health-bar-fill ' + levelTone;
      }

      if (capEl) {
        var capParts = [];
        if (capMah > 0) capParts.push('~' + capMah + ' mAh');
        if (tech) capParts.push(tech);
        capEl.textContent = capParts.length > 0 ? capParts.join(' · ') : (data.isNative ? 'Sin dato de capacidad' : 'Modo navegador');
      }

      var tempTone = '';
      var tempText = 'Sin sensor';
      var warnTempC = phoneBattTempAlertCfg.warnC;
      var critTempC = phoneBattTempAlertCfg.critC;
      if (temp !== null) {
        if (tempEl) tempEl.textContent = temp.toFixed(1) + ' °C';
        if (temp < 15) { tempTone = 'is-cold'; tempText = 'Fría'; }
        else if (temp < warnTempC) { tempTone = 'is-ok'; tempText = 'Normal'; }
        else if (temp < critTempC) { tempTone = 'is-warn'; tempText = 'Tibia'; }
        else { tempTone = 'is-crit'; tempText = 'Peligrosa'; }
      } else {
        if (tempEl) tempEl.textContent = '-- °C';
      }
      if (tempBadgeEl) {
        tempBadgeEl.textContent = tempText;
        tempBadgeEl.className = 'batt-health-temp-badge' + (tempTone ? (' ' + tempTone) : '');
      }

      var healthMap = {
        good: { label: 'Buena', tone: 'is-ok' },
        overheat: { label: 'Sobrecalentada', tone: 'is-crit' },
        dead: { label: 'Agotada', tone: 'is-crit' },
        over_voltage: { label: 'Sobrevoltaje', tone: 'is-crit' },
        cold: { label: 'Fría', tone: 'is-cold' },
        failure: { label: 'Falla', tone: 'is-crit' }
      };
      var hInfo = healthMap[health] || { label: '--', tone: '' };
      if (stateEl) {
        stateEl.textContent = hInfo.label;
        stateEl.className = 'batt-health-pill-v' + (hInfo.tone ? (' ' + hInfo.tone) : '');
      }

      if (voltEl) {
        voltEl.textContent = voltMv > 0 ? ((voltMv / 1000).toFixed(2) + ' V') : '--';
        voltEl.className = 'batt-health-pill-v';
      }

      if (currEl) {
        if (currMa !== null) {
          var sign = currMa > 0 ? '+' : '';
          var currTxt = sign + currMa + ' mA';
          if (voltMv > 0 && Math.abs(currMa) >= 20) {
            var watts = (voltMv / 1000) * (Math.abs(currMa) / 1000);
            currTxt += ' · ' + watts.toFixed(1) + ' W';
          }
          currEl.textContent = currTxt;
          currEl.className = 'batt-health-pill-v' + (currMa > 0 ? ' is-ok' : '');
        } else {
          currEl.textContent = '--';
          currEl.className = 'batt-health-pill-v';
        }
      }

      var bannerMsg = 'Batería en buen estado · Actualización en vivo.';
      var bannerTone = '';
      var overallTone = '';
      if (health === 'overheat') {
        bannerMsg = 'Alerta: batería sobrecalentada. Desconectá el cable y dejala enfriar.';
        bannerTone = 'is-crit';
        overallTone = 'is-crit';
      } else if (health === 'dead') {
        bannerMsg = 'Alerta: Android reporta batería agotada o muy degradada.';
        bannerTone = 'is-crit';
        overallTone = 'is-crit';
      } else if (health === 'over_voltage') {
        bannerMsg = 'Alerta: sobrevoltaje detectado. Revisá el cable o cargador.';
        bannerTone = 'is-crit';
        overallTone = 'is-crit';
      } else if (health === 'failure') {
        bannerMsg = 'Alerta: falla reportada en el sensor o batería.';
        bannerTone = 'is-crit';
        overallTone = 'is-crit';
      } else if (temp !== null && temp >= critTempC) {
        bannerMsg = 'Temperatura peligrosa (≥ ' + critTempC + ' °C): desconectá el cable y dejala enfriar.';
        bannerTone = 'is-crit';
        overallTone = 'is-crit';
      } else if (temp !== null && temp >= warnTempC) {
        bannerMsg = 'Temperatura elevada (≥ ' + warnTempC + ' °C): ventilá el celular o bajá el brillo.';
        bannerTone = 'is-warn';
        overallTone = 'is-warn';
      } else if (!data.isNative) {
        bannerMsg = 'Sensores avanzados disponibles en la app Android.';
      } else if (charging && pct >= 98) {
        bannerMsg = 'Carga completa conectada · Temperatura estable.';
      } else if (!charging && pct >= 0 && pct <= 15) {
        bannerMsg = 'Nivel bajo: conectá el cargador pronto.';
        bannerTone = 'is-crit';
        overallTone = 'is-crit';
      } else if (!charging && pct >= 0 && pct <= 25) {
        overallTone = 'is-warn';
      }

      if (bannerEl) {
        bannerEl.textContent = bannerMsg;
        bannerEl.className = 'batt-health-banner' + (bannerTone ? (' ' + bannerTone) : '');
      }
      if (iconEl) {
        iconEl.className = 'batt-health-icon' + (overallTone ? (' ' + overallTone) : '');
        var fillW = pct >= 0 ? Math.max(1.5, (14.4 * pct / 100)).toFixed(1) : '8';
        var boltPath = charging ? '<polygon points="11 2 6 10 10 10 9 16 14 8 10 8 11 2" fill="currentColor" opacity="0.95"/>' : '';
        iconEl.innerHTML = '<svg width="20" height="20" viewBox="0 0 24 24" fill="none">' +
          '<rect x="2" y="6" width="18" height="12" rx="3" stroke="currentColor" stroke-width="1.8"/>' +
          '<rect x="21" y="9.5" width="2" height="5" rx="1" fill="currentColor"/>' +
          '<rect x="4" y="8" width="' + fillW + '" height="8" rx="1.5" fill="currentColor" opacity="0.35"/>' +
          (charging ? '<g transform="translate(1,3)">' + boltPath + '</g>' : '') +
          '</svg>';
      }
    }

    window.__onNativeBatteryDetails = function (details) {
      if (!details || typeof details !== 'object') return;
      details.isNative = true;
      battDetailsState = details;
      evaluateBatteryTempAlerts(details);
      updateHeaderAlertIndicator();
      if (isBatteryHealthModalOpen()) {
        renderBatteryHealthModal(details);
      }
    };

    window.openBatteryHealthModal = function (ev) {
      if (ev && typeof ev.stopPropagation === 'function') {
        ev.stopPropagation();
      }
      var modal = document.getElementById('batteryHealthModal');
      if (!modal) return;
      if (battHealthPollTimer) {
        clearInterval(battHealthPollTimer);
        battHealthPollTimer = null;
      }
      renderBatteryHealthModal(readBatteryDetailsNow());
      modal.classList.add('open');
      battHealthPollTimer = setInterval(function () {
        if (!isBatteryHealthModalOpen()) {
          clearInterval(battHealthPollTimer);
          battHealthPollTimer = null;
          return;
        }
        if (appHidden || document.hidden || standbyBlackoutActive) return;
        renderBatteryHealthModal(readBatteryDetailsNow());
      }, 2000);
    };

    window.closeBatteryHealthModal = function () {
      var modal = document.getElementById('batteryHealthModal');
      if (modal) modal.classList.remove('open');
      if (battHealthPollTimer) {
        clearInterval(battHealthPollTimer);
        battHealthPollTimer = null;
      }
    };

    window.__onNativeBattery = function (pct, charging) {
      const p = Math.max(0, Math.min(100, Math.round(Number(pct) || 0)));
      const chg = !!charging;
      renderBatteryPills(p, chg);
      evaluateBatteryAlerts(p, chg);
    };

    function initBatteryIndicator() {
      if (IS_NATIVE_APK && typeof window.MandoNative.getBatteryJson === 'function') {
        try {
          if (typeof window.MandoNative.getBatteryDetailsJson === 'function') {
            const rawD = window.MandoNative.getBatteryDetailsJson();
            if (rawD) {
              const parsedD = JSON.parse(rawD);
              if (parsedD && typeof parsedD === 'object') {
                parsedD.isNative = true;
                battDetailsState = parsedD;
                evaluateBatteryTempAlerts(parsedD);
              }
            }
          }
          if (!battTempWatchTimer && typeof window.MandoNative.getBatteryDetailsJson === 'function') {
            battTempWatchTimer = setInterval(function () {
              if (appHidden || document.hidden || standbyBlackoutActive) return;
              var d = readBatteryDetailsNow();
              evaluateBatteryTempAlerts(d);
            }, 30000);
          }
          const raw = window.MandoNative.getBatteryJson();
          if (raw) {
            const b = JSON.parse(raw);
            if (b && typeof b.pct === 'number' && b.pct >= 0) {
              window.__onNativeBattery(b.pct, !!b.charging);
            }
          }
        } catch (e) {}
        return;
      }
      if (!navigator.getBattery) return;
      navigator.getBattery().then(batt => {
        function updateFromBrowser() {
          var pct = Math.round(batt.level * 100);
          var chg = !!batt.charging;
          battDetailsState = {
            pct: pct,
            charging: chg,
            status: chg ? (pct >= 100 ? 'full' : 'charging') : 'discharging',
            source: 'none',
            health: 'unknown',
            tempC: null,
            voltageMv: -1,
            currentMa: null,
            chargeCounterMah: -1,
            chargeTimeMin: (chg && isFinite(batt.chargingTime) && batt.chargingTime > 0) ? Math.max(1, Math.round(batt.chargingTime / 60)) : -1,
            tech: '',
            isNative: false
          };
          window.__onNativeBattery(pct, chg);
          if (isBatteryHealthModalOpen()) renderBatteryHealthModal(battDetailsState);
        }
        updateFromBrowser();
        batt.addEventListener('levelchange', updateFromBrowser);
        batt.addEventListener('chargingchange', updateFromBrowser);
      }).catch(() => {});
    }
    initBatteryIndicator();

    function getAudioDeviceIcon(name) {
      const n = (name || '').toLowerCase();
      if (/auricular|headphone|headset|earphone|bohne|buds|airpod/.test(n)) {
        return '<svg width="21" height="21" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M3 18v-6a9 9 0 0 1 18 0v6"/><path d="M21 19a2 2 0 0 1-2 2h-1a2 2 0 0 1-2-2v-3a2 2 0 0 1 2-2h3zM3 19a2 2 0 0 0 2 2h1a2 2 0 0 0 2-2v-3a2 2 0 0 0-2-2H3z"/></svg>';
      }
      if (/tv|ftv|philips|samsung|lg|sony|hdmi|monitor|display|nvidia high definition/.test(n)) {
        return '<svg width="21" height="21" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="2" y="4" width="20" height="14" rx="2"/><line x1="8" y1="21" x2="16" y2="21"/><line x1="12" y1="18" x2="12" y2="21"/></svg>';
      }
      return '<svg width="21" height="21" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="4" y="2" width="16" height="20" rx="2"/><circle cx="12" cy="14" r="4"/><line x1="12" y1="6" x2="12.01" y2="6"/></svg>';
    }

    function getAudioInputIcon(name) {
      const n = (name || '').toLowerCase();
      if (/cam|webcam|cámara|camera/.test(n)) {
        return '<svg width="19" height="19" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M23 7l-7 5 7 5V7z"/><rect x="1" y="5" width="15" height="14" rx="2"/></svg>';
      }
      if (/auricular|headset|buds|airpod|bluetooth/.test(n)) {
        return '<svg width="19" height="19" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M3 18v-6a9 9 0 0 1 18 0v6"/><path d="M21 19a2 2 0 0 1-2 2h-1a2 2 0 0 1-2-2v-3a2 2 0 0 1 2-2h3zM3 19a2 2 0 0 0 2 2h1a2 2 0 0 0 2-2v-3a2 2 0 0 0-2-2H3z"/></svg>';
      }
      return '<svg width="19" height="19" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 1a3 3 0 0 0-3 3v8a3 3 0 0 0 6 0V4a3 3 0 0 0-3-3z"/><path d="M19 10v2a7 7 0 0 1-14 0v-2"/><line x1="12" y1="19" x2="12" y2="23"/><line x1="8" y1="23" x2="16" y2="23"/></svg>';
    }

    let audioHubTimer = null;
    let audioDevsInFlight = false;
    let audioInputsInFlight = false;
    let mixerSessInFlight = false;
    let phoneMicPollInFlight = false;
    let lastAudioDevsSig = '';
    let lastAudioInputsSig = '';
    let lastMixerSessSig = '';
    let audioInputsOpen = false;
    let audioInputsUserPinned = false;
    let mixerDraggingProc = null;
    let mixerDragClearTimer = null;
    const appVolTimers = {};
    let phoneMicState = 'stopped';
    let phoneMicRefreshTimer = null;

    function updatePhoneMicBtnUI(state) {
      const next = (state === 'streaming' || state === 'connecting') ? state : 'stopped';
      phoneMicState = next;
      const btn = document.getElementById('btnPhoneMic');
      const lbl = document.getElementById('phoneMicLabel');
      if (btn) {
        btn.classList.toggle('connecting', next === 'connecting');
        btn.classList.toggle('active', next === 'streaming');
        btn.setAttribute('aria-pressed', (next === 'streaming' || next === 'connecting') ? 'true' : 'false');
      }
      if (lbl) {
        if (next === 'streaming') {
          lbl.textContent = 'Mic Activo';
        } else if (next === 'connecting') {
          lbl.textContent = 'Conectando...';
        } else {
          lbl.textContent = 'Mic Celular';
        }
      }
      const edgeTab = document.getElementById('phoneMicEdgeTab');
      const edgeLbl = document.getElementById('phoneMicEdgeLabel');
      if (edgeTab) {
        edgeTab.classList.toggle('show', next === 'streaming' || next === 'connecting');
        edgeTab.classList.toggle('connecting', next === 'connecting');
      }
      if (edgeLbl) {
        edgeLbl.textContent = (next === 'connecting') ? 'MIC...' : 'MIC';
      }
    }

    function schedulePhoneMicInputsRefresh() {
      clearTimeout(phoneMicRefreshTimer);
      phoneMicRefreshTimer = setTimeout(function () {
        lastAudioInputsSig = '';
        loadAudioHubInputs(true);
      }, 350);
    }

    window.onNativePhoneMicEvent = function (state, msg) {
      const prev = phoneMicState;
      const s = String(state || '').toLowerCase();
      if (s === 'error') {
        updatePhoneMicBtnUI('stopped');
        showToast(msg || 'Error de micrófono', 'error');
        if (prev === 'streaming' || prev === 'connecting') {
          schedulePhoneMicInputsRefresh();
        }
        return;
      }
      if (s === 'streaming') {
        updatePhoneMicBtnUI('streaming');
        if (prev !== 'streaming' && msg !== 'resumed') {
          showToast('Micrófono celular activo', 'success');
        }
        schedulePhoneMicInputsRefresh();
        return;
      }
      if (s === 'connecting') {
        updatePhoneMicBtnUI('connecting');
        return;
      }
      updatePhoneMicBtnUI('stopped');
      if ((prev === 'streaming' || prev === 'connecting') && msg) {
        showToast(msg);
      }
      schedulePhoneMicInputsRefresh();
    };

    function togglePhoneMic() {
      if (phoneMicState === 'streaming' || phoneMicState === 'connecting') {
        if (IS_NATIVE_APK && window.MandoNative && typeof window.MandoNative.stopPhoneMic === 'function') {
          try {
            window.MandoNative.stopPhoneMic();
          } catch (e) {}
        }
        apiFetch('/api/audio/phonemic/stop', { method: 'POST' }).catch(function () {});
        updatePhoneMicBtnUI('stopped');
        schedulePhoneMicInputsRefresh();
        return;
      }
      if (!IS_NATIVE_APK || !window.MandoNative || typeof window.MandoNative.startPhoneMic !== 'function') {
        showToast('Usá la app Android para el micrófono');
        return;
      }
      updatePhoneMicBtnUI('connecting');
      try {
        const ok = window.MandoNative.startPhoneMic();
        if (ok === false && phoneMicState === 'connecting') {
          updatePhoneMicBtnUI('stopped');
        }
      } catch (e) {
        updatePhoneMicBtnUI('stopped');
        showToast('Error de micrófono', 'error');
      }
    }

    async function pollPhoneMicStatus() {
      if (phoneMicPollInFlight) return;
      phoneMicPollInFlight = true;
      let nativeActive = null;
      if (IS_NATIVE_APK && window.MandoNative && typeof window.MandoNative.isPhoneMicActive === 'function') {
        try {
          nativeActive = !!window.MandoNative.isPhoneMicActive();
        } catch (e) {
          nativeActive = null;
        }
      }
      try {
        const res = await apiFetch('/api/audio/phonemic/status', { cache: 'no-store' });
        if (!res || !res.ok) return;
        const d = await res.json();
        const serverStreaming = !!(d && d.streaming);
        const serverActive = !!(d && d.active);
        if (nativeActive === true) {
          updatePhoneMicBtnUI(serverStreaming ? 'streaming' : (phoneMicState === 'streaming' ? 'streaming' : 'connecting'));
        } else if (nativeActive === false) {
          if (phoneMicState !== 'connecting' || !serverActive) {
            updatePhoneMicBtnUI(serverStreaming ? 'streaming' : 'stopped');
          }
        } else {
          if (serverStreaming) {
            updatePhoneMicBtnUI('streaming');
          } else if (serverActive) {
            updatePhoneMicBtnUI('connecting');
          } else {
            updatePhoneMicBtnUI('stopped');
          }
        }
      } catch (e) {
        if (nativeActive === false && phoneMicState === 'streaming') {
          updatePhoneMicBtnUI('stopped');
        }
      } finally {
        phoneMicPollInFlight = false;
      }
    }

    if (IS_NATIVE_APK && window.MandoNative && typeof window.MandoNative.isPhoneMicActive === 'function') {
      try {
        if (window.MandoNative.isPhoneMicActive()) updatePhoneMicBtnUI('streaming');
      } catch (e) {}
    }

    function setAudioInputsDrawerOpen(open, fromUser) {
      audioInputsOpen = !!open;
      if (fromUser) {
        audioInputsUserPinned = !!open;
      } else {
        audioInputsUserPinned = false;
      }
      const drawer = document.getElementById('audioInputsDrawer');
      if (drawer) {
        drawer.classList.toggle('open', audioInputsOpen);
      }
    }

    function toggleAudioInputsDrawer() {
      const nextOpen = !audioInputsOpen;
      setAudioInputsDrawerOpen(nextOpen, true);
      if (nextOpen) {
        loadAudioHubInputs(false);
      }
    }

    function enforceOutputsPriorityLayout() {
      requestAnimationFrame(function () {
        if (!audioInputsOpen || audioInputsUserPinned) return;
        const list = document.getElementById('audioList');
        if (!list) return;
        if (list.scrollHeight > list.clientHeight + 2) {
          setAudioInputsDrawerOpen(false, false);
        }
      });
    }

    function openAudioHubModal() {
      const modal = document.getElementById('audioHubModal');
      if (!modal) return;
      modal.classList.add('open');
      lastAudioDevsSig = '';
      lastAudioInputsSig = '';
      lastMixerSessSig = '';
      setAudioInputsDrawerOpen(false, false);
      loadAudioHubDevices(false);
      loadAudioHubInputs(true);
      loadAudioHubSessions(false);
      pollPhoneMicStatus();
      clearInterval(audioHubTimer);
      audioHubTimer = setInterval(() => {
        if (appHidden || document.hidden || standbyBlackoutActive || pcOfflineMode) return;
        if (modal.classList.contains('open')) {
          loadAudioHubDevices(true);
          loadAudioHubInputs(true);
          loadAudioHubSessions(true);
          pollPhoneMicStatus();
        }
      }, 2200);
    }

    function refreshAudioHubNow() {
      lastAudioDevsSig = '';
      lastAudioInputsSig = '';
      lastMixerSessSig = '';
      loadAudioHubDevices(false);
      loadAudioHubInputs(!audioInputsOpen);
      loadAudioHubSessions(false);
      pollPhoneMicStatus();
    }

    function closeAudioHubModal() {
      const modal = document.getElementById('audioHubModal');
      if (modal) modal.classList.remove('open');
      clearInterval(audioHubTimer);
      audioHubTimer = null;
      clearTimeout(mixerDragClearTimer);
      mixerDragClearTimer = null;
      mixerDraggingProc = null;
      Object.keys(appVolTimers).forEach(k => {
        clearTimeout(appVolTimers[k]);
        delete appVolTimers[k];
      });
    }

    async function loadAudioHubDevices(silent) {
      const list = document.getElementById('audioList');
      if (!list) return;
      if (silent && audioDevsInFlight) return;
      audioDevsInFlight = true;
      if (!silent) {
        list.innerHTML = '<div class="sk-stack"><div class="sk-line lg"></div><div class="sk-line"></div><div class="sk-line sm"></div></div>';
      }
      try {
        const res = await apiFetch('/api/audio/devices', { cache: 'no-store' });
        if (!res.ok) throw new Error('HTTP ' + res.status);
        const devs = await res.json();
        const modal = document.getElementById('audioHubModal');
        if (modal && !modal.classList.contains('open')) return;
        if (!devs || !devs.length) {
          if (lastAudioDevsSig !== 'empty') {
            lastAudioDevsSig = 'empty';
            list.innerHTML = '<div style="font-size:13px; color:var(--muted); text-align:center; padding:14px;">No se encontraron salidas de audio</div>';
          }
          enforceOutputsPriorityLayout();
          return;
        }
        devs.sort((a, b) => (a.name || '').localeCompare(b.name || '', 'es', { sensitivity: 'base' }));
        const sig = devs.map(d => (d.id || '') + ':' + (d.name || '') + ':' + (d.isDefault ? '1' : '0')).join('|');
        if (silent && sig === lastAudioDevsSig) {
          enforceOutputsPriorityLayout();
          return;
        }
        lastAudioDevsSig = sig;
        list.innerHTML = '';
        devs.forEach(dev => {
          const btn = document.createElement('button');
          btn.className = 'audio-item' + (dev.isDefault ? ' active' : '');

          const left = document.createElement('div');
          left.className = 'audio-item-left';

          const iconSpan = document.createElement('span');
          iconSpan.className = 'audio-item-icon';
          iconSpan.innerHTML = getAudioDeviceIcon(dev.name);
          left.appendChild(iconSpan);

          const nameSpan = document.createElement('span');
          nameSpan.className = 'audio-item-name';
          nameSpan.textContent = dev.name;
          left.appendChild(nameSpan);

          btn.appendChild(left);
          if (dev.isDefault) {
            const b = document.createElement('span');
            b.className = 'badge';
            b.textContent = 'ACTIVO';
            btn.appendChild(b);
          }
          btn.onclick = () => selectAudioDevice(dev.id);
          list.appendChild(btn);
        });
        enforceOutputsPriorityLayout();
      } catch (e) {
        if (!silent) {
          list.innerHTML = '<div style="font-size:13px; color:var(--red); text-align:center; padding:14px;">Error al leer dispositivos</div>';
        }
      } finally {
        audioDevsInFlight = false;
      }
    }

    async function selectAudioDevice(id) {
      try {
        const res = await apiFetch('/api/audio/select?id=' + encodeURIComponent(id), { method: 'POST' });
        if (!res.ok) throw new Error('HTTP ' + res.status);
        const d = await res.json();
        if (d.message) showToast(d.message);
        lastAudioDevsSig = '';
        loadAudioHubDevices(true);
      } catch (e) {
        showToast('Error al cambiar audio');
      }
    }

    async function loadAudioHubInputs(silent) {
      const list = document.getElementById('audioInputList');
      const activePill = document.getElementById('audioInputsActiveName');
      if (!list) return;
      if (silent && audioInputsInFlight) return;
      audioInputsInFlight = true;
      if (!silent) {
        list.innerHTML = '<div class="sk-stack"><div class="sk-line lg"></div><div class="sk-line"></div></div>';
      }
      try {
        const res = await apiFetch('/api/audio/inputs', { cache: 'no-store' });
        if (!res.ok) throw new Error('HTTP ' + res.status);
        const devs = await res.json();
        const modal = document.getElementById('audioHubModal');
        if (modal && !modal.classList.contains('open')) return;
        if (!devs || !devs.length) {
          if (activePill) activePill.textContent = 'Sin micrófonos';
          if (lastAudioInputsSig !== 'empty') {
            lastAudioInputsSig = 'empty';
            list.innerHTML = '<div style="font-size:12.5px; color:var(--muted); text-align:center; padding:10px;">No se encontraron entradas de audio</div>';
          }
          return;
        }
        devs.sort((a, b) => (a.name || '').localeCompare(b.name || '', 'es', { sensitivity: 'base' }));
        const defDev = devs.find(function (x) { return !!x.isDefault; }) || null;
        if (activePill) {
          if (defDev && defDev.name) {
            const pIdx = defDev.name.indexOf('(');
            activePill.textContent = pIdx > 2 ? defDev.name.substring(0, pIdx).trim() : defDev.name;
          } else {
            activePill.textContent = devs.length + ' disp.';
          }
        }
        const sig = devs.map(d => (d.id || '') + ':' + (d.name || '') + ':' + (d.isDefault ? '1' : '0')).join('|');
        if (silent && sig === lastAudioInputsSig) return;
        lastAudioInputsSig = sig;
        list.innerHTML = '';
        devs.forEach(dev => {
          const btn = document.createElement('button');
          btn.className = 'audio-item' + (dev.isDefault ? ' active' : '');

          const left = document.createElement('div');
          left.className = 'audio-item-left';

          const iconSpan = document.createElement('span');
          iconSpan.className = 'audio-item-icon';
          iconSpan.innerHTML = getAudioInputIcon(dev.name);
          left.appendChild(iconSpan);

          const nameSpan = document.createElement('span');
          nameSpan.className = 'audio-item-name';
          nameSpan.textContent = dev.name;
          left.appendChild(nameSpan);

          btn.appendChild(left);
          if (dev.isDefault) {
            const b = document.createElement('span');
            b.className = 'badge';
            b.textContent = 'ACTIVO';
            btn.appendChild(b);
          }
          btn.onclick = () => selectAudioInputDevice(dev.id);
          list.appendChild(btn);
        });
      } catch (e) {
        if (!silent) {
          list.innerHTML = '<div style="font-size:12.5px; color:var(--red); text-align:center; padding:10px;">Error al leer micrófonos</div>';
        }
      } finally {
        audioInputsInFlight = false;
      }
    }

    async function selectAudioInputDevice(id) {
      try {
        const res = await apiFetch('/api/audio/select-input?id=' + encodeURIComponent(id), { method: 'POST' });
        if (!res.ok) throw new Error('HTTP ' + res.status);
        const d = await res.json();
        if (d.message) showToast(d.message);
        lastAudioInputsSig = '';
        loadAudioHubInputs(true);
      } catch (e) {
        showToast('Error al cambiar micrófono');
      }
    }

    async function loadAudioHubSessions(silent) {
      const list = document.getElementById('mixerList');
      if (!list) return;
      if (silent && (mixerDraggingProc || mixerSessInFlight)) return;
      mixerSessInFlight = true;
      if (!silent) {
        list.innerHTML = '<div class="sk-stack"><div class="sk-line lg"></div><div class="sk-line"></div><div class="sk-line sm"></div></div>';
      }
      try {
        const res = await apiFetch('/api/audio/sessions', { cache: 'no-store' });
        if (!res.ok) throw new Error('HTTP ' + res.status);
        const items = await res.json();
        const modal = document.getElementById('audioHubModal');
        if (modal && !modal.classList.contains('open')) return;
        if (silent && mixerDraggingProc) return;
        if (!Array.isArray(items) || !items.length) {
          if (lastMixerSessSig !== 'empty') {
            lastMixerSessSig = 'empty';
            list.innerHTML = '<div style="font-size:13px; color:var(--muted); text-align:center; padding:14px;">No hay apps con audio activas</div>';
          }
          return;
        }
        const sig = items.map(x => (x.proc || '') + ':' + (x.volume || 0) + ':' + (x.muted ? 1 : 0) + ':' + (x.active ? 1 : 0) + ':' + (x.isGame ? 1 : 0)).join('|');
        if (silent && sig === lastMixerSessSig) return;
        lastMixerSessSig = sig;
        list.innerHTML = '';
        items.forEach(item => {
          const row = document.createElement('div');
          row.className = 'mixer-row' + (item.isGame ? ' is-game' : '');

          const topRow = document.createElement('div');
          topRow.className = 'mixer-top-row';
          topRow.innerHTML = `<span class="mixer-name">${escMd(item.name)}</span>`;

          const ctrlRow = document.createElement('div');
          ctrlRow.className = 'mixer-ctrl-row';

          const muteBtn = document.createElement('button');
          muteBtn.className = 'mixer-mute-btn' + (item.muted ? ' muted' : '');
          muteBtn.innerHTML = !item.muted
            ? '<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polygon points="11 5 6 9 2 9 2 15 6 15 11 19 11 5"/><path d="M15.54 8.46a5 5 0 0 1 0 7.07"/></svg>'
            : '<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polygon points="11 5 6 9 2 9 2 15 6 15 11 19 11 5"/><line x1="23" y1="9" x2="17" y2="15"/><line x1="17" y1="9" x2="23" y2="15"/></svg>';

          const wrap = document.createElement('div');
          wrap.className = 'vol-slider-wrap';
          wrap.setAttribute('ontouchstart', 'event.stopPropagation()');
          wrap.setAttribute('ontouchmove', 'event.stopPropagation()');
          wrap.innerHTML = `<div class="vol-track"><div class="vol-fill" style="width:${item.volume}%"></div></div><input type="range" class="vol-slider" min="0" max="100" value="${item.volume}" />`;
          const fillEl = wrap.querySelector('.vol-fill');
          const sliderEl = wrap.querySelector('input');

          const pctSpan = document.createElement('span');
          pctSpan.className = 'mixer-pct';
          pctSpan.textContent = item.volume + '%';

          const startDrag = () => {
            mixerDraggingProc = item.proc;
            clearTimeout(mixerDragClearTimer);
          };
          const endDrag = () => {
            clearTimeout(mixerDragClearTimer);
            mixerDragClearTimer = setTimeout(() => { mixerDraggingProc = null; }, 1200);
          };
          sliderEl.addEventListener('touchstart', startDrag, { passive: true });
          sliderEl.addEventListener('mousedown', startDrag);
          sliderEl.addEventListener('touchend', endDrag, { passive: true });
          sliderEl.addEventListener('mouseup', endDrag);
          sliderEl.addEventListener('change', endDrag);

          sliderEl.addEventListener('input', () => {
            startDrag();
            const v = parseInt(sliderEl.value, 10) || 0;
            fillEl.style.width = v + '%';
            pctSpan.textContent = v + '%';
            muteBtn.classList.remove('muted');
            clearTimeout(appVolTimers[item.proc]);
            appVolTimers[item.proc] = setTimeout(() => {
              apiFetch('/api/audio/appvol?proc=' + encodeURIComponent(item.proc) + '&level=' + v, { method: 'POST' }).catch(() => {});
            }, 45);
          });

          muteBtn.onclick = async () => {
            try {
              const r = await apiFetch('/api/audio/appmute?proc=' + encodeURIComponent(item.proc), { method: 'POST' });
              if (!r.ok) return;
              const d = await r.json();
              if (typeof d.muted !== 'boolean') return;
              const isM = d.muted;
              muteBtn.classList.toggle('muted', isM);
              muteBtn.innerHTML = isM
                ? '<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polygon points="11 5 6 9 2 9 2 15 6 15 11 19 11 5"/><line x1="23" y1="9" x2="17" y2="15"/><line x1="17" y1="9" x2="23" y2="15"/></svg>'
                : '<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polygon points="11 5 6 9 2 9 2 15 6 15 11 19 11 5"/><path d="M15.54 8.46a5 5 0 0 1 0 7.07"/></svg>';
            } catch (e) {}
          };

          ctrlRow.appendChild(muteBtn);
          ctrlRow.appendChild(wrap);
          ctrlRow.appendChild(pctSpan);
          row.appendChild(topRow);
          row.appendChild(ctrlRow);
          list.appendChild(row);
        });
      } catch (e) {
        if (!silent) {
          list.innerHTML = '<div style="font-size:13px; color:var(--red); text-align:center; padding:14px;">Error al leer mezclador</div>';
        }
      } finally {
        mixerSessInFlight = false;
      }
    }

    // ==================== USB DISCONNECT SLEEP & STANDBY CURTAIN ====================
    let usbSleepCountdownTimer = null;
    let usbSleepRemaining = 0;

    function updateUsbSleepToast() {
      const el = document.getElementById('usbSleepToast');
      if (!el) return;
      if (usbSleepRemaining > 0) {
        el.textContent = 'USB desconectado · Apagando pantalla en ' + usbSleepRemaining + 's (tocá para cancelar)';
        el.classList.add('show');
      } else {
        el.classList.remove('show');
      }
    }

    let usbConnectedState = false;
    window.__onUsbConnection = function(connected, countdownSec) {
      usbConnectedState = !!connected;
      clearInterval(usbSleepCountdownTimer);
      usbSleepCountdownTimer = null;
      if (connected || !countdownSec || countdownSec <= 0) {
        usbSleepRemaining = 0;
        updateUsbSleepToast();
        return;
      }
      usbSleepRemaining = Math.max(1, Math.round(countdownSec));
      updateUsbSleepToast();
      usbSleepCountdownTimer = setInterval(() => {
        usbSleepRemaining--;
        if (usbSleepRemaining <= 0) {
          clearInterval(usbSleepCountdownTimer);
          usbSleepCountdownTimer = null;
          usbSleepRemaining = 0;
        }
        updateUsbSleepToast();
      }, 1000);
    };

    window.__onStandbyBlackout = function(active) {
      standbyBlackoutActive = !!active;
      document.body.classList.toggle('standby-blackout', standbyBlackoutActive);
      syncWeatherAnimState();
      if (typeof window.syncHiveLoopState === 'function') window.syncHiveLoopState();
      if (standbyBlackoutActive) {
        if (typeof closeSse === 'function') closeSse();
        if (typeof syncMediaClockLoop === 'function') syncMediaClockLoop();
        if (typeof pollTimerId !== 'undefined' && pollTimerId) {
          clearTimeout(pollTimerId);
          pollTimerId = null;
        }
        if (typeof widgetsPollTimer !== 'undefined' && widgetsPollTimer) {
          clearTimeout(widgetsPollTimer);
          widgetsPollTimer = null;
        }
        if (typeof stopClockTimer === 'function') stopClockTimer();
        if (typeof stopAutoRotateTimer === 'function') stopAutoRotateTimer();
        if (typeof pipActiveMode !== 'undefined' && pipActiveMode && typeof stopPipMode === 'function') {
          stopPipMode(true);
        }
        if (typeof stopAcCalibrateLoop === 'function') stopAcCalibrateLoop(true);
        if (typeof _stopBtAutoRefresh === 'function') _stopBtAutoRefresh();
        if (typeof stopStadiumLiveLoop === 'function') stopStadiumLiveLoop();
      } else if (!appHidden && !document.hidden) {
        if (typeof startClockTimer === 'function') startClockTimer();
        if (typeof syncAutoRotateUI === 'function') syncAutoRotateUI();
        if (currentPageIdx === 3 && typeof startPipMode === 'function') startPipMode();
        if (typeof resumeStatsTransport === 'function') resumeStatsTransport();
        if (typeof pollWidgets === 'function') pollWidgets();
        if (typeof syncStadiumLiveLoopState === 'function') syncStadiumLiveLoopState();
        if (typeof renderMediaProgressDOM === 'function') renderMediaProgressDOM(true);
        if (typeof syncMediaClockLoop === 'function') syncMediaClockLoop();
        if (typeof _isBtModalOpen === 'function' && _isBtModalOpen() && typeof _startBtAutoRefresh === 'function') {
          _startBtAutoRefresh();
          if (typeof loadBluetoothDevices === 'function') loadBluetoothDevices(true);
        }
      }
      const curtain = document.getElementById('standbyCurtain');
      if (!curtain) return;
      if (active) {
        curtain.classList.add('active');
        clearInterval(usbSleepCountdownTimer);
        usbSleepCountdownTimer = null;
        usbSleepRemaining = 0;
        updateUsbSleepToast();
      } else {
        curtain.classList.remove('active');
      }
    };

    function cancelUsbSleepFromUi() {
      window.__onUsbConnection(true, 0);
      if (window.MandoNative && typeof window.MandoNative.cancelDisconnectSleep === 'function') {
        try { window.MandoNative.cancelDisconnectSleep(); } catch (e) {}
      }
    }

    function wakeFromStandbyCurtain() {
      window.__onStandbyBlackout(false);
      cancelUsbSleepFromUi();
    }

    window.handleAndroidBackButton = function () {
      function hasClass(id, cls) {
        var el = document.getElementById(id);
        return !!(el && el.classList && el.classList.contains(cls));
      }
      function safeCall(fn) {
        if (typeof fn === 'function') {
          fn();
          return true;
        }
        return false;
      }

      if (hasClass('standbyCurtain', 'active')) {
        if (!safeCall(typeof wakeFromStandbyCurtain === 'function' ? wakeFromStandbyCurtain : null)) {
          document.getElementById('standbyCurtain').classList.remove('active');
        }
        return true;
      }
      if (hasClass('voiceOverlay', 'show')) {
        if (!safeCall(typeof cancelVoiceOverlay === 'function' ? cancelVoiceOverlay : null)) {
          document.getElementById('voiceOverlay').classList.remove('show');
        }
        return true;
      }
      if (hasClass('championOverlay', 'show')) {
        if (!safeCall(typeof closeChampionCelebration === 'function' ? closeChampionCelebration : null)) {
          document.getElementById('championOverlay').classList.remove('show');
        }
        return true;
      }
      if (hasClass('matchFinalOverlay', 'show')) {
        if (!safeCall(typeof closeMatchFinalOverlay === 'function' ? closeMatchFinalOverlay : null)) {
          document.getElementById('matchFinalOverlay').classList.remove('show');
        }
        return true;
      }
      if (hasClass('volPopoverBg', 'open')) {
        if (!safeCall(typeof closeVolPopover === 'function' ? closeVolPopover : null)) {
          document.getElementById('volPopoverBg').classList.remove('open');
        }
        return true;
      }
      if (hasClass('hiveInfoModal', 'open')) {
        if (!safeCall(window.closeHiveInfoModal)) {
          document.getElementById('hiveInfoModal').classList.remove('open');
        }
        return true;
      }
      if (hasClass('hivePopup', 'show')) {
        if (!safeCall(window.minimizeHivePopup)) {
          document.getElementById('hivePopup').classList.remove('show');
        }
        return true;
      }
      if (hasClass('acCalibrateModal', 'open')) {
        if (!safeCall(typeof closeAcCalibrateModal === 'function' ? closeAcCalibrateModal : null)) {
          document.getElementById('acCalibrateModal').classList.remove('open');
        }
        return true;
      }
      if (hasClass('acTimerModal', 'open')) {
        if (!safeCall(typeof closeAcTimerModal === 'function' ? closeAcTimerModal : null)) {
          document.getElementById('acTimerModal').classList.remove('open');
        }
        return true;
      }
      if (hasClass('stadiumEventsDrawer', 'open')) {
        if (typeof toggleStadiumEventsDrawer === 'function') {
          toggleStadiumEventsDrawer(false);
        } else {
          document.getElementById('stadiumEventsDrawer').classList.remove('open');
        }
        return true;
      }
      if (hasClass('stadiumOverlay', 'open')) {
        if (!safeCall(typeof closeStadiumMode === 'function' ? closeStadiumMode : null)) {
          document.getElementById('stadiumOverlay').classList.remove('open');
        }
        return true;
      }

      var modalCloseMap = [
        ['batteryHealthModal', function () { return typeof closeBatteryHealthModal === 'function' ? closeBatteryHealthModal : null; }],
        ['matchDeleteModal', function () { return typeof closeMatchDeleteModal === 'function' ? closeMatchDeleteModal : null; }],
        ['matchDetailModal', function () { return typeof closeMatchDetailModal === 'function' ? closeMatchDetailModal : null; }],
        ['audioHubModal', function () { return typeof closeAudioHubModal === 'function' ? closeAudioHubModal : null; }],
        ['bluetoothModal', function () { return typeof closeBluetoothModal === 'function' ? closeBluetoothModal : null; }],
        ['gamesModal', function () { return typeof closeGamesModal === 'function' ? closeGamesModal : null; }],
        ['discordModal', function () { return typeof closeDiscordModal === 'function' ? closeDiscordModal : null; }],
        ['irRemoteModal', function () { return typeof closeIrRemoteModal === 'function' ? closeIrRemoteModal : null; }],
        ['powerModal', function () { return typeof closePowerModal === 'function' ? closePowerModal : null; }],
        ['sessionsModal', function () { return typeof closeSessionsModal === 'function' ? closeSessionsModal : null; }],
        ['demoModal', function () { return typeof closeDemoModal === 'function' ? closeDemoModal : null; }],
        ['postGameCard', function () { return typeof closePostGameCard === 'function' ? closePostGameCard : null; }]
      ];

      for (var i = 0; i < modalCloseMap.length; i++) {
        var mid = modalCloseMap[i][0];
        if (hasClass(mid, 'open')) {
          var closeFn = modalCloseMap[i][1]();
          if (typeof closeFn === 'function') closeFn();
          else document.getElementById(mid).classList.remove('open');
          return true;
        }
      }

      var openModals = document.querySelectorAll('.modal-bg.open');
      if (openModals && openModals.length > 0) {
        var topModal = openModals[openModals.length - 1];
        var tid = topModal.id || '';
        if (tid === 'tempDataModal' && typeof closeTempDataModal === 'function') closeTempDataModal();
        else if (tid === 'tempHistoryModal' && typeof closeTempHistoryModal === 'function') closeTempHistoryModal();
        else if (tid === 'hourlyModal' && typeof closeHourlyModal === 'function') closeHourlyModal();
        else if (tid === 'dayForecastModal' && typeof closeDayForecastModal === 'function') closeDayForecastModal();
        else topModal.classList.remove('open');
        return true;
      }

      return false;
    };

    async function runAction(id, mode) {
      try {
        let url = '/api/action?id=' + encodeURIComponent(id);
        if (mode) url += '&mode=' + encodeURIComponent(String(mode));
        const res = await apiFetch(url, { method: 'POST' });
        const d = await res.json();
        if (d.message) showToast(d.message);
        if (id === 'mutemic' && typeof d.micMuted === 'boolean') {
          updateMicUI(d.micMuted);
        }
        setTimeout(() => { if (typeof schedulePoll === 'function') schedulePoll(true); }, 350);
        return (res.ok && d && d.ok !== false) ? d : null;
      } catch (e) {
        showToast('Sin conexión con la PC');
        return null;
      }
    }

    async function mediaCmd(cmd) {
      // Optimistic toggle for zero perceived latency
      if (cmd === 'playpause') {
        isPlayingState = !isPlayingState;
        updatePlayIcon(isPlayingState);
      }
      try {
        await apiFetch('/api/media/' + cmd, { method: 'POST' });
      } catch (e) {}
    }

    let lastPlayIconState = null;
    function updatePlayIcon(playing) {
      const p = !!playing;
      if (p === lastPlayIconState) return;
      lastPlayIconState = p;
      const playIcon = document.getElementById('playIcon');
      const pauseIcon = document.getElementById('pauseIcon');
      if (playIcon) playIcon.style.display = p ? 'none' : 'block';
      if (pauseIcon) pauseIcon.style.display = p ? 'block' : 'none';
      const railPlayIcon = document.getElementById('railPlayIcon');
      const railPauseIcon = document.getElementById('railPauseIcon');
      if (railPlayIcon) railPlayIcon.style.display = p ? 'none' : 'block';
      if (railPauseIcon) railPauseIcon.style.display = p ? 'block' : 'none';
      const playerCard = document.getElementById('playerCard');
      if (playerCard) playerCard.classList.toggle('is-playing', p);
    }

    let lastMicMuteState = null;
    function updateMicUI(muted, force) {
      const m = !!muted;
      renderHeaderMicMuteIndicator(m);
      if (!force && m === lastMicMuteState) return;
      lastMicMuteState = m;
      const btn = document.getElementById('micBtn');
      const lbl = document.getElementById('micLabel');
      if (m) {
        if (btn) btn.classList.add('active-mute');
        if (lbl) lbl.textContent = 'Mic Silenc.';
      } else {
        if (btn) btn.classList.remove('active-mute');
        if (lbl) lbl.textContent = 'Mute Mic';
      }
    }

    function onVolInput(val) {
      volDragging = true;
      document.getElementById('volVal').textContent = val + '%';
      updateVolSliderFill(val);
      clearTimeout(volDebounce);
      volDebounce = setTimeout(() => {
        apiFetch('/api/volume?level=' + encodeURIComponent(val), { method: 'POST' }).catch(() => {});
      }, 60);
    }

    function onVolCommit(val) {
      clearTimeout(volDebounce);
      apiFetch('/api/volume?level=' + encodeURIComponent(val), { method: 'POST' }).catch(() => {});
      clearTimeout(volDragClearTimer);
      volDragClearTimer = setTimeout(() => { volDragging = false; }, 350);
    }

    async function toggleVolMute() {
      try {
        const res = await apiFetch('/api/volume/mute', { method: 'POST' });
        if (!res.ok) return;
        const d = await res.json();
        if (typeof d.muted === 'boolean') updateVolMuteUI(d.muted);
      } catch (e) {}
    }

    let lastVolMuteState = null;
    function updateVolMuteUI(muted, force) {
      const m = !!muted;
      renderHeaderSpkMuteIndicator(m);
      if (!force && m === lastVolMuteState) return;
      lastVolMuteState = m;
      const btn = document.getElementById('volMuteBtn');
      if (btn) btn.className = m ? 'vol-btn muted' : 'vol-btn';
      const w1 = document.getElementById('volWave1');
      const w2 = document.getElementById('volWave2');
      if (w1) w1.style.opacity = m ? '0.15' : '1';
      if (w2) w2.style.opacity = m ? '0.15' : '1';
      const popBtn = document.getElementById('volPopoverBtn');
      if (popBtn) popBtn.classList.toggle('muted', m);
      const bw1 = document.getElementById('volBtnWave1');
      const bw2 = document.getElementById('volBtnWave2');
      if (bw1) bw1.style.opacity = m ? '0.15' : '1';
      if (bw2) bw2.style.opacity = m ? '0.15' : '1';
      const railMute = document.getElementById('railMuteBtn');
      if (railMute) railMute.classList.toggle('muted', m);
      const vmBtn = document.getElementById('btn-volmute');
      if (vmBtn) vmBtn.classList.toggle('active-mute', m);
    }

    function resetDeckAudioUiCache() {
      lastMicMuteState = null;
      lastVolMuteState = null;
    }

    function fmtTime(sec) {
      sec = Math.max(0, Math.floor(sec || 0));
      const m = Math.floor(sec / 60);
      const s = sec % 60;
      return m + ':' + (s < 10 ? '0' : '') + s;
    }

    function isStandalone() {
      return IS_NATIVE_APK ||
             window.matchMedia('(display-mode: fullscreen)').matches ||
             window.matchMedia('(display-mode: standalone)').matches ||
             window.navigator.standalone === true;
    }

    function updateFsHint() {
      const hint = document.getElementById('fsHint');
      if (document.fullscreenElement || document.webkitFullscreenElement || isStandalone()) {
        hint.classList.add('hidden');
      } else {
        hint.classList.remove('hidden');
      }
    }

    async function enterFullscreenAndWakeLock() {
      if (IS_NATIVE_APK) {
        updateFsHint();
        return;
      }
      try {
        const el = document.documentElement;
        if (!document.fullscreenElement && !document.webkitFullscreenElement) {
          if (el.requestFullscreen) await el.requestFullscreen({ navigationUI: 'hide' });
          else if (el.webkitRequestFullscreen) el.webkitRequestFullscreen();
        }
      } catch (e) {}

      try {
        if (screen.orientation && screen.orientation.lock) {
          await screen.orientation.lock('landscape');
        }
      } catch (e) {}

      try {
        if ('wakeLock' in navigator && !wakeLock) {
          wakeLock = await navigator.wakeLock.request('screen');
          wakeLock.addEventListener('release', () => { wakeLock = null; });
        }
      } catch (e) {}

      updateFsHint();
    }

    document.addEventListener('click', (e) => {
      if (!document.fullscreenElement && !document.webkitFullscreenElement && !isStandalone()) {
        enterFullscreenAndWakeLock();
      }
    });
    document.addEventListener('fullscreenchange', updateFsHint);
    updateFsHint();

    function setTextIfDiff(el, val) {
      if (!el) return;
      const s = String(val);
      if (el.textContent !== s) el.textContent = s;
    }

    function setWidthIfDiff(el, w) {
      if (!el) return;
      if (el.style.width !== w) el.style.width = w;
    }

    function setTemp(el, val, warmAt, hotAt) {
      const nextVal = (val !== null && val !== undefined) ? String(val) : '--';
      const cls = (val !== null && val !== undefined)
        ? (val >= hotAt ? 'hot' : (val >= warmAt ? 'warm' : 'cold'))
        : 'cold';
      const nextClass = 'tm-temp-overlay ' + cls;
      if (el.dataset.lastVal !== nextVal) {
        el.dataset.lastVal = nextVal;
        el.innerHTML = `${nextVal}<span class="deg-c">°C</span>`;
      }
      if (el.className !== nextClass) {
        el.className = nextClass;
      }
    }

    const _chartLastSig = {};
    function drawAreaChart(lineId, areaId, history, w, h, fixedMax) {
      const line = document.getElementById(lineId);
      const area = document.getElementById(areaId);
      if (!line || !area) return;
      const len = history.length;
      if (len < 2) {
        if (_chartLastSig[lineId] !== '') {
          _chartLastSig[lineId] = '';
          line.setAttribute('points', '');
          area.setAttribute('d', '');
        }
        return;
      }
      const sig = len + ':' + history[0] + ':' + history[len - 1] + ':' + history[len >> 1];
      if (_chartLastSig[lineId] === sig && len === MAX_PTS && history[len - 1] === history[len - 2]) {
        // Check full equality only when endpoints & midpoint match to avoid stale draw on identical flatlines
        let allEq = true;
        const prevArr = line._lastPtsArr;
        if (!prevArr || prevArr.length !== len) {
          allEq = false;
        } else {
          for (let i = 0; i < len; i++) {
            if (prevArr[i] !== history[i]) { allEq = false; break; }
          }
        }
        if (allEq) return;
      }
      _chartLastSig[lineId] = sig;
      line._lastPtsArr = history.slice();

      let maxV = fixedMax;
      if (!maxV) {
        maxV = 60;
        for (let i = 0; i < len; i++) {
          if (history[i] > maxV) maxV = history[i];
        }
        maxV *= 1.12;
      }
      const startSlot = MAX_PTS - len;
      const invMaxX = w / (MAX_PTS - 1);
      const scaleY = (h - 6) / maxV;
      let ptsStr = '';
      let areaStr = '';
      let firstX = '';
      let lastX = '';
      for (let i = 0; i < len; i++) {
        const xStr = ((startSlot + i) * invMaxX).toFixed(1);
        const v = history[i];
        const clamped = v < 0 ? 0 : (v > maxV ? maxV : v);
        const yStr = (h - clamped * scaleY - 2).toFixed(1);
        const pair = xStr + ',' + yStr;
        if (i === 0) {
          firstX = xStr;
          ptsStr = pair;
          areaStr = 'M ' + xStr + ',' + h + ' L ' + pair;
        } else {
          ptsStr += ' ' + pair;
          areaStr += ' L ' + pair;
        }
        if (i === len - 1) lastX = xStr;
      }
      line.setAttribute('points', ptsStr);
      area.setAttribute('d', areaStr + ' L ' + lastX + ',' + h + ' Z');
    }

    function computeRollingFpsStats(samples) {
      if (!samples.length) return { avg: null, min: null, max: null, p1: null, p01: null };
      let sum = 0, min = Infinity, max = -Infinity;
      for (let i = 0; i < samples.length; i++) {
        const v = samples[i];
        sum += v;
        if (v < min) min = v;
        if (v > max) max = v;
      }
      const sorted = samples.slice().sort((a, b) => a - b);
      const idx1 = Math.max(0, Math.floor(sorted.length * 0.01));
      const idx01 = Math.max(0, Math.floor(sorted.length * 0.001));
      return {
        avg: Math.round(sum / samples.length),
        min: Math.round(min),
        max: Math.round(max),
        p1: Math.round(sorted[idx1]),
        p01: Math.round(sorted[idx01])
      };
    }

    const _fmtNet = (mbps) => {
      if (mbps >= 10) return `${mbps.toFixed(1)} Mb/s`;
      if (mbps >= 1) return `${mbps.toFixed(2)} Mb/s`;
      if (mbps >= 0.01) return `${Math.round(mbps * 1000)} Kb/s`;
      return '0 Kb/s';
    };

    function renderNetRow(elId, arrow, mbps, maxMbps, isUp) {
      const el = document.getElementById(elId);
      if (!el) return;
      const pct = mbps > 0.01 ? Math.min(100, Math.max(6, Math.round((Math.log10(1 + mbps * 4) / Math.log10(1 + maxMbps * 4)) * 100))) : 0;
      const txt = _fmtNet(mbps);
      const key = txt + '|' + pct;
      if (el.dataset.lastKey === key) return;
      el.dataset.lastKey = key;
      const idleCls = mbps < 0.01 ? ' idle' : '';
      const upCls = isUp ? ' up' : '';
      const barBg = '#5A9BF6';
      el.innerHTML = `<div class="disk-top"><span class="disk-label"><strong>${arrow}</strong> RED</span><span class="net-val${upCls}${idleCls}">${txt}</span></div><div class="disk-bar-track"><div class="disk-bar-fill" style="width:${pct}%; background:${barBg};"></div></div>`;
    }

    function renderDisksStrip(disks) {
      const strip = document.getElementById('diskStrip');
      if (!strip) return;
      const list = Array.isArray(disks)
        ? disks.filter(dk => dk && dk.drive && Number(dk.totalGB) > 0)
        : [];
      if (!list.length) {
        if (strip.dataset.diskSig === 'empty') return;
        strip.dataset.diskSig = 'empty';
        strip.style.gridTemplateColumns = '1fr';
        strip.innerHTML = '<div class="disk-item"><div class="disk-top"><span class="disk-label"><strong>--</strong> Sin discos</span><span class="disk-used">--%</span></div><div class="disk-bar-track"><div class="disk-bar-fill" style="width:0%;"></div></div></div>';
        return;
      }
      const sig = list.map(dk => `${dk.drive}:${Math.round(dk.freeGB || 0)}:${Math.max(0, Math.min(100, Math.round(dk.usedPct || 0)))}`).join('|');
      if (strip.dataset.diskSig === sig) return;
      strip.dataset.diskSig = sig;
      strip.style.gridTemplateColumns = list.length === 1 ? '1fr' : (list.length === 3 ? 'repeat(3, 1fr)' : '1fr 1fr');
      strip.innerHTML = list.map(dk => {
        const label = escMd(dk.drive);
        const free = Math.round(dk.freeGB || 0);
        const usedPct = Math.max(0, Math.min(100, Math.round(dk.usedPct || 0)));
        const isCrit = usedPct >= 90 || free < 15;
        const isWarn = !isCrit && (usedPct >= 75 || free < 30);
        const lvlCls = isCrit ? ' crit' : (isWarn ? ' warn' : '');
        const freeStyle = isCrit ? ' style="color:var(--red);"' : (isWarn ? ' style="color:var(--amber);"' : '');
        const barBg = isCrit ? '#E57B84' : (isWarn ? '#D49B4B' : '#5A9BF6');
        return `<div class="disk-item"><div class="disk-top"><span class="disk-label"><strong>${label}</strong> <span${freeStyle}>${free} GB lib.</span></span><span class="disk-used${lvlCls}">${usedPct}%</span></div><div class="disk-bar-track"><div class="disk-bar-fill" style="width:${usedPct}%; background:${barBg};"></div></div></div>`;
      }).join('');
    }

    let _p0Dom = null;
    function getPage0Dom() {
      if (_p0Dom) return _p0Dom;
      _p0Dom = {
        fpsVal: document.getElementById('fpsVal'),
        ftVal: document.getElementById('ftVal'),
        fpsBadge: document.getElementById('fpsBadge'),
        fpsAvg: document.getElementById('fpsAvg'),
        fpsMin: document.getElementById('fpsMin'),
        fpsMax: document.getElementById('fpsMax'),
        fps1Low: document.getElementById('fps1Low'),
        fps01Low: document.getElementById('fps01Low'),
        gpuName: document.getElementById('gpuName'),
        gpuUsage: document.getElementById('gpuUsage'),
        gpuTemp: document.getElementById('gpuTemp'),
        vramText: document.getElementById('vramText'),
        vramPct: document.getElementById('vramPct'),
        vramBar: document.getElementById('vramBar'),
        gpuClock: document.getElementById('gpuClock'),
        gpuPower: document.getElementById('gpuPower'),
        gpuFan: document.getElementById('gpuFan'),
        totalPower: document.getElementById('totalPower'),
        cpuName: document.getElementById('cpuName'),
        cpuUsage: document.getElementById('cpuUsage'),
        cpuTemp: document.getElementById('cpuTemp'),
        cpuClock: document.getElementById('cpuClock'),
        cpuPower: document.getElementById('cpuPower'),
        ramText: document.getElementById('ramText'),
        ramPct: document.getElementById('ramPct'),
        ramBar: document.getElementById('ramBar'),
        ramSpeed: document.getElementById('ramSpeed')
      };
      return _p0Dom;
    }

    function renderPage0Stats(d) {
      if (!d) return;
      renderBluetoothBatteryPills(d.btBatteries);
      const el = getPage0Dom();
      const fpsEl = el.fpsVal;
      const ftEl = el.ftVal;
      const badge = el.fpsBadge;

      if (d.fps !== null && d.fps > 0) {
        drawAreaChart('fpsLine', 'fpsArea', fpsHistory, 200, 70, null);
        setTextIfDiff(fpsEl, Math.round(d.fps));
        const ftTxt = d.frametime !== null ? String(d.frametime) : '--';
        if (ftEl && ftEl.dataset.lastVal !== ftTxt) {
          ftEl.dataset.lastVal = ftTxt;
          ftEl.innerHTML = ftTxt + '<span>ms</span>';
        }
        if (badge) {
          setTextIfDiff(badge, d.activeApp ? d.activeApp.toUpperCase() : 'ACTIVO');
          if (badge.className !== 'pill live') badge.className = 'pill live';
        }

        const needCalc = !(d.fpsAvg !== null && d.fpsAvg > 0 &&
          d.fpsMin !== null && d.fpsMin > 0 &&
          d.fpsMax !== null && d.fpsMax > 0 &&
          d.fps1Low !== null && d.fps1Low > 0 &&
          d.fps01Low !== null && d.fps01Low > 0);
        const calc = needCalc ? computeRollingFpsStats(sessionFpsSamples) : null;
        const avgV = (d.fpsAvg !== null && d.fpsAvg > 0) ? Math.round(d.fpsAvg) : (calc ? calc.avg : null);
        const minV = (d.fpsMin !== null && d.fpsMin > 0) ? Math.round(d.fpsMin) : (calc ? calc.min : null);
        const maxV = (d.fpsMax !== null && d.fpsMax > 0) ? Math.round(d.fpsMax) : (calc ? calc.max : null);
        const p1V  = (d.fps1Low !== null && d.fps1Low > 0) ? Math.round(d.fps1Low) : (calc ? calc.p1 : null);
        const p01V = (d.fps01Low !== null && d.fps01Low > 0) ? Math.round(d.fps01Low) : (calc ? calc.p01 : null);

        setTextIfDiff(el.fpsAvg, avgV !== null ? avgV : '--');
        setTextIfDiff(el.fpsMin, minV !== null ? minV : '--');
        setTextIfDiff(el.fpsMax, maxV !== null ? maxV : '--');
        setTextIfDiff(el.fps1Low, p1V !== null ? p1V : '--');
        setTextIfDiff(el.fps01Low, p01V !== null ? p01V : '--');
      } else {
        if (noGameTicks > 12) {
          drawAreaChart('fpsLine', 'fpsArea', fpsHistory, 200, 70, null);
        }
        setTextIfDiff(fpsEl, '--');
        if (ftEl && ftEl.dataset.lastVal !== '--') {
          ftEl.dataset.lastVal = '--';
          ftEl.innerHTML = '--<span>ms</span>';
        }
        setTextIfDiff(el.fpsAvg, '--');
        setTextIfDiff(el.fpsMin, '--');
        setTextIfDiff(el.fpsMax, '--');
        setTextIfDiff(el.fps1Low, '--');
        setTextIfDiff(el.fps01Low, '--');
        if (badge) {
          setTextIfDiff(badge, d.afterburner ? 'ESPERANDO JUEGO' : 'ABRÍ AFTERBURNER');
          if (badge.className !== 'pill off') badge.className = 'pill off';
        }
      }

      const gpu = d.gpu || {};
      const cpu = d.cpu || {};
      const ram = d.ram || {};

      // GPU
      setTextIfDiff(el.gpuName, (gpu.name || 'NVIDIA GPU').replace('NVIDIA GeForce ', ''));
      setTextIfDiff(el.gpuUsage, (gpu.usage !== null && gpu.usage !== undefined) ? `${gpu.usage}%` : '--%');
      if (gpu.usage !== null && gpu.usage !== undefined) {
        drawAreaChart('gpuLine', 'gpuArea', gpuHistory, 240, 100, 100);
      }
      if (el.gpuTemp) setTemp(el.gpuTemp, gpu.temp, 70, 80);

      if (gpu.vramUsedGB !== null && gpu.vramUsedGB !== undefined && gpu.vramTotalGB !== null && gpu.vramTotalGB > 0) {
        const vPct = Math.min(100, Math.round((gpu.vramUsedGB / gpu.vramTotalGB) * 100));
        setTextIfDiff(el.vramText, `${gpu.vramUsedGB} / ${gpu.vramTotalGB} GB`);
        setTextIfDiff(el.vramPct, `${vPct}%`);
        setWidthIfDiff(el.vramBar, `${vPct}%`);
      }
      setTextIfDiff(el.gpuClock, (gpu.clock !== null && gpu.clock !== undefined) ? `${gpu.clock} MHz` : '--');
      setTextIfDiff(el.gpuPower, (gpu.power !== null && gpu.power !== undefined) ? `${gpu.power} W` : '--');
      const gpuFanEl = el.gpuFan;
      if (gpuFanEl) {
        if (gpu.fan !== null && gpu.fan !== undefined) {
          setTextIfDiff(gpuFanEl, gpu.fan === 0 ? 'FAN 0% (0dB)' : `FAN ${gpu.fan}%`);
          gpuFanEl.classList.toggle('spinning', gpu.fan > 0);
        } else {
          setTextIfDiff(gpuFanEl, 'FAN --');
          gpuFanEl.classList.remove('spinning');
        }
      }
      const totPwrEl = el.totalPower;
      if (totPwrEl) {
        if ((gpu.power !== null && gpu.power !== undefined) || (cpu.power !== null && cpu.power !== undefined)) {
          const totW = Math.round((gpu.power || 0) + (cpu.power || 0));
          setTextIfDiff(totPwrEl, `${totW} W`);
        } else {
          setTextIfDiff(totPwrEl, '-- W');
        }
      }

      // NETWORK SPEED (Download & Upload live)
      const netObj = d.net || { downMbps: 0, upMbps: 0 };
      renderNetRow('netDown', '↓', Number(netObj.downMbps) || 0, 100, false);
      renderNetRow('netUp', '↑', Number(netObj.upMbps) || 0, 50, true);

      // CPU
      setTextIfDiff(el.cpuName, (cpu.name || 'CPU').replace(/\s+with Radeon.*/i, '').replace(/Processor/i, '').trim());
      setTextIfDiff(el.cpuUsage, (cpu.usage !== null && cpu.usage !== undefined) ? `${cpu.usage}%` : '--%');
      if (cpu.usage !== null && cpu.usage !== undefined) {
        drawAreaChart('cpuLine', 'cpuArea', cpuHistory, 240, 100, 100);
      }
      if (el.cpuTemp) setTemp(el.cpuTemp, cpu.temp, 75, 85);
      setTextIfDiff(el.cpuClock, (cpu.clock !== null && cpu.clock !== undefined) ? `${cpu.clock} MHz` : '--');
      setTextIfDiff(el.cpuPower, (cpu.power !== null && cpu.power !== undefined) ? `${cpu.power} W` : '--');

      // RAM
      if (ram.usedGB !== null && ram.usedGB !== undefined && ram.totalGB !== null && ram.totalGB !== undefined) {
        setTextIfDiff(el.ramText, `${ram.usedGB} / ${ram.totalGB} GB`);
        setTextIfDiff(el.ramPct, `${ram.percent}%`);
        setWidthIfDiff(el.ramBar, `${ram.percent}%`);
      }
      const ramSpdEl = el.ramSpeed;
      if (ramSpdEl && ram.speedMHz !== null && ram.speedMHz > 0) {
        setTextIfDiff(ramSpdEl, `${ram.speedMHz} MHz`);
        if (ramSpdEl.style.display !== 'inline-block') ramSpdEl.style.display = 'inline-block';
      }

      // DISKS (dynamic fixed drives)
      if (Array.isArray(d.disks)) {
        renderDisksStrip(d.disks);
      }
    }

    let runningGamesOrder = [];

    function syncRunningGamesOrder(rGames) {
      const list = Array.isArray(rGames) ? rGames : [];
      const activeIds = {};
      for (let i = 0; i < list.length; i++) {
        const g = list[i];
        if (g && g.id) activeIds[String(g.id)] = true;
      }
      runningGamesOrder = runningGamesOrder.filter(function (entry) {
        return entry && activeIds[entry.id];
      });
      for (let i = 0; i < list.length; i++) {
        const g = list[i];
        if (!g || !g.id) continue;
        const gid = String(g.id);
        const gplat = String(g.platform || '').toLowerCase();
        const gtitle = String(g.title || '');
        let exists = false;
        for (let j = 0; j < runningGamesOrder.length; j++) {
          if (runningGamesOrder[j].id === gid) {
            runningGamesOrder[j].platform = gplat;
            if (gtitle) runningGamesOrder[j].title = gtitle;
            exists = true;
            break;
          }
        }
        if (!exists) {
          runningGamesOrder.push({ id: gid, platform: gplat, title: gtitle });
        }
      }
    }

    function getFallbackLauncherPlat(apps) {
      if (!apps) return '';
      const order = ['steam', 'xbox', 'epic', 'ea', 'ubisoft'];
      for (let i = 0; i < order.length; i++) {
        if (apps[order[i]]) return order[i];
      }
      return '';
    }

    function renderPage1Stats(d) {
      if (!d) return;
      renderBluetoothBatteryPills(d.btBatteries);
      if (d.apps) {
        const gamesBtn = document.getElementById('btn-games');
        if (gamesBtn) {
          syncRunningGamesOrder(d.runningGames);
          const hasRunningGame = runningGamesOrder.length > 0;
          gamesBtn.classList.toggle('is-open', !!(hasRunningGame || d.apps.steam || d.apps.xbox || d.apps.epic || d.apps.ea || d.apps.ubisoft || d.apps.swgoh || d.activeApp));
          gamesBtn.removeAttribute('data-running-plat');
          const fallbackPlat = hasRunningGame ? '' : getFallbackLauncherPlat(d.apps);
          if (typeof syncGamesButtonIcon === 'function') syncGamesButtonIcon(runningGamesOrder, fallbackPlat);
        }
        Object.keys(d.apps).forEach(k => {
          if (k === 'discord' || k === 'custom') return;
          const el = document.getElementById('btn-' + k);
          if (el) el.classList.toggle('is-open', !!d.apps[k]);
        });
        if (d.apps.custom && typeof d.apps.custom === 'object') {
          document.querySelectorAll('.sd-btn.sd-custom').forEach(el => {
            const idKey = el.id.replace(/^btn-/, '');
            if (Object.prototype.hasOwnProperty.call(d.apps, idKey)) return;
            if (idKey === 'phone_dim' || idKey === 'phone_eco' || idKey === 'phone_flashlight') return;
            el.classList.toggle('is-open', !!d.apps.custom[idKey]);
          });
        }
      }
      const dcBtn = document.getElementById('btn-discord');
      if (dcBtn) {
        const dcOpen = !!(d.apps && d.apps.discord);
        const dcInVoice = !!(d.discord && d.discord.channelName);
        const dcDeaf = !!(dcInVoice && d.discord && d.discord.deafened);
        dcBtn.classList.toggle('is-voice-deaf', dcDeaf);
        dcBtn.classList.toggle('is-voice', dcInVoice && !dcDeaf);
        dcBtn.classList.toggle('is-open', !dcInVoice && dcOpen);
      }
      if (d.discord) {
        const dm = document.getElementById('btn-discordmute');
        const dd = document.getElementById('btn-discorddeafen');
        if (dm) dm.classList.toggle('is-open', !!(d.discord.connected && (d.discord.muted || d.discord.deafened)));
        if (dd) dd.classList.toggle('is-open', !!(d.discord.connected && d.discord.deafened));
      }
      if (typeof updateDiscordVoiceUI === 'function') updateDiscordVoiceUI(d.discord);
      if (d.audio) {
        if (!volDragging) {
          const vol = Math.max(0, Math.min(100, Math.round(Number(d.audio.volume) || 0)));
          const volStr = String(vol);
          const slider = document.getElementById('volSlider');
          if (slider && slider.value !== volStr) slider.value = volStr;
          setTextIfDiff(document.getElementById('volVal'), vol + '%');
          updateVolSliderFill(vol);
        }
        updateVolMuteUI(d.audio.muted);
        updateMicUI(d.audio.micMuted);
      }
      if (d.media) {
        const m = d.media;
        isPlayingState = !!m.playing;
        updatePlayIcon(isPlayingState);

        const img = document.getElementById('coverImg');
        const fb = document.getElementById('coverFallback');
        const railImg = document.getElementById('railCoverImg');
        const railFb = document.getElementById('railCoverFallback');

        const setCoversVisible = (show) => {
          const imgD = show ? 'block' : 'none';
          const fbD = show ? 'none' : 'block';
          if (img && img.style.display !== imgD) img.style.display = imgD;
          if (fb && fb.style.display !== fbD) fb.style.display = fbD;
          if (railImg && railImg.style.display !== imgD) railImg.style.display = imgD;
          if (railFb && railFb.style.display !== fbD) railFb.style.display = fbD;
        };

        if (m.active && m.title) {
          setTextIfDiff(document.getElementById('trackTitle'), m.title);
          setTextIfDiff(document.getElementById('trackArtist'), m.artist || 'YouTube Music');
          setTextIfDiff(document.getElementById('mediaSource'), m.source || 'YOUTUBE MUSIC');
          setTextIfDiff(document.getElementById('mediaDur'), fmtTime(lastMediaDurationSec || m.duration));
          if (!mediaScrubbing) {
            renderMediaProgressDOM(false);
          }

          if (!m.hasCover) {
            lastCoverVersion = -1;
            setCoversVisible(false);
          } else if (m.coverVersion !== lastCoverVersion) {
            const ver = m.coverVersion;
            lastCoverVersion = ver;
            const coverUrl = safeHttpUrl(apiUrl('/api/media/cover?v=' + ver));
            if (coverUrl) {
              if (img) {
                img.onload = () => {
                  if (lastCoverVersion !== ver) return;
                  setCoversVisible(true);
                };
                img.onerror = () => {
                  if (lastCoverVersion !== ver) return;
                  setCoversVisible(false);
                };
                img.src = coverUrl;
              }
              if (railImg) {
                railImg.onload = () => {
                  if (lastCoverVersion !== ver) return;
                  railImg.style.display = 'block';
                  if (railFb) railFb.style.display = 'none';
                };
                railImg.onerror = () => {
                  if (lastCoverVersion !== ver) return;
                  railImg.style.display = 'none';
                  if (railFb) railFb.style.display = 'block';
                };
                railImg.src = coverUrl;
              }
            } else {
              setCoversVisible(false);
            }
          } else if (img && img.complete && img.naturalWidth > 0 && img.style.display !== 'block') {
            setCoversVisible(true);
          }
        } else {
          mediaScrubbing = false;
          const mTrack = document.getElementById('mediaBarTrack');
          if (mTrack) mTrack.classList.remove('is-scrubbing');
          lastCoverVersion = -1;
          setTextIfDiff(document.getElementById('trackTitle'), 'Sin reproducción');
          setTextIfDiff(document.getElementById('trackArtist'), 'Abrí YouTube Music en tu PC');
          setTextIfDiff(document.getElementById('mediaSource'), 'YOUTUBE MUSIC');
          setTextIfDiff(document.getElementById('mediaPos'), '0:00');
          setTextIfDiff(document.getElementById('mediaDur'), '0:00');
          setWidthIfDiff(document.getElementById('mediaBar'), '0%');
          mediaClockLastIntSec = -1;
          mediaClockLastBarPct = -1;
          setCoversVisible(false);
        }
      }
    }

    function normalizeMediaPlaybackRate(raw) {
      const r = Number(raw);
      if (!isFinite(r) || r <= 0) return 1;
      return Math.max(0.25, Math.min(4.0, r));
    }

    function getMediaLocalPositionSec() {
      if (!lastMediaActive) return 0;
      let pos = mediaClockAnchorPos;
      if (lastMediaPlaying && mediaClockAnchorPerfMs > 0) {
        const dt = (performance.now() - mediaClockAnchorPerfMs) / 1000;
        if (dt > 0) pos += dt * lastMediaPlaybackRate;
      }
      if (!isFinite(pos) || pos < 0) pos = 0;
      if (lastMediaDurationSec > 0 && pos > lastMediaDurationSec) {
        pos = lastMediaDurationSec;
      }
      return pos;
    }

    function anchorMediaClock(posSec, nowPerfMs) {
      let p = Number(posSec);
      if (!isFinite(p) || p < 0) p = 0;
      if (lastMediaDurationSec > 0 && p > lastMediaDurationSec) p = lastMediaDurationSec;
      mediaClockAnchorPos = p;
      mediaClockAnchorPerfMs = (typeof nowPerfMs === 'number') ? nowPerfMs : performance.now();
    }

    function renderMediaProgressDOM(force) {
      if (!lastMediaActive || mediaScrubbing) return;
      const pos = getMediaLocalPositionSec();
      const dur = lastMediaDurationSec;
      const pct = dur > 0 ? Math.min(100, Math.max(0, (pos / dur) * 100)) : 0;
      const intSec = Math.floor(pos);

      if (currentPageIdx === 1 && !playerCollapsed) {
        if (force || mediaClockLastBarPct < 0 || Math.abs(pct - mediaClockLastBarPct) >= 0.04) {
          const barEl = document.getElementById('mediaBar');
          if (barEl) barEl.style.width = pct.toFixed(2) + '%';
          mediaClockLastBarPct = pct;
        }
        if (force || intSec !== mediaClockLastIntSec) {
          const posEl = document.getElementById('mediaPos');
          if (posEl) posEl.textContent = fmtTime(intSec);
          mediaClockLastIntSec = intSec;
        }
      }

      if (currentPageIdx === 3) {
        if (force || pipClockLastBarPct < 0 || Math.abs(pct - pipClockLastBarPct) >= 0.04) {
          const pipBarEl = document.getElementById('pipScrubFill');
          if (pipBarEl) pipBarEl.style.width = pct.toFixed(2) + '%';
          pipClockLastBarPct = pct;
        }
        if (force || intSec !== pipClockLastIntSec) {
          const pipTimeEl = document.getElementById('pipTime');
          if (pipTimeEl) pipTimeEl.textContent = fmtTime(intSec) + ' / ' + fmtTime(dur);
          pipClockLastIntSec = intSec;
        }
      }
    }

    function shouldRunMediaClockLoop() {
      if (appHidden || document.hidden || standbyBlackoutActive) return false;
      if (!lastMediaActive || !lastMediaPlaying || lastMediaDurationSec <= 0 || mediaScrubbing) return false;
      if (currentPageIdx === 1 && !playerCollapsed) return true;
      if (currentPageIdx === 3) return true;
      return false;
    }

    function stopMediaClockLoop() {
      if (mediaClockIntervalId !== null) {
        clearInterval(mediaClockIntervalId);
        mediaClockIntervalId = null;
        mediaClockIntervalMs = 0;
      }
    }

    function mediaClockTick() {
      if (!shouldRunMediaClockLoop()) {
        stopMediaClockLoop();
        return;
      }
      renderMediaProgressDOM(false);
    }

    function syncMediaClockLoop() {
      if (shouldRunMediaClockLoop()) {
        const desiredMs = (typeof ecoModeOn !== 'undefined' && ecoModeOn) ? 500 : 250;
        if (mediaClockIntervalId === null || mediaClockIntervalMs !== desiredMs) {
          stopMediaClockLoop();
          mediaClockIntervalMs = desiredMs;
          mediaClockIntervalId = setInterval(mediaClockTick, desiredMs);
        }
      } else {
        stopMediaClockLoop();
      }
    }

    function syncMediaStateFromServer(m) {
      if (!m || typeof m !== 'object') return;
      const nowPerf = performance.now();
      const active = !!(m.active && m.title);
      const playing = active && !!m.playing;
      const rawDur = Number(m.duration);
      const dur = (active && isFinite(rawDur) && rawDur > 0) ? rawDur : 0;
      const rawPos = Number(m.position);
      const serverPos = (active && isFinite(rawPos) && rawPos > 0) ? rawPos : 0;
      const rate = active ? normalizeMediaPlaybackRate(m.playbackRate) : 1;
      const trackKey = active ? ((m.title || '') + '|' + (m.artist || '')) : '';

      const prevActive = lastMediaActive;
      const prevPlaying = lastMediaPlaying;
      const prevTrackKey = lastMediaTrackKey;
      const prevDur = lastMediaDurationSec;
      const prevRate = lastMediaPlaybackRate;
      const localPosBefore = getMediaLocalPositionSec();

      lastMediaActive = active;
      lastMediaPlaying = playing;
      lastMediaDurationSec = dur;
      lastMediaPlaybackRate = rate;
      lastMediaTrackKey = trackKey;

      if (!active) {
        mediaClockAnchorPos = 0;
        mediaClockAnchorPerfMs = nowPerf;
        mediaClockLastIntSec = -1;
        mediaClockLastBarPct = -1;
        pipClockLastIntSec = -1;
        pipClockLastBarPct = -1;
        stopMediaClockLoop();
        return;
      }

      const trackChanged = (!prevActive || trackKey !== prevTrackKey || Math.abs(dur - prevDur) > 1.5);
      if (trackChanged) {
        mediaScrubCommitUntil = 0;
      }

      const inSeekCommitWindow = (mediaScrubbing || Date.now() < mediaScrubCommitUntil);
      const rateChanged = Math.abs(rate - prevRate) > 0.05;
      if (!inSeekCommitWindow) {
        const playStateChanged = (playing !== prevPlaying);
        const drift = Math.abs(serverPos - localPosBefore);
        const driftTolerance = Math.max(1.25, 1.25 * rate);
        if (trackChanged || playStateChanged || rateChanged || !playing || drift > driftTolerance) {
          anchorMediaClock(serverPos, nowPerf);
          mediaClockLastIntSec = -1;
          mediaClockLastBarPct = -1;
          pipClockLastIntSec = -1;
          pipClockLastBarPct = -1;
        }
      } else if (rateChanged && !mediaScrubbing) {
        anchorMediaClock(localPosBefore, nowPerf);
      }

      syncMediaClockLoop();
    }

    function applyOptimisticMediaSeek(targetSec) {
      if (!lastMediaActive || lastMediaDurationSec <= 0) return;
      const clamped = Math.max(0, Math.min(lastMediaDurationSec, Number(targetSec) || 0));
      mediaScrubCommitUntil = Date.now() + 1400;
      anchorMediaClock(clamped, performance.now());
      mediaClockLastIntSec = -1;
      mediaClockLastBarPct = -1;
      pipClockLastIntSec = -1;
      pipClockLastBarPct = -1;
      renderMediaProgressDOM(true);
      syncMediaClockLoop();
    }

    (function initMediaScrubbing() {
      const track = document.getElementById('mediaBarTrack');
      if (!track) return;
      const getClientX = (ev) => {
        if (ev.touches && ev.touches.length) return ev.touches[0].clientX;
        if (ev.changedTouches && ev.changedTouches.length) return ev.changedTouches[0].clientX;
        return typeof ev.clientX === 'number' ? ev.clientX : 0;
      };
      const applyScrubPreview = (ev) => {
        const rect = track.getBoundingClientRect();
        if (!rect.width) return;
        mediaScrubRatio = Math.max(0, Math.min(1, (getClientX(ev) - rect.left) / rect.width));
        const barEl = document.getElementById('mediaBar');
        const posEl = document.getElementById('mediaPos');
        if (barEl) barEl.style.width = (mediaScrubRatio * 100).toFixed(2) + '%';
        if (posEl && lastMediaDurationSec > 0) {
          posEl.textContent = fmtTime(Math.round(mediaScrubRatio * lastMediaDurationSec));
        }
      };
      const commitScrub = () => {
        if (!mediaScrubbing) return;
        mediaScrubbing = false;
        track.classList.remove('is-scrubbing');
        if (!lastMediaActive || lastMediaDurationSec <= 0) return;
        const targetSec = Math.round(mediaScrubRatio * lastMediaDurationSec);
        applyOptimisticMediaSeek(targetSec);
        apiFetch('/api/media/seek?pos=' + encodeURIComponent(String(targetSec)), { method: 'POST', cache: 'no-store' }).catch(() => {});
      };
      track.addEventListener('touchstart', (ev) => {
        if (!lastMediaActive || lastMediaDurationSec <= 0) return;
        ev.stopPropagation();
        mediaScrubbing = true;
        stopMediaClockLoop();
        track.classList.add('is-scrubbing');
        applyScrubPreview(ev);
      }, { passive: true });
      track.addEventListener('touchmove', (ev) => {
        if (!mediaScrubbing) return;
        ev.stopPropagation();
        if (ev.cancelable) ev.preventDefault();
        applyScrubPreview(ev);
      }, { passive: false });
      track.addEventListener('touchend', (ev) => {
        if (!mediaScrubbing) return;
        ev.stopPropagation();
        commitScrub();
      }, { passive: true });
      track.addEventListener('touchcancel', () => {
        if (!mediaScrubbing) return;
        mediaScrubbing = false;
        track.classList.remove('is-scrubbing');
        renderMediaProgressDOM(true);
        syncMediaClockLoop();
      }, { passive: true });
      track.addEventListener('mousedown', (ev) => {
        if (ev.button !== 0 || !lastMediaActive || lastMediaDurationSec <= 0) return;
        ev.stopPropagation();
        mediaScrubbing = true;
        stopMediaClockLoop();
        track.classList.add('is-scrubbing');
        applyScrubPreview(ev);
      });
      window.addEventListener('mousemove', (ev) => {
        if (!mediaScrubbing) return;
        applyScrubPreview(ev);
      });
      window.addEventListener('mouseup', () => {
        if (!mediaScrubbing) return;
        commitScrub();
      });
    })();

    // ==================== LIVE STATS PIPELINE + SSE (/api/events) WITH POLLING FALLBACK ====================
    const SSE_SUPPORTED = (typeof EventSource !== 'undefined');
    let sseSource = null;
    let sseConnected = false;
    let ssePageIdx = -1;
    let sseReconnectTimer = null;
    let sseConnectWatchdog = null;
    let ssePageSwitchTimer = null;
    let sseRetryDelayMs = 1500;

    function isSseAllowed() {
      return SSE_SUPPORTED && !appHidden && !document.hidden && !standbyBlackoutActive;
    }

    function isSseHealthy() {
      return !!(sseConnected && sseSource && sseSource.readyState === 1);
    }

    function closeSse() {
      if (sseReconnectTimer) { clearTimeout(sseReconnectTimer); sseReconnectTimer = null; }
      if (sseConnectWatchdog) { clearTimeout(sseConnectWatchdog); sseConnectWatchdog = null; }
      if (ssePageSwitchTimer) { clearTimeout(ssePageSwitchTimer); ssePageSwitchTimer = null; }
      if (sseSource) {
        try { sseSource.close(); } catch (_) {}
        sseSource = null;
      }
      sseConnected = false;
      ssePageIdx = -1;
    }

    function connectSse(forceReconnect) {
      if (!isSseAllowed() || pcOfflineMode) {
        closeSse();
        return false;
      }
      if (!forceReconnect && sseSource && sseSource.readyState !== 2 && ssePageIdx === currentPageIdx) {
        return true;
      }
      closeSse();
      const target = apiUrl('/api/events?page=' + encodeURIComponent(currentPageIdx));
      if (!target) return false;
      let es = null;
      try {
        es = new EventSource(target);
      } catch (e) {
        return false;
      }
      sseSource = es;
      ssePageIdx = currentPageIdx;

      sseConnectWatchdog = setTimeout(() => {
        sseConnectWatchdog = null;
        if (sseSource === es && !sseConnected) {
          if (typeof schedulePoll === 'function') schedulePoll(true, true);
        }
      }, 2500);

      es.onopen = function () {
        if (sseSource !== es) return;
        sseConnected = true;
        sseRetryDelayMs = 1500;
        if (sseConnectWatchdog) { clearTimeout(sseConnectWatchdog); sseConnectWatchdog = null; }
        if (typeof pollTimerId !== 'undefined' && pollTimerId) {
          clearTimeout(pollTimerId);
          pollTimerId = null;
        }
      };

      es.addEventListener('stats', function (ev) {
        if (sseSource !== es) return;
        sseConnected = true;
        sseRetryDelayMs = 1500;
        if (sseConnectWatchdog) { clearTimeout(sseConnectWatchdog); sseConnectWatchdog = null; }
        if (typeof pollTimerId !== 'undefined' && pollTimerId) {
          clearTimeout(pollTimerId);
          pollTimerId = null;
        }
        try {
          const d = JSON.parse(ev.data);
          if (d && typeof d === 'object') applyStatsPayload(d);
        } catch (e) {}
      });

      es.addEventListener('agents', function (ev) {
        if (sseSource !== es) return;
        sseConnected = true;
        try {
          const ag = JSON.parse(ev.data);
          if (typeof updateHiveFromStats === 'function') updateHiveFromStats(ag);
        } catch (e) {}
      });

      es.onerror = function () {
        if (sseSource !== es) return;
        try { es.close(); } catch (_) {}
        sseSource = null;
        sseConnected = false;
        ssePageIdx = -1;
        if (sseConnectWatchdog) { clearTimeout(sseConnectWatchdog); sseConnectWatchdog = null; }
        if (!isSseAllowed()) return;
        if (typeof schedulePoll === 'function') schedulePoll(true, true);
        if (!pcOfflineMode) {
          if (sseReconnectTimer) clearTimeout(sseReconnectTimer);
          const delay = sseRetryDelayMs;
          sseRetryDelayMs = Math.min(20000, Math.round(sseRetryDelayMs * 1.7));
          sseReconnectTimer = setTimeout(() => {
            sseReconnectTimer = null;
            if (isSseAllowed() && !pcOfflineMode && !sseSource) {
              connectSse(false);
            }
          }, delay);
        }
      };
      return true;
    }

    function syncSsePage(idx) {
      if (!isSseAllowed() || pcOfflineMode || !sseSource || ssePageIdx === idx) return;
      if (ssePageSwitchTimer) clearTimeout(ssePageSwitchTimer);
      ssePageSwitchTimer = setTimeout(() => {
        ssePageSwitchTimer = null;
        if (isSseAllowed() && !pcOfflineMode && ssePageIdx !== currentPageIdx) {
          connectSse(true);
        }
      }, 160);
    }

    function resumeStatsTransport() {
      if (!isSseAllowed()) {
        if (!appHidden && !document.hidden && !standbyBlackoutActive && typeof schedulePoll === 'function') {
          schedulePoll(true, true);
        }
        return;
      }
      if (!pcOfflineMode) {
        const started = connectSse(false);
        if (!started && typeof schedulePoll === 'function') {
          schedulePoll(true, true);
        }
      } else if (typeof schedulePoll === 'function') {
        schedulePoll(true, true);
      }
    }

    window.addEventListener('beforeunload', closeSse);
    window.addEventListener('pagehide', closeSse);

    let lastConnStatusSig = '';
    function setConnStatusUI(connected, afterburner) {
      const sig = (connected ? '1' : '0') + ':' + (afterburner ? '1' : '0');
      if (sig === lastConnStatusSig) return;
      lastConnStatusSig = sig;
      const dot1 = document.getElementById('connDot');
      const dot2 = document.getElementById('connDot2');
      const dot3 = document.getElementById('connDot3');
      const badge1 = document.getElementById('connBadge1');
      const badge2 = document.getElementById('connBadge2');
      const badge3 = document.getElementById('connBadge3');
      if (connected) {
        if (dot1) dot1.className = 'status-dot';
        if (dot2) dot2.className = 'status-dot';
        if (dot3) dot3.className = 'status-dot';
        if (badge1) {
          badge1.classList.remove('is-disconnected');
          badge1.title = afterburner ? 'Conectado (Afterburner + USB)' : 'Conectado por USB';
        }
        if (badge2) {
          badge2.classList.remove('is-disconnected');
          badge2.title = 'Conectado por USB';
        }
        if (badge3) {
          badge3.classList.remove('is-disconnected');
          badge3.title = 'Conectado por USB';
        }
      } else {
        if (dot1) dot1.className = 'status-dot err';
        if (dot2) dot2.className = 'status-dot err';
        if (dot3) dot3.className = 'status-dot err';
        if (badge1) {
          badge1.classList.add('is-disconnected');
          badge1.title = 'Desconectado · Tocá para reconectar';
        }
        if (badge2) {
          badge2.classList.add('is-disconnected');
          badge2.title = 'Desconectado · Tocá para reconectar';
        }
        if (badge3) {
          badge3.classList.add('is-disconnected');
          badge3.title = 'Desconectado · Tocá para reconectar';
        }
      }
    }

    function applyStatsPayload(d) {
      if (!d || typeof d !== 'object') return;
      const wasOffline = pcOfflineMode;
      pcConsecutiveFailures = 0;
      pcSuccessOnce = true;
      pcOfflineMode = false;
      notifyNativePcOnline(true);
      lastStatsData = d;
      lastFpsActive = (d.fps !== null && d.fps > 0);

      if (manualUsbReconnectPending) {
        manualUsbReconnectPending = false;
        if (typeof showToast === 'function') showToast('Conectado por USB', 'success');
      }

      // Live theme & customization prefs sync from Mando Desktop
      if (d.theme) applyTheme(d.theme);
      if (d.prefs && typeof applyServerPrefs === 'function') applyServerPrefs(d.prefs);
      if (d.prefs && d.prefs.voice && typeof applyServerVoiceConfig === 'function') {
        applyServerVoiceConfig(d.prefs.voice);
      } else if (d.config && d.config.voice && typeof applyServerVoiceConfig === 'function') {
        applyServerVoiceConfig(d.config.voice);
      }
      if (typeof updateDemoBadge === 'function') updateDemoBadge(!!d.demoMode);
      if (typeof trackPostGameSession === 'function') trackPostGameSession(d);
      if (typeof checkHardwareAlerts === 'function') checkHardwareAlerts(d);
      if (d.audio) {
        renderHeaderAudioMuteIndicators(!!d.audio.micMuted, !!d.audio.muted);
      } else {
        renderHeaderAudioMuteIndicators(false, false);
      }
      renderHeaderDiscordIndicator(d.discord);
      renderUsbTetherIndicator(!!(d.apps && d.apps.phone_usbtether));
      updateHeaderAlertIndicator(false);
      syncRunningGamesOrder(d.runningGames);
      if (typeof updateLauncherIndicators === 'function' && d.apps) updateLauncherIndicators(d.apps);
      if (typeof updateRunningGameIndicators === 'function') updateRunningGameIndicators(d.runningGames);
      if (typeof updateDiscordVoiceUI === 'function' && currentPageIdx !== 1) updateDiscordVoiceUI(d.discord);
      if (typeof syncPrefsBackupOnConnect === 'function') syncPrefsBackupOnConnect();
      if (typeof preloadGamesLibraryOnConnect === 'function') preloadGamesLibraryOnConnect();

      // Auto-reload when index.html changes on PC (only in browser mode; APK loads bundled assets)
      if (!IS_NATIVE_APK && d.uiVersion) {
        if (initialUiVersion === null) {
          initialUiVersion = d.uiVersion;
        } else if (d.uiVersion !== initialUiVersion) {
          try { sessionStorage.setItem('mando_page', String(currentPageIdx)); } catch (e) {}
          closeSse();
          location.reload();
          return;
        }
      }

      setConnStatusUI(true, !!d.afterburner);

      if (wasOffline) {
        syncSwgohIconSrc(true);
      } else if (!_firstPollIconRetryDone) {
        _firstPollIconRetryDone = true;
        const hasMissingIcon = Array.prototype.some.call(
          document.querySelectorAll('img.sd-app-icon[data-icon-id]'),
          function (el) { return !el.complete || el.naturalWidth === 0; }
        );
        if (hasMissingIcon) syncSwgohIconSrc(false);
      }

      if (IS_NATIVE_APK) {
        if (typeof window.MandoNative.clearTvAutoOffSuppression === 'function') {
          try { window.MandoNative.clearTvAutoOffSuppression(); } catch (e) {}
        }
        if (wasOffline || !pcWasConnectedOnceForTv) {
          pcWasConnectedOnceForTv = true;
          if (typeof window.MandoNative.consumePendingTvWake === 'function') {
            try { window.MandoNative.consumePendingTvWake(); } catch (e) {}
          }
        }
        if (wasOffline) {
          if (typeof pollWidgets === 'function') pollWidgets();
          if (typeof syncStadiumLiveLoopState === 'function') syncStadiumLiveLoopState();
        }
      }

      // Upgrade back to SSE once PC is online
      if (!sseSource && isSseAllowed() && !sseReconnectTimer) {
        connectSse(false);
      }

      // Track rolling telemetry histories even while on another screen
      if (lastFpsActive) {
        noGameTicks = 0;
        const appKey = d.activeApp || 'GAME';
        if (appKey !== sessionApp) {
          sessionApp = appKey;
          sessionFpsSamples = [];
          fpsHistory.length = 0;
        }
        sessionFpsSamples.push(d.fps);
        if (sessionFpsSamples.length > 480) sessionFpsSamples.shift();
        fpsHistory.push(d.fps);
        if (fpsHistory.length > MAX_PTS) fpsHistory.shift();
      } else {
        noGameTicks++;
        if (noGameTicks > 12) {
          sessionApp = '';
          sessionFpsSamples = [];
          fpsHistory.length = 0;
        }
      }
      if (d.gpu && d.gpu.usage !== null) {
        gpuHistory.push(d.gpu.usage);
        if (gpuHistory.length > MAX_PTS) gpuHistory.shift();
      }
      if (d.cpu && d.cpu.usage !== null) {
        cpuHistory.push(d.cpu.usage);
        if (cpuHistory.length > MAX_PTS) cpuHistory.shift();
      }

      // Always sync local media clock regardless of visible page
      if (d.media) {
        syncMediaStateFromServer(d.media);
      }

      // Only mutate DOM of the visible page
      try {
        if (currentPageIdx === 0) {
          renderPage0Stats(d);
        } else if (currentPageIdx === 1) {
          renderPage1Stats(d);
        } else if (currentPageIdx === 2) {
          renderBluetoothBatteryPills(d.btBatteries);
        } else if (currentPageIdx === 3 && typeof updatePipMediaUI === 'function') {
          updatePipMediaUI(d.media, d.audio);
        }
      } catch (renderErr) {}

      if (typeof syncPipAvailability === 'function') {
        syncPipAvailability(!!d.pipActive);
      }
      if (typeof updateHiveFromStats === 'function') updateHiveFromStats(d.agents);
      if (d.remoteNav && typeof d.remoteNav.seq === 'number') {
        if (lastRemoteNavSeq === null) {
          lastRemoteNavSeq = d.remoteNav.seq;
          lastRemoteNavSteps = d.remoteNav.steps || 0;
        } else if (d.remoteNav.seq !== lastRemoteNavSeq) {
          const delta = (d.remoteNav.steps || 0) - lastRemoteNavSteps;
          lastRemoteNavSeq = d.remoteNav.seq;
          lastRemoteNavSteps = d.remoteNav.steps || 0;
          if (delta !== 0) {
            const pageCount = (typeof pipAvailable !== 'undefined' && pipAvailable) ? 4 : 3;
            const nextIdx = ((currentPageIdx + delta) % pageCount + pageCount) % pageCount;
            if (nextIdx !== currentPageIdx) {
              goPage(nextIdx);
            }
          }
        }
      }
      if (d.remoteVoice && typeof d.remoteVoice.seq === 'number') {
        if (lastRemoteVoiceSeq === null) {
          lastRemoteVoiceSeq = d.remoteVoice.seq;
        } else if (d.remoteVoice.seq < lastRemoteVoiceSeq) {
          lastRemoteVoiceSeq = d.remoteVoice.seq;
        } else if (d.remoteVoice.seq > lastRemoteVoiceSeq) {
          lastRemoteVoiceSeq = d.remoteVoice.seq;
          if (d.remoteVoice.enabled !== false && typeof triggerVoiceCommand === 'function') {
            triggerVoiceCommand('pc_hotkey');
          }
        }
      }
      if (d.pcVoice && typeof d.pcVoice.seq === 'number') {
        if (lastPcVoiceSeq === null) {
          lastPcVoiceSeq = d.pcVoice.seq;
        } else if (d.pcVoice.seq < lastPcVoiceSeq) {
          lastPcVoiceSeq = d.pcVoice.seq;
        } else if (d.pcVoice.seq > lastPcVoiceSeq) {
          lastPcVoiceSeq = d.pcVoice.seq;
          if (typeof window.__onVoiceState === 'function') {
            window.__onVoiceState(
              d.pcVoice.state || 'idle',
              d.pcVoice.text || '',
              Array.isArray(d.pcVoice.candidates) ? d.pcVoice.candidates : [],
              d.pcVoice.source || 'pc_mic',
              !!d.pcVoice.pausedMedia
            );
          }
        }
      }
    }

    async function poll() {
      if (inFlight) return;
      inFlight = true;
      let statsTimer = null;
      try {
        const statsPath = '/api/stats?page=' + encodeURIComponent(currentPageIdx);
        if (!apiUrl(statsPath)) throw new Error('PC URL empty');
        let fetchOpts = { cache: 'no-store' };
        if (typeof AbortController !== 'undefined') {
          const ac = new AbortController();
          const abortMs = (IS_NATIVE_APK && (pcOfflineMode || pcConsecutiveFailures >= 1)) ? 1800 : 6000;
          statsTimer = setTimeout(() => { try { ac.abort(); } catch (_) {} }, abortMs);
          fetchOpts.signal = ac.signal;
        }
        const res = await apiFetch(statsPath, fetchOpts);
        if (statsTimer) { clearTimeout(statsTimer); statsTimer = null; }
        if (!res.ok) throw new Error('HTTP ' + res.status);
        const d = await res.json();
        applyStatsPayload(d);
      } catch (err) {
        if (statsTimer) { clearTimeout(statsTimer); statsTimer = null; }
        if (manualUsbReconnectPending) {
          manualUsbReconnectPending = false;
          if (typeof showToast === 'function') showToast('Sin respuesta por USB · Revisá cable/ADB', 'warn');
        }
        if (IS_NATIVE_APK) {
          pcConsecutiveFailures++;
          if (pcConsecutiveFailures >= 2) {
            const enteringOffline = !pcOfflineMode;
            pcOfflineMode = true;
            notifyNativePcOnline(false);
            lastMediaPlaying = false;
            lastMediaPlaybackRate = 1;
            stopMediaClockLoop();
            closeSse();
            renderBluetoothBatteryPills([]);
            renderHeaderAudioMuteIndicators(false, false);
            renderHeaderDiscordIndicator(null);
            renderUsbTetherIndicator(false);
            updateHeaderAlertIndicator(true);
            if (typeof stopStadiumLiveLoop === 'function') stopStadiumLiveLoop();
            if (typeof syncPipAvailability === 'function') syncPipAvailability(false);
            setConnStatusUI(false, false);
            if (!pcSuccessOnce && !pcOfflineInitialJumpDone && (currentPageIdx === 0 || currentPageIdx === 1 || currentPageIdx === 3)) {
              pcOfflineInitialJumpDone = true;
              goPage(2);
            }
            if (enteringOffline && !lastWidgetsData && typeof pollWidgets === 'function') {
              pollWidgets();
            }
          } else {
            setConnStatusUI(false, false);
          }
        } else {
          renderBluetoothBatteryPills([]);
          renderHeaderAudioMuteIndicators(false, false);
          renderHeaderDiscordIndicator(null);
          renderUsbTetherIndicator(false);
          updateHeaderAlertIndicator(true);
          setConnStatusUI(false, false);
        }
      } finally {
        if (statsTimer) { clearTimeout(statsTimer); statsTimer = null; }
        inFlight = false;
      }
    }

