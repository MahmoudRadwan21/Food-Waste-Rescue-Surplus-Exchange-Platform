(function () {
  var list = document.querySelector('[data-item-list]');
  var tpl = document.getElementById('item-template');
  var addBtn = document.querySelector('[data-add-item]');
  if (!list || !tpl || !addBtn) return;
  var MAX = 50;

  function rows() {
    return list.querySelectorAll('[data-item-row]');
  }

  function reindex() {
    var all = rows();
    all.forEach(function (row, i) {
      row.querySelectorAll('[name]').forEach(function (el) {
        el.name = el.name.replace(/^Items\[[^\]]*\]/, 'Items[' + i + ']');
      });
      var title = row.querySelector('[data-item-title]');
      if (title) title.textContent = 'Item ' + (i + 1);
      var remove = row.querySelector('[data-remove-item]');
      if (remove) remove.hidden = all.length === 1;
    });
    addBtn.disabled = all.length >= MAX;
  }

  addBtn.addEventListener('click', function () {
    if (rows().length >= MAX) return;
    list.appendChild(tpl.content.cloneNode(true));
    reindex();
    var all = rows();
    var input = all[all.length - 1].querySelector('input');
    if (input) input.focus();
  });

  list.addEventListener('click', function (e) {
    var btn = e.target.closest('[data-remove-item]');
    if (!btn || rows().length <= 1) return;
    var row = btn.closest('[data-item-row]');
    if (row) {
      row.remove();
      reindex();
    }
  });

  reindex();
})();

(function () {
  'use strict';

  const MIN = 60000;
  const HOUR = 60 * MIN;
  const DAY = 24 * HOUR;
  const SLOT = 30;
  const LAST_MINUTE = 23 * 60 + 59;
  const DAYS_AHEAD = 30;
  const DEFAULT_DURATION = 180;
  const DEFAULT_SHELF = 360;
  const WEEKDAYS = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'];
  const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
  const DAY_CHOICES = [
    { value: 'today', text: 'Today' },
    { value: 'tomorrow', text: 'Tomorrow' },
    { value: 'other', text: 'Another day' }
  ];
  const DURATIONS = [
    { value: 60, text: '1h', label: '1 hour' },
    { value: 120, text: '2h', label: '2 hours' },
    { value: 180, text: '3h', label: '3 hours' },
    { value: 240, text: '4h', label: '4 hours' },
    { value: 'eod', text: 'End of day', label: 'Until end of day' }
  ];
  const SHELF = [
    { value: 0, text: 'At close', label: 'Expires when pickup ends' },
    { value: 360, text: '+6 h', label: 'Expires 6 hours after pickup ends' },
    { value: 1440, text: '+1 day', label: 'Expires 1 day after pickup ends' },
    { value: 4320, text: '+3 days', label: 'Expires 3 days after pickup ends' }
  ];

  const pad = n => String(n).padStart(2, '0');
  const nowMs = () => Math.floor((Date.now() - new Date().getTimezoneOffset() * MIN) / MIN) * MIN;
  const dayOf = ms => Math.floor(ms / DAY) * DAY;
  const minuteOfDay = ms => Math.round((ms - dayOf(ms)) / MIN);
  const toValue = ms => new Date(ms).toISOString().slice(0, 16);
  const currentSlot = now => Math.floor(minuteOfDay(now) / SLOT) * SLOT;
  const defaultStart = now => (Math.floor(now / (SLOT * MIN)) + 1) * SLOT * MIN;

  function parse(value) {
    if (!value) return null;
    const ms = Date.parse(value + 'Z');
    if (Number.isNaN(ms)) return null;
    const year = new Date(ms).getUTCFullYear();
    return year >= 2000 && year <= 2100 ? ms : null;
  }

  function dayText(ms) {
    const d = new Date(ms);
    const text = WEEKDAYS[d.getUTCDay()] + ' ' + d.getUTCDate() + ' ' + MONTHS[d.getUTCMonth()];
    return d.getUTCFullYear() === new Date(nowMs()).getUTCFullYear() ? text : text + ' ' + d.getUTCFullYear();
  }

  function clock(minutes) {
    const hours = Math.floor(minutes / 60);
    return (hours % 12 || 12) + ':' + pad(minutes % 60) + ' ' + (hours >= 12 ? 'PM' : 'AM');
  }

  const stamp = ms => dayText(ms) + ', ' + clock(minuteOfDay(ms));

  function spanText(minutes) {
    if (minutes < 60) return minutes + ' min';
    const hours = Math.floor(minutes / 60);
    const rest = minutes % 60;
    if (hours < 24) return hours + ' h' + (rest ? ' ' + rest + ' min' : '');
    const days = Math.floor(hours / 24);
    const extra = hours % 24;
    return days + (days === 1 ? ' day' : ' days') + (extra ? ' ' + extra + ' h' : '');
  }

  function el(tag, attrs, ...children) {
    const node = document.createElement(tag);
    Object.entries(attrs || {}).forEach(([key, value]) => {
      if (key === 'text') node.textContent = value;
      else node.setAttribute(key, value);
    });
    node.append(...children);
    return node;
  }

  function setText(node, text) {
    if (node.textContent !== text) node.textContent = text;
  }

  function setInvalid(input, bad) {
    if (bad) input.setAttribute('aria-invalid', 'true');
    else input.removeAttribute('aria-invalid');
  }

  function segmented(labelText, id, choices, onPick, hint) {
    const group = el('div', { class: 'sched-group' });
    const row = el('div', { class: 'seg', role: 'radiogroup', 'aria-labelledby': id });
    const buttons = choices.map((choice, i) => {
      const button = el('button', {
        type: 'button',
        class: 'seg-btn',
        role: 'radio',
        'aria-checked': 'false',
        tabindex: i === 0 ? '0' : '-1',
        text: choice.text
      });
      if (choice.label) button.setAttribute('aria-label', choice.label);
      button.addEventListener('click', () => onPick(choice.value, false));
      row.append(button);
      return button;
    });
    row.addEventListener('keydown', event => {
      const at = buttons.indexOf(event.target);
      if (at < 0) return;
      const step = { ArrowRight: 1, ArrowDown: 1, ArrowLeft: -1, ArrowUp: -1 }[event.key];
      let to = null;
      if (step) to = (at + step + buttons.length) % buttons.length;
      else if (event.key === 'Home') to = 0;
      else if (event.key === 'End') to = buttons.length - 1;
      if (to === null) return;
      event.preventDefault();
      buttons[to].focus();
      onPick(choices[to].value, true);
    });
    const head = el('div', { class: 'sched-head' }, el('span', { class: 'sched-label', id: id, text: labelText }));
    if (hint) head.append(el('span', { class: 'sched-hint', text: hint }));
    group.append(head, row);
    return {
      group,
      mark(isChecked) {
        let on = -1;
        buttons.forEach((button, i) => {
          const checked = isChecked(choices[i].value);
          if (checked) on = i;
          button.setAttribute('aria-checked', String(checked));
        });
        buttons.forEach((button, i) => { button.tabIndex = i === (on < 0 ? 0 : on) ? 0 : -1; });
      }
    };
  }

  function init() {
    const startEl = document.querySelector('input[name="PickupStart"]');
    const endEl = document.querySelector('input[name="PickupEnd"]');
    const expiryEl = document.querySelector('input[name="Expiry"]');
    if (!startEl || !endEl || !expiryEl || startEl.dataset.schedule) return;
    const fieldLabels = [startEl, endEl, expiryEl].map(input => input.closest('label'));
    if (fieldLabels.some(label => !label)) return;
    startEl.dataset.schedule = 'ready';

    const grid = fieldLabels[0].parentElement;
    const hadServerErrors = fieldLabels.some(label =>
      Array.from(label.querySelectorAll('.text-danger')).some(span => span.textContent.trim() !== ''));

    const read = () => ({ start: parse(startEl.value), end: parse(endEl.value), expiry: parse(expiryEl.value) });

    const dayGroup = segmented('Day', 'sched-day-label', DAY_CHOICES, pickDay);
    const dayInput = el('input', { type: 'date', 'aria-label': 'Choose a day', hidden: '' });
    dayInput.addEventListener('change', () => {
      const ms = Date.parse(dayInput.value + 'T00:00:00Z');
      if (!Number.isNaN(ms)) change(m => { m.day = ms; });
    });
    dayGroup.group.append(dayInput);

    const fromSelect = el('select');
    for (let minutes = 0; minutes < 24 * 60; minutes += SLOT) {
      fromSelect.append(new Option(clock(minutes), String(minutes)));
    }
    fromSelect.addEventListener('change', () => change(m => { m.from = Number(fromSelect.value); }));
    const fromField = el('label', { class: 'field' }, 'Pickup from', fromSelect);

    const durationGroup = segmented('Open for', 'sched-duration-label', DURATIONS, value => change(m => { m.dur = value; }));
    const shelfGroup = segmented('Food expires', 'sched-shelf-label', SHELF, value => change(m => { m.shelf = value; }), 'counted from when pickup closes');

    const pickBar = el('span', { class: 'tl-seg tl-pick' });
    const safeBar = el('span', { class: 'tl-seg tl-safe' });
    const timeline = el('div', { class: 'tl', 'aria-hidden': 'true' }, pickBar, safeBar);
    const whenLine = el('p', { class: 'sched-when' });
    const statusLine = el('p', { class: 'sched-note muted' });
    const safeLine = el('p', { class: 'sched-note muted' });
    const warnLine = el('p', { class: 'sched-note text-danger' });
    const summary = el('div', { class: 'sched-summary', 'aria-live': 'polite' }, timeline, whenLine, statusLine, safeLine, warnLine);

    const exactGrid = el('div', { class: 'exact-grid' });
    const exact = el('details', { class: 'exact' }, el('summary', { text: 'Set exact times' }), exactGrid);

    const schedule = el('div', { class: 'schedule', role: 'group', 'aria-labelledby': 'sched-title' },
      el('span', { class: 'schedule-title', id: 'sched-title', text: 'Pickup schedule' }),
      el('div', { class: 'sched-controls' }, dayGroup.group, fromField, durationGroup.group, shelfGroup.group),
      summary,
      exact);

    grid.insertBefore(schedule, fieldLabels[0]);
    exactGrid.append(...fieldLabels);
    grid.classList.add('has-schedule');

    function model() {
      const f = read();
      const start = f.start !== null ? f.start : defaultStart(nowMs());
      const day = dayOf(start);
      const m = { day: day, from: minuteOfDay(start), dur: DEFAULT_DURATION, shelf: DEFAULT_SHELF };
      if (f.start !== null && f.end !== null && f.end > f.start) {
        m.dur = f.end === day + LAST_MINUTE * MIN ? 'eod' : Math.round((f.end - f.start) / MIN);
      }
      if (f.end !== null && f.expiry !== null && f.expiry >= f.end) {
        m.shelf = Math.round((f.expiry - f.end) / MIN);
      }
      return m;
    }

    function apply(m) {
      const start = m.day + m.from * MIN;
      const end = m.dur === 'eod'
        ? Math.max(m.day + LAST_MINUTE * MIN, start + SLOT * MIN)
        : start + m.dur * MIN;
      startEl.value = toValue(start);
      endEl.value = toValue(end);
      expiryEl.value = toValue(end + m.shelf * MIN);
      render();
    }

    function change(update) {
      const m = model();
      update(m);
      apply(m);
    }

    function pickDay(choice, quiet) {
      const now = nowMs();
      const today = dayOf(now);
      const m = model();
      if (choice === 'today') {
        m.day = today;
        const slot = currentSlot(now);
        if (m.from < slot) m.from = slot + SLOT < 24 * 60 ? slot + SLOT : slot;
      } else if (choice === 'tomorrow') {
        m.day = today + DAY;
      } else if (m.day === today || m.day === today + DAY) {
        m.day = today + 2 * DAY;
      }
      apply(m);
      if (choice === 'other' && !quiet) requestAnimationFrame(() => { try { dayInput.showPicker(); } catch { dayInput.focus(); } });
    }

    function syncDay(today, day) {
      dayInput.dataset.minDay = toValue(today).slice(0, 10);
      dayInput.dataset.maxDay = toValue(today + DAYS_AHEAD * DAY).slice(0, 10);
      dayInput.value = toValue(day).slice(0, 10);
    }
    function syncFrom(m, isToday, filled, now) {
      fromSelect.querySelectorAll('option[data-extra]').forEach(option => option.remove());
      if (m.from % SLOT !== 0) {
        const extra = new Option(clock(m.from), String(m.from));
        extra.dataset.extra = '1';
        const next = Array.from(fromSelect.options).find(option => Number(option.value) > m.from);
        fromSelect.insertBefore(extra, next || null);
      }
      const slot = currentSlot(now);
      Array.from(fromSelect.options).forEach(option => {
        const value = Number(option.value);
        option.disabled = isToday && value < slot && value !== m.from;
      });
      if (filled) fromSelect.value = String(m.from);
      else fromSelect.selectedIndex = -1;
    }

    function renderSummary(f, filled, now) {
      const warnings = [];
      let headline = 'Choose a day and a time above, or set exact times below.';
      let status = '';
      let safe = '';
      let endBad = false;
      let expiryBad = false;
      let showBar = false;

      if (filled) {
        const sameDay = dayOf(f.start) === dayOf(f.end);
        headline = stamp(f.start) + ' \u2192 ' + (sameDay ? clock(minuteOfDay(f.end)) : stamp(f.end));
        safe = 'Food expires ' + stamp(f.expiry);

        if (f.end <= f.start) {
          warnings.push('Pickup must end after it starts.');
          endBad = true;
        } else if (f.end < now) {
          warnings.push('Pickup has already ended. Choose a later time.');
          endBad = true;
        } else {
          status = f.start > now ? 'Opens in ' + spanText(Math.round((f.start - now) / MIN)) : 'Open now';
        }

        if (f.expiry < f.end) {
          warnings.push('Food expires before pickup ends. Move the expiry later.');
          expiryBad = true;
        } else if (f.expiry < now && !endBad) {
          warnings.push('The expiry time has already passed.');
          expiryBad = true;
        }

        showBar = f.end > f.start && f.expiry >= f.end;
        if (showBar) {
          const pickMinutes = Math.round((f.end - f.start) / MIN);
          const shelfMinutes = Math.round((f.expiry - f.end) / MIN);
          pickBar.style.flexGrow = String(pickMinutes);
          setText(pickBar, 'Pickup \u00B7 ' + spanText(pickMinutes));
          safeBar.hidden = shelfMinutes === 0;
          if (shelfMinutes > 0) {
            safeBar.style.flexGrow = String(shelfMinutes);
            setText(safeBar, 'Until expiry \u00B7 ' + spanText(shelfMinutes));
          }
        }
      }

      timeline.hidden = !showBar;
      setText(whenLine, headline);
      setText(statusLine, status);
      setText(safeLine, safe);
      setText(warnLine, warnings.join(' '));
      setInvalid(endEl, endBad);
      setInvalid(expiryEl, expiryBad);
    }

    function render() {
      const now = nowMs();
      const today = dayOf(now);
      const f = read();
      const m = model();
      const filled = f.start !== null && f.end !== null && f.expiry !== null;
      const ordered = filled && f.end > f.start && f.expiry >= f.end;
      const isToday = m.day === today;
      const isTomorrow = m.day === today + DAY;

      dayGroup.mark(value => filled && (value === 'today' ? isToday : value === 'tomorrow' ? isTomorrow : !isToday && !isTomorrow));
      dayInput.hidden = !filled || isToday || isTomorrow;
      if (!dayInput.hidden) syncDay(today, m.day);
      syncFrom(m, isToday, filled, now);
      durationGroup.mark(value => ordered && value === m.dur);
      shelfGroup.mark(value => ordered && value === m.shelf);
      renderSummary(f, filled, now);
    }

    [startEl, endEl, expiryEl].forEach(input => {
      input.addEventListener('input', render);
      input.addEventListener('change', render);
    });

    const todayKey = toValue(dayOf(nowMs())).slice(0, 10);
    const initialStart = read().start;
    [endEl, expiryEl].forEach(input => { input.dataset.minDay = todayKey; });
    if (initialStart === null || initialStart >= nowMs()) startEl.dataset.minDay = todayKey;

    if (!startEl.value && !endEl.value && !expiryEl.value) apply(model());
    else render();

    const f0 = read();
    const m0 = model();
    const fits = f0.start !== null && f0.end !== null && f0.expiry !== null &&
      f0.end > f0.start && f0.expiry >= f0.end &&
      m0.from % SLOT === 0 &&
      DURATIONS.some(d => d.value === m0.dur) &&
      SHELF.some(s => s.value === m0.shelf);
    exact.open = hadServerErrors || !fits;

    setInterval(render, 30000);
  }

  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init);
  else init();
})();
(function () {
  'use strict';
  var list = document.querySelector('[data-item-list]');
  if (!list) return;
  var MAX = 99999999.99;
  function round(n) {
    return Math.round(n * 100) / 100;
  }
  function parse(text) {
    if (text === '' || text === '.' || !/^\d*\.?\d*$/.test(text)) return null;
    return Number(text);
  }
  function clean(text) {
    var t = text.replace(/,/g, '.').replace(/[^0-9.]/g, '');
    var i = t.indexOf('.');
    return i < 0 ? t : t.slice(0, i + 1) + t.slice(i + 1).replace(/\./g, '');
  }
  function stepFor(box) {
    var pair = box.closest('.qty-pair');
    var unit = pair ? pair.querySelector('select') : null;
    return unit && (unit.value === 'kg' || unit.value === 'liter') ? 0.5 : 1;
  }
  function refresh(box) {
    var input = box.querySelector('.qty-input');
    var minus = box.querySelector('[data-qty-step="-1"]');
    var plus = box.querySelector('[data-qty-step="1"]');
    var n = parse(input.value);
    var step = stepFor(box);
    minus.disabled = n === null || n - step <= 0;
    plus.disabled = n !== null && n + step > MAX;
  }
  function refreshAll() {
    list.querySelectorAll('[data-qty]').forEach(refresh);
  }
  function apply(box, dir) {
    var input = box.querySelector('.qty-input');
    var n = parse(input.value);
    var next = n === null ? (dir > 0 ? 1 : null) : round(n + dir * stepFor(box));
    if (next === null || next <= 0 || next > MAX) return;
    input.value = String(next);
    input.dispatchEvent(new Event('input', { bubbles: true }));
  }
  list.addEventListener('click', function (e) {
    var btn = e.target.closest('[data-qty-step]');
    if (!btn || btn.disabled) return;
    apply(btn.closest('[data-qty]'), Number(btn.dataset.qtyStep));
  });
  list.addEventListener('mousedown', function (e) {
    if (e.target.closest('[data-qty-step]')) e.preventDefault();
  });
  list.addEventListener('input', function (e) {
    var input = e.target;
    if (!input.matches('.qty-input')) return;
    var cleaned = clean(input.value);
    if (cleaned !== input.value) input.value = cleaned;
    refresh(input.closest('[data-qty]'));
  });
  list.addEventListener('change', function (e) {
    if (!e.target.matches('.qty-pair select')) return;
    refresh(e.target.closest('.qty-pair').querySelector('[data-qty]'));
  });
  list.addEventListener('keydown', function (e) {
    if (!e.target.matches('.qty-input')) return;
    if (e.key !== 'ArrowUp' && e.key !== 'ArrowDown') return;
    e.preventDefault();
    apply(e.target.closest('[data-qty]'), e.key === 'ArrowUp' ? 1 : -1);
  });
  list.addEventListener('focusout', function (e) {
    var input = e.target;
    if (!input.matches('.qty-input')) return;
    var n = parse(input.value);
    if (n !== null) input.value = String(n);
    refresh(input.closest('[data-qty]'));
  });
  new MutationObserver(refreshAll).observe(list, { childList: true });
  refreshAll();
})();
