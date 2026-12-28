(() => {
    const nativePrint = window.print.bind(window);
    window.print = html => {
        if (typeof html !== 'string') return nativePrint();
        const root = document.createElement('div');
        root.className = 'persons-print-root';
        root.innerHTML = html;
        document.body.appendChild(root);
        document.body.classList.add('persons-printing');
        const cleanup = () => {
            root.remove();
            document.body.classList.remove('persons-printing');
        };
        window.addEventListener('afterprint', cleanup, { once: true });
        nativePrint();
        return true;
    }
})();
