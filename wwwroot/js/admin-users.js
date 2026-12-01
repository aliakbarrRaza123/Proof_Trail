$(function () {
    const form = $('#users-search');
    const input = $('#search');
    const message = $('#users-search-message');
    const results = $('#users-results');
    let timer;
    let busy = false;
    let pending = null;

    // Serialize requests: aborting a browser request does not cancel its server session write.
    function loadNext() {
        if (busy || pending === null) return;
        const term = pending;
        pending = null;
        busy = true;
        $.ajax({
            url: form.data('search-url'), type: 'POST',
            data: { search: term, __RequestVerificationToken: $('#users-search-token input[name="__RequestVerificationToken"]').val() }
        }).done(function (html) {
            if (term === input.val().trim()) {
                results.html(html);
                message.prop('hidden', true);
            }
        }).fail(function () {
            if (term === input.val().trim()) {
                message.text('Unable to search users. Try again.').prop('hidden', false);
            }
        }).always(function () {
            busy = false;
            loadNext();
        });
    }
    function search(delay) {
        clearTimeout(timer);
        timer = setTimeout(function () {
            pending = input.val().trim();
            loadNext();
        }, delay);
    }
    input.on('input', function () { search(input.val().trim() ? 200 : 0); });
    form.on('submit', function (event) { event.preventDefault(); search(0); });
    $('#clear-search').on('click', function () { input.val(''); search(0); input.trigger('focus'); });
});
