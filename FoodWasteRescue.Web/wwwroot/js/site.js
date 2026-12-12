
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


  let themeTransition;
  $$('[data-theme-toggle]').forEach(b => b.addEventListener('click', () => {
    const apply = () => {
      const next = root.dataset.theme === 'dark' ? 'light' : 'dark';
      root.dataset.theme = next;
      store.set('fwr-theme', next);
    };
    if (!document.startViewTransition || matchMedia('(prefers-reduced-motion: reduce)').matches) { apply(); return; }
    root.classList.add('theme-vt');
    const t = document.startViewTransition(apply);
    themeTransition = t;
    const done = () => { if (themeTransition === t) root.classList.remove('theme-vt'); };
    t.finished.then(done, done);
  }));

  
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
  
  requestAnimationFrame(() => requestAnimationFrame(() => indicator?.classList.add('ready')));
  addEventListener('resize', settle);


  const topbar = $('.topbar');
  const onScroll = () => topbar?.classList.toggle('scrolled', scrollY > 4);
  addEventListener('scroll', onScroll, { passive: true });
  onScroll();

 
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
 
  $$('[data-toast]').forEach(el => toast(el.dataset.toast, el.dataset.type));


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

 
  document.addEventListener('submit', e => {
    const btn = $('[type="submit"][data-busy]', e.target);
    if (btn && e.target.checkValidity?.() !== false) btn.setAttribute('aria-busy', 'true');
  });
})();

document.addEventListener('click', e => {
    const btn = e.target.closest('[data-toggle-password]');
    if (!btn) return;
    const input = btn.parentElement.querySelector('input');
    const show = input.type === 'password';
    input.type = show ? 'text' : 'password';
    btn.classList.toggle('is-showing', show);
    btn.setAttribute('aria-label', show ? 'Hide password' : 'Show password');
});
function initSuggest() {
  document.querySelectorAll('input[data-suggest]').forEach(function (input) {
    var url = input.getAttribute('data-suggest');
    var wrap = document.createElement('div');
    var box = document.createElement('ul');
    var items = [];
    var active = -1;
    var timer = null;
    var counter = 0;

    wrap.className = 'suggest-wrap';
    box.className = 'suggest-box';
    box.setAttribute('role', 'listbox');
    box.hidden = true;
    input.parentNode.insertBefore(wrap, input);
    wrap.appendChild(input);
    wrap.appendChild(box);
    input.setAttribute('autocomplete', 'off');
    input.setAttribute('aria-autocomplete', 'list');

    function close() {
      box.hidden = true;
      box.innerHTML = '';
      items = [];
      active = -1;
    }

    function setActive(i) {
      var nodes = box.children;
      for (var k = 0; k < nodes.length; k++) nodes[k].classList.toggle('is-active', k === i);
      active = i;
      if (nodes[i]) nodes[i].scrollIntoView({ block: 'nearest' });
    }

    function choose(text) {
      input.value = text;
      close();
      if (input.form) {
        if (input.form.requestSubmit) input.form.requestSubmit();
        else input.form.submit();
      }
    }

    function render(list, term) {
      box.innerHTML = '';
      items = list;
      active = -1;
      if (!list.length) {
        box.hidden = true;
        return;
      }
      list.forEach(function (text) {
        var li = document.createElement('li');
        var strong = document.createElement('strong');
        li.setAttribute('role', 'option');
        strong.textContent = text.slice(0, term.length);
        li.appendChild(strong);
        li.appendChild(document.createTextNode(text.slice(term.length)));
        li.addEventListener('mousedown', function (e) {
          e.preventDefault();
          choose(text);
        });
        box.appendChild(li);
      });
      box.hidden = false;
    }

    function load() {
      var term = input.value.trim();
      if (!term) {
        close();
        return;
      }
      var id = ++counter;
      var sep = url.indexOf('?') === -1 ? '?' : '&';
      fetch(url + sep + 'q=' + encodeURIComponent(term), { credentials: 'same-origin', headers: { 'Accept': 'application/json' } })
        .then(function (r) { return r.ok ? r.json() : []; })
        .then(function (list) {
          if (id === counter && document.activeElement === input) render(list, term);
        })
        .catch(close);
    }

    input.addEventListener('input', function () {
      clearTimeout(timer);
      timer = setTimeout(load, 150);
    });

    input.addEventListener('keydown', function (e) {
      if (box.hidden) return;
      if (e.key === 'ArrowDown') {
        e.preventDefault();
        setActive((active + 1) % items.length);
      } else if (e.key === 'ArrowUp') {
        e.preventDefault();
        setActive((active - 1 + items.length) % items.length);
      } else if (e.key === 'Enter' && active >= 0) {
        e.preventDefault();
        choose(items[active]);
      } else if (e.key === 'Escape') {
        close();
      }
    });

    input.addEventListener('blur', close);
  });
}

if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', initSuggest);
else initSuggest();
