(() => {
  // In the desktop app the native WebView bridge is already present.
  if (window.chrome && window.chrome.webview) return;
  const match = /^#session=([0-9a-f]{64})$/i.exec(location.hash);
  if (!match || location.protocol !== 'http:' || location.hostname !== '127.0.0.1') return;
  const secret = match[1];
  history.replaceState(null, '', location.pathname + location.search);
  const nativeFetch = window.fetch.bind(window);
  window.fetch = (input, options) => {
    const url = typeof input === 'string' ? input : input instanceof Request ? input.url : String(input);
    const uploadPrefix = 'https://res.huntergraphics.local/upload?';
    if (url.startsWith(uploadPrefix)) {
      const headers = new Headers(input instanceof Request ? input.headers : undefined);
      if (options && options.headers) new Headers(options.headers).forEach((value, key) => headers.set(key, value));
      headers.set('X-Miami-Session', secret);
      return nativeFetch(`/bridge-upload?${url.slice(uploadPrefix.length)}`, { ...options, headers });
    }
    const prefix = 'https://bigmap3d.huntergraphics.local/';
    if (!url.startsWith(prefix)) return nativeFetch(input, options);
    const headers = new Headers(input instanceof Request ? input.headers : undefined);
    if (options && options.headers) new Headers(options.headers).forEach((value, key) => headers.set(key, value));
    headers.set('X-Miami-Session', secret);
    return nativeFetch(`/bridge-assets/bigmap3d/${url.slice(prefix.length)}`, { ...options, headers });
  };
  nativeFetch('/bridge-history', { headers: { 'X-Miami-Session': secret } })
    .then(response => { if (!response.ok) throw new Error('history unavailable'); return response.json(); })
    .then(raw => {
      const desktop = typeof raw === 'string' ? JSON.parse(raw) : [];
      const key = 'mg.redux.installHistory.v1';
      const browser = JSON.parse(localStorage.getItem(key) || '[]');
      if (!Array.isArray(desktop) || !Array.isArray(browser)) return;
      const seen = new Set();
      const merged = [...browser, ...desktop].filter(item => item && typeof item === 'object' && typeof item.id === 'string' && !seen.has(item.id) && seen.add(item.id));
      merged.sort((a, b) => String(b.at || '').localeCompare(String(a.at || '')));
      if (merged.length) { localStorage.setItem(key, JSON.stringify(merged.slice(0, 60))); window.dispatchEvent(new Event('mg-redux-history')); }
    }).catch(error => console.warn('[web] history import failed', error));
  const listeners = new Set();
  const pending = [];
  const socket = new WebSocket(`ws://${location.host}/bridge`, `miami-${secret}`);
  socket.addEventListener('open', () => { while (pending.length) socket.send(pending.shift()); });
  socket.addEventListener('message', event => {
    let data;
    try { data = JSON.parse(event.data); } catch { return; }
    for (const listener of listeners) { try { listener({ data }); } catch (error) { console.error(error); } }
  });
  socket.addEventListener('close', () => { pending.length = 0; });
  const webview = {
    addEventListener(type, listener) { if (type === 'message') listeners.add(listener); },
    removeEventListener(type, listener) { if (type === 'message') listeners.delete(listener); },
    postMessage(data) {
      if (typeof data !== 'string') throw new TypeError('Expected a bridge message');
      if (socket.readyState === WebSocket.OPEN) socket.send(data);
      else if (socket.readyState === WebSocket.CONNECTING) pending.push(data);
      else throw new Error('Local bridge is disconnected');
    }
  };
  window.chrome = window.chrome || {};
  window.chrome.webview = webview;
})();
