(function () {
    'use strict';

    var MONTHS = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
    var MON3 = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
    var DAY3 = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'];
    var DOW2 = ['Su', 'Mo', 'Tu', 'We', 'Th', 'Fr', 'Sa'];
    var CAL_ICON = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="5" width="18" height="16" rx="3"/><path d="M8 3v4M16 3v4M3 10h18"/></svg>';

    function pad(n) { return (n < 10 ? '0' : '') + n; }
    function el(tag, cls, text) {
        var e = document.createElement(tag);
        if (cls) e.className = cls;
        if (text != null) e.textContent = text;
        return e;
    }
    function button(cls, text, label) {
        var b = el('button', cls, text);
        b.type = 'button';
        if (label) b.setAttribute('aria-label', label);
        return b;
    }
    function fire(node, type) { node.dispatchEvent(new Event(type, { bubbles: true })); }
    function time12(h, mi) { return (h % 12 || 12) + ':' + pad(mi) + ' ' + (h < 12 ? 'AM' : 'PM'); }

    function parseVal(v, kind) {
        if (!v) return null;
        var m;
        if (kind === 'time') {
            m = /^(\d{1,2}):(\d{2})/.exec(v);
            return m ? { y: null, m: null, d: null, h: +m[1], mi: +m[2] } : null;
        }
        m = /^(\d{4})-(\d{2})-(\d{2})(?:[T ](\d{2}):(\d{2}))?/.exec(v);
        return m ? { y: +m[1], m: +m[2] - 1, d: +m[3], h: m[4] ? +m[4] : 0, mi: m[5] ? +m[5] : 0 } : null;
    }

    var reduceMotion = window.matchMedia('(prefers-reduced-motion: reduce)');
    var offStyle = document.createElement('style');
    offStyle.textContent = '.uic-opt:disabled, .uic-ampm button:disabled { color: color-mix(in srgb, var(--uic-text) 30%, transparent); cursor: not-allowed; }';
    document.head.appendChild(offStyle);
    var WHEEL_STEP = 0.42;
    var WHEEL_MAX = 1.2;
    function paintWheel(list, pos) {
        var btns = list._btns, pitch = list._pitch;
        if (!btns || !pitch) return;
        var radius = pitch / WHEEL_STEP;
        var lo = Math.max(0, Math.floor(pos) - 5);
        var hi = Math.min(btns.length - 1, Math.ceil(pos) + 5);
        for (var i = lo; i <= hi; i++) {
            var d = i - pos;
            var far = Math.abs(d);
            if (reduceMotion.matches) continue;
            var a = Math.max(-WHEEL_MAX, Math.min(WHEEL_MAX, d * WHEEL_STEP));
            btns[i].style.transform = 'translateY(' + (radius * Math.sin(a) - d * pitch).toFixed(2) + 'px) translateZ(' +
                (radius * (Math.cos(a) - 1)).toFixed(2) + 'px) rotateX(' + (-a).toFixed(3) + 'rad)';
            btns[i].style.opacity = Math.max(0, 1 - far * 0.32).toFixed(2);
        }
    }

    function enhanceDate(inp) {
        var kind = inp.type;
        var hasDate = kind !== 'time';
        var withTime = kind === 'date' && (inp.hasAttribute('data-with-time') ||
            /pickup/i.test((inp.name || '') + ' ' + (inp.id || '')));
        var hasTime = kind !== 'date' || withTime;
        var timeSet = kind !== 'date';
        var min = hasDate && inp.min ? parseVal(inp.min, kind) : null;
        var max = hasDate && inp.max ? parseVal(inp.max, kind) : null;
        var minNow = inp.hasAttribute('data-min-now');
        var clamped = false;
        var now = new Date();
        var cur = { y: null, m: null, d: null, h: now.getHours(), mi: now.getMinutes() };
        var filled = false;
        var vy = now.getFullYear(), vm = now.getMonth();

        var wrap = el('div', 'uic-dt');
        inp.parentNode.insertBefore(wrap, inp);
        wrap.appendChild(inp);
        inp.type = 'hidden';

        var disp = el('input', 'uic-dt-input');
        disp.type = 'text';
        disp.autocomplete = 'off';
        disp.setAttribute('inputmode', 'none');
        disp.setAttribute('aria-haspopup', 'dialog');
        disp.placeholder = inp.getAttribute('placeholder') ||
            (kind === 'date' ? 'Select a date' : kind === 'time' ? 'Select a time' : 'Select date & time');
        if (inp.getAttribute('aria-label')) disp.setAttribute('aria-label', inp.getAttribute('aria-label'));
        disp.required = inp.required;
        disp.disabled = inp.disabled;
        var icon = button('uic-dt-icon', null, 'Open calendar');
        icon.innerHTML = CAL_ICON;
        icon.disabled = inp.disabled;
        wrap.appendChild(disp);
        wrap.appendChild(icon);

        var pop = null, listsEl = {}, calTitle, calGrid, preview, ampmBtns = {};

        function hasValue() { return filled; }
        function outVal() {
            if (!filled) return '';
            if (kind === 'time') return pad(cur.h) + ':' + pad(cur.mi);
            var ds = cur.y + '-' + pad(cur.m + 1) + '-' + pad(cur.d);
            return kind === 'date' ? ds : ds + 'T' + pad(cur.h) + ':' + pad(cur.mi);
        }
        function fmt() {
            if (!filled) return '';
            if (kind === 'time') return time12(cur.h, cur.mi);
            var dt = new Date(cur.y, cur.m, cur.d);
            var s = DAY3[dt.getDay()] + ' ' + cur.d + ' ' + MON3[cur.m];
            if (withTime) return timeSet ? s + ', ' + time12(cur.h, cur.mi) : s + ' ' + cur.y;
            return kind === 'date' ? s + ' ' + cur.y : s + ', ' + time12(cur.h, cur.mi);
        }
        function clampPast() {
            clamped = false;
            if (!minNow || !hasTime || !filled || cur.d == null) return;
            var n = new Date();
            if (cur.y !== n.getFullYear() || cur.m !== n.getMonth() || cur.d !== n.getDate()) return;
            if (cur.h * 60 + cur.mi < n.getHours() * 60 + n.getMinutes()) {
                cur.h = n.getHours();
                cur.mi = n.getMinutes();
                clamped = true;
            }
        }
        function commit() {
            clampPast();
            inp.value = outVal();
            disp.value = fmt();
            if (preview) preview.textContent = fmt() || (hasDate ? 'Select a date' : 'Select a time');
            fire(inp, 'input');
            fire(inp, 'change');
        }
        function loadFromInput() {
            var st = parseVal(inp.value, kind);
            var n = new Date();
            if (st) {
                if (withTime) { st.h = cur.h; st.mi = cur.mi; }
                cur = st; filled = true;
                if (hasDate) { vy = st.y; vm = st.m; }
            } else {
                cur = { y: null, m: null, d: null, h: n.getHours(), mi: n.getMinutes() };
                filled = false;
                vy = n.getFullYear(); vm = n.getMonth();
            }
            disp.value = fmt();
        }
        loadFromInput();

        function dayOff(y, m, d) {
            var k = y * 10000 + m * 100 + d;
            if (minNow) {
                var t0 = new Date();
                if (k < t0.getFullYear() * 10000 + t0.getMonth() * 100 + t0.getDate()) return true;
            }
            if (min && k < min.y * 10000 + min.m * 100 + min.d) return true;
            if (max && k > max.y * 10000 + max.m * 100 + max.d) return true;
            return false;
        }
        function ensureDate() {
            if (hasDate && cur.d == null) {
                var n = new Date();
                cur.y = n.getFullYear(); cur.m = n.getMonth(); cur.d = n.getDate();
                vy = cur.y; vm = cur.m;
            }
            filled = true;
        }

        function renderCal() {
            if (!calGrid) return;
            calTitle.textContent = MONTHS[vm] + ' ' + vy;
            calGrid.innerHTML = '';
            var first = new Date(vy, vm, 1).getDay();
            var dim = new Date(vy, vm + 1, 0).getDate();
            var t = new Date();
            var i;
            for (i = 0; i < first; i++) calGrid.appendChild(el('span', 'uic-day uic-empty'));
            for (i = 1; i <= dim; i++) {
                (function (d) {
                    var b = button('uic-day', String(d));
                    if (filled && cur.y === vy && cur.m === vm && cur.d === d) b.classList.add('is-sel');
                    if (t.getFullYear() === vy && t.getMonth() === vm && t.getDate() === d) b.classList.add('is-today');
                    if (dayOff(vy, vm, d)) b.disabled = true;
                    b.addEventListener('click', function () {
                        cur.y = vy; cur.m = vm; cur.d = d; filled = true;
                        commit(); renderCal(); renderTime();
                        if (clamped) centerActive(true);
                        if (kind === 'date' && !withTime) close();
                    });
                    calGrid.appendChild(b);
                })(i);
            }
        }
        function renderTime() {
            if (!pop || !hasTime) return;
            var h12 = cur.h % 12 || 12;
            Array.prototype.forEach.call(listsEl.hour.children, function (b) { b.classList.toggle('is-sel', filled && timeSet && +b.dataset.v === h12); });
            Array.prototype.forEach.call(listsEl.min.children, function (b) { b.classList.toggle('is-sel', filled && timeSet && +b.dataset.v === cur.mi); });
            ampmBtns.AM.classList.toggle('is-sel', cur.h < 12);
            ampmBtns.PM.classList.toggle('is-sel', cur.h >= 12);
            var n = new Date();
            var onToday = minNow && (cur.d == null || (cur.y === n.getFullYear() && cur.m === n.getMonth() && cur.d === n.getDate()));
            var pm = cur.h >= 12;
            Array.prototype.forEach.call(listsEl.hour.children, function (b) {
                if (b.classList.contains('uic-opt')) b.disabled = !!onToday && ((+b.dataset.v % 12) + (pm ? 12 : 0)) < n.getHours();
            });
            Array.prototype.forEach.call(listsEl.min.children, function (b) {
                if (b.classList.contains('uic-opt')) b.disabled = !!onToday && cur.h === n.getHours() && +b.dataset.v < n.getMinutes();
            });
            ampmBtns.AM.disabled = !!onToday && n.getHours() >= 12;
        }
        function centerActive(smooth) {
            var animate = smooth && !reduceMotion.matches;
            [['hour', cur.h % 12 || 12], ['min', cur.mi]].forEach(function (c) {
                var l = listsEl[c[0]]; if (!l || !l._btns || l._btns.length < 2) return;
                var a = l.querySelector('.is-sel') || l.querySelector('[data-v="' + c[1] + '"]');
                if (!a) return;
                l._pitch = l._btns[1].offsetTop - l._btns[0].offsetTop;
                l._base = l._btns[0].offsetTop - (l.clientHeight - a.offsetHeight) / 2;
                var top = l._base + l._btns.indexOf(a) * l._pitch;
                l._target = top;
                if (Math.abs(l.scrollTop - top) < 1) {
                    l._busy = false;
                    paintWheel(l, (top - l._base) / l._pitch);
                    return;
                }
                l._busy = true;
                clearTimeout(l._timer);
                l._timer = setTimeout(function () { l._busy = false; }, animate ? 1200 : 200);
                l.scrollTo({ top: top, behavior: animate ? 'smooth' : 'auto' });
                paintWheel(l, ((animate ? l.scrollTop : top) - l._base) / l._pitch);
            });
        }
        function queueWheel(l) {
            if (l._raf) return;
            l._raf = requestAnimationFrame(function () {
                l._raf = 0;
                if (!pop || !l._pitch) return;
                var pos = (l.scrollTop - l._base) / l._pitch;
                paintWheel(l, pos);
                if (l._busy) {
                    if (Math.abs(l.scrollTop - l._target) < 1) l._busy = false;
                    return;
                }
                var b = l._btns[Math.max(0, Math.min(l._btns.length - 1, Math.round(pos)))];
                clearTimeout(l._settle);
                if (b.disabled) {
                    l._settle = setTimeout(function () { if (pop) centerActive(true); }, 220);
                    return;
                }
                var v = +b.dataset.v;
                var curV = l._part === 'hour' ? (cur.h % 12 || 12) : cur.mi;
                if (timeSet && filled && v === curV) return;
                ensureDate(); timeSet = true;
                if (l._part === 'hour') cur.h = (v % 12) + (cur.h >= 12 ? 12 : 0);
                else cur.mi = v;
                commit(); renderTime(); renderCal();
                if (clamped) centerActive(true);
            });
        }

        function build() {
            pop = el('div', 'uic-pop');
            pop.setAttribute('role', 'dialog');
            var body = el('div', 'uic-pop-body');
            pop.appendChild(body);

            if (hasDate) {
                var cal = el('div', 'uic-cal');
                var head = el('div', 'uic-cal-head');
                var prev = button('uic-nav', '\u2039', 'Previous month');
                var next = button('uic-nav', '\u203A', 'Next month');
                calTitle = el('div', 'uic-cal-title');
                prev.addEventListener('click', function () { vm--; if (vm < 0) { vm = 11; vy--; } renderCal(); });
                next.addEventListener('click', function () { vm++; if (vm > 11) { vm = 0; vy++; } renderCal(); });
                head.appendChild(prev); head.appendChild(calTitle); head.appendChild(next);
                var dow = el('div', 'uic-cal-dow');
                DOW2.forEach(function (d) { dow.appendChild(el('span', null, d)); });
                calGrid = el('div', 'uic-cal-grid');
                cal.appendChild(head); cal.appendChild(dow); cal.appendChild(calGrid);
                body.appendChild(cal);
            }

            if (hasTime) {
                var tm = el('div', 'uic-time');
                var ap = el('div', 'uic-ampm');
                ['AM', 'PM'].forEach(function (k) {
                    var b = button(null, k);
                    b.addEventListener('click', function () {
                        ensureDate(); timeSet = true;
                        if (k === 'AM' && cur.h >= 12) cur.h -= 12;
                        if (k === 'PM' && cur.h < 12) cur.h += 12;
                        commit(); renderTime(); renderCal();
                    });
                    ampmBtns[k] = b; ap.appendChild(b);
                });
                tm.appendChild(ap);
                var cols = el('div', 'uic-cols');
                [['hour', 'Hour'], ['min', 'Min']].forEach(function (c) {
                    var col = el('div', 'uic-col');
                    col.appendChild(el('div', 'uic-col-label', c[1]));
                    var list = el('div', 'uic-col-list');
                    var from = c[0] === 'hour' ? 1 : 0, to = c[0] === 'hour' ? 12 : 59;
                    for (var n = from; n <= to; n++) {
                        (function (v) {
                            var b = button('uic-opt', c[0] === 'hour' ? String(v) : pad(v));
                            b.dataset.v = v;
                            b.addEventListener('click', function () {
                                ensureDate(); timeSet = true;
                                if (c[0] === 'hour') cur.h = (v % 12) + (cur.h >= 12 ? 12 : 0);
                                else cur.mi = v;
                                commit(); renderTime(); renderCal(); centerActive(true);
                            });
                            list.appendChild(b);
                        })(n);
                    }
                    list._btns = Array.prototype.slice.call(list.children).filter(function (n) { return n.classList.contains('uic-opt'); });
                    list._part = c[0];
                    list.style.scrollSnapType = 'y mandatory';
                    list.style.perspective = '520px';
                    list.addEventListener('scroll', function () { queueWheel(list); }, { passive: true });
                    listsEl[c[0]] = list; col.appendChild(list); cols.appendChild(col);
                });
                tm.appendChild(cols);
                body.appendChild(tm);
            }

            var foot = el('div', 'uic-pop-foot');
            var today = button('uic-today', 'Today');
            today.addEventListener('click', function () {
                var n = new Date();
                if (hasDate) { cur.y = n.getFullYear(); cur.m = n.getMonth(); cur.d = n.getDate(); vy = cur.y; vm = cur.m; }
                if (hasTime) { cur.h = n.getHours(); cur.mi = n.getMinutes(); timeSet = true; }
                filled = true;
                commit(); renderCal(); renderTime(); centerActive(true);
            });
            preview = el('div', 'uic-preview');
            var done = button('uic-done', 'Done');
            done.addEventListener('click', close);
            foot.appendChild(today); foot.appendChild(preview); foot.appendChild(done);
            pop.appendChild(foot);
        }

        function place() {
            if (!pop) return;
            var r = wrap.getBoundingClientRect();
            var pw = pop.offsetWidth, ph = pop.offsetHeight;
            var vw = document.documentElement.clientWidth, vh = window.innerHeight;
            var left = Math.min(Math.max(8, r.left), Math.max(8, vw - pw - 8));
            var top = r.bottom + 6;
            if (top + ph > vh - 8 && r.top - ph - 6 > 8) top = r.top - ph - 6;
            top = Math.max(8, Math.min(top, vh - ph - 8));
            pop.style.left = left + 'px';
            pop.style.top = top + 'px';
        }
        function onDocDown(e) { if (pop && !pop.contains(e.target) && !wrap.contains(e.target)) close(); }
        function onKey(e) { if (e.key === 'Escape') { close(); disp.focus(); } }
        function onMove(e) { if (pop && !(e.target && e.target.nodeType === 1 && pop.contains(e.target))) place(); }

        function open() {
            if (pop || disp.disabled) return;
            loadFromInput();
            build();
            document.body.appendChild(pop);
            wrap.classList.add('is-open');
            renderCal(); renderTime();
            preview.textContent = fmt() || (hasDate ? 'Select a date' : 'Select a time');
            place(); centerActive(false);
            document.addEventListener('mousedown', onDocDown, true);
            document.addEventListener('keydown', onKey);
            window.addEventListener('scroll', onMove, true);
            window.addEventListener('resize', place);
        }
        function close() {
            if (!pop) return;
            pop.remove(); pop = null; listsEl = {}; ampmBtns = {}; calGrid = calTitle = preview = null;
            wrap.classList.remove('is-open');
            document.removeEventListener('mousedown', onDocDown, true);
            document.removeEventListener('keydown', onKey);
            window.removeEventListener('scroll', onMove, true);
            window.removeEventListener('resize', place);
        }
        function toggle() { pop ? close() : open(); }

        disp.addEventListener('click', toggle);
        icon.addEventListener('click', toggle);
        disp.addEventListener('beforeinput', function (e) { e.preventDefault(); });
        disp.addEventListener('paste', function (e) { e.preventDefault(); });
        disp.addEventListener('keydown', function (e) {
            if (e.key === 'Enter' || e.key === ' ' || e.key === 'ArrowDown') { e.preventDefault(); open(); }
            else if ((e.key === 'Backspace' || e.key === 'Delete') && !inp.required) { e.preventDefault(); filled = false; cur.d = null; commit(); }
            else if (e.key !== 'Tab' && e.key !== 'Escape' && !e.ctrlKey && !e.metaKey) e.preventDefault();
        });
        if (inp.id) {
            var labels = document.querySelectorAll('label[for="' + (window.CSS && CSS.escape ? CSS.escape(inp.id) : inp.id) + '"]');
            Array.prototype.forEach.call(labels, function (l) {
                l.addEventListener('click', function (e) { e.preventDefault(); disp.focus(); open(); });
            });
        }
        var form = inp.form;
        if (form) form.addEventListener('reset', function () { setTimeout(function () { loadFromInput(); }, 0); });
    }

    function enhanceStepper(inp) {
        var wrap = el('div', 'uic-step');
        inp.parentNode.insertBefore(wrap, inp);
        var minus = button('uic-step-btn', '\u2212', 'Decrease');
        var plus = button('uic-step-btn', '+', 'Increase');
        wrap.appendChild(minus); wrap.appendChild(inp); wrap.appendChild(plus);
        inp.classList.add('uic-step-input');

        function stepSize() { var s = parseFloat(inp.step); return isFinite(s) && s > 0 ? s : 1; }
        function lo() { return inp.min !== '' ? parseFloat(inp.min) : 0; }
        function hi() { return inp.max !== '' ? parseFloat(inp.max) : Infinity; }
        function sync() {
            var v = parseFloat(inp.value); if (isNaN(v)) v = lo();
            minus.disabled = inp.disabled || v <= lo();
            plus.disabled = inp.disabled || v >= hi();
        }
        function nudge(dir) {
            var s = stepSize(), v = parseFloat(inp.value);
            if (isNaN(v)) {
                var start = parseFloat(inp.getAttribute('data-start'));
                if (dir > 0 && isFinite(start)) {
                    inp.value = start;
                    fire(inp, 'input'); fire(inp, 'change'); sync();
                    return;
                }
                v = lo();
            }
            var n = Math.min(hi(), Math.max(lo(), v + dir * s));
            n = +n.toFixed((String(s).split('.')[1] || '').length);
            inp.value = n;
            fire(inp, 'input'); fire(inp, 'change'); sync();
        }
        minus.addEventListener('click', function () { nudge(-1); });
        plus.addEventListener('click', function () { nudge(1); });
        inp.addEventListener('input', sync);
        inp.addEventListener('change', sync);
        inp.addEventListener('keydown', function (e) {
            if (e.key === 'ArrowUp') { e.preventDefault(); nudge(1); }
            if (e.key === 'ArrowDown') { e.preventDefault(); nudge(-1); }
        });
        if (inp.form) inp.form.addEventListener('reset', function () { setTimeout(sync, 0); });
        sync();
    }

    function enhanceSelect(sel) {
        var wrap = el('div', 'uic-sel');
        sel.parentNode.insertBefore(wrap, sel);
        wrap.appendChild(sel);
        sel.classList.add('uic-sel-native');
        sel.tabIndex = -1;
        sel.setAttribute('aria-hidden', 'true');

        var btn = button('uic-sel-btn');
        btn.setAttribute('aria-haspopup', 'listbox');
        var label = el('span', 'uic-sel-label');
        var chev = el('span', 'uic-sel-chev', '\u25BC');
        btn.appendChild(label); btn.appendChild(chev);
        var menu = el('ul', 'uic-sel-menu');
        menu.setAttribute('role', 'listbox');
        menu.hidden = true;
        wrap.appendChild(btn); wrap.appendChild(menu);
        btn.disabled = sel.disabled;

        var items = [], hl = -1, typed = '', typedAt = 0;
        Array.prototype.forEach.call(sel.options, function (o, i) {
            var li = el('li', 'uic-sel-opt');
            li.setAttribute('role', 'option');
            li.appendChild(el('span', null, o.text));
            li.appendChild(el('span', 'uic-sel-check', '\u2713'));
            li.addEventListener('mousedown', function (e) { e.preventDefault(); choose(i); });
            li.addEventListener('mousemove', function () { setHl(i); });
            if (o.disabled) li.style.display = 'none';
            menu.appendChild(li); items.push(li);
        });

        function sync() {
            var o = sel.options[sel.selectedIndex];
            label.textContent = o ? o.text : '';
            label.classList.toggle('is-placeholder', !o || o.value === '' || o.hasAttribute('data-placeholder'));
            items.forEach(function (li, i) { li.classList.toggle('is-sel', i === sel.selectedIndex); li.setAttribute('aria-selected', i === sel.selectedIndex); });
        }
        function setHl(i) {
            hl = i;
            items.forEach(function (li, k) { li.classList.toggle('is-hl', k === i); });
            if (items[i]) items[i].scrollIntoView({ block: 'nearest' });
        }
        function isOpen() { return !menu.hidden; }
        function open() {
            if (btn.disabled || isOpen()) return;
            menu.hidden = false; wrap.classList.add('is-open'); wrap.classList.remove('uic-up');
            var r = menu.getBoundingClientRect();
            if (r.bottom > window.innerHeight - 8 && wrap.getBoundingClientRect().top > r.height + 16) wrap.classList.add('uic-up');
            setHl(sel.selectedIndex);
        }
        function close() { menu.hidden = true; wrap.classList.remove('is-open'); }
        function choose(i) {
            if (i < 0 || !items[i]) return;
            sel.selectedIndex = i; sync(); close();
            fire(sel, 'input'); fire(sel, 'change');
        }
        function move(dir) {
            var i = hl;
            do { i += dir; } while (items[i] && sel.options[i].disabled);
            if (items[i]) setHl(i);
        }

        btn.addEventListener('click', function () { isOpen() ? close() : open(); });
        btn.addEventListener('blur', close);
        btn.addEventListener('keydown', function (e) {
            if (e.key === 'ArrowDown') { e.preventDefault(); isOpen() ? move(1) : open(); }
            else if (e.key === 'ArrowUp') { e.preventDefault(); isOpen() ? move(-1) : open(); }
            else if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); isOpen() ? choose(hl) : open(); }
            else if (e.key === 'Escape') { close(); }
            else if (e.key.length === 1 && !e.ctrlKey && !e.metaKey) {
                var t = Date.now(); typed = (t - typedAt > 700 ? '' : typed) + e.key.toLowerCase(); typedAt = t;
                for (var i = 0; i < sel.options.length; i++) {
                    if (sel.options[i].text.toLowerCase().indexOf(typed) === 0) { isOpen() ? setHl(i) : choose(i); break; }
                }
            }
        });
        sel.addEventListener('change', sync);
        if (sel.form) sel.form.addEventListener('reset', function () { setTimeout(sync, 0); });
        sync();
    }

    var ADD_RE = /^\+?\s*add\s+(another\s+)?item$/i;

    function adoptAddButtons(root) {
        root.querySelectorAll('button, a, input[type=button]').forEach(function (b) {
            if (b.dataset.uicAdd || b.hasAttribute('data-no-ui') || b.hasAttribute('data-add-item') || b.closest('.pv')) return;
            var t = (b.tagName === 'INPUT' ? b.value : b.textContent || '').trim();
            if (!ADD_RE.test(t)) return;
            b.dataset.uicAdd = '1';
            if (b.tagName === 'INPUT') b.value = '+ Add another item'; else b.textContent = '+ Add another item';
            b.classList.add('uic-add-btn');
            if (!b.parentNode.classList.contains('uic-add-item')) {
                var box = el('div', 'uic-add-item');
                b.parentNode.insertBefore(box, b);
                box.appendChild(b);
            }
        });
    }

    function reindex(row, idx) {
        row.querySelectorAll('[name],[id],[for],[data-valmsg-for]').forEach(function (n) {
            ['name', 'id', 'for', 'data-valmsg-for'].forEach(function (a) {
                var v = n.getAttribute(a);
                if (v) n.setAttribute(a, v.replace(/\[\d+\]/g, '[' + idx + ']').replace(/_\d+__/g, '_' + idx + '__'));
            });
        });
    }
    function clearRow(row) {
        row.querySelectorAll('input, textarea, select').forEach(function (n) {
            if (n.type === 'hidden') return;
            if (n.type === 'checkbox' || n.type === 'radio') n.checked = false;
            else if (n.tagName === 'SELECT') n.selectedIndex = 0;
            else n.value = '';
        });
    }
    function initCloners(root) {
        root.querySelectorAll('[data-uic-add]').forEach(function (b) {
            if (b.dataset.uicCloner) return;
            var target = document.querySelector(b.getAttribute('data-uic-add'));
            var rows = target && target.querySelectorAll('[data-item-row]');
            if (!rows || !rows.length) return;
            b.dataset.uicCloner = '1';
            var tpl = rows[0].cloneNode(true);
            b.addEventListener('click', function (e) {
                e.preventDefault();
                var all = target.querySelectorAll('[data-item-row]');
                var row = tpl.cloneNode(true);
                reindex(row, all.length); clearRow(row);
                all[all.length - 1].after(row);
                enhance(row);
                fire(row, 'uic:item-added');
            });
        });
    }

    var NUM_RE = /^[\s\u25B2\u25BC+\-\u2013]*\d/;
    var EMPTY_RE = /^[\s\u2014\u2013-]*$/;
    function adoptTables(root) {
        root.querySelectorAll('details').forEach(function (d) {
            var s = d.querySelector(':scope > summary');
            if (!s || d.classList.contains('uic-tt') || d.closest('.pv') || !/view as table/i.test(s.textContent)) return;
            d.classList.add('uic-tt');
            s.textContent = 'View as table';
        });
        root.querySelectorAll('details.uic-tt table').forEach(function (t) {
            if (t.dataset.uiNum) return;
            t.dataset.uiNum = '1';
            var rows = t.tBodies.length ? t.tBodies[0].rows : t.rows;
            var cols = rows.length ? rows[0].cells.length : 0;
            for (var c = 1; c < cols; c++) {
                var numeric = true, any = false;
                for (var r = 0; r < rows.length; r++) {
                    var cell = rows[r].cells[c]; if (!cell) continue;
                    var txt = cell.textContent.trim();
                    if (EMPTY_RE.test(txt)) continue;
                    any = true;
                    if (!NUM_RE.test(txt)) { numeric = false; break; }
                }
                if (!numeric || !any) continue;
                for (var k = 0; k < t.rows.length; k++) if (t.rows[k].cells[c]) t.rows[k].cells[c].classList.add('num');
            }
        });
    }

    function skip(n) { return n.dataset.uiDone || n.hasAttribute('data-no-ui') || n.closest('.ui-date, .ui-select, .qty-box, .uic-dt, .uic-step, .uic-sel'); }

    function enhance(root) {
        root = root || document;
        initCloners(root);
        adoptAddButtons(root);
        adoptTables(root);

        root.querySelectorAll('input[type=date], input[type=datetime-local], input[type=time]').forEach(function (n) {
            if (skip(n)) return; n.dataset.uiDone = '1'; enhanceDate(n);
        });
        root.querySelectorAll('input[type=number]').forEach(function (n) {
            if (skip(n)) return;
            var key = (n.name || '') + ' ' + (n.id || '');
            if (n.hasAttribute('data-stepper') || /quantit|qty/i.test(key)) { n.dataset.uiDone = '1'; enhanceStepper(n); }
        });
        root.querySelectorAll('select').forEach(function (n) {
            if (skip(n) || n.multiple || n.size > 1) return;
            var key = (n.name || '') + ' ' + (n.id || '');
            if (n.hasAttribute('data-uic-select') || /unit/i.test(key)) { n.dataset.uiDone = '1'; enhanceSelect(n); }
        });
    }

    function init() {
        enhance(document);
        new MutationObserver(function (muts) {
            muts.forEach(function (m) {
                m.addedNodes.forEach(function (n) { if (n.nodeType === 1 && !n.closest('.uic-pop')) enhance(n); });
            });
        }).observe(document.body, { childList: true, subtree: true });
    }

    window.UicControls = { enhance: enhance };
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init); else init();
})();