(function () {
  'use strict';


  const MAX_HEIGHT = 288;
  const MIN_ROOM = 160;
  const known = new WeakSet();
  let counter = 0;
  let current = null;

  function accessibleName(select) {
    const own = select.getAttribute('aria-label');
    if (own) return own;
    const label = select.closest('label') || (select.labels && select.labels[0]);
    if (!label) return '';
    const direct = Array.from(label.childNodes)
      .filter(node => node.nodeType === 3)
      .map(node => node.textContent)
      .join(' ')
      .replace(/\s+/g, ' ')
      .trim();
    if (direct) return direct;
    const copy = label.cloneNode(true);
    copy.querySelectorAll('select, .field-validation-error, .text-danger').forEach(node => node.remove());
    return copy.textContent.replace(/\s+/g, ' ').trim();
  }

  function release(wrapper, select) {
    wrapper.replaceWith(select);
    select.classList.remove('ui-select-native');
    select.removeAttribute('tabindex');
    select.removeAttribute('aria-hidden');
  }

  function watch(select, sync) {
    ['value', 'selectedIndex'].forEach(prop => {
      const desc = Object.getOwnPropertyDescriptor(HTMLSelectElement.prototype, prop);
      Object.defineProperty(select, prop, {
        configurable: true,
        get() { return desc.get.call(this); },
        set(next) { desc.set.call(this, next); sync(); }
      });
    });
  }

  function enhance(select) {
    known.add(select);
    const id = 'ui-select-' + (++counter);
    const name = accessibleName(select);
    let items = [];
    let active = -1;
    let typed = '';
    let typedTimer = 0;

    const wrapper = document.createElement('div');
    wrapper.className = 'ui-select';

    const valueEl = document.createElement('span');
    valueEl.className = 'ui-select-value';

    const trigger = document.createElement('button');
    trigger.type = 'button';
    trigger.className = 'input ui-select-trigger';
    trigger.setAttribute('role', 'combobox');
    trigger.setAttribute('aria-haspopup', 'listbox');
    trigger.setAttribute('aria-expanded', 'false');
    trigger.setAttribute('aria-controls', id + '-list');
    if (name) trigger.setAttribute('aria-label', name);
    trigger.append(valueEl);

    const menu = document.createElement('ul');
    menu.id = id + '-list';
    menu.className = 'ui-select-menu';
    menu.setAttribute('role', 'listbox');
    menu.hidden = true;
    if (name) menu.setAttribute('aria-label', name);

    select.parentNode.insertBefore(wrapper, select);
    wrapper.append(trigger, menu, select);
    select.classList.add('ui-select-native');
    select.tabIndex = -1;
    select.setAttribute('aria-hidden', 'true');

    function sync() {
      const option = select.selectedIndex >= 0 ? select.options[select.selectedIndex] : null;
      const isPlaceholder = opt => !opt || opt.value === '' || opt.hasAttribute('data-placeholder');
      const empty = isPlaceholder(option);
      const text = option ? option.text.trim() : '';
      valueEl.textContent = text || 'Choose';
      valueEl.classList.toggle('is-placeholder', empty);
      wrapper.hidden = select.hidden;
      trigger.disabled = select.disabled;
    }

    function build() {
      menu.textContent = '';
      const nodes = [];
      let group = null;
      items = Array.from(select.options).map((option, index) => {
        const parent = option.parentElement;
        const inGroup = parent.tagName === 'OPTGROUP';
        if (inGroup && parent !== group) {
          const heading = document.createElement('li');
          heading.className = 'ui-select-group';
          heading.setAttribute('role', 'presentation');
          heading.textContent = parent.label;
          nodes.push(heading);
        }
        group = inGroup ? parent : null;
        const li = document.createElement('li');
        li.id = id + '-o' + index;
        li.dataset.index = String(index);
        li.className = 'ui-select-option' + ((option.value === '' || option.hasAttribute('data-placeholder')) ? ' is-placeholder' : '');
        li.setAttribute('role', 'option');
        li.setAttribute('aria-selected', String(index === select.selectedIndex));
        if (option.disabled) li.setAttribute('aria-disabled', 'true');
        li.textContent = option.text;
        nodes.push(li);
        return li;
      });
      menu.append(...nodes);
    }

    function setActive(index) {
      if (items[active]) items[active].classList.remove('is-active');
      active = index;
      const li = items[index];
      if (!li) {
        trigger.removeAttribute('aria-activedescendant');
        return;
      }
      li.classList.add('is-active');
      trigger.setAttribute('aria-activedescendant', li.id);
      const top = li.offsetTop;
      const bottom = top + li.offsetHeight;
      if (top < menu.scrollTop) menu.scrollTop = top - 6;
      else if (bottom > menu.scrollTop + menu.clientHeight) menu.scrollTop = bottom - menu.clientHeight + 6;
    }

    function step(from, dir) {
      for (let i = from + dir; i >= 0 && i < select.options.length; i += dir) {
        if (!select.options[i].disabled) return i;
      }
      return from;
    }

    function position() {
      menu.classList.remove('is-up', 'is-right');
      menu.style.maxHeight = '';
      const rect = trigger.getBoundingClientRect();
      const below = window.innerHeight - rect.bottom - 12;
      const above = rect.top - 12;
      const up = below < MIN_ROOM && above > below;
      menu.classList.toggle('is-up', up);
      menu.style.maxHeight = Math.max(120, Math.min(MAX_HEIGHT, up ? above : below)) + 'px';
      const width = menu.getBoundingClientRect().width;
      menu.classList.toggle('is-right', rect.left + width > window.innerWidth - 8 && rect.right - width >= 8);
    }

    function close() {
      if (menu.hidden) return;
      menu.hidden = true;
      trigger.setAttribute('aria-expanded', 'false');
      trigger.removeAttribute('aria-activedescendant');
      wrapper.classList.remove('is-open');
      active = -1;
      if (current === api) current = null;
    }

    function open() {
      if (trigger.disabled || !menu.hidden) return;
      if (current) current.close();
      build();
      menu.hidden = false;
      position();
      trigger.setAttribute('aria-expanded', 'true');
      wrapper.classList.add('is-open');
      current = api;
      let start = select.selectedIndex;
      if (start < 0 || select.options[start].disabled) start = step(-1, 1);
      setActive(start);
    }

    function choose(index) {
      if (select.selectedIndex !== index) {
        select.selectedIndex = index;
        select.dispatchEvent(new Event('input', { bubbles: true }));
        select.dispatchEvent(new Event('change', { bubbles: true }));
      }
      close();
      trigger.focus();
    }

    function typeahead(char) {
      clearTimeout(typedTimer);
      typed += char.toLowerCase();
      typedTimer = setTimeout(() => { typed = ''; }, 600);
      const found = Array.from(select.options).findIndex(option =>
        !option.disabled && option.text.trim().toLowerCase().startsWith(typed));
      if (found < 0) return;
      if (menu.hidden) open();
      setActive(found);
    }

    const ownerLabel = select.closest('label') || (select.labels && select.labels[0]);
    const api = { wrapper, label: ownerLabel, close };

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
        if (menu.hidden) open(); else close();
      });
    }

    trigger.addEventListener('click', () => {
      trigger.focus();
      if (menu.hidden) open(); else close();
    });

    trigger.addEventListener('keydown', event => {
      const isOpen = !menu.hidden;
      switch (event.key) {
        case 'ArrowDown':
        case 'ArrowUp':
          event.preventDefault();
          if (!isOpen) open();
          else setActive(step(active, event.key === 'ArrowDown' ? 1 : -1));
          break;
        case 'Home':
        case 'End':
          if (isOpen) {
            event.preventDefault();
            setActive(event.key === 'Home' ? step(-1, 1) : step(items.length, -1));
          }
          break;
        case 'Enter':
        case ' ':
          event.preventDefault();
          if (!isOpen) open();
          else if (active >= 0) choose(active);
          else close();
          break;
        case 'Escape':
          if (isOpen) {
            event.preventDefault();
            event.stopPropagation();
            close();
          }
          break;
        case 'Tab':
          close();
          break;
        default:
          if (event.key.length === 1 && !event.ctrlKey && !event.metaKey && !event.altKey) typeahead(event.key);
      }
    });

    trigger.addEventListener('keyup', event => {
      if (event.key === ' ') event.preventDefault();
    });

    trigger.addEventListener('blur', close);

    menu.addEventListener('mousedown', event => event.preventDefault());

    menu.addEventListener('mouseover', event => {
      const li = event.target.closest('li');
      if (!li || li.getAttribute('aria-disabled') === 'true') return;
      const index = Number(li.dataset.index);
      if (index !== active) setActive(index);
    });

    menu.addEventListener('click', event => {
      event.preventDefault();
      const li = event.target.closest('li');
      if (!li || li.getAttribute('aria-disabled') === 'true') return;
      choose(Number(li.dataset.index));
    });

    watch(select, sync);
    new MutationObserver(sync).observe(select, {
      attributes: true,
      attributeFilter: ['hidden', 'disabled'],
      childList: true
    });
    if (select.form) select.form.addEventListener('reset', () => setTimeout(sync));
    sync();
  }

  // Every <select> is enhanced unless opted out (data-native), multi-line, or already handled.
  function eligible(select) {
    return !known.has(select)
      && !select.hasAttribute('data-native')
      && !select.multiple
      && !(select.size > 1)
      && !select.closest('.ui-select, .uic-sel')
      && !select.dataset.uiDone;
  }

  function scan(root) {
    if (root.nodeType !== 1) return;
    const wrappers = Array.from(root.querySelectorAll('.ui-select'));
    if (root.matches('.ui-select')) wrappers.push(root);
    wrappers.forEach(wrapper => {
      const select = wrapper.querySelector('select');
      if (select && !known.has(select)) release(wrapper, select);
    });
    const selects = Array.from(root.querySelectorAll('select'));
    if (root.matches('select')) selects.push(root);
    selects.forEach(select => {
      if (eligible(select)) enhance(select);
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
        if (record.target.nodeType === 1 && record.target.classList.contains('ui-select-menu')) return;
        record.addedNodes.forEach(scan);
      });
    }).observe(document.body, { childList: true, subtree: true });
  }

  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', boot);
  else boot();
})();
