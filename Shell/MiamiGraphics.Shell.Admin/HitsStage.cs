using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Services;
using MiamiGraphics.Core.Services.Fx;
using MiamiGraphics.Shell.Services;

namespace MiamiGraphics.Shell.Admin;

public sealed class HitsStage
{
	public const string Prefix = "environment/hitfx/v1/";

	private const string PublicBase = "https://miamigraphicsstorage.uk/environment/hitfx/v1/";

	private static readonly HttpClient Http = CreateHttp();

	private static readonly SemaphoreSlim IndexLock = new SemaphoreSlim(1, 1);

	private readonly IRemoteStorage _storage;

	private readonly IAdminConfigService _config;

	public HitsStage(IRemoteStorage storage, IAdminConfigService config)
	{
		_storage = storage;
		_config = config;
	}

	public async Task<List<PacksStageEntry>> RunAsync(string reduxId, IReadOnlyList<(VersionSpec Spec, Guid VersionId)> versions, bool replaceAll, CancellationToken ct)
	{
		Func<string, byte[]?> vanilla = await VanillaReaderAsync();
		List<PacksStageEntry> entries = new List<PacksStageEntry>();
		List<(PacksStageEntry E, FxHitsLook? Look)> rows = new List<(PacksStageEntry, FxHitsLook)>();
		HashSet<string> uploaded = new HashSet<string>(StringComparer.Ordinal);
		foreach (var version in versions)
		{
			var (spec, versionId) = version;
			ct.ThrowIfCancellationRequested();
			PacksStageEntry e = new PacksStageEntry
			{
				Slot = spec.Slot,
				VersionId = versionId,
				Label = spec.Label
			};
			try
			{
				FxHitsLook look = await Task.Run(() => FxHitsLook.FromWorkDir(spec.TempWorkDir, vanilla), ct);
				if (look.Vanilla)
				{
					e.Notes = "метки как у ванили";
					rows.Add((e, null));
				}
				else
				{
					if (uploaded.Add(look.TextureId))
					{
						await UploadBytesAsync(FxHitsTexture.PreviewPng(look.Dds), "environment/hitfx/v1/tex/" + look.TextureId + ".png", ct);
					}
					e.Packs = new string[1] { look.Sig() };
					e.Notes = $"вид {look.Sig()}, ключи {(look.OwnKeys ? "свои" : "ванильные")}, картинка {(look.OwnTexture ? ("своя " + look.TextureId) : "ванильная")}" + (look.Off ? ", меток не видно" : "");
					rows.Add((e, look));
				}
			}
			catch (Exception ex) when (!(ex is OperationCanceledException))
			{
				e.Error = ex.Message;
			}
			entries.Add(e);
		}
		HashSet<int> slots = versions.Select(((VersionSpec Spec, Guid VersionId) v) => v.Spec.Slot).ToHashSet();
		await PatchIndexAsync((JsonObject root) =>
		{
			JsonArray jsonArray = root["items"].AsArray();
			for (int num = jsonArray.Count - 1; num >= 0; num--)
			{
				JsonNode jsonNode = jsonArray[num];
				if (!((string?)jsonNode?["id"] != reduxId))
				{
					if (!replaceAll)
					{
						int? num2 = (int?)jsonNode["slot"];
						if (!num2.HasValue)
						{
							continue;
						}
						int valueOrDefault = num2.GetValueOrDefault();
						if (!slots.Contains(valueOrDefault))
						{
							continue;
						}
					}
					jsonArray.RemoveAt(num);
				}
			}
			if (replaceAll)
			{
				root["replaced"][reduxId] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
			}
			JsonObject jsonObject = root["looks"].AsObject();
			foreach (var item3 in rows)
			{
				PacksStageEntry item = item3.E;
				FxHitsLook item2 = item3.Look;
				string text = item2?.Sig();
				if (item2 != null && !jsonObject.ContainsKey(text))
				{
					JsonObject jsonObject2 = new JsonObject();
					foreach (var (propertyName, num4) in item2.Keys)
					{
						jsonObject2[propertyName] = num4;
					}
					jsonObject[text] = new JsonObject
					{
						["keys"] = jsonObject2,
						["tex"] = item2.TextureId
					};
					if (item2.Off)
					{
						jsonObject[text]["off"] = true;
					}
				}
				jsonArray.Add(new JsonObject
				{
					["id"] = reduxId,
					["slot"] = item.Slot,
					["version"] = item.VersionId.ToString(),
					["label"] = (string.IsNullOrWhiteSpace(item.Label) ? null : item.Label),
					["look"] = text,
					["ownKeys"] = item2?.OwnKeys ?? false,
					["ownTex"] = item2?.OwnTexture ?? false
				});
			}
			return true;
		}, ct);
		return entries;
	}

	private static async Task<JsonObject> GetIndexAsync(CancellationToken ct)
	{
		using HttpResponseMessage resp = await Http.GetAsync("https://miamigraphicsstorage.uk/environment/hitfx/v1/index.json?r=" + Guid.NewGuid().ToString("N"), ct);
		JsonObject jsonObject;
		if (resp.StatusCode == HttpStatusCode.NotFound)
		{
			jsonObject = new JsonObject { ["v"] = 1 };
		}
		else
		{
			resp.EnsureSuccessStatusCode();
			jsonObject = (JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct)) as JsonObject) ?? throw new InvalidDataException("environment/hitfx/v1/index.json: не объект");
			if ((int?)jsonObject["v"] != 1)
			{
				throw new InvalidDataException("environment/hitfx/v1/index.json: не v1");
			}
		}
		if (!(jsonObject["items"] is JsonArray))
		{
			jsonObject["items"] = new JsonArray();
		}
		if (!(jsonObject["looks"] is JsonObject))
		{
			jsonObject["looks"] = new JsonObject();
		}
		if (!(jsonObject["replaced"] is JsonObject))
		{
			jsonObject["replaced"] = new JsonObject();
		}
		return jsonObject;
	}

	private async Task PatchIndexAsync(Func<JsonObject, bool> patch, CancellationToken ct)
	{
		await IndexLock.WaitAsync(ct);
		try
		{
			using (await AdminFileLock.AcquireAsync("hitfx-index", ct))
			{
				JsonObject jsonObject = await GetIndexAsync(ct);
				if (!patch(jsonObject))
				{
					return;
				}
				HashSet<string> used = (from n in jsonObject["items"].AsArray()
					select (string?)n?["look"] into s
					where s != null
					select s).ToHashSet(StringComparer.Ordinal);
				JsonObject jsonObject2 = jsonObject["looks"].AsObject();
				foreach (string item in (from kv in jsonObject2
					select kv.Key into k
					where !used.Contains(k)
					select k).ToList())
				{
					jsonObject2.Remove(item);
				}
				JsonNode[] items = (from n in jsonObject["items"].AsArray().OrderBy((JsonNode n) => (string?)n["id"], StringComparer.Ordinal).ThenBy((JsonNode n) => ((int?)n["slot"]).GetValueOrDefault())
					select n.DeepClone()).ToArray();
				jsonObject["items"] = new JsonArray(items);
				jsonObject["generated"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
				byte[] bytes = Encoding.UTF8.GetBytes(jsonObject.ToJsonString(new JsonSerializerOptions
				{
					Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
				}));
				await UploadBytesAsync(bytes, "environment/hitfx/v1/index.json", ct);
			}
		}
		finally
		{
			IndexLock.Release();
		}
	}

	private static HttpClient CreateHttp()
	{
		HttpClient httpClient = new HttpClient();
		httpClient.Timeout = TimeSpan.FromSeconds(60.0);
		httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) MiamiGraphics-Admin");
		return httpClient;
	}

	private async Task UploadBytesAsync(byte[] data, string key, CancellationToken ct)
	{
		string tmp = Path.Combine(Path.GetTempPath(), "mg_hits_" + Guid.NewGuid().ToString("N") + Path.GetExtension(key));
		await File.WriteAllBytesAsync(tmp, data, ct);
		try
		{
			await _storage.UploadAsync(tmp, key, null, ct);
		}
		finally
		{
			try
			{
				File.Delete(tmp);
			}
			catch
			{
			}
		}
	}

	private async Task<Func<string, byte[]?>> VanillaReaderAsync()
	{
		AdminConfig cfg = await _config.GetAsync();
		ConcurrentDictionary<string, byte[]?> cache = new ConcurrentDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		return (string rel) => cache.GetOrAdd(rel, (string r) =>
		{
			byte[] array = null;
			if (!string.IsNullOrWhiteSpace(cfg.CleanUpdateRpfPath) && File.Exists(cfg.CleanUpdateRpfPath))
			{
				array = PatchCustomizationSupport.GetBytesFromArchiveExactPath(cfg.CleanUpdateRpfPath, r);
			}
			return array ?? PatchCustomizationSupport.GetVanillaBytesForExactPath(null, r);
		});
	}
}
