(function () {
  'use strict';

  let dialog = null;
  let titleEl = null;
  let textEl = null;
  let okBtn = null;
  let cancelBtn = null;
  let pending = null;
  let opener = null;

  function build(host) {
    dialog = document.createElement('dialog');
    dialog.className = 'confirm';
    dialog.setAttribute('aria-labelledby', 'confirm-title');
    dialog.setAttribute('aria-describedby', 'confirm-text');

    const body = document.createElement('div');
    body.className = 'confirm-body';

    titleEl = document.createElement('h2');
    titleEl.id = 'confirm-title';

    textEl = document.createElement('p');
    textEl.id = 'confirm-text';

    const actions = document.createElement('div');
    actions.className = 'confirm-actions';

    cancelBtn = document.createElement('button');
    cancelBtn.type = 'button';
    cancelBtn.className = 'btn btn-ghost';
    cancelBtn.textContent = 'Cancel';

    okBtn = document.createElement('button');
    okBtn.type = 'button';
    okBtn.className = 'btn btn-danger confirm-ok';

    actions.append(cancelBtn, okBtn);
    body.append(titleEl, textEl, actions);
    dialog.append(body);
    host.append(dialog);

    cancelBtn.addEventListener('click', () => dialog.close('cancel'));
    okBtn.addEventListener('click', () => dialog.close('ok'));
    dialog.addEventListener('click', event => {
      if (event.target === dialog) dialog.close('cancel');
    });
    dialog.addEventListener('close', () => {
      const form = pending;
      pending = null;
      if (dialog.returnValue === 'ok' && form) {
        form.submit();
        return;
      }
      if (opener && document.contains(opener)) opener.focus();
    });
  }

  function open(form, submitter) {
    if (!dialog) build(form.closest('.pv') || document.body);
    if (dialog.open) return;

    const data = form.dataset;
    titleEl.textContent = data.confirmTitle || 'Are you sure?';
    textEl.textContent = '';
    if (data.confirmName) {
      const name = document.createElement('strong');
      name.textContent = data.confirmName;
      textEl.append(name, ' ');
    }
    textEl.append(data.confirmText || '');
    okBtn.textContent = data.confirmButton || 'Delete';

    pending = form;
    opener = submitter || null;
    dialog.returnValue = '';
    dialog.showModal();
    cancelBtn.focus();
  }

  document.addEventListener('submit', event => {
    const form = event.target;
    if (!(form instanceof HTMLFormElement) || !form.hasAttribute('data-confirm-title')) return;
    event.preventDefault();
    open(form, event.submitter);
  });
})();

(() => {
  document.addEventListener('click', event => {
    const button = event.target instanceof Element ? event.target.closest('[data-print]') : null;
    if (button) window.print();
  });
})();

