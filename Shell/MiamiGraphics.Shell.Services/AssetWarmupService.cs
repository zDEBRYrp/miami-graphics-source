using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Shell.Services;

public sealed class AssetWarmupService
{
	private sealed class CoverRow
	{
		[JsonPropertyName("cover_url")]
		public string? CoverUrl { get; set; }
	}

	private sealed class ReduxImageRow
	{
		[JsonPropertyName("preview_url")]
		public string? PreviewUrl { get; set; }
	}

	private sealed class GunPreviewRow
	{
		[JsonPropertyName("preview_url")]
		public string? PreviewUrl { get; set; }
	}

	private const int TopCoversCount = 50;

	private static readonly HttpClient SharedHttp = HttpClientFactory.CreateFragmenting(TimeSpan.FromSeconds(30.0));

	private readonly AssetCache _cache;

	private readonly SupabaseClient _supabase;

	public AssetWarmupService(AssetCache cache, SupabaseClient supabase)
	{
		_cache = cache;
		_supabase = supabase;
	}

	public async Task RunAsync()
	{
		Stopwatch.StartNew();
		try
		{
			_cache.WarmInMemoryIndex();
			List<string> list = await CollectTopAssetUrls();
			if (list.Count == 0)
			{
				return;
			}
			SemaphoreSlim sem = new SemaphoreSlim(12);
			try
			{
				CancellationTokenSource hardCap = new CancellationTokenSource(TimeSpan.FromSeconds(30.0));
				try
				{
					await Task.WhenAll(((IEnumerable<string>)list).Select((Func<string, Task>)(async (string url) =>
					{
						_ = 1;
						try
						{
							await sem.WaitAsync(hardCap.Token);
							try
							{
								await FetchAndCache(url, hardCap.Token);
							}
							finally
							{
								sem.Release();
							}
						}
						catch (OperationCanceledException)
						{
						}
					})));
					_cache.EvictIfOversize();
				}
				finally
				{
					if (hardCap != null)
					{
						((IDisposable)hardCap).Dispose();
					}
				}
			}
			finally
			{
				if (sem != null)
				{
					((IDisposable)sem).Dispose();
				}
			}
		}
		catch (Exception)
		{
		}
	}

	private async Task<List<string>> CollectTopAssetUrls()
	{
		List<string> urls = new List<string>();
		try
		{
			foreach (CoverRow item in await _supabase.SelectAsync<CoverRow>("gunpacks", $"select=cover_url&order=download_count.desc.nullslast&limit={50}"))
			{
				if (!string.IsNullOrWhiteSpace(item.CoverUrl))
				{
					urls.Add(item.CoverUrl);
				}
			}
		}
		catch (Exception)
		{
		}
		try
		{
			foreach (ReduxImageRow item2 in await _supabase.SelectAsync<ReduxImageRow>("redux_items", $"select=preview_url&order=uploaded_at.desc.nullslast&limit={50}"))
			{
				if (!string.IsNullOrWhiteSpace(item2.PreviewUrl))
				{
					urls.Add(item2.PreviewUrl);
				}
			}
		}
		catch (Exception)
		{
		}
		try
		{
			foreach (GunPreviewRow item3 in await _supabase.SelectAsync<GunPreviewRow>("gunpack_guns", "select=preview_url&preview_url=not.is.null&limit=300"))
			{
				if (!string.IsNullOrWhiteSpace(item3.PreviewUrl))
				{
					urls.Add(item3.PreviewUrl);
				}
			}
		}
		catch (Exception)
		{
		}
		return urls;
	}

	private async Task FetchAndCache(string url, CancellationToken ct = default(CancellationToken))
	{
		if (_cache.TryGet(url).HasValue)
		{
			return;
		}
		try
		{
			using HttpResponseMessage resp = await SharedHttp.GetAsync(url, HttpCompletionOption.ResponseContentRead, ct);
			if (!resp.IsSuccessStatusCode)
			{
				return;
			}
			byte[] body = await resp.Content.ReadAsByteArrayAsync(ct);
			string contentType = resp.Content.Headers.ContentType?.ToString() ?? "application/octet-stream";
			_cache.Put(url, body, contentType);
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception)
		{
		}
	}
}
