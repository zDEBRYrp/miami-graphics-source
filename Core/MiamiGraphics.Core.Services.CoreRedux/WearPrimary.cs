using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.Armor;
using MiamiGraphics.Core.Services.Clothing;
using MiamiGraphics.Core.Services.GunSounds;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class WearPrimary
{
	public const string ArmorBuildFlag = "armor_build";

	public const string ArmorWorksFlag = "armor_works";

	public const string ClothingBuildFlag = "wear_clothing_build";

	public const string NestRecoverFlag = "wear_nest_recover";

	public const string NestTxFlag = "wear_nest_tx";

	public static readonly IReadOnlyList<string> Flags = new string[5] { "armor_build", "armor_works", "wear_clothing_build", "wear_nest_recover", "wear_nest_tx" };

	private static readonly TimeSpan Short = TimeSpan.FromMinutes(2.0);

	private static readonly TimeSpan Long = TimeSpan.FromMinutes(10.0);

	internal static readonly HashSet<string> InputKeys = new HashSet<string>(StringComparer.Ordinal) { "armor.store_letter_size", "armor.store_letter_not_png", "armor.store_zip", "armor.store_no_source", "armor.store_no_work" };

	public static string StateDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "core");

	public static string NestTxMarker => NestTxMarkerIn(StateDir);

	internal static Func<string, Dictionary<string, object?>, MgCoreResult>? RunOverride { get; set; }

	internal static Func<MgCoreLoadResult> LoadForTests { get; set; } = CoreReduxDll.Load;

	private static string Root(string? worksRoot)
	{
		return worksRoot ?? ArmorWorksPaths.DefaultRoot;
	}

	public static IReadOnlyList<ArmorWork> List(string? worksRoot = null)
	{
		if (!Try("armor_works", "armor.works_list", Args(worksRoot), Short, (Func<JsonElement, IReadOnlyList<ArmorWork>>)((JsonElement r) => (from e in r.GetProperty("works").EnumerateArray()
			select ArmorWorks.FromJson(e) ?? throw Bad("работа null")).ToList()), out IReadOnlyList<ArmorWork> value, default(CancellationToken)))
		{
			return ArmorWorks.List(worksRoot);
		}
		return value;
	}

	public static ArmorWork? Load(string? id, string? worksRoot = null)
	{
		if (!ArmorWorks.IsId(id))
		{
			return null;
		}
		if (!Try("armor_works", "armor.works_load", Args(worksRoot, ("id", id)), Short, ArmorWorks.FromJson, out ArmorWork value))
		{
			return ArmorWorks.Load(id, worksRoot);
		}
		return value;
	}

	public static void Save(ArmorWork w, string? worksRoot = null, bool touch = true)
	{
		if (Try("armor_works", "armor.works_save", Args(worksRoot, ("work", ArmorWorks.ToJson(w)), ("touch", touch)), Short, Work, out var value))
		{
			ArmorWorks.CopyInto(value, w);
		}
		else
		{
			ArmorWorks.Save(w, worksRoot, touch);
		}
	}

	public static ArmorWork Create(string sourceKey, string? name, string? worksRoot = null)
	{
		if (!Try("armor_works", "armor.works_create", Args(worksRoot, ("source_key", sourceKey), ("name", name)), Long, Work, out var value))
		{
			return ArmorWorks.Create(sourceKey, name, worksRoot);
		}
		return value;
	}

	public static ArmorWork Duplicate(string id, string newName, string? worksRoot = null)
	{
		if (!Try("armor_works", "armor.works_duplicate", Args(worksRoot, ("id", id), ("name", newName)), Long, Work, out var value))
		{
			return ArmorWorks.Duplicate(id, newName, worksRoot);
		}
		return value;
	}

	public static void Delete(string id, string? worksRoot = null)
	{
		if (!Try("armor_works", "armor.works_delete", Args(worksRoot, ("id", id)), Short, (JsonElement _) => true, out var _))
		{
			ArmorWorks.Delete(id, worksRoot);
		}
	}

	public static void SetLetter(ArmorWork w, char g, int index, byte[] png, ArmorLetterEdit? edit, string? worksRoot = null)
	{
		if (CorePrimary.On("armor_works"))
		{
			string text = TempDir();
			try
			{
				string text2 = Path.Combine(text, "letter.png");
				File.WriteAllBytes(text2, png);
				Dictionary<string, object> dictionary = Args(worksRoot, ("id", w.Id), ("gender", g.ToString()), ("index", index), ("png", text2));
				if ((object)edit != null)
				{
					string text3 = Path.Combine(text, "base.png");
					File.WriteAllBytes(text3, edit.BasePng);
					string value = null;
					byte[] value2 = edit.PaintGz;
					if (value2 != null && value2.Length > 0)
					{
						File.WriteAllBytes(value = Path.Combine(text, "paint.gz"), edit.PaintGz);
					}
					Dictionary<string, string> dictionary2 = new Dictionary<string, string>(StringComparer.Ordinal);
					int num = 0;
					foreach (KeyValuePair<string, byte[]> item in edit.Images ?? new Dictionary<string, byte[]>())
					{
						item.Deconstruct(out var key, out value2);
						string key2 = key;
						byte[] bytes = value2;
						string text4 = Path.Combine(text, $"img{num++}.bin");
						File.WriteAllBytes(text4, bytes);
						dictionary2[key2] = text4;
					}
					dictionary["edit"] = new Dictionary<string, object>
					{
						["json"] = edit.Json,
						["base_png"] = text3,
						["paint_gz"] = value,
						["images"] = dictionary2
					};
				}
				if (Try("armor_works", "armor.works_set_letter", dictionary, Short, Work, out var value3))
				{
					ArmorWorks.CopyInto(value3, w);
					return;
				}
			}
			finally
			{
				TryDeleteDir(text);
			}
		}
		SetLetterCSharp(w, g, index, png, edit, worksRoot);
	}

	public static bool ResetLetters(ArmorWork w, char g, int? index, string? worksRoot = null)
	{
		if (Try("armor_works", "armor.works_reset_letters", Args(worksRoot, ("id", w.Id), ("gender", g.ToString()), ("index", index)), Short, (JsonElement r) => (Reset: r.GetProperty("reset").GetBoolean(), Work: Work(r.GetProperty("work"))), out (bool, ArmorWork) value))
		{
			if (value.Item1)
			{
				ArmorWorks.CopyInto(value.Item2, w);
			}
			return value.Item1;
		}
		return ResetLettersCSharp(w, g, index, worksRoot);
	}

	public static string? SplitUv(ArmorWork w, char g, string? gtaRoot, string? worksRoot = null)
	{
		Dictionary<string, object> dictionary = Args(worksRoot, ("id", w.Id), ("gender", g.ToString()), ("gta", gtaRoot));
		if (gtaRoot != null)
		{
			string text = KeysDir();
			if (text != null)
			{
				dictionary["keys"] = text;
			}
		}
		if (Try("armor_works", "armor.works_split_uv", dictionary, Long, (JsonElement r) =>
		{
			JsonElement property = r.GetProperty("report");
			return (Text: (property.ValueKind == JsonValueKind.Object) ? property.GetProperty("text").GetString() : null, Work: Work(r.GetProperty("work")));
		}, out (string, ArmorWork) value))
		{
			ArmorWorks.CopyInto(value.Item2, w);
			return value.Item1;
		}
		return ArmorWorks.SplitUv(w, g, gtaRoot, worksRoot)?.ToString();
	}

	public static string RecipeHash(ArmorWork w, string? worksRoot = null)
	{
		if (!Try("armor_works", "armor.works_recipe", Args(worksRoot, ("id", w.Id)), Short, (JsonElement r) => r.GetProperty("hash").GetString() ?? throw Bad("hash null"), out string value))
		{
			return ArmorWorks.RecipeHash(w, worksRoot);
		}
		return value;
	}

	public static byte[] ExportShared(ArmorWork w, string? worksRoot = null)
	{
		if (CorePrimary.On("armor_works"))
		{
			string text = TempDir();
			try
			{
				string outPath = Path.Combine(text, "share.zip");
				if (Try("armor_works", "armor.works_export", Args(worksRoot, ("id", w.Id), ("out", outPath)), Short, (JsonElement _) => File.ReadAllBytes(outPath), out var value))
				{
					return value;
				}
			}
			finally
			{
				TryDeleteDir(text);
			}
		}
		return ArmorWorks.ExportShared(w, worksRoot);
	}

	public static ArmorWork ImportShared(string zipPath, string name, ArmorWorkOrigin origin, string? worksRoot = null)
	{
		Dictionary<string, object> item = new Dictionary<string, object>
		{
			["kind"] = origin.Kind,
			["id"] = origin.Id,
			["title"] = origin.Title,
			["author"] = origin.Author
		};
		if (Try("armor_works", "armor.works_import", Args(worksRoot, ("zip", zipPath), ("name", name), ("origin", item)), Long, Work, out var value))
		{
			return value;
		}
		using FileStream zip = File.OpenRead(zipPath);
		return ArmorWorks.ImportShared(zip, name, origin, worksRoot);
	}

	public static ArmorSourcePreview OpenSource(ArmorSourceRef src, string? gtaRoot, string? worksRoot = null, IProgress<ArmorPreviewProgress>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		if (CorePrimary.On("armor_works"))
		{
			Dictionary<string, object> dictionary = Args(worksRoot, ("kind", src.Kind.ToString().ToLowerInvariant()), ("id", src.Id), ("path", src.Path), ("title", src.Title), ("gta", gtaRoot));
			string text = KeysDir();
			if (text != null)
			{
				dictionary["keys"] = text;
			}
			progress?.Report(new ArmorPreviewProgress("source", 2, "Читаю основу брони"));
			if (Try("armor_works", "armor.source_open", dictionary, Long, (JsonElement r) => Preview(r) ?? throw Bad("превью null"), out ArmorSourcePreview value, ct))
			{
				progress?.Report(new ArmorPreviewProgress("source", 100, "Основа готова"));
				return value;
			}
		}
		return ArmorSourceReader.Open(src, gtaRoot, worksRoot, progress, ct);
	}

	public static ArmorSourcePreview? LoadPreview(string sourceKey, string? worksRoot = null)
	{
		if (!Try("armor_works", "armor.source_preview", Args(worksRoot, ("key", sourceKey)), Short, Preview, out ArmorSourcePreview value))
		{
			return ArmorSourceReader.LoadPreview(sourceKey, worksRoot);
		}
		return value;
	}

	public static ArmorWorkBuildResult Build(ArmorWork w, string? worksRoot, string? gtaRoot, string server, string outRpfPath, IProgress<ArmorPreviewProgress>? progress = null, ArmorType type = ArmorType.Light)
	{
		if (type == ArmorType.Light && CorePrimary.On("armor_build"))
		{
			Dictionary<string, object> dictionary = Args(worksRoot, ("id", w.Id), ("server", server), ("out", outRpfPath), ("gta", gtaRoot));
			if (gtaRoot != null)
			{
				string text = KeysDir();
				if (text != null)
				{
					dictionary["keys"] = text;
				}
			}
			progress?.Report(new ArmorPreviewProgress("build", 0, "Собираю броню"));
			if (Try("armor_build", "armor.build", dictionary, Long, (JsonElement r) => new ArmorWorkBuildResult(outRpfPath, r.GetProperty("size").GetInt64(), r.GetProperty("slots").GetInt32(), r.GetProperty("letters").GetInt32(), (from n in r.GetProperty("notes").EnumerateArray()
				select n.GetString() ?? "").ToList()), out var value) && File.Exists(outRpfPath))
			{
				progress?.Report(new ArmorPreviewProgress("build", 100, "Броня собрана"));
				return value;
			}
		}
		return ArmorWorkBuilder.Build(w, worksRoot, gtaRoot, server, outRpfPath, progress, default, type);
	}

	public static (byte[]? Early, byte[]? Late) BuildClothingRpfs(IEnumerable<ClothingWork> works, out ClothingSlim.Stats slim)
	{
		IReadOnlyList<ClothingWork> works2 = (works as IReadOnlyList<ClothingWork>) ?? works.ToList();
		if (CorePrimary.On("wear_clothing_build"))
		{
			string text = TempDir();
			try
			{
				string early = Path.Combine(text, "miami_clothing.rpf");
				string late = Path.Combine(text, "miami_clothing_late.rpf");
				Dictionary<string, object> dictionary = new Dictionary<string, object>
				{
					["root"] = ClothingWorks.Root,
					["works"] = ClothingWorks.WorksJsonForCore(works2),
					["out"] = early,
					["out_late"] = late
				};
				if (Directory.Exists(ClothingWorks.ObjectSwapsDir))
				{
					dictionary["objects"] = ClothingWorks.ObjectSwapsDir;
				}
				if (Try("wear_clothing_build", "wear.clothing_build", dictionary, Long, (JsonElement r) =>
				{
					JsonElement property = r.GetProperty("slim");
					return (Early: Part(r, "early", early), Late: Part(r, "late", late), Slim: new ClothingSlim.Stats(property.GetProperty("files").GetInt32(), property.GetProperty("before").GetInt64(), property.GetProperty("after").GetInt64()));
				}, out (byte[], byte[], ClothingSlim.Stats) value))
				{
					slim = value.Item3;
					return (Early: value.Item1, Late: value.Item2);
				}
			}
			finally
			{
				TryDeleteDir(text);
			}
		}
		var (item, item2) = ClothingWorks.BuildRpfs(works2, out slim);
		return (Early: item, Late: item2);
		static byte[]? Part(JsonElement r, string name, string path)
		{
			if (r.GetProperty(name).ValueKind != JsonValueKind.Null)
			{
				return File.ReadAllBytes(path);
			}
			return null;
		}
	}

	public static string? NestRecover(string marker)
	{
		if (!Try((CorePrimary.On("wear_nest_recover") || !CorePrimary.On("wear_nest_tx")) ? "wear_nest_recover" : "wear_nest_tx", "wear.nest_recover", new Dictionary<string, object> { ["tx"] = marker }, Short, (JsonElement r) => r.GetProperty("outcome").GetString() ?? throw Bad("outcome null"), out string value))
		{
			return null;
		}
		return value;
	}

	public static string? NestRecoverAtStartup(string? marker = null)
	{
		try
		{
			string text = marker ?? NestTxMarker;
			return File.Exists(text) ? NestRecover(text) : null;
		}
		catch
		{
			return null;
		}
	}

	public static string NestTxMarkerIn(string stateDir)
	{
		return Path.Combine(stateDir, "wear_nest_clothing.tx");
	}

	public static string NestJournalIn(string stateDir, string pack)
	{
		return Path.Combine(stateDir, "wear_nest_" + pack + ".journal");
	}

	public static bool NestClothing(string gtaRoot, byte[]? early, byte[]? late, string? earlyBackup, string? lateBackup, string? stateDir = null)
	{
		if (!CorePrimary.On("wear_nest_tx"))
		{
			return false;
		}
		string state = stateDir ?? StateDir;
		string tmp = TempDir();
		try
		{
			Directory.CreateDirectory(state);
			List<Dictionary<string, object?>> steps = new List<Dictionary<string, object>>();
			Step(BackpackDlcService.NestedPack.PatchDay11, "patchday11ng", "miami_clothing.rpf", early, earlyBackup);
			if (File.Exists(BackpackDlcService.NestedPack.Patch2024.Path(gtaRoot)))
			{
				Step(BackpackDlcService.NestedPack.Patch2024, "patch2024_01", "miami_clothing_late.rpf", late, lateBackup);
			}
			Dictionary<string, object> dictionary = new Dictionary<string, object>
			{
				["tx"] = NestTxMarkerIn(state),
				["steps"] = steps
			};
			string text = KeysDir();
			if (text != null)
			{
				dictionary["keys"] = text;
			}
			bool value;
			return Try("wear_nest_tx", "wear.nest_tx", dictionary, Long, (JsonElement r) =>
			{
				if (r.GetProperty("steps").GetArrayLength() != steps.Count)
				{
					throw Bad("шагов не столько");
				}
				return true;
			}, out value);
			void Step(BackpackDlcService.NestedPack pack, string packName, string rpfName, byte[]? bytes, string? backup)
			{
				Dictionary<string, object> dictionary2 = new Dictionary<string, object>
				{
					["target"] = Path.GetFullPath(pack.Path(gtaRoot)),
					["journal"] = NestJournalIn(state, packName),
					["name"] = rpfName,
					["pack"] = packName
				};
				if (bytes != null && bytes.Length > 0)
				{
					string text2 = Path.Combine(tmp, rpfName);
					File.WriteAllBytes(text2, bytes);
					dictionary2["file"] = text2;
					if (backup != null)
					{
						dictionary2["backup"] = backup;
					}
				}
				steps.Add(dictionary2);
			}
		}
		catch (Exception ex)
		{
			CorePrimary.Log("wear_nest_tx", "wear.nest_tx", "error", "wear.primary_exception", 0L, null, ex.GetType().Name + ": " + ex.Message);
			return false;
		}
		finally
		{
			TryDeleteDir(tmp);
		}
	}

	private static void SetLetterCSharp(ArmorWork w, char g, int index, byte[] png, ArmorLetterEdit? edit, string? worksRoot)
	{
		ArmorWorkLetter armorWorkLetter = w.Gender(g)?.Letters.FirstOrDefault((ArmorWorkLetter l) => l.Index == index) ?? throw new ArgumentException($"armorWorkSetTexture: no colour {index} for {g}");
		ArmorWorks.SetLetterPng(w, g, index, png, worksRoot);
		if ((object)edit != null)
		{
			ArmorWorks.SaveEdit(w, g, armorWorkLetter.Letter, edit.Json, edit.BasePng, edit.PaintGz, edit.Images, worksRoot);
		}
		else
		{
			ArmorWorks.ClearEdit(w, g, armorWorkLetter.Letter, worksRoot);
		}
		ArmorWorks.Save(w, worksRoot);
	}

	private static bool ResetLettersCSharp(ArmorWork w, char g, int? index, string? worksRoot)
	{
		if (!ArmorWorks.ResetLetters(w, g, index, worksRoot))
		{
			return false;
		}
		ArmorWorks.Save(w, worksRoot);
		return true;
	}

	private static bool Try<T>(string flag, string op, Dictionary<string, object?> args, TimeSpan timeout, Func<JsonElement, T> parse, out T value, CancellationToken ct = default(CancellationToken))
	{
		value = default;
		if (!CorePrimary.On(flag))
		{
			return false;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			Func<string, Dictionary<string, object>, MgCoreResult> runOverride = RunOverride;
			MgCoreResult mgCoreResult;
			if (runOverride != null)
			{
				mgCoreResult = runOverride(op, args);
			}
			else
			{
				MgCoreLoadResult mgCoreLoadResult = LoadForTests();
				MgCore core = mgCoreLoadResult.Core;
				if (core == null)
				{
					CorePrimary.Log(flag, op, "unavailable", CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason), 0L, null, mgCoreLoadResult.Message);
					return false;
				}
				using CancellationTokenSource cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct);
				cancellationTokenSource.CancelAfter(timeout);
				mgCoreResult = core.RunAsync(op, args, null, cancellationTokenSource.Token).GetAwaiter().GetResult();
			}
			if (!mgCoreResult.Ok)
			{
				string text = mgCoreResult.Error?.Key ?? $"core.code_{mgCoreResult.Code}";
				CorePrimary.Log(flag, op, InputKeys.Contains(text) ? "input" : "refused", text, stopwatch.ElapsedMilliseconds, null, mgCoreResult.Error?.Message);
				return false;
			}
			value = parse(mgCoreResult.Result);
			CorePrimary.Log(flag, op, "core", null, stopwatch.ElapsedMilliseconds);
			return true;
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex2)
		{
			CorePrimary.Log(flag, op, "error", (ex2 is OperationCanceledException) ? "wear.primary_timeout" : "wear.primary_exception", stopwatch.ElapsedMilliseconds, null, ex2.GetType().Name + ": " + ex2.Message);
			value = default;
			return false;
		}
	}

	private static Dictionary<string, object?> Args(string? worksRoot, params (string Key, object? Value)[] more)
	{
		Dictionary<string, object> dictionary = new Dictionary<string, object> { ["works_root"] = Root(worksRoot) };
		for (int i = 0; i < more.Length; i++)
		{
			var (key, obj) = more[i];
			if (obj != null)
			{
				dictionary[key] = obj;
			}
		}
		return dictionary;
	}

	private static ArmorWork Work(JsonElement e)
	{
		return ArmorWorks.FromJson(e) ?? throw Bad("работа null");
	}

	private static InvalidDataException Bad(string what)
	{
		return new InvalidDataException("ответ ядра: " + what);
	}

	internal static ArmorSourcePreview? Preview(JsonElement r)
	{
		if (r.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		Dictionary<char, ArmorGenderPreview> dictionary = new Dictionary<char, ArmorGenderPreview>();
		foreach (JsonElement item in r.GetProperty("genders").EnumerateArray())
		{
			string text = S(item, "gender");
			if (text == null || text.Length != 1)
			{
				throw Bad("пол");
			}
			char c = text[0];
			dictionary[c] = new ArmorGenderPreview
			{
				Gender = c,
				GlbRel = S(item, "glbRel"),
				Folder = S(item, "folder"),
				Drawable = I(item, "drawable"),
				YddName = S(item, "yddName"),
				HasCloth = B(item, "hasCloth"),
				UvOutOfRange = B(item, "uvOutOfRange"),
				Letters = (from l in item.GetProperty("letters").EnumerateArray()
					select new ArmorLetterPreview
					{
						Index = I(l, "index"),
						Letter = S(l, "letter"),
						YtdName = S(l, "ytdName"),
						DiffuseRel = S(l, "diffuseRel"),
						Swatch = S(l, "swatch"),
						Width = I(l, "width"),
						Height = I(l, "height"),
						Format = S(l, "format")
					}).ToList()
			};
		}
		JsonElement value;
		return new ArmorSourcePreview
		{
			SourceKey = S(r, "sourceKey"),
			Title = S(r, "title"),
			Kind = Enum.Parse<ArmorSourceKind>(S(r, "kind"), ignoreCase: true),
			Dir = S(r, "dir"),
			Genders = dictionary,
			Notes = ((r.TryGetProperty("notes", out value) && value.ValueKind == JsonValueKind.Array) ? (from x in value.EnumerateArray()
				select x.GetString() ?? "").ToList() : new List<string>()),
			CacheHit = B(r, "cacheHit")
		};
		static bool B(JsonElement e, string p)
		{
			if (e.TryGetProperty(p, out var value2))
			{
				return value2.ValueKind == JsonValueKind.True;
			}
			return false;
		}
		static int I(JsonElement e, string p)
		{
			if (!e.TryGetProperty(p, out var value2) || value2.ValueKind != JsonValueKind.Number)
			{
				return 0;
			}
			return value2.GetInt32();
		}
		static string S(JsonElement e, string p)
		{
			if (!e.TryGetProperty(p, out var value2) || value2.ValueKind != JsonValueKind.String)
			{
				return "";
			}
			return value2.GetString();
		}
	}

	private static string? KeysDir()
	{
		try
		{
			return GunSoundKeys.FindKeysDir();
		}
		catch
		{
			return null;
		}
	}

	private static string TempDir()
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_wear_primary", Guid.NewGuid().ToString("N").Substring(0, 12));
		Directory.CreateDirectory(text);
		return text;
	}

	private static void TryDeleteDir(string d)
	{
		try
		{
			if (Directory.Exists(d))
			{
				Directory.Delete(d, recursive: true);
			}
		}
		catch
		{
		}
	}

	internal static void ResetForTests()
	{
		RunOverride = null;
		LoadForTests = CoreReduxDll.Load;
	}
}
