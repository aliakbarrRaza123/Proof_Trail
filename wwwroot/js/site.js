const role = document.getElementById('account-role');
if (role) {
    const holderFields = document.getElementById('holder-fields');
    const institutionFields = document.getElementById('institution-fields');

    function showFields(group, visible) {
        group.hidden = !visible;
        group.querySelectorAll('input').forEach(input => {
            input.disabled = !visible;
            input.required = visible;
        });
    }

    function updateFields() {
        showFields(holderFields, role.value === 'Holder');
        showFields(institutionFields, role.value === 'Issuer');
    }

    role.addEventListener('change', updateFields);
    updateFields();
}

// Floating messages: disappear by themselves, or when the close button is pressed.
(function () {
    function dismiss(el) {
        if (!el || el.dataset.leaving) return;
        el.dataset.leaving = '1';
        el.classList.add('is-leaving');
        setTimeout(function () { el.hidden = true; el.classList.remove('is-leaving'); delete el.dataset.leaving; }, 300);
    }
    function arm(el) {
        clearTimeout(el._timer);
        const ms = parseInt(el.dataset.autohide || '0', 10);
        if (ms > 0) el._timer = setTimeout(function () { dismiss(el); }, ms);
    }
    document.querySelectorAll('.flash[data-autohide]').forEach(function (el) {
        arm(el);
        // Keep the message while the pointer is over it.
        el.addEventListener('mouseenter', function () { clearTimeout(el._timer); });
        el.addEventListener('mouseleave', function () { arm(el); });
    });
    document.addEventListener('click', function (event) {
        const close = event.target.closest('.flash-close');
        if (close) dismiss(close.closest('.flash'));
    });
    window.ProofTrailFlash = { arm: arm, dismiss: dismiss };
})();
