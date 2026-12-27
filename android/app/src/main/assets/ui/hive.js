(function () {
  'use strict';

  var BEE_W = 22;
  var BEE_H = 18;
  var HUE_MAP = { coordinator: 46 };
  var HIVE_WORKER_HUES = [12, 150, 262, 330, 196, 228, 96, 28, 290, 175, 350, 60];

  var NEST_W = 20;
  var NEST_H = 22;

  var HIVE_NEST_SPECS = {
    design:    { label: 'Diseño UI',    hue: 328 },
    backend:   { label: 'Backend',      hue: 212 },
    frontend:  { label: 'Lógica UI',    hue: 152 },
    android:   { label: 'Android',      hue: 104 },
    research:  { label: 'Investigando', hue: 196 },
    building:  { label: 'Compilando',   hue: 28 },
    verifying: { label: 'Verificando',  hue: 268 },
    docs:      { label: 'Docs / Git',   hue: 175 },
    planning:  { label: 'Planificando', hue: 44 }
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
    thinking: 'planning',
    coordinating: 'center',
    center: 'center'
  };

  var HIVE_IDLE_GRACE_MS = 500;
  var HIVE_EXIT_WING_MS = 95;
  var HIVE_EXIT_SPEED_X = 125;
  var HIVE_EXIT_SPEED_Y = -18;
  var HIVE_NEST_REMOVE_MS = 440;
  var HIVE_MAX_INACTIVE_NESTS = 2;
  var HIVE_WING_MS = 110;
  var HIVE_TAP_MAX_MS = 380;
  var HIVE_TAP_MAX_DIST = 36;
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
  var activeNestsMap = {};

  var hiveActive = false;
  var hiveMinimized = false;
  var hiveIdleGraceTimer = null;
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

  var hiveHandlersBound = false;
  var hiveLastTapTs = 0;
  var hiveLastTapX = 0;
  var hiveLastTapY = 0;
  var hiveLastTouchMinTs = 0;

  function getEl(id) {
    return document.getElementById(id);
  }

  function getZoneForAction(action) {
    if (action) {
      if (Object.prototype.hasOwnProperty.call(HIVE_ACTION_ZONE_MAP, action)) {
        return HIVE_ACTION_ZONE_MAP[action];
      }
      if (Object.prototype.hasOwnProperty.call(HIVE_NEST_SPECS, action)) {
        return action;
      }
    }
    return 'planning';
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

      if (isEdge) {
        ctx.fillStyle = edgeCol;
      } else {
        ctx.fillStyle = fillCol;
      }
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

  function renderBeeOffscreen(seedName, isQueen, frame) {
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

    // Back wing behind body
    if (frame === 0) {
      drawWingBlob(c, 13, 1, true);
    } else {
      drawWingBlob(c, 13, 4, true);
    }

    // Pixel outline around the elliptical body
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

    // Stinger at (19,10) and (20,10)
    c.fillStyle = pal.ol;
    c.fillRect(19, 10, 1, 1);
    c.fillStyle = pal.skd;
    c.fillRect(20, 10, 1, 1);

    // 3D directional shaded elliptical body with curved stripes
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

    // Cute eye: (6,9) white, (7,9)/(6,10)/(7,10) dark
    c.fillStyle = '#FFFFFF';
    c.fillRect(6, 9, 1, 1);
    c.fillStyle = '#181214';
    c.fillRect(7, 9, 1, 1);
    c.fillRect(6, 10, 1, 1);
    c.fillRect(7, 10, 1, 1);

    // Rosy cheek: (5,11) & (4,11)
    c.fillStyle = '#F48FA5';
    c.fillRect(4, 11, 2, 1);

    // Front flapping wing (overlaps upper ridge for crisp flap)
    if (frame === 0) {
      drawWingBlob(c, 10, 1, false);
    } else {
      drawWingBlob(c, 10, 4, false);
    }

    if (isQueen) {
      // Golden pixel crown with ruby center pixel (7,5) = '#E4566A'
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
      // Dark pixel antennae for workers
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

  function drawPixelBee(cv, colorKey, isQueen, frame) {
    if (!cv) return;
    var f = frame ? 1 : 0;
    var resolvedKey = isQueen ? 'coordinator' : String(colorKey || '');
    var key = resolvedKey + '|' + (isQueen ? 'Q' : 'W') + '|' + f;
    var sprite = beeSpriteCache[key];
    if (!sprite) {
      sprite = renderBeeOffscreen(resolvedKey, isQueen, f);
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

  function renderNestOffscreen(zoneKey, isBusy) {
    var spec = HIVE_NEST_SPECS[zoneKey] || HIVE_NEST_SPECS.planning;
    var cv = document.createElement('canvas');
    cv.width = NEST_W;
    cv.height = NEST_H;
    var c = cv.getContext('2d');
    if (!c) return cv;
    c.imageSmoothingEnabled = false;
    c.clearRect(0, 0, NEST_W, NEST_H);

    var h = spec.hue;
    var pal = {
      spec: hslToHex(h, isBusy ? 0.96 : 0.60, isBusy ? 0.88 : 0.76),
      hi:   hslToHex(h, isBusy ? 0.88 : 0.52, isBusy ? 0.70 : 0.58),
      mid:  hslToHex(h, isBusy ? 0.76 : 0.42, isBusy ? 0.54 : 0.44),
      sh:   hslToHex(h, isBusy ? 0.60 : 0.34, isBusy ? 0.36 : 0.29),
      ol:   hslToHex(h, isBusy ? 0.44 : 0.26, isBusy ? 0.18 : 0.15)
    };

    // Wooden stem / branch hook at top
    c.fillStyle = '#52351C';
    c.fillRect(9, 0, 2, 3);
    c.fillStyle = '#7C5430';
    c.fillRect(8, 2, 4, 2);
    c.fillStyle = '#4A2F18';
    c.fillRect(7, 3, 6, 1);

    // 4 stacked rounded skep beehive tiers
    var tiers = [
      { y: 4, h: 4, x0: 6, x1: 13 },
      { y: 8, h: 4, x0: 4, x1: 15 },
      { y: 12, h: 4, x0: 2, x1: 17 },
      { y: 16, h: 5, x0: 4, x1: 15 }
    ];

    for (var ti = 0; ti < tiers.length; ti++) {
      var tr = tiers[ti];
      for (var y = tr.y; y < tr.y + tr.h; y++) {
        var rowInset = (y === tr.y || y === tr.y + tr.h - 1) ? 1 : 0;
        var rx0 = tr.x0 + rowInset;
        var rx1 = tr.x1 - rowInset;
        for (var x = rx0; x <= rx1; x++) {
          var isEdge = (x === rx0 || x === rx1 || (ti === 0 && y === tr.y) || (ti === tiers.length - 1 && y === tr.y + tr.h - 1));
          if (isEdge) {
            c.fillStyle = pal.ol;
          } else if (y === tr.y) {
            c.fillStyle = (x < 9) ? pal.spec : pal.hi;
          } else if (y === tr.y + tr.h - 1) {
            c.fillStyle = pal.sh;
          } else if (x < 8) {
            c.fillStyle = pal.hi;
          } else if (x > 13) {
            c.fillStyle = pal.sh;
          } else {
            c.fillStyle = pal.mid;
          }
          c.fillRect(x, y, 1, 1);
        }
      }
      // Subtle seam ridge between tiers
      if (ti < tiers.length - 1) {
        c.fillStyle = pal.ol;
        c.fillRect(tr.x0 + 1, tr.y + tr.h - 1, tr.x1 - tr.x0 - 1, 1);
      }
    }

    // Dark pixel entrance arch at bottom-center
    c.fillStyle = '#151114';
    c.fillRect(8, 15, 4, 4);
    c.fillRect(9, 14, 2, 1);

    if (isBusy) {
      // Glowing warm honey inside entrance + tiny drop on rim
      c.fillStyle = '#FFE27A';
      c.fillRect(9, 16, 2, 2);
      c.fillStyle = '#F59E0B';
      c.fillRect(8, 17, 1, 2);
      c.fillRect(11, 17, 1, 2);
      c.fillRect(9, 18, 2, 1);
      // Honey drop glistening on bottom edge
      c.fillStyle = '#FFE9A6';
      c.fillRect(13, 19, 1, 1);
      c.fillStyle = '#F7CE5B';
      c.fillRect(13, 20, 1, 1);
    }

    return cv;
  }

  function drawPixelNest(cv, zoneKey, isBusy) {
    if (!cv) return;
    var key = String(zoneKey) + '|' + (isBusy ? '1' : '0');
    var sprite = nestSpriteCache[key];
    if (!sprite) {
      sprite = renderNestOffscreen(zoneKey, !!isBusy);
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

  function pickScatteredNestPosition() {
    var existingKeys = Object.keys(activeNestsMap);
    var visiblePoints = [];
    var i;
    for (i = 0; i < existingKeys.length; i++) {
      var n = activeNestsMap[existingKeys[i]];
      if (n && !n.leaving) {
        visiblePoints.push({ x: n.nx, y: n.ny });
      }
    }

    var bestX = 0.24 + Math.random() * 0.52;
    var bestY = 0.26 + Math.random() * 0.48;
    var bestScore = -1;
    var tries = 0;

    while (tries < 32) {
      tries++;
      var cx = 0.13 + Math.random() * 0.74;
      var cy = 0.20 + Math.random() * 0.62;

      // Skip top-center edge tab dock & bottom pagination dots
      if (cx > 0.32 && cx < 0.68 && cy < 0.22) continue;
      if (cx > 0.34 && cx < 0.66 && cy > 0.84) continue;

      var score;
      if (visiblePoints.length === 0) {
        // Avoid spawning the very first nest directly on center patrol or extreme corners
        var dxCenter = cx - 0.50;
        var dyCenter = cy - 0.48;
        var dCenter = Math.sqrt(dxCenter * dxCenter + dyCenter * dyCenter);
        var ringFit = 1.0 - Math.abs(dCenter - 0.28) * 2.2;
        score = ringFit + (Math.random() - 0.5) * 0.25;
      } else {
        var minDist = 999;
        for (i = 0; i < visiblePoints.length; i++) {
          var dx = cx - visiblePoints[i].x;
          var dy = cy - visiblePoints[i].y;
          var dist = Math.sqrt(dx * dx + dy * dy);
          if (dist < minDist) minDist = dist;
        }
        // Small jitter so placement feels organic and non-symmetrical
        score = minDist + (Math.random() - 0.5) * 0.12;
      }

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
    if (!zoneKey || zoneKey === 'center' || !HIVE_NEST_SPECS[zoneKey]) return null;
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
    var pos = pickScatteredNestPosition();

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
    drawPixelNest(cv, zoneKey, true);

    var lbl = document.createElement('span');
    lbl.className = 'hive-nest-label';
    lbl.textContent = spec.label;

    el.appendChild(cv);
    el.appendChild(lbl);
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

    // LRU eviction: keep at most HIVE_MAX_INACTIVE_NESTS inactive hives visible
    while (keepInactive && inactiveList.length > HIVE_MAX_INACTIVE_NESTS) {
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
    var layer = getEl('hiveNestsLayer');
    if (layer) {
      while (layer.firstChild) {
        layer.removeChild(layer.firstChild);
      }
    }
  }

  function paintEdgeTabBee() {
    var edgeCv = getEl('hiveEdgeCanvas');
    if (edgeCv) {
      drawPixelBee(edgeCv, 'coordinator', true, 0);
    }
  }

  function getViewportBounds() {
    var w = window.innerWidth || document.documentElement.clientWidth || 800;
    var h = window.innerHeight || document.documentElement.clientHeight || 360;
    var minX = HIVE_SAFE_MIN_X;
    var maxX = w - HIVE_SAFE_MAX_PAD_X;
    var minY = HIVE_SAFE_MIN_Y;
    var maxY = h - HIVE_SAFE_MAX_PAD_Y;
    if (maxX < minX) { minX = w * 0.5; maxX = w * 0.5; }
    if (maxY < minY) { minY = h * 0.5; maxY = h * 0.5; }
    return { w: w, h: h, minX: minX, maxX: maxX, minY: minY, maxY: maxY };
  }

  function applyBeeTransform(bee, renderX, renderY, facing, tiltDeg) {
    if (!bee || !bee.el) return;
    bee.el.style.transform =
      'translate3d(' + renderX.toFixed(1) + 'px,' + renderY.toFixed(1) + 'px,0) translate(-50%,-50%)';
    if (bee.spriteEl) {
      // Pixel art faces LEFT by default: scaleX(-1) faces RIGHT, scaleX(1) faces LEFT
      var sx = facing > 0 ? '-1' : '1';
      bee.spriteEl.style.transform = 'scaleX(' + sx + ') rotate(' + tiltDeg.toFixed(1) + 'deg)';
    }
  }

  function attachBeeTapHandlers(el) {
    if (!el) return;

    el.addEventListener('touchend', function (e) {
      if (!hiveActive || hiveMinimized) return;
      if (!e.changedTouches || e.changedTouches.length !== 1) return;

      var touch = e.changedTouches[0];
      var now = Date.now();
      var dx = touch.clientX - hiveLastTapX;
      var dy = touch.clientY - hiveLastTapY;
      var dist = Math.sqrt(dx * dx + dy * dy);

      if (hiveLastTapTs > 0 && (now - hiveLastTapTs) <= HIVE_TAP_MAX_MS && dist <= HIVE_TAP_MAX_DIST) {
        hiveLastTapTs = 0;
        hiveLastTouchMinTs = now;
        if (e.cancelable) e.preventDefault();
        window.minimizeHivePopup();
      } else {
        hiveLastTapTs = now;
        hiveLastTapX = touch.clientX;
        hiveLastTapY = touch.clientY;
      }
    }, { passive: false });

    el.addEventListener('dblclick', function () {
      if (!hiveActive || hiveMinimized) return;
      if (Date.now() - hiveLastTouchMinTs < 650) return;
      window.minimizeHivePopup();
    });
  }

  function createBeeEntry(agent, bounds) {
    var id = agent.id || ('bee-' + Math.random().toString(36).slice(2, 8));
    var isQueen = (agent.role === 'queen');
    var action = agent.action || 'planning';
    var name = agent.name || (isQueen ? 'Abejita Reina' : 'Obrera');
    var rawName = agent.rawName || '';
    var label = agent.label || '';
    var colorKey = getBeeColorKey(rawName, name, isQueen);

    var el = document.createElement('div');
    el.className = 'hive-bee' + (isQueen ? ' is-queen' : '');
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
    if (!label) taskEl.style.display = 'none';

    el.appendChild(spriteEl);
    el.appendChild(nameEl);
    el.appendChild(taskEl);

    attachBeeTapHandlers(el);

    var zone = getZoneForAction(action);
    var nest = (zone !== 'center') ? activeNestsMap[zone] : null;
    var seed = hashAntigravity(id + '|' + colorKey);
    var phase = (seed % 628) / 100;
    var startNx = isQueen
      ? 0.50
      : (nest ? clamp(nest.nx + nest.approachX, 0.11, 0.89) : 0.50);
    var startNy = isQueen
      ? (hiveMode === 'swarm' ? 0.38 : 0.48)
      : (nest ? nest.ny : 0.48);
    var startX = clamp(startNx * bounds.w, bounds.minX, bounds.maxX);
    var startY = clamp(startNy * bounds.h, bounds.minY, bounds.maxY);
    var initFrame = seed % 2;

    drawPixelBee(canvasEl, colorKey, isQueen, initFrame);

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
      exitVx: 0,
      exitVy: 0,
      exitDir: 0,
      phase: phase,
      facing: isQueen ? -1 : ((seed % 2 === 0) ? 1 : -1),
      tilt: 0,
      frame: initFrame,
      wingAccMs: (seed % HIVE_WING_MS),
      leaving: false
    };

    applyBeeTransform(bee, startX, startY, bee.facing, 0);
    return bee;
  }

  function updateBeeEntry(bee, agent) {
    var isQueen = (agent.role === 'queen');
    var action = agent.action || 'planning';
    var name = agent.name || (isQueen ? 'Abejita Reina' : 'Obrera');
    var rawName = agent.rawName || '';
    var label = agent.label || '';
    var needsRedraw = false;

    if (bee.isQueen !== isQueen) {
      bee.isQueen = isQueen;
      bee.role = isQueen ? 'queen' : 'worker';
      bee.el.classList.toggle('is-queen', isQueen);
      needsRedraw = true;
    }

    bee.action = action;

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
      bee.taskEl.style.display = label ? '' : 'none';
    }
    if (needsRedraw) {
      var colorKey = getBeeColorKey(bee.rawName, bee.name, bee.isQueen);
      drawPixelBee(bee.canvasEl, colorKey, bee.isQueen, bee.frame);
    }
  }

  function hasLeavingBees() {
    for (var i = 0; i < hiveBeeOrder.length; i++) {
      var b = hiveBeesMap[hiveBeeOrder[i]];
      if (b && b.leaving) return true;
    }
    return false;
  }

  function updateEdgeLabel() {
    var edgeLabelEl = getEl('hiveEdgeLabel');
    if (!edgeLabelEl) return;
    var p = (hiveProject || '').trim();
    var hasCustomProject = p.length > 0 && p.toLowerCase() !== 'antigravity';
    var tok = (hiveTokensLabel || '').trim();
    var hasTokens = tok.length > 0 && tok !== '0';
    var parts = [];
    if (hasCustomProject) {
      parts.push(p);
    }
    if (hasTokens) {
      parts.push(tok);
    }
    if (hasCustomProject || hasTokens) {
      parts.push(hiveCount === 1 ? 'Reina' : (hiveCount + ' IA'));
      edgeLabelEl.textContent = parts.join(' · ');
    } else {
      edgeLabelEl.textContent = hiveCount === 1 ? 'REINA' : (hiveCount + ' IA');
    }
  }

  function checkAntigravityQuotaAlert(quota) {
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

  function startBeeExit(bee, bounds) {
    if (!bee || bee.leaving) return;
    bee.leaving = true;
    bee.exitDir = (bee.x < bounds.w * 0.5) ? -1 : 1;
    bee.exitVx = bee.exitDir * HIVE_EXIT_SPEED_X;
    bee.exitVy = HIVE_EXIT_SPEED_Y;
    bee.facing = bee.exitDir;
    bee.tx = bee.exitDir < 0 ? -120 : (bounds.w + 120);
    bee.ty = clamp(bee.y - 45, -50, bounds.h * 0.65);
    if (bee.el) bee.el.classList.add('is-leaving');
  }

  function syncBeesInPlace(agents) {
    var layer = getEl('hiveBeesLayer');
    if (!layer) return;

    var bounds = getViewportBounds();
    var seen = {};
    var nextOrder = [];
    var busyZones = {};
    var i, a;

    // First pass: ensure active nests exist before spawning new bees
    for (i = 0; i < agents.length; i++) {
      a = agents[i];
      if (!a || typeof a !== 'object') continue;
      var bzPre = getZoneForAction(a.action);
      if (bzPre && bzPre !== 'center') {
        busyZones[bzPre] = true;
      }
    }
    syncActiveNests(busyZones, true);

    for (i = 0; i < agents.length; i++) {
      a = agents[i];
      if (!a || typeof a !== 'object') continue;
      var id = (a.id !== undefined && a.id !== null && String(a.id)) ? String(a.id) : ('bee-' + i);
      seen[id] = true;
      nextOrder.push(id);

      if (hiveBeesMap[id]) {
        var existingBee = hiveBeesMap[id];
        if (existingBee.leaving) {
          existingBee.leaving = false;
          existingBee.exitVx = 0;
          existingBee.exitVy = 0;
          existingBee.exitDir = 0;
          if (existingBee.el) existingBee.el.classList.remove('is-leaving');
        }
        updateBeeEntry(existingBee, a);
      } else {
        var agentCopy = {
          id: id,
          name: a.name,
          rawName: a.rawName,
          role: a.role,
          action: a.action,
          label: a.label,
          model: a.model
        };
        var entry = createBeeEntry(agentCopy, bounds);
        hiveBeesMap[id] = entry;
        layer.appendChild(entry.el);
      }
    }

    var existingKeys = Object.keys(hiveBeesMap);
    for (var k = 0; k < existingKeys.length; k++) {
      var key = existingKeys[k];
      if (!seen[key]) {
        var oldBee = hiveBeesMap[key];
        if (!hiveMinimized && oldBee) {
          startBeeExit(oldBee, bounds);
          nextOrder.push(key);
        } else {
          if (oldBee && oldBee.el && oldBee.el.parentNode) {
            oldBee.el.parentNode.removeChild(oldBee.el);
          }
          delete hiveBeesMap[key];
        }
      }
    }

    hiveBeeOrder = nextOrder;
  }

  function clearAllBees() {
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

  function updateTargetsAndStep(dt, dtMs) {
    if (hiveBeeOrder.length === 0) return;

    var bounds = getViewportBounds();
    var viewW = bounds.w;
    var viewH = bounds.h;
    var zoneBuckets = {};
    var activeCount = 0;
    var i, j, b, bee;

    for (i = 0; i < hiveBeeOrder.length; i++) {
      b = hiveBeesMap[hiveBeeOrder[i]];
      if (!b || b.leaving) continue;
      activeCount++;
      if (b.isQueen) continue;
      var zKey = getZoneForAction(b.action);
      if (!zoneBuckets[zKey]) zoneBuckets[zKey] = [];
      zoneBuckets[zKey].push(b.id);
    }

    // Compute desired flight targets
    for (j = 0; j < hiveBeeOrder.length; j++) {
      bee = hiveBeesMap[hiveBeeOrder[j]];
      if (!bee || bee.leaving) continue;

      var nx = 0.50;
      var ny = 0.48;
      var zone = getZoneForAction(bee.action);
      var activeNest = (zone !== 'center') ? activeNestsMap[zone] : null;

      if (hiveMode === 'queen' || (bee.isQueen && activeCount === 1)) {
        if (activeNest && !activeNest.leaving) {
          // Solo Queen flies calmly up to her active task hive and hovers near its entrance
          var qtSolo = hiveClock * 0.44 + bee.phase;
          nx = clamp(activeNest.nx + activeNest.approachX, 0.11, 0.89) + Math.sin(qtSolo) * 0.032;
          ny = activeNest.ny + Math.sin(qtSolo * 1.4) * 0.042;
        } else {
          // Coordinating: gentle regal patrol across the screen
          var t = hiveClock * 0.42 + bee.phase;
          nx = 0.50 + Math.sin(t) * 0.22;
          ny = 0.48 + Math.sin(t * 2.0) * 0.14;
        }
      } else if (bee.isQueen) {
        if (activeNest && !activeNest.leaving) {
          var qst = hiveClock * 0.46 + bee.phase;
          nx = clamp(activeNest.nx + activeNest.approachX, 0.11, 0.89) + Math.sin(qst) * 0.034;
          ny = activeNest.ny + Math.cos(qst * 1.35) * 0.042;
        } else {
          // Swarm mode: Queen glides gently near center coordinating hives
          var qt = hiveClock * 0.42 + bee.phase;
          nx = 0.50 + Math.sin(qt) * 0.11;
          ny = 0.44 + Math.cos(qt * 1.45) * 0.07;
        }
      } else {
        // Swarm mode: workers fly calmly to their task's scattered hive entrance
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
        if (!bA || bA.leaving) continue;
        for (j = i + 1; j < count; j++) {
          var bB = hiveBeesMap[hiveBeeOrder[j]];
          if (!bB || bB.leaving) continue;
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

      var prevX = bee.x;
      var prevY = bee.y;

      if (bee.leaving) {
        bee.x = prevX + bee.exitVx * dt;
        bee.y = prevY + bee.exitVy * dt;
      } else {
        var speed = (hiveMode === 'queen' || activeCount === 1)
          ? 0.90
          : (bee.isQueen ? 1.00 : 1.20);
        var lerpK = 1 - Math.exp(-dt * speed);
        bee.x = prevX + (bee.tx - prevX) * lerpK;
        bee.y = prevY + (bee.ty - prevY) * lerpK;
      }

      var stepX = bee.x - prevX;
      var stepY = bee.y - prevY;
      bee.vx = stepX;
      bee.vy = stepY;

      if (bee.vx > 0.15) bee.facing = 1;
      else if (bee.vx < -0.15) bee.facing = -1;

      var velY = stepY / dt;
      var targetTilt = clamp(-velY * 0.08, -9, 9);
      bee.tilt = bee.tilt + (targetTilt - bee.tilt) * Math.min(1, dt * 6);

      var bobY = bee.leaving
        ? Math.sin(hiveClock * 2.8 + bee.phase) * 4.0
        : Math.sin(hiveClock * 2.6 + bee.phase) * 2.8;
      var rx = bee.leaving ? bee.x : clamp(bee.x, bounds.minX, bounds.maxX);
      var ry = bee.leaving ? (bee.y + bobY) : clamp(bee.y + bobY, bounds.minY, bounds.maxY);

      var wingMs = bee.leaving ? HIVE_EXIT_WING_MS : HIVE_WING_MS;
      bee.wingAccMs += dtMs;
      if (bee.wingAccMs >= wingMs) {
        bee.wingAccMs = bee.wingAccMs % wingMs;
        bee.frame = bee.frame ? 0 : 1;
        var drawKey = getBeeColorKey(bee.rawName, bee.name, bee.isQueen);
        drawPixelBee(bee.canvasEl, drawKey, bee.isQueen, bee.frame);
      }

      if (bee.leaving && (bee.x < -80 || bee.x > viewW + 80 || bee.y < -80)) {
        if (bee.el && bee.el.parentNode) {
          bee.el.parentNode.removeChild(bee.el);
        }
        delete hiveBeesMap[bee.id];
        continue;
      }

      applyBeeTransform(bee, rx, ry, bee.facing, bee.tilt);
      remainingOrder.push(bee.id);
    }

    hiveBeeOrder = remainingOrder;

    if (!hiveActive && hiveBeeOrder.length === 0) {
      syncActiveNests({});
      syncHiveVisibility();
      stopHiveLoop();
    }
  }

  function hiveFrame(ts) {
    hiveRafId = null;
    var exiting = hasLeavingBees();
    if ((!hiveActive && !exiting) || hiveMinimized || isAppHiddenOrPaused()) {
      if (!hiveActive && exiting && isAppHiddenOrPaused()) {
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
    hiveLastFrameTs = ts;
    if (rawMs < 8) rawMs = 8;
    else if (rawMs > 50) rawMs = 50;
    var dt = rawMs / 1000;

    hiveClock += dt;
    updateTargetsAndStep(dt, rawMs);

    if (hiveActive || hasLeavingBees()) {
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
    if ((hiveActive || hasLeavingBees()) && !hiveMinimized && !isAppHiddenOrPaused()) {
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
    var exiting = !hiveMinimized && hiveBeeOrder.length > 0 && hasLeavingBees();
    if (popup) popup.classList.toggle('show', (hiveActive || exiting) && !hiveMinimized);
    if (edgeTab) edgeTab.classList.toggle('show', hiveActive && hiveMinimized);
  }

  function finalizeHiveIdle() {
    clearIdleGraceTimer();
    hiveActive = false;
    hiveMinimized = false;
    hiveMode = 'idle';
    hiveCount = 0;
    hiveProject = '';
    hiveTokensLabel = '';

    syncHiveVisibility();
    clearAllBees();
    stopHiveLoop();
  }

  function clearHiveToIdle() {
    clearIdleGraceTimer();
    if (hiveMinimized || hiveBeeOrder.length === 0) {
      finalizeHiveIdle();
      return;
    }

    var bounds = getViewportBounds();
    var anyLeaving = false;
    for (var i = 0; i < hiveBeeOrder.length; i++) {
      var b = hiveBeesMap[hiveBeeOrder[i]];
      if (!b) continue;
      startBeeExit(b, bounds);
      anyLeaving = true;
    }

    if (!anyLeaving) {
      finalizeHiveIdle();
      return;
    }

    hiveActive = false;
    hiveMode = 'idle';
    hiveCount = 0;
    hiveProject = '';
    hiveTokensLabel = '';
    syncActiveNests({}, false);
    syncHiveVisibility();
    syncHiveLoopState();
  }

  function onHiveResize() {
    if ((!hiveActive && !hasLeavingBees()) || hiveMinimized) return;
    var bounds = getViewportBounds();
    for (var i = 0; i < hiveBeeOrder.length; i++) {
      var bee = hiveBeesMap[hiveBeeOrder[i]];
      if (!bee || bee.leaving) continue;
      bee.x = clamp(bee.x, bounds.minX, bounds.maxX);
      bee.y = clamp(bee.y, bounds.minY, bounds.maxY);
      bee.tx = clamp(bee.tx, bounds.minX, bounds.maxX);
      bee.ty = clamp(bee.ty, bounds.minY, bounds.maxY);
      applyBeeTransform(bee, bee.x, bee.y, bee.facing, bee.tilt);
    }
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

    var hasActiveAgents =
      !!(data && data.active === true && Array.isArray(data.agents) && data.agents.length > 0);
    if (!hiveDemoLock && isPcOffline()) {
      hasActiveAgents = false;
    }

    if (data && data.quota && (!(!hiveDemoLock && isPcOffline()))) {
      checkAntigravityQuotaAlert(data.quota);
    }

    if (hasActiveAgents) {
      clearIdleGraceTimer();
      if (!hiveActive) {
        hiveMinimized = false;
      }
      hiveActive = true;

      var agents = data.agents;
      hiveCount = agents.length;
      hiveProject = (data && typeof data.project === 'string') ? data.project.trim() : '';
      hiveTokensLabel = (data && data.tokens && typeof data.tokens.label === 'string')
        ? data.tokens.label.trim()
        : '';
      hiveMode = (data.mode === 'queen' || data.mode === 'swarm')
        ? data.mode
        : (hiveCount === 1 ? 'queen' : 'swarm');

      updateEdgeLabel();

      syncBeesInPlace(agents);
      syncHiveVisibility();
      syncHiveLoopState();
      return;
    }

    if (hiveActive) {
      if (hiveIdleGraceTimer === null) {
        hiveIdleGraceTimer = setTimeout(clearHiveToIdle, HIVE_IDLE_GRACE_MS);
      }
    } else {
      clearHiveToIdle();
    }
  }

  window.updateHiveFromStats = function (data) {
    if (hiveDemoLock) return;
    applyHivePayload(data);
  };

  window.minimizeHivePopup = function () {
    bindHiveHandlers();
    if (!hiveActive) {
      clearHiveToIdle();
      return;
    }
    hiveMinimized = true;
    syncHiveVisibility();
    stopHiveLoop();
  };

  window.openHivePopup = function () {
    bindHiveHandlers();
    if (!hiveActive) return;
    hiveMinimized = false;
    syncHiveVisibility();
    syncHiveLoopState();
  };

  window.previewHiveDemo = function (mode) {
    bindHiveHandlers();
    if (mode === 'off' || mode === null || mode === undefined || mode === '') {
      hiveDemoLock = false;
      clearHiveToIdle();
      return Promise.resolve(false);
    }

    var safeMode = (mode === 'swarm') ? 'swarm' : 'queen';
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
