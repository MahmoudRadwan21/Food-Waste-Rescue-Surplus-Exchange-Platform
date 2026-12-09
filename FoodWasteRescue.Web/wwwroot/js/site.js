/* FoodWasteRescue — shell behaviour. No dependencies. */
(() => {
  'use strict';

  const $ = (s, r = document) => r.querySelector(s);
  const $$ = (s, r = document) => [...r.querySelectorAll(s)];
  const root = document.documentElement;
  const reduce = matchMedia('(prefers-reduced-motion: reduce)').matches;
  const store = {
    get: k => { try { return localStorage.getItem(k); } catch { return null; } },
    set: (k, v) => { try { localStorage.setItem(k, v); } catch { /* private mode */ } }
  };
  const esc = s => String(s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));

  /* ---------- Theme ---------- */
  $$('[data-theme-toggle]').forEach(b => b.addEventListener('click', () => {
    const next = root.dataset.theme === 'dark' ? 'light' : 'dark';
    root.dataset.theme = next;
    store.set('fwr-theme', next);
  }));

  /* ---------- Sidebar: collapse (desktop) and drawer (mobile) ---------- */
  const nav = $('.nav');
  const indicator = $('.nav-indicator');

  $('[data-side-collapse]')?.addEventListener('click', () => {
    if (root.dataset.side === 'collapsed') { delete root.dataset.side; store.set('fwr-side', 'open'); }
    else { root.dataset.side = 'collapsed'; store.set('fwr-side', 'collapsed'); }
    setTimeout(settle, 420);
  });

  const setDrawer = open => document.body.classList.toggle('nav-open', open);
  $$('[data-nav-open]').forEach(b => b.addEventListener('click', () => setDrawer(true)));
  $('.scrim')?.addEventListener('click', () => setDrawer(false));
  $$('.nav-link').forEach(l => l.addEventListener('click', () => setDrawer(false)));

  /* ---------- Sliding nav indicator ---------- */
  function place(el) {
    if (!nav || !indicator) return;
    if (!el) { indicator.style.opacity = 0; return; }
    indicator.style.opacity = 1;
    indicator.style.setProperty('--y', el.offsetTop + 'px');
    indicator.style.setProperty('--h', el.offsetHeight + 'px');
  }
  function settle() { place($('.nav-link[aria-current="page"]')); }

  $$('.nav-link').forEach(l => {
    l.addEventListener('mouseenter', () => place(l));
    l.addEventListener('focus', () => place(l));
  });
  nav?.addEventListener('mouseleave', settle);
  nav?.addEventListener('focusout', settle);
  settle();
  // Enable the transition only after the first placement so it doesn't fly in from the top.
  requestAnimationFrame(() => requestAnimationFrame(() => indicator?.classList.add('ready')));
  addEventListener('resize', settle);

  /* ---------- Topbar shadow ---------- */
  const topbar = $('.topbar');
  const onScroll = () => topbar?.classList.toggle('scrolled', scrollY > 4);
  addEventListener('scroll', onScroll, { passive: true });
  onScroll();

  /* ---------- Dropdowns ---------- */
  function closeDropdowns() {
    $$('[data-dropdown].open').forEach(d => {
      d.classList.remove('open');
      $('[data-dropdown-btn]', d)?.setAttribute('aria-expanded', 'false');
    });
  }
  $$('[data-dropdown]').forEach(dd => {
    const btn = $('[data-dropdown-btn]', dd);
    btn?.addEventListener('click', e => {
      e.stopPropagation();
      const open = !dd.classList.contains('open');
      closeDropdowns();
      dd.classList.toggle('open', open);
      btn.setAttribute('aria-expanded', String(open));
    });
  });
  document.addEventListener('click', e => { if (!e.target.closest('[data-dropdown]')) closeDropdowns(); });

  /* ---------- Toasts ---------- */
  const icons = {
    ok: '<svg viewBox="0 0 24 24"><circle cx="12" cy="12" r="9"/><path d="M8 12.5l2.7 2.7L16 9.8"/></svg>',
    error: '<svg viewBox="0 0 24 24"><circle cx="12" cy="12" r="9"/><path d="M12 7.5v5M12 16h.01"/></svg>'
  };
  function toast(message, type = 'ok', ms = 4200) {
    const host = $('.toasts');
    if (!host) return;
    const el = document.createElement('div');
    el.className = 'toast' + (type === 'error' ? ' error' : '');
    el.setAttribute('role', type === 'error' ? 'alert' : 'status');
    el.innerHTML = (icons[type] || icons.ok) + '<span>' + esc(message) + '</span>';
    host.appendChild(el);
    const kill = () => { el.classList.add('leaving'); setTimeout(() => el.remove(), 300); };
    setTimeout(kill, ms);
    el.addEventListener('click', kill);
  }
  window.fwr = { toast };
  // Server messages from TempData["Success"] / TempData["Error"]
  $$('[data-toast]').forEach(el => toast(el.dataset.toast, el.dataset.type));

  /* ---------- Command palette (Ctrl/Cmd + K, or "/") ---------- */
  const dlg = $('.palette');
  const input = $('input', dlg);
  const list = $('.palette-list', dlg);
  let shown = [], sel = 0;

  const actions = () => [
    ...$$('.nav-link').map(a => ({ label: a.dataset.label || a.textContent.trim(), hint: 'Go to page', run: () => { location.href = a.href; } })),
    { label: 'Switch light / dark theme', hint: 'Action', run: () => $('[data-theme-toggle]')?.click() },
    { label: 'Collapse or expand sidebar', hint: 'Action', run: () => $('[data-side-collapse]')?.click() }
  ];

  function render(q = '') {
    shown = actions().filter(a => a.label.toLowerCase().includes(q.trim().toLowerCase()));
    sel = 0;
    list.innerHTML = shown.length
      ? shown.map((a, i) => `<li role="option" data-i="${i}" aria-selected="${i === 0}"><span>${esc(a.label)}</span><small>${esc(a.hint)}</small></li>`).join('')
      : '<li class="empty">Nothing matches. Try the name of a page.</li>';
  }
  function highlight(n) {
    if (!shown.length) return;
    sel = (n + shown.length) % shown.length;
    $$('li', list).forEach((li, i) => li.setAttribute('aria-selected', String(i === sel)));
    $$('li', list)[sel]?.scrollIntoView({ block: 'nearest' });
  }
  function openPalette() {
    if (!dlg || dlg.open) return;
    render();
    input.value = '';
    dlg.showModal();
    input.focus();
  }
  function run(i) { const a = shown[i]; if (a) { dlg.close(); a.run(); } }

  $$('[data-palette-open]').forEach(b => b.addEventListener('click', openPalette));
  input?.addEventListener('input', () => render(input.value));
  input?.addEventListener('keydown', e => {
    if (e.key === 'ArrowDown') { e.preventDefault(); highlight(sel + 1); }
    else if (e.key === 'ArrowUp') { e.preventDefault(); highlight(sel - 1); }
    else if (e.key === 'Enter') { e.preventDefault(); run(sel); }
  });
  list?.addEventListener('click', e => { const li = e.target.closest('li[data-i]'); if (li) run(+li.dataset.i); });
  list?.addEventListener('mousemove', e => { const li = e.target.closest('li[data-i]'); if (li && +li.dataset.i !== sel) highlight(+li.dataset.i); });
  dlg?.addEventListener('click', e => { if (e.target === dlg) dlg.close(); }); // click on backdrop

  addEventListener('keydown', e => {
    const typing = /^(INPUT|TEXTAREA|SELECT)$/.test(document.activeElement?.tagName) || document.activeElement?.isContentEditable;
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') { e.preventDefault(); openPalette(); }
    else if (e.key === '/' && !typing) { e.preventDefault(); openPalette(); }
    else if (e.key === 'Escape') { closeDropdowns(); setDrawer(false); }
  });

  /* ---------- Count-up numbers: <span data-count="1280" data-decimals="0"> ---------- */
  function countUp(el) {
    const end = parseFloat(el.dataset.count) || 0;
    const dec = +(el.dataset.decimals || 0);
    const fmt = v => v.toLocaleString(undefined, { minimumFractionDigits: dec, maximumFractionDigits: dec });
    if (reduce) { el.textContent = fmt(end); return; }
    const t0 = performance.now(), dur = 1200;
    const step = t => {
      const p = Math.min((t - t0) / dur, 1);
      el.textContent = fmt(end * (1 - Math.pow(1 - p, 4)));
      if (p < 1) requestAnimationFrame(step);
    };
    requestAnimationFrame(step);
  }
  const io = new IntersectionObserver(entries => entries.forEach(e => {
    if (e.isIntersecting) { io.unobserve(e.target); countUp(e.target); }
  }), { threshold: .4 });
  $$('[data-count]').forEach(el => { el.textContent = '0'; io.observe(el); });

  /* ---------- Busy buttons: <button type="submit" data-busy> ---------- */
  document.addEventListener('submit', e => {
    const btn = $('[type="submit"][data-busy]', e.target);
    if (btn && e.target.checkValidity?.() !== false) btn.setAttribute('aria-busy', 'true');
  });
})();
