(function () {
  'use strict';


  const MIN = 60000;
  const DAY = 24 * 60 * MIN;
  const DEFAULT_MINUTES = 9 * 60;
  const MONTHS = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
  const WEEKDAYS = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
  const SELECTOR = 'input[type="date"], input[type="datetime-local"]';
  const known = new WeakSet();
  const reduceMotion = window.matchMedia('(prefers-reduced-motion: reduce)');
  const WHEEL_STEP = 0.42;
  const WHEEL_MAX = 1.2;

  function paintWheel(col, pos) {
    const list = col._btns;
    const pitch = col._pitch;
    if (!list || !pitch) return;
    const radius = pitch / WHEEL_STEP;
    const lo = Math.max(0, Math.floor(pos) - 5);
    const hi = Math.min(list.length - 1, Math.ceil(pos) + 5);
    for (let i = 0; i < list.length; i++) {
      if (i < lo || i > hi) {
        list[i].classList.remove('is-center');
        if (!reduceMotion.matches) list[i].style.opacity = '0';
      }
    }
    for (let i = lo; i <= hi; i++) {
      const d = i - pos;
      const far = Math.abs(d);
      const button = list[i];
      button.classList.toggle('is-center', far < 0.5);
      if (reduceMotion.matches) continue;
      const a = Math.max(-WHEEL_MAX, Math.min(WHEEL_MAX, d * WHEEL_STEP));
      button.style.transform = 'translateY(' + (radius * Math.sin(a) - d * pitch).toFixed(2) + 'px) translateZ(' +
        (radius * (Math.cos(a) - 1)).toFixed(2) + 'px) rotateX(' + (-a).toFixed(3) + 'rad)';
      button.style.opacity = Math.max(0, 1 - far * 0.32).toFixed(2);
    }
  }
  let counter = 0;
  let current = null;

  const pad = n => String(n).padStart(2, '0');
  const dayOf = ms => Math.floor(ms / DAY) * DAY;
  const minuteOfDay = ms => Math.round((ms - dayOf(ms)) / MIN);
  const today = () => dayOf(Date.now() - new Date().getTimezoneOffset() * MIN);
  const monthStart = ms => {
    const d = new Date(ms);
    return Date.UTC(d.getUTCFullYear(), d.getUTCMonth(), 1);
  };
  const shiftMonth = (ms, count) => {
    const d = new Date(ms);
    const lastDay = new Date(Date.UTC(d.getUTCFullYear(), d.getUTCMonth() + count + 1, 0)).getUTCDate();
    return Date.UTC(d.getUTCFullYear(), d.getUTCMonth() + count, Math.min(d.getUTCDate(), lastDay));
  };
  const bound = text => {
    if (!text) return null;
    const ms = Date.parse(text + 'T00:00:00Z');
    return Number.isNaN(ms) ? null : ms;
  };
  const allowed = (ms, lim) => (lim.lo === null || ms >= lim.lo) && (lim.hi === null || ms <= lim.hi);

  function h(tag, attrs, ...children) {
    const node = document.createElement(tag);
    Object.entries(attrs || {}).forEach(([key, value]) => {
      if (key === 'text') node.textContent = value;
      else node.setAttribute(key, value);
    });
    node.append(...children);
    return node;
  }

  function accessibleName(input) {
    const own = input.getAttribute('aria-label');
    if (own) return own;
    const label = input.closest('label');
    if (!label) return '';
    return Array.from(label.childNodes)
      .filter(node => node.nodeType === 3)
      .map(node => node.textContent)
      .join(' ')
      .replace(/\s+/g, ' ')
      .trim();
  }

  function enhance(input) {
    known.add(input);
    const withTime = input.type === 'datetime-local';
    const clearable = input.hasAttribute('data-clearable');
    const ownerLabel = input.closest('label') || (input.labels && input.labels[0]);
    const id = 'ui-date-' + (++counter);
    const name = accessibleName(input);
    let view = 0;
    let focusMs = 0;

    const parse = value => {
      if (!value) return null;
      const ms = Date.parse(withTime ? value + 'Z' : value + 'T00:00:00Z');
      if (Number.isNaN(ms)) return null;
      const year = new Date(ms).getUTCFullYear();
      return year >= 2000 && year <= 2100 ? ms : null;
    };
    const format = ms => new Date(ms).toISOString().slice(0, withTime ? 16 : 10);
    const cur = () => parse(input.value);
    const limits = () => ({ lo: bound(input.dataset.minDay), hi: bound(input.dataset.maxDay) });
    const floorMs = () => (input.dataset.minNow ? Math.ceil((Date.now() - new Date().getTimezoneOffset() * MIN) / MIN) * MIN : null);

    function describe(ms) {
      const d = new Date(ms);
      const sameYear = d.getUTCFullYear() === new Date(today()).getUTCFullYear();
      let text = WEEKDAYS[d.getUTCDay()].slice(0, 3) + ' ' + d.getUTCDate() + ' ' + MONTHS[d.getUTCMonth()].slice(0, 3) +
        (sameYear ? '' : ' ' + d.getUTCFullYear());
      if (withTime) {
        const mod = minuteOfDay(ms);
        const hour = Math.floor(mod / 60);
        text += ', ' + (hour % 12 || 12) + ':' + pad(mod % 60) + ' ' + (hour >= 12 ? 'PM' : 'AM');
      }
      return text;
    }

    const wrapper = h('div', { class: 'ui-date' });
    const valueEl = h('span', { class: 'ui-date-value' });
    const trigger = h('button', {
      type: 'button',
      class: 'input ui-date-trigger',
      'aria-haspopup': 'dialog',
      'aria-expanded': 'false',
      'aria-controls': id + '-pop'
    }, valueEl);

    const prev = h('button', { type: 'button', class: 'cal-nav prev', 'aria-label': 'Previous month' });
    const next = h('button', { type: 'button', class: 'cal-nav next', 'aria-label': 'Next month' });
    const title = h('span', { class: 'cal-title', 'aria-live': 'polite' });
    const head = h('div', { class: 'cal-head' }, prev, title, next);
    const week = h('div', { class: 'cal-week', 'aria-hidden': 'true' },
      ...WEEKDAYS.map(day => h('span', { text: day.slice(0, 2) })));
    const days = Array.from({ length: 42 }, () => h('button', { type: 'button', class: 'cal-day', tabindex: '-1' }));
    const grid = h('div', { class: 'cal-grid', role: 'group', 'aria-label': 'Days' }, ...days);
    const main = h('div', { class: 'cal-main' }, head, week, grid);
    const pop = h('div', {
      class: 'ui-cal' + (withTime ? ' has-time' : ''),
      id: id + '-pop',
      role: 'dialog',
      'aria-label': (name || 'Date') + ' picker',
      hidden: ''
    }, main);

    let cols = null;
    let hourBtns = [];
    let minuteBtns = [];
    let periodBtns = [];

    const readHour = h('span', { class: 'cal-clock-part' });
    const readMinute = h('span', { class: 'cal-clock-part' });
    const summary = h('span', { class: 'cal-summary', 'aria-live': 'polite' });
    function markActive(part) {
      readHour.classList.toggle('is-active', part === 'hour');
      readMinute.classList.toggle('is-active', part === 'minute');
    }
    if (withTime) {
      const column = (label, part, values) => {
        const buttons = values.map(item => h('button', {
          type: 'button',
          class: 'cal-opt',
          tabindex: '-1',
          'data-part': part,
          'data-v': String(item.value),
          'aria-label': label + ' ' + item.text,
          text: item.text
        }));
        const node = h('div', { class: 'cal-col', role: 'group', 'aria-label': label, 'data-part': part }, ...buttons);
        node._btns = buttons;
        node.addEventListener('scroll', () => queueWheel(node), { passive: true });
        node.addEventListener('scrollend', () => { node._busy = false; });
        return { node, buttons };
      };
      const hours = column('Hour', 'hour', Array.from({ length: 12 }, (_, i) => ({ value: i + 1, text: pad(i + 1) })));
      const minutes = column('Minute', 'minute', Array.from({ length: 60 }, (_, i) => ({ value: i, text: pad(i) })));
      hourBtns = hours.buttons;
      minuteBtns = minutes.buttons;
      periodBtns = ['AM', 'PM'].map(text => h('button', {
        type: 'button',
        class: 'cal-opt',
        tabindex: '-1',
        'data-part': 'period',
        'data-v': text,
        'aria-label': text,
        text
      }));
      const seg = h('div', { class: 'cal-seg', role: 'group', 'aria-label': 'AM or PM' }, ...periodBtns);
      const clock = h('span', { class: 'cal-clock', 'aria-hidden': 'true' }, readHour, h('span', { class: 'cal-clock-sep', text: ':' }), readMinute);
      const heads = h('div', { class: 'cal-heads', 'aria-hidden': 'true' }, h('span', { text: 'Hour' }), h('span'), h('span', { text: 'Min' }));
      const scroller = h('div', { class: 'cal-cols' }, h('span', { class: 'cal-band cal-band-h', 'aria-hidden': 'true' }), h('span', { class: 'cal-band cal-band-m', 'aria-hidden': 'true' }), hours.node, h('span', { class: 'cal-colon', 'aria-hidden': 'true', text: ':' }), minutes.node);
      cols = h('div', { class: 'cal-time' }, h('div', { class: 'cal-read' }, clock, seg), heads, scroller);
      pop.append(cols);
      markActive('hour');
    }

    const todayBtn = h('button', { type: 'button', class: 'cal-link', text: 'Today' });
    const clearBtn = clearable ? h('button', { type: 'button', class: 'cal-link cal-clear', text: 'Clear' }) : null;
    const footLead = clearBtn ? h('div', { class: 'cal-foot-links' }, todayBtn, clearBtn) : todayBtn;
    const foot = h('div', { class: 'cal-foot' }, footLead);
    const doneBtn = withTime ? h('button', { type: 'button', class: 'cal-done', text: 'Done' }) : null;
    if (withTime) foot.append(summary);
    if (doneBtn) foot.append(doneBtn);
    pop.append(foot);

    input.parentNode.insertBefore(wrapper, input);
    wrapper.append(trigger, pop, input);
    input.classList.add('ui-date-native');
    input.tabIndex = -1;
    input.setAttribute('aria-hidden', 'true');

    function markColumn(buttons, value) {
      let hasStop = false;
      buttons.forEach(button => {
        const on = button.dataset.v === value;
        button.classList.toggle('is-selected', on);
        button.setAttribute('aria-pressed', String(on));
        button.tabIndex = on ? 0 : -1;
        hasStop = hasStop || on;
      });
      if (!hasStop) buttons[0].tabIndex = 0;
    }

    function paint() {
      const c = cur();
      const selected = c === null ? null : dayOf(c);
      const t = today();
      const lim = limits();
      const first = new Date(view);
      const month = first.getUTCMonth();
      const start = view - first.getUTCDay() * DAY;
      const text = MONTHS[month] + ' ' + first.getUTCFullYear();
      if (title.textContent !== text) title.textContent = text;

      days.forEach((button, i) => {
        const ms = start + i * DAY;
        const d = new Date(ms);
        button.dataset.ms = String(ms);
        button.textContent = String(d.getUTCDate());
        button.setAttribute('aria-label', WEEKDAYS[d.getUTCDay()] + ' ' + d.getUTCDate() + ' ' + MONTHS[d.getUTCMonth()] + ' ' + d.getUTCFullYear());
        button.classList.toggle('is-outside', d.getUTCMonth() !== month);
        button.classList.toggle('is-today', ms === t);
        button.classList.toggle('is-selected', ms === selected);
        button.setAttribute('aria-pressed', String(ms === selected));
        if (ms === t) button.setAttribute('aria-current', 'date');
        else button.removeAttribute('aria-current');
        button.disabled = !allowed(ms, lim);
      });

      prev.disabled = lim.lo !== null && view - DAY < lim.lo;
      next.disabled = lim.hi !== null && Date.UTC(first.getUTCFullYear(), month + 1, 1) > lim.hi;
      todayBtn.disabled = !allowed(t, lim);
      if (clearBtn) clearBtn.disabled = c === null;

      const usable = ms => {
        const d = new Date(ms);
        return d.getUTCFullYear() === first.getUTCFullYear() && d.getUTCMonth() === month && allowed(ms, lim);
      };
      if (!usable(focusMs)) {
        const pick = [selected, t].find(ms => ms !== null && usable(ms));
        if (pick !== undefined) {
          focusMs = pick;
        } else {
          const firstOpen = days.find(button => !button.disabled && !button.classList.contains('is-outside'));
          focusMs = firstOpen ? Number(firstOpen.dataset.ms) : NaN;
        }
      }
      days.forEach(button => { button.tabIndex = Number(button.dataset.ms) === focusMs ? 0 : -1; });

      if (withTime) {
        const mod = c === null ? null : minuteOfDay(c);
        const hour = mod === null ? null : Math.floor(mod / 60);
        markColumn(hourBtns, hour === null ? null : String(hour % 12 || 12));
        markColumn(minuteBtns, mod === null ? null : String(mod % 60));
        markColumn(periodBtns, hour === null ? null : hour >= 12 ? 'PM' : 'AM');
        readHour.textContent = hour === null ? '--' : String(hour % 12 || 12);
        readMinute.textContent = mod === null ? '--' : pad(mod % 60);
        summary.textContent = c === null ? 'No date picked' : describe(c);
        const floor = floorMs();
        const onFloorDay = floor !== null && (c === null ? t : dayOf(c)) === dayOf(floor);
        const floorHour = onFloorDay ? Math.floor(minuteOfDay(floor) / 60) : -1;
        const floorMinute = onFloorDay ? minuteOfDay(floor) % 60 : -1;
        const pm = hour !== null && hour >= 12;
        hourBtns.forEach(button => { button.disabled = onFloorDay && (Number(button.dataset.v) % 12) + (pm ? 12 : 0) < floorHour; });
        minuteBtns.forEach(button => { button.disabled = onFloorDay && hour === floorHour && Number(button.dataset.v) < floorMinute; });
        periodBtns.forEach(button => { button.disabled = onFloorDay && button.dataset.v === 'AM' && floorHour >= 12; });
        [hourBtns, minuteBtns, periodBtns].forEach(buttons => {
          const stop = buttons.find(button => button.tabIndex === 0);
          if (!stop || !stop.disabled) return;
          stop.tabIndex = -1;
          const free = buttons.find(button => !button.disabled);
          if (free) free.tabIndex = 0;
        });
      }
    }

    function sync() {
      const c = cur();
      valueEl.textContent = c === null ? (withTime ? 'Pick date and time' : 'Pick a date') : describe(c);
      valueEl.classList.toggle('is-placeholder', c === null);
      trigger.setAttribute('aria-label', (name ? name + ': ' : '') + valueEl.textContent);
      wrapper.hidden = input.hidden;
      trigger.disabled = input.disabled;
      if (!pop.hidden) paint();
    }

    function position() {
      pop.classList.remove('is-up');
      pop.style.left = '0px';
      const rect = trigger.getBoundingClientRect();
      const width = pop.offsetWidth;
      const height = pop.offsetHeight;
      const viewW = document.documentElement.clientWidth;
      const viewH = document.documentElement.clientHeight;
      const shift = Math.max(16 - rect.left, Math.min(0, viewW - 16 - rect.left - width));
      pop.style.left = shift + 'px';
      const below = viewH - rect.bottom - 8;
      const above = rect.top - 8;
      pop.classList.toggle('is-up', below < height && above > below);
    }

    function partValue(part) {
      const c = cur();
      if (c === null) return null;
      const mod = minuteOfDay(c);
      return part === 'hour' ? String(Math.floor(mod / 60) % 12 || 12) : String(mod % 60);
    }

    function queueWheel(col) {
      if (col._raf) return;
      col._raf = requestAnimationFrame(() => {
        col._raf = 0;
        const pitch = col._pitch;
        if (!pitch) return;
        const pos = col.scrollTop / pitch;
        paintWheel(col, pos);
        if (col._busy) {
          if (Math.abs(col.scrollTop - col._target) < 1) col._busy = false;
          return;
        }
        const button = col._btns[Math.max(0, Math.min(col._btns.length - 1, Math.round(pos)))];
        const part = button.dataset.part;
        if (button.dataset.v === partValue(part)) return;
        markActive(part);
        setTime(part, button.dataset.v);
        if (button.dataset.v !== partValue(part)) centerTime(true);
      });
    }

    function centerTime(smooth) {
      if (!cols) return;
      const animate = smooth && !reduceMotion.matches;
      cols.querySelectorAll('.cal-col').forEach(col => {
        const list = col._btns;
        const fallback = { hour: '9', minute: '0' }[col.dataset.part];
        const on = col.querySelector('.is-selected') || col.querySelector('[data-v="' + fallback + '"]');
        if (!on || list.length < 2) return;
        const inset = Math.max(0, (col.clientHeight - on.offsetHeight) / 2);
        col.style.paddingBlock = inset + 'px';
        col._pitch = list[1].offsetTop - list[0].offsetTop;
        const top = list.indexOf(on) * col._pitch;
        col._target = top;
        if (Math.abs(col.scrollTop - top) < 1) {
          col._busy = false;
          paintWheel(col, top / col._pitch);
          return;
        }
        col._busy = true;
        clearTimeout(col._timer);
        col._timer = setTimeout(() => { col._busy = false; }, animate ? 1200 : 200);
        col.scrollTo({ top, behavior: animate ? 'smooth' : 'auto' });
        paintWheel(col, animate ? col.scrollTop / col._pitch : top / col._pitch);
      });
    }

    function focusTabStop() {
      const stop = days.find(button => button.tabIndex === 0 && !button.disabled);
      if (stop) stop.focus();
    }

    function focusDayButton(ms) {
      const button = days.find(item => Number(item.dataset.ms) === ms);
      if (button && !button.disabled) button.focus();
    }

    function close() {
      if (pop.hidden) return;
      pop.hidden = true;
      trigger.setAttribute('aria-expanded', 'false');
      wrapper.classList.remove('is-open');
      if (current === api) current = null;
    }

    function open() {
      if (trigger.disabled || !pop.hidden) return;
      if (current) current.close();
      const c = cur();
      const lim = limits();
      let base = c === null ? today() : dayOf(c);
      if (lim.lo !== null && base < lim.lo) base = lim.lo;
      if (lim.hi !== null && base > lim.hi) base = lim.hi;
      focusMs = base;
      view = monthStart(base);
      pop.hidden = false;
      paint();
      position();
      centerTime();
      trigger.setAttribute('aria-expanded', 'true');
      wrapper.classList.add('is-open');
      current = api;
      focusTabStop();
    }

    function commit(ms) {
      const floor = floorMs();
      const value = format(floor !== null && ms < floor ? floor : ms);
      if (input.value === value) return;
      input.value = value;
      input.dispatchEvent(new Event('input', { bubbles: true }));
      input.dispatchEvent(new Event('change', { bubbles: true }));
    }

    function pick(ms) {
      const c = cur();
      const minutes = withTime ? (c === null ? DEFAULT_MINUTES : minuteOfDay(c)) : 0;
      focusMs = ms;
      view = monthStart(ms);
      commit(ms + minutes * MIN);
      paint();
      if (withTime) {
        focusDayButton(ms);
        centerTime(true);
      } else {
        close();
        trigger.focus();
      }
    }

    function setTime(part, value) {
      const c = cur();
      const base = c === null ? today() + DEFAULT_MINUTES * MIN : c;
      const mod = minuteOfDay(base);
      let hour = Math.floor(mod / 60);
      let minute = mod % 60;
      if (part === 'hour') hour = (Number(value) % 12) + (hour >= 12 ? 12 : 0);
      else if (part === 'minute') minute = Number(value);
      else hour = (hour % 12) + (value === 'PM' ? 12 : 0);
      commit(dayOf(base) + (hour * 60 + minute) * MIN);
    }

    function focusDay(ms) {
      if (!allowed(ms, limits())) return;
      focusMs = ms;
      view = monthStart(ms);
      paint();
      focusDayButton(ms);
    }

    const api = { wrapper, label: ownerLabel, close };

    trigger.addEventListener('click', () => {
      if (pop.hidden) open();
      else close();
    });

    if (ownerLabel) {
      const fromLabelChrome = target =>
        !wrapper.contains(target) &&
        !target.closest('button, a, input, select, textarea, .text-danger, .field-validation-error');
      ownerLabel.addEventListener('mousedown', event => {
        if (!fromLabelChrome(event.target)) return;
        event.preventDefault();
      });
      ownerLabel.addEventListener('click', event => {
        if (!fromLabelChrome(event.target)) return;
        event.preventDefault();
        if (trigger.disabled) return;
        trigger.focus();
        if (pop.hidden) open(); else close();
      });
    }

    trigger.addEventListener('keydown', event => {
      if (event.key === 'ArrowDown' && pop.hidden) {
        event.preventDefault();
        open();
      } else if (event.key === 'Escape' && !pop.hidden) {
        event.preventDefault();
        event.stopPropagation();
        close();
      } else if (clearable && (event.key === 'Backspace' || event.key === 'Delete')) {
        event.preventDefault();
        if (input.value !== '') {
          input.value = '';
          input.dispatchEvent(new Event('input', { bubbles: true }));
          input.dispatchEvent(new Event('change', { bubbles: true }));
        }
        close();
      }
    });

    prev.addEventListener('click', () => {
      view = shiftMonth(view, -1);
      paint();
      if (prev.disabled) focusTabStop();
    });

    next.addEventListener('click', () => {
      view = shiftMonth(view, 1);
      paint();
      if (next.disabled) focusTabStop();
    });

    grid.addEventListener('click', event => {
      const button = event.target.closest('.cal-day');
      if (button && !button.disabled) pick(Number(button.dataset.ms));
    });

    grid.addEventListener('keydown', event => {
      const button = event.target.closest('.cal-day');
      if (!button) return;
      const ms = Number(button.dataset.ms);
      const weekday = new Date(ms).getUTCDay();
      const target = {
        ArrowLeft: ms - DAY,
        ArrowRight: ms + DAY,
        ArrowUp: ms - 7 * DAY,
        ArrowDown: ms + 7 * DAY,
        Home: ms - weekday * DAY,
        End: ms + (6 - weekday) * DAY,
        PageUp: shiftMonth(ms, -1),
        PageDown: shiftMonth(ms, 1)
      }[event.key];
      if (target === undefined) return;
      event.preventDefault();
      focusDay(target);
    });

    if (cols) {
      cols.addEventListener('click', event => {
        const button = event.target.closest('.cal-opt');
        if (!button) return;
        markActive(button.dataset.part);
        setTime(button.dataset.part, button.dataset.v);
        centerTime(true);
      });
      cols.addEventListener('keydown', event => {
        const button = event.target.closest('.cal-opt');
        if (!button) return;
        const list = Array.from(button.parentNode.children);
        const i = list.indexOf(button);
        const to = { ArrowUp: i - 1, ArrowDown: i + 1, ArrowLeft: i - 1, ArrowRight: i + 1, Home: 0, End: list.length - 1 }[event.key];
        if (to === undefined) return;
        event.preventDefault();
        const target = list[Math.max(0, Math.min(list.length - 1, to))];
        if (target.disabled) return;
        target.focus({ preventScroll: true });
        markActive(target.dataset.part);
        setTime(target.dataset.part, target.dataset.v);
        centerTime(true);
      });
    }

    if (cols) {
      cols.addEventListener('focusin', event => {
        const button = event.target.closest('.cal-opt');
        if (button) markActive(button.dataset.part);
      });
    }
    if (cols) {
      ['wheel', 'pointerdown', 'touchstart'].forEach(type => {
        cols.addEventListener(type, event => {
          const col = event.target.closest('.cal-col');
          if (col) col._busy = false;
        }, { passive: true });
      });
    }
    todayBtn.addEventListener('click', () => pick(today()));
    if (clearBtn) {
      clearBtn.addEventListener('click', () => {
        if (input.value !== '') {
          input.value = '';
          input.dispatchEvent(new Event('input', { bubbles: true }));
          input.dispatchEvent(new Event('change', { bubbles: true }));
        }
        close();
        trigger.focus();
      });
    }

    if (doneBtn) {
      doneBtn.addEventListener('click', () => {
        close();
        trigger.focus();
      });
    }

    pop.addEventListener('mousedown', event => {
      if (!event.target.closest('button')) event.preventDefault();
    });
    pop.addEventListener('click', event => event.preventDefault());
    pop.addEventListener('keydown', event => {
      if (event.key !== 'Escape') return;
      event.preventDefault();
      event.stopPropagation();
      close();
      trigger.focus();
    });
    wrapper.addEventListener('focusout', event => {
      if (event.relatedTarget && !wrapper.contains(event.relatedTarget)) close();
    });

    const descriptor = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value');
    Object.defineProperty(input, 'value', {
      configurable: true,
      get() { return descriptor.get.call(this); },
      set(next) { descriptor.set.call(this, next); sync(); }
    });
    input.showPicker = () => open();

    new MutationObserver(sync).observe(input, { attributes: true, attributeFilter: ['hidden', 'disabled'] });
    if (input.form) input.form.addEventListener('reset', () => setTimeout(sync));
    sync();
  }

  function scan(root) {
    if (root.nodeType !== 1) return;
    const inputs = Array.from(root.querySelectorAll(SELECTOR));
    if (root.matches(SELECTOR)) inputs.push(root);
    inputs.forEach(input => {
      if (!known.has(input) && input.closest('.pv, .ff-cal-host') && !input.hasAttribute('data-native')) enhance(input);
    });
  }

  document.addEventListener('pointerdown', event => {
    if (!current || current.wrapper.contains(event.target)) return;
    if (current.label && current.label.contains(event.target) &&
        !event.target.closest('button, a, input, select, textarea, .text-danger, .field-validation-error')) return;
    current.close();
  });
  let lastWidth = window.innerWidth;
  window.addEventListener('resize', () => {
    if (window.innerWidth === lastWidth) return;
    lastWidth = window.innerWidth;
    if (current) current.close();
  });

  function boot() {
    scan(document.body);
    new MutationObserver(records => {
      records.forEach(record => {
        if (record.target.closest && record.target.closest('.ui-cal')) return;
        record.addedNodes.forEach(scan);
      });
    }).observe(document.body, { childList: true, subtree: true });
  }

  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', boot);
  else boot();
})();