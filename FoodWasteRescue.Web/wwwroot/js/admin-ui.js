(function () {
  var root = document.querySelector('.ad');
  if (!root) return;

  /* ===== 1. Email quick-action popover (Approvals & Users) ===== */
  var buttons = Array.prototype.slice.call(root.querySelectorAll('.email-btn[data-copy]'));
  if (buttons.length) {
    var pop = document.createElement('div');
    pop.className = 'ad-epop';
    pop.setAttribute('role', 'dialog');
    pop.setAttribute('aria-label', 'Email actions');
    pop.setAttribute('aria-hidden', 'true');
    pop.innerHTML =
      '<div class="ad-epop-addr">' +
        '<svg class="ad-epop-mail" viewBox="0 0 24 24" aria-hidden="true"><rect x="3" y="5" width="18" height="14" rx="2"/><path d="M3 7l9 6 9-6"/></svg>' +
        '<span class="ad-epop-text"></span>' +
      '</div>' +
      '<div class="ad-epop-acts">' +
        '<button type="button" class="ad-epop-btn ad-epop-copy">' +
          '<svg class="i-copy" viewBox="0 0 24 24" aria-hidden="true"><rect x="9" y="9" width="13" height="13" rx="2"/><path d="M5 15H4a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h9a2 2 0 0 1 2 2v1"/></svg>' +
          '<svg class="i-check" viewBox="0 0 24 24" aria-hidden="true"><path d="M20 6L9 17l-5-5"/></svg>' +
          '<span class="ad-epop-copy-lbl">Copy</span>' +
        '</button>' +
        '<a class="ad-epop-btn ad-epop-send" href="#">' +
          '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M22 2L11 13"/><path d="M22 2l-7 20-4-9-9-4 20-7z"/></svg>' +
          '<span>Email</span>' +
        '</a>' +
      '</div>';
    document.body.appendChild(pop);

    var popText = pop.querySelector('.ad-epop-text');
    var popCopy = pop.querySelector('.ad-epop-copy');
    var popCopyLbl = pop.querySelector('.ad-epop-copy-lbl');
    var popSend = pop.querySelector('.ad-epop-send');

    var live = document.createElement('span');
    live.className = 'visually-hidden';
    live.setAttribute('aria-live', 'polite');
    document.body.appendChild(live);

    var activeBtn = null;
    var hideTimer = null;
    var copyTimers = new WeakMap();

    function textNode(btn) { return btn.querySelector('.email-text') || btn; }
    function isTruncated(btn) { var el = textNode(btn); return el.scrollWidth > el.clientWidth + 1; }
    function syncTruncated() {
      buttons.forEach(function (btn) { btn.classList.toggle('is-truncated', isTruncated(btn)); });
      if (activeBtn && pop.classList.contains('is-open')) position(activeBtn);
    }
    function syncCopiedState(btn) {
      var copied = btn.classList.contains('is-copied');
      pop.classList.toggle('is-copied', copied);
      popCopy.classList.toggle('is-copied', copied);
      popCopyLbl.textContent = copied ? 'Copied!' : 'Copy';
    }
    function position(btn) {
      var rect = btn.getBoundingClientRect();
      var pad = 10;
      pop.style.left = '0px'; pop.style.top = '0px';
      var pw = pop.offsetWidth, ph = pop.offsetHeight;
      var cx = rect.left + rect.width / 2;
      var left = Math.max(pad, Math.min(window.innerWidth - pw - pad, cx - pw / 2));
      var below = rect.top - ph - 12 < pad;
      var top = below ? rect.bottom + 8 : rect.top - ph - 8;
      var arrowX = Math.max(16, Math.min(pw - 16, cx - left));
      pop.classList.toggle('is-below', below);
      pop.style.setProperty('--ax', arrowX + 'px');
      pop.style.left = left + 'px';
      pop.style.top = top + 'px';
    }
    function cancelHide() { if (hideTimer) { clearTimeout(hideTimer); hideTimer = null; } }
    function scheduleHide() { cancelHide(); hideTimer = setTimeout(hideNow, 150); }
    function show(btn) {
      cancelHide();
      var email = btn.getAttribute('data-copy') || '';
      if (!email) return;
      activeBtn = btn;
      popText.textContent = email;
      popSend.setAttribute('href', 'mailto:' + email);
      syncCopiedState(btn);
      pop.setAttribute('aria-hidden', 'false');
      pop.classList.add('is-open');
      position(btn);
    }
    function hideNow() {
      cancelHide(); activeBtn = null;
      pop.classList.remove('is-open', 'is-copied');
      pop.setAttribute('aria-hidden', 'true');
    }
    function copyText(text) {
      if (navigator.clipboard && window.isSecureContext) return navigator.clipboard.writeText(text);
      return new Promise(function (resolve, reject) {
        var ta = document.createElement('textarea');
        ta.value = text; ta.setAttribute('readonly', '');
        ta.style.position = 'fixed'; ta.style.opacity = '0';
        document.body.appendChild(ta); ta.select();
        try { document.execCommand('copy'); resolve(); }
        catch (err) { reject(err); }
        finally { document.body.removeChild(ta); }
      });
    }
    function triggerCopy(btn) {
      if (!btn) return;
      var email = btn.getAttribute('data-copy');
      if (!email) return;
      copyText(email).then(function () {
        btn.classList.add('is-copied');
        live.textContent = 'Copied ' + email;
        if (activeBtn === btn) { syncCopiedState(btn); position(btn); }
        var prev = copyTimers.get(btn);
        if (prev) clearTimeout(prev);
        copyTimers.set(btn, setTimeout(function () {
          btn.classList.remove('is-copied');
          if (activeBtn === btn) { syncCopiedState(btn); position(btn); }
        }, 1600));
      }).catch(function () {});
    }

    pop.addEventListener('mouseenter', cancelHide);
    pop.addEventListener('mouseleave', scheduleHide);
    pop.addEventListener('focusin', cancelHide);
    pop.addEventListener('focusout', function (e) {
      if (!pop.contains(e.relatedTarget) && e.relatedTarget !== activeBtn) scheduleHide();
    });
    popCopy.addEventListener('click', function () { triggerCopy(activeBtn); });
    buttons.forEach(function (btn) {
      btn.addEventListener('mouseenter', function () { show(btn); });
      btn.addEventListener('mouseleave', scheduleHide);
      btn.addEventListener('focus', function () { show(btn); });
      btn.addEventListener('blur', function (e) { if (!pop.contains(e.relatedTarget)) scheduleHide(); });
      btn.addEventListener('click', function () { show(btn); triggerCopy(btn); });
    });

    window.addEventListener('scroll', hideNow, { passive: true, capture: true });
    window.addEventListener('resize', function () { hideNow(); syncTruncated(); });
    document.addEventListener('keydown', function (e) { if (e.key === 'Escape') hideNow(); });

    var mo = new MutationObserver(function () {
      hideNow(); syncTruncated();
      setTimeout(syncTruncated, 220); setTimeout(syncTruncated, 440);
    });
    mo.observe(document.documentElement, { attributes: true, attributeFilter: ['data-side'] });
    if (document.fonts && document.fonts.ready) document.fonts.ready.then(syncTruncated);
    syncTruncated();
  }

  /* ===== 2. Reports: Interactive sparkline tooltips ===== */
  var sparkDots = Array.prototype.slice.call(root.querySelectorAll('.rp-spark-pt[data-tip]'));
  if (sparkDots.length) {
    var st = document.createElement('div');
    st.className = 'rp-spark-tip';
    st.setAttribute('role', 'tooltip');
    st.setAttribute('aria-hidden', 'true');
    document.body.appendChild(st);

    function showSparkTip(el) {
      var msg = el.getAttribute('data-tip');
      if (!msg) return;
      st.textContent = msg;
      st.setAttribute('aria-hidden', 'false');
      st.classList.add('is-open');
      var r = el.getBoundingClientRect();
      var pad = 8;
      st.style.left = '0px'; st.style.top = '0px';
      var tw = st.offsetWidth, th = st.offsetHeight;
      var cx = r.left + r.width / 2;
      var left = Math.max(pad, Math.min(window.innerWidth - tw - pad, cx - tw / 2));
      var below = r.top - th - 10 < pad;
      var top = below ? r.bottom + 8 : r.top - th - 8;
      st.style.left = left + 'px';
      st.style.top = top + 'px';
    }
    function hideSparkTip() {
      st.classList.remove('is-open');
      st.setAttribute('aria-hidden', 'true');
    }

    sparkDots.forEach(function (el) {
      el.addEventListener('mouseenter', function () { showSparkTip(el); });
      el.addEventListener('mouseleave', hideSparkTip);
      el.addEventListener('focus', function () { showSparkTip(el); });
      el.addEventListener('blur', hideSparkTip);
    });
    window.addEventListener('scroll', hideSparkTip, { passive: true, capture: true });
    window.addEventListener('resize', hideSparkTip);
    document.addEventListener('keydown', function (e) { if (e.key === 'Escape') hideSparkTip(); });
  }

  /* ===== 3. Reports: Chart view switcher (Activity / Rescue impact) ===== */
  var tabs = Array.prototype.slice.call(root.querySelectorAll('[data-rp-tab]'));
  if (tabs.length) {
    var panels = Array.prototype.slice.call(root.querySelectorAll('[data-rp-panel]'));
    tabs.forEach(function (tab) {
      tab.addEventListener('click', function () {
        var target = tab.getAttribute('data-rp-tab');
        tabs.forEach(function (t) {
          var on = t === tab;
          t.setAttribute('aria-selected', on ? 'true' : 'false');
          t.classList.toggle('is-active', on);
        });
        panels.forEach(function (p) {
          p.hidden = p.getAttribute('data-rp-panel') !== target;
        });
      });
    });
  }
})();
