(function () {
  'use strict';

  function round2(n) {
    return Math.round(n * 100) / 100;
  }

  function parseQty(raw) {
    if (!raw) return NaN;
    var cleaned = String(raw).trim().replace(',', '.');
    if (!cleaned) return NaN;
    var n = parseFloat(cleaned);
    return isFinite(n) ? n : NaN;
  }

  document.querySelectorAll('[data-ff-qty]').forEach(function (box) {
    var input = box.querySelector('.qty-input');
    var minus = box.querySelector('[data-ff-step="-1"]');
    var plus  = box.querySelector('[data-ff-step="1"]');
    if (!input || !minus || !plus) return;

    var step  = parseFloat(input.getAttribute('step'));
    if (!isFinite(step) || step <= 0) step = 0.5;
    var start = parseFloat(input.getAttribute('data-start'));
    if (!isFinite(start) || start <= 0) start = 1;
    var min   = parseFloat(input.getAttribute('min'));
    if (!isFinite(min)) min = 0;

    function sync() {
      var v = parseQty(input.value);
      minus.disabled = input.disabled || isNaN(v) || v <= min;
      plus.disabled  = input.disabled;
    }

    function setVal(val) {
      input.value = val === '' ? '' : String(round2(val));
      input.dispatchEvent(new Event('input', { bubbles: true }));
      input.dispatchEvent(new Event('change', { bubbles: true }));
      sync();
    }

    function nudge(dir) {
      if (input.disabled) return;
      var v = parseQty(input.value);
      if (isNaN(v)) {
        if (dir > 0) setVal(start);
        return;
      }
      var next = round2(v + dir * step);
      if (next <= min) setVal('');
      else setVal(next);
    }

    minus.addEventListener('click', function () { nudge(-1); });
    plus.addEventListener('click', function () { nudge(1); });

    input.addEventListener('input', function () {
      var v = input.value;
      var out = '';
      var dotSeen = false;
      for (var i = 0; i < v.length; i++) {
        var ch = v[i];
        if (ch >= '0' && ch <= '9') out += ch;
        else if ((ch === '.' || ch === ',') && !dotSeen) {
          dotSeen = true;
          out += ch;
        }
      }
      if (out !== v) input.value = out;
      sync();
    });

    input.addEventListener('blur', function () {
      var v = parseQty(input.value);
      if (isNaN(v) || v <= min) {
        if (input.value !== '') input.value = '';
      } else {
        input.value = String(round2(v));
      }
      sync();
    });

    input.addEventListener('keydown', function (e) {
      if (e.key === 'ArrowUp') { e.preventDefault(); nudge(1); }
      else if (e.key === 'ArrowDown') { e.preventDefault(); nudge(-1); }
    });

    if (input.form) {
      input.form.addEventListener('submit', function () {
        var v = parseQty(input.value);
        if (isNaN(v) || v <= min) input.value = '';
        else input.value = String(round2(v));
      });
      input.form.addEventListener('reset', function () {
        setTimeout(sync, 0);
      });
    }

    sync();
  });
})();