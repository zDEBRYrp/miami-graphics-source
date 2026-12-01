using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.StockReset;

public sealed class StockManifestSource
{
	private static readonly Lazy<HttpClient> SharedHttp = new Lazy<HttpClient>(() => new HttpClient());

	public IReadOnlyList<string> LocalDirs { get; init; } = Array.Empty<string>();

	public string? CacheDir { get; init; }

	public Uri? RemoteBase { get; init; }

	public HttpClient? Http { get; init; }

	public GtaVersionsRegistry? Registry { get; init; }

	public static Uri? DefaultRemoteBase { get; set; }

	public static StockManifestSource CreateDefault(GtaVersionsRegistry? registry = null)
	{
		List<string> list = new List<string>();
		string environmentVariable = Environment.GetEnvironmentVariable("MG_STOCK_MANIFESTS");
		if (!string.IsNullOrWhiteSpace(environmentVariable))
		{
			list.Add(environmentVariable);
		}
		return new StockManifestSource
		{
			LocalDirs = list,
			CacheDir = AppDataRoot.Dir("stock_manifests"),
			RemoteBase = DefaultRemoteBase,
			Registry = registry
		};
	}

	public async Task<StockManifestLookup> FindAsync(string exeSha256, string? store, string? exeVersion, string edition, CancellationToken ct)
	{
		string lastError = null;
		bool remoteFailed = false;
		List<(string, Func<string, CancellationToken, Task<byte[]>>)> list = new List<(string, Func<string, CancellationToken, Task<byte[]>>)>();
		foreach (string d in LocalDirs.Where(Directory.Exists))
		{
			list.Add(("local", (string n, CancellationToken _) => ReadLocal(d, n)));
		}
		if (CacheDir != null)
		{
			list.Add(("cache", (string n, CancellationToken _) => ReadLocal(CacheDir, n)));
		}
		if ((object)RemoteBase != null)
		{
			list.Add(("remote", ReadRemote));
		}
		foreach (var (kind, read) in list)
		{
			List<StockIndexEntry> entries;
			try
			{
				byte[] array = await read("index.json", ct);
				if (array == null)
				{
					continue;
				}
				entries = StockIndex.Parse(array);
				goto IL_01e8;
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex2)
			{
				lastError = ex2.Message;
				if (kind == "remote")
				{
					remoteFailed = true;
				}
			}
			continue;
			IL_01e8:
			StockIndexEntry entry = StockIndex.Pick(entries, exeSha256, store);
			if (entry == null)
			{
				continue;
			}
			try
			{
				byte[] array2 = (await read(entry.File, ct)) ?? throw new FileNotFoundException(entry.File);
				if (entry.Sha256 != null && Convert.ToHexString(SHA256.HashData(array2)).ToLowerInvariant() != entry.Sha256)
				{
					throw new InvalidDataException("опись не сошлась с оглавлением");
				}
				StockManifest stockManifest = StockManifest.Parse(array2);
				if (!string.Equals(stockManifest.ExeEntry?.Sha256, exeSha256, StringComparison.OrdinalIgnoreCase))
				{
					throw new InvalidDataException("опись от другой сборки игры");
				}
				if (kind == "remote" && CacheDir != null)
				{
					try
					{
						Remember(entry, array2);
					}
					catch (Exception ex3)
					{
						lastError = ex3.Message;
					}
				}
				return new StockManifestLookup(StockManifestStatus.Matched, stockManifest, kind, null);
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex5)
			{
				lastError = ex5.Message;
			}
		}
		StockManifest stockManifest2 = BuildPartial(exeVersion, edition, store);
		if (stockManifest2 != null)
		{
			return new StockManifestLookup(StockManifestStatus.Partial, stockManifest2, "builtin", lastError);
		}
		return new StockManifestLookup(remoteFailed ? StockManifestStatus.Unavailable : StockManifestStatus.Missing, null, null, lastError);
	}

	public StockManifest? BuildPartial(string? exeVersion, string edition, string? store)
	{
		if (Registry == null || string.IsNullOrWhiteSpace(exeVersion))
		{
			return null;
		}
		VersionReference referenceForVersion = Registry.GetReferenceForVersion(exeVersion);
		if ((object)referenceForVersion == null)
		{
			return null;
		}
		return new StockManifest
		{
			Id = "builtin-" + Regex.Replace(exeVersion.ToLowerInvariant(), "[^a-z0-9.]", ""),
			Edition = edition,
			Store = (store ?? "Rockstar"),
			ExeVersion = exeVersion,
			Partial = true,
			Files = 
			{
				new StockFile
				{
					Path = "update/update.rpf",
					Size = referenceForVersion.UpdateRpfSize,
					Sha256 = referenceForVersion.UpdateRpfSha256.ToLowerInvariant()
				}
			}
		};
	}

	private static async Task<byte[]?> ReadLocal(string dir, string name)
	{
		string path = Path.Combine(dir, name);
		if (!File.Exists(path))
		{
			return null;
		}
		return await File.ReadAllBytesAsync(path);
	}

	private async Task<byte[]?> ReadRemote(string name, CancellationToken ct)
	{
		Uri uri = new Uri(RemoteBase, name);
		if (uri.Scheme != Uri.UriSchemeHttps && !uri.IsLoopback)
		{
			throw new InvalidOperationException("опись берётся только по HTTPS");
		}
		HttpClient httpClient = Http ?? SharedHttp.Value;
		using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		cts.CancelAfter(TimeSpan.FromSeconds(15.0));
		using HttpResponseMessage resp = await httpClient.GetAsync(uri, cts.Token);
		if (resp.StatusCode == HttpStatusCode.NotFound)
		{
			return null;
		}
		resp.EnsureSuccessStatusCode();
		byte[] array = await resp.Content.ReadAsByteArrayAsync(cts.Token);
		if (array.Length > 67108864)
		{
			throw new InvalidDataException("опись слишком большая");
		}
		return array;
	}

	private void Remember(StockIndexEntry entry, byte[] bytes)
	{
		Directory.CreateDirectory(CacheDir);
		AtomicFile.WriteAllBytes(Path.Combine(CacheDir, entry.File), bytes);
		string path = Path.Combine(CacheDir, "index.json");
		List<StockIndexEntry> list = new List<StockIndexEntry>();
		try
		{
			if (File.Exists(path))
			{
				list = StockIndex.Parse(File.ReadAllBytes(path));
			}
		}
		catch
		{
		}
		list.RemoveAll((StockIndexEntry e) => e.ExeSha256 == entry.ExeSha256);
		list.Add(entry);
		AtomicFile.WriteAllText(path, JsonSerializer.Serialize(new StockIndex
		{
			Manifests = list
		}, StockManifest.Json));
	}
}
