(function () {
  'use strict';

  var HASH_PREFIX = '#mando_q=';
  var STORAGE_KEY = 'mando_pending_gemini_q';
  var PENDING_TTL_MS = 45000;
  var lastSubmittedQuery = '';
  var lastSubmittedAt = 0;
  var activeTimer = null;
  var activeObserver = null;
  var activeObserverThrottle = null;
  var activeSubmitDelayTimer = null;
  var activeSendTimer = null;
  var domReadyBound = false;

  function safeDecode(raw) {
    try {
      return decodeURIComponent(String(raw || '').replace(/\+/g, ' ')).trim();
    } catch (e) {
      return String(raw || '').trim();
    }
  }

  function readQueryFromLocation() {
    var h = window.location.hash || '';
    if (h.indexOf(HASH_PREFIX) === 0) {
      var fromHash = safeDecode(h.slice(HASH_PREFIX.length));
      try {
        history.replaceState(null, '', window.location.pathname + window.location.search);
      } catch (e) {}
      if (fromHash) return fromHash;
    }
    var search = window.location.search || '';
    if (search.indexOf('mando_q=') !== -1) {
      try {
        var params = new URLSearchParams(search);
        var fromSearch = String(params.get('mando_q') || '').trim();
        if (fromSearch) {
          params.delete('mando_q');
          var rest = params.toString();
          history.replaceState(null, '', window.location.pathname + (rest ? '?' + rest : '') + (window.location.hash || ''));
          return fromSearch;
        }
      } catch (e) {}
    }
    return '';
  }

  function savePendingQuery(q) {
    if (!q) return;
    try {
      sessionStorage.setItem(STORAGE_KEY, JSON.stringify({ q: q, ts: Date.now() }));
    } catch (e) {}
  }

  function loadPendingQuery() {
    try {
      var raw = sessionStorage.getItem(STORAGE_KEY);
      if (!raw) return '';
      var obj = JSON.parse(raw);
      if (!obj || typeof obj.q !== 'string' || !obj.q.trim()) {
        sessionStorage.removeItem(STORAGE_KEY);
        return '';
      }
      if (Date.now() - Number(obj.ts || 0) > PENDING_TTL_MS) {
        sessionStorage.removeItem(STORAGE_KEY);
        return '';
      }
      return obj.q.trim();
    } catch (e) {
      return '';
    }
  }

  function clearPendingQuery() {
    try {
      sessionStorage.removeItem(STORAGE_KEY);
    } catch (e) {}
  }

  function isVisible(el) {
    if (!el || typeof el.getBoundingClientRect !== 'function') return false;
    var r = el.getBoundingClientRect();
    if (r.width <= 0 || r.height <= 0) return false;
    try {
      var cs = window.getComputedStyle(el);
      if (cs && (cs.visibility === 'hidden' || cs.display === 'none')) return false;
    } catch (e) {}
    return true;
  }

  function findPromptEditor() {
    var selectors = [
      'rich-textarea .ql-editor[contenteditable="true"]',
      '.ql-editor[contenteditable="true"]',
      'div[contenteditable="true"][role="textbox"]',
      'div[contenteditable="true"][aria-label]',
      'textarea[aria-label]'
    ];
    for (var i = 0; i < selectors.length; i++) {
      var list = document.querySelectorAll(selectors[i]);
      for (var j = 0; j < list.length; j++) {
        if (isVisible(list[j])) return list[j];
      }
    }
    return null;
  }

  function isButtonEnabled(btn) {
    if (!btn) return false;
    if (btn.disabled) return false;
    if (btn.getAttribute('aria-disabled') === 'true') return false;
    return isVisible(btn);
  }

  function isExcludedSendLabel(btn) {
    var label = String((btn && btn.getAttribute && btn.getAttribute('aria-label')) || '').toLowerCase();
    if (!label) return false;
    return label.indexOf('stop') !== -1
      || label.indexOf('detener') !== -1
      || label.indexOf('cancel') !== -1
      || label.indexOf('edit') !== -1
      || label.indexOf('editar') !== -1
      || label.indexOf('copy') !== -1
      || label.indexOf('copiar') !== -1;
  }

  function findSendButton() {
    var strictSelectors = [
      'button.send-button',
      'button[data-test-id="send-button"]',
      'button[aria-label*="Enviar"]',
      'button[aria-label*="Send"]',
      'button[aria-label*="Submit"]',
      'button.submit'
    ];
    for (var i = 0; i < strictSelectors.length; i++) {
      var list = document.querySelectorAll(strictSelectors[i]);
      for (var j = 0; j < list.length; j++) {
        if (isButtonEnabled(list[j]) && !isExcludedSendLabel(list[j])) return list[j];
      }
    }
    var icons = document.querySelectorAll('mat-icon[fonticon="send"], mat-icon[data-mat-icon-name="send"]');
    for (var k = 0; k < icons.length; k++) {
      var parentBtn = icons[k].closest('button');
      if (isButtonEnabled(parentBtn) && !isExcludedSendLabel(parentBtn)) return parentBtn;
    }
    var fallbackSelectors = [
      'button[aria-label*="mensaje"]',
      'button[aria-label*="message"]',
      'button[aria-label*="prompt"]'
    ];
    for (var f = 0; f < fallbackSelectors.length; f++) {
      var flist = document.querySelectorAll(fallbackSelectors[f]);
      for (var m = 0; m < flist.length; m++) {
        if (isButtonEnabled(flist[m]) && !isExcludedSendLabel(flist[m])) return flist[m];
      }
    }
    return null;
  }

  function stopWaiters() {
    if (activeTimer) {
      clearInterval(activeTimer);
      activeTimer = null;
    }
    if (activeObserverThrottle) {
      clearTimeout(activeObserverThrottle);
      activeObserverThrottle = null;
    }
    if (activeSubmitDelayTimer) {
      clearTimeout(activeSubmitDelayTimer);
      activeSubmitDelayTimer = null;
    }
    if (activeSendTimer) {
      clearInterval(activeSendTimer);
      activeSendTimer = null;
    }
    if (activeObserver) {
      try { activeObserver.disconnect(); } catch (e) {}
      activeObserver = null;
    }
  }

  function insertTextIntoEditor(editor, text) {
    try { editor.click(); } catch (e) {}
    editor.focus();
    if (editor.tagName && editor.tagName.toLowerCase() === 'textarea') {
      var setter = Object.getOwnPropertyDescriptor(window.HTMLTextAreaElement.prototype, 'value');
      if (setter && setter.set) setter.set.call(editor, text);
      else editor.value = text;
      editor.dispatchEvent(new Event('input', { bubbles: true }));
      editor.dispatchEvent(new Event('change', { bubbles: true }));
      return;
    }

    try {
      var sel = window.getSelection();
      var range = document.createRange();
      range.selectNodeContents(editor);
      sel.removeAllRanges();
      sel.addRange(range);
    } catch (e) {}

    var inserted = false;
    try {
      inserted = document.execCommand('insertText', false, text);
    } catch (e) {
      inserted = false;
    }

    if (!inserted || String(editor.textContent || '').trim().length === 0) {
      try { editor.classList.remove('ql-blank'); } catch (e) {}
      var p = document.createElement('p');
      p.textContent = text;
      editor.innerHTML = '';
      editor.appendChild(p);
      try {
        editor.dispatchEvent(new InputEvent('beforeinput', { bubbles: true, cancelable: true, inputType: 'insertText', data: text }));
      } catch (e) {}
      try {
        editor.dispatchEvent(new InputEvent('input', { bubbles: true, inputType: 'insertText', data: text }));
      } catch (e) {
        editor.dispatchEvent(new Event('input', { bubbles: true }));
      }
      editor.dispatchEvent(new Event('change', { bubbles: true }));
    }
  }

  function clickSendOrEnter(editor) {
    if (activeSendTimer) {
      clearInterval(activeSendTimer);
      activeSendTimer = null;
    }
    var attempts = 0;
    var maxAttempts = 30; // 30 * 150ms = 4.5s
    activeSendTimer = setInterval(function () {
      attempts++;
      var btn = findSendButton();
      if (btn) {
        clearInterval(activeSendTimer);
        activeSendTimer = null;
        btn.click();
        return;
      }
      if (attempts >= maxAttempts) {
        clearInterval(activeSendTimer);
        activeSendTimer = null;
        var targetEd = (editor && editor.isConnected) ? editor : findPromptEditor();
        if (!targetEd) return;
        try {
          targetEd.focus();
          targetEd.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', code: 'Enter', keyCode: 13, which: 13, bubbles: true, cancelable: true }));
          targetEd.dispatchEvent(new KeyboardEvent('keyup', { key: 'Enter', code: 'Enter', keyCode: 13, which: 13, bubbles: true, cancelable: true }));
        } catch (e) {}
      }
    }, 150);
  }

  function startSubmittingQuery(query) {
    if (!query) return;
    var now = Date.now();
    if (query === lastSubmittedQuery && (now - lastSubmittedAt) < 3000) return;
    lastSubmittedQuery = query;
    lastSubmittedAt = now;

    stopWaiters();
    var handled = false;
    var startedAt = now;
    var timeoutMs = 20000;

    function trySubmit() {
      if (handled) return;
      var editor = findPromptEditor();
      if (!editor) {
        if (Date.now() - startedAt > timeoutMs) {
          stopWaiters();
        }
        return;
      }
      handled = true;
      stopWaiters();
      activeSubmitDelayTimer = setTimeout(function () {
        activeSubmitDelayTimer = null;
        var liveEditor = findPromptEditor() || editor;
        clearPendingQuery();
        insertTextIntoEditor(liveEditor, query);
        clickSendOrEnter(liveEditor);
      }, 350);
    }

    function scheduleTrySubmit() {
      if (handled || activeObserverThrottle) return;
      activeObserverThrottle = setTimeout(function () {
        activeObserverThrottle = null;
        trySubmit();
      }, 80);
    }

    trySubmit();
    if (!handled) {
      var root = document.documentElement || document.body;
      if (root) {
        activeObserver = new MutationObserver(scheduleTrySubmit);
        try {
          activeObserver.observe(root, { childList: true, subtree: true });
        } catch (e) {}
      }
      activeTimer = setInterval(trySubmit, 250);
    }
  }

  function captureAndRun() {
    var fromUrl = readQueryFromLocation();
    if (fromUrl) {
      savePendingQuery(fromUrl);
    }
    var pending = fromUrl || loadPendingQuery();
    if (!pending) return;

    if (document.readyState === 'loading') {
      if (!domReadyBound) {
        domReadyBound = true;
        document.addEventListener('DOMContentLoaded', function () {
          domReadyBound = false;
          startSubmittingQuery(loadPendingQuery() || pending);
        }, { once: true });
      }
    } else {
      startSubmittingQuery(pending);
    }
  }

  // Capture immediately at document_start before Angular routers or /app -> /u/0/app redirects strip the hash.
  captureAndRun();
  window.addEventListener('hashchange', captureAndRun);
  window.addEventListener('pagehide', stopWaiters);
})();
