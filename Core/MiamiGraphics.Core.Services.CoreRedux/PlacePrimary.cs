using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.Arena;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class PlacePrimary
{
	public sealed record ArenaPacks(byte[]? Main, byte[]? Txds, byte[]? Facade, byte[]? Far, List<(string rel, byte[] bytes)> Patches, ArenaBuilder.Report Report);

	public const string WorldPlaceFiles = "world_place_files";

	public const string WorldArenaBuild = "world_arena_build";

	public const string MallBase = "mall_base";

	public const string MallWallOverlay = "mall_wall_overlay";

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	private static string? _keysOverride;

	private static readonly JsonSerializerOptions RecipeJson = new JsonSerializerOptions
	{
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	private static readonly Regex ImageId = new Regex("\"([0-9a-f]{64})\"", RegexOptions.Compiled);

	internal static TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(15.0);

	private static string WallFile => "miami_megamall_wall.ydr";

	public static ArenaBuilder.Report? PlaceFiles(string place, string baseDir, bool baseHasWall, bool mall, ArenaRecipe recipe, Func<string, byte[]?> image, string outDir, bool? ownTxds, bool modelScope, bool modelKeys)
	{
		if (!CorePrimary.On("world_place_files"))
		{
			return null;
		}
		WorldShadowRecord worldShadowRecord = new WorldShadowRecord
		{
			Op = "world.place_files",
			Name = place,
			Note = "основной путь ядра"
		};
		string text = TempDir("mg_place_files");
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				Unavailable("world_place_files", worldShadowRecord, mgCoreLoadResult);
				return null;
			}
			worldShadowRecord.CoreVersion = CoreReduxDll.BuildOf(core);
			using CancellationTokenSource cancellationTokenSource = new CancellationTokenSource(Timeout);
			string value = baseDir;
			if (mall && !baseHasWall)
			{
				value = Path.Combine(text, "base");
				MgCoreResult result = core.RunAsync("place.mall_base", new Dictionary<string, object>
				{
					["core"] = baseDir,
					["out"] = value,
					["overwrite"] = true
				}, null, cancellationTokenSource.Token).GetAwaiter().GetResult();
				if (!result.Ok)
				{
					Refused("world_place_files", worldShadowRecord, result, "place.mall_base", stopwatch);
					return null;
				}
			}
			string text2 = JsonSerializer.Serialize(recipe, RecipeJson);
			string text3 = Path.Combine(text, "recipe.json");
			File.WriteAllText(text3, text2);
			string text4 = Path.Combine(text, "img");
			Directory.CreateDirectory(text4);
			foreach (string item in (from m in ImageId.Matches(text2)
				select m.Groups[1].Value).Distinct())
			{
				byte[] array = image(item);
				if (array != null)
				{
					File.WriteAllBytes(Path.Combine(text4, item), array);
				}
			}
			string text5 = Path.Combine(text, "out");
			Dictionary<string, object> dictionary = new Dictionary<string, object>
			{
				["base"] = value,
				["out_dir"] = text5,
				["recipe"] = text3,
				["images"] = text4,
				["model_scope"] = modelScope,
				["model_keys"] = modelKeys
			};
			if (ownTxds.HasValue)
			{
				bool valueOrDefault = ownTxds == true;
				dictionary["own_txds"] = valueOrDefault;
			}
			string text6 = KeysDir();
			if (text6 != null)
			{
				dictionary["keys"] = text6;
			}
			MgCoreResult result2 = core.RunAsync("world.place_files", dictionary, null, cancellationTokenSource.Token).GetAwaiter().GetResult();
			worldShadowRecord.CoreMs = stopwatch.ElapsedMilliseconds;
			if (!result2.Ok)
			{
				Refused("world_place_files", worldShadowRecord, result2, "world.place_files", stopwatch);
				return null;
			}
			JsonElement result3 = result2.Result;
			ArenaBuilder.Report report = ReportOf(result3);
			Directory.CreateDirectory(outDir);
			foreach (string file in report.Files)
			{
				string path = Path.Combine(text5, file);
				if (file.Contains('/') || file.Contains('\\') || !File.Exists(path))
				{
					Bad("world_place_files", worldShadowRecord, "world.place_files", "place.primary_missing_file", file, stopwatch);
					return null;
				}
			}
			foreach (string file2 in report.Files)
			{
				File.Copy(Path.Combine(text5, file2), Path.Combine(outDir, file2), overwrite: true);
			}
			worldShadowRecord.Result = "primary";
			worldShadowRecord.Core = $"files={report.Files.Count} warnings={report.Warnings.Count} pack_ityps={report.PackItyps.Count} by_content={Count(result3, "by_content")} structural={Count(result3, "structural")}" + ((mall && !baseHasWall) ? " основа: place.mall_base" : "");
			Write(worldShadowRecord);
			CorePrimary.Log("world_place_files", "world.place_files", "core", null, stopwatch.ElapsedMilliseconds);
			return report;
		}
		catch (Exception e)
		{
			Error("world_place_files", worldShadowRecord, "world.place_files", e, stopwatch);
			return null;
		}
		finally
		{
			TryDelete(text);
		}
	}

	public static string ArenaBuilderTag(bool hasRejected)
	{
		if (hasRejected || !CorePrimary.On("world_arena_build"))
		{
			return "csharp";
		}
		return "core:" + (CoreReduxDll.ExpectedSha256 ?? CoreReduxDll.StampCommit ?? "unstamped");
	}

	public static ArenaPacks? ArenaBuild(string place, string dlcRpf, ArenaRecipe recipe, string imagesDir, bool outside)
	{
		if (!CorePrimary.On("world_arena_build"))
		{
			return null;
		}
		WorldShadowRecord worldShadowRecord = new WorldShadowRecord
		{
			Op = "world.arena_build",
			Name = place,
			Note = "основной путь ядра"
		};
		string text = TempDir("mg_arena_build");
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				Unavailable("world_arena_build", worldShadowRecord, mgCoreLoadResult);
				return null;
			}
			worldShadowRecord.CoreVersion = CoreReduxDll.BuildOf(core);
			string text2 = KeysDir();
			if (text2 == null)
			{
				Bad("world_arena_build", worldShadowRecord, "world.arena_build", "place.primary_no_keys", null, stopwatch);
				return null;
			}
			string text3 = Path.Combine(text, "recipe.json");
			File.WriteAllText(text3, JsonSerializer.Serialize(recipe, RecipeJson));
			string text4 = Path.Combine(text, "out");
			using CancellationTokenSource cancellationTokenSource = new CancellationTokenSource(Timeout);
			MgCoreResult result = core.RunAsync("world.arena_build", new Dictionary<string, object>
			{
				["base"] = dlcRpf,
				["out_dir"] = text4,
				["recipe"] = text3,
				["keys"] = text2,
				["images"] = imagesDir,
				["outside"] = outside
			}, null, cancellationTokenSource.Token).GetAwaiter().GetResult();
			worldShadowRecord.CoreMs = stopwatch.ElapsedMilliseconds;
			if (!result.Ok && result.Error?.Key == "arena.recipe_no_changes")
			{
				worldShadowRecord.Result = "primary";
				worldShadowRecord.Key = "arena.recipe_no_changes";
				Write(worldShadowRecord);
				CorePrimary.Log("world_arena_build", "world.arena_build", "core", null, stopwatch.ElapsedMilliseconds);
				throw new InvalidOperationException(Loc.T("error.arena.recipeNoChanges"));
			}
			if (!result.Ok)
			{
				Refused("world_arena_build", worldShadowRecord, result, "world.arena_build", stopwatch);
				return null;
			}
			JsonElement result2 = result.Result;
			ArenaBuilder.Report report = ReportOf(result2);
			string text5 = WorldCoreShadow.Str(result2, "place") ?? "";
			string text6 = "miami_" + text5 + "_own.ytyp";
			if (report.PackItyps.Count == 0 && report.Files.Contains(text6, StringComparer.OrdinalIgnoreCase))
			{
				report.PackItyps.Add(text6);
			}
			byte[] main = null;
			byte[] txds = null;
			byte[] facade = null;
			byte[] far = null;
			List<(int, string, byte[])> list = new List<(int, string, byte[])>();
			JsonElement? jsonElement = WorldCoreShadow.Prop(result2, "archives");
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
				if (valueOrDefault.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement item in valueOrDefault.EnumerateArray())
					{
						string text7 = WorldCoreShadow.Str(item, "file") ?? "";
						string path = Path.Combine(text4, text7);
						if (text7.Contains('/') || text7.Contains('\\') || !File.Exists(path))
						{
							Bad("world_arena_build", worldShadowRecord, "world.arena_build", "place.primary_missing_file", text7, stopwatch);
							return null;
						}
						byte[] array = File.ReadAllBytes(path);
						switch (text7.ToLowerInvariant())
						{
						case "main.rpf":
							main = array;
							continue;
						case "txds.rpf":
							txds = array;
							continue;
						case "facade.rpf":
							facade = array;
							continue;
						case "far.rpf":
							far = array;
							continue;
						}
						string text8 = text7.ToLowerInvariant();
						if (text8.StartsWith("patch") && text8.EndsWith(".rpf"))
						{
							string text9 = text8;
							if (int.TryParse(text9.Substring(5, text9.Length - 4 - 5), out var result3))
							{
								string text10 = WorldCoreShadow.Str(item, "rel");
								if (text10 != null && text10.Length > 0)
								{
									list.Add((result3, text10, array));
									continue;
								}
							}
						}
						Bad("world_arena_build", worldShadowRecord, "world.arena_build", "place.primary_bad_answer", text7, stopwatch);
						return null;
					}
					JsonElement? jsonElement2 = WorldCoreShadow.Prop(result2, "times");
					string timing;
					if (jsonElement2.HasValue)
					{
						JsonElement valueOrDefault2 = jsonElement2.GetValueOrDefault();
						timing = $"ядро world.arena_build: чтение {WorldCoreShadow.Long(valueOrDefault2, "read")} мс, сборка {WorldCoreShadow.Long(valueOrDefault2, "build")} мс, запись {WorldCoreShadow.Long(valueOrDefault2, "write")} мс";
					}
					else
					{
						timing = $"ядро world.arena_build: {stopwatch.ElapsedMilliseconds} мс";
					}
					report.Timing = timing;
					worldShadowRecord.Result = "primary";
					worldShadowRecord.Core = $"archives={valueOrDefault.GetArrayLength()} files={report.Files.Count} warnings={report.Warnings.Count} pack_ityps={report.PackItyps.Count} structural={Count(result2, "structural")}";
					Write(worldShadowRecord);
					CorePrimary.Log("world_arena_build", "world.arena_build", "core", null, stopwatch.ElapsedMilliseconds);
					return new ArenaPacks(main, txds, facade, far, list.OrderBy(((int i, string rel, byte[] bytes) p) => p.i).Select(((int i, string rel, byte[] bytes) p) => (rel: p.rel, bytes: p.bytes)).ToList(), report);
				}
			}
			Bad("world_arena_build", worldShadowRecord, "world.arena_build", "place.primary_bad_answer", "archives", stopwatch);
			return null;
		}
		catch (InvalidOperationException) when (worldShadowRecord.Key == "arena.recipe_no_changes")
		{
			throw;
		}
		catch (Exception e)
		{
			Error("world_arena_build", worldShadowRecord, "world.arena_build", e, stopwatch);
			return null;
		}
		finally
		{
			TryDelete(text);
		}
	}

	public static string? MallBaseDir(string coreDir)
	{
		if (!CorePrimary.On("mall_base"))
		{
			return null;
		}
		WorldShadowRecord worldShadowRecord = new WorldShadowRecord
		{
			Op = "place.mall_base",
			Name = "megamall",
			Note = "основной путь ядра"
		};
		string text = TempDir("mg_mall_base");
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				TryDelete(text);
				Unavailable("mall_base", worldShadowRecord, mgCoreLoadResult);
				return null;
			}
			worldShadowRecord.CoreVersion = CoreReduxDll.BuildOf(core);
			string text2 = Path.Combine(text, "base");
			using CancellationTokenSource cancellationTokenSource = new CancellationTokenSource(Timeout);
			MgCoreResult result = core.RunAsync("place.mall_base", new Dictionary<string, object>
			{
				["core"] = coreDir,
				["out"] = text2,
				["overwrite"] = true
			}, null, cancellationTokenSource.Token).GetAwaiter().GetResult();
			worldShadowRecord.CoreMs = stopwatch.ElapsedMilliseconds;
			if (!result.Ok)
			{
				TryDelete(text);
				Refused("mall_base", worldShadowRecord, result, "place.mall_base", stopwatch);
				return null;
			}
			if (!File.Exists(Path.Combine(text2, WallFile)))
			{
				TryDelete(text);
				Bad("mall_base", worldShadowRecord, "place.mall_base", "place.primary_missing_file", WallFile, stopwatch);
				return null;
			}
			worldShadowRecord.Result = "primary";
			worldShadowRecord.Core = $"files={WorldCoreShadow.Long(result.Result, "files")}";
			Write(worldShadowRecord);
			CorePrimary.Log("mall_base", "place.mall_base", "core", null, stopwatch.ElapsedMilliseconds);
			return text2;
		}
		catch (Exception e)
		{
			TryDelete(text);
			Error("mall_base", worldShadowRecord, "place.mall_base", e, stopwatch);
			return null;
		}
	}

	public static Dictionary<string, byte[]>? WallOverlay()
	{
		if (!CorePrimary.On("mall_wall_overlay"))
		{
			return null;
		}
		WorldShadowRecord worldShadowRecord = new WorldShadowRecord
		{
			Op = "world.mall_wall_overlay",
			Name = "megamall",
			Note = "основной путь ядра"
		};
		string text = TempDir("mg_mall_wall");
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				Unavailable("mall_wall_overlay", worldShadowRecord, mgCoreLoadResult);
				return null;
			}
			worldShadowRecord.CoreVersion = CoreReduxDll.BuildOf(core);
			using CancellationTokenSource cancellationTokenSource = new CancellationTokenSource(Timeout);
			MgCoreResult result = core.RunAsync("world.mall_wall_overlay", new Dictionary<string, object> { ["out_dir"] = text }, null, cancellationTokenSource.Token).GetAwaiter().GetResult();
			worldShadowRecord.CoreMs = stopwatch.ElapsedMilliseconds;
			if (!result.Ok)
			{
				Refused("mall_wall_overlay", worldShadowRecord, result, "world.mall_wall_overlay", stopwatch);
				return null;
			}
			Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
			JsonElement? jsonElement = WorldCoreShadow.Prop(result.Result, "files");
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
				if (valueOrDefault.ValueKind == JsonValueKind.Array)
				{
					foreach (string item in from x in valueOrDefault.EnumerateArray()
						select x.GetString() ?? "")
					{
						string path = Path.Combine(text, item);
						if (item.Length == 0 || item.Contains('/') || item.Contains('\\') || !File.Exists(path))
						{
							Bad("mall_wall_overlay", worldShadowRecord, "world.mall_wall_overlay", "place.primary_missing_file", item, stopwatch);
							return null;
						}
						dictionary[item] = File.ReadAllBytes(path);
					}
				}
			}
			if (!dictionary.TryGetValue(WallFile, out var value) || Sha(value) != (WorldCoreShadow.Str(result.Result, "sha256") ?? "").ToLowerInvariant())
			{
				Bad("mall_wall_overlay", worldShadowRecord, "world.mall_wall_overlay", "place.primary_bad_answer", WallFile, stopwatch);
				return null;
			}
			worldShadowRecord.Result = "primary";
			worldShadowRecord.Core = $"{value.Length} Б, sha {Sha(value).Substring(0, 12)}";
			Write(worldShadowRecord);
			CorePrimary.Log("mall_wall_overlay", "world.mall_wall_overlay", "core", null, stopwatch.ElapsedMilliseconds);
			return dictionary;
		}
		catch (Exception e)
		{
			Error("mall_wall_overlay", worldShadowRecord, "world.mall_wall_overlay", e, stopwatch);
			return null;
		}
		finally
		{
			TryDelete(text);
		}
	}

	internal static ArenaBuilder.Report ReportOf(JsonElement res)
	{
		ArenaBuilder.Report report = new ArenaBuilder.Report();
		JsonElement? jsonElement = WorldCoreShadow.Prop(res, "files");
		if (jsonElement.HasValue)
		{
			JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
			if (valueOrDefault.ValueKind == JsonValueKind.Array)
			{
				report.Files.AddRange(from x in valueOrDefault.EnumerateArray()
					select x.GetString() ?? "");
			}
		}
		jsonElement = WorldCoreShadow.Prop(res, "warnings");
		if (jsonElement.HasValue)
		{
			JsonElement valueOrDefault2 = jsonElement.GetValueOrDefault();
			if (valueOrDefault2.ValueKind == JsonValueKind.Array)
			{
				report.Warnings.AddRange(from x in valueOrDefault2.EnumerateArray()
					select x.GetString() ?? "");
			}
		}
		jsonElement = WorldCoreShadow.Prop(res, "pack_ityps");
		if (jsonElement.HasValue)
		{
			JsonElement valueOrDefault3 = jsonElement.GetValueOrDefault();
			if (valueOrDefault3.ValueKind == JsonValueKind.Array)
			{
				report.PackItyps.AddRange(from x in valueOrDefault3.EnumerateArray()
					select x.GetString() ?? "");
			}
		}
		jsonElement = WorldCoreShadow.Prop(res, "counts");
		if (jsonElement.HasValue)
		{
			JsonElement valueOrDefault4 = jsonElement.GetValueOrDefault();
			if (valueOrDefault4.ValueKind == JsonValueKind.Object)
			{
				foreach (JsonProperty item in valueOrDefault4.EnumerateObject())
				{
					PropertyInfo property = typeof(ArenaBuilder.Report).GetProperty(item.Name, BindingFlags.IgnoreCase | BindingFlags.Instance | BindingFlags.Public);
					if ((object)property != null)
					{
						Type propertyType = property.PropertyType;
						if (property.CanWrite && propertyType == typeof(int) && item.Value.TryGetInt32(out var value))
						{
							property.SetValue(report, value);
						}
					}
				}
			}
		}
		return report;
	}

	private static long Count(JsonElement res, string name)
	{
		JsonElement? jsonElement = WorldCoreShadow.Prop(res, name);
		int num;
		if (jsonElement.HasValue)
		{
			JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
			if (valueOrDefault.ValueKind == JsonValueKind.Array)
			{
				num = valueOrDefault.GetArrayLength();
				goto IL_002d;
			}
		}
		num = 0;
		goto IL_002d;
		IL_002d:
		return num;
	}

	private static void Unavailable(string area, WorldShadowRecord rec, MgCoreLoadResult load)
	{
		rec.Result = "core_unavailable";
		rec.Key = CoreReduxDll.ReasonKey(load.Reason);
		rec.Detail = "путь C#";
		Write(rec);
		CorePrimary.Log(area, rec.Op, "unavailable", rec.Key, 0L, null, load.Message);
	}

	private static void Refused(string area, WorldShadowRecord rec, MgCoreResult r, string step, Stopwatch sw)
	{
		rec.Result = "core_refused";
		rec.Key = r.Error?.Key ?? $"core.code_{r.Code}";
		rec.Detail = step + ": путь C#";
		rec.CoreMs = sw.ElapsedMilliseconds;
		Write(rec);
		CorePrimary.Log(area, rec.Op, "refused", rec.Key, sw.ElapsedMilliseconds, null, r.Error?.Message);
	}

	private static void Bad(string area, WorldShadowRecord rec, string op, string key, string? what, Stopwatch sw)
	{
		rec.Result = "core_refused";
		rec.Key = key;
		rec.Detail = ((what == null) ? "" : (what + "; ")) + "путь C#";
		rec.CoreMs = sw.ElapsedMilliseconds;
		Write(rec);
		CorePrimary.Log(area, op, "refused", key, sw.ElapsedMilliseconds, null, what);
	}

	private static void Error(string area, WorldShadowRecord rec, string op, Exception e, Stopwatch sw)
	{
		bool flag = e is OperationCanceledException;
		rec.Result = (flag ? "timeout" : "error");
		rec.Key = (flag ? "place.primary_timeout" : "place.primary_exception");
		rec.Detail = e.GetType().Name + ": " + e.Message + "; путь C#";
		rec.CoreMs = sw.ElapsedMilliseconds;
		Write(rec);
		CorePrimary.Log(area, op, "error", rec.Key, sw.ElapsedMilliseconds, null, e.GetType().Name + ": " + e.Message);
	}

	private static string TempDir(string prefix)
	{
		string text = Path.Combine(Path.GetTempPath(), prefix, Guid.NewGuid().ToString("N").Substring(0, 12));
		Directory.CreateDirectory(text);
		return text;
	}

	public static void TryDelete(string? dir)
	{
		if (dir == null)
		{
			return;
		}
		try
		{
			string path = ((Path.GetFileName(dir) == "base") ? Path.GetDirectoryName(dir) : dir);
			if (Directory.Exists(path))
			{
				Directory.Delete(path, recursive: true);
			}
		}
		catch
		{
		}
	}

	private static string Sha(byte[] b)
	{
		return Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
	}

	private static string? KeysDir()
	{
		return _keysOverride ?? WorldCoreShadow.KeysDir();
	}

	private static void Write(WorldShadowRecord rec)
	{
		try
		{
			CoreShadowJournal.World.Write(rec.ToLogLine(), rec.ToJson());
		}
		catch
		{
		}
	}

	internal static void ResetForTests(Func<MgCoreLoadResult>? load = null, string? keys = null)
	{
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		_keysOverride = keys;
		Timeout = TimeSpan.FromMinutes(15.0);
	}
}
