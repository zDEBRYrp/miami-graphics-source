using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.HotSwap;
using MiamiGraphics.Core.I18n;
using Microsoft.Web.WebView2.Core;

namespace MiamiGraphics.Shell.Services;

public sealed class GunsmithApiInterceptor
{
	private const string Host = "gunsmith.huntergraphics.local";

	private readonly CoreWebView2 _webView;

	private readonly GunsmithService _service;

	private readonly string _staticRoot;

	private bool _registered;

	private static readonly string LogPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "gunsmith-api.log");

	public GunsmithApiInterceptor(CoreWebView2 webView, GunsmithService service, string staticRoot)
	{
		_webView = webView;
		_service = service;
		_staticRoot = Path.GetFullPath(staticRoot);
	}

	private static void Log(string msg)
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
			File.AppendAllText(LogPath, $"{DateTime.Now:HH:mm:ss.fff} {msg}{Environment.NewLine}");
		}
		catch
		{
		}
	}

	public void Register()
	{
		if (!_registered)
		{
			_registered = true;
			_webView.AddWebResourceRequestedFilter("https://gunsmith.huntergraphics.local/*", CoreWebView2WebResourceContext.All);
			_webView.WebResourceRequested += OnRequested;
			Log($"=== interceptor registered (whole host https://{"gunsmith.huntergraphics.local"}/*, root={_staticRoot}) ===");
		}
	}

	private async void OnRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs args)
	{
		CoreWebView2Deferral deferral = args.GetDeferral();
		string url = args.Request.Uri;
		try
		{
			Uri uri;
			try
			{
				uri = new Uri(url);
			}
			catch
			{
				return;
			}
			if (!string.Equals(uri.Host, "gunsmith.huntergraphics.local", StringComparison.OrdinalIgnoreCase))
			{
				return;
			}
			string path = uri.AbsolutePath;
			if (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
			{
				string method = args.Request.Method ?? "GET";
				Dictionary<string, string> query = ParseQuery(uri.Query);
				byte[] body = await ReadBodyAsync(args.Request);
				if (IsMutatingGunsmithApi(path) && HotSwapBlocksGunsmith(out string msg))
				{
					byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
					{
						ok = false,
						error = msg
					}));
					args.Response = _webView.Environment.CreateWebResourceResponse(new MemoryStream(bytes, writable: false), 409, "Conflict", "Content-Type: application/json\r\nCache-Control: no-store");
					Log(method + " " + path + " -> 409 (заблокировано режимом Rockstar)");
					return;
				}
				GunsmithService.ApiResponse apiResponse = await _service.HandleAsync(method, path, query, body, CancellationToken.None);
				Log($"{method} {path} -> {apiResponse.Status} ({apiResponse.Body.Length}b)" + ((apiResponse.Status >= 400) ? (" :: " + Encoding.UTF8.GetString(apiResponse.Body)) : ""));
				args.Response = _webView.Environment.CreateWebResourceResponse(new MemoryStream(apiResponse.Body, writable: false), apiResponse.Status, StatusReason(apiResponse.Status), "Content-Type: " + apiResponse.ContentType + "\r\nCache-Control: no-store");
			}
			else
			{
				ServeStatic(args, path);
			}
		}
		catch (Exception ex)
		{
			Log($"EXCEPTION {url}: {ex.GetType().Name}: {ex.Message}");
			try
			{
				byte[] bytes2 = Encoding.UTF8.GetBytes("{\"ok\":false,\"error\":" + JsonSerializer.Serialize(ex.Message) + "}");
				args.Response = _webView.Environment.CreateWebResourceResponse(new MemoryStream(bytes2, writable: false), 500, "Internal Server Error", "Content-Type: application/json; charset=utf-8\r\nCache-Control: no-store");
			}
			catch
			{
			}
		}
		finally
		{
			deferral.Complete();
		}
	}

	private void ServeStatic(CoreWebView2WebResourceRequestedEventArgs args, string path)
	{
		string text = Uri.UnescapeDataString(path.TrimStart('/'));
		if (string.IsNullOrEmpty(text))
		{
			text = "index.html";
		}
		string fullPath = Path.GetFullPath(Path.Combine(_staticRoot, text.Replace('/', Path.DirectorySeparatorChar)));
		if (!fullPath.StartsWith(_staticRoot, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath))
		{
			Log("STATIC 404 " + path);
			byte[] bytes = Encoding.UTF8.GetBytes("not found");
			args.Response = _webView.Environment.CreateWebResourceResponse(new MemoryStream(bytes, writable: false), 404, "Not Found", "Content-Type: text/plain");
		}
		else
		{
			byte[] buffer = File.ReadAllBytes(fullPath);
			string text2 = MimeOf(fullPath);
			args.Response = _webView.Environment.CreateWebResourceResponse(new MemoryStream(buffer, writable: false), 200, "OK", "Content-Type: " + text2 + "\r\nCache-Control: no-store");
		}
	}

	private static string MimeOf(string path)
	{
		switch (Path.GetExtension(path).ToLowerInvariant())
		{
		case ".html":
			return "text/html; charset=utf-8";
		case ".mjs":
		case ".js":
			return "text/javascript; charset=utf-8";
		case ".css":
			return "text/css; charset=utf-8";
		case ".json":
			return "application/json; charset=utf-8";
		case ".png":
			return "image/png";
		case ".jpeg":
		case ".jpg":
			return "image/jpeg";
		case ".webp":
			return "image/webp";
		case ".svg":
			return "image/svg+xml";
		case ".woff2":
			return "font/woff2";
		case ".woff":
			return "font/woff";
		case ".glb":
			return "model/gltf-binary";
		case ".wasm":
			return "application/wasm";
		default:
			return "application/octet-stream";
		}
	}

	private static async Task<byte[]> ReadBodyAsync(CoreWebView2WebResourceRequest req)
	{
		Stream content = req.Content;
		if (content == null)
		{
			return Array.Empty<byte>();
		}
		using MemoryStream ms = new MemoryStream();
		await content.CopyToAsync(ms);
		return ms.ToArray();
	}

	private static bool IsMutatingGunsmithApi(string path)
	{
		if (!path.StartsWith("/api/apply", StringComparison.OrdinalIgnoreCase) && !path.StartsWith("/api/anim-install", StringComparison.OrdinalIgnoreCase) && !path.StartsWith("/api/anim-remove", StringComparison.OrdinalIgnoreCase) && !path.StartsWith("/api/install", StringComparison.OrdinalIgnoreCase))
		{
			return path.StartsWith("/api/remove", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	private static bool HotSwapBlocksGunsmith(out string msg)
	{
		msg = string.Empty;
		try
		{
			HotSwapMode hotSwapMode = HotSwapModeStore.Read();
			if (!hotSwapMode.Enabled || string.IsNullOrWhiteSpace(hotSwapMode.GtaRoot))
			{
				return false;
			}
			if (GameFileSwapper.ReadSet(hotSwapMode.GtaRoot).Count == 0)
			{
				return false;
			}
			msg = Loc.T("error.rockstarModeBlocksChange");
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static Dictionary<string, string> ParseQuery(string query)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		if (string.IsNullOrEmpty(query))
		{
			return dictionary;
		}
		string text;
		if (!query.StartsWith("?"))
		{
			text = query;
		}
		else
		{
			string text2 = query;
			text = text2.Substring(1, text2.Length - 1);
		}
		string[] array = text.Split('&', StringSplitOptions.RemoveEmptyEntries);
		foreach (string text3 in array)
		{
			int num = text3.IndexOf('=');
			if (num < 0)
			{
				dictionary[Uri.UnescapeDataString(text3)] = "";
				continue;
			}
			string key = Uri.UnescapeDataString(text3.Substring(0, num));
			string text2 = text3;
			int num2 = num + 1;
			string value = Uri.UnescapeDataString(text2.Substring(num2, text2.Length - num2).Replace('+', ' '));
			dictionary[key] = value;
		}
		return dictionary;
	}

	private static string StatusReason(int status)
	{
		return status switch
		{
			200 => "OK", 
			400 => "Bad Request", 
			404 => "Not Found", 
			499 => "Client Closed Request", 
			500 => "Internal Server Error", 
			_ => "OK", 
		};
	}
}
