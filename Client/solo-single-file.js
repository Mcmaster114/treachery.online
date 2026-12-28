// Only in the single HTML file made by package-solo-html.py. The files of the game are in script elements with "data-file" at the end of
// the page. This gives them to whatever asks for them by their usual address.
window.soloFiles = (() => {
    const packed = new Map();
    const urls = new Map();

    // Blazor takes everything after the base address as the page to show. This file is the start page, whatever it is called.
    const base = document.createElement('base');
    base.href = location.href.replace(/[?#].*/, '') + '/';
    document.head.appendChild(base);

    function bytesOf(element) {
        const text = element.textContent;
        element.remove();
        if (Uint8Array.fromBase64) return Uint8Array.fromBase64(text);
        const binary = atob(text);
        const bytes = new Uint8Array(binary.length);
        for (let i = 0; i < binary.length; i++) bytes[i] = binary.charCodeAt(i);
        return bytes;
    }

    function streamOf(path) {
        const element = packed.get(path);
        packed.delete(path);
        const stream = new Blob([bytesOf(element)]).stream();
        const headers = { 'Content-Type': element.dataset.kind };
        return new Response('zipped' in element.dataset ? stream.pipeThrough(new DecompressionStream('gzip')) : stream, { headers });
    }

    const pathOf = url => decodeURI(url.startsWith(base.href) ? url.slice(base.href.length) : url).replace(/^(\.?\/)+/, '').replace(/[?#].*/, '');

    /** The address of a file inside this page; any other address stays as it is. */
    function find(url) {
        if (typeof url !== 'string' || /^(data|blob|https?):/.test(url)) return url;
        try { return urls.get(pathOf(url)) ?? url; } catch { return url; } // Not a valid address, so not one of these files.
    }

    const inStyle = text => text.includes('url(') ? text.replace(/url\((["']?)([^"')]+)\1\)/g, (all, quote, url) => `url(${quote}${find(url)}${quote})`) : text;
    const inMarkup = text => inStyle(text).replace(/\b(src|href|poster)=(["'])(.*?)\2/g, (all, name, quote, url) => `${name}=${quote}${find(url)}${quote}`);

    function change(type, name, how) {
        const property = Object.getOwnPropertyDescriptor(type.prototype, name);
        Object.defineProperty(type.prototype, name, { ...property, set(value) { property.set.call(this, how(value)); } });
    }

    function answerRequests() {
        const setAttribute = Element.prototype.setAttribute;
        Element.prototype.setAttribute = function (name, value) {
            if (name === 'src' || name === 'href' || name === 'poster') value = find(value);
            else if (name === 'style') value = inStyle(String(value));
            setAttribute.call(this, name, value);
        };
        change(HTMLImageElement, 'src', find);
        change(HTMLMediaElement, 'src', find);
        change(Element, 'innerHTML', value => typeof value === 'string' ? inMarkup(value) : value);
        const OriginalAudio = window.Audio;
        window.Audio = function (url) { return url === undefined ? new OriginalAudio() : new OriginalAudio(find(url)); };
        window.Audio.prototype = OriginalAudio.prototype;
    }

    return {
        async start() {
            if (!window.DecompressionStream) {
                document.getElementById('app').textContent = 'This browser is too old for Treachery. Please open this file in a current Edge, Chrome, Firefox or Safari.';
                return;
            }
            for (const element of document.querySelectorAll('script[data-file]')) packed.set(element.dataset.file, element);
            // The page can ask for a picture or sound at any moment, and needs its address at once.
            await Promise.all([...packed.keys()].filter(path => !path.endsWith('.wasm')).map(async path => urls.set(path, URL.createObjectURL(await streamOf(path).blob()))));
            answerRequests();
            const name = url => `_framework/${url.split('/').pop().replace(/[?#].*/, '')}`;
            await Blazor.start({
                loadBootResource: (type, file, url) => type === 'dotnetjs' ? urls.get(name(url)) : packed.has(name(url)) ? Promise.resolve(streamOf(name(url))) : undefined
            });
        }
    };
})();
