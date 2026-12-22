(function () {
    "use strict";

    var root = document.querySelector("[data-nbox-root]");
    var seedEl = document.getElementById("nbox-seed");
    if (!root || !seedEl) return;

    var U = window.FwrNotif;
    if (!U) return;

    var seed = JSON.parse(seedEl.textContent || "{}");
    var state = {
        items: Array.isArray(seed.items) ? seed.items : [],
        serverNow: seed.serverNow || new Date().toISOString(),
        tab: "all",
        query: "",
        sortDesc: true,
        selected: new Set(),
        pinned: U.loadPinned()
    };

    var listEl = root.querySelector("[data-nbox-list]");
    var selectAllEl = root.querySelector("[data-nbox-select-all]");
    var searchEl = root.querySelector("[data-nbox-search]");
    var sortBtn = root.querySelector("[data-nbox-sort]");
    var markAllBtn = root.querySelector("[data-nbox-mark-all]");
    var refreshBtn = root.querySelector("[data-nbox-refresh]");
    var bulkBar = root.querySelector("[data-nbox-bulk]");
    var bulkCount = root.querySelector("[data-nbox-bulk-count]");
    var tabs = Array.prototype.slice.call(root.querySelectorAll("[data-nbox-tab]"));

    var statTotal = root.querySelector("[data-nbox-stat-total]");
    var statUnread = root.querySelector("[data-nbox-stat-unread]");
    var statPinned = root.querySelector("[data-nbox-stat-pinned]");

    function unreadCount() { return state.items.filter(function (x) { return !x.isRead; }).length; }

    function notifyBell(detail) {
        window.dispatchEvent(new CustomEvent("fwr:inbox-sync", { detail: detail || { unreadCount: unreadCount() } }));
    }

    function updateStats() {
        var total = state.items.length;
        var unread = unreadCount();
        var pCount = state.items.filter(function (x) { return state.pinned.indexOf(x.id) !== -1; }).length;

        if (statTotal) statTotal.textContent = String(total);
        if (statUnread) statUnread.textContent = String(unread);
        if (statPinned) statPinned.textContent = String(pCount);
        if (markAllBtn) markAllBtn.disabled = unread === 0;

        var uTab = root.querySelector("[data-nbox-tab-unread]");
        if (uTab) { uTab.textContent = String(unread); uTab.hidden = unread === 0; }
        var pTab = root.querySelector("[data-nbox-tab-pinned]");
        if (pTab) { pTab.textContent = String(pCount); pTab.hidden = pCount === 0; }
    }

    function filteredItems() {
        var q = state.query.trim().toLowerCase();
        var list = state.items.filter(function (it) {
            if (state.tab === "unread" && it.isRead) return false;
            if (state.tab === "pinned" && state.pinned.indexOf(it.id) === -1) return false;
            if (state.tab === "requests" && it.type.indexOf("Request") !== 0) return false;
            if (state.tab === "system" && it.type.indexOf("Request") === 0) return false;
            if (q && (it.type + " " + it.message).toLowerCase().indexOf(q) === -1) return false;
            return true;
        });

        list.sort(function (a, b) {
            var ap = state.pinned.indexOf(a.id) !== -1 ? 1 : 0;
            var bp = state.pinned.indexOf(b.id) !== -1 ? 1 : 0;
            if (ap !== bp) return bp - ap;
            var ta = new Date(a.createdAt).getTime();
            var tb = new Date(b.createdAt).getTime();
            return state.sortDesc ? (tb - ta || b.id - a.id) : (ta - tb || a.id - b.id);
        });
        return list;
    }

    function syncBulkBar() {
        var n = state.selected.size;
        if (bulkBar) bulkBar.classList.toggle("is-visible", n > 0);
        if (bulkCount) bulkCount.textContent = n + " selected";
        var visible = filteredItems();
        if (selectAllEl) {
            selectAllEl.checked = visible.length > 0 && visible.every(function (x) { return state.selected.has(x.id); });
            selectAllEl.indeterminate = n > 0 && !selectAllEl.checked;
        }
    }

    function render() {
        updateStats();
        var items = filteredItems();
        if (items.length === 0) {
            listEl.innerHTML =
                '<div class="nb-empty" style="padding:52px 24px">' +
                    '<div class="nb-empty-ic"><svg viewBox="0 0 24 24"><path d="M18 8A6 6 0 006 8c0 7-3 9-3 9h18s-3-2-3-9"/><path d="M13.73 21a2 2 0 01-3.46 0"/></svg></div>' +
                    '<strong>Nothing here right now</strong>' +
                    '<span>Try switching filters or wait for new activity on your account.</span>' +
                '</div>';
            syncBulkBar();
            return;
        }

        var html = "";
        var lastGroup = null;
        items.forEach(function (item) {
            var isPinned = state.pinned.indexOf(item.id) !== -1;
            var group = isPinned ? "Pinned" : U.getDayBucket(item.createdAt, state.serverNow);
            if (group !== lastGroup) {
                html += '<div class="nbox-group ' + (group === "Pinned" ? "is-pinned-group" : "") + '">' + group + '</div>';
                lastGroup = group;
            }
            var meta = U.typeMeta(item.type);
            var checked = state.selected.has(item.id);
            html +=
                '<div class="nbox-row ' + (item.isRead ? "" : "is-unread") + (checked ? " is-selected" : "") + '" data-id="' + item.id + '">' +
                    '<label class="nbox-check-wrap"><input type="checkbox" class="nbox-check" data-sel="' + item.id + '" ' + (checked ? "checked" : "") + ' /></label>' +
                    '<div class="nb-ic ' + meta.cls + '" style="width:40px;height:40px">' + meta.icon + '</div>' +
                    '<div class="nbox-row-main" data-open="' + U.escapeHtml(meta.href) + '" data-open-id="' + item.id + '">' +
                        '<div class="nbox-row-top">' +
                            (!item.isRead ? '<span class="nb-unread-dot" aria-hidden="true"></span>' : '') +
                            '<span class="nbox-row-type">' + U.highlightText(item.type, state.query.trim()) + '</span>' +
                            (!item.isRead ? '<span class="nbox-row-pill">Unread</span>' : '') +
                            (isPinned ? '<span class="nbox-row-pill"><svg viewBox="0 0 24 24"><path d="M12 17v5M9 10.76a2 2 0 01-1.11 1.79l-1.78.9A2 2 0 005 15.24V16h14v-.76a2 2 0 00-1.11-1.79l-1.78-.9A2 2 0 0115 10.76V6a1 1 0 011-1h1V3H7v2h1a1 1 0 011 1z"/></svg>Pinned</span>' : '') +
                            '<time class="nbox-row-time" title="' + U.escapeHtml(U.formatFullDate(item.createdAt)) + '">' +
                                (function(rel, full){ return /ago|now|Yesterday/i.test(rel) ? (U.escapeHtml(rel) + ' &middot; ' + U.escapeHtml(full)) : U.escapeHtml(full); })(U.formatRelative(item.createdAt, state.serverNow), U.formatFullDate(item.createdAt)) +
                            '</time>' +
                        '</div>' +
                        '<p class="nbox-row-msg">' + U.formatMessageHtml(item.message, state.query.trim()) + '</p>' +
                    '</div>' +
                    '<div class="nbox-row-actions">' +
                        '<button type="button" class="nbox-ic-btn ' + (isPinned ? "is-pinned" : "") + '" data-pin="' + item.id + '" title="' + (isPinned ? "Unpin" : "Pin to top") + '">' +
                            '<svg viewBox="0 0 24 24"><path d="M12 17v5M9 10.76a2 2 0 01-1.11 1.79l-1.78.9A2 2 0 005 15.24V16h14v-.76a2 2 0 00-1.11-1.79l-1.78-.9A2 2 0 0115 10.76V6a1 1 0 011-1h1V3H7v2h1a1 1 0 011 1z"/></svg>' +
                        '</button>' +
                        '<button type="button" class="nbox-ic-btn" data-toggle="' + item.id + '">' +
                            (item.isRead
                                ? '<svg viewBox="0 0 24 24"><rect x="2" y="4" width="20" height="16" rx="2"/><path d="M22 7l-10 6L2 7"/></svg><span>Unread</span>'
                                : '<svg viewBox="0 0 24 24"><path d="M20 6L9 17l-5-5"/></svg><span>Read</span>') +
                        '</button>' +
                        (meta.href && meta.href !== window.location.pathname
                            ? '<a class="nbox-ic-btn" href="' + U.escapeHtml(meta.href) + '" data-open-link="' + item.id + '">Open &rarr;</a>'
                            : '') +
                        '<button type="button" class="nbox-ic-btn is-danger" data-del="' + item.id + '" title="Delete">' +
                            '<svg viewBox="0 0 24 24"><path d="M3 6h18M8 6V4a2 2 0 012-2h4a2 2 0 012 2v2m3 0v14a2 2 0 01-2 2H7a2 2 0 01-2-2V6h14z"/></svg>' +
                        '</button>' +
                    '</div>' +
                '</div>';
        });
        listEl.innerHTML = html;
        syncBulkBar();
    }

    function reloadFromApi() {
        fetch("/api/notifications?take=100", { credentials: "same-origin", cache: "no-store" })
            .then(function (r) { return r.ok ? r.json() : Promise.reject(); })
            .then(function (data) {
                var incoming = Array.isArray(data.items) ? data.items : [];
                state.items = incoming.filter(function (x) { return !U.pendingDeletes.has(x.id); });
                state.serverNow = data.serverNow || new Date().toISOString();
                state.pinned = U.loadPinned();
                render();
            })
            .catch(function () { });
    }

    function markItemReadIfUnread(id) {
        var oItem = state.items.find(function (x) { return x.id === id; });
        if (oItem && !oItem.isRead) {
            oItem.isRead = true;
            render();
            notifyBell({ type: "toggle", id: id, isRead: true, unreadCount: unreadCount() });
            fetch("/api/notifications/" + id + "/read", { method: "POST", credentials: "same-origin", keepalive: true });
        }
    }

    function runBulk(action) {
        var ids = Array.from(state.selected);
        if (!ids.length) return;
        if (action === "read") state.items.forEach(function (x) { if (state.selected.has(x.id)) x.isRead = true; });
        else if (action === "unread") state.items.forEach(function (x) { if (state.selected.has(x.id)) x.isRead = false; });
        else if (action === "delete") state.items = state.items.filter(function (x) { return !state.selected.has(x.id); });

        state.selected.clear();
        render();
        notifyBell({ type: "bulk", ids: ids, action: action, unreadCount: unreadCount() });

        fetch("/api/notifications/bulk", {
            method: "POST",
            credentials: "same-origin",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify({ ids: ids, action: action })
        }).then(function () { reloadFromApi(); });
    }

    listEl.addEventListener("change", function (e) {
        var cb = e.target.closest("[data-sel]");
        if (!cb) return;
        var id = parseInt(cb.getAttribute("data-sel"), 10);
        if (cb.checked) state.selected.add(id);
        else state.selected.delete(id);
        render();
    });

    listEl.addEventListener("click", function (e) {
        var pinBtn = e.target.closest("[data-pin]");
        if (pinBtn) {
            var pid = parseInt(pinBtn.getAttribute("data-pin"), 10);
            var idx = state.pinned.indexOf(pid);
            if (idx === -1) state.pinned.unshift(pid);
            else state.pinned.splice(idx, 1);
            U.savePinned(state.pinned);
            render();
            notifyBell({ type: "pin", pinned: state.pinned });
            return;
        }

        var tgl = e.target.closest("[data-toggle]");
        if (tgl) {
            var tid = parseInt(tgl.getAttribute("data-toggle"), 10);
            var it = state.items.find(function (x) { return x.id === tid; });
            if (!it) return;
            it.isRead = !it.isRead;
            render();
            notifyBell({ type: "toggle", id: tid, isRead: it.isRead, unreadCount: unreadCount() });
            fetch("/api/notifications/" + tid + "/" + (it.isRead ? "read" : "unread"), {
                method: "POST", credentials: "same-origin", keepalive: true
            });
            return;
        }

        var del = e.target.closest("[data-del]");
        if (del) {
            var did = parseInt(del.getAttribute("data-del"), 10);
            var removedIdx = state.items.findIndex(function (x) { return x.id === did; });
            if (removedIdx === -1) return;
            var removed = state.items.splice(removedIdx, 1)[0];
            state.selected.delete(did);

            var timer = setTimeout(function () {
                U.pendingDeletes.delete(did);
                fetch("/api/notifications/" + did, { method: "DELETE", credentials: "same-origin", keepalive: true });
            }, 5000);
            U.pendingDeletes.set(did, { item: removed, idx: removedIdx, timer: timer });

            render();
            notifyBell({ type: "delete", id: did, unreadCount: unreadCount() });

            U.showToast({
                title: "Notification removed",
                variant: "danger",
                message: removed.message,
                actionLabel: "Undo",
                duration: 5000,
                onAction: function () {
                    var entry = U.pendingDeletes.get(did);
                    if (!entry) return;
                    clearTimeout(entry.timer);
                    U.pendingDeletes.delete(did);
                    state.items.splice(Math.min(removedIdx, state.items.length), 0, removed);
                    render();
                    notifyBell({ type: "restore", item: removed, idx: removedIdx, unreadCount: unreadCount() });
                }
            });
            return;
        }

        var openLink = e.target.closest("[data-open-link]");
        if (openLink) {
            markItemReadIfUnread(parseInt(openLink.getAttribute("data-open-link"), 10));
            return;
        }

        var main = e.target.closest("[data-open]");
        if (main) {
            markItemReadIfUnread(parseInt(main.getAttribute("data-open-id"), 10));
        }
    });

    if (selectAllEl) {
        selectAllEl.addEventListener("change", function () {
            var visible = filteredItems();
            if (selectAllEl.checked) visible.forEach(function (x) { state.selected.add(x.id); });
            else visible.forEach(function (x) { state.selected.delete(x.id); });
            render();
        });
    }

    tabs.forEach(function (t) {
        t.addEventListener("click", function () {
            state.tab = t.getAttribute("data-nbox-tab") || "all";
            tabs.forEach(function (x) { x.classList.toggle("is-active", x === t); });
            render();
        });
    });

    if (searchEl) searchEl.addEventListener("input", function () { state.query = searchEl.value; render(); });
    if (sortBtn) {
        sortBtn.addEventListener("click", function () {
            state.sortDesc = !state.sortDesc;
            sortBtn.textContent = state.sortDesc ? "Newest first" : "Oldest first";
            render();
        });
    }
    if (markAllBtn) {
        markAllBtn.addEventListener("click", function () {
            state.items.forEach(function (x) { x.isRead = true; });
            render();
            notifyBell({ type: "read-all", unreadCount: 0 });
            fetch("/api/notifications/read-all", { method: "POST", credentials: "same-origin" });
        });
    }
    if (refreshBtn) refreshBtn.addEventListener("click", reloadFromApi);

    if (bulkBar) {
        bulkBar.addEventListener("click", function (e) {
            var b = e.target.closest("[data-bulk-act]");
            if (!b) return;
            var act = b.getAttribute("data-bulk-act");
            if (act === "clear") { state.selected.clear(); render(); }
            else runBulk(act);
        });
    }

    // Race-free synchronous delta sync from Bell
    window.addEventListener("fwr:notif-sync", function (e) {
        var d = e.detail;
        if (!d) return;
        if (d.type === "pin" && Array.isArray(d.pinned)) {
            state.pinned = d.pinned;
            render();
            return;
        }
        if (d.type === "toggle" && typeof d.id === "number") {
            var it = state.items.find(function (x) { return x.id === d.id; });
            if (it) it.isRead = !!d.isRead;
            render();
            return;
        }
        if (d.type === "delete" && typeof d.id === "number") {
            state.items = state.items.filter(function (x) { return x.id !== d.id; });
            state.selected.delete(d.id);
            render();
            return;
        }
        if (d.type === "restore" && d.item) {
            if (!state.items.some(function (x) { return x.id === d.item.id; })) {
                state.items.splice(Math.min(d.idx || 0, state.items.length), 0, d.item);
            }
            render();
            return;
        }
        if (d.type === "read-all") {
            state.items.forEach(function (x) { x.isRead = true; });
            render();
            return;
        }
        reloadFromApi();
    });

    render();
})();