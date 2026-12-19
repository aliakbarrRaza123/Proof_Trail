(function () {
    'use strict';
    document.addEventListener('click', async function (event) {
        const button = event.target.closest('[data-copy-link]');
        if (!button) return;
        const link = new URL(button.dataset.copyLink, window.location.origin).href;
        try {
            await navigator.clipboard.writeText(link);
            const previous = button.textContent;
            button.textContent = 'Link copied ✓';
            setTimeout(() => { button.textContent = previous; }, 2200);
        } catch (_) { window.prompt('Copy this verification link:', link); }
    });
    const modal = document.getElementById('revokeModal');
    if (modal) modal.addEventListener('show.bs.modal', function (event) {
        const trigger = event.relatedTarget;
        document.getElementById('revoke-token').value = trigger.dataset.revokeToken;
        document.getElementById('revoke-description').textContent = trigger.dataset.revokeTitle;
        document.getElementById('revoke-reason').value = '';
    });
})();
