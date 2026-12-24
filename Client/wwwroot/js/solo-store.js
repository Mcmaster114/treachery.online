// Keep the list and replay in the same transaction, even when iOS suspends the app.
window.soloStore = (() => {
    let connection;
    function open() {
        // Ask the browser not to evict saves when the device runs low on space or the site goes unvisited for a while.
        if (!connection) navigator.storage?.persist?.().catch(() => {});
        if (!connection) connection = new Promise((resolve, reject) => {
            const request = indexedDB.open("treachery-solo", 1);
            request.onupgradeneeded = () => {
                request.result.createObjectStore("games");
                request.result.createObjectStore("summaries");
            };
            request.onsuccess = () => resolve(request.result);
            request.onerror = () => { connection = null; reject(request.error); };
        });
        return connection;
    }
    async function run(mode, operation) {
        const db = await open();
        return new Promise((resolve, reject) => {
            const tx = db.transaction(["games", "summaries"], mode);
            const request = operation(tx.objectStore("games"), tx.objectStore("summaries"));
            tx.oncomplete = () => resolve(request.result);
            tx.onabort = () => reject(tx.error);
        });
    }
    return {
        list: () => run("readonly", (_, summaries) => summaries.getAll()),
        read: id => run("readonly", games => games.get(id)),
        save: (game, summary) => run("readwrite", (games, summaries) => {
            summaries.put(summary, game.gameId);
            return games.put(game, game.gameId);
        }),
        remove: id => run("readwrite", (games, summaries) => {
            summaries.delete(id);
            return games.delete(id);
        })
    };
})();
