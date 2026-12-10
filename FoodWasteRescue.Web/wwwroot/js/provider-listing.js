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
