(function () {
  'use strict';

  var BEE_W = 22;
  var BEE_H = 18;
  var HUE_MAP = { coordinator: 46 };
  var HIVE_WORKER_HUES = [12, 150, 262, 330, 196, 228, 96, 28, 290, 175, 350, 60];

  var HOME_W = 24;
  var HOME_H = 26;
  var NEST_W = 22;
  var NEST_H = 24;

  var HIVE_NEST_SPECS = {
    design:    { label: 'Diseño UI',    flower: 'rose',         hue: 332 },
    backend:   { label: 'Backend',      flower: 'bluebell',     hue: 214 },
    frontend:  { label: 'Lógica UI',    flower: 'lotus',        hue: 152 },
    android:   { label: 'Android',      flower: 'daisy',        hue: 102 },
    research:  { label: 'Investigando', flower: 'forgetmenot',  hue: 196 },
    building:  { label: 'Compilando',   flower: 'tulip',        hue: 26 },
    verifying: { label: 'Verificando',  flower: 'lavender',     hue: 268 },
    docs:      { label: 'Docs / Git',   flower: 'orchid',       hue: 174 },
    planning:  { label: 'Planificando', flower: 'sunflower',    hue: 44 },
    secret:    { label: 'Otras cosas giga secretas', flower: 'secret', hue: 292 }
  };

  var HIVE_ACTION_ZONE_MAP = {
    design: 'design',
    backend: 'backend',
    coding: 'backend',
    frontend: 'frontend',
    android: 'android',
    research: 'research',
    reading: 'research',
    searching: 'research',
    building: 'building',
    verifying: 'verifying',
    terminal: 'verifying',
    docs: 'docs',
    planning: 'planning',
    secret: 'secret',
    thinking: 'roam',
    waiting: 'waiting',
    error: 'error',
    coordinating: 'center',
    center: 'center'
  };

  var HIVE_IDLE_GRACE_MS = 3500;
  var HIVE_BEES_REST_MS = 3500;
  var HIVE_CLOSE_AFTER_REST_MS = 8500;
  var HIVE_HOME_SPAWN_MS = 450;
  var HIVE_QUEEN_EMERGE_MS = 360;
  var HIVE_WORKER_STAGGER_MS = 240;
  var HIVE_HOME_EXIT_MS = 480;
  var HIVE_HOME_ENTER_DIST = 16;
  var HIVE_EXIT_WING_MS = 95;
  var HIVE_NEST_REMOVE_MS = 440;
  var HIVE_MAX_INACTIVE_NESTS = 2;
  var HIVE_WING_MS = 110;
  var HIVE_WAIT_WING_MS = 62;
  var HIVE_RECOVER_MS = 350;
  var HIVE_ROAM_NEAR_DIST = 52;
  var HIVE_ROAM_MIN_MS = 4500;
  var HIVE_ROAM_MAX_MS = 7000;
  var HIVE_LONG_PRESS_MS = 460;
  var HIVE_LONG_PRESS_MOVE_PX = 18;
  var HIVE_SAFE_MIN_X = 52;
  var HIVE_SAFE_MIN_Y = 44;
  var HIVE_SAFE_MAX_PAD_X = 52;
  var HIVE_SAFE_MAX_PAD_Y = 46;

  var L_LEN = Math.sqrt(0.42 * 0.42 + 0.62 * 0.62 + 0.66 * 0.66);
  var LIGHT_X = -0.42 / L_LEN;
  var LIGHT_Y = -0.62 / L_LEN;
  var LIGHT_Z = 0.66 / L_LEN;

  var beeSpriteCache = {};
  var nestSpriteCache = {};
  var homeHiveSpriteCache = null;
  var activeNestsMap = {};
  var homeHive = null;

  var hiveActive = false;
  var hiveKeepOpen = false;
  var hiveMinimized = false;
  var hiveBeesPresent = false;
  var hivePhase = 'idle'; // 'idle' | 'spawning-hive' | 'queen-emerging' | 'active' | 'draining' | 'queen-returning' | 'resting-hive' | 'closing-hive'
  var hiveIdleGraceTimer = null;
  var hiveCloseAfterRestTimer = null;
  var hiveLifecycleTimer = null;
  var hiveHomeExitTimer = null;
  var hiveWorkerSpawnTimers = {};
  var hivePendingAgents = [];
  var hiveContextAlert = { level: 'none', suggestNewChat: false, advice: '' };

  var hiveBeesMap = {};
  var hiveBeeOrder = [];
  var hiveRafId = null;
  var hiveLastFrameTs = 0;
  var hiveClock = 0;
  var hiveMode = 'idle';
  var hiveDemoLock = false;
  var hiveCount = 0;
  var hiveProject = '';
  var hiveTokensLabel = '';
  var hiveLastQuotaAlertKey = '';
  var hiveInactiveSeq = 0;
  var hiveLastPayload = null;

  var hiveConfig = {
    showTokens: true,
    quotaAlertEnabled: true,
    quotaAlertPct: 20,
    maxInactiveFlowers: HIVE_MAX_INACTIVE_NESTS,
    flightSpeed: 'normal',
    showTaskLabels: true
  };

  function getFlightSpeedMult() {
    var sp = hiveConfig.flightSpeed;
    if (sp === 'slow') return 0.65;
    if (sp === 'fast') return 1.45;
    return 1.0;
  }

  function updateHiveConfig(cfg) {
    var prevShowTaskLabels = hiveConfig.showTaskLabels;
    if (cfg && typeof cfg === 'object') {
      if (typeof cfg.showTokens === 'boolean') {
        hiveConfig.showTokens = cfg.showTokens;
      }
      if (typeof cfg.quotaAlertEnabled === 'boolean') {
        hiveConfig.quotaAlertEnabled = cfg.quotaAlertEnabled;
      }
      if (typeof cfg.quotaAlertPct === 'number' && !isNaN(cfg.quotaAlertPct) && isFinite(cfg.quotaAlertPct)) {
        hiveConfig.quotaAlertPct = clamp(Math.round(cfg.quotaAlertPct), 1, 100);
      }
      if (typeof cfg.maxInactiveFlowers === 'number' && !isNaN(cfg.maxInactiveFlowers) && isFinite(cfg.maxInactiveFlowers)) {
        hiveConfig.maxInactiveFlowers = clamp(Math.round(cfg.maxInactiveFlowers), 0, 5);
      }
      if (typeof cfg.flightSpeed === 'string') {
        var fs = cfg.flightSpeed.toLowerCase().trim();
        if (fs === 'slow' || fs === 'normal' || fs === 'fast') {
          hiveConfig.flightSpeed = fs;
        }
      }
      if (typeof cfg.showTaskLabels === 'boolean') {
        hiveConfig.showTaskLabels = cfg.showTaskLabels;
      }
    }
    if (prevShowTaskLabels !== hiveConfig.showTaskLabels) {
      for (var i = 0; i < hiveBeeOrder.length; i++) {
        var b = hiveBeesMap[hiveBeeOrder[i]];
        if (b && b.taskEl) {
          b.taskEl.style.display = (hiveConfig.showTaskLabels && b.label) ? '' : 'none';
        }
      }
    }
  }

  var hiveHandlersBound = false;

  function getEl(id) {
    return document.getElementById(id);
  }

  function getZoneForAction(action) {
    var act = String(action || '').trim();
    if (!act) return 'roam';
    var lower = act.toLowerCase();
    if (lower === 'waiting') return 'waiting';
    if (lower === 'error') return 'error';
    if (lower === 'thinking') return 'roam';
    if (lower === 'coordinating' || lower === 'center') return 'center';
    if (Object.prototype.hasOwnProperty.call(HIVE_ACTION_ZONE_MAP, lower)) {
      return HIVE_ACTION_ZONE_MAP[lower];
    }
    if (Object.prototype.hasOwnProperty.call(HIVE_NEST_SPECS, lower)) {
      return lower;
    }
    return 'secret';
  }

  function isWaitingAction(action) {
    return String(action || '').toLowerCase().trim() === 'waiting';
  }

  function isWaitingBee(bee) {
    return !!(bee && isWaitingAction(bee.action));
  }

  function isErrorAction(action) {
    return String(action || '').toLowerCase().trim() === 'error';
  }

  function isRoamingAction(action, label, isQueen) {
    var act = String(action || '').toLowerCase().trim();
    if (act === 'waiting' || act === 'error') return false;
    if (act === 'thinking') return true;
    if (act === 'planning' && label && String(label).toLowerCase().indexOf('pensando') >= 0) return true;
    if (isQueen && (act === 'coordinating' || act === 'center')) return true;
    return false;
  }

  function isRoamingBee(bee) {
    if (!bee) return false;
    return isRoamingAction(bee.action, bee.label, bee.isQueen);
  }

  function isAppHiddenOrPaused() {
    if (document.hidden) return true;
    if (typeof appHidden !== 'undefined' && appHidden) return true;
    if (typeof standbyBlackoutActive !== 'undefined' && standbyBlackoutActive) return true;
    return false;
  }

  function isPcOffline() {
    return (typeof pcOfflineMode !== 'undefined' && pcOfflineMode === true);
  }

  function triggerHiveHaptic() {
    if (isAppHiddenOrPaused()) return;
    if (typeof window !== 'undefined' && window.MandoNative && typeof window.MandoNative.vibrate === 'function') {
      try {
        window.MandoNative.vibrate('voice_soft');
        return;
      } catch (_) {}
    }
    if (typeof navigator !== 'undefined' && typeof navigator.vibrate === 'function') {
      try {
        navigator.vibrate([18]);
      } catch (_) {}
    }
  }

  function setHiveBeesPresent(present) {
    var next = !!present;
    if (hiveBeesPresent === next) return;
    hiveBeesPresent = next;
    triggerHiveHaptic();
  }

  function hashAntigravity(s) {
    var str = String(s || '');
    var a = 7;
    for (var i = 0; i < str.length; i++) {
      a = (Math.imul ? (Math.imul(a, 31) + str.charCodeAt(i)) : ((a * 31) + str.charCodeAt(i))) >>> 0;
    }
    return a;
  }

  function shiftHue(h, target, amt) {
    var d = ((target - h + 540) % 360) - 180;
    return h + d * amt;
  }

  function getBeeColorKey(rawName, name, isQueen) {
    return isQueen ? 'coordinator' : String(rawName || name || '');
  }

  function getAntigravityHue(colorKey) {
    var key = String(colorKey || '');
    if (Object.prototype.hasOwnProperty.call(HUE_MAP, key)) {
      return HUE_MAP[key];
    }
    return HIVE_WORKER_HUES[hashAntigravity(key) % HIVE_WORKER_HUES.length];
  }

  function clamp(val, minVal, maxVal) {
    if (maxVal < minVal) return (minVal + maxVal) * 0.5;
    if (val < minVal) return minVal;
    if (val > maxVal) return maxVal;
    return val;
  }

  function clearIdleGraceTimer() {
    if (hiveIdleGraceTimer !== null) {
      clearTimeout(hiveIdleGraceTimer);
      hiveIdleGraceTimer = null;
    }
  }

  function clearCloseAfterRestTimer() {
    if (hiveCloseAfterRestTimer !== null) {
      clearTimeout(hiveCloseAfterRestTimer);
      hiveCloseAfterRestTimer = null;
    }
  }

  function clearLifecycleTimer() {
    if (hiveLifecycleTimer !== null) {
      clearTimeout(hiveLifecycleTimer);
      hiveLifecycleTimer = null;
    }
  }

  function clearHomeExitTimer() {
    if (hiveHomeExitTimer !== null) {
      clearTimeout(hiveHomeExitTimer);
      hiveHomeExitTimer = null;
    }
  }

  function clearWorkerSpawnTimer(id) {
    if (Object.prototype.hasOwnProperty.call(hiveWorkerSpawnTimers, id)) {
      clearTimeout(hiveWorkerSpawnTimers[id]);
      delete hiveWorkerSpawnTimers[id];
    }
  }

  function clearAllWorkerSpawnTimers() {
    var keys = Object.keys(hiveWorkerSpawnTimers);
    for (var i = 0; i < keys.length; i++) {
      clearTimeout(hiveWorkerSpawnTimers[keys[i]]);
    }
    hiveWorkerSpawnTimers = {};
  }

  function hslToHex(h, s, l) {
    h = ((h % 360) + 360) % 360;
    s = clamp(s, 0, 1);
    l = clamp(l, 0, 1);
    var c = (1 - Math.abs(2 * l - 1)) * s;
    var x = c * (1 - Math.abs(((h / 60) % 2) - 1));
    var m = l - c * 0.5;
    var r = 0;
    var g = 0;
    var b = 0;
    if (h < 60) { r = c; g = x; b = 0; }
    else if (h < 120) { r = x; g = c; b = 0; }
    else if (h < 180) { r = 0; g = c; b = x; }
    else if (h < 240) { r = 0; g = x; b = c; }
    else if (h < 300) { r = x; g = 0; b = c; }
    else { r = c; g = 0; b = x; }
    var rHex = Math.round(clamp((r + m) * 255, 0, 255)).toString(16);
    var gHex = Math.round(clamp((g + m) * 255, 0, 255)).toString(16);
    var bHex = Math.round(clamp((b + m) * 255, 0, 255)).toString(16);
    if (rHex.length < 2) rHex = '0' + rHex;
    if (gHex.length < 2) gHex = '0' + gHex;
    if (bHex.length < 2) bHex = '0' + bHex;
    return '#' + rHex + gHex + bHex;
  }

  function buildBeePalette(colorKey, isQueen) {
    var key = isQueen ? 'coordinator' : String(colorKey || '');
    var h = getAntigravityHue(key);
    return {
      spec: hslToHex(shiftHue(h, 55, 0.28), 0.96, 0.90),
      hi:   hslToHex(shiftHue(h, 55, 0.18), 0.90, 0.74),
      mid:  hslToHex(h, 0.78, 0.60),
      sh:   hslToHex(shiftHue(h, 265, 0.22), 0.58, 0.44),
      ol:   hslToHex(shiftHue(h, 265, 0.35), 0.42, 0.19),
      skh:  hslToHex(shiftHue(h, 265, 0.15), 0.20, 0.30),
      sk:   hslToHex(shiftHue(h, 265, 0.30), 0.24, 0.18),
      skd:  hslToHex(shiftHue(h, 265, 0.45), 0.32, 0.10)
    };
  }

  function drawWingBlob(ctx, ox, oy, isBack) {
    var shape = isBack
      ? [
          [1, 0], [2, 0], [3, 0],
          [0, 1], [1, 1], [2, 1], [3, 1], [4, 1],
          [0, 2], [1, 2], [2, 2], [3, 2], [4, 2],
          [1, 3], [2, 3], [3, 3],
          [1, 4], [2, 4]
        ]
      : [
          [1, 0], [2, 0], [3, 0],
          [0, 1], [1, 1], [2, 1], [3, 1], [4, 1],
          [0, 2], [1, 2], [2, 2], [3, 2], [4, 2],
          [0, 3], [1, 3], [2, 3], [3, 3], [4, 3],
          [1, 4], [2, 4], [3, 4],
          [2, 5]
        ];

    var map = {};
    var i;
    for (i = 0; i < shape.length; i++) {
      map[shape[i][0] + ',' + shape[i][1]] = true;
    }

    var fillCol = isBack ? 'rgba(204, 228, 248, 0.48)' : 'rgba(226, 243, 255, 0.64)';
    var edgeCol = isBack ? 'rgba(130, 165, 200, 0.72)' : 'rgba(155, 198, 232, 0.88)';
    var glintCol = 'rgba(255, 255, 255, 0.94)';

    for (i = 0; i < shape.length; i++) {
      var lx = shape[i][0];
      var ly = shape[i][1];
      var px = ox + lx;
      var py = oy + ly;
      if (px < 0 || py < 0 || px >= BEE_W || py >= BEE_H) continue;

      var isEdge =
        !map[(lx - 1) + ',' + ly] ||
        !map[(lx + 1) + ',' + ly] ||
        !map[lx + ',' + (ly - 1)] ||
        !map[lx + ',' + (ly + 1)];

      ctx.fillStyle = isEdge ? edgeCol : fillCol;
      ctx.fillRect(px, py, 1, 1);
    }

    if (!isBack) {
      ctx.fillStyle = glintCol;
      if (ox + 1 < BEE_W && oy + 1 < BEE_H) ctx.fillRect(ox + 1, oy + 1, 1, 1);
      if (ox + 2 < BEE_W && oy + 1 < BEE_H) ctx.fillRect(ox + 2, oy + 1, 1, 1);
      if (ox + 1 < BEE_W && oy + 2 < BEE_H) ctx.fillRect(ox + 1, oy + 2, 1, 1);
    } else {
      ctx.fillStyle = 'rgba(255, 255, 255, 0.72)';
      if (ox + 1 < BEE_W && oy + 1 < BEE_H) ctx.fillRect(ox + 1, oy + 1, 1, 1);
    }
  }

  function renderBeeOffscreen(seedName, isQueen, frame, isError) {
    var cv = document.createElement('canvas');
    cv.width = BEE_W;
    cv.height = BEE_H;
    var c = cv.getContext('2d');
    if (!c) return cv;
    c.imageSmoothingEnabled = false;
    c.clearRect(0, 0, BEE_W, BEE_H);

    var pal = buildBeePalette(seedName, isQueen);
    var cx = 11;
    var cy = 10.5;
    var rx = 7.3;
    var ry = 4.8;

    function insideBody(px, py) {
      if (px < 0 || py < 0 || px >= BEE_W || py >= BEE_H) return false;
      var nx = (px + 0.5 - cx) / rx;
      var ny = (py + 0.5 - cy) / ry;
      return (nx * nx + ny * ny) <= 1.0;
    }

    if (frame === 0) {
      drawWingBlob(c, 13, 1, true);
    } else {
      drawWingBlob(c, 13, 4, true);
    }

    c.fillStyle = pal.ol;
    var x, y;
    for (y = 0; y < BEE_H; y++) {
      for (x = 0; x < BEE_W; x++) {
        if (insideBody(x, y)) continue;
        if (insideBody(x - 1, y) || insideBody(x + 1, y) || insideBody(x, y - 1) || insideBody(x, y + 1)) {
          c.fillRect(x, y, 1, 1);
        }
      }
    }

    c.fillStyle = pal.ol;
    c.fillRect(19, 10, 1, 1);
    c.fillStyle = pal.skd;
    c.fillRect(20, 10, 1, 1);

    for (y = 0; y < BEE_H; y++) {
      for (x = 0; x < BEE_W; x++) {
        var nx = (x + 0.5 - cx) / rx;
        var ny = (y + 0.5 - cy) / ry;
        var d2 = nx * nx + ny * ny;
        if (d2 > 1.0) continue;

        var nz = Math.sqrt(Math.max(0, 1 - d2));
        var nd = nx * LIGHT_X + ny * LIGHT_Y + nz * LIGHT_Z;
        var u = x + 0.5 + 1.15 * ny * ny;
        var isStripe = (u > 10.6 && u < 12.5) || (u > 14.3 && u < 16.1) || (u > 17.9);

        if (isStripe) {
          if (nd > 0.62) c.fillStyle = pal.skh;
          else if (nd > 0.25) c.fillStyle = pal.sk;
          else c.fillStyle = pal.skd;
        } else {
          if (nd > 0.84) c.fillStyle = pal.spec;
          else if (nd > 0.56) c.fillStyle = pal.hi;
          else if (nd > 0.18) c.fillStyle = pal.mid;
          else c.fillStyle = pal.sh;
        }
        c.fillRect(x, y, 1, 1);
      }
    }

    if (isError) {
      // Dizzy pixel X eye
      c.fillStyle = '#FEE2E2';
      c.fillRect(6, 8, 1, 1);
      c.fillRect(5, 9, 1, 1);
      c.fillRect(7, 9, 1, 1);
      c.fillRect(6, 10, 1, 1);
      c.fillStyle = '#181214';
      c.fillRect(5, 8, 1, 1);
      c.fillRect(7, 8, 1, 1);
      c.fillRect(6, 9, 1, 1);
      c.fillRect(5, 10, 1, 1);
      c.fillRect(7, 10, 1, 1);
    } else {
      c.fillStyle = '#FFFFFF';
      c.fillRect(6, 9, 1, 1);
      c.fillStyle = '#181214';
      c.fillRect(7, 9, 1, 1);
      c.fillRect(6, 10, 1, 1);
      c.fillRect(7, 10, 1, 1);
    }

    c.fillStyle = '#F48FA5';
    c.fillRect(4, 11, 2, 1);

    if (frame === 0) {
      drawWingBlob(c, 10, 1, false);
    } else {
      drawWingBlob(c, 10, 4, false);
    }

    if (isQueen) {
      c.fillStyle = '#C98A2B';
      c.fillRect(5, 5, 1, 1);
      c.fillRect(9, 5, 1, 1);
      c.fillRect(9, 4, 1, 1);

      c.fillStyle = '#F7CE5B';
      c.fillRect(6, 5, 1, 1);
      c.fillRect(8, 5, 1, 1);
      c.fillRect(5, 4, 1, 1);
      c.fillRect(7, 4, 1, 1);
      c.fillRect(9, 3, 1, 1);

      c.fillStyle = '#FFE9A6';
      c.fillRect(6, 4, 1, 1);
      c.fillRect(8, 4, 1, 1);
      c.fillRect(5, 3, 1, 1);
      c.fillRect(7, 3, 1, 1);

      c.fillStyle = '#E4566A';
      c.fillRect(7, 5, 1, 1);
    } else {
      c.fillStyle = pal.ol;
      c.fillRect(6, 5, 1, 1);
      c.fillRect(5, 4, 1, 1);
      c.fillRect(4, 3, 1, 1);
      c.fillRect(7, 5, 1, 1);
      c.fillRect(7, 4, 1, 1);
      c.fillRect(6, 3, 1, 1);
      c.fillStyle = pal.skd;
      c.fillRect(3, 3, 1, 1);
      c.fillRect(6, 2, 1, 1);
    }

    return cv;
  }

  function drawPixelBee(cv, colorKey, isQueen, frame, isError) {
    if (!cv) return;
    var f = frame ? 1 : 0;
    var errFlag = isError ? 1 : 0;
    var resolvedKey = isQueen ? 'coordinator' : String(colorKey || '');
    var key = resolvedKey + '|' + (isQueen ? 'Q' : 'W') + '|' + f + '|' + (errFlag ? 'E' : 'N');
    var sprite = beeSpriteCache[key];
    if (!sprite) {
      sprite = renderBeeOffscreen(resolvedKey, isQueen, f, !!errFlag);
      beeSpriteCache[key] = sprite;
    }
    if (cv.width !== BEE_W) cv.width = BEE_W;
    if (cv.height !== BEE_H) cv.height = BEE_H;
    var ctx = cv.getContext('2d');
    if (!ctx) return;
    ctx.imageSmoothingEnabled = false;
    ctx.clearRect(0, 0, BEE_W, BEE_H);
    ctx.drawImage(sprite, 0, 0);
  }

  // ==================== SINGLE GOLDEN COLMENA (24x26) ====================
  function renderHomeHiveOffscreen() {
    var cv = document.createElement('canvas');
    cv.width = HOME_W;
    cv.height = HOME_H;
    var c = cv.getContext('2d');
    if (!c) return cv;
    c.imageSmoothingEnabled = false;
    c.clearRect(0, 0, HOME_W, HOME_H);

    // Branch stub across the top with warm bark highlight & two small green leaves
    c.fillStyle = '#3B2313';
    c.fillRect(2, 2, 20, 2);
    c.fillRect(10, 4, 4, 2);
    c.fillStyle = '#6E4527';
    c.fillRect(3, 2, 17, 1);
    c.fillStyle = '#8A5B36';
    c.fillRect(5, 2, 6, 1);
    c.fillRect(11, 4, 2, 1);
    // Tiny sprouting leaves on right branch tip
    c.fillStyle = '#15803D';
    c.fillRect(18, 1, 2, 1);
    c.fillRect(19, 0, 2, 1);
    c.fillStyle = '#4ADE80';
    c.fillRect(19, 1, 1, 1);
    c.fillRect(20, 0, 1, 1);
    c.fillStyle = '#166534';
    c.fillRect(4, 1, 2, 1);
    c.fillStyle = '#22C55E';
    c.fillRect(3, 0, 2, 1);

    // Golden skep beehive (5 woven rounded tiers)
    var ol = '#422006';
    var sh = '#B45309';
    var mid = '#F59E0B';
    var hi = '#FCD34D';
    var spec = '#FEF08A';

    var tiers = [
      { y: 5,  h: 4, x0: 8,  x1: 15 },
      { y: 9,  h: 4, x0: 5,  x1: 18 },
      { y: 13, h: 4, x0: 3,  x1: 20 },
      { y: 17, h: 4, x0: 3,  x1: 20 },
      { y: 21, h: 4, x0: 5,  x1: 18 }
    ];

    var ti, y, x;
    for (ti = 0; ti < tiers.length; ti++) {
      var tr = tiers[ti];
      for (y = tr.y; y < tr.y + tr.h; y++) {
        var inset = (y === tr.y || y === tr.y + tr.h - 1) ? 1 : 0;
        var rx0 = tr.x0 + inset;
        var rx1 = tr.x1 - inset;
        for (x = rx0; x <= rx1; x++) {
          var isEdge = (x === rx0 || x === rx1 || (ti === 0 && y === tr.y) || (ti === tiers.length - 1 && y === tr.y + tr.h - 1));
          if (isEdge) {
            c.fillStyle = ol;
          } else if (y === tr.y) {
            c.fillStyle = (x < 11) ? spec : hi;
          } else if (y === tr.y + tr.h - 1) {
            c.fillStyle = sh;
          } else if (x < 9) {
            c.fillStyle = hi;
          } else if (x > 15) {
            c.fillStyle = sh;
          } else {
            c.fillStyle = mid;
          }
          c.fillRect(x, y, 1, 1);
        }
      }
      if (ti < tiers.length - 1) {
        c.fillStyle = ol;
        c.fillRect(tr.x0 + 1, tr.y + tr.h - 1, tr.x1 - tr.x0 - 1, 1);
        // subtle woven straw texture glint
        c.fillStyle = '#D97706';
        c.fillRect(tr.x0 + 3, tr.y + 1, 1, 1);
        c.fillRect(tr.x1 - 3, tr.y + 2, 1, 1);
      }
    }

    // Crown/medallion emblem right above entrance
    c.fillStyle = '#FEF08A';
    c.fillRect(11, 13, 2, 1);
    c.fillStyle = '#B45309';
    c.fillRect(10, 14, 4, 1);
    c.fillStyle = '#FCD34D';
    c.fillRect(11, 14, 2, 1);

    // Dark honey entrance arch
    c.fillStyle = '#18100A';
    c.fillRect(10, 16, 4, 1);
    c.fillRect(9, 17, 6, 5);
    c.fillRect(10, 22, 4, 1);
    // Glowing warm amber honey inside the entrance
    c.fillStyle = '#F59E0B';
    c.fillRect(10, 19, 4, 3);
    c.fillStyle = '#FCD34D';
    c.fillRect(11, 18, 2, 3);
    c.fillStyle = '#FEF9C3';
    c.fillRect(11, 19, 2, 1);
    c.fillStyle = '#D97706';
    c.fillRect(10, 21, 1, 1);
    c.fillRect(13, 21, 1, 1);

    // Glistening honey drop on lower-right rim
    c.fillStyle = '#FDE68A';
    c.fillRect(16, 22, 1, 2);
    c.fillStyle = '#F59E0B';
    c.fillRect(16, 24, 1, 1);
    c.fillRect(17, 23, 1, 1);
    c.fillStyle = '#B45309';
    c.fillRect(16, 25, 1, 1);

    return cv;
  }

  function drawHomeHiveCanvas(cv) {
    if (!cv) return;
    if (!homeHiveSpriteCache) {
      homeHiveSpriteCache = renderHomeHiveOffscreen();
    }
    if (cv.width !== HOME_W) cv.width = HOME_W;
    if (cv.height !== HOME_H) cv.height = HOME_H;
    var ctx = cv.getContext('2d');
    if (!ctx) return;
    ctx.imageSmoothingEnabled = false;
    ctx.clearRect(0, 0, HOME_W, HOME_H);
    ctx.drawImage(homeHiveSpriteCache, 0, 0);
  }

  // ==================== 9 DISTINCT PIXEL-ART FLOWERS (22x24) ====================
  function createPixelPainter(w, h) {
    var grid = {};
    var order = [];

    function set(x, y, col) {
      var ix = Math.round(x);
      var iy = Math.round(y);
      if (ix < 0 || iy < 0 || ix >= w || iy >= h) return;
      var k = ix + ',' + iy;
      if (!grid[k]) {
        order.push([ix, iy]);
      }
      grid[k] = col;
    }

    function rect(x, y, rw, rh, col) {
      for (var dy = 0; dy < rh; dy++) {
        for (var dx = 0; dx < rw; dx++) {
          set(x + dx, y + dy, col);
        }
      }
    }

    function list(pts, col) {
      for (var i = 0; i < pts.length; i++) {
        set(pts[i][0], pts[i][1], col);
      }
    }

    function flush(ctx, outlineCol) {
      var i, p, x, y;
      if (outlineCol) {
        ctx.fillStyle = outlineCol;
        for (i = 0; i < order.length; i++) {
          p = order[i];
          x = p[0];
          y = p[1];
          if (x > 0 && !grid[(x - 1) + ',' + y]) ctx.fillRect(x - 1, y, 1, 1);
          if (x + 1 < w && !grid[(x + 1) + ',' + y]) ctx.fillRect(x + 1, y, 1, 1);
          if (y > 0 && !grid[x + ',' + (y - 1)]) ctx.fillRect(x, y - 1, 1, 1);
          if (y + 1 < h && !grid[x + ',' + (y + 1)]) ctx.fillRect(x, y + 1, 1, 1);
        }
      }
      for (i = 0; i < order.length; i++) {
        p = order[i];
        ctx.fillStyle = grid[p[0] + ',' + p[1]];
        ctx.fillRect(p[0], p[1], 1, 1);
      }
    }

    return { set: set, rect: rect, list: list, flush: flush };
  }

  function renderFlowerOffscreen(zoneKey) {
    var spec = HIVE_NEST_SPECS[zoneKey] || HIVE_NEST_SPECS.planning;
    var kind = spec.flower;
    var cv = document.createElement('canvas');
    cv.width = NEST_W;
    cv.height = NEST_H;
    var c = cv.getContext('2d');
    if (!c) return cv;
    c.imageSmoothingEnabled = false;
    c.clearRect(0, 0, NEST_W, NEST_H);

    var p = createPixelPainter(NEST_W, NEST_H);
    var stDark = '#15803D';
    var stMid = '#22C55E';
    var stHi = '#4ADE80';
    var outlineCol = '#141118';

    if (kind === 'rose') {
      // Pink Rose: thorny stem + wide cupped layered petals
      p.rect(10, 12, 2, 10, stMid);
      p.rect(10, 12, 1, 10, stHi);
      p.set(11, 15, stDark);
      p.set(9, 17, '#BE185D'); // tiny thorn
      // Leaves
      p.list([[6,16],[7,16],[8,16],[7,17],[8,17],[9,17]], stDark);
      p.list([[7,16],[8,16],[8,17]], stMid);
      p.list([[12,18],[13,18],[14,18],[15,17],[13,19],[14,19]], stDark);
      p.list([[12,18],[13,18],[14,18]], stMid);
      // Sepals
      p.list([[7,11],[8,12],[9,12],[12,12],[13,12],[14,11]], stDark);
      // Outer deep rose cup
      p.rect(6, 5, 10, 6, '#BE185D');
      p.rect(7, 4, 8, 8, '#DB2777');
      p.rect(8, 3, 6, 9, '#DB2777');
      // Layered spiral rose petals
      p.list([[7,4],[8,4],[9,4],[12,4],[13,4],[6,6],[6,7],[15,6],[15,7],[8,11],[13,11]], '#EC4899');
      p.list([[7,5],[8,5],[13,5],[14,5],[8,7],[9,7],[12,7],[13,7],[9,9],[10,9],[11,9],[12,9]], '#F472B6');
      p.list([[8,3],[9,3],[12,3],[10,5],[11,5],[9,6],[12,6],[10,7],[11,7],[10,8]], '#FBCFE8');
      p.set(10, 6, '#9D174D'); // deep spiral center
      p.set(11, 6, '#BE185D');
      outlineCol = '#280D1C';

    } else if (kind === 'bluebell') {
      // Bluebell: arching green stem + nodding flared cobalt bell
      p.list([[11,22],[11,21],[11,20],[11,19],[11,18],[11,17],[11,16],[11,15],[11,14],[11,13],[11,12]], stMid);
      p.list([[10,12],[10,11],[10,10],[10,9],[10,8],[10,7],[10,6],[10,5]], stMid);
      p.list([[9,5],[8,4],[7,4],[6,5],[6,6]], stHi);
      // Tall basal grass leaves
      p.list([[12,21],[13,20],[14,18],[15,16],[15,15],[14,19],[13,21]], stDark);
      p.list([[13,20],[14,18],[15,16]], stMid);
      p.list([[10,21],[9,19],[8,17],[7,16],[8,18],[9,20]], stDark);
      p.list([[9,19],[8,17]], stMid);
      // Green calyx cap
      p.list([[5,7],[6,7],[7,7],[8,7],[6,6],[7,6]], stDark);
      p.set(6, 6, stHi);
      // Nodding bell bloom
      p.rect(5, 8, 4, 2, '#1D4ED8');
      p.rect(4, 10, 6, 3, '#2563EB');
      p.rect(3, 13, 8, 2, '#3B82F6');
      // Scalloped flared rim
      p.list([[2,15],[3,15],[5,15],[6,15],[8,15],[9,15],[11,15]], '#60A5FA');
      p.list([[3,15],[6,15],[9,15]], '#BFDBFE');
      // Highlight streaks down the bell
      p.list([[5,8],[5,9],[5,10],[4,11],[4,12],[4,13]], '#60A5FA');
      p.list([[5,10],[5,11],[5,12]], '#93C5FD');
      // Dark interior & tiny golden stamen
      p.list([[4,14],[5,14],[8,14],[9,14]], '#1E3A8A');
      p.set(6, 16, '#FDE047');
      p.set(7, 16, '#FBBF24');
      outlineCol = '#0F172A';

    } else if (kind === 'lotus') {
      // Emerald Lotus: wide layered pointed petals over broad lily pad leaves
      // Lily pad base
      p.rect(4, 17, 14, 3, '#065F46');
      p.rect(6, 16, 10, 5, '#047857');
      p.list([[5,17],[6,17],[7,17],[8,17],[13,17],[14,17],[15,17]], '#10B981');
      p.list([[10,20],[11,20],[10,21],[11,21]], stDark);
      // Outer wide emerald petals
      p.list([[2,12],[3,12],[4,12],[3,13],[4,13],[5,13],[4,14],[5,14],[6,14],[5,15],[6,15],[7,15]], '#059669');
      p.list([[19,12],[18,12],[17,12],[18,13],[17,13],[16,13],[17,14],[16,14],[15,14],[16,15],[15,15],[14,15]], '#059669');
      p.list([[3,12],[4,13],[5,14],[18,12],[17,13],[16,14]], '#34D399');
      // Mid fan petals
      p.list([[4,8],[5,8],[5,9],[6,9],[6,10],[7,10],[7,11],[8,11],[6,12],[7,12],[8,12],[8,13],[9,13]], '#10B981');
      p.list([[17,8],[16,8],[16,9],[15,9],[15,10],[14,10],[14,11],[13,11],[15,12],[14,12],[13,12],[13,13],[12,13]], '#10B981');
      p.list([[5,8],[5,9],[6,10],[7,11],[16,8],[16,9],[15,10],[14,11]], '#6EE7B7');
      // Tall center pointed petal
      p.list([[10,4],[11,4],[9,5],[10,5],[11,5],[12,5],[8,6],[9,6],[10,6],[11,6],[12,6],[13,6],[8,7],[9,7],[10,7],[11,7],[12,7],[13,7]], '#34D399');
      p.rect(8, 8, 6, 7, '#10B981');
      p.rect(9, 6, 4, 6, '#6EE7B7');
      p.list([[10,4],[11,4],[10,5],[11,5],[10,6],[11,6],[10,7]], '#D1FAE5');
      // Warm golden lotus heart
      p.rect(9, 13, 4, 2, '#F59E0B');
      p.rect(10, 12, 2, 2, '#FDE047');
      p.set(10, 14, '#FEF08A');
      p.set(11, 14, '#FCD34D');
      outlineCol = '#062019';

    } else if (kind === 'daisy') {
      // Lime Daisy: crisp radial petals around plump golden button
      p.rect(10, 13, 2, 9, stMid);
      p.rect(10, 13, 1, 9, stHi);
      p.list([[6,17],[7,17],[8,17],[9,18],[7,18],[8,18]], stDark);
      p.list([[7,17],[8,17]], stMid);
      p.list([[12,19],[13,18],[14,18],[15,18],[13,19],[14,19]], stDark);
      p.list([[13,18],[14,18]], stMid);
      // 8 radial rounded lime/ivory petals
      var limeMid = '#A3E635';
      var limeHi = '#D9F99D';
      var limeTip = '#F7FEE7';
      // N, S
      p.rect(10, 2, 2, 4, limeHi);
      p.rect(10, 2, 2, 1, limeTip);
      p.rect(10, 11, 2, 4, limeMid);
      // E, W
      p.rect(4, 7, 4, 3, limeHi);
      p.rect(4, 8, 1, 1, limeTip);
      p.rect(14, 7, 4, 3, limeMid);
      p.set(17, 8, limeHi);
      // Diagonals
      p.list([[5,3],[6,3],[6,4],[7,4],[7,5],[8,5],[5,4],[6,5]], limeHi);
      p.set(5, 3, limeTip);
      p.list([[15,3],[16,3],[15,4],[14,4],[14,5],[13,5],[16,4],[15,5]], limeMid);
      p.set(15, 3, limeHi);
      p.list([[5,12],[6,12],[6,11],[7,11],[7,10],[8,10],[5,11],[6,10]], limeMid);
      p.list([[15,12],[16,12],[15,11],[14,11],[14,10],[13,10],[16,11],[15,10]], '#84CC16');
      // Plump golden center
      p.rect(8, 6, 6, 5, '#D97706');
      p.rect(9, 6, 4, 4, '#F59E0B');
      p.rect(9, 7, 3, 2, '#FDE047');
      p.set(10, 7, '#FEF9C3');
      outlineCol = '#18240B';

    } else if (kind === 'forgetmenot') {
      // Sky Forget-Me-Not: delicate branching cluster of 3 tiny 5-petal blue star blossoms
      p.list([[11,22],[11,21],[11,20],[11,19],[11,18],[11,17],[11,16],[11,15],[11,14],[11,13],[11,12]], stMid);
      p.list([[10,15],[9,14],[8,13],[7,12]], stMid);
      p.list([[12,14],[13,13],[14,12],[15,11]], stMid);
      p.list([[11,11],[11,10],[11,9]], stHi);
      // Small leaves at base
      p.list([[8,19],[9,19],[10,20],[9,20]], stDark);
      p.list([[12,19],[13,18],[14,18],[13,19]], stDark);
      // Helper to paint a mini 5-petal sky star blossom
      function drawMiniBlossom(cx, cy) {
        p.list([[cx,cy-2],[cx-2,cy-1],[cx+2,cy-1],[cx-1,cy+2],[cx+1,cy+2]], '#0284C7');
        p.list([[cx,cy-1],[cx-1,cy],[cx+1,cy],[cx,cy+1],[cx-1,cy-1],[cx+1,cy-1]], '#38BDF8');
        p.list([[cx,cy-2],[cx-1,cy-1]], '#BAE6FD');
        p.set(cx, cy, '#FDE047');
      }
      drawMiniBlossom(11, 6);
      drawMiniBlossom(6, 10);
      drawMiniBlossom(16, 9);
      outlineCol = '#0C1A2A';

    } else if (kind === 'tulip') {
      // Orange Tulip: bold goblet cup framed by two tall hugging green leaves
      p.rect(10, 12, 2, 10, stMid);
      p.rect(10, 12, 1, 10, stHi);
      // Tall upward-hugging leaves
      p.list([[9,21],[8,20],[7,19],[6,17],[5,15],[5,13],[6,14],[7,16],[8,18],[9,19]], stDark);
      p.list([[6,17],[5,15],[5,13],[6,14],[7,16]], stMid);
      p.list([[12,21],[13,20],[14,19],[15,17],[16,15],[16,13],[15,14],[14,16],[13,18],[12,19]], stDark);
      p.list([[15,17],[16,15],[16,13],[15,14],[14,16]], stMid);
      // Tulip cup silhouette (3 pointed peaks)
      p.rect(7, 7, 8, 5, '#EA580C');
      p.rect(8, 12, 6, 1, '#C2410C');
      p.rect(6, 5, 10, 3, '#EA580C');
      // 3 distinct upward peaks
      p.list([[6,4],[7,3],[7,4],[7,5]], '#FB923C');
      p.list([[10,2],[11,2],[9,3],[10,3],[11,3],[12,3],[10,4],[11,4]], '#FB923C');
      p.list([[14,3],[15,4],[14,4],[14,5]], '#F97316');
      // Warm inner highlights & shading
      p.list([[7,5],[7,6],[7,7],[7,8],[7,9],[8,10],[8,11]], '#FB923C');
      p.list([[8,4],[8,5],[8,6],[8,7],[8,8],[9,6],[9,7]], '#FDBA74');
      p.list([[10,2],[10,3],[11,3],[9,4]], '#FFEDD5');
      p.list([[13,6],[13,7],[13,8],[13,9],[13,10],[14,7],[14,8],[14,9]], '#C2410C');
      p.set(11, 6, '#FDBA74');
      p.set(11, 7, '#FB923C');
      outlineCol = '#2A1205';

    } else if (kind === 'lavender') {
      // Violet Lavender: tall tapering spike of alternating purple blossom buds
      p.rect(10, 7, 2, 15, stDark);
      p.rect(10, 12, 1, 10, stMid);
      // Slender basal blades
      p.list([[9,21],[8,20],[7,18],[6,16],[7,19],[8,21]], stDark);
      p.list([[8,20],[7,18]], stMid);
      p.list([[12,21],[13,20],[14,18],[15,16],[14,19],[13,21]], stDark);
      p.list([[13,20],[14,18]], stMid);
      // Tapering bud spike (bottom widest -> top tip)
      var tiers = [
        { y: 14, x0: 6, x1: 15, colL: '#A78BFA', colR: '#6D28D9' },
        { y: 11, x0: 7, x1: 14, colL: '#C4B5FD', colR: '#7C3AED' },
        { y: 8,  x0: 7, x1: 14, colL: '#C4B5FD', colR: '#7C3AED' },
        { y: 5,  x0: 8, x1: 13, colL: '#DDD6FE', colR: '#8B5CF6' }
      ];
      for (var ti = 0; ti < tiers.length; ti++) {
        var t = tiers[ti];
        p.rect(t.x0, t.y, 3, 2, t.colL);
        p.set(t.x0, t.y, '#EDE9FE');
        p.rect(t.x1 - 2, t.y, 3, 2, t.colR);
        p.set(t.x1 - 2, t.y, '#A78BFA');
        p.rect(10, t.y + 1, 2, 1, '#5B21B6');
      }
      // Crown tip bud
      p.rect(9, 3, 4, 2, '#A78BFA');
      p.rect(10, 2, 2, 1, '#EDE9FE');
      p.set(10, 3, '#DDD6FE');
      outlineCol = '#1D0F38';

    } else if (kind === 'orchid') {
      // Teal Orchid: exotic bilateral sepals + wide ruffled turquoise wings + pearlescent lip
      p.rect(10, 14, 2, 8, stMid);
      p.rect(10, 14, 1, 8, stHi);
      p.list([[6,20],[7,20],[8,20],[9,21],[7,21],[8,21]], stDark);
      p.list([[12,21],[13,20],[14,20],[15,19],[13,21],[14,21]], stDark);
      // 3 narrow pointed background sepals
      p.list([[10,2],[11,2],[10,3],[11,3],[9,4],[10,4],[11,4],[12,4],[9,5],[10,5],[11,5],[12,5]], '#0F766E');
      p.list([[10,2],[10,3],[10,4]], '#5EEAD4');
      p.list([[5,12],[6,12],[7,12],[8,11],[6,13],[7,13]], '#0F766E');
      p.list([[16,12],[15,12],[14,12],[13,11],[15,13],[14,13]], '#0F766E');
      // 2 wide ruffled turquoise side wings
      p.rect(3, 6, 6, 5, '#0D9488');
      p.rect(4, 5, 5, 6, '#14B8A6');
      p.rect(5, 6, 3, 3, '#5EEAD4');
      p.list([[4,5],[5,5],[4,6],[4,7]], '#99F6E4');
      p.rect(13, 6, 6, 5, '#0D9488');
      p.rect(13, 5, 5, 6, '#14B8A6');
      p.rect(14, 6, 3, 3, '#2DD4BF');
      p.list([[14,5],[15,5],[17,6]], '#5EEAD4');
      // Contrasting pearlescent/amber dotted orchid lip
      p.rect(8, 8, 6, 5, '#2DD4BF');
      p.rect(9, 10, 4, 4, '#CCFBF1');
      p.list([[9,14],[10,14],[11,14],[12,14]], '#5EEAD4');
      p.set(10, 9, '#FDE047');
      p.set(11, 9, '#F59E0B');
      p.set(10, 11, '#F472B6');
      p.set(11, 12, '#0F766E');
      outlineCol = '#06201E';

    } else if (kind === 'secret') {
      // Cosmic Night-Bloom ("Otras cosas giga secretas"):
      // dark-emerald stem & leaves + deep-indigo & neon-magenta star petals + cyan/gold core + sparkles
      drawSecretFlower(p);
      outlineCol = '#160726';

    } else {
      // Golden Sunflower (planning): bold ring of amber-yellow petals + dark textured seed disk
      p.rect(10, 14, 2, 8, stDark);
      p.rect(10, 14, 1, 8, stMid);
      p.list([[5,18],[6,17],[7,17],[8,18],[9,19],[6,18],[7,18],[8,19]], stDark);
      p.list([[6,17],[7,17],[8,18]], stMid);
      p.list([[12,19],[13,18],[14,17],[15,17],[16,18],[13,19],[14,18],[15,18]], stDark);
      p.list([[14,17],[15,17]], stMid);
      // Outer golden ray petals
      p.list([[9,2],[10,1],[11,1],[12,2],[9,3],[10,2],[11,2],[12,3]], '#FACC15');
      p.list([[10,1],[11,1]], '#FEF08A');
      p.list([[9,14],[10,15],[11,15],[12,14],[9,13],[10,14],[11,14],[12,13]], '#EAB308');
      p.list([[3,7],[2,8],[2,9],[3,10],[4,7],[3,8],[3,9],[4,10]], '#FACC15');
      p.list([[2,8],[3,8]], '#FEF08A');
      p.list([[18,7],[19,8],[19,9],[18,10],[17,7],[18,8],[18,9],[17,10]], '#EAB308');
      // Corner diagonal petals
      p.list([[5,3],[6,3],[4,4],[5,4],[6,4],[7,3],[7,4],[4,5],[5,5],[6,5]], '#FBBF24');
      p.list([[5,3],[6,3],[5,4]], '#FEF08A');
      p.list([[15,3],[16,3],[14,3],[14,4],[15,4],[16,4],[17,4],[15,5],[16,5],[17,5]], '#F59E0B');
      p.list([[15,3],[16,3]], '#FDE047');
      p.list([[4,11],[5,11],[6,11],[4,12],[5,12],[6,12],[7,12],[5,13],[6,13],[7,13]], '#F59E0B');
      p.list([[14,11],[15,11],[16,11],[14,12],[15,12],[16,12],[17,12],[14,13],[15,13],[16,13]], '#D97706');
      // Bright yellow ring framing disk
      p.rect(6, 5, 10, 7, '#FACC15');
      p.rect(7, 4, 8, 9, '#FBBF24');
      // Rich textured dark brown seed center
      p.rect(7, 6, 8, 5, '#451A03');
      p.rect(8, 5, 6, 7, '#451A03');
      p.rect(8, 6, 6, 5, '#78350F');
      p.list([[8,6],[10,6],[12,6],[9,7],[11,7],[8,8],[10,8],[12,8],[9,9],[11,9],[10,10]], '#451A03');
      p.list([[9,6],[11,6],[9,8],[11,8]], '#B45309');
      outlineCol = '#241205';
    }

    p.flush(c, outlineCol);
    if (kind === 'secret') {
      // Floating cosmic sparkle pixels (drawn without black outline)
      c.fillStyle = '#67E8F9';
      c.fillRect(3, 3, 1, 1);
      c.fillRect(19, 6, 1, 1);
      c.fillStyle = '#F0ABFC';
      c.fillRect(2, 11, 1, 1);
      c.fillRect(17, 2, 1, 1);
      c.fillStyle = '#FEF08A';
      c.fillRect(18, 2, 1, 1);
      c.fillRect(4, 13, 1, 1);
      c.fillStyle = '#FFFFFF';
      c.fillRect(18, 12, 1, 1);
    }
    return cv;
  }

  function drawSecretFlower(p) {
    // Dark-emerald stem & leaves
    p.rect(10, 14, 2, 8, '#065F46');
    p.rect(10, 14, 1, 8, '#047857');
    p.set(10, 16, '#10B981');
    p.list([[5,18],[6,17],[7,17],[8,17],[9,18],[6,18],[7,18],[8,19]], '#064E3B');
    p.list([[6,17],[7,17],[8,18]], '#047857');
    p.set(7, 17, '#10B981');
    p.list([[12,18],[13,17],[14,17],[15,17],[16,18],[13,19],[14,19],[15,18]], '#064E3B');
    p.list([[13,17],[14,17],[13,18]], '#047857');
    p.set(14, 17, '#10B981');

    // Deep-indigo outer star-shaped rays
    p.list([[10,2],[11,2],[9,3],[10,3],[11,3],[12,3],[10,4],[11,4]], '#312E81'); // N
    p.list([[9,13],[10,13],[11,13],[12,13],[10,14],[11,14],[10,15],[11,15]], '#312E81'); // S
    p.list([[3,7],[4,7],[2,8],[3,8],[4,8],[5,8],[3,9],[4,9],[5,9]], '#312E81'); // W
    p.list([[17,7],[18,7],[16,8],[17,8],[18,8],[19,8],[16,9],[17,9],[18,9]], '#312E81'); // E
    // Diagonal cosmic indigo points
    p.list([[5,3],[6,4],[7,5],[4,4],[5,5],[6,6]], '#4338CA'); // NW
    p.list([[16,3],[15,4],[14,5],[17,4],[16,5],[15,6]], '#4338CA'); // NE
    p.list([[5,13],[6,12],[7,11],[4,12],[5,11],[6,10]], '#4338CA'); // SW
    p.list([[16,13],[15,12],[14,11],[17,12],[16,11],[15,10]], '#4338CA'); // SE

    // Star ray glowing indigo highlights
    p.list([[10,2],[11,2],[3,8],[18,8],[5,3],[16,3],[5,13],[16,13]], '#6366F1');

    // Neon-magenta layered star petals
    p.rect(7, 5, 8, 7, '#A21CAF');
    p.rect(8, 4, 6, 9, '#C026D3');
    p.rect(5, 7, 12, 3, '#C026D3');
    p.list([[10,3],[11,3],[9,4],[12,4],[4,8],[17,8],[10,13],[11,13]], '#D946EF');
    p.list([[6,5],[15,5],[6,11],[15,11],[7,6],[14,6],[7,10],[14,10]], '#D946EF');
    p.list([[10,4],[11,4],[6,8],[15,8],[10,12],[11,12],[8,6],[13,6],[8,10],[13,10]], '#E879F9');
    p.list([[10,5],[11,5],[7,8],[14,8],[10,11],[11,11]], '#F0ABFC');

    // Bright cyan & gold glowing core
    p.rect(9, 7, 4, 3, '#06B6D4');
    p.rect(10, 6, 2, 5, '#22D3EE');
    p.rect(9, 8, 4, 1, '#67E8F9');
    p.set(10, 7, '#FDE047');
    p.set(11, 7, '#FACC15');
    p.set(10, 8, '#FEF9C3');
    p.set(11, 8, '#FDE047');
    p.set(10, 9, '#FDE047');
    p.set(11, 9, '#67E8F9');
  }

  function drawPixelNest(cv, zoneKey) {
    if (!cv) return;
    var key = String(zoneKey);
    var sprite = nestSpriteCache[key];
    if (!sprite) {
      sprite = renderFlowerOffscreen(zoneKey);
      nestSpriteCache[key] = sprite;
    }
    if (cv.width !== NEST_W) cv.width = NEST_W;
    if (cv.height !== NEST_H) cv.height = NEST_H;
    var ctx = cv.getContext('2d');
    if (!ctx) return;
    ctx.imageSmoothingEnabled = false;
    ctx.clearRect(0, 0, NEST_W, NEST_H);
    ctx.drawImage(sprite, 0, 0);
  }

  // ==================== PLACEMENT HELPERS ====================
  function pickHomeHivePosition() {
    var bestX = 0.28 + Math.random() * 0.44;
    var bestY = 0.36 + Math.random() * 0.28;
    var tries = 0;

    while (tries < 36) {
      tries++;
      var cx = 0.16 + Math.random() * 0.68;
      var cy = 0.24 + Math.random() * 0.52;

      // Avoid top-center edge tab dock & bottom pagination dots
      if (cx > 0.30 && cx < 0.70 && cy < 0.24) continue;
      if (cx > 0.32 && cx < 0.68 && cy > 0.80) continue;

      bestX = cx;
      bestY = cy;
      break;
    }

    return { nx: bestX, ny: bestY };
  }

  function getHomeHivePx(bounds) {
    if (homeHive) {
      return {
        x: clamp(homeHive.nx * bounds.w, bounds.minX, bounds.maxX),
        y: clamp(homeHive.ny * bounds.h, bounds.minY, bounds.maxY)
      };
    }
    return {
      x: clamp(0.50 * bounds.w, bounds.minX, bounds.maxX),
      y: clamp(0.48 * bounds.h, bounds.minY, bounds.maxY)
    };
  }

  function pickScatteredFlowerPosition() {
    var bounds = getViewportBounds();
    var existingKeys = Object.keys(activeNestsMap);
    var visiblePoints = [];
    var i;
    for (i = 0; i < existingKeys.length; i++) {
      var n = activeNestsMap[existingKeys[i]];
      if (n && !n.leaving) {
        visiblePoints.push({ x: n.nx * bounds.w, y: n.ny * bounds.h, weight: 1.0, isHome: false });
      }
    }
    var homePx = homeHive ? { x: homeHive.nx * bounds.w, y: homeHive.ny * bounds.h } : null;
    if (homePx) {
      visiblePoints.push({ x: homePx.x, y: homePx.y, weight: 1.32, isHome: true });
    }

    var bestX = 0.24 + Math.random() * 0.52;
    var bestY = 0.26 + Math.random() * 0.48;
    var bestScore = -1;
    var tries = 0;

    while (tries < 64) {
      tries++;
      var cx = 0.09 + Math.random() * 0.82;
      var cy = 0.18 + Math.random() * 0.66;

      if (cx > 0.28 && cx < 0.72 && cy < 0.23) continue;
      if (cx > 0.30 && cx < 0.70 && cy > 0.84) continue;

      var px = cx * bounds.w;
      var py = cy * bounds.h;
      if (homePx && tries < 50) {
        var hdx = px - homePx.x;
        var hdy = py - homePx.y;
        if (Math.sqrt(hdx * hdx + hdy * hdy) < 92) continue;
      }

      var minDist = 9999;
      for (i = 0; i < visiblePoints.length; i++) {
        var dx = px - visiblePoints[i].x;
        var dy = py - visiblePoints[i].y;
        var dist = Math.sqrt(dx * dx + dy * dy) / visiblePoints[i].weight;
        if (dist < minDist) minDist = dist;
      }

      var score = (visiblePoints.length === 0)
        ? (100 + Math.random() * 100)
        : (minDist + (Math.random() - 0.5) * 14);

      if (score > bestScore) {
        bestScore = score;
        bestX = cx;
        bestY = cy;
      }
    }

    var rawApproachX = bestX < 0.5 ? 0.105 : -0.105;
    var approachNx = clamp(bestX + rawApproachX, 0.11, 0.89);
    return {
      nx: bestX,
      ny: bestY,
      approachX: approachNx - bestX
    };
  }

  function pickNextRoamWaypoint(bee, bounds) {
    var curX = bee ? bee.x : bounds.w * 0.5;
    var curY = bee ? bee.y : bounds.h * 0.5;
    var minDist = Math.max(180, Math.min(bounds.w, bounds.h) * 0.48);

    var bestX = clamp(0.50 * bounds.w, bounds.minX, bounds.maxX);
    var bestY = clamp(0.48 * bounds.h, bounds.minY, bounds.maxY);
    var bestDist = -1;
    var tries = 0;

    while (tries < 18) {
      tries++;
      var nx = 0.10 + Math.random() * 0.80;
      var ny = 0.16 + Math.random() * 0.66;

      if (nx > 0.30 && nx < 0.70 && ny < 0.22) continue;
      if (nx > 0.32 && nx < 0.68 && ny > 0.83) continue;

      var px = clamp(nx * bounds.w, bounds.minX, bounds.maxX);
      var py = clamp(ny * bounds.h, bounds.minY, bounds.maxY);
      var dx = px - curX;
      var dy = py - curY;
      var d = Math.sqrt(dx * dx + dy * dy);
      if (d > bestDist) {
        bestDist = d;
        bestX = px;
        bestY = py;
      }
      if (d >= minDist) {
        break;
      }
    }

    bee.roamX = bestX;
    bee.roamY = bestY;
    bee.roamInit = true;
    bee.roamNextChangeMs = Date.now() + HIVE_ROAM_MIN_MS + Math.random() * (HIVE_ROAM_MAX_MS - HIVE_ROAM_MIN_MS);
  }

  // ==================== HOME COLMENA DOM MANAGEMENT ====================
  function formatHiveStatusLabel() {
    var p = String(hiveProject || '').trim();
    var hasCustomProject = p.length > 0 && p.toLowerCase() !== 'antigravity';
    var tok = String(hiveTokensLabel || '').trim();
    var hasTokens = hiveConfig.showTokens && tok.length > 0 && tok !== '0';
    var parts = [];
    if (hasCustomProject) {
      parts.push(p);
    }
    if (hasTokens) {
      parts.push(tok);
    }
    if (hasCustomProject || hasTokens) {
      parts.push(hiveCount === 1 ? 'Reina' : (hiveCount + ' IA'));
      return parts.join(' · ');
    }
    return hiveCount === 1 ? 'REINA' : (hiveCount + ' IA');
  }

  function formatHomeHiveLabel() {
    var p = String(hiveProject || '').trim();
    if (p.length > 0 && p.toLowerCase() !== 'antigravity') {
      return p;
    }
    return 'COLMENA';
  }

  function updateHomeHiveLabel() {
    if (!homeHive || !homeHive.labelEl) return;
    homeHive.labelEl.textContent = formatHomeHiveLabel();
  }

  function formatCompactCount(num) {
    var n = Number(num) || 0;
    if (n <= 0) return '0';
    if (n < 1000) return String(Math.round(n));
    if (n < 1000000) {
      var k = Math.round(n / 1000);
      return k >= 1000 ? '1.0M' : (k + 'k');
    }
    return (n / 1000000).toFixed(1) + 'M';
  }

  function formatElapsedShort(sec) {
    var s = Math.max(0, Math.round(Number(sec) || 0));
    if (s <= 0) return '';
    if (s < 60) return s + 's';
    var m = Math.floor(s / 60);
    var r = s % 60;
    if (m < 60) return m + 'm ' + r + 's';
    var h = Math.floor(m / 60);
    return h + 'h ' + (m % 60) + 'm';
  }

  function getBeeActionMetaText(action, label) {
    var act = String(action || '');
    if (act === 'waiting') return 'Esperando';
    if (act === 'error') return 'Error';
    if (act === 'thinking') return 'Pensando';
    if (act === 'coordinating' || act === 'center') return 'Coordinando';
    var z = getZoneForAction(act);
    if (z && HIVE_NEST_SPECS[z]) return HIVE_NEST_SPECS[z].label;
    return label || 'Trabajando';
  }

  function resolveContextAlert(tokens) {
    var t = (tokens && typeof tokens === 'object') ? tokens : {};
    var ctx = Number(t.context) || 0;
    var steps = Number(t.steps) || 0;
    var rawLevel = (typeof t.contextAlert === 'string') ? t.contextAlert.toLowerCase().trim() : '';
    var level = 'none';
    if (rawLevel === 'warn' || rawLevel === 'critical' || rawLevel === 'none') {
      level = rawLevel;
    } else if (ctx >= 550000 || (ctx >= 450000 && steps >= 500)) {
      level = 'critical';
    } else if (ctx >= 300000) {
      level = 'warn';
    }
    var suggestNewChat = (typeof t.suggestNewChat === 'boolean')
      ? t.suggestNewChat
      : (level === 'critical');
    var advice = (typeof t.contextAdvice === 'string') ? t.contextAdvice.trim() : '';
    if (!advice) {
      if (level === 'critical') {
        advice = 'Contexto muy lleno: usá /compact o abrí una nueva conversación para mantener el rendimiento.';
      } else if (level === 'warn') {
        advice = 'Contexto alto: conviene usar /compact o abrir una nueva conversación pronto.';
      }
    }
    return {
      level: level,
      suggestNewChat: suggestNewChat,
      advice: advice
    };
  }

  function applyAlertBadgeClasses(el, level) {
    if (!el) return;
    el.classList.toggle('is-warn', level === 'warn');
    el.classList.toggle('is-crit', level === 'critical');
  }

  function updateContextAlertUi(tokens) {
    var alert = resolveContextAlert(tokens);
    hiveContextAlert = alert;

    if (homeHive && homeHive.alertEl) {
      applyAlertBadgeClasses(homeHive.alertEl, alert.level);
    }

    var edgeAlertEl = getEl('hiveEdgeAlert');
    if (edgeAlertEl) {
      applyAlertBadgeClasses(edgeAlertEl, alert.level);
    }
    var edgeTabEl = getEl('hiveEdgeTab');
    if (edgeTabEl) {
      edgeTabEl.classList.toggle('is-alert-warn', alert.level === 'warn');
      edgeTabEl.classList.toggle('is-alert-crit', alert.level === 'critical');
    }

    var adviceEl = getEl('hiveInfoAdvice');
    if (adviceEl) {
      if (alert.level === 'warn' || alert.level === 'critical') {
        adviceEl.textContent = alert.advice;
      } else {
        adviceEl.textContent = '';
      }
      applyAlertBadgeClasses(adviceEl, alert.level);
    }

    return alert;
  }

  function renderHiveInfoModal() {
    var modal = getEl('hiveInfoModal');
    if (!modal) return;

    var data = hiveLastPayload || {};
    var tokens = data.tokens || {};
    var quota = data.quota || {};
    var agents = Array.isArray(data.agents) ? data.agents : [];
    var project = (typeof data.project === 'string' && data.project.trim()) ? data.project.trim() : (hiveProject || 'Mando');
    var title = (typeof data.title === 'string' && data.title.trim()) ? data.title.trim() : 'Colmena Antigravity';
    var count = agents.length || hiveCount || 0;
    var modeText;
    if (count === 0 && (hiveKeepOpen || hivePhase === 'resting-hive')) {
      modeText = hiveKeepOpen ? 'En reposo · tarea activa' : 'En reposo';
    } else {
      modeText = (data.mode === 'queen' || count <= 1) ? 'Reina sola' : ('Enjambre · ' + count + ' IA');
    }
    var elapsed = formatElapsedShort(tokens.roundElapsedSec);

    var elProj = getEl('hiveInfoProject');
    if (elProj) elProj.textContent = project;
    var elTitle = getEl('hiveInfoTitle');
    if (elTitle) elTitle.textContent = title;
    var elMeta = getEl('hiveInfoMeta');
    if (elMeta) elMeta.textContent = elapsed ? (modeText + ' · Ronda ' + elapsed) : modeText;

    // Context window hero card + alert advice banner
    var alert = updateContextAlertUi(tokens);
    var ctx = Number(tokens.context) || 0;
    var ctxLabel = tokens.contextLabel || (ctx > 0 ? (formatCompactCount(ctx) + ' ctx') : '—');
    var ctxPct = ctx > 0 ? clamp((ctx / 1000000) * 100, 2, 100) : 0;
    var elCtxVal = getEl('hiveInfoCtxVal');
    if (elCtxVal) elCtxVal.textContent = ctxLabel;
    var elCtxFill = getEl('hiveInfoCtxBarFill');
    if (elCtxFill) {
      elCtxFill.style.width = ctxPct.toFixed(1) + '%';
      elCtxFill.classList.toggle('is-warn', alert.level === 'warn');
      elCtxFill.classList.toggle('is-crit', alert.level === 'critical');
    }
    var elCtxHint = getEl('hiveInfoCtxHint');
    if (elCtxHint) {
      if (ctx <= 0 && alert.level === 'none') elCtxHint.textContent = 'Sin lectura de contexto aún';
      else if (alert.level === 'critical') elCtxHint.textContent = 'Contexto crítico — /compact o nuevo chat';
      else if (alert.level === 'warn') elCtxHint.textContent = 'Contexto alto — conviene /compact';
      else elCtxHint.textContent = 'Ventana saludable';
    }

    // Current round (no cache) hero card
    var rIn = Number(tokens.roundInput) || 0;
    var rOut = Number(tokens.roundOutput) || 0;
    var rTotal = (typeof tokens.roundTotal === 'number') ? tokens.roundTotal : (rIn + rOut);
    var rLabel = tokens.roundLabel || formatCompactCount(rTotal);
    var rSteps = Number(tokens.roundSteps) || 0;
    var elRoundVal = getEl('hiveInfoRoundVal');
    if (elRoundVal) elRoundVal.textContent = rLabel;
    var elRoundSub = getEl('hiveInfoRoundSub');
    if (elRoundSub) {
      elRoundSub.textContent = '↓ ' + formatCompactCount(rIn) + ' · ↑ ' + formatCompactCount(rOut) + ' · ' + rSteps + (rSteps === 1 ? ' paso' : ' pasos');
    }

    // Summary pills
    var elQuota = getEl('hiveInfoQuotaVal');
    if (elQuota) {
      var qPct = (typeof quota.pct === 'number' && !isNaN(quota.pct)) ? Math.round(quota.pct) : 100;
      if (quota.low) {
        elQuota.textContent = qPct + '%' + (quota.resetsLocal ? (' · ' + quota.resetsLocal) : '');
        elQuota.classList.add('is-warn');
      } else if (qPct < 100 && quota.resetsLocal) {
        elQuota.textContent = qPct + '% · ' + quota.resetsLocal;
        elQuota.classList.remove('is-warn');
      } else {
        elQuota.textContent = 'OK';
        elQuota.classList.remove('is-warn');
      }
    }
    var elCache = getEl('hiveInfoCacheVal');
    if (elCache) {
      var cHit = Number(tokens.cacheHitPct) || 0;
      elCache.textContent = cHit + '% · ' + formatCompactCount(tokens.cache);
    }
    var elSess = getEl('hiveInfoSessionVal');
    if (elSess) {
      var steps = Number(tokens.steps) || 0;
      elSess.textContent = '↓ ' + formatCompactCount(tokens.input) + ' · ↑ ' + formatCompactCount(tokens.output) + (steps > 0 ? (' · ' + steps + 'p') : '');
    }

    // Active agents list
    var elCount = getEl('hiveInfoAgentsCount');
    if (elCount) elCount.textContent = String(count);
    var listEl = getEl('hiveInfoAgentsList');
    if (listEl) {
      while (listEl.firstChild) {
        listEl.removeChild(listEl.firstChild);
      }
      if (agents.length === 0) {
        var empty = document.createElement('div');
        empty.className = 'hive-info-empty';
        empty.textContent = 'Sin agentes activos';
        listEl.appendChild(empty);
      } else {
        for (var i = 0; i < agents.length; i++) {
          var a = agents[i];
          if (!a) continue;
          var isQ = (a.role === 'queen');
          var cKey = getBeeColorKey(a.rawName, a.name, isQ);
          var dotColor = hslToHex(getAntigravityHue(cKey), 0.80, 0.62);

          var row = document.createElement('div');
          row.className = 'hive-info-agent-row' + (isQ ? ' is-queen' : '') + (a.action === 'error' ? ' is-error' : '');

          var dot = document.createElement('span');
          dot.className = 'hive-info-agent-dot';
          dot.style.background = dotColor;

          var main = document.createElement('div');
          main.className = 'hive-info-agent-main';

          var top = document.createElement('div');
          top.className = 'hive-info-agent-top';

          var nameSpan = document.createElement('span');
          nameSpan.className = 'hive-info-agent-name';
          nameSpan.textContent = a.name || (isQ ? 'Abejita Reina' : 'Obrera');
          top.appendChild(nameSpan);

          if (a.model) {
            var modelSpan = document.createElement('span');
            modelSpan.className = 'hive-info-agent-model';
            modelSpan.textContent = a.model;
            top.appendChild(modelSpan);
          }

          var taskSpan = document.createElement('div');
          taskSpan.className = 'hive-info-agent-task';
          taskSpan.textContent = a.label || getBeeActionMetaText(a.action, '');

          main.appendChild(top);
          main.appendChild(taskSpan);

          var badge = document.createElement('span');
          badge.className = 'hive-info-agent-badge';
          badge.textContent = getBeeActionMetaText(a.action, '');

          row.appendChild(dot);
          row.appendChild(main);
          row.appendChild(badge);
          listEl.appendChild(row);
        }
      }
    }
  }

  function attachHomeHiveHandlers(el) {
    if (!el) return;
    var pressTimer = null;
    var startX = 0;
    var startY = 0;
    var activePress = false;
    var longPressed = false;
    var cancelled = false;
    var lastTouchTs = 0;

    function clearPress() {
      if (pressTimer !== null) {
        clearTimeout(pressTimer);
        pressTimer = null;
      }
      el.classList.remove('is-pressing');
    }

    function isInteractable() {
      return (hiveActive || hivePhase === 'resting-hive' || hivePhase === 'draining' || hivePhase === 'queen-returning') &&
        !hiveMinimized &&
        !(homeHive && homeHive.leaving);
    }

    function beginPress(cx, cy) {
      if (!isInteractable()) return;
      clearPress();
      startX = cx;
      startY = cy;
      activePress = true;
      longPressed = false;
      cancelled = false;
      el.classList.add('is-pressing');
      pressTimer = setTimeout(function () {
        pressTimer = null;
        if (!activePress || cancelled) return;
        longPressed = true;
        activePress = false;
        el.classList.remove('is-pressing');
        if (typeof window.closeHiveInfoModal === 'function') {
          window.closeHiveInfoModal();
        }
        window.minimizeHivePopup();
      }, HIVE_LONG_PRESS_MS);
    }

    function movePress(cx, cy) {
      if (!activePress || cancelled) return;
      var dx = cx - startX;
      var dy = cy - startY;
      if (Math.sqrt(dx * dx + dy * dy) > HIVE_LONG_PRESS_MOVE_PX) {
        cancelled = true;
        activePress = false;
        clearPress();
      }
    }

    function endPress() {
      if (!activePress) {
        clearPress();
        return;
      }
      var wasLong = longPressed;
      var wasCancelled = cancelled;
      activePress = false;
      clearPress();
      if (!wasLong && !wasCancelled && isInteractable()) {
        window.openHiveInfoModal();
      }
    }

    function cancelPress() {
      cancelled = true;
      activePress = false;
      clearPress();
    }

    el.addEventListener('touchstart', function (e) {
      lastTouchTs = Date.now();
      if (!e.touches || e.touches.length !== 1) return;
      beginPress(e.touches[0].clientX, e.touches[0].clientY);
    }, { passive: true });

    el.addEventListener('touchmove', function (e) {
      if (!e.touches || e.touches.length !== 1) return;
      movePress(e.touches[0].clientX, e.touches[0].clientY);
    }, { passive: true });

    el.addEventListener('touchend', function (e) {
      lastTouchTs = Date.now();
      if (e.cancelable) e.preventDefault();
      endPress();
    }, { passive: false });

    el.addEventListener('touchcancel', cancelPress, { passive: true });

    el.addEventListener('mousedown', function (e) {
      if (Date.now() - lastTouchTs < 500) return;
      if (e.button !== 0) return;
      beginPress(e.clientX, e.clientY);
    });

    el.addEventListener('mousemove', function (e) {
      if (Date.now() - lastTouchTs < 500) return;
      movePress(e.clientX, e.clientY);
    });

    el.addEventListener('mouseup', function () {
      if (Date.now() - lastTouchTs < 500) return;
      endPress();
    });

    el.addEventListener('mouseleave', function () {
      if (Date.now() - lastTouchTs < 500) return;
      cancelPress();
    });
  }

  function ensureHomeHiveVisible() {
    var layer = getEl('hiveNestsLayer');
    if (!layer) return null;

    clearHomeExitTimer();

    if (homeHive) {
      updateHomeHiveLabel();
      if (homeHive.alertEl) {
        applyAlertBadgeClasses(homeHive.alertEl, hiveContextAlert.level);
      }
      if (homeHive.leaving) {
        homeHive.leaving = false;
        if (homeHive.el) {
          homeHive.el.classList.remove('is-leaving');
          homeHive.el.classList.add('is-visible');
        }
      }
      return homeHive;
    }

    var pos = pickHomeHivePosition();

    var el = document.createElement('div');
    el.className = 'hive-home';
    el.style.left = (pos.nx * 100).toFixed(1) + '%';
    el.style.top = (pos.ny * 100).toFixed(1) + '%';

    var spriteWrap = document.createElement('div');
    spriteWrap.className = 'hive-home-sprite-wrap';

    var cv = document.createElement('canvas');
    cv.className = 'hive-home-canvas';
    cv.width = HOME_W;
    cv.height = HOME_H;
    cv.setAttribute('aria-hidden', 'true');
    drawHomeHiveCanvas(cv);

    var alertEl = document.createElement('span');
    alertEl.className = 'hive-home-alert';
    alertEl.setAttribute('aria-hidden', 'true');
    alertEl.textContent = '!';
    applyAlertBadgeClasses(alertEl, hiveContextAlert.level);

    spriteWrap.appendChild(cv);
    spriteWrap.appendChild(alertEl);

    var lbl = document.createElement('span');
    lbl.className = 'hive-home-label';
    lbl.textContent = formatHomeHiveLabel();

    el.appendChild(spriteWrap);
    el.appendChild(lbl);
    attachHomeHiveHandlers(el);
    layer.appendChild(el);

    var hObj = {
      el: el,
      canvasEl: cv,
      alertEl: alertEl,
      labelEl: lbl,
      nx: pos.nx,
      ny: pos.ny,
      leaving: false
    };
    homeHive = hObj;

    void el.offsetWidth;
    requestAnimationFrame(function () {
      if (homeHive === hObj && !hObj.leaving && hObj.el) {
        hObj.el.classList.add('is-visible');
      }
    });

    return hObj;
  }

  function removeHomeHiveNow() {
    clearHomeExitTimer();
    if (homeHive && homeHive.el && homeHive.el.parentNode) {
      homeHive.el.parentNode.removeChild(homeHive.el);
    }
    homeHive = null;
  }

  function startClosingHomeHive() {
    clearLifecycleTimer();
    clearCloseAfterRestTimer();
    clearAllWorkerSpawnTimers();
    clearHomeExitTimer();

    if (!homeHive) {
      finalizeHiveIdle();
      return;
    }

    hivePhase = 'closing-hive';
    homeHive.leaving = true;
    if (homeHive.el) {
      homeHive.el.classList.add('is-leaving');
      homeHive.el.classList.remove('is-visible');
    }
    syncActiveNests({}, false);
    syncHiveVisibility();
    stopHiveLoop();

    hiveHomeExitTimer = setTimeout(function () {
      hiveHomeExitTimer = null;
      finalizeHiveIdle();
    }, HIVE_HOME_EXIT_MS);
  }

  function scheduleCloseAfterRest() {
    if (hiveCloseAfterRestTimer !== null) return;
    hiveCloseAfterRestTimer = setTimeout(function () {
      hiveCloseAfterRestTimer = null;
      if (!hiveKeepOpen && hivePhase === 'resting-hive') {
        startClosingHomeHive();
      }
    }, HIVE_CLOSE_AFTER_REST_MS);
  }

  function enterRestingHive() {
    clearLifecycleTimer();
    clearAllWorkerSpawnTimers();
    clearHomeExitTimer();

    if (!homeHive) {
      if (hiveKeepOpen) {
        ensureHomeHiveVisible();
      } else {
        finalizeHiveIdle();
        return;
      }
    } else if (homeHive.leaving) {
      homeHive.leaving = false;
      if (homeHive.el) {
        homeHive.el.classList.remove('is-leaving');
        homeHive.el.classList.add('is-visible');
      }
    }

    hivePhase = 'resting-hive';
    setHiveBeesPresent(false);
    syncActiveNests({}, false);
    syncHiveVisibility();
    stopHiveLoop();

    if (hiveKeepOpen) {
      hiveActive = true;
      clearCloseAfterRestTimer();
    } else {
      hiveActive = false;
      scheduleCloseAfterRest();
    }
  }

  // ==================== FLOWER NEST DOM MANAGEMENT ====================
  function scheduleNestRemoval(zoneKey, nest) {
    if (!nest || nest.leaving) return;
    nest.leaving = true;
    nest.inactive = false;
    nest.inactiveSince = 0;
    if (nest.el) {
      nest.el.classList.add('is-leaving');
      nest.el.classList.remove('is-visible');
      nest.el.classList.remove('is-inactive');
    }
    if (nest.removeTimer !== null) {
      clearTimeout(nest.removeTimer);
    }
    nest.removeTimer = setTimeout(function () {
      var cur = activeNestsMap[zoneKey];
      if (cur === nest && nest.leaving) {
        if (nest.el && nest.el.parentNode) {
          nest.el.parentNode.removeChild(nest.el);
        }
        delete activeNestsMap[zoneKey];
      }
    }, HIVE_NEST_REMOVE_MS);
  }

  function ensureNestVisible(zoneKey) {
    if (!zoneKey || zoneKey === 'center' || zoneKey === 'roam' || !HIVE_NEST_SPECS[zoneKey]) return null;
    var layer = getEl('hiveNestsLayer');
    if (!layer) return null;

    var existing = activeNestsMap[zoneKey];
    if (existing) {
      if (existing.removeTimer !== null) {
        clearTimeout(existing.removeTimer);
        existing.removeTimer = null;
      }
      if (existing.leaving) {
        existing.leaving = false;
        if (existing.el) {
          existing.el.classList.remove('is-leaving');
          existing.el.classList.add('is-visible');
        }
      }
      if (existing.inactive) {
        existing.inactive = false;
        existing.inactiveSince = 0;
        existing.inactiveSeq = 0;
        if (existing.el) {
          existing.el.classList.remove('is-inactive');
        }
      }
      return existing;
    }

    var spec = HIVE_NEST_SPECS[zoneKey];
    var pos = pickScatteredFlowerPosition();

    var el = document.createElement('div');
    el.className = 'hive-nest';
    el.setAttribute('data-zone', zoneKey);
    el.style.left = (pos.nx * 100).toFixed(1) + '%';
    el.style.top = (pos.ny * 100).toFixed(1) + '%';

    var cv = document.createElement('canvas');
    cv.className = 'hive-nest-canvas';
    cv.width = NEST_W;
    cv.height = NEST_H;
    cv.setAttribute('aria-hidden', 'true');
    drawPixelNest(cv, zoneKey);

    var lbl = document.createElement('span');
    lbl.className = 'hive-nest-label';
    lbl.textContent = spec.label;

    el.appendChild(cv);
    el.appendChild(lbl);
    attachHomeHiveHandlers(el);
    layer.appendChild(el);

    var nest = {
      el: el,
      nx: pos.nx,
      ny: pos.ny,
      approachX: pos.approachX,
      removeTimer: null,
      leaving: false,
      inactive: false,
      inactiveSince: 0,
      inactiveSeq: 0
    };
    activeNestsMap[zoneKey] = nest;

    void el.offsetWidth;
    requestAnimationFrame(function () {
      if (activeNestsMap[zoneKey] === nest && !nest.leaving && nest.el) {
        nest.el.classList.add('is-visible');
      }
    });

    return nest;
  }

  function syncActiveNests(busyZones, keepInactive) {
    var zoneKey;
    if (busyZones) {
      var busyKeys = Object.keys(busyZones);
      for (var i = 0; i < busyKeys.length; i++) {
        zoneKey = busyKeys[i];
        if (busyZones[zoneKey]) {
          ensureNestVisible(zoneKey);
        }
      }
    }

    var activeKeys = Object.keys(activeNestsMap);
    var inactiveList = [];
    for (var k = 0; k < activeKeys.length; k++) {
      zoneKey = activeKeys[k];
      var nest = activeNestsMap[zoneKey];
      if (!nest) continue;
      if (!busyZones || !busyZones[zoneKey]) {
        if (!keepInactive) {
          scheduleNestRemoval(zoneKey, nest);
        } else if (!nest.leaving) {
          if (!nest.inactive) {
            nest.inactive = true;
            nest.inactiveSince = Date.now();
            hiveInactiveSeq += 1;
            nest.inactiveSeq = hiveInactiveSeq;
            if (nest.el) {
              nest.el.classList.add('is-inactive');
            }
          }
          inactiveList.push({ key: zoneKey, nest: nest });
        }
      }
    }

    // LRU eviction: keep at most hiveConfig.maxInactiveFlowers inactive flowers visible
    var maxInactive = clamp(hiveConfig.maxInactiveFlowers, 0, 5);
    while (keepInactive && inactiveList.length > maxInactive) {
      var oldestIdx = 0;
      for (var j = 1; j < inactiveList.length; j++) {
        var curN = inactiveList[j].nest;
        var oldN = inactiveList[oldestIdx].nest;
        if (curN.inactiveSince < oldN.inactiveSince ||
            (curN.inactiveSince === oldN.inactiveSince && curN.inactiveSeq < oldN.inactiveSeq)) {
          oldestIdx = j;
        }
      }
      var victim = inactiveList.splice(oldestIdx, 1)[0];
      scheduleNestRemoval(victim.key, victim.nest);
    }
  }

  function clearAllNestsNow() {
    var activeKeys = Object.keys(activeNestsMap);
    for (var i = 0; i < activeKeys.length; i++) {
      var nest = activeNestsMap[activeKeys[i]];
      if (!nest) continue;
      if (nest.removeTimer !== null) {
        clearTimeout(nest.removeTimer);
        nest.removeTimer = null;
      }
      if (nest.el && nest.el.parentNode) {
        nest.el.parentNode.removeChild(nest.el);
      }
    }
    activeNestsMap = {};
    removeHomeHiveNow();
    var layer = getEl('hiveNestsLayer');
    if (layer) {
      while (layer.firstChild) {
        layer.removeChild(layer.firstChild);
      }
    }
  }

  // ==================== BEE RENDERING & LIFECYCLE ====================
  function paintEdgeTabBee() {
    var edgeCv = getEl('hiveEdgeCanvas');
    if (edgeCv) {
      drawPixelBee(edgeCv, 'coordinator', true, 0);
    }
  }

  var cachedViewportBounds = null;
  function invalidateViewportBounds() {
    cachedViewportBounds = null;
  }

  function getViewportBounds() {
    if (cachedViewportBounds) return cachedViewportBounds;
    var w = window.innerWidth || document.documentElement.clientWidth || 800;
    var h = window.innerHeight || document.documentElement.clientHeight || 360;
    var minX = HIVE_SAFE_MIN_X;
    var maxX = w - HIVE_SAFE_MAX_PAD_X;
    var minY = HIVE_SAFE_MIN_Y;
    var maxY = h - HIVE_SAFE_MAX_PAD_Y;
    if (maxX < minX) { minX = w * 0.5; maxX = w * 0.5; }
    if (maxY < minY) { minY = h * 0.5; maxY = h * 0.5; }
    cachedViewportBounds = { w: w, h: h, minX: minX, maxX: maxX, minY: minY, maxY: maxY };
    return cachedViewportBounds;
  }

  function applyBeeTransform(bee, renderX, renderY, facing, tiltDeg, isFlipped) {
    if (!bee || !bee.el) return;
    bee.el.style.transform =
      'translate3d(' + renderX.toFixed(1) + 'px,' + renderY.toFixed(1) + 'px,0) translate(-50%,-50%)';
    if (bee.spriteEl) {
      // Pixel art faces LEFT by default: scaleX(-1) faces RIGHT, scaleX(1) faces LEFT
      var sx = facing > 0 ? '-1' : '1';
      var sy = isFlipped ? '-1' : '1';
      bee.spriteEl.style.transform = 'scaleX(' + sx + ') scaleY(' + sy + ') rotate(' + tiltDeg.toFixed(1) + 'deg)';
    }
  }

  function triggerBeeEnterTransition(bee) {
    if (!bee || !bee.el) return;
    bee.el.classList.add('is-entering');
    bee.el.classList.remove('is-returning');
    void bee.el.offsetWidth;
    requestAnimationFrame(function () {
      if (bee && bee.el && hiveBeesMap[bee.id] === bee && !bee.returning) {
        bee.el.classList.remove('is-entering');
      }
    });
  }

  function clearBeeRecoverTimer(bee) {
    if (bee && bee.recoverTimer !== null && bee.recoverTimer !== undefined) {
      clearTimeout(bee.recoverTimer);
      bee.recoverTimer = null;
    }
  }

  function enterBeeErrorState(bee) {
    if (!bee || bee.returning) return;
    clearBeeRecoverTimer(bee);
    if (bee.el) {
      bee.el.classList.remove('is-waiting');
      bee.el.classList.remove('is-recovering');
      bee.el.classList.add('is-error');
    }
    if (!bee.isError) {
      bee.isError = true;
      bee.fallen = false;
      bee.fallenRendered = false;
      bee.fallVy = 0;
      bee.hasBounced = false;
      if (bee.el) bee.el.classList.remove('is-fallen');
      var colorKey = getBeeColorKey(bee.rawName, bee.name, bee.isQueen);
      drawPixelBee(bee.canvasEl, colorKey, bee.isQueen, bee.frame, true);
    }
  }

  function exitBeeErrorState(bee, withRecoverAnim, bounds) {
    if (!bee) return;
    var wasError = bee.isError;
    bee.isError = false;
    bee.fallen = false;
    bee.fallenRendered = false;
    bee.fallVy = 0;
    bee.hasBounced = false;
    if (bee.el) {
      bee.el.classList.remove('is-error');
      bee.el.classList.remove('is-fallen');
    }
    if (wasError) {
      var b = bounds || getViewportBounds();
      bee.y = clamp(bee.y - 10, b.minY, b.maxY);
      var colorKey = getBeeColorKey(bee.rawName, bee.name, bee.isQueen);
      drawPixelBee(bee.canvasEl, colorKey, bee.isQueen, bee.frame, false);
      if (withRecoverAnim && bee.el) {
        clearBeeRecoverTimer(bee);
        bee.el.classList.add('is-recovering');
        bee.recoverTimer = setTimeout(function () {
          if (bee) {
            bee.recoverTimer = null;
            if (bee.el) bee.el.classList.remove('is-recovering');
          }
        }, HIVE_RECOVER_MS);
      }
    }
  }

  function createBeeEntry(agent, bounds) {
    var id = agent.id || ('bee-' + Math.random().toString(36).slice(2, 8));
    var isQueen = (agent.role === 'queen');
    var action = agent.action || 'thinking';
    var name = agent.name || (isQueen ? 'Abejita Reina' : 'Obrera');
    var rawName = agent.rawName || '';
    var label = agent.label || '';
    var colorKey = getBeeColorKey(rawName, name, isQueen);
    var waitingInit = isWaitingAction(action);
    var errorInit = isErrorAction(action);

    var el = document.createElement('div');
    el.className = 'hive-bee is-entering' + (isQueen ? ' is-queen' : '') + (waitingInit ? ' is-waiting' : '') + (errorInit ? ' is-error' : '');
    el.setAttribute('data-bee-id', id);

    var spriteEl = document.createElement('div');
    spriteEl.className = 'hive-bee-sprite';

    var canvasEl = document.createElement('canvas');
    canvasEl.className = 'hive-bee-canvas';
    canvasEl.width = BEE_W;
    canvasEl.height = BEE_H;
    canvasEl.setAttribute('aria-hidden', 'true');
    spriteEl.appendChild(canvasEl);

    var nameEl = document.createElement('div');
    nameEl.className = 'hive-bee-name';
    nameEl.textContent = name;

    var taskEl = document.createElement('div');
    taskEl.className = 'hive-bee-task';
    taskEl.textContent = label;
    if (!hiveConfig.showTaskLabels || !label) taskEl.style.display = 'none';

    el.appendChild(spriteEl);
    el.appendChild(nameEl);
    el.appendChild(taskEl);

    // Every bee emerges directly from the single golden Colmena entrance!
    var homePx = getHomeHivePx(bounds);
    var seed = hashAntigravity(id + '|' + colorKey);
    var phase = (seed % 628) / 100;
    var startX = homePx.x;
    var startY = homePx.y;
    var initFrame = seed % 2;

    drawPixelBee(canvasEl, colorKey, isQueen, initFrame, errorInit);

    var bee = {
      id: id,
      el: el,
      spriteEl: spriteEl,
      canvasEl: canvasEl,
      nameEl: nameEl,
      taskEl: taskEl,
      role: isQueen ? 'queen' : 'worker',
      isQueen: isQueen,
      action: action,
      name: name,
      rawName: rawName,
      label: label,
      x: startX,
      y: startY,
      vx: 0,
      vy: 0,
      tx: startX,
      ty: startY,
      roamX: startX,
      roamY: startY,
      roamInit: false,
      roamNextChangeMs: 0,
      phase: phase,
      waitRx: 56 + (seed % 19),
      waitRy: 38 + ((seed >>> 4) % 15),
      facing: isQueen ? -1 : ((seed % 2 === 0) ? 1 : -1),
      tilt: 0,
      frame: initFrame,
      wingAccMs: (seed % HIVE_WING_MS),
      returning: false,
      isError: errorInit,
      fallen: false,
      fallVy: 0,
      hasBounced: false,
      recoverTimer: null
    };

    if (isRoamingBee(bee)) {
      pickNextRoamWaypoint(bee, bounds);
    }

    applyBeeTransform(bee, startX, startY, bee.facing, 0, errorInit);
    return bee;
  }

  function updateBeeEntry(bee, agent, bounds) {
    var isQueen = (agent.role === 'queen');
    var action = agent.action || 'thinking';
    var name = agent.name || (isQueen ? 'Abejita Reina' : 'Obrera');
    var rawName = agent.rawName || '';
    var label = agent.label || '';
    var wasRoaming = isRoamingBee(bee);
    var needsRedraw = false;

    if (bee.isQueen !== isQueen) {
      bee.isQueen = isQueen;
      bee.role = isQueen ? 'queen' : 'worker';
      bee.el.classList.toggle('is-queen', isQueen);
      needsRedraw = true;
    }

    bee.action = action;

    var nowError = isErrorAction(action);
    var nowWaiting = !nowError && isWaitingAction(action);
    if (bee.el) {
      bee.el.classList.toggle('is-waiting', nowWaiting);
    }
    if (nowError && !bee.returning) {
      if (!bee.isError) {
        enterBeeErrorState(bee);
        needsRedraw = false;
      }
    } else if (bee.isError) {
      exitBeeErrorState(bee, !bee.returning, bounds);
      needsRedraw = false;
    }

    if (bee.rawName !== rawName) {
      bee.rawName = rawName;
      needsRedraw = true;
    }

    if (bee.name !== name) {
      bee.name = name;
      bee.nameEl.textContent = name;
      if (!bee.rawName) needsRedraw = true;
    }
    if (bee.label !== label) {
      bee.label = label;
      bee.taskEl.textContent = label;
    }
    bee.taskEl.style.display = (hiveConfig.showTaskLabels && bee.label) ? '' : 'none';
    if (needsRedraw) {
      var colorKey = getBeeColorKey(bee.rawName, bee.name, bee.isQueen);
      drawPixelBee(bee.canvasEl, colorKey, bee.isQueen, bee.frame, bee.isError);
    }
    if (!wasRoaming && isRoamingBee(bee) && bounds) {
      pickNextRoamWaypoint(bee, bounds);
    }
  }

  function countRemainingWorkers() {
    var c = 0;
    for (var i = 0; i < hiveBeeOrder.length; i++) {
      var b = hiveBeesMap[hiveBeeOrder[i]];
      if (b && !b.isQueen) c++;
    }
    return c;
  }

  function findQueenBee() {
    for (var i = 0; i < hiveBeeOrder.length; i++) {
      var b = hiveBeesMap[hiveBeeOrder[i]];
      if (b && b.isQueen) return b;
    }
    return null;
  }

  function hasReturningBees() {
    for (var i = 0; i < hiveBeeOrder.length; i++) {
      var b = hiveBeesMap[hiveBeeOrder[i]];
      if (b && b.returning) return true;
    }
    return false;
  }

  function isHiveAnimating() {
    if (hivePhase === 'spawning-hive' || hivePhase === 'queen-emerging' ||
        hivePhase === 'active' || hivePhase === 'draining' || hivePhase === 'queen-returning') {
      return true;
    }
    return hasReturningBees();
  }

  function updateEdgeLabel() {
    var edgeLabelEl = getEl('hiveEdgeLabel');
    if (edgeLabelEl) {
      edgeLabelEl.textContent = formatHiveStatusLabel();
    }
    updateHomeHiveLabel();
  }

  function checkAntigravityQuotaAlert(quota) {
    if (!hiveConfig.quotaAlertEnabled) return;
    if (!quota || quota.low !== true) return;
    var model = (typeof quota.model === 'string') ? quota.model.trim() : '';
    var resetsAt = (typeof quota.resetsAt === 'string') ? quota.resetsAt.trim() : '';
    var resetsLocal = (typeof quota.resetsLocal === 'string') ? quota.resetsLocal.trim() : '';
    if (!model && !resetsAt) return;
    var alertKey = model + '|' + resetsAt;
    if (hiveLastQuotaAlertKey === alertKey) return;
    hiveLastQuotaAlertKey = alertKey;

    var pct = (typeof quota.pct === 'number' && !isNaN(quota.pct)) ? Math.round(quota.pct) : 0;
    var msg = 'Cuota IA baja: ' + pct + '%';
    if (resetsLocal) {
      msg += ' (reset ' + resetsLocal + ')';
    }
    if (typeof showHwAlert === 'function') {
      showHwAlert(msg);
    } else if (typeof showToast === 'function') {
      showToast(msg, 'warn');
    }
  }

  function startBeeReturnToHive(bee) {
    if (!bee || bee.returning) return;
    if (bee.isError) {
      exitBeeErrorState(bee, false);
    }
    bee.returning = true;
    var bounds = getViewportBounds();
    var homePx = getHomeHivePx(bounds);
    bee.tx = homePx.x;
    bee.ty = homePx.y;
    if (bee.el) {
      bee.el.classList.remove('is-entering');
      bee.el.classList.remove('is-waiting');
      bee.el.classList.add('is-returning');
    }
  }

  function cancelBeeReturn(bee) {
    if (!bee || !bee.returning) return;
    bee.returning = false;
    if (bee.el) {
      bee.el.classList.remove('is-returning');
    }
  }

  function normalizeAgent(a, fallbackIdx) {
    if (!a || typeof a !== 'object') return null;
    var id = (a.id !== undefined && a.id !== null && String(a.id)) ? String(a.id) : ('bee-' + fallbackIdx);
    return {
      id: id,
      name: a.name,
      rawName: a.rawName,
      role: a.role,
      action: a.action || 'thinking',
      label: a.label || '',
      model: a.model || ''
    };
  }

  function pickQueenAgent(agents) {
    var i;
    for (i = 0; i < agents.length; i++) {
      if (agents[i] && agents[i].role === 'queen') return agents[i];
    }
    return {
      id: 'synthesized-queen',
      name: 'Abejita Reina',
      rawName: 'coordinator',
      role: 'queen',
      action: 'coordinating',
      label: 'Coordinando enjambre',
      model: 'Gemini'
    };
  }

  function spawnBeeFromHome(agent, bounds) {
    var layer = getEl('hiveBeesLayer');
    if (!layer || !agent) return null;
    var entry = createBeeEntry(agent, bounds);
    hiveBeesMap[entry.id] = entry;
    if (hiveBeeOrder.indexOf(entry.id) < 0) {
      hiveBeeOrder.push(entry.id);
    }
    layer.appendChild(entry.el);
    triggerBeeEnterTransition(entry);
    return entry;
  }

  function collectBusyZonesFromAgents(agents) {
    var busyZones = {};
    for (var i = 0; i < agents.length; i++) {
      var a = agents[i];
      if (!a) continue;
      if (isWaitingAction(a.action) || isErrorAction(a.action)) continue;
      if (isRoamingAction(a.action, a.label, a.role === 'queen')) continue;
      var z = getZoneForAction(a.action);
      if (z && z !== 'center' && z !== 'roam' && z !== 'waiting' && z !== 'error' && HIVE_NEST_SPECS[z]) {
        busyZones[z] = true;
      }
    }
    return busyZones;
  }

  function syncPendingAgentsNow(agents, staggerNewWorkers) {
    var layer = getEl('hiveBeesLayer');
    if (!layer) return;

    var bounds = getViewportBounds();
    var seen = {};
    var nextOrder = [];
    var i, a;

    var normalizedList = [];
    for (i = 0; i < agents.length; i++) {
      var n = normalizeAgent(agents[i], i);
      if (n) normalizedList.push(n);
    }

    var busyZones = collectBusyZonesFromAgents(normalizedList);
    // Keep flowers for any still-present bees too during stagger
    var queenAgent = pickQueenAgent(normalizedList);
    seen[queenAgent.id] = true;

    // Ensure Queen exists & is active first
    var existingQueen = hiveBeesMap[queenAgent.id];
    if (existingQueen) {
      cancelBeeReturn(existingQueen);
      updateBeeEntry(existingQueen, queenAgent, bounds);
      nextOrder.push(queenAgent.id);
    } else {
      var prevQueen = findQueenBee();
      if (prevQueen) {
        cancelBeeReturn(prevQueen);
        // Reuse existing Queen DOM to avoid flicker if payload swapped Queen id
        delete hiveBeesMap[prevQueen.id];
        prevQueen.id = queenAgent.id;
        prevQueen.el.setAttribute('data-bee-id', queenAgent.id);
        updateBeeEntry(prevQueen, queenAgent, bounds);
        hiveBeesMap[queenAgent.id] = prevQueen;
        nextOrder.push(queenAgent.id);
      } else {
        spawnBeeFromHome(queenAgent, bounds);
        nextOrder.push(queenAgent.id);
      }
    }

    // Only mark flowers for currently spawned bees or immediately active ones
    syncActiveNests(busyZones, true);

    var staggerIdx = 0;
    for (i = 0; i < normalizedList.length; i++) {
      a = normalizedList[i];
      if (!a || a.id === queenAgent.id) continue;
      seen[a.id] = true;

      if (hiveBeesMap[a.id]) {
        clearWorkerSpawnTimer(a.id);
        var existingBee = hiveBeesMap[a.id];
        cancelBeeReturn(existingBee);
        updateBeeEntry(existingBee, a, bounds);
        nextOrder.push(a.id);
      } else if (staggerNewWorkers && !hiveMinimized) {
        if (!Object.prototype.hasOwnProperty.call(hiveWorkerSpawnTimers, a.id)) {
          (function (workerId, delayMs) {
            hiveWorkerSpawnTimers[workerId] = setTimeout(function () {
              delete hiveWorkerSpawnTimers[workerId];
              if (!hiveActive || hivePhase !== 'active') return;
              var latest = null;
              for (var p = 0; p < hivePendingAgents.length; p++) {
                if (hivePendingAgents[p] && hivePendingAgents[p].id === workerId) {
                  latest = hivePendingAgents[p];
                  break;
                }
              }
              if (!latest || hiveBeesMap[workerId]) return;
              if (!isWaitingAction(latest.action) && !isErrorAction(latest.action) &&
                  !isRoamingAction(latest.action, latest.label, latest.role === 'queen')) {
                var lz = getZoneForAction(latest.action);
                if (lz && lz !== 'center' && lz !== 'roam' && lz !== 'waiting' && lz !== 'error' && HIVE_NEST_SPECS[lz]) {
                  ensureNestVisible(lz);
                }
              }
              spawnBeeFromHome(latest, getViewportBounds());
              syncHiveLoopState();
            }, delayMs);
          })(a.id, staggerIdx * HIVE_WORKER_STAGGER_MS);
          staggerIdx++;
        }
      } else {
        spawnBeeFromHome(a, bounds);
        nextOrder.push(a.id);
      }
    }

    // Any existing bee not in `seen`: cancel queued spawn timers or send back to Colmena
    var timerKeys = Object.keys(hiveWorkerSpawnTimers);
    for (i = 0; i < timerKeys.length; i++) {
      if (!seen[timerKeys[i]]) {
        clearWorkerSpawnTimer(timerKeys[i]);
      }
    }

    var existingKeys = Object.keys(hiveBeesMap);
    for (var k = 0; k < existingKeys.length; k++) {
      var key = existingKeys[k];
      if (!seen[key]) {
        var oldBee = hiveBeesMap[key];
        if (!oldBee) continue;
        if (!hiveMinimized) {
          startBeeReturnToHive(oldBee);
          nextOrder.push(key);
        } else {
          clearBeeRecoverTimer(oldBee);
          if (oldBee.el && oldBee.el.parentNode) {
            oldBee.el.parentNode.removeChild(oldBee.el);
          }
          delete hiveBeesMap[key];
        }
      }
    }

    hiveBeeOrder = nextOrder;
  }

  function advanceToActiveWorkers() {
    clearLifecycleTimer();
    if (!hiveActive) return;
    hivePhase = 'active';
    syncPendingAgentsNow(hivePendingAgents, true);
    syncHiveVisibility();
    syncHiveLoopState();
  }

  function advanceToQueenEmerging() {
    clearLifecycleTimer();
    if (!hiveActive) return;

    hivePhase = 'queen-emerging';
    var bounds = getViewportBounds();
    var normalized = [];
    for (var i = 0; i < hivePendingAgents.length; i++) {
      var n = normalizeAgent(hivePendingAgents[i], i);
      if (n) normalized.push(n);
    }

    var queenAgent = pickQueenAgent(normalized);
    if (!isWaitingAction(queenAgent.action) && !isErrorAction(queenAgent.action) &&
        !isRoamingAction(queenAgent.action, queenAgent.label, true)) {
      var qz = getZoneForAction(queenAgent.action);
      if (qz && qz !== 'center' && qz !== 'roam' && qz !== 'waiting' && qz !== 'error' && HIVE_NEST_SPECS[qz]) {
        ensureNestVisible(qz);
      }
    }

    if (!hiveBeesMap[queenAgent.id]) {
      spawnBeeFromHome(queenAgent, bounds);
    } else {
      cancelBeeReturn(hiveBeesMap[queenAgent.id]);
      updateBeeEntry(hiveBeesMap[queenAgent.id], queenAgent, bounds);
    }

    if (hiveBeesMap[queenAgent.id]) {
      setHiveBeesPresent(true);
    }

    syncHiveVisibility();
    syncHiveLoopState();

    hiveLifecycleTimer = setTimeout(advanceToActiveWorkers, HIVE_QUEEN_EMERGE_MS);
  }

  function startSessionSpawning() {
    clearLifecycleTimer();
    clearHomeExitTimer();
    clearAllWorkerSpawnTimers();

    hivePhase = 'spawning-hive';
    ensureHomeHiveVisible();
    syncHiveVisibility();
    syncHiveLoopState();

    hiveLifecycleTimer = setTimeout(advanceToQueenEmerging, HIVE_HOME_SPAWN_MS);
  }

  function startQueenReturn() {
    if (hivePhase === 'queen-returning' || hivePhase === 'resting-hive' || hivePhase === 'closing-hive' || hivePhase === 'idle') return;
    var queen = findQueenBee();
    if (!queen) {
      enterRestingHive();
      return;
    }
    hivePhase = 'queen-returning';
    startBeeReturnToHive(queen);
    syncHiveVisibility();
    syncHiveLoopState();
  }

  function clearAllBees() {
    clearAllWorkerSpawnTimers();
    var keys = Object.keys(hiveBeesMap);
    for (var i = 0; i < keys.length; i++) {
      clearBeeRecoverTimer(hiveBeesMap[keys[i]]);
    }
    var layer = getEl('hiveBeesLayer');
    if (layer) {
      while (layer.firstChild) {
        layer.removeChild(layer.firstChild);
      }
    }
    hiveBeesMap = {};
    hiveBeeOrder = [];
    clearAllNestsNow();
  }

  // ==================== ANIMATION LOOP ====================
  function updateTargetsAndStep(dt, dtMs) {
    if (hiveBeeOrder.length === 0) {
      if (hivePhase === 'draining' || hivePhase === 'queen-returning') {
        enterRestingHive();
      }
      return;
    }

    var bounds = getViewportBounds();
    var viewW = bounds.w;
    var viewH = bounds.h;
    var homePx = getHomeHivePx(bounds);
    var floorY = bounds.maxY - 6;
    var speedMult = getFlightSpeedMult();
    var zoneBuckets = {};
    var activeCount = 0;
    var nowMs = Date.now();
    var i, j, b, bee;

    for (i = 0; i < hiveBeeOrder.length; i++) {
      b = hiveBeesMap[hiveBeeOrder[i]];
      if (!b || b.returning) continue;
      activeCount++;
      if (b.isQueen || b.isError || isWaitingBee(b) || isRoamingBee(b)) continue;
      var zKey = getZoneForAction(b.action);
      if (zKey && zKey !== 'center' && zKey !== 'roam' && zKey !== 'waiting' && zKey !== 'error' && HIVE_NEST_SPECS[zKey]) {
        if (!zoneBuckets[zKey]) zoneBuckets[zKey] = [];
        zoneBuckets[zKey].push(b.id);
      }
    }

    // Compute desired flight targets
    for (j = 0; j < hiveBeeOrder.length; j++) {
      bee = hiveBeesMap[hiveBeeOrder[j]];
      if (!bee) continue;

      if (bee.isError && !bee.returning) {
        continue;
      }

      if (bee.returning) {
        bee.tx = homePx.x;
        bee.ty = homePx.y;
        continue;
      }

      if (bee.isQueen && hivePhase === 'draining') {
        // Queen stays near the Colmena gently hovering while waiting for workers to return
        var qWaitT = hiveClock * 0.65 + bee.phase;
        bee.tx = clamp(homePx.x + Math.sin(qWaitT) * 44, bounds.minX, bounds.maxX);
        bee.ty = clamp(homePx.y - 34 + Math.cos(qWaitT * 1.4) * 16, bounds.minY, bounds.maxY);
        continue;
      }

      if (isWaitingBee(bee)) {
        // Impatient tight oval / figure-8 orbit right around the Colmena
        var wt = hiveClock * 3.1 + bee.phase;
        var wRx = bee.waitRx || 64;
        var wRy = bee.waitRy || 44;
        var wJitterX = Math.sin(hiveClock * 9.3 + bee.phase * 1.7) * 2.5;
        bee.tx = clamp(homePx.x + Math.cos(wt) * wRx + wJitterX, bounds.minX, bounds.maxX);
        bee.ty = clamp(homePx.y + Math.sin(wt) * wRy + Math.sin(wt * 2.0) * (wRy * 0.28), bounds.minY, bounds.maxY);
        continue;
      }

      if (isRoamingBee(bee)) {
        // Full-screen roaming for thinking bees & coordinating Queen!
        var rdx = bee.roamX - bee.x;
        var rdy = bee.roamY - bee.y;
        var rDist = Math.sqrt(rdx * rdx + rdy * rdy);
        if (!bee.roamInit || rDist < HIVE_ROAM_NEAR_DIST || nowMs >= bee.roamNextChangeMs) {
          pickNextRoamWaypoint(bee, bounds);
        }
        var roamDriftT = hiveClock * 0.55 + bee.phase;
        bee.tx = clamp(bee.roamX + Math.sin(roamDriftT) * 18, bounds.minX, bounds.maxX);
        bee.ty = clamp(bee.roamY + Math.cos(roamDriftT * 1.25) * 14, bounds.minY, bounds.maxY);
        continue;
      }

      var nx = 0.50;
      var ny = 0.48;
      var zone = getZoneForAction(bee.action);
      var activeNest = (zone !== 'center' && zone !== 'roam' && zone !== 'waiting' && zone !== 'error' && HIVE_NEST_SPECS[zone]) ? activeNestsMap[zone] : null;

      if (bee.isQueen) {
        if (activeNest && !activeNest.leaving) {
          var qtSolo = hiveClock * 0.46 + bee.phase;
          nx = clamp(activeNest.nx + activeNest.approachX, 0.11, 0.89) + Math.sin(qtSolo) * 0.032;
          ny = activeNest.ny + Math.cos(qtSolo * 1.35) * 0.042;
        } else {
          var qt = hiveClock * 0.44 + bee.phase;
          nx = homeHive ? homeHive.nx + Math.sin(qt) * 0.12 : 0.50 + Math.sin(qt) * 0.16;
          ny = homeHive ? homeHive.ny + Math.cos(qt * 1.4) * 0.08 : 0.46 + Math.cos(qt * 1.4) * 0.10;
        }
      } else {
        var bucket = zoneBuckets[zone] || [bee.id];
        var slotIdx = bucket.indexOf(bee.id);
        if (slotIdx < 0) slotIdx = 0;
        var total = bucket.length;

        var offsetX = 0;
        var offsetY = 0;
        if (total > 1) {
          var angle = (slotIdx / total) * Math.PI * 2 + 0.45;
          var spreadX = total === 2 ? 0.045 : 0.068;
          var spreadY = total === 2 ? 0.072 : 0.09;
          offsetX = Math.cos(angle) * spreadX;
          offsetY = Math.sin(angle) * spreadY;
        }

        var driftT = hiveClock * (0.45 + (slotIdx % 3) * 0.025) + bee.phase;
        if (activeNest && !activeNest.leaving) {
          nx = clamp(activeNest.nx + activeNest.approachX, 0.11, 0.89) + offsetX + Math.sin(driftT) * 0.028;
          ny = activeNest.ny + offsetY + Math.cos(driftT * 1.25) * 0.036;
        } else {
          nx = 0.50 + offsetX + Math.sin(driftT) * 0.045;
          ny = 0.48 + offsetY + Math.cos(driftT * 1.2) * 0.04;
        }
      }

      bee.tx = clamp(nx * viewW, bounds.minX, bounds.maxX);
      bee.ty = clamp(ny * viewH, bounds.minY, bounds.maxY);
    }

    // Subtle separation pass so bee labels don't overlap in swarm mode
    var count = hiveBeeOrder.length;
    if (activeCount > 1) {
      var minSepX = 128;
      var minSepY = 78;
      for (i = 0; i < count; i++) {
        var bA = hiveBeesMap[hiveBeeOrder[i]];
        if (!bA || bA.returning || bA.isError || isWaitingBee(bA)) continue;
        for (j = i + 1; j < count; j++) {
          var bB = hiveBeesMap[hiveBeeOrder[j]];
          if (!bB || bB.returning || bB.isError || isWaitingBee(bB)) continue;
          var dx = bA.tx - bB.tx;
          var dy = bA.ty - bB.ty;
          if (Math.abs(dx) < minSepX && Math.abs(dy) < minSepY) {
            if (Math.abs(dx) < 1 && Math.abs(dy) < 1) {
              dx = (i % 2 === 0) ? -12 : 12;
              dy = -8;
            }
            var pushX = (dx >= 0 ? 1 : -1) * (minSepX - Math.abs(dx)) * 0.35;
            var pushY = (dy >= 0 ? 1 : -1) * (minSepY - Math.abs(dy)) * 0.28;
            var wA = bA.isQueen ? 0.25 : 0.5;
            var wB = bB.isQueen ? 0.25 : 0.5;
            bA.tx = clamp(bA.tx + pushX * wA, bounds.minX, bounds.maxX);
            bA.ty = clamp(bA.ty + pushY * wA, bounds.minY, bounds.maxY);
            bB.tx = clamp(bB.tx - pushX * wB, bounds.minX, bounds.maxX);
            bB.ty = clamp(bB.ty - pushY * wB, bounds.minY, bounds.maxY);
          }
        }
      }
    }

    // Step position, facing, tilt, and wing-flap frame
    var remainingOrder = [];
    for (i = 0; i < count; i++) {
      bee = hiveBeesMap[hiveBeeOrder[i]];
      if (!bee) continue;

      // Error / stuck belly-up fall physics: no wing flap, gravity to floor, 1 tiny bounce, then motionless
      if (bee.isError && !bee.returning) {
        if (!bee.fallen) {
          bee.fallVy = Math.min(480, bee.fallVy + 560 * dt);
          bee.y += bee.fallVy * dt;
          if (bee.y >= floorY) {
            bee.y = floorY;
            if (!bee.hasBounced && bee.fallVy > 110) {
              bee.hasBounced = true;
              bee.fallVy = -bee.fallVy * 0.24;
            } else {
              bee.fallVy = 0;
              bee.fallen = true;
              bee.fallenRendered = false;
              if (bee.el) bee.el.classList.add('is-fallen');
            }
          }
          bee.tilt = 0;
          var errRx = clamp(bee.x, bounds.minX, bounds.maxX);
          var errRy = clamp(bee.y, bounds.minY, floorY);
          applyBeeTransform(bee, errRx, errRy, bee.facing, 0, true);
        } else if (!bee.fallenRendered) {
          bee.y = floorY;
          bee.fallVy = 0;
          bee.tilt = 0;
          bee.fallenRendered = true;
          applyBeeTransform(bee, clamp(bee.x, bounds.minX, bounds.maxX), floorY, bee.facing, 0, true);
        }
        remainingOrder.push(bee.id);
        continue;
      }

      var prevX = bee.x;
      var prevY = bee.y;
      var waitingNow = isWaitingBee(bee);

      var speed;
      if (bee.returning) {
        speed = 2.65 * speedMult;
        var hdx = bee.tx - prevX;
        var hdy = bee.ty - prevY;
        var hDist = Math.sqrt(hdx * hdx + hdy * hdy);
        if (hDist > 0.5) {
          var stepLen = Math.min(hDist, Math.max(hDist * (1 - Math.exp(-dt * speed)), 135 * speedMult * dt));
          bee.x = prevX + (hdx / hDist) * stepLen;
          bee.y = prevY + (hdy / hDist) * stepLen;
        } else {
          bee.x = bee.tx;
          bee.y = bee.ty;
        }
      } else {
        var baseSpeed = waitingNow
          ? 3.2
          : (isRoamingBee(bee)
              ? (bee.isQueen ? 0.62 : 0.72)
              : ((hiveMode === 'queen' || activeCount === 1) ? 0.96 : (bee.isQueen ? 1.05 : 1.28)));
        speed = baseSpeed * speedMult;
        var lerpK = 1 - Math.exp(-dt * speed);
        bee.x = prevX + (bee.tx - prevX) * lerpK;
        bee.y = prevY + (bee.ty - prevY) * lerpK;
      }

      var stepX = bee.x - prevX;
      var stepY = bee.y - prevY;
      bee.vx = stepX;
      bee.vy = stepY;

      if (bee.vx > 0.12) bee.facing = 1;
      else if (bee.vx < -0.12) bee.facing = -1;

      var velY = stepY / dt;
      var targetTilt = clamp(-velY * 0.08, -9, 9);
      bee.tilt = bee.tilt + (targetTilt - bee.tilt) * Math.min(1, dt * 6);

      var bobY = bee.returning
        ? Math.sin(hiveClock * 3.0 + bee.phase) * 1.4
        : (waitingNow
            ? Math.sin(hiveClock * 11.5 + bee.phase * 2.3) * 2.4
            : Math.sin(hiveClock * 2.6 + bee.phase) * 2.8);
      var rx = clamp(bee.x, bounds.minX, bounds.maxX);
      var ry = clamp(bee.y + bobY, bounds.minY, bounds.maxY);

      var wingMs = bee.returning ? HIVE_EXIT_WING_MS : (waitingNow ? HIVE_WAIT_WING_MS : HIVE_WING_MS);
      bee.wingAccMs += dtMs;
      if (bee.wingAccMs >= wingMs) {
        bee.wingAccMs = bee.wingAccMs % wingMs;
        bee.frame = bee.frame ? 0 : 1;
        var drawKey = getBeeColorKey(bee.rawName, bee.name, bee.isQueen);
        drawPixelBee(bee.canvasEl, drawKey, bee.isQueen, bee.frame, false);
      }

      // Remove returning bees once they slip inside the Colmena entrance
      if (bee.returning) {
        var edx = bee.x - homePx.x;
        var edy = bee.y - homePx.y;
        if (Math.sqrt(edx * edx + edy * edy) < HIVE_HOME_ENTER_DIST) {
          clearBeeRecoverTimer(bee);
          if (bee.el && bee.el.parentNode) {
            bee.el.parentNode.removeChild(bee.el);
          }
          delete hiveBeesMap[bee.id];
          continue;
        }
      }

      applyBeeTransform(bee, rx, ry, bee.facing, bee.tilt, false);
      remainingOrder.push(bee.id);
    }

    hiveBeeOrder = remainingOrder;

    // Lifecycle progression when draining/returning to rest inside the Colmena
    if (hivePhase === 'draining' && countRemainingWorkers() === 0) {
      startQueenReturn();
    } else if (hivePhase === 'queen-returning' && !findQueenBee()) {
      enterRestingHive();
    }
  }

  function hiveFrame(ts) {
    hiveRafId = null;
    if (!isHiveAnimating() || hiveMinimized || isAppHiddenOrPaused()) {
      if (!hiveActive && isHiveAnimating() && isAppHiddenOrPaused()) {
        finalizeHiveIdle();
      }
      hiveLastFrameTs = 0;
      return;
    }
    if (!hiveDemoLock && isPcOffline()) {
      if (hiveActive) {
        if (hiveIdleGraceTimer === null) {
          hiveIdleGraceTimer = setTimeout(clearHiveToIdle, HIVE_IDLE_GRACE_MS);
        }
        hiveLastFrameTs = 0;
        return;
      }
    }

    if (!hiveLastFrameTs) hiveLastFrameTs = ts;
    var rawMs = ts - hiveLastFrameTs;
    // Throttle animation to ~30fps in Eco Mode to save WebView CPU/GPU battery
    if (typeof ecoModeOn !== 'undefined' && ecoModeOn && rawMs < 32) {
      if (isHiveAnimating() && !hiveMinimized) {
        hiveRafId = requestAnimationFrame(hiveFrame);
      }
      return;
    }
    hiveLastFrameTs = ts;
    if (rawMs < 8) rawMs = 8;
    else if (rawMs > 50) rawMs = 50;
    var dt = rawMs / 1000;

    hiveClock += dt;
    updateTargetsAndStep(dt, rawMs);

    if (isHiveAnimating() && !hiveMinimized) {
      hiveRafId = requestAnimationFrame(hiveFrame);
    } else {
      hiveLastFrameTs = 0;
    }
  }

  function stopHiveLoop() {
    if (hiveRafId !== null) {
      cancelAnimationFrame(hiveRafId);
      hiveRafId = null;
    }
    hiveLastFrameTs = 0;
  }

  function syncHiveLoopState() {
    if (isHiveAnimating() && !hiveMinimized && !isAppHiddenOrPaused()) {
      if (hiveRafId === null) {
        hiveLastFrameTs = 0;
        hiveRafId = requestAnimationFrame(hiveFrame);
      }
    } else {
      stopHiveLoop();
    }
  }

  function syncHiveVisibility() {
    var popup = getEl('hivePopup');
    var edgeTab = getEl('hiveEdgeTab');
    var showOverlay = (hivePhase !== 'idle') || hasReturningBees();
    if (popup) popup.classList.toggle('show', showOverlay && !hiveMinimized);
    if (edgeTab) edgeTab.classList.toggle('show', (hiveActive || hivePhase === 'resting-hive') && hiveMinimized);
  }

  function finalizeHiveIdle() {
    clearIdleGraceTimer();
    clearCloseAfterRestTimer();
    clearLifecycleTimer();
    clearHomeExitTimer();
    clearAllWorkerSpawnTimers();

    hiveActive = false;
    hiveKeepOpen = false;
    hiveMinimized = false;
    hivePhase = 'idle';
    hiveMode = 'idle';
    hiveCount = 0;
    hiveProject = '';
    hiveTokensLabel = '';
    hivePendingAgents = [];
    hiveLastPayload = null;

    setHiveBeesPresent(false);

    if (typeof window.closeHiveInfoModal === 'function') {
      window.closeHiveInfoModal();
    }
    updateContextAlertUi(null);
    clearAllBees();
    syncHiveVisibility();
    stopHiveLoop();
  }

  function beginReturnBeesToRest() {
    clearLifecycleTimer();
    clearAllWorkerSpawnTimers();

    // All flowers fade out as bees head back inside the Colmena
    syncActiveNests({}, false);

    if (hiveMinimized) {
      var minKeys = Object.keys(hiveBeesMap);
      for (var m = 0; m < minKeys.length; m++) {
        var mb = hiveBeesMap[minKeys[m]];
        if (!mb) continue;
        clearBeeRecoverTimer(mb);
        if (mb.el && mb.el.parentNode) {
          mb.el.parentNode.removeChild(mb.el);
        }
      }
      hiveBeesMap = {};
      hiveBeeOrder = [];
      enterRestingHive();
      return;
    }

    if (hivePhase === 'spawning-hive' || hiveBeeOrder.length === 0 || !homeHive) {
      enterRestingHive();
      return;
    }

    // Send every worker back to the golden Colmena first; Queen waits on screen!
    var workerCount = 0;
    for (var i = 0; i < hiveBeeOrder.length; i++) {
      var b = hiveBeesMap[hiveBeeOrder[i]];
      if (!b) continue;
      if (!b.isQueen) {
        startBeeReturnToHive(b);
        workerCount++;
      } else {
        // Ensure Queen stays active & visible hovering near Colmena until workers enter
        cancelBeeReturn(b);
      }
    }

    hivePhase = 'draining';
    if (workerCount === 0) {
      startQueenReturn();
      return;
    }

    syncHiveVisibility();
    syncHiveLoopState();
  }

  function clearHiveToIdle() {
    clearIdleGraceTimer();
    clearLifecycleTimer();
    clearAllWorkerSpawnTimers();

    if (hiveMinimized || hivePhase === 'idle') {
      finalizeHiveIdle();
      return;
    }

    if (hivePhase === 'closing-hive') {
      return;
    }

    if (hiveKeepOpen) {
      beginReturnBeesToRest();
      return;
    }

    hiveActive = false;
    hiveMode = 'idle';
    hiveCount = 0;
    hivePendingAgents = [];

    if (hivePhase === 'resting-hive') {
      scheduleCloseAfterRest();
      return;
    }

    beginReturnBeesToRest();
  }

  var hiveResizeRafId = null;
  function onHiveResize() {
    invalidateViewportBounds();
    if (hiveResizeRafId !== null) return;
    hiveResizeRafId = requestAnimationFrame(function () {
      hiveResizeRafId = null;
      invalidateViewportBounds();
      if (!isHiveAnimating() || hiveMinimized) return;
      var bounds = getViewportBounds();
      var floorY = bounds.maxY - 6;
      for (var i = 0; i < hiveBeeOrder.length; i++) {
        var bee = hiveBeesMap[hiveBeeOrder[i]];
        if (!bee || bee.returning) continue;
        bee.x = clamp(bee.x, bounds.minX, bounds.maxX);
        if (bee.isError && bee.fallen) {
          bee.y = floorY;
          bee.fallenRendered = true;
          applyBeeTransform(bee, bee.x, bee.y, bee.facing, 0, true);
          continue;
        }
        bee.y = clamp(bee.y, bounds.minY, bounds.maxY);
        bee.tx = clamp(bee.tx, bounds.minX, bounds.maxX);
        bee.ty = clamp(bee.ty, bounds.minY, bounds.maxY);
        if (isRoamingBee(bee) && bee.roamInit) {
          bee.roamX = clamp(bee.roamX, bounds.minX, bounds.maxX);
          bee.roamY = clamp(bee.roamY, bounds.minY, bounds.maxY);
        }
        applyBeeTransform(bee, bee.x, bee.y, bee.facing, bee.tilt, bee.isError);
      }
    });
  }

  function bindHiveHandlers() {
    if (hiveHandlersBound) return;
    hiveHandlersBound = true;

    paintEdgeTabBee();
    document.addEventListener('visibilitychange', syncHiveLoopState);
    window.addEventListener('resize', onHiveResize);
  }

  function applyHivePayload(data) {
    bindHiveHandlers();

    if (data && data.config) {
      updateHiveConfig(data.config);
    }

    var offline = !hiveDemoLock && isPcOffline();
    var hasActiveAgents =
      !!(data && data.active === true && Array.isArray(data.agents) && data.agents.length > 0);
    var keepOpen = !!(data && data.keepHiveOpen === true);
    if (offline) {
      hasActiveAgents = false;
      keepOpen = false;
    }

    hiveKeepOpen = keepOpen;

    if (!offline) {
      updateContextAlertUi(data ? data.tokens : null);
    } else {
      updateContextAlertUi(null);
    }

    if (hiveConfig.quotaAlertEnabled && data && data.quota && !offline) {
      checkAntigravityQuotaAlert(data.quota);
    }

    if (hasActiveAgents) {
      clearIdleGraceTimer();
      clearCloseAfterRestTimer();
      clearHomeExitTimer();

      if (!hiveActive && hivePhase === 'idle') {
        hiveMinimized = false;
      }

      var wasPhase = hivePhase;
      hiveActive = true;
      hiveLastPayload = data;

      var agents = data.agents;
      hiveCount = agents.length;
      hiveProject = (data && typeof data.project === 'string') ? data.project.trim() : '';
      hiveTokensLabel = (data && data.tokens && typeof data.tokens.label === 'string')
        ? data.tokens.label.trim()
        : '';
      hiveMode = (data.mode === 'queen' || data.mode === 'swarm')
        ? data.mode
        : (hiveCount === 1 ? 'queen' : 'swarm');

      var normPending = [];
      for (var i = 0; i < agents.length; i++) {
        var na = normalizeAgent(agents[i], i);
        if (na) normPending.push(na);
      }
      hivePendingAgents = normPending;

      updateEdgeLabel();
      var infoModal = getEl('hiveInfoModal');
      if (infoModal && infoModal.classList.contains('open')) {
        renderHiveInfoModal();
      }

      if (wasPhase === 'idle' || !homeHive) {
        startSessionSpawning();
        return;
      }

      // Resume-during-exit or resting safety!
      if (wasPhase === 'draining' || wasPhase === 'queen-returning' || wasPhase === 'resting-hive' || wasPhase === 'closing-hive') {
        ensureHomeHiveVisible();
        var existingQueen = findQueenBee();
        if (existingQueen) {
          cancelBeeReturn(existingQueen);
          hivePhase = 'active';
          syncPendingAgentsNow(hivePendingAgents, true);
        } else {
          // Queen already entered the Colmena: emerge Queen first again!
          advanceToQueenEmerging();
        }
        syncHiveVisibility();
        syncHiveLoopState();
        return;
      }

      if (wasPhase === 'spawning-hive') {
        syncHiveVisibility();
        syncHiveLoopState();
        return;
      }

      if (wasPhase === 'queen-emerging') {
        var q = findQueenBee();
        if (q) {
          var qa = pickQueenAgent(hivePendingAgents);
          updateBeeEntry(q, qa, getViewportBounds());
        }
        syncHiveVisibility();
        syncHiveLoopState();
        return;
      }

      // Already 'active'
      syncPendingAgentsNow(hivePendingAgents, true);
      syncHiveVisibility();
      syncHiveLoopState();
      return;
    }

    if (keepOpen) {
      clearIdleGraceTimer();
      clearCloseAfterRestTimer();
      clearHomeExitTimer();

      if (!hiveActive && hivePhase === 'idle') {
        hiveMinimized = false;
      }

      var prevPhase = hivePhase;
      hiveActive = true;
      hiveLastPayload = data;
      hiveCount = 0;
      hiveProject = (data && typeof data.project === 'string') ? data.project.trim() : hiveProject;
      hiveTokensLabel = (data && data.tokens && typeof data.tokens.label === 'string')
        ? data.tokens.label.trim()
        : hiveTokensLabel;
      hiveMode = 'idle';
      hivePendingAgents = [];

      updateEdgeLabel();
      var infoModalKeep = getEl('hiveInfoModal');
      if (infoModalKeep && infoModalKeep.classList.contains('open')) {
        renderHiveInfoModal();
      }

      if (prevPhase === 'idle' || !homeHive || prevPhase === 'closing-hive') {
        ensureHomeHiveVisible();
        hivePhase = 'resting-hive';
        syncActiveNests({}, false);
        syncHiveVisibility();
        stopHiveLoop();
        return;
      }

      if (prevPhase === 'spawning-hive' || prevPhase === 'queen-emerging' || prevPhase === 'active') {
        beginReturnBeesToRest();
        return;
      }

      // Already draining, queen-returning, or resting-hive: keep going until resting in place
      syncHiveVisibility();
      syncHiveLoopState();
      return;
    }

    // No active agents and keepHiveOpen is false: two-stage idle grace
    if (hivePhase === 'idle') {
      finalizeHiveIdle();
      return;
    }

    if (hivePhase === 'closing-hive') {
      return;
    }

    if (hivePhase === 'resting-hive') {
      hiveActive = false;
      scheduleCloseAfterRest();
      syncHiveVisibility();
      return;
    }

    if (hivePhase === 'draining' || hivePhase === 'queen-returning') {
      hiveActive = false;
      syncHiveVisibility();
      syncHiveLoopState();
      return;
    }

    // Stage 1: wait HIVE_BEES_REST_MS (3500 ms) before returning bees to Colmena
    if (hiveActive && hiveIdleGraceTimer === null) {
      hiveIdleGraceTimer = setTimeout(clearHiveToIdle, HIVE_BEES_REST_MS);
    }
  }

  window.updateHiveFromStats = function (data) {
    if (hiveDemoLock) return;
    applyHivePayload(data);
  };

  window.openHiveInfoModal = function () {
    bindHiveHandlers();
    var modal = getEl('hiveInfoModal');
    if (!modal) return;
    var cv = getEl('hiveInfoCanvas');
    if (cv) drawHomeHiveCanvas(cv);
    renderHiveInfoModal();
    modal.classList.add('open');
  };

  window.closeHiveInfoModal = function () {
    var modal = getEl('hiveInfoModal');
    if (modal) modal.classList.remove('open');
  };

  window.minimizeHivePopup = function () {
    bindHiveHandlers();
    window.closeHiveInfoModal();
    if (!hiveActive && hivePhase !== 'resting-hive') {
      clearHiveToIdle();
      return;
    }
    hiveMinimized = true;
    syncHiveVisibility();
    stopHiveLoop();
  };

  window.openHivePopup = function () {
    bindHiveHandlers();
    if (!hiveActive && hivePhase !== 'resting-hive') return;
    hiveMinimized = false;
    syncHiveVisibility();
    syncHiveLoopState();
  };

  window.previewHiveDemo = function (mode) {
    bindHiveHandlers();
    if (mode === 'off' || mode === null || mode === undefined || mode === '') {
      hiveDemoLock = false;
      hiveKeepOpen = false;
      clearHiveToIdle();
      return Promise.resolve(false);
    }

    var safeMode = (mode === 'swarm' || mode === 'states' || mode === 'flowers') ? mode : 'queen';
    hiveDemoLock = true;
    var path = '/api/agents?demo=' + encodeURIComponent(safeMode);
    var reqPromise = (typeof apiFetch === 'function')
      ? apiFetch(path, { cache: 'no-store' })
      : fetch(path, { cache: 'no-store' });

    return reqPromise
      .then(function (res) {
        if (!res || !res.ok) throw new Error('HTTP ' + (res ? res.status : 'error'));
        return res.json();
      })
      .then(function (json) {
        if (!hiveDemoLock) return false;
        applyHivePayload(json);
        return true;
      })
      .catch(function () {
        hiveDemoLock = false;
        return false;
      });
  };

  window.syncHiveLoopState = syncHiveLoopState;

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', bindHiveHandlers);
  } else {
    bindHiveHandlers();
  }
})();
