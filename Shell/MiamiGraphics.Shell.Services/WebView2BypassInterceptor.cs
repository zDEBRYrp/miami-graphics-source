using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

namespace MiamiGraphics.Shell.Services;

internal sealed class WebView2BypassInterceptor
{
	private sealed class ResponseOwningStream : Stream
	{
		private readonly Stream _inner;

		private readonly HttpResponseMessage _resp;

		public override bool CanRead => _inner.CanRead;

		public override bool CanSeek => false;

		public override bool CanWrite => false;

		public override long Length
		{
			get
			{
				throw new NotSupportedException();
			}
		}

		public override long Position
		{
			get
			{
				throw new NotSupportedException();
			}
			set
			{
				throw new NotSupportedException();
			}
		}

		public ResponseOwningStream(Stream inner, HttpResponseMessage resp)
		{
			_inner = inner;
			_resp = resp;
		}

		public override void Flush()
		{
		}

		public override int Read(byte[] buffer, int offset, int count)
		{
			return _inner.Read(buffer, offset, count);
		}

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct)
		{
			return _inner.ReadAsync(buffer, offset, count, ct);
		}

		public override long Seek(long offset, SeekOrigin origin)
		{
			throw new NotSupportedException();
		}

		public override void SetLength(long value)
		{
			throw new NotSupportedException();
		}

		public override void Write(byte[] buffer, int offset, int count)
		{
			throw new NotSupportedException();
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				try
				{
					_inner.Dispose();
				}
				catch
				{
				}
				try
				{
					_resp.Dispose();
				}
				catch
				{
				}
			}
			base.Dispose(disposing);
		}
	}

	private static readonly HttpClient SharedHttp = new HttpClient(new FragmentingHttpHandler(), disposeHandler: false)
	{
		Timeout = TimeSpan.FromSeconds(60.0)
	};

	private const int MaxConnectionsPerNode = 16;

	private static readonly HttpClient NodeHttp = new HttpClient(FragmentingHttpHandler.WithConnectionLimit(16), disposeHandler: false)
	{
		Timeout = TimeSpan.FromSeconds(60.0)
	};

	private static readonly HttpClient MediaHttp = new HttpClient(new FragmentingHttpHandler(), disposeHandler: false)
	{
		Timeout = Timeout.InfiniteTimeSpan
	};

	private static readonly ConcurrentDictionary<string, Task<(byte[] Body, string Headers, int Status, string Reason)>> _inFlight = new ConcurrentDictionary<string, Task<(byte[], string, int, string)>>();

	private static readonly string[] FilterPatterns = new string[15]
	{
		"https://miamigraphicsstorage.uk/*", "https://cdn.miamigraphicsstorage.uk/*", "https://eu.miamigraphicsstorage.uk/*", "https://ru.miamigraphicsstorage.uk/*", "https://api.miamigraphicsstorage.uk/*", "https://*.r2.dev/*", "https://*.r2.cloudflarestorage.com/*", "https://i.ytimg.com/*", "https://img.youtube.com/*", "https://i.imgur.com/*",
		"https://*.imgur.com/*", "https://i.postimg.cc/*", "https://*.postimg.cc/*", "https://i.ibb.co/*", "https://*.ibb.co/*"
	};

	private static readonly HashSet<string> RestrictedRequestHeaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Host", "Connection", "Keep-Alive", "Proxy-Connection", "Transfer-Encoding", "Upgrade", "Trailer", "TE", "Expect" };

	private static readonly HashSet<string> RestrictedResponseHeaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Transfer-Encoding", "Connection", "Keep-Alive", "Trailer", "Upgrade", "Proxy-Connection" };

	private readonly CoreWebView2 _webView;

	private readonly AssetCache? _cache;

	private bool _registered;

	private static readonly string[] StreamingMediaExtensions = new string[7] { ".mp4", ".webm", ".m4v", ".mov", ".m4a", ".mp3", ".ogg" };

	private static readonly TimeSpan PreviewStorageTimeout = TimeSpan.FromSeconds(25.0);

	private static HttpClient HttpFor(Uri? uri)
	{
		if (!HostResponsePolicy.IsConnectionLimitedNode(uri?.Host))
		{
			return SharedHttp;
		}
		return NodeHttp;
	}

	public WebView2BypassInterceptor(CoreWebView2 webView, AssetCache? cache = null)
	{
		_webView = webView;
		_cache = cache;
	}

	public void Register()
	{
		if (!_registered)
		{
			_registered = true;
			string[] filterPatterns = FilterPatterns;
			foreach (string uri in filterPatterns)
			{
				_webView.AddWebResourceRequestedFilter(uri, CoreWebView2WebResourceContext.All);
			}
			_webView.WebResourceRequested += OnWebResourceRequested;
		}
	}

	private async void OnWebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs args)
	{
		CoreWebView2Deferral deferral = args.GetDeferral();
		Stopwatch sw = Stopwatch.StartNew();
		string url = args.Request.Uri;
		try
		{
			if (url.Contains(".huntergraphics.local", StringComparison.OrdinalIgnoreCase))
			{
				return;
			}
			if (IsStreamingMedia(url))
			{
				string text = PreviewStorage.Rewrite(url);
				if (text != null)
				{
					args.Response = _webView.Environment.CreateWebResourceResponse(null, 302, "Found", "Location: " + text + "\r\nAccess-Control-Allow-Origin: *");
				}
				return;
			}
			string method = args.Request.Method;
			bool flag = args.Request.Headers.Any((KeyValuePair<string, string> h) => string.Equals(h.Key, "Range", StringComparison.OrdinalIgnoreCase));
			bool isCacheable = _cache != null && string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase) && !flag;
			if (!isCacheable)
			{
				AssetCache.DiagPublic($"[bypass] NOT-CACHEABLE method={method} hasRange={flag} cacheNull={_cache == null} url={url}");
			}
			if (isCacheable)
			{
				(byte[], string)? tuple = await Task.Run(() => _cache.TryGet(url));
				if (tuple.HasValue)
				{
					(byte[], string) valueOrDefault = tuple.GetValueOrDefault();
					string headers = "Content-Type: " + valueOrDefault.Item2 + "\r\nCache-Control: public, max-age=86400\r\nAccess-Control-Allow-Origin: *";
					args.Response = _webView.Environment.CreateWebResourceResponse(new MemoryStream(valueOrDefault.Item1, writable: false), 200, "OK", headers);
					return;
				}
			}
			Task<(byte[] Body, string Headers, int Status, string Reason)> task = _inFlight.GetOrAdd(url, (string _) => FetchOnceAsync(args.Request, url, isCacheable));
			(byte[], string, int, string) tuple2;
			try
			{
				tuple2 = await task;
			}
			finally
			{
				_inFlight.TryRemove(new KeyValuePair<string, Task<(byte[], string, int, string)>>(url, task));
			}
			if (url.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
			{
				AssetCache.DiagPublic($"[bypass] glb-RESP status={tuple2.Item3} bytes={tuple2.Item1.Length} ms={sw.ElapsedMilliseconds} url={url}");
			}
			args.Response = _webView.Environment.CreateWebResourceResponse(new MemoryStream(tuple2.Item1, writable: false), tuple2.Item3, tuple2.Item4, tuple2.Item2);
		}
		catch (Exception ex)
		{
			AssetCache.DiagPublic($"[bypass] FAIL {ex.GetType().Name} '{ex.Message}' ms={sw.ElapsedMilliseconds} url={url}");
			string s = "DPI-bypass proxy error: " + ex.Message;
			MemoryStream content = new MemoryStream(Encoding.UTF8.GetBytes(s));
			args.Response = _webView.Environment.CreateWebResourceResponse(content, 502, "Bad Gateway", "Content-Type: text/plain; charset=utf-8\r\nAccess-Control-Allow-Origin: *");
		}
		finally
		{
			deferral.Complete();
		}
	}

	private static bool IsStreamingMedia(string url)
	{
		int num = url.IndexOf('?');
		if (num >= 0)
		{
			url = url.Substring(0, num);
		}
		return StreamingMediaExtensions.Any((string e) => url.EndsWith(e, StringComparison.OrdinalIgnoreCase));
	}

	private async Task StreamMediaAsync(CoreWebView2WebResourceRequestedEventArgs args, string url, Stopwatch sw)
	{
		HttpRequestMessage req = BuildOutgoingRequest(args.Request);
		HttpResponseMessage resp;
		try
		{
			resp = await MediaHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
		}
		catch (HttpRequestException)
		{
			resp = null;
		}
		if (HostResponsePolicy.ShouldTryAlternateHost((int?)resp?.StatusCode))
		{
			string text = AlternateHostUrl(req.RequestUri?.ToString() ?? url);
			if (text != null)
			{
				try
				{
					resp?.Dispose();
				}
				catch
				{
				}
				HttpRequestMessage httpRequestMessage = BuildOutgoingRequest(args.Request);
				httpRequestMessage.RequestUri = new Uri(text);
				try
				{
					resp = await MediaHttp.SendAsync(httpRequestMessage, HttpCompletionOption.ResponseHeadersRead);
				}
				catch
				{
					resp = null;
				}
			}
		}
		if (resp == null)
		{
			throw new HttpRequestException("Both RU mirror and CF origin unreachable (media)");
		}
		Stream inner = await resp.Content.ReadAsStreamAsync();
		args.Response = _webView.Environment.CreateWebResourceResponse(new ResponseOwningStream(inner, resp), (int)resp.StatusCode, resp.ReasonPhrase ?? StatusReason(resp.StatusCode), SerializeResponseHeaders(resp));
	}

	private async Task<(byte[] Body, string Headers, int Status, string Reason)> FetchOnceAsync(CoreWebView2WebResourceRequest reqIn, string url, bool isCacheable)
	{
		HttpResponseMessage resp = await TryPreviewStorageAsync(reqIn, url);
		if (resp == null)
		{
			resp = await FetchViaOriginAsync(reqIn);
		}
		byte[] bodyBytes = await resp.Content.ReadAsByteArrayAsync();
		string item = SerializeResponseHeaders(resp);
		int statusCode = (int)resp.StatusCode;
		string item2 = resp.ReasonPhrase ?? StatusReason(resp.StatusCode);
		if (isCacheable && _cache != null && statusCode >= 200 && statusCode < 300 && bodyBytes.Length != 0)
		{
			string contentType = resp.Content.Headers.ContentType?.ToString() ?? "application/octet-stream";
			AssetCache cache = _cache;
			Task.Run(() =>
			{
				cache.Put(url, bodyBytes, contentType);
			});
		}
		try
		{
			resp.Dispose();
		}
		catch
		{
		}
		return (Body: bodyBytes, Headers: item, Status: statusCode, Reason: item2);
	}

	private static async Task<HttpResponseMessage?> TryPreviewStorageAsync(CoreWebView2WebResourceRequest reqIn, string url)
	{
		if (PreviewStorage.Map(url) == null)
		{
			return null;
		}
		await PreviewStorage.WhenProbedAsync(TimeSpan.FromSeconds(3.0));
		string text = PreviewStorage.Rewrite(url);
		if (text == null)
		{
			return null;
		}
		using CancellationTokenSource cts = new CancellationTokenSource(PreviewStorageTimeout);
		HttpResponseMessage resp = null;
		try
		{
			using HttpRequestMessage req = BuildOutgoingRequest(reqIn, text);
			resp = await HttpFor(req.RequestUri).SendAsync(req, HttpCompletionOption.ResponseContentRead, cts.Token);
			int statusCode = (int)resp.StatusCode;
			switch (PreviewStorage.Judge(statusCode))
			{
			case PreviewStorage.Verdict.Use:
				return resp;
			case PreviewStorage.Verdict.NextSourceAndPenalty:
				PreviewStorage.ReportFailure($"HTTP {statusCode}");
				break;
			}
		}
		catch (Exception ex)
		{
			PreviewStorage.ReportFailure((ex is OperationCanceledException) ? "таймаут" : ex.GetType().Name);
		}
		try
		{
			resp?.Dispose();
		}
		catch
		{
		}
		return null;
	}

	private static async Task<HttpResponseMessage> FetchViaOriginAsync(CoreWebView2WebResourceRequest reqIn)
	{
		using HttpRequestMessage req = BuildOutgoingRequest(reqIn);
		HttpResponseMessage resp;
		try
		{
			resp = await HttpFor(req.RequestUri).SendAsync(req, HttpCompletionOption.ResponseContentRead);
		}
		catch (Exception ex) when ((ex is HttpRequestException || ex is TaskCanceledException) ? true : false)
		{
			AssetCache.DiagPublic($"[bypass] primary {ex.GetType().Name} '{ex.Message}' url={req.RequestUri}");
			resp = null;
		}
		if (HostResponsePolicy.ShouldTryAlternateHost((int?)resp?.StatusCode))
		{
			string text = req.RequestUri?.ToString() ?? reqIn.Uri;
			string text2 = AlternateHostUrl(text);
			if (text2 != null && !string.Equals(text, text2, StringComparison.OrdinalIgnoreCase))
			{
				using HttpRequestMessage altReq = BuildOutgoingRequest(reqIn);
				altReq.RequestUri = new Uri(text2);
				HttpResponseMessage httpResponseMessage;
				try
				{
					httpResponseMessage = await HttpFor(altReq.RequestUri).SendAsync(altReq, HttpCompletionOption.ResponseContentRead);
				}
				catch
				{
					httpResponseMessage = null;
				}
				if (httpResponseMessage != null)
				{
					try
					{
						resp?.Dispose();
					}
					catch
					{
					}
					resp = httpResponseMessage;
				}
			}
		}
		if (resp == null)
		{
			throw new HttpRequestException("Both RU mirror and CF origin unreachable");
		}
		return resp;
	}

	private static HttpRequestMessage BuildOutgoingRequest(CoreWebView2WebResourceRequest src, string? targetUrl = null)
	{
		string requestUri = targetUrl ?? RewriteAssetUrlForRegion(src.Uri);
		HttpRequestMessage httpRequestMessage = new HttpRequestMessage(new HttpMethod(src.Method), requestUri);
		Stream content = src.Content;
		if (content != null && content.Length > 0)
		{
			MemoryStream memoryStream = new MemoryStream();
			content.CopyTo(memoryStream);
			memoryStream.Position = 0L;
			httpRequestMessage.Content = new StreamContent(memoryStream);
		}
		foreach (KeyValuePair<string, string> header in src.Headers)
		{
			string key = header.Key;
			string value = header.Value;
			if (RestrictedRequestHeaders.Contains(key))
			{
				continue;
			}
			if (key.StartsWith("Content-", StringComparison.OrdinalIgnoreCase))
			{
				HttpRequestMessage httpRequestMessage2 = httpRequestMessage;
				if (httpRequestMessage2.Content == null)
				{
					HttpContent httpContent = (httpRequestMessage2.Content = new ByteArrayContent(Array.Empty<byte>()));
				}
				httpRequestMessage.Content.Headers.TryAddWithoutValidation(key, value);
			}
			else
			{
				httpRequestMessage.Headers.TryAddWithoutValidation(key, value);
			}
		}
		return httpRequestMessage;
	}

	private static string RewriteAssetUrlForRegion(string url)
	{
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri result))
		{
			return url;
		}
		if (ServerRegionStore.EffectiveRegion() != ServerRegion.Ru)
		{
			return url;
		}
		string text = result.AbsolutePath.ToLowerInvariant();
		if (text.EndsWith(".glb", StringComparison.Ordinal) || text.EndsWith(".rpf", StringComparison.Ordinal))
		{
			return url;
		}
		if (!string.Equals(result.Host, "miamigraphicsstorage.uk", StringComparison.OrdinalIgnoreCase) && !string.Equals(result.Host, "cdn.miamigraphicsstorage.uk", StringComparison.OrdinalIgnoreCase))
		{
			return url;
		}
		return new UriBuilder(result)
		{
			Scheme = "https",
			Host = "ru.miamigraphicsstorage.uk",
			Port = -1
		}.Uri.ToString();
	}

	private static string? AlternateHostUrl(string url)
	{
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri result))
		{
			return null;
		}
		if (string.Equals(result.Host, "eu.miamigraphicsstorage.uk", StringComparison.OrdinalIgnoreCase))
		{
			if (!IsSupabaseProxyPath(result))
			{
				return null;
			}
			return WithHost(result, "ru.miamigraphicsstorage.uk");
		}
		if (string.Equals(result.Host, "ru.miamigraphicsstorage.uk", StringComparison.OrdinalIgnoreCase))
		{
			if (!IsSupabaseProxyPath(result))
			{
				return WithHost(result, "miamigraphicsstorage.uk");
			}
			return WithHost(result, "eu.miamigraphicsstorage.uk");
		}
		if ((string.Equals(result.Host, "miamigraphicsstorage.uk", StringComparison.OrdinalIgnoreCase) || string.Equals(result.Host, "cdn.miamigraphicsstorage.uk", StringComparison.OrdinalIgnoreCase)) && ServerRegionStore.Load() == ServerRegion.Ru)
		{
			return WithHost(result, "ru.miamigraphicsstorage.uk");
		}
		return null;
	}

	private static bool IsSupabaseProxyPath(Uri uri)
	{
		string absolutePath = uri.AbsolutePath;
		if (!absolutePath.StartsWith("/storage/", StringComparison.OrdinalIgnoreCase) && !absolutePath.StartsWith("/rest/", StringComparison.OrdinalIgnoreCase) && !absolutePath.StartsWith("/auth/", StringComparison.OrdinalIgnoreCase))
		{
			return absolutePath.StartsWith("/functions/", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	private static string WithHost(Uri uri, string host)
	{
		return new UriBuilder(uri)
		{
			Scheme = "https",
			Host = host,
			Port = -1
		}.Uri.ToString();
	}

	private static string SerializeResponseHeaders(HttpResponseMessage resp)
	{
		List<string> lines = new List<string>();
		bool hasAcao = false;
		AppendHeaders(resp.Headers);
		AppendHeaders(resp.Content.Headers);
		if (!hasAcao)
		{
			lines.Add("Access-Control-Allow-Origin: *");
		}
		return string.Join("\r\n", lines);
		void AppendHeaders(HttpHeaders headers)
		{
			foreach (KeyValuePair<string, IEnumerable<string>> header in headers)
			{
				if (!RestrictedResponseHeaders.Contains(header.Key))
				{
					if (string.Equals(header.Key, "Access-Control-Allow-Origin", StringComparison.OrdinalIgnoreCase))
					{
						hasAcao = true;
					}
					foreach (string item in header.Value)
					{
						lines.Add(header.Key + ": " + item);
					}
				}
			}
		}
	}

	private static string StatusReason(HttpStatusCode code)
	{
		return code switch
		{
			HttpStatusCode.OK => "OK", 
			HttpStatusCode.PartialContent => "Partial Content", 
			HttpStatusCode.NotModified => "Not Modified", 
			HttpStatusCode.NotFound => "Not Found", 
			HttpStatusCode.Forbidden => "Forbidden", 
			HttpStatusCode.InternalServerError => "Internal Server Error", 
			_ => code.ToString(), 
		};
	}
}
