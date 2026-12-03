using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Shell.Services;

namespace MiamiGraphics.Shell.Bridge;

// Serves only the bundled UI on loopback; WebSocket commands require a per-run token.
internal sealed class LocalWebServer : IDisposable
{
    private const int MaxMessageBytes = 1024 * 1024;
    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly WebViewBridgeHost _bridge;
    private readonly string _uiRoot;
    private readonly LocalWebSession _session;
    internal string Url => $"http://127.0.0.1:{_session.Port}/#session={_session.Token}";

    internal LocalWebServer(WebViewBridgeHost bridge, string uiRoot)
    {
        _bridge = bridge ?? throw new ArgumentNullException(nameof(bridge));
        _uiRoot = Path.GetFullPath(uiRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!File.Exists(Path.Combine(_uiRoot, "index.html"))) throw new DirectoryNotFoundException("Web UI is missing");
        using var picker = new TcpListener(IPAddress.Loopback, 0);
        picker.Start();
        int port = ((IPEndPoint)picker.LocalEndpoint).Port;
        picker.Stop();
        _session = new LocalWebSession(port);
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
    }

    internal void Start() { _listener.Start(); _ = AcceptLoopAsync(); }
    private async Task AcceptLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            HttpListenerContext context;
            try { context = await _listener.GetContextAsync().ConfigureAwait(false); }
            catch (Exception) when (_stop.IsCancellationRequested) { break; }
            _ = HandleAsync(context);
        }
    }
    private async Task HandleAsync(HttpListenerContext context)
    {
        try
        {
            var request = context.Request;
            if (request.RemoteEndPoint == null || !IPAddress.IsLoopback(request.RemoteEndPoint.Address)) { context.Response.StatusCode = 403; context.Response.Close(); return; }
            if (request.IsWebSocketRequest && request.Url?.AbsolutePath == "/bridge")
            {
                string? protocol = request.Headers["Sec-WebSocket-Protocol"];
                string? token = protocol != null && protocol.StartsWith("miami-", StringComparison.Ordinal) ? protocol.Substring(6) : null;
                if (!_session.IsAuthorized(request.RemoteEndPoint.Address, request.Headers["Origin"], token)) { context.Response.StatusCode = 403; context.Response.Close(); return; }
                var socket = (await context.AcceptWebSocketAsync(protocol).ConfigureAwait(false)).WebSocket;
                await RunSocketAsync(socket).ConfigureAwait(false);
                return;
            }
            if (request.HttpMethod == "GET" && request.Url?.AbsolutePath == "/bridge-history")
            {
                if (!_session.IsAuthorized(request.RemoteEndPoint.Address, request.Headers["Origin"] ?? $"http://127.0.0.1:{_session.Port}", request.Headers["X-Miami-Session"])) { context.Response.StatusCode = 403; context.Response.Close(); return; }
                string history = await _bridge.ReadDesktopHistoryAsync().ConfigureAwait(false);
                byte[] result = Encoding.UTF8.GetBytes(history);
                context.Response.ContentType = "application/json; charset=utf-8";
                context.Response.Headers["Cache-Control"] = "no-store";
                context.Response.ContentLength64 = result.Length;
                await context.Response.OutputStream.WriteAsync(result, 0, result.Length, _stop.Token).ConfigureAwait(false);
                context.Response.Close(); return;
            }
            if (request.HttpMethod == "POST" && request.Url?.AbsolutePath == "/bridge-upload")
            {
                if (!_session.IsAuthorized(request.RemoteEndPoint.Address, request.Headers["Origin"], request.Headers["X-Miami-Session"])) { context.Response.StatusCode = 403; context.Response.Close(); return; }
                const int maxUpload = 256 * 1024 * 1024;
                if (request.ContentLength64 > maxUpload) { context.Response.StatusCode = 413; context.Response.Close(); return; }
                using var upload = new MemoryStream();
                byte[] chunk = new byte[81920]; int count;
                while ((count = await request.InputStream.ReadAsync(chunk, 0, chunk.Length, _stop.Token).ConfigureAwait(false)) > 0)
                {
                    if (upload.Length + count > maxUpload) { context.Response.StatusCode = 413; context.Response.Close(); return; }
                    upload.Write(chunk, 0, count);
                }
                if (upload.Length == 0) { context.Response.StatusCode = 400; context.Response.Close(); return; }
                string mime = request.QueryString["type"] ?? "application/octet-stream";
                string url = BridgeResources.Put(upload.ToArray(), mime);
                byte[] result = JsonSerializer.SerializeToUtf8Bytes(new { url });
                context.Response.ContentType = "application/json; charset=utf-8";
                context.Response.Headers["Cache-Control"] = "no-store";
                context.Response.ContentLength64 = result.Length;
                await context.Response.OutputStream.WriteAsync(result, 0, result.Length, _stop.Token).ConfigureAwait(false);
                context.Response.Close(); return;
            }
            if (request.HttpMethod == "GET" && request.Url?.AbsolutePath.StartsWith("/bridge-res/", StringComparison.Ordinal) == true)
            {
                string[] parts = request.Url.AbsolutePath.Substring("/bridge-res/".Length).Split('/', 2);
                string origin = request.Headers["Origin"] ?? $"http://127.0.0.1:{_session.Port}";
                if (parts.Length != 2 || !_session.IsAuthorized(request.RemoteEndPoint.Address, origin, parts[0])) { context.Response.StatusCode = 403; context.Response.Close(); return; }
                if (!BridgeResources.TryServe("/" + parts[1], out byte[] bytes, out string mime, out bool immutable)) { context.Response.StatusCode = 404; context.Response.Close(); return; }
                context.Response.ContentType = mime;
                context.Response.Headers["Cache-Control"] = "private, no-store";
                context.Response.Headers["Referrer-Policy"] = "no-referrer";
                context.Response.ContentLength64 = bytes.Length;
                await context.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length, _stop.Token).ConfigureAwait(false);
                context.Response.Close(); return;
            }
            if (request.HttpMethod == "GET" && request.Url?.AbsolutePath.StartsWith("/bridge-assets/bigmap3d/", StringComparison.Ordinal) == true)
            {
                string origin = request.Headers["Origin"] ?? $"http://127.0.0.1:{_session.Port}";
                if (!_session.IsAuthorized(request.RemoteEndPoint.Address, origin, request.Headers["X-Miami-Session"])) { context.Response.StatusCode = 403; context.Response.Close(); return; }
                string name = Uri.UnescapeDataString(request.Url.AbsolutePath.Substring("/bridge-assets/bigmap3d/".Length));
                if (name != Path.GetFileName(name) || !name.EndsWith(".glb", StringComparison.OrdinalIgnoreCase)) { context.Response.StatusCode = 404; context.Response.Close(); return; }
                string asset = Path.Combine(AppBridge.BigMap3dDir, name);
                if (!File.Exists(asset)) { context.Response.StatusCode = 404; context.Response.Close(); return; }
                context.Response.ContentType = "model/gltf-binary";
                context.Response.Headers["Cache-Control"] = "private, no-store";
                using var assetStream = File.OpenRead(asset);
                context.Response.ContentLength64 = assetStream.Length;
                await assetStream.CopyToAsync(context.Response.OutputStream, 81920, _stop.Token).ConfigureAwait(false);
                context.Response.Close(); return;
            }
            if (request.HttpMethod != "GET" && request.HttpMethod != "HEAD") { context.Response.StatusCode = 405; context.Response.Close(); return; }
            string relative = Uri.UnescapeDataString(request.Url?.AbsolutePath ?? "/").TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
            if (relative.Length == 0) relative = "index.html";
            string file = Path.GetFullPath(Path.Combine(_uiRoot, relative));
            if (!file.StartsWith(_uiRoot, StringComparison.OrdinalIgnoreCase) || !File.Exists(file)) { context.Response.StatusCode = 404; context.Response.Close(); return; }
            context.Response.ContentType = Path.GetExtension(file).ToLowerInvariant() switch { ".html" => "text/html; charset=utf-8", ".js" => "text/javascript; charset=utf-8", ".css" => "text/css; charset=utf-8", ".json" => "application/json; charset=utf-8", ".svg" => "image/svg+xml", ".png" => "image/png", ".webp" => "image/webp", ".woff2" => "font/woff2", _ => "application/octet-stream" };
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.Headers["Cache-Control"] = "no-store";
            using var stream = File.OpenRead(file);
            context.Response.ContentLength64 = stream.Length;
            if (request.HttpMethod == "GET") await stream.CopyToAsync(context.Response.OutputStream, 81920, _stop.Token).ConfigureAwait(false);
            context.Response.Close();
        }
        catch (Exception) { try { context.Response.Abort(); } catch { } }
    }
    private async Task RunSocketAsync(WebSocket socket)
    {
        using (socket)
        using (var sendGate = new SemaphoreSlim(1, 1))
        {
            async Task SendAsync(string text)
            {
                text = text.Replace("https://res.huntergraphics.local/", $"http://127.0.0.1:{_session.Port}/bridge-res/{_session.Token}/", StringComparison.Ordinal);
                var bytes = Encoding.UTF8.GetBytes(text);
                await sendGate.WaitAsync(_stop.Token).ConfigureAwait(false);
                try { if (socket.State == WebSocketState.Open) await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, _stop.Token).ConfigureAwait(false); }
                finally { sendGate.Release(); }
            }
            void Broadcast(string json) { _ = SendEventAsync(json); }
            async Task SendEventAsync(string json) { try { await SendAsync(json).ConfigureAwait(false); } catch { } }
            _bridge.AdditionalEvent += Broadcast;
            try
            {
                byte[] buffer = new byte[8192];
                while (socket.State == WebSocketState.Open && !_stop.IsCancellationRequested)
                {
                    using var data = new MemoryStream(); WebSocketReceiveResult result;
                    do
                    {
                        result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), _stop.Token).ConfigureAwait(false);
                        if (result.MessageType == WebSocketMessageType.Close) return;
                        if (result.MessageType != WebSocketMessageType.Text || data.Length + result.Count > MaxMessageBytes) { await socket.CloseAsync(WebSocketCloseStatus.MessageTooBig, "Invalid message", CancellationToken.None).ConfigureAwait(false); return; }
                        data.Write(buffer, 0, result.Count);
                    } while (!result.EndOfMessage);
                    string raw = Encoding.UTF8.GetString(data.ToArray());
                    string? response = null;
                    await _bridge.DispatchTrustedMessageAsync(raw, json => response = json).ConfigureAwait(false);
                    if (response != null) await SendAsync(response).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { }
            catch (WebSocketException) { }
            finally { _bridge.AdditionalEvent -= Broadcast; }
        }
    }
    public void Dispose() { _stop.Cancel(); _listener.Close(); _stop.Dispose(); }
}
