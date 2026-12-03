(() => {
  // In the desktop app the native WebView bridge is already present.
  if (window.chrome && window.chrome.webview) return;
  const match = /^#session=([0-9a-f]{64})$/i.exec(location.hash);
  if (!match || location.protocol !== 'http:' || location.hostname !== '127.0.0.1') return;
  const secret = match[1];
  history.replaceState(null, '', location.pathname + location.search);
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
