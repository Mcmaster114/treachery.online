// Keep the list and replay in the same transaction, even when iOS suspends the app.
// "games" holds a record per game under its id, and each of its moves as text under [id, move number]. Saving a move then writes just that
// move, instead of a game that keeps getting longer. Earlier versions kept the whole game in the first record, as "gameState".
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
            const requests = operation(tx.objectStore("games"), tx.objectStore("summaries"));
            tx.oncomplete = () => resolve(Array.isArray(requests) ? requests.map(r => r.result) : requests.result);
            tx.onabort = () => reject(tx.error ?? new Error("Not saved"));
        });
    }
    const movesOf = (id, from = 0) => IDBKeyRange.bound([id, from], [id, []]);
    return {
        list: () => run("readonly", (_, summaries) => summaries.getAll()),
        read: async id => {
            const [game, moves] = await run("readonly", games => [games.get(id), games.getAll(movesOf(id))]);
            if (!game || game.gameState) return game;
            return { ...game, gameState: `{"Version":${game.version},"_events":[${moves.join(",")}]}` };
        },
        // Replaces the moves from number "from" on. Without the moves before that, nothing is saved.
        save: ({ gameState, ...game }, summary, version, from, moves) => run("readwrite", (games, summaries) => {
            const id = game.gameId;
            const saved = games.get(id);
            saved.onsuccess = () => {
                if (from > 0 && !(saved.result?.moves >= from)) return saved.transaction.abort();
                games.delete(movesOf(id, from));
                moves.forEach((move, i) => games.put(move, [id, from + i]));
                games.put({ ...game, version, moves: from + moves.length }, id);
                summaries.put(summary, id);
            };
            return [];
        }),
        remove: id => run("readwrite", (games, summaries) => {
            summaries.delete(id);
            games.delete(movesOf(id));
            return games.delete(id);
        })
    };
})();

// Covers the screen while a saved game is replayed; without a percentage it goes away.
window.ShowSoloProgress = percent => {
    let cover = document.getElementById("solo-progress");
    if (percent === null) {
        if (!cover) return;
        // Taps made while the game was busy arrive now. They must still find the cover, not what is under it.
        cover.removeAttribute("id");
        cover.className = "solo-progress-done";
        setTimeout(() => cover.remove(), 150);
        return;
    }
    if (!cover) {
        cover = document.createElement("div");
        cover.id = "solo-progress";
        cover.setAttribute("role", "status");
        cover.innerHTML = '<div><p>Opening your game…</p><progress max="100"></progress></div>';
        document.body.appendChild(cover);
    }
    cover.querySelector("progress").value = percent;
};
