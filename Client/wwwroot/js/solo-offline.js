// Registers the offline copy of the single-player site (solo-sw.js) and reports while it is being saved.
(() => {
    if (!('serviceWorker' in navigator)) return;

    let note = null;
    let hideTimer = 0;
    function show(text, hideAfter) {
        if (!note) {
            note = document.createElement('div');
            note.setAttribute('role', 'status');
            note.style.cssText = 'position:fixed;z-index:3000;left:50%;top:calc(env(safe-area-inset-top) + 8px);transform:translateX(-50%);' +
                'max-width:calc(100vw - 24px);padding:8px 14px;border:1px solid rgba(215,175,104,.6);border-radius:999px;' +
                'background:rgba(22,21,19,.94);color:#f3e7cc;font:600 13px/1.3 system-ui,sans-serif;text-align:center;' +
                'box-shadow:0 8px 24px rgba(0,0,0,.5);pointer-events:none';
            document.body.appendChild(note);
        }
        note.textContent = text;
        window.clearTimeout(hideTimer);
        if (hideAfter) hideTimer = window.setTimeout(() => { note?.remove(); note = null; }, hideAfter);
    }

    navigator.serviceWorker.addEventListener('message', event => {
        const message = event.data;
        if (message?.type !== 'solo-offline') return;
        if (message.state === 'saving') show(`Saving for offline play… ${Math.round(message.done / message.total * 100)}%`);
        if (message.state === 'ready') show('Ready to play offline', 6000);
        if (message.state === 'failed') show(`Offline copy incomplete (${message.failed} ${message.failed === 1 ? 'file' : 'files'} missing). Reopen while the server runs.`, 12000);
    });

    window.addEventListener('load', () => {
        // On iPhone the Home Screen app keeps its own storage, so only it gets the offline copy, not a Safari tab as well.
        if (navigator.standalone === false) {
            show('To play offline: Share → Add to Home Screen, then open it from there.', 15000);
            return;
        }
        navigator.serviceWorker.register('solo-sw.js').catch(error => console.warn('Offline play unavailable:', error));
    });
})();
