// Offline copy of the single-player site. Installing saves every file; if some fail (e.g. the local server stopped),
// the next visit resumes where this one stopped. package-solo.py fills in the next line: the version and the files to keep.
self.soloAssets = { version: 'dev', files: [] };

const prefix = 'treachery-solo-';
const cacheName = prefix + self.soloAssets.version;
const extraCacheName = prefix + 'extra';
const scope = self.registration.scope;

async function tell(message) {
    for (const client of await self.clients.matchAll({ includeUncontrolled: true, type: 'window' })) client.postMessage(message);
}

self.addEventListener('install', event => {
    event.waitUntil((async () => {
        const cache = await caches.open(cacheName);
        const files = self.soloAssets.files;
        const queue = [...files];
        let done = 0, failed = 0, stop = false;
        async function worker() {
            for (let file; !stop && (file = queue.shift()) !== undefined;) {
                const url = new URL(file, scope).href;
                if (!await cache.match(url)) {
                    let response;
                    try {
                        // A suspended local server can leave a request open; give up on it and let the next visit retry.
                        response = await fetch(url, { cache: 'no-store', signal: AbortSignal.timeout?.(30000) });
                    } catch {
                        stop = true; // The server is gone: report now rather than wait on every remaining file.
                        failed++;
                        continue;
                    }
                    if (!response.ok) failed++;
                    else try { await cache.put(url, response); } catch { stop = true; failed++; } // e.g. storage full
                }
                if (++done % 25 === 0) tell({ type: 'solo-offline', state: 'saving', done, total: files.length });
            }
        }
        await Promise.all(Array.from({ length: 6 }, worker));
        failed += queue.length;
        if (failed) {
            tell({ type: 'solo-offline', state: 'failed', failed, total: files.length });
            throw new Error(`${failed} of ${files.length} files could not be saved for offline play`);
        }
        await self.skipWaiting();
    })());
});

self.addEventListener('activate', event => {
    event.waitUntil((async () => {
        let updated = false;
        for (const key of await caches.keys()) {
            if (key.startsWith(prefix) && key !== cacheName && key !== extraCacheName) updated = await caches.delete(key) || updated;
        }
        await self.clients.claim();
        await tell({ type: 'solo-offline', state: 'ready' });
        if (!updated) return;

        // An open page still runs the version it started with. It may choose when to change over; one that is too old to know about that is reloaded.
        for (const client of await self.clients.matchAll({ type: 'window' })) {
            // Not awaited: the reloaded page is only answered once this worker is active.
            if (!await changesOver(client)) client.navigate(client.url).catch(() => {});
        }
    })());
});

function changesOver(client) {
    return new Promise(resolve => {
        const { port1, port2 } = new MessageChannel();
        port1.onmessage = () => resolve(true);
        setTimeout(() => resolve(false), 1500);
        client.postMessage({ type: 'solo-offline', state: 'updated' }, [port2]);
    });
}

// Safari asks for videos in byte ranges and will not play a whole-file answer.
async function partial(request, response) {
    const range = /bytes=(\d*)-(\d*)/.exec(request.headers.get('range') || '');
    if (!range) return response;
    const body = await response.blob();
    const start = range[1] ? Number(range[1]) : Math.max(0, body.size - Number(range[2]));
    const end = range[1] && range[2] ? Math.min(Number(range[2]), body.size - 1) : body.size - 1;
    return new Response(body.slice(start, end + 1), {
        status: 206,
        headers: {
            'Content-Type': response.headers.get('Content-Type') || 'application/octet-stream',
            'Content-Range': `bytes ${start}-${end}/${body.size}`,
            'Content-Length': String(end - start + 1),
            'Accept-Ranges': 'bytes'
        }
    });
}

self.addEventListener('fetch', event => {
    const request = event.request;
    if (request.method !== 'GET' || !request.url.startsWith(scope)) return;
    event.respondWith((async () => {
        const key = request.mode === 'navigate' ? new URL('index.html', scope).href : request.url;
        const cached = await (await caches.open(cacheName)).match(key, { ignoreSearch: true }) ||
            await (await caches.open(extraCacheName)).match(key, { ignoreSearch: true });
        if (cached) return partial(request, cached);
        try {
            const response = await fetch(request);
            // Keep what is not part of the offline copy (the rulebooks) once it has been opened.
            if (response.ok && response.status === 200) (await caches.open(extraCacheName)).put(request.url, response.clone());
            return response;
        } catch {
            return new Response('Not available offline', { status: 404, statusText: 'Offline' });
        }
    })());
});
