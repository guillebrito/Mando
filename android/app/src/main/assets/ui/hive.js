(function () {
  'use strict';

  var BEE_W = 22;
  var BEE_H = 18;
  var HIVE_QUEEN_HUE = 46;
  var HIVE_WORKER_HUES = [12, 150, 262, 330, 196, 228, 96, 28, 290, 175, 350, 60];

  var NEST_W = 20;
  var NEST_H = 22;

  var HIVE_NEST_SPECS = {
    think: { id: 'hiveNest-think', x: 0.11, y: 0.24, approachX: 0.115, hue: 44 },
    read:  { id: 'hiveNest-read',  x: 0.11, y: 0.76, approachX: 0.115, hue: 198 },
    code:  { id: 'hiveNest-code',  x: 0.89, y: 0.24, approachX: -0.115, hue: 150 },
    term:  { id: 'hiveNest-term',  x: 0.89, y: 0.76, approachX: -0.115, hue: 268 }
  };

  var HIVE_NEST_KEYS = ['think', 'read', 'code', 'term'];

  var HIVE_STATIONS = {
    thinking:     { x: 0.225, y: 0.24, zone: 'think' },
    reading:      { x: 0.225, y: 0.76, zone: 'read' },
    searching:    { x: 0.225, y: 0.76, zone: 'read' },
    coding:       { x: 0.775, y: 0.24, zone: 'code' },
    terminal:     { x: 0.775, y: 0.76, zone: 'term' },
    coordinating: { x: 0.50,  y: 0.48, zone: 'center' }
  };

  var HIVE_IDLE_GRACE_MS = 1200;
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

  var hiveHandlersBound = false;
  var hiveLastTapTs = 0;
  var hiveLastTapX = 0;
  var hiveLastTapY = 0;
  var hiveLastTouchMinTs = 0;

  function getEl(id) {
    return document.getElementById(id);
  }

  function getStation(action) {
    if (action && HIVE_STATIONS[action]) {
      return HIVE_STATIONS[action];
    }
    return HIVE_STATIONS.thinking;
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

  function hashString(str) {
    var h = 0;
    var s = String(str || '');
    for (var i = 0; i < s.length; i++) {
      h = ((h << 5) - h) + s.charCodeAt(i);
      h |= 0;
    }
    return Math.abs(h);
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

  function buildBeePalette(seedName, isQueen) {
    if (isQueen) {
      return {
        spec: hslToHex(HIVE_QUEEN_HUE + 4, 0.98, 0.86),
        hi: hslToHex(HIVE_QUEEN_HUE, 0.96, 0.68),
        mid: hslToHex(HIVE_QUEEN_HUE - 4, 0.92, 0.54),
        sh: hslToHex(HIVE_QUEEN_HUE - 12, 0.88, 0.37),
        ol: hslToHex(HIVE_QUEEN_HUE - 18, 0.56, 0.16),
        skh: hslToHex(32, 0.28, 0.29),
        sk: hslToHex(30, 0.32, 0.18),
        skd: hslToHex(28, 0.38, 0.10)
      };
    }
    var hue = HIVE_WORKER_HUES[hashString(seedName) % HIVE_WORKER_HUES.length];
    return {
      spec: hslToHex(hue, 0.92, 0.84),
      hi: hslToHex(hue, 0.84, 0.68),
      mid: hslToHex(hue, 0.76, 0.54),
      sh: hslToHex(hue, 0.68, 0.36),
      ol: hslToHex(hue, 0.44, 0.15),
      skh: hslToHex(hue, 0.20, 0.28),
      sk: hslToHex(hue, 0.24, 0.18),
      skd: hslToHex(hue, 0.30, 0.10)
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

  function drawPixelBee(cv, seedName, isQueen, frame) {
    if (!cv) return;
    var f = frame ? 1 : 0;
    var key = String(seedName || '') + '|' + (isQueen ? 'Q' : 'W') + '|' + f;
    var sprite = beeSpriteCache[key];
    if (!sprite) {
      sprite = renderBeeOffscreen(seedName, isQueen, f);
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
    var spec = HIVE_NEST_SPECS[zoneKey] || HIVE_NEST_SPECS.think;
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

  function paintAllNests(busyZones) {
    for (var i = 0; i < HIVE_NEST_KEYS.length; i++) {
      var zKey = HIVE_NEST_KEYS[i];
      var spec = HIVE_NEST_SPECS[zKey];
      var el = getEl(spec.id);
      if (!el) continue;
      var busy = !!(busyZones && busyZones[zKey]);
      el.classList.toggle('is-busy', busy);
      var cv = el.querySelector('canvas');
      if (cv) {
        drawPixelNest(cv, zKey, busy);
      }
    }
  }

  function paintEdgeTabBee() {
    var edgeCv = getEl('hiveEdgeCanvas');
    if (edgeCv) {
      drawPixelBee(edgeCv, 'Abejita Reina', true, 0);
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
    var action = agent.action || 'thinking';
    var name = agent.name || (isQueen ? 'Abejita Reina' : 'Obrera');
    var label = agent.label || '';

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

    var st = getStation(action);
    var seed = hashString(id + '|' + name);
    var phase = (seed % 628) / 100;
    var startNx = isQueen ? 0.50 : st.x;
    var startNy = isQueen ? (hiveMode === 'swarm' ? 0.36 : 0.48) : st.y;
    var startX = clamp(startNx * bounds.w, bounds.minX, bounds.maxX);
    var startY = clamp(startNy * bounds.h, bounds.minY, bounds.maxY);
    var initFrame = seed % 2;

    drawPixelBee(canvasEl, name, isQueen, initFrame);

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
      label: label,
      x: startX,
      y: startY,
      vx: 0,
      vy: 0,
      tx: startX,
      ty: startY,
      phase: phase,
      facing: isQueen ? -1 : ((seed % 2 === 0) ? 1 : -1),
      tilt: 0,
      frame: initFrame,
      wingAccMs: (seed % HIVE_WING_MS)
    };

    applyBeeTransform(bee, startX, startY, bee.facing, 0);
    return bee;
  }

  function updateBeeEntry(bee, agent) {
    var isQueen = (agent.role === 'queen');
    var action = agent.action || 'thinking';
    var name = agent.name || (isQueen ? 'Abejita Reina' : 'Obrera');
    var label = agent.label || '';
    var needsRedraw = false;

    if (bee.isQueen !== isQueen) {
      bee.isQueen = isQueen;
      bee.role = isQueen ? 'queen' : 'worker';
      bee.el.classList.toggle('is-queen', isQueen);
      needsRedraw = true;
    }

    bee.action = action;

    if (bee.name !== name) {
      bee.name = name;
      bee.nameEl.textContent = name;
      needsRedraw = true;
    }
    if (bee.label !== label) {
      bee.label = label;
      bee.taskEl.textContent = label;
      bee.taskEl.style.display = label ? '' : 'none';
    }
    if (needsRedraw) {
      drawPixelBee(bee.canvasEl, bee.name, bee.isQueen, bee.frame);
    }
  }

  function syncBeesInPlace(agents) {
    var layer = getEl('hiveBeesLayer');
    if (!layer) return;

    var bounds = getViewportBounds();
    var seen = {};
    var nextOrder = [];

    for (var i = 0; i < agents.length; i++) {
      var a = agents[i];
      if (!a || typeof a !== 'object') continue;
      var id = (a.id !== undefined && a.id !== null && String(a.id)) ? String(a.id) : ('bee-' + i);
      seen[id] = true;
      nextOrder.push(id);

      if (hiveBeesMap[id]) {
        updateBeeEntry(hiveBeesMap[id], a);
      } else {
        var agentCopy = {
          id: id,
          name: a.name,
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
        if (oldBee && oldBee.el && oldBee.el.parentNode) {
          oldBee.el.parentNode.removeChild(oldBee.el);
        }
        delete hiveBeesMap[key];
      }
    }

    hiveBeeOrder = nextOrder;

    var busyZones = {};
    for (var bi = 0; bi < hiveBeeOrder.length; bi++) {
      var bItem = hiveBeesMap[hiveBeeOrder[bi]];
      if (!bItem) continue;
      var bz = getStation(bItem.action).zone;
      if (bz && bz !== 'center') {
        busyZones[bz] = true;
      }
    }
    paintAllNests(busyZones);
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
    paintAllNests({});
  }

  function updateTargetsAndStep(dt, dtMs) {
    if (hiveBeeOrder.length === 0) return;

    var bounds = getViewportBounds();
    var viewW = bounds.w;
    var viewH = bounds.h;
    var zoneBuckets = {};
    var i, j, b, bee;

    for (i = 0; i < hiveBeeOrder.length; i++) {
      b = hiveBeesMap[hiveBeeOrder[i]];
      if (!b || b.isQueen) continue;
      var zKey = getStation(b.action).zone;
      if (!zoneBuckets[zKey]) zoneBuckets[zKey] = [];
      zoneBuckets[zKey].push(b.id);
    }

    // Compute desired flight targets
    for (j = 0; j < hiveBeeOrder.length; j++) {
      bee = hiveBeesMap[hiveBeeOrder[j]];
      if (!bee) continue;

      var nx = 0.50;
      var ny = 0.48;
      var st = getStation(bee.action);

      if (hiveMode === 'queen' || (bee.isQueen && hiveBeeOrder.length === 1)) {
        if (st.zone !== 'center' && HIVE_NEST_SPECS[st.zone]) {
          // Solo Queen flies directly up to her active task hive and hovers near its entrance
          var qNest = HIVE_NEST_SPECS[st.zone];
          var qtSolo = hiveClock * 0.85 + bee.phase;
          nx = qNest.x + qNest.approachX + Math.sin(qtSolo) * 0.038;
          ny = qNest.y + Math.sin(qtSolo * 1.6) * 0.05;
        } else {
          // Coordinating: regal patrol between the 4 hives
          var t = hiveClock * 0.56 + bee.phase;
          nx = 0.50 + Math.sin(t) * 0.24;
          ny = 0.48 + Math.sin(t * 2.0) * 0.16;
        }
      } else if (bee.isQueen) {
        if (st.zone !== 'center' && HIVE_NEST_SPECS[st.zone]) {
          var qSwNest = HIVE_NEST_SPECS[st.zone];
          var qst = hiveClock * 0.78 + bee.phase;
          nx = qSwNest.x + qSwNest.approachX + Math.sin(qst) * 0.04;
          ny = qSwNest.y + Math.cos(qst * 1.45) * 0.05;
        } else {
          // Swarm mode: Queen glides gently near center / upper-center coordinating hives
          var qt = hiveClock * 0.58 + bee.phase;
          nx = 0.50 + Math.sin(qt) * 0.12;
          ny = 0.44 + Math.cos(qt * 1.55) * 0.08;
        }
      } else {
        // Swarm mode: workers fly directly to their task's hive entrance
        var bucket = zoneBuckets[st.zone] || [bee.id];
        var slotIdx = bucket.indexOf(bee.id);
        if (slotIdx < 0) slotIdx = 0;
        var total = bucket.length;

        var offsetX = 0;
        var offsetY = 0;
        if (total > 1) {
          var angle = (slotIdx / total) * Math.PI * 2 + 0.45;
          var spreadX = total === 2 ? 0.045 : 0.07;
          var spreadY = total === 2 ? 0.075 : 0.095;
          offsetX = Math.cos(angle) * spreadX;
          offsetY = Math.sin(angle) * spreadY;
        }

        var driftT = hiveClock * (0.85 + (slotIdx % 3) * 0.12) + bee.phase;
        if (st.zone !== 'center' && HIVE_NEST_SPECS[st.zone]) {
          var wNest = HIVE_NEST_SPECS[st.zone];
          nx = wNest.x + wNest.approachX + offsetX + Math.sin(driftT) * 0.032;
          ny = wNest.y + offsetY + Math.cos(driftT * 1.35) * 0.04;
        } else {
          nx = st.x + offsetX + Math.sin(driftT) * 0.05;
          ny = st.y + offsetY + Math.cos(driftT * 1.28) * 0.045;
        }
      }

      bee.tx = clamp(nx * viewW, bounds.minX, bounds.maxX);
      bee.ty = clamp(ny * viewH, bounds.minY, bounds.maxY);
    }

    // Subtle separation pass so bee labels don't overlap in swarm mode
    var count = hiveBeeOrder.length;
    if (count > 1) {
      var minSepX = 128;
      var minSepY = 78;
      for (i = 0; i < count; i++) {
        var bA = hiveBeesMap[hiveBeeOrder[i]];
        if (!bA) continue;
        for (j = i + 1; j < count; j++) {
          var bB = hiveBeesMap[hiveBeeOrder[j]];
          if (!bB) continue;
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
    for (i = 0; i < count; i++) {
      bee = hiveBeesMap[hiveBeeOrder[i]];
      if (!bee) continue;

      var prevX = bee.x;
      var prevY = bee.y;
      var speed = (hiveMode === 'queen' || count === 1) ? 1.8 : (bee.isQueen ? 2.0 : 2.5);
      var lerpK = 1 - Math.exp(-dt * speed);

      bee.x = prevX + (bee.tx - prevX) * lerpK;
      bee.y = prevY + (bee.ty - prevY) * lerpK;

      var stepX = bee.x - prevX;
      var stepY = bee.y - prevY;
      bee.vx = stepX;
      bee.vy = stepY;

      if (bee.vx > 0.15) bee.facing = 1;
      else if (bee.vx < -0.15) bee.facing = -1;

      var velY = stepY / dt;
      var targetTilt = clamp(-velY * 0.08, -9, 9);
      bee.tilt = bee.tilt + (targetTilt - bee.tilt) * Math.min(1, dt * 7);

      var bobY = Math.sin(hiveClock * 3.8 + bee.phase) * 3.4;
      var rx = clamp(bee.x, bounds.minX, bounds.maxX);
      var ry = clamp(bee.y + bobY, bounds.minY, bounds.maxY);

      bee.wingAccMs += dtMs;
      if (bee.wingAccMs >= HIVE_WING_MS) {
        bee.wingAccMs = bee.wingAccMs % HIVE_WING_MS;
        bee.frame = bee.frame ? 0 : 1;
        drawPixelBee(bee.canvasEl, bee.name, bee.isQueen, bee.frame);
      }

      applyBeeTransform(bee, rx, ry, bee.facing, bee.tilt);
    }
  }

  function hiveFrame(ts) {
    hiveRafId = null;
    if (!hiveActive || hiveMinimized || isAppHiddenOrPaused()) {
      hiveLastFrameTs = 0;
      return;
    }
    if (!hiveDemoLock && isPcOffline()) {
      if (hiveIdleGraceTimer === null) {
        hiveIdleGraceTimer = setTimeout(clearHiveToIdle, HIVE_IDLE_GRACE_MS);
      }
      hiveLastFrameTs = 0;
      return;
    }

    if (!hiveLastFrameTs) hiveLastFrameTs = ts;
    var rawMs = ts - hiveLastFrameTs;
    hiveLastFrameTs = ts;
    if (rawMs < 8) rawMs = 8;
    else if (rawMs > 50) rawMs = 50;
    var dt = rawMs / 1000;

    hiveClock += dt;
    updateTargetsAndStep(dt, rawMs);

    hiveRafId = requestAnimationFrame(hiveFrame);
  }

  function stopHiveLoop() {
    if (hiveRafId !== null) {
      cancelAnimationFrame(hiveRafId);
      hiveRafId = null;
    }
    hiveLastFrameTs = 0;
  }

  function syncHiveLoopState() {
    if (hiveActive && !hiveMinimized && !isAppHiddenOrPaused()) {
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
    if (popup) popup.classList.toggle('show', hiveActive && !hiveMinimized);
    if (edgeTab) edgeTab.classList.toggle('show', hiveActive && hiveMinimized);
  }

  function clearHiveToIdle() {
    clearIdleGraceTimer();
    hiveActive = false;
    hiveMinimized = false;
    hiveMode = 'idle';
    hiveCount = 0;

    syncHiveVisibility();
    clearAllBees();
    stopHiveLoop();
  }

  function onHiveResize() {
    if (!hiveActive || hiveMinimized) return;
    var bounds = getViewportBounds();
    for (var i = 0; i < hiveBeeOrder.length; i++) {
      var bee = hiveBeesMap[hiveBeeOrder[i]];
      if (!bee) continue;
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
    paintAllNests({});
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

    if (hasActiveAgents) {
      clearIdleGraceTimer();
      if (!hiveActive) {
        hiveMinimized = false;
      }
      hiveActive = true;

      var agents = data.agents;
      hiveCount = agents.length;
      hiveMode = (data.mode === 'queen' || data.mode === 'swarm')
        ? data.mode
        : (hiveCount === 1 ? 'queen' : 'swarm');

      var edgeLabelEl = getEl('hiveEdgeLabel');
      if (edgeLabelEl) edgeLabelEl.textContent = hiveCount === 1 ? 'REINA' : (hiveCount + ' IA');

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
