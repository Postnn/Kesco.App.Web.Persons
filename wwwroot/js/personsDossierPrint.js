(() => {
    const nativePrint = window.print.bind(window);
    let active = null;
    const cleanup = session => {
        session.root.remove();
        window.removeEventListener('afterprint', session.listener);
        if (active !== session) return;
        active = null;
        document.body.classList.remove('persons-printing');
    };
    window.personsDossierPrint = {
        cancel() {
            if (active) cleanup(active);
        }
    };
    window.print = html => {
        if (active) cleanup(active);
        if (typeof html !== 'string') return nativePrint();
        if (!html.trim()) return false;
        const root = document.createElement('div');
        root.className = 'persons-print-root';
        root.innerHTML = html;
        document.body.appendChild(root);
        document.body.classList.add('persons-printing');
        const session = { root, listener: null, startedAt: window.performance.now() };
        session.listener = event => {
            if (event.timeStamp < session.startedAt) return;
            cleanup(session);
        };
        active = session;
        window.addEventListener('afterprint', session.listener);
        try {
            nativePrint();
        } catch {
            cleanup(session);
            return false;
        }
        return true;
    };
})();
