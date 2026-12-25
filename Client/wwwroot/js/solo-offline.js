// Registers the offline copy of the single-player site (solo-sw.js), reports while it is being saved, and changes over to a new version.
(() => {
    if (!('serviceWorker' in navigator)) return;

    let note = null;
    let hideTimer = 0;
    function show(text, hideAfter, onTap) {
        if (!note) {
            note = document.createElement('div');
            note.setAttribute('role', 'status');
            note.style.cssText = 'position:fixed;z-index:3000;left:50%;top:calc(env(safe-area-inset-top) + 8px);transform:translateX(-50%);' +
                'max-width:calc(100vw - 24px);padding:8px 14px;border:1px solid rgba(215,175,104,.6);border-radius:999px;' +
                'background:rgba(22,21,19,.94);color:#f3e7cc;font:600 13px/1.3 system-ui,sans-serif;text-align:center;' +
                'box-shadow:0 8px 24px rgba(0,0,0,.5);pointer-events:none';
            document.body.appendChild(note);
        }
        // On the start screen the top is where its title is; in a game the bottom is where its buttons are.
        const inGame = document.querySelector('.game-workspace, .setup-screen');
        note.style.top = inGame ? 'calc(env(safe-area-inset-top) + 8px)' : 'auto';
        note.style.bottom = inGame ? 'auto' : 'calc(env(safe-area-inset-bottom) + 16px)';
        note.textContent = text;
        note.onclick = onTap || null;
        note.style.pointerEvents = onTap ? 'auto' : 'none';
        window.clearTimeout(hideTimer);
        if (hideAfter) hideTimer = window.setTimeout(() => { note?.remove(); note = null; }, hideAfter);
    }

    navigator.serviceWorker.addEventListener('message', event => {
        const message = event.data;
        if (message?.type !== 'solo-offline') return;
        if (message.state === 'saving') show(`Saving for offline play… ${Math.round(message.done / message.total * 100)}%`);
        if (message.state === 'ready') show('Ready to play offline', 6000);
        if (message.state === 'updated') {
            event.ports[0]?.postMessage('ok');
            // Games are saved after every move, but do not take a player out of one unasked.
            if (document.querySelector('.game-workspace, .setup-screen')) show('New version ready. Tap here to switch. Started games are saved.', 60000, () => location.reload());
            else location.reload();
        }
        if (message.state === 'failed') show(`Offline copy incomplete (${message.failed} ${message.failed === 1 ? 'file' : 'files'} missing). Reopen while the server runs.`, 12000);
    });

    window.addEventListener('load', () => {
        // On iPhone the Home Screen app keeps its own storage, so only it gets the offline copy, not a Safari tab as well.
        if (navigator.standalone === false) {
            show('To play offline: Share → Add to Home Screen, then open it from there.', 15000);
            return;
        }
        // Set by package-solo.py; the lobby shows it too.
        const version = getComputedStyle(document.documentElement).getPropertyValue('--solo-version').replace(/["\s]/g, '');
        try {
            if (navigator.serviceWorker.controller && localStorage.getItem('solo-version') !== version) show(`Updated to version ${version}`, 8000);
            localStorage.setItem('solo-version', version);
        } catch { /* Only a notice. */ }

        navigator.serviceWorker.register('solo-sw.js').then(registration => {
            // Ask for a new version ourselves: registering again does not, and browsers do not always look for one when a page opens.
            const look = () => registration.update().catch(() => { /* No server: keep playing offline. */ });
            if (registration.active) look();
            // An iPhone often brings the app back as it was, without starting it again.
            document.addEventListener('visibilitychange', () => { if (document.visibilityState === 'visible') look(); });
        }).catch(error => console.warn('Offline play unavailable:', error));
    });
})();
