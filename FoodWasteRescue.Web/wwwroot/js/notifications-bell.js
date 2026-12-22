(function () {
    "use strict";

    var root = document.querySelector("[data-nb-root]");
    if (!root) return;

    var btn = root.querySelector("[data-nb-trigger]");
    var badge = root.querySelector("[data-nb-badge]");
    var panel = root.querySelector("[data-nb-panel]");
    var body = root.querySelector("[data-nb-body]");
    var headCount = root.querySelector("[data-nb-head-count]");
    var tabUnreadCount = root.querySelector("[data-nb-tab-unread]");
    var tabPinnedCount = root.querySelector("[data-nb-tab-pinned]");
    var tabsWrap = root.querySelector(".nb-tabs");
    var slider = root.querySelector("[data-nb-slider]");
    var markAllBtn = root.querySelector("[data-nb-mark-all]");
    var refreshBtn = root.querySelector("[data-nb-refresh]");
    var soundBtn = root.querySelector("[data-nb-sound]");
    var dndBtn = root.querySelector("[data-nb-dnd]");
    var pushBtn = root.querySelector("[data-nb-push]");
    var searchInput = root.querySelector("[data-nb-search]");
    var searchClear = root.querySelector("[data-nb-search-clear]");
    var chipsBox = root.querySelector("[data-nb-chips]");
    var tabs = Array.prototype.slice.call(root.querySelectorAll("[data-nb-tab]"));

    var role = root.getAttribute("data-nb-role") || "provider";
    var allUrl = root.getAttribute("data-nb-all-url") || "";
    var initialUnread = parseInt(root.getAttribute("data-nb-initial-unread") || "0", 10) || 0;

    function lsGet(k, fallback) {
        try { var v = localStorage.getItem(k); return v === null ? fallback : v; } catch (e) { return fallback; }
    }
    function lsSet(k, v) {
        try { localStorage.setItem(k, v); } catch (e) { }
    }
    function loadPinned() {
        try {
            var arr = JSON.parse(lsGet("fwr-nb-pinned", "[]"));
            return Array.isArray(arr) ? arr.map(Number) : [];
        } catch (e) { return []; }
    }
    function savePinned(arr) { lsSet("fwr-nb-pinned", JSON.stringify(arr)); }

    var baseTitle = document.title.replace(/^\(\d+\+?\)\s*/, "");
    var origFaviconHref = "";
    var bc = typeof BroadcastChannel !== "undefined" ? new BroadcastChannel("fwr-notif-sync") : null;
    var pendingDeletes = new Map();
    var chordKey = "";
    var chordTimer = null;
    var closingOthers = false;

    var state = {
        open: false,
        loaded: false,
        loading: false,
        tab: "all",
        typeFilter: "",
        query: "",
        unreadCount: initialUnread,
        serverOffsetMs: 0,
        items: [],
        knownIds: new Set(),
        pinned: loadPinned(),
        focusIdx: -1,
        soundOn: lsGet("fwr-nb-sound", "1") !== "0",
        dnd: lsGet("fwr-nb-dnd", "0") === "1",
        pushOn: lsGet("fwr-nb-push", "0") === "1"
    };

    var POLL_MS = 18000;
    var pollTimer = null;

    function currentServerNowIso() {
        return new Date(Date.now() + state.serverOffsetMs).toISOString();
    }

    function moveTabSlider() {
        if (!slider) return;
        var active = tabs.find(function (t) { return t.classList.contains("is-active"); });
        if (!active || active.offsetWidth === 0) return;
        slider.style.width = active.offsetWidth + "px";
        slider.style.transform = "translateX(" + active.offsetLeft + "px)";
    }

    if (typeof ResizeObserver !== "undefined" && tabsWrap) {
        new ResizeObserver(function () { if (state.open) moveTabSlider(); }).observe(tabsWrap);
    }

    function getToastStack() {
        var el = document.querySelector(".nb-toast-stack");
        if (!el) {
            el = document.createElement("div");
            el.className = "nb-toast-stack";
            el.setAttribute("aria-live", "polite");
            document.body.appendChild(el);
        }
        return el;
    }

    function showToast(opts) {
        var stack = getToastStack();
        var t = document.createElement("div");
        t.className = "nb-toast" + (opts.variant ? " nb-toast--" + opts.variant : "");
        t.innerHTML =
            '<div class="nb-toast-main">' +
                '<div class="nb-toast-title">' + escapeHtml(opts.title || "Notification") + '</div>' +
                '<div class="nb-toast-msg">' + escapeHtml(opts.message || "") + '</div>' +
            '</div>' +
            (opts.actionLabel ? '<button type="button" class="nb-toast-btn">' + escapeHtml(opts.actionLabel) + '</button>' : '') +
            '<div class="nb-toast-bar"></div>';

        var bar = t.querySelector(".nb-toast-bar");
        if (bar && opts.duration) bar.style.animationDuration = (opts.duration / 1000) + "s";

        var dismissed = false;
        function remove() {
            if (dismissed) return;
            dismissed = true;
            t.style.opacity = "0";
            t.style.transform = "translateY(8px)";
            t.style.transition = "all 0.18s ease";
            setTimeout(function () { t.remove(); }, 190);
        }

        var btnEl = t.querySelector(".nb-toast-btn");
        if (btnEl && opts.onAction) {
            btnEl.addEventListener("click", function (e) {
                e.stopPropagation();
                opts.onAction();
                remove();
            });
        }
        if (opts.onClick) {
            t.style.cursor = "pointer";
            t.addEventListener("click", function () { opts.onClick(); remove(); });
        }

        stack.appendChild(t);
        setTimeout(remove, opts.duration || 5000);
        return remove;
    }

    function escapeHtml(str) {
        return String(str || "")
            .replace(/&/g, "&amp;").replace(/</g, "&lt;")
            .replace(/>/g, "&gt;").replace(/"/g, "&quot;").replace(/'/g, "&#39;");
    }

    function highlightText(text, query) {
        var safe = escapeHtml(text);
        if (!query) return safe;
        var eq = escapeHtml(query).replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
        try { return safe.replace(new RegExp("(" + eq + ")", "gi"), "<mark>$1</mark>"); }
        catch (e) { return safe; }
    }

    function formatMessageHtml(msg, query) {
        var parts = String(msg || "").split(/('[^']{2,90}')/g);
        return parts.map(function (part) {
            if (part.length >= 4 && part[0] === "'" && part[part.length - 1] === "'") {
                return '<strong class="nb-entity">' + highlightText(part.slice(1, -1), query) + '</strong>';
            }
            return highlightText(part, query);
        }).join("");
    }

    function updateTabAndFavicon(count) {
        document.title = (count > 0 && !state.dnd)
            ? "(" + (count > 99 ? "99+" : count) + ") " + baseTitle
            : baseTitle;

        var link = document.querySelector('link[rel="icon"]');
        if (!link) return;
        if (!origFaviconHref) origFaviconHref = link.getAttribute("href") || "";
        if (count <= 0 || state.dnd) {
            if (origFaviconHref) link.setAttribute("href", origFaviconHref);
            return;
        }
        try {
            var img = new Image();
            img.crossOrigin = "anonymous";
            img.onload = function () {
                var c = document.createElement("canvas");
                c.width = 64; c.height = 64;
                var g = c.getContext("2d");
                if (!g) return;
                g.drawImage(img, 0, 0, 64, 64);
                g.beginPath();
                g.arc(48, 16, 15, 0, Math.PI * 2);
                g.fillStyle = "#D6405A";
                g.fill();
                g.lineWidth = 4;
                g.strokeStyle = "#ffffff";
                g.stroke();
                link.setAttribute("href", c.toDataURL("image/png"));
            };
            img.src = origFaviconHref;
        } catch (e) { }
    }

    function playChime() {
        if (!state.soundOn || state.dnd) return;
        try {
            var AC = window.AudioContext || window.webkitAudioContext;
            if (!AC) return;
            var ctx = new AC();
            var now = ctx.currentTime;
            [783.99, 1046.5, 1318.5].forEach(function (freq, idx) {
                var osc = ctx.createOscillator();
                var gain = ctx.createGain();
                osc.type = "sine";
                osc.frequency.setValueAtTime(freq, now + idx * 0.075);
                gain.gain.setValueAtTime(0.0001, now + idx * 0.075);
                gain.gain.exponentialRampToValueAtTime(0.055, now + idx * 0.075 + 0.015);
                gain.gain.exponentialRampToValueAtTime(0.0001, now + idx * 0.075 + 0.25);
                osc.connect(gain);
                gain.connect(ctx.destination);
                osc.start(now + idx * 0.075);
                osc.stop(now + idx * 0.075 + 0.27);
            });
            setTimeout(function () { ctx.close().catch(function () {}); }, 700);
        } catch (e) { }
    }

    function fireDesktopNotif(item) {
        if (!state.pushOn || state.dnd || typeof Notification === "undefined") return;
        if (Notification.permission !== "granted") return;
        try {
            var n = new Notification(item.type + " — Food Waste Rescue", { body: item.message, tag: "fwr-" + item.id });
            n.onclick = function () { window.focus(); var m = typeMeta(item.type); if (m.href) window.location.href = m.href; n.close(); };
        } catch (e) { }
    }

    function ringBell() {
        if (state.dnd) return;
        root.classList.remove("is-ringing");
        void root.offsetWidth;
        root.classList.add("is-ringing");
        setTimeout(function () { root.classList.remove("is-ringing"); }, 900);
    }

    function syncToolbarUI() {
        root.classList.toggle("is-dnd", state.dnd);

        if (soundBtn) {
            soundBtn.classList.toggle("is-active", state.soundOn && !state.dnd);
            soundBtn.title = state.soundOn ? "Chime: ON" : "Chime: OFF";
            soundBtn.innerHTML = state.soundOn
                ? '<svg viewBox="0 0 24 24"><path d="M11 5L6 9H2v6h4l5 4V5z"/><path d="M15.54 8.46a5 5 0 010 7.07"/><path d="M19.07 4.93a10 10 0 010 14.14"/></svg>'
                : '<svg viewBox="0 0 24 24"><path d="M11 5L6 9H2v6h4l5 4V5z"/><path d="M23 9l-6 6M17 9l6 6"/></svg>';
        }
        if (dndBtn) {
            dndBtn.classList.toggle("is-danger-active", state.dnd);
            dndBtn.title = state.dnd ? "Do Not Disturb: ON" : "Do Not Disturb: OFF";
        }
        if (pushBtn) {
            var granted = typeof Notification !== "undefined" && Notification.permission === "granted" && state.pushOn;
            pushBtn.classList.toggle("is-active", granted);
            pushBtn.title = granted ? "Desktop alerts: ON" : "Enable desktop alerts";
        }
        updateTabAndFavicon(state.unreadCount);
    }

    function computeLocalUnread() {
        return state.items.filter(function (x) { return !x.isRead; }).length;
    }

    function updateBadge(count, animate) {
        var prev = state.unreadCount;
        state.unreadCount = Math.max(0, count || 0);
        root.classList.toggle("has-unread", state.unreadCount > 0);

        if (badge) {
            if (state.unreadCount > 0) {
                badge.textContent = state.unreadCount > 99 ? "99+" : String(state.unreadCount);
                badge.hidden = false;
                if (animate && state.unreadCount !== prev) {
                    badge.classList.remove("is-bump");
                    void badge.offsetWidth;
                    badge.classList.add("is-bump");
                }
            } else {
                badge.hidden = true;
            }
        }

        if (headCount) {
            headCount.textContent = state.unreadCount + " new";
            headCount.hidden = state.unreadCount === 0;
        }

        if (tabUnreadCount) {
            tabUnreadCount.textContent = String(state.unreadCount);
            tabUnreadCount.hidden = state.unreadCount === 0;
        }

        var pinCount = state.items.filter(function (x) { return state.pinned.indexOf(x.id) !== -1; }).length;
        if (tabPinnedCount) {
            tabPinnedCount.textContent = String(pinCount);
            tabPinnedCount.hidden = pinCount === 0;
        }

        if (markAllBtn) markAllBtn.disabled = state.unreadCount === 0;
        if (btn) {
            btn.setAttribute("aria-label", state.unreadCount > 0
                ? ("Notifications (" + state.unreadCount + " unread)")
                : "Notifications");
        }
        updateTabAndFavicon(state.unreadCount);
        requestAnimationFrame(moveTabSlider);
    }

    function broadcastSync(detail) {
        window.dispatchEvent(new CustomEvent("fwr:notif-sync", { detail: detail || {} }));
        if (bc) { try { bc.postMessage(detail || { type: "refresh" }); } catch (e) { } }
    }

    function typeMeta(type) {
        switch (type) {
            case "Request Received":
                return {
                    cls: "nb-ic--received",
                    icon: '<svg viewBox="0 0 24 24"><path d="M6 2L3 6v14a2 2 0 002 2h14a2 2 0 002-2V6l-3-4z"/><path d="M3 6h18"/><path d="M16 10a4 4 0 01-8 0"/></svg>',
                    href: role === "provider" ? "/Provider/Requests" : allUrl
                };
            case "Request Accepted":
                return {
                    cls: "nb-ic--accepted",
                    icon: '<svg viewBox="0 0 24 24"><path d="M20 6L9 17l-5-5"/></svg>',
                    href: role === "recipient" ? "/Recipient/Requests" : (role === "provider" ? "/Provider/Requests" : allUrl)
                };
            case "Request Rejected":
                return {
                    cls: "nb-ic--rejected",
                    icon: '<svg viewBox="0 0 24 24"><path d="M18 6L6 18M6 6l12 12"/></svg>',
                    href: role === "recipient" ? "/Recipient/Requests" : (role === "provider" ? "/Provider/Requests" : allUrl)
                };
            case "Account Approved":
                return {
                    cls: "nb-ic--approved",
                    icon: '<svg viewBox="0 0 24 24"><path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z"/><path d="M9 12l2 2 4-4"/></svg>',
                    href: "/Account/Profile"
                };
            case "Complaint Update":
                return {
                    cls: "nb-ic--complaint",
                    icon: '<svg viewBox="0 0 24 24"><path d="M21 15a2 2 0 01-2 2H7l-4 4V5a2 2 0 012-2h14a2 2 0 012 2z"/><path d="M12 8v4"/><path d="M12 15.5h.01" stroke-width="2.4"/></svg>',
                    href: role === "provider" ? "/Provider/Complaints" : (role === "recipient" ? "/Recipient/Complaints" : "/Admin/Complaints")
                };
            default:
                return {
                    cls: "nb-ic--default",
                    icon: '<svg viewBox="0 0 24 24"><path d="M18 8A6 6 0 006 8c0 7-3 9-3 9h18s-3-2-3-9"/><path d="M13.73 21a2 2 0 01-3.46 0"/></svg>',
                    href: allUrl
                };
        }
    }

    function formatRelative(createdIso, serverNowIso) {
        var now = new Date(serverNowIso).getTime();
        var dt = new Date(createdIso).getTime();
        if (isNaN(dt)) return "";
        if (isNaN(now)) now = Date.now();
        var diffSec = Math.max(0, Math.floor((now - dt) / 1000));
        if (diffSec < 45) return "Just now";
        var mins = Math.floor(diffSec / 60);
        if (mins < 60) return mins + "m ago";
        var hrs = Math.floor(mins / 60);
        if (hrs < 24) return hrs + "h ago";
        var days = Math.floor(hrs / 24);
        if (days === 1) return "Yesterday";
        if (days < 7) return days + "d ago";
        return new Date(dt).toLocaleDateString(undefined, { month: "short", day: "numeric" });
    }

    function formatFullDate(createdIso) {
        var dt = new Date(createdIso);
        if (isNaN(dt.getTime())) return "";
        return dt.toLocaleString(undefined, {
            weekday: "short", year: "numeric", month: "short", day: "numeric",
            hour: "2-digit", minute: "2-digit"
        });
    }

    function getDayBucket(createdIso, serverNowIso) {
        var now = new Date(serverNowIso);
        var dt = new Date(createdIso);
        if (isNaN(dt.getTime())) return "Earlier";
        if (isNaN(now.getTime())) now = new Date();
        var startToday = new Date(now.getFullYear(), now.getMonth(), now.getDate()).getTime();
        var startDt = new Date(dt.getFullYear(), dt.getMonth(), dt.getDate()).getTime();
        var dayDiff = Math.round((startToday - startDt) / 86400000);
        if (dayDiff <= 0) return "Today";
        if (dayDiff === 1) return "Yesterday";
        if (dayDiff < 7) return "This week";
        return "Earlier";
    }

    function renderChips() {
        if (!chipsBox) return;
        var counts = {};
        state.items.forEach(function (it) { counts[it.type] = (counts[it.type] || 0) + 1; });
        var types = Object.keys(counts);
        if (state.typeFilter && !counts[state.typeFilter]) state.typeFilter = "";
        if (types.length <= 1) { chipsBox.innerHTML = ""; return; }

        var html = '<button type="button" class="nb-type-chip ' + (!state.typeFilter ? "is-active" : "") + '" data-nb-type="">All <span>' + state.items.length + '</span></button>';
        types.forEach(function (tp) {
            html += '<button type="button" class="nb-type-chip ' + (state.typeFilter === tp ? "is-active" : "") + '" data-nb-type="' + escapeHtml(tp) + '">' + escapeHtml(tp) + ' <span>' + counts[tp] + '</span></button>';
        });
        chipsBox.innerHTML = html;
    }

    function renderSkeleton() {
        body.innerHTML = '<div class="nb-skel-list">' + [1, 2, 3].map(function () {
            return '<div class="nb-skel-row"><div class="nb-skel-box"></div><div><div class="nb-skel-line w-40"></div><div class="nb-skel-line w-90"></div><div class="nb-skel-line w-65"></div></div></div>';
        }).join("") + '</div>';
    }

    function getFilteredItems() {
        var q = state.query.trim().toLowerCase();
        var list = state.items.filter(function (item) {
            if (state.tab === "unread" && item.isRead) return false;
            if (state.tab === "pinned" && state.pinned.indexOf(item.id) === -1) return false;
            if (state.tab === "requests" && item.type.indexOf("Request") !== 0) return false;
            if (state.typeFilter && item.type !== state.typeFilter) return false;
            if (q && (item.type + " " + item.message).toLowerCase().indexOf(q) === -1) return false;
            return true;
        });

        return list.slice().sort(function (a, b) {
            var ap = state.pinned.indexOf(a.id) !== -1 ? 1 : 0;
            var bp = state.pinned.indexOf(b.id) !== -1 ? 1 : 0;
            return bp - ap;
        });
    }

    function updateFocusVisual() {
        var rows = body.querySelectorAll(".nb-item");
        rows.forEach(function (r, idx) {
            r.classList.toggle("is-focused", idx === state.focusIdx);
        });
        if (state.focusIdx >= 0 && rows[state.focusIdx]) {
            rows[state.focusIdx].scrollIntoView({ block: "nearest" });
        }
    }

    function renderList() {
        renderChips();
        var filtered = getFilteredItems();
        var nowIso = currentServerNowIso();

        if (filtered.length === 0) {
            var q = state.query.trim();
            var emptyTitle = q ? "No matching notifications"
                : (state.tab === "pinned" ? "No pinned notifications"
                : (state.tab === "unread" ? "All caught up" : "No notifications yet"));
            var emptySub = q ? ('Nothing matched "' + escapeHtml(q) + '".')
                : (state.tab === "pinned" ? "Hover any notification and click the pin icon to keep it at the top."
                : (state.tab === "unread" ? "You have no unread notifications right now." : "Updates on your activity and pickup requests will show up here."));

            body.innerHTML =
                '<div class="nb-empty">' +
                    '<div class="nb-empty-ic"><svg viewBox="0 0 24 24"><path d="M18 8A6 6 0 006 8c0 7-3 9-3 9h18s-3-2-3-9"/><path d="M13.73 21a2 2 0 01-3.46 0"/><path d="M9.5 10.5l1.7 1.7 3.3-3.4"/></svg></div>' +
                    '<strong>' + emptyTitle + '</strong><span>' + emptySub + '</span>' +
                '</div>';
            state.focusIdx = -1;
            return;
        }

        if (state.focusIdx >= filtered.length) state.focusIdx = filtered.length - 1;

        var html = "";
        var lastBucket = null;

        filtered.forEach(function (item, idx) {
            var isPinned = state.pinned.indexOf(item.id) !== -1;
            var bucket = isPinned ? "Pinned" : getDayBucket(item.createdAt, nowIso);
            if (bucket !== lastBucket) {
                if (bucket === "Pinned") {
                    html += '<div class="nb-group-label is-pinned-group"><svg viewBox="0 0 24 24"><path d="M12 17v5M9 10.76a2 2 0 01-1.11 1.79l-1.78.9A2 2 0 005 15.24V16h14v-.76a2 2 0 00-1.11-1.79l-1.78-.9A2 2 0 0115 10.76V6a1 1 0 011-1h1V3H7v2h1a1 1 0 011 1z"/></svg><span>Pinned</span></div>';
                } else {
                    html += '<div class="nb-group-label"><span>' + bucket + '</span></div>';
                }
                lastBucket = bucket;
            }

            var meta = typeMeta(item.type);
            var rel = formatRelative(item.createdAt, nowIso);
            var full = formatFullDate(item.createdAt);
            var readTitle = item.isRead ? "Mark as unread" : "Mark as read";
            var pinTitle = isPinned ? "Unpin" : "Pin to top";

            var readIcon = item.isRead
                ? '<svg viewBox="0 0 24 24"><rect x="2" y="4" width="20" height="16" rx="2"/><path d="M22 7l-10 6L2 7"/></svg>'
                : '<svg viewBox="0 0 24 24"><path d="M22 13V6a2 2 0 00-2-2H4a2 2 0 00-2 2v12c0 1.1.9 2 2 2h8"/><path d="M22 7l-10 6L2 7"/><path d="M16 19l2 2 4-4"/></svg>';

            html +=
                '<div class="nb-item ' + (item.isRead ? "" : "is-unread") + (isPinned ? " is-pinned" : "") + (idx === state.focusIdx ? " is-focused" : "") + '" role="menuitem" tabindex="0" data-nb-id="' + item.id + '" data-nb-href="' + escapeHtml(meta.href) + '">' +
                    '<div class="nb-ic ' + meta.cls + '">' + meta.icon + '</div>' +
                    '<div class="nb-content">' +
                        '<div class="nb-meta">' +
                            '<div class="nb-type-row">' +
                                (!item.isRead ? '<span class="nb-unread-dot" aria-hidden="true"></span>' : '') +
                                '<span class="nb-type">' + highlightText(item.type, state.query.trim()) + '</span>' +
                                (isPinned ? '<span class="nb-pin-pill"><svg viewBox="0 0 24 24"><path d="M12 17v5M9 10.76a2 2 0 01-1.11 1.79l-1.78.9A2 2 0 005 15.24V16h14v-.76a2 2 0 00-1.11-1.79l-1.78-.9A2 2 0 0115 10.76V6a1 1 0 011-1h1V3H7v2h1a1 1 0 011 1z"/></svg>Pinned</span>' : '') +
                            '</div>' +
                            '<time class="nb-time" data-nb-time="' + escapeHtml(item.createdAt) + '" title="' + escapeHtml(full) + '">' + escapeHtml(rel) + '</time>' +
                        '</div>' +
                        '<p class="nb-msg">' + formatMessageHtml(item.message, state.query.trim()) + '</p>' +
                    '</div>' +
                    '<div class="nb-dock" aria-label="Quick actions">' +
                        '<button type="button" class="nb-act ' + (isPinned ? "is-pinned" : "") + '" data-nb-pin="' + item.id + '" title="' + pinTitle + '" aria-label="' + pinTitle + '">' +
                            '<svg viewBox="0 0 24 24"><path d="M12 17v5M9 10.76a2 2 0 01-1.11 1.79l-1.78.9A2 2 0 005 15.24V16h14v-.76a2 2 0 00-1.11-1.79l-1.78-.9A2 2 0 0115 10.76V6a1 1 0 011-1h1V3H7v2h1a1 1 0 011 1z"/></svg>' +
                        '</button>' +
                        '<button type="button" class="nb-act" data-nb-toggle="' + item.id + '" title="' + readTitle + '" aria-label="' + readTitle + '">' + readIcon + '</button>' +
                        '<button type="button" class="nb-act is-del" data-nb-delete="' + item.id + '" title="Delete" aria-label="Delete notification">' +
                            '<svg viewBox="0 0 24 24"><path d="M3 6h18M8 6V4a2 2 0 012-2h4a2 2 0 012 2v2m3 0v14a2 2 0 01-2 2H7a2 2 0 01-2-2V6h14z"/></svg>' +
                        '</button>' +
                    '</div>' +
                '</div>';
        });

        body.innerHTML = html;
    }

    function fetchNotifications(opts) {
        opts = opts || {};
        if (state.loading) return;
        state.loading = true;
        if (opts.showSkeleton && !state.loaded) renderSkeleton();
        if (refreshBtn && opts.spin) refreshBtn.classList.add("is-spinning");

        fetch("/api/notifications?take=50", {
            credentials: "same-origin",
            cache: "no-store",
            headers: { "Accept": "application/json" }
        })
            .then(function (res) { if (!res.ok) throw new Error("HTTP " + res.status); return res.json(); })
            .then(function (data) {
                var rawItems = Array.isArray(data.items) ? data.items : [];
                var incoming = rawItems.filter(function (x) { return !pendingDeletes.has(x.id); });

                if (data.serverNow) {
                    var parsed = new Date(data.serverNow).getTime();
                    if (!isNaN(parsed)) state.serverOffsetMs = parsed - Date.now();
                }

                var newlyArrived = [];
                if (state.loaded) {
                    newlyArrived = incoming.filter(function (x) { return !state.knownIds.has(x.id) && !x.isRead; });
                }
                incoming.forEach(function (x) { state.knownIds.add(x.id); });

                state.items = incoming;
                state.loaded = true;

                // Keep server unreadCount consistent with pending local deletes
                var pendingUnreadDel = 0;
                pendingDeletes.forEach(function (entry) { if (entry && entry.item && !entry.item.isRead) pendingUnreadDel++; });
                var serverUnread = typeof data.unreadCount === "number"
                    ? Math.max(0, data.unreadCount - pendingUnreadDel)
                    : computeLocalUnread();
                // If total items fit within take=50, guarantee exact agreement with item states
                var effectiveUnread = rawItems.length < 50 ? computeLocalUnread() : serverUnread;

                updateBadge(effectiveUnread, true);

                if (newlyArrived.length > 0 && !state.dnd) {
                    ringBell();
                    playChime();
                    var first = newlyArrived[0];
                    fireDesktopNotif(first);
                    showToast({
                        title: newlyArrived.length === 1 ? first.type : (newlyArrived.length + " new notifications"),
                        message: first.message,
                        actionLabel: "View",
                        duration: 5500,
                        onAction: function () { openPanel(); },
                        onClick: function () { openPanel(); }
                    });
                }

                if (state.open) renderList();
            })
            .catch(function () {
                if (state.open && !state.loaded) {
                    body.innerHTML = '<div class="nb-empty"><strong>Couldn\'t reach server</strong><span>Click refresh to try again.</span></div>';
                }
            })
            .finally(function () {
                state.loading = false;
                if (refreshBtn) refreshBtn.classList.remove("is-spinning");
            });
    }

    function toggleRead(id, makeRead) {
        var target = state.items.find(function (x) { return x.id === id; });
        if (!target || target.isRead === makeRead) return;

        var prevRead = target.isRead;
        var prevCount = state.unreadCount;
        target.isRead = makeRead;
        updateBadge(state.unreadCount + (makeRead ? -1 : 1), true);
        if (state.open) renderList();
        broadcastSync({ type: "toggle", id: id, isRead: makeRead, unreadCount: state.unreadCount });

        fetch("/api/notifications/" + id + "/" + (makeRead ? "read" : "unread"), {
            method: "POST", credentials: "same-origin", keepalive: true
        })
            .then(function (r) { return r.ok ? r.json() : Promise.reject(); })
            .catch(function () {
                target.isRead = prevRead;
                updateBadge(prevCount, false);
                if (state.open) renderList();
                broadcastSync({ type: "toggle", id: id, isRead: prevRead, unreadCount: prevCount });
            });
    }

    function togglePin(id) {
        var i = state.pinned.indexOf(id);
        if (i === -1) state.pinned.unshift(id);
        else state.pinned.splice(i, 1);
        savePinned(state.pinned);
        updateBadge(state.unreadCount, false);
        if (state.open) renderList();
        broadcastSync({ type: "pin", pinned: state.pinned });
    }

    function queueDelete(id) {
        var idx = state.items.findIndex(function (x) { return x.id === id; });
        if (idx === -1) return;
        var removed = state.items[idx];

        var timer = setTimeout(function () {
            pendingDeletes.delete(id);
            fetch("/api/notifications/" + id, { method: "DELETE", credentials: "same-origin", keepalive: true }).catch(function () { });
        }, 5000);
        pendingDeletes.set(id, { item: removed, idx: idx, timer: timer });

        var rowEl = body.querySelector('[data-nb-id="' + id + '"]');
        var finishRemove = function () {
            var curIdx = state.items.findIndex(function (x) { return x.id === id; });
            if (curIdx !== -1) state.items.splice(curIdx, 1);
            if (!removed.isRead) updateBadge(state.unreadCount - 1, true);
            else updateBadge(state.unreadCount, false);
            if (state.open) renderList();
            broadcastSync({ type: "delete", id: id, unreadCount: state.unreadCount });
        };

        if (rowEl && state.open) {
            rowEl.style.maxHeight = rowEl.offsetHeight + "px";
            void rowEl.offsetHeight;
            rowEl.classList.add("is-leaving");
            setTimeout(finishRemove, 210);
        } else {
            finishRemove();
        }

        showToast({
            title: "Notification removed",
            variant: "danger",
            message: removed.message,
            actionLabel: "Undo",
            duration: 5000,
            onAction: function () {
                var entry = pendingDeletes.get(id);
                if (!entry) return;
                clearTimeout(entry.timer);
                pendingDeletes.delete(id);
                state.items.splice(Math.min(entry.idx, state.items.length), 0, entry.item);
                if (!entry.item.isRead) updateBadge(state.unreadCount + 1, true);
                else updateBadge(state.unreadCount, false);
                if (state.open) renderList();
                broadcastSync({ type: "restore", item: entry.item, idx: entry.idx, unreadCount: state.unreadCount });
            }
        });
    }

    function markAllRead() {
        if (state.unreadCount === 0) return;
        var prevStates = state.items.map(function (x) { return { id: x.id, isRead: x.isRead }; });
        var prevCount = state.unreadCount;

        state.items.forEach(function (x) { x.isRead = true; });
        updateBadge(0, true);
        if (state.open) renderList();
        broadcastSync({ type: "read-all", unreadCount: 0 });

        fetch("/api/notifications/read-all", { method: "POST", credentials: "same-origin" })
            .then(function (r) { if (!r.ok) throw new Error(); })
            .catch(function () {
                prevStates.forEach(function (s) {
                    var it = state.items.find(function (x) { return x.id === s.id; });
                    if (it) it.isRead = s.isRead;
                });
                updateBadge(prevCount, false);
                if (state.open) renderList();
            });
    }

    function closeOtherOverlays() {
        if (closingOthers) return;
        closingOthers = true;
        try {
            document.dispatchEvent(new KeyboardEvent("keydown", { key: "Escape", bubbles: true, cancelable: true }));
            document.body.dispatchEvent(new MouseEvent("click", { bubbles: true, cancelable: true }));
        } catch (e) { }
        closingOthers = false;
    }

    function openPanel() {
        if (state.open) return;
        closeOtherOverlays();
        state.open = true;
        state.focusIdx = -1;
        root.classList.add("is-open");
        btn.setAttribute("aria-expanded", "true");
        panel.setAttribute("aria-hidden", "false");
        requestAnimationFrame(function () { requestAnimationFrame(moveTabSlider); });
        fetchNotifications({ showSkeleton: true, spin: state.loaded });
    }

    function closePanel(restoreFocus) {
        if (!state.open) return;
        state.open = false;
        root.classList.remove("is-open");
        btn.setAttribute("aria-expanded", "false");
        panel.setAttribute("aria-hidden", "true");
        if (restoreFocus) btn.focus();
    }

    btn.addEventListener("click", function (e) {
        if (state.open) closePanel(false);
        else openPanel();
    });

    panel.addEventListener("click", function (e) {

        var chip = e.target.closest("[data-nb-type]");
        if (chip) { state.typeFilter = chip.getAttribute("data-nb-type") || ""; renderList(); return; }

        var pinBtn = e.target.closest("[data-nb-pin]");
        if (pinBtn) { togglePin(parseInt(pinBtn.getAttribute("data-nb-pin"), 10)); return; }

        var toggleBtn = e.target.closest("[data-nb-toggle]");
        if (toggleBtn) {
            var tid = parseInt(toggleBtn.getAttribute("data-nb-toggle"), 10);
            var found = state.items.find(function (x) { return x.id === tid; });
            if (found) toggleRead(tid, !found.isRead);
            return;
        }

        var delBtn = e.target.closest("[data-nb-delete]");
        if (delBtn) { queueDelete(parseInt(delBtn.getAttribute("data-nb-delete"), 10)); return; }

        var row = e.target.closest("[data-nb-id]");
        if (row) {
            var id = parseInt(row.getAttribute("data-nb-id"), 10);
            var href = row.getAttribute("data-nb-href");
            var item = state.items.find(function (x) { return x.id === id; });
            if (item && !item.isRead) toggleRead(id, true);
            if (href && href !== window.location.pathname) window.location.href = href;
        }
    });

    tabs.forEach(function (t) {
        t.addEventListener("click", function () {
            state.tab = t.getAttribute("data-nb-tab") || "all";
            state.focusIdx = -1;
            tabs.forEach(function (x) {
                var active = x === t;
                x.classList.toggle("is-active", active);
                x.setAttribute("aria-selected", active ? "true" : "false");
            });
            moveTabSlider();
            renderList();
        });
    });

    if (searchInput) {
        searchInput.addEventListener("input", function () {
            state.query = searchInput.value;
            if (searchClear) searchClear.hidden = !state.query;
            state.focusIdx = -1;
            renderList();
        });
    }
    if (searchClear) {
        searchClear.addEventListener("click", function () {
            state.query = "";
            searchInput.value = "";
            searchClear.hidden = true;
            searchInput.focus();
            renderList();
        });
    }

    if (markAllBtn) markAllBtn.addEventListener("click", markAllRead);
    if (refreshBtn) refreshBtn.addEventListener("click", function () { fetchNotifications({ spin: true }); });
    if (soundBtn) {
        soundBtn.addEventListener("click", function () {
            state.soundOn = !state.soundOn;
            lsSet("fwr-nb-sound", state.soundOn ? "1" : "0");
            syncToolbarUI();
            if (state.soundOn && !state.dnd) playChime();
        });
    }
    if (dndBtn) {
        dndBtn.addEventListener("click", function () {
            state.dnd = !state.dnd;
            lsSet("fwr-nb-dnd", state.dnd ? "1" : "0");
            syncToolbarUI();
        });
    }
    if (pushBtn) {
        pushBtn.addEventListener("click", function () {
            if (typeof Notification === "undefined") {
                showToast({ title: "Not supported", message: "Desktop alerts aren't supported in this browser.", duration: 3500 });
                return;
            }
            if (Notification.permission === "granted") {
                state.pushOn = !state.pushOn;
                lsSet("fwr-nb-push", state.pushOn ? "1" : "0");
                syncToolbarUI();
                showToast({ title: state.pushOn ? "Desktop alerts enabled" : "Desktop alerts paused", message: state.pushOn ? "You'll get OS popups for new requests." : "OS popups turned off.", duration: 3000 });
            } else if (Notification.permission === "denied") {
                showToast({ title: "Blocked by browser", message: "Allow notifications for this site in your browser settings.", duration: 4500 });
            } else {
                Notification.requestPermission().then(function (perm) {
                    state.pushOn = perm === "granted";
                    lsSet("fwr-nb-push", state.pushOn ? "1" : "0");
                    syncToolbarUI();
                });
            }
        });
    }

    function isInsideNotifUI(target) {
        if (!target) return false;
        if (root.contains(target)) return true;
        if (target.closest && target.closest(".nb-toast-stack")) return true;
        return false;
    }

    function onOutsideInteract(e) {
        if (closingOthers || !state.open) return;
        if (isInsideNotifUI(e.target)) return;
        closePanel(false);
    }

    document.addEventListener("pointerdown", onOutsideInteract, true);
    document.addEventListener("click", onOutsideInteract, true);

    // Silent Gmail/GitHub-standard keyboard shortcuts
    function isTypingTarget(el) {
        if (!el) return false;
        var tag = el.tagName;
        return tag === "INPUT" || tag === "TEXTAREA" || tag === "SELECT" || el.isContentEditable;
    }

    document.addEventListener("keydown", function (e) {
        if (e.altKey && (e.key === "n" || e.key === "N")) {
            e.preventDefault();
            if (state.open) closePanel(true);
            else openPanel();
            return;
        }

        // Gmail/GitHub chord: g then n -> toggle notifications (when not typing)
        if (!isTypingTarget(document.activeElement) && !e.ctrlKey && !e.metaKey && !e.altKey) {
            if (chordKey === "g" && (e.key === "n" || e.key === "N")) {
                e.preventDefault();
                chordKey = "";
                if (state.open) closePanel(true);
                else openPanel();
                return;
            }
            if (e.key === "g" && !state.open) {
                chordKey = "g";
                clearTimeout(chordTimer);
                chordTimer = setTimeout(function () { chordKey = ""; }, 900);
                return;
            }
        }

        if (!state.open) return;

        var inSearch = document.activeElement === searchInput;
        if (e.key === "Escape") {
            e.preventDefault();
            if (inSearch && searchInput.value) { searchClear.click(); return; }
            closePanel(true);
            return;
        }
        if (inSearch || isTypingTarget(document.activeElement)) return;

        var rows = Array.prototype.slice.call(body.querySelectorAll(".nb-item"));
        if (e.key === "/") {
            e.preventDefault();
            if (searchInput) searchInput.focus();
        } else if (e.key === "ArrowDown" || e.key === "j" || e.key === "J") {
            if (!rows.length) return;
            e.preventDefault();
            state.focusIdx = (state.focusIdx + 1) % rows.length;
            updateFocusVisual();
        } else if (e.key === "ArrowUp" || e.key === "k" || e.key === "K") {
            if (!rows.length) return;
            e.preventDefault();
            state.focusIdx = state.focusIdx <= 0 ? rows.length - 1 : state.focusIdx - 1;
            updateFocusVisual();
        } else if ((e.key === "Enter" || e.key === "o" || e.key === "O") && state.focusIdx >= 0 && rows[state.focusIdx]) {
            e.preventDefault();
            rows[state.focusIdx].click();
        } else if ((e.key === "e" || e.key === "E") && !e.shiftKey && state.focusIdx >= 0 && rows[state.focusIdx]) {
            e.preventDefault();
            var eid = parseInt(rows[state.focusIdx].getAttribute("data-nb-id"), 10);
            var itemE = state.items.find(function (x) { return x.id === eid; });
            if (itemE) toggleRead(eid, !itemE.isRead);
        } else if (e.shiftKey && (e.key === "U" || e.key === "u") && state.focusIdx >= 0 && rows[state.focusIdx]) {
            e.preventDefault();
            toggleRead(parseInt(rows[state.focusIdx].getAttribute("data-nb-id"), 10), false);
        } else if ((e.key === "s" || e.key === "S" || e.key === "p" || e.key === "P") && !e.shiftKey && state.focusIdx >= 0 && rows[state.focusIdx]) {
            e.preventDefault();
            togglePin(parseInt(rows[state.focusIdx].getAttribute("data-nb-id"), 10));
        } else if ((e.key === "#" || e.key === "Delete") && state.focusIdx >= 0 && rows[state.focusIdx]) {
            e.preventDefault();
            queueDelete(parseInt(rows[state.focusIdx].getAttribute("data-nb-id"), 10));
        } else if (e.shiftKey && (e.key === "A" || e.key === "a")) {
            e.preventDefault();
            markAllRead();
        }
    });

    // Live 60s relative timestamp ticker while panel is open
    setInterval(function () {
        if (!state.open) return;
        var nowIso = currentServerNowIso();
        body.querySelectorAll("[data-nb-time]").forEach(function (el) {
            el.textContent = formatRelative(el.getAttribute("data-nb-time"), nowIso);
        });
    }, 60000);

    // Race-free synchronous delta sync from Full Inbox / other tabs
    function applyExternalDelta(d) {
        if (!d) return;
        if (d.type === "pin" && Array.isArray(d.pinned)) {
            state.pinned = d.pinned;
            updateBadge(state.unreadCount, false);
            if (state.open) renderList();
            return;
        }
        if (d.type === "toggle" && typeof d.id === "number") {
            var t = state.items.find(function (x) { return x.id === d.id; });
            if (t) t.isRead = !!d.isRead;
            updateBadge(typeof d.unreadCount === "number" ? d.unreadCount : computeLocalUnread(), false);
            if (state.open) renderList();
            return;
        }
        if (d.type === "delete" && typeof d.id === "number") {
            state.items = state.items.filter(function (x) { return x.id !== d.id; });
            updateBadge(typeof d.unreadCount === "number" ? d.unreadCount : computeLocalUnread(), false);
            if (state.open) renderList();
            return;
        }
        if (d.type === "restore" && d.item) {
            if (!state.items.some(function (x) { return x.id === d.item.id; })) {
                state.items.splice(Math.min(d.idx || 0, state.items.length), 0, d.item);
            }
            updateBadge(typeof d.unreadCount === "number" ? d.unreadCount : computeLocalUnread(), false);
            if (state.open) renderList();
            return;
        }
        if (d.type === "read-all") {
            state.items.forEach(function (x) { x.isRead = true; });
            updateBadge(0, false);
            if (state.open) renderList();
            return;
        }
        if (d.type === "bulk" && Array.isArray(d.ids)) {
            var idSet = new Set(d.ids);
            if (d.action === "read") state.items.forEach(function (x) { if (idSet.has(x.id)) x.isRead = true; });
            else if (d.action === "unread") state.items.forEach(function (x) { if (idSet.has(x.id)) x.isRead = false; });
            else if (d.action === "delete") state.items = state.items.filter(function (x) { return !idSet.has(x.id); });
            updateBadge(typeof d.unreadCount === "number" ? d.unreadCount : computeLocalUnread(), false);
            if (state.open) renderList();
            return;
        }
        fetchNotifications({ spin: false });
    }

    window.addEventListener("fwr:inbox-sync", function (e) { applyExternalDelta(e.detail); });
    if (bc) bc.onmessage = function (e) { applyExternalDelta(e.data); };

    window.addEventListener("beforeunload", function () {
        pendingDeletes.forEach(function (_, id) {
            fetch("/api/notifications/" + id, { method: "DELETE", credentials: "same-origin", keepalive: true });
        });
    });

    function startPolling() {
        if (pollTimer) clearInterval(pollTimer);
        pollTimer = setInterval(function () {
            if (document.visibilityState === "visible") fetchNotifications({ spin: false });
        }, POLL_MS);
    }

    document.addEventListener("visibilitychange", function () {
        if (document.visibilityState === "visible") fetchNotifications({ spin: false });
    });

    window.FwrNotif = {
        showToast: showToast,
        formatMessageHtml: formatMessageHtml,
        highlightText: highlightText,
        escapeHtml: escapeHtml,
        typeMeta: typeMeta,
        formatRelative: formatRelative,
        formatFullDate: formatFullDate,
        getDayBucket: getDayBucket,
        loadPinned: loadPinned,
        savePinned: savePinned,
        pendingDeletes: pendingDeletes
    };

    syncToolbarUI();
    updateBadge(initialUnread, false);
    if (initialUnread > 0 && !state.dnd) setTimeout(ringBell, 450);
    fetchNotifications({ spin: false });
    startPolling();
})();