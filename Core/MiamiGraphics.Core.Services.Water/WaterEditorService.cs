using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using CodeWalker.GameFiles;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.Water;

public static class WaterEditorService
{
	public sealed class GameFiles
	{
		public Dictionary<string, byte[]> Files { get; } = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

		public HashSet<string> FromCommon { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		public IEnumerable<string> Weathers => Files.Keys.Where(WaterTimecycleFile.IsWeatherFile).OrderBy((string p) => p, StringComparer.OrdinalIgnoreCase);

		public byte[]? Get(string path)
		{
			if (!Files.TryGetValue(path, out byte[] value))
			{
				return null;
			}
			return value;
		}

		public List<string> Missing()
		{
			List<string> list = new List<string>();
			string[] array = new string[5] { "common/data/levels/gta5/water.xml", "common/data/watertune.xml", "x64/textures/graphics.ytd", "x64/textures/waterfog_txds.rpf", "x64/textures/waterfog_txds_dx.rpf" };
			foreach (string text in array)
			{
				if (Get(text) == null)
				{
					list.Add(text);
				}
			}
			return list;
		}
	}

	public sealed class Store
	{
		public WaterProject? Applied { get; set; }

		public string? AppliedName { get; set; }

		public Dictionary<string, string> OutSha { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

		public HashSet<string> BaseFromCommon { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
	}

	public sealed record Analysis(WaterQuadsFile.Parsed Quads, WaterTuneFile.Tune Tune, WaterTuneFile.Tune? CayoTune, WaterFogPaint.BodyMask Mask, WaterFogPaint.BodyRefs Refs);

	public static readonly string[] FixedPaths = new string[7] { "common/data/levels/gta5/water.xml", "common/data/levels/gta5/water_heistisland.xml", "common/data/watertune.xml", "common/data/watertune_heistisland.xml", "x64/textures/graphics.ytd", "x64/textures/waterfog_txds.rpf", "x64/textures/waterfog_txds_dx.rpf" };

	public static readonly IReadOnlyDictionary<string, string> CommonFallback = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["common/data/levels/gta5/water.xml"] = "data/levels/gta5/water.xml",
		["common/data/watertune.xml"] = "data/watertune.xml"
	};

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true
	};

	public static string Sha(byte[] b)
	{
		return Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
	}

	public static GameFiles Snapshot(Func<string, byte[]?> update, Func<string, byte[]?> common, IEnumerable<string> weathers)
	{
		GameFiles gameFiles = new GameFiles();
		foreach (string item in FixedPaths.Concat(weathers))
		{
			byte[] array = update(item);
			string value;
			if (array != null)
			{
				gameFiles.Files[item] = array;
			}
			else if (CommonFallback.TryGetValue(item, out value))
			{
				byte[] array2 = common(value);
				if (array2 != null)
				{
					gameFiles.Files[item] = array2;
					gameFiles.FromCommon.Add(item);
				}
			}
		}
		return gameFiles;
	}

	public static GameFiles ReadLive(string gtaRoot)
	{
		string path = Path.Combine(gtaRoot, "update", "update.rpf");
		string commonRpf = Path.Combine(gtaRoot, "common.rpf");
		using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		RageArchiveWrapper7 ua = RageArchiveWrapper7.Open(stream, "update.rpf", leaveOpen: true);
		try
		{
			List<string> weathers = ListWeathers(ua.Root);
			IArchive ca = null;
			FileStream cf = null;
			try
			{
				return Snapshot((string p) => ReadOne(ua.Root, p), (string p) =>
				{
					if (ca == null && File.Exists(commonRpf))
					{
						cf = new FileStream(commonRpf, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
						ca = RageArchiveWrapper7.Open(cf, "common.rpf", leaveOpen: true);
					}
					return (ca != null) ? ReadOne(ca.Root, p) : null;
				}, weathers);
			}
			finally
			{
				ca?.Dispose();
				cf?.Dispose();
			}
		}
		finally
		{
			if (ua != null)
			{
				((IDisposable)ua).Dispose();
			}
		}
	}

	public static Dictionary<string, byte[]?> ReadVanilla(string gtaRoot, IEnumerable<string> weathers)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		List<string> list = FixedPaths.Concat(weathers).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		foreach (string item in list)
		{
			dictionary[item] = null;
		}
		string archivePath = Path.Combine(gtaRoot, "update", "update.rpf");
		FileInfo fileInfo = OtherTweaksService.CleanUpdateCopyOverride() ?? OtherTweaksService.CleanUpdateCopy(archivePath);
		if (fileInfo != null)
		{
			try
			{
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(fileInfo.FullName);
				foreach (string item2 in list)
				{
					dictionary[item2] = ReadOne(rageArchiveWrapper.Root, item2);
				}
			}
			catch
			{
			}
		}
		string path = Path.Combine(gtaRoot, "common.rpf");
		if (File.Exists(path))
		{
			try
			{
				using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
				using RageArchiveWrapper7 rageArchiveWrapper2 = RageArchiveWrapper7.Open(stream, "common.rpf", leaveOpen: true);
				foreach (var (key, path2) in CommonFallback)
				{
					if (dictionary.TryGetValue(key, out var value) && value == null)
					{
						dictionary[key] = ReadOne(rageArchiveWrapper2.Root, path2);
					}
				}
			}
			catch
			{
			}
		}
		return dictionary;
	}

	public static bool VanillaKnown(string gtaRoot)
	{
		return (OtherTweaksService.CleanUpdateCopyOverride() ?? OtherTweaksService.CleanUpdateCopy(Path.Combine(gtaRoot, "update", "update.rpf"))) != null;
	}

	public static bool DeleteFromUpdate(string updateRpf, IReadOnlyList<string> paths)
	{
		return OtherTweaksService.Deleter(updateRpf, paths);
	}

	public static bool VanillaInCommon(string path)
	{
		return CommonFallback.ContainsKey(path);
	}

	private static List<string> ListWeathers(IArchiveDirectory root)
	{
		IArchiveDirectory archiveDirectory = Walk(root, "common/data/timecycle");
		if (archiveDirectory != null)
		{
			return (from f in archiveDirectory.GetFiles()
				select "common/data/timecycle/" + f.Name).Where(WaterTimecycleFile.IsWeatherFile).ToList();
		}
		return new List<string>();
	}

	private static IArchiveDirectory? Walk(IArchiveDirectory root, string path)
	{
		IArchiveDirectory archiveDirectory = root;
		string[] array = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
		foreach (string part in array)
		{
			archiveDirectory = archiveDirectory?.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return null;
			}
		}
		return archiveDirectory;
	}

	public static byte[]? ReadOne(IArchiveDirectory root, string path)
	{
		int i = path.LastIndexOf('/');
		IArchiveFile archiveFile = ((i < 0) ? root : Walk(root, path.Substring(0, i)))?.GetFiles().FirstOrDefault((IArchiveFile x) =>
		{
			string name = x.Name;
			string text = path;
			int num = i + 1;
			return name.Equals(text.Substring(num, text.Length - num), StringComparison.OrdinalIgnoreCase);
		});
		if (archiveFile != null)
		{
			return PatchCustomizationSupport.GetRealFileBytes(archiveFile);
		}
		return null;
	}

	private static string Flat(string p)
	{
		return p.Replace('/', '_');
	}

	public static Store LoadStore(string dir)
	{
		try
		{
			string path = Path.Combine(dir, "state.json");
			if (File.Exists(path))
			{
				Store store = JsonSerializer.Deserialize<Store>(File.ReadAllText(path), Json);
				if (store != null)
				{
					store.OutSha = new Dictionary<string, string>(store.OutSha ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
					store.BaseFromCommon = new HashSet<string>(store.BaseFromCommon ?? new HashSet<string>(), StringComparer.OrdinalIgnoreCase);
					return store;
				}
			}
		}
		catch
		{
		}
		return new Store();
	}

	public static void SaveStore(string dir, Store s)
	{
		Directory.CreateDirectory(dir);
		WriteAtomic(Path.Combine(dir, "state.json"), JsonSerializer.SerializeToUtf8Bytes(s, Json));
	}

	private static void WriteAtomic(string file, byte[] bytes)
	{
		File.WriteAllBytes(file + ".tmp", bytes);
		File.Move(file + ".tmp", file, overwrite: true);
	}

	public static (GameFiles Base, Store Store, bool Intact) ResolveBase(string dir, GameFiles live)
	{
		Store store = LoadStore(dir);
		GameFiles gameFiles = new GameFiles();
		bool flag = (object)store.Applied != null && store.OutSha.Count > 0;
		bool flag2 = false;
		string text = Path.Combine(dir, "base");
		foreach (var (text3, array2) in live.Files)
		{
			string text4 = Path.Combine(text, Flat(text3));
			if (store.OutSha.TryGetValue(text3, out string value) && value.Equals(Sha(array2), StringComparison.OrdinalIgnoreCase) && File.Exists(text4))
			{
				gameFiles.Files[text3] = File.ReadAllBytes(text4);
				if (store.BaseFromCommon.Contains(text3))
				{
					gameFiles.FromCommon.Add(text3);
				}
				continue;
			}
			if (store.OutSha.ContainsKey(text3))
			{
				flag = false;
				store.OutSha.Remove(text3);
			}
			Directory.CreateDirectory(text);
			if (!File.Exists(text4) || !File.ReadAllBytes(text4).AsSpan().SequenceEqual(array2))
			{
				WriteAtomic(text4, array2);
			}
			gameFiles.Files[text3] = array2;
			if (live.FromCommon.Contains(text3))
			{
				gameFiles.FromCommon.Add(text3);
				store.BaseFromCommon.Add(text3);
			}
			else
			{
				store.BaseFromCommon.Remove(text3);
			}
			flag2 = true;
		}
		if ((object)store.Applied != null && !flag && store.OutSha.Count == 0)
		{
			store.Applied = null;
			store.AppliedName = null;
			flag2 = true;
		}
		if (flag2)
		{
			SaveStore(dir, store);
		}
		return (Base: gameFiles, Store: store, Intact: flag);
	}

	public static Analysis Analyze(GameFiles b)
	{
		WaterQuadsFile.Parsed quads = WaterQuadsFile.Parse(b.Get("common/data/levels/gta5/water.xml") ?? throw new InvalidOperationException("water.xml"));
		WaterTuneFile.Tune tune = WaterTuneFile.Read(b.Get("common/data/watertune.xml") ?? throw new InvalidOperationException("watertune.xml"));
		WaterTuneFile.Tune cayoTune = null;
		try
		{
			byte[] array = b.Get("common/data/watertune_heistisland.xml");
			if (array != null)
			{
				cayoTune = WaterTuneFile.Read(array);
			}
		}
		catch
		{
		}
		WaterFogPaint.BodyMask mask = WaterFogPaint.BuildMask(quads, tune);
		WaterFogPaint.BodyRefs refs = WaterFogPaint.BodyRefs.Vanilla;
		byte[] array2 = b.Get("x64/textures/graphics.ytd");
		if (array2 != null)
		{
			(byte[], int, int)? tuple = WaterFogPaint.ReadMap(array2);
			if (tuple.HasValue)
			{
				(byte[], int, int) valueOrDefault = tuple.GetValueOrDefault();
				refs = WaterFogPaint.Refs(valueOrDefault.Item1, valueOrDefault.Item2, valueOrDefault.Item3, mask);
			}
		}
		return new Analysis(quads, tune, cayoTune, mask, refs);
	}

	public static List<KeyValuePair<string, byte[]>> Build(GameFiles b, GameFiles live, WaterProject p, Analysis? a = null, Action<int, int>? progress = null)
	{
		p = p.Normalized();
		if ((object)a == null)
		{
			a = Analyze(b);
		}
		Dictionary<string, byte[]> outFiles = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		byte[] array = b.Get("common/data/levels/gta5/water.xml");
		Put("common/data/levels/gta5/water.xml", (array != null) ? WaterQuadsFile.Apply(array, p) : null);
		byte[] array2 = b.Get("common/data/levels/gta5/water_heistisland.xml");
		Put("common/data/levels/gta5/water_heistisland.xml", (array2 != null) ? WaterQuadsFile.Apply(array2, p, cayo: true) : null);
		byte[] array3 = b.Get("common/data/watertune.xml");
		Put("common/data/watertune.xml", (array3 != null) ? WaterTuneFile.Apply(array3, p, a.Refs) : null);
		WaterProject p2 = (p.Cayo ? p : p with
		{
			Sea = p.Sea with
			{
				Mode = "game"
			}
		});
		byte[] array4 = b.Get("common/data/watertune_heistisland.xml");
		Put("common/data/watertune_heistisland.xml", (array4 != null) ? WaterTuneFile.Apply(array4, p2, a.Refs) : null);
		foreach (string weather in b.Weathers)
		{
			Put(weather, WaterTimecycleFile.Apply(b.Get(weather), p));
		}
		byte[] array5 = live.Get("x64/textures/graphics.ytd");
		if (array5 != null)
		{
			byte[] array6 = b.Get("x64/textures/graphics.ytd");
			if (array6 != null)
			{
				Put("x64/textures/graphics.ytd", (WaterFogPaint.Paints(p, cayo: false) || WaterFogPaint.Paints(p, cayo: true) || !SameMaps(array5, array6)) ? WaterFogPaint.BuildGraphics(array5, array6, p, a.Mask, a.Tune, a.CayoTune, a.Refs) : array5);
			}
		}
		byte[] array7 = b.Get("x64/textures/waterfog_txds.rpf");
		if (array7 != null)
		{
			byte[] array8 = b.Get("x64/textures/waterfog_txds_dx.rpf");
			if (array8 != null)
			{
				if (WaterFogPaint.Paints(p, cayo: false) || WaterFogPaint.Paints(p, cayo: true))
				{
					var (bytes, bytes2) = WaterFogPaint.BuildTiles(array7, array8, p, a.Mask, a.Tune, a.CayoTune, a.Refs, progress);
					Put("x64/textures/waterfog_txds.rpf", bytes);
					Put("x64/textures/waterfog_txds_dx.rpf", bytes2);
				}
				else
				{
					Put("x64/textures/waterfog_txds.rpf", array7);
					Put("x64/textures/waterfog_txds_dx.rpf", array8);
				}
			}
		}
		return Changed(outFiles, live);
		void Put(string path, byte[]? array9)
		{
			if (array9 != null)
			{
				outFiles[path] = array9;
			}
		}
	}

	private static bool SameMaps(byte[] x, byte[] y)
	{
		YtdFile ytdFile = new YtdFile();
		ytdFile.Load(x);
		YtdFile ytdFile2 = new YtdFile();
		ytdFile2.Load(y);
		string[] array = new string[2] { "waterfog", "waterfog_h4" };
		foreach (string name in array)
		{
			byte[] array2 = WaterFogPaint.Find(ytdFile, name)?.Data?.FullData;
			byte[] array3 = WaterFogPaint.Find(ytdFile2, name)?.Data?.FullData;
			if (array2 == null != (array3 == null))
			{
				return false;
			}
			if (array2 != null && !array2.AsSpan().SequenceEqual(array3))
			{
				return false;
			}
		}
		return true;
	}

	private static List<KeyValuePair<string, byte[]>> Changed(Dictionary<string, byte[]> outFiles, GameFiles live)
	{
		return outFiles.Where((KeyValuePair<string, byte[]> kv) =>
		{
			byte[] array = live.Get(kv.Key);
			return array == null || !array.AsSpan().SequenceEqual(kv.Value);
		}).OrderBy((KeyValuePair<string, byte[]> kv) => kv.Key, StringComparer.Ordinal).ToList();
	}

	public static (List<KeyValuePair<string, byte[]>> Writes, List<string> Deletes) Restore(GameFiles b, GameFiles live)
	{
		List<KeyValuePair<string, byte[]>> list = new List<KeyValuePair<string, byte[]>>();
		List<string> list2 = new List<string>();
		foreach (var (text2, array2) in b.Files.OrderBy((KeyValuePair<string, byte[]> kv) => kv.Key, StringComparer.Ordinal))
		{
			byte[] array3 = live.Get(text2);
			if (array3 != null && !array3.AsSpan().SequenceEqual(array2))
			{
				if (b.FromCommon.Contains(text2) && !live.FromCommon.Contains(text2))
				{
					list2.Add(text2);
				}
				else
				{
					list.Add(new KeyValuePair<string, byte[]>(text2, array2));
				}
			}
		}
		return (Writes: list, Deletes: list2);
	}

	public static (List<KeyValuePair<string, byte[]>> Writes, List<string> Deletes, List<string> Unknown) Vanilla(GameFiles live, IReadOnlyDictionary<string, byte[]?> vanilla)
	{
		List<KeyValuePair<string, byte[]>> list = new List<KeyValuePair<string, byte[]>>();
		List<string> list2 = new List<string>();
		List<string> list3 = new List<string>();
		foreach (var (text2, array2) in live.Files.OrderBy((KeyValuePair<string, byte[]> kv) => kv.Key, StringComparer.Ordinal))
		{
			if (VanillaInCommon(text2))
			{
				if (!live.FromCommon.Contains(text2))
				{
					list2.Add(text2);
				}
				continue;
			}
			byte[] array3 = (vanilla.TryGetValue(text2, out byte[] value) ? value : null);
			if (array3 == null)
			{
				list3.Add(text2);
				continue;
			}
			byte[] array4;
			if (text2.Equals("x64/textures/graphics.ytd", StringComparison.OrdinalIgnoreCase))
			{
				array4 = (SameMaps(array2, array3) ? array2 : CopyMaps(array2, array3));
			}
			else
			{
				array4 = (WaterTimecycleFile.IsWeatherFile(text2) ? WaterTimecycleFile.RestoreFrom(array2, array3) : array3);
			}
			if (array4 == null)
			{
				list3.Add(text2);
			}
			else if (!array4.AsSpan().SequenceEqual(array2))
			{
				list.Add(new KeyValuePair<string, byte[]>(text2, array4));
			}
		}
		return (Writes: list, Deletes: list2, Unknown: list3);
	}

	private static byte[] CopyMaps(byte[] live, byte[] from)
	{
		WaterTuneFile.Tune tune = new WaterTuneFile.Tune(0u, 0.0, 0.0, 0.0, 0.0, 0.0, -4000f, -4000f, 4500f, 8000f);
		return WaterFogPaint.BuildGraphics(live, from, WaterProject.Base, WaterFogPaint.SeaOnly(tune), tune, null, WaterFogPaint.BodyRefs.Vanilla);
	}

	public static void Commit(string dir, Store store, GameFiles liveAfter, WaterProject? applied, string? name)
	{
		store.Applied = (((object)applied == null || applied.Normalized().IsBase) ? null : applied.Normalized());
		store.AppliedName = (((object)store.Applied == null) ? null : name);
		store.OutSha.Clear();
		if ((object)store.Applied != null)
		{
			foreach (var (key, b) in liveAfter.Files)
			{
				store.OutSha[key] = Sha(b);
			}
		}
		SaveStore(dir, store);
	}

	public static void Forget(string dir)
	{
		try
		{
			if (Directory.Exists(Path.Combine(dir, "base")))
			{
				Directory.Delete(Path.Combine(dir, "base"), recursive: true);
			}
		}
		catch
		{
		}
		SaveStore(dir, new Store());
	}
}
