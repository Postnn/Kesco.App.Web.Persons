(() => {
    const nativePrint = window.print.bind(window);
    let active = null;
    let pendingHtml = null;
    const cleanupSession = session => {
        if (session.done) return;
        session.done = true;
        if (session.win) session.win.removeEventListener('afterprint', session.listener);
        session.frame.remove();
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
        const frame = document.createElement('iframe');
        frame.className = 'persons-print-frame';
        frame.style.cssText = 'position:absolute;left:-9999px;top:0;width:800px;height:600px;border:0;';
        frame.setAttribute('aria-hidden', 'true');
        const session = { frame, win: null, listener: () => finish(session), done: false };
        try {
            document.body.appendChild(frame);
            const win = frame.contentWindow;
            if (!win || typeof win.print !== 'function' || !win.document) throw new Error('Печать недоступна.');
            session.win = win;
            const doc = win.document;
            doc.open();
            doc.write('<!DOCTYPE html><html><head><meta charset="utf-8"><base href="' +
                document.baseURI.replace(/"/g, '&quot;') + '"></head><body></body></html>');
            doc.close();
            doc.documentElement.className = document.documentElement.className;
            for (const node of document.head.querySelectorAll('style, link[rel="stylesheet"]'))
                doc.head.appendChild(node.cloneNode(true));
            const root = doc.createElement('div');
            root.className = 'persons-print-root';
            root.innerHTML = html;
            doc.body.appendChild(root);
            active = session;
            document.body.classList.add('persons-printing');
            win.addEventListener('afterprint', session.listener);
            win.print();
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
