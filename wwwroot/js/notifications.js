(function () {
    'use strict';
    const bell = document.getElementById('notification-bell');
    if (!bell) return;
    const status = document.getElementById('notification-status');
    const statusText = document.getElementById('notification-status-text');
    const token = document.querySelector('#notification-antiforgery input[name="__RequestVerificationToken"]').value;
    let lastMarkup = bell.innerHTML.trim();
    let refreshing = false;
    let refreshAgain = false;
    let refreshFailed = false;
    // Status messages float over the page and disappear by themselves after a few seconds.
    function showStatus(text) {
        if (!text) { status.hidden = true; return; }
        statusText.textContent = text;
        status.dataset.autohide = '6000';
        status.hidden = false;
        if (window.ProofTrailFlash) window.ProofTrailFlash.arm(status);
    }
    async function refresh(quiet) {
        if (refreshing) { refreshAgain = true; return; }
        refreshing = true;
        try {
            do {
                refreshAgain = false;
                const response = await fetch(bell.dataset.bellUrl, { credentials: 'same-origin', cache: 'no-store' });
                if (!response.ok || response.redirected) throw new Error('Not authenticated');
                const html = (await response.text()).trim();
                // Keep focus and the open dropdown intact when nothing changed.
                if (html === lastMarkup) continue;
                lastMarkup = html;
                const previous = document.getElementById('notification-toggle');
                const open = previous?.getAttribute('aria-expanded') === 'true';
                const hadFocus = bell.contains(document.activeElement);
                if (previous) bootstrap.Dropdown.getInstance(previous)?.dispose();
                bell.innerHTML = html;
                const toggle = document.getElementById('notification-toggle');
                if (open && toggle) bootstrap.Dropdown.getOrCreateInstance(toggle).show();
                if (hadFocus) toggle?.focus();
                if (refreshFailed) { refreshFailed = false; showStatus(''); }
            } while (refreshAgain);
        } catch (_) {
            refreshFailed = true;
            if (quiet !== true) showStatus('Notifications could not refresh. Open the bell to retry.');
        } finally { refreshing = false; }
    }
    async function markRead(id) {
        const data = new URLSearchParams({ __RequestVerificationToken: token });
        if (id) data.set('id', id);
        const response = await fetch(id ? bell.dataset.readUrl : bell.dataset.readAllUrl, {
            method: 'POST', credentials: 'same-origin', body: data
        });
        if (!response.ok || response.redirected) throw new Error('Unable to mark notification read');
    }
    bell.addEventListener('click', async function (event) {
        const mark = event.target.closest('[data-mark-read], [data-mark-all]');
        const link = event.target.closest('[data-notification-id]');
        if (!mark && !link) return;
        // Preserve normal new-tab and modifier-click navigation.
        if (link && (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey)) return;
        event.preventDefault();
        if (mark) mark.disabled = true;
        try {
            await markRead(mark?.dataset.markRead || link?.dataset.notificationId);
            if (link) window.location.assign(link.href);
            else await refresh();
        } catch (_) {
            showStatus('Could not mark the notification as read. Please retry.');
        } finally { if (mark) mark.disabled = false; }
    });
    // Also recovers notifications missed while disconnected or away from this tab.
    bell.addEventListener('show.bs.dropdown', function () { if (!refreshing) refresh(); });
    window.addEventListener('focus', refresh);
    // Quiet fallback: while the live connection is down, keep the saved inbox fresh every 30 seconds.
    function startPolling(connection) {
        setInterval(function () {
            if (document.hidden) return;
            if (connection && connection.state === signalR.HubConnectionState.Connected) return;
            refresh(true);
        }, 30000);
    }
    if (!window.signalR) { showStatus('Live updates are unavailable. Open the bell to refresh.'); startPolling(null); return; }
    const connection = new signalR.HubConnectionBuilder()
        .withUrl(bell.dataset.hubUrl)
        .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
        .build();
    startPolling(connection);
    connection.on('NotificationsChanged', refresh);
    connection.onreconnecting(function () { showStatus('Reconnecting live notifications…'); });
    connection.onreconnected(function () { showStatus(''); refresh(); });
    let stopped = false;
    let retry;
    async function start() {
        if (stopped) return;
        try { await connection.start(); showStatus(''); await refresh(); }
        catch (_) {
            showStatus('Live updates are reconnecting. Saved notifications remain available.');
            retry = setTimeout(start, 15000);
        }
    }
    connection.onclose(function () { if (!stopped) retry = setTimeout(start, 15000); });
    window.addEventListener('pagehide', function () { stopped = true; clearTimeout(retry); connection.stop(); });
    window.addEventListener('pageshow', function (event) { if (event.persisted) { stopped = false; start(); } });
    start();
})();
