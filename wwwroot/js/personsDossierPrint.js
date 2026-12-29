(() => {
    const nativePrint = window.print.bind(window);
    let active = null;
    let pendingHtml = null;
    const cleanupSession = session => {
        if (session.done) return;
        session.done = true;
        window.removeEventListener('afterprint', session.listener);
        session.root.remove();
        if (active === session) active = null;
        if (!active) document.body.classList.remove('persons-printing');
    };
    const cancelAll = () => {
        pendingHtml = null;
        if (active) cleanupSession(active);
        document.body.classList.remove('persons-printing');
    };
    const finish = session => {
        const wasActive = active === session && !session.done;
        cleanupSession(session);
        if (!wasActive || pendingHtml === null) return;
        const next = pendingHtml;
        pendingHtml = null;
        start(next);
    };
    function start(html) {
        const root = document.createElement('div');
        root.className = 'persons-print-root';
        root.innerHTML = html;
        const session = { root, listener: null, done: false };
        session.listener = () => finish(session);
        active = session;
        document.body.appendChild(root);
        document.body.classList.add('persons-printing');
        window.addEventListener('afterprint', session.listener);
        try {
            nativePrint();
        } catch {
            cancelAll();
            return false;
        }
        return true;
    }
    window.personsDossierPrint = { cancel: cancelAll };
    window.print = html => {
        if (typeof html !== 'string') {
            cancelAll();
            return nativePrint();
        }
        if (!html.trim()) return false;
        if (active) {
            pendingHtml = html;
            return true;
        }
        return start(html);
    };
})();
