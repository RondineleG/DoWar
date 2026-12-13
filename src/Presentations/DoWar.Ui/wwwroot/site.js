window.doWar = {
    openDialog(element) {
        if (!element.open) element.showModal();
    },
    centerMap(element) {
        element.scrollTo((element.scrollWidth - element.clientWidth) / 2,
            (element.scrollHeight - element.clientHeight) / 2);
    }
};

Object.assign(window.doWar, {
    loadRoom() {
        try { return JSON.parse(sessionStorage.getItem('dowar-room')); }
        catch { return null; }
    },
    saveRoom(credentials) {
        try {
            if (credentials) sessionStorage.setItem('dowar-room', JSON.stringify(credentials));
            else sessionStorage.removeItem('dowar-room');
        } catch { /* A room remains usable when storage is unavailable. */ }
    },
    async copyRoom(code) {
        if (!navigator.clipboard) return false;
        try { await navigator.clipboard.writeText(code); return true; }
        catch { return false; }
    }
});
