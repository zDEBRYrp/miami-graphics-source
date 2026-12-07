using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Services.Arena;
using MiamiGraphics.Core.System;
using MiamiGraphics.Shell.Services;

namespace MiamiGraphics.Shell.Admin;

public sealed class ArenaStage
{
	public const string Prefix = "environment/arena/redux/v1/";

	private const string PublicBase = "https://miamigraphicsstorage.uk/environment/arena/redux/v1/";

	private static readonly HttpClient Http = CreateHttp();

	private static readonly SemaphoreSlim IndexLock = new SemaphoreSlim(1, 1);

	private readonly IRemoteStorage _storage;

	public Func<Task>? EnsureBase { get; set; }

	private static string BaseDir => AppDataRoot.Dir("arena", "base", "v1");

	public ArenaStage(IRemoteStorage storage)
	{
		_storage = storage;
	}

	public async Task<List<PacksStageEntry>> RunAsync(string reduxId, IReadOnlyList<(VersionSpec Spec, Guid VersionId)> versions, bool replaceAll, CancellationToken ct)
	{
		List<PacksStageEntry> entries = new List<PacksStageEntry>();
		string dlc = Path.Combine(BaseDir, "dlc.rpf");
		foreach (var version in versions)
		{
			var (spec, versionId) = version;
			ct.ThrowIfCancellationRequested();
			List<string> paths = ArenaPaths(spec.TempWorkDir);
			if (paths.Count == 0)
			{
				continue;
			}
			PacksStageEntry e = new PacksStageEntry
			{
				Slot = spec.Slot,
				VersionId = versionId,
				Label = spec.Label
			};
			string outDir = Path.Combine(Path.GetTempPath(), "mg_arena_pack_" + Guid.NewGuid().ToString("N"));
			try
			{
				if ((!File.Exists(dlc) || !File.Exists(Path.Combine(BaseDir, "scene.json"))) && EnsureBase != null)
				{
					await EnsureBase();
				}
				if (!File.Exists(dlc) || !File.Exists(Path.Combine(BaseDir, "scene.json")))
				{
					throw new InvalidOperationException("нет основы конструктора арены (открой конструктор арены в Мастерской)");
				}
				ArenaReduxPack.Result res = await Task.Run(() =>
				{
					ArenaBase plain = ArenaBase.Open(dlc);
					Dictionary<string, byte[]> overlay = ArenaReduxPack.ArenaOnly(Overlay(spec.TempWorkDir, paths), plain);
					return ArenaReduxPack.Build(ArenaBase.Open(dlc, overlay), BaseDir, outDir);
				}, ct);
				foreach (string item in Directory.EnumerateFiles(outDir, "*", SearchOption.AllDirectories))
				{
					string text = Path.GetRelativePath(outDir, item).Replace('\\', '/');
					await _storage.UploadAsync(item, "environment/arena/redux/v1/packs/" + res.Hash + "/" + text, null, ct);
				}
				e.Packs = new string[1] { res.Hash };
				e.Notes = $"файлов {res.Files} (geo {res.ChangedGeo}, tex {res.ChangedTex}), {(double)res.Bytes / 1048576.0:F1} МБ" + ((res.Warnings.Count > 0) ? (" | проверь облёт: " + string.Join(" | ", res.Warnings)) : "");
			}
			catch (Exception ex) when (!(ex is OperationCanceledException))
			{
				e.Error = ex.Message;
			}
			finally
			{
				try
				{
					if (Directory.Exists(outDir))
					{
						Directory.Delete(outDir, recursive: true);
					}
				}
				catch
				{
				}
			}
			entries.Add(e);
		}
		List<PacksStageEntry> ok = entries.Where((PacksStageEntry x) =>
		{
			string[] packs = x.Packs;
			return packs != null && packs.Length > 0;
		}).ToList();
		if ((ok.Count > 0) | replaceAll)
		{
			await PatchIndexAsync((JsonArray arr) =>
			{
				int count = arr.Count;
				for (int num = arr.Count - 1; num >= 0; num--)
				{
					JsonNode n = arr[num];
					if (!((string?)n["redux"] != reduxId) && (replaceAll || ok.Any((PacksStageEntry packsStageEntry) => packsStageEntry.Slot == (int?)n["slot"])))
					{
						arr.RemoveAt(num);
					}
				}
				foreach (PacksStageEntry x in ok)
				{
					JsonObject jsonObject = new JsonObject
					{
						["redux"] = reduxId,
						["version"] = x.VersionId.ToString(),
						["slot"] = x.Slot,
						["pack"] = x.Packs[0]
					};
					if (arr.Any((JsonNode jsonNode) => (string?)jsonNode["pack"] == x.Packs[0] && jsonNode["thumb"] != null))
					{
						jsonObject["thumb"] = 1;
					}
					else
					{
						x.ThumbTodo.Add(x.Packs[0]);
					}
					arr.Add(jsonObject);
				}
				return ok.Count > 0 || arr.Count != count;
			}, ct);
		}
		return entries;
	}

	public async Task UploadThumbAsync(string pack, byte[] webp, CancellationToken ct)
	{
		if (pack.Length == 0 || pack.Any((char c) => !char.IsLetterOrDigit(c)))
		{
			throw new ArgumentException("bad pack");
		}
		string tmp = Path.Combine(Path.GetTempPath(), "mg_arena_thumb_" + Guid.NewGuid().ToString("N") + ".webp");
		await File.WriteAllBytesAsync(tmp, webp, ct);
		try
		{
			await _storage.UploadAsync(tmp, "environment/arena/redux/v1/thumbs/" + pack + ".webp", null, ct);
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
		await PatchIndexAsync((JsonArray arr) =>
		{
			bool result = false;
			foreach (JsonNode item in arr)
			{
				if ((string?)item["pack"] == pack && item["thumb"] == null)
				{
					item["thumb"] = 1;
					result = true;
				}
			}
			return result;
		}, ct);
	}

	private static List<string> ArenaPaths(string workDir)
	{
		try
		{
			string path = Path.Combine(workDir, "ships.json");
			if (!File.Exists(path))
			{
				return new List<string>();
			}
			JsonArray obj = JsonNode.Parse(File.ReadAllText(path))?["arena_majestic"] as JsonArray;
			return ((obj != null) ? (from x in obj
				select (string?)x into x
				where !string.IsNullOrEmpty(x)
				select (x)).ToList() : null) ?? new List<string>();
		}
		catch
		{
			return new List<string>();
		}
	}

	private static Dictionary<string, byte[]> Overlay(string workDir, List<string> paths)
	{
		string path = Path.Combine(workDir, "patch_files");
		List<(string, byte[])> list = new List<(string, byte[])>();
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (string path3 in paths)
		{
			string path2 = Path.Combine(path, path3.Replace('/', Path.DirectorySeparatorChar));
			if (File.Exists(path2))
			{
				string fileName = Path.GetFileName(path2);
				list.Add((fileName, ModPackSanitizer.Sanitize(File.ReadAllBytes(path2), fileName, out List<string> _)));
			}
			else
			{
				if (!Directory.Exists(path2))
				{
					continue;
				}
				foreach (string item in Directory.EnumerateFiles(path2, "*", SearchOption.AllDirectories))
				{
					dictionary[Path.GetFileName(item)] = File.ReadAllBytes(item);
				}
			}
		}
		Dictionary<string, byte[]> dictionary2 = ArenaReduxPack.CollectOverlay(list);
		foreach (KeyValuePair<string, byte[]> item2 in dictionary)
		{
			dictionary2[item2.Key] = item2.Value;
		}
		return dictionary2;
	}

	private async Task PatchIndexAsync(Func<JsonArray, bool> patch, CancellationToken ct)
	{
		await IndexLock.WaitAsync(ct);
		try
		{
			using (await AdminFileLock.AcquireAsync("arena-redux-index", ct))
			{
				JsonObject jsonObject;
				using (HttpResponseMessage resp = await Http.GetAsync("https://miamigraphicsstorage.uk/environment/arena/redux/v1/index.json?r=" + Guid.NewGuid().ToString("N"), ct))
				{
					if (resp.StatusCode == HttpStatusCode.NotFound)
					{
						jsonObject = new JsonObject
						{
							["v"] = 1,
							["entries"] = new JsonArray()
						};
					}
					else
					{
						resp.EnsureSuccessStatusCode();
						jsonObject = JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct)).AsObject();
					}
				}
				JsonArray jsonArray = (JsonArray)(jsonObject["entries"] = (jsonObject["entries"] as JsonArray) ?? new JsonArray());
				if (!patch(jsonArray))
				{
					return;
				}
				JsonNode[] items = (from n in jsonArray.OrderBy((JsonNode n) => (string?)n["redux"], StringComparer.Ordinal).ThenBy((JsonNode n) => ((int?)n["slot"]).GetValueOrDefault())
					select n.DeepClone()).ToArray();
				jsonObject["entries"] = new JsonArray(items);
				jsonObject["generated"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
				string tmp = Path.Combine(Path.GetTempPath(), "mg_arena_index_" + Guid.NewGuid().ToString("N") + ".json");
				await File.WriteAllTextAsync(tmp, jsonObject.ToJsonString(new JsonSerializerOptions
				{
					Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
				}), ct);
				try
				{
					await _storage.UploadAsync(tmp, "environment/arena/redux/v1/index.json", null, ct);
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
}
