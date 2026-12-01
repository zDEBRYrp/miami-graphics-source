using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services.CoreRedux;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class MinimapGpsFiles
{
	public sealed record Outcome(bool Ok, int Written, string? Error, List<string> Notes, bool ChecksumOk, List<string>? Warnings = null);

	public sealed class Store
	{
		private sealed record Entry(string File, string WrittenSha, List<string>? Also = null)
		{
			public bool Matches(string sha)
			{
				if (!(WrittenSha == sha))
				{
					return Also?.Contains(sha) ?? false;
				}
				return true;
			}
		}

		private readonly string _dir;

		private readonly Dictionary<string, Entry> _index;

		public IEnumerable<string> Tracked => _index.Keys.ToList();

		public Store(string dir)
		{
			_dir = dir;
			Directory.CreateDirectory(Path.Combine(dir, "base"));
			try
			{
				string path = Path.Combine(dir, "index.json");
				_index = (File.Exists(path) ? (JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(path)) ?? new Dictionary<string, Entry>()) : new Dictionary<string, Entry>());
			}
			catch
			{
				_index = new Dictionary<string, Entry>();
			}
			_index = new Dictionary<string, Entry>(_index, StringComparer.OrdinalIgnoreCase);
		}

		public bool Tracks(string path)
		{
			return _index.ContainsKey(path);
		}

		public byte[] BaseFor(string path, byte[] live)
		{
			if (_index.TryGetValue(path, out Entry value) && value.Matches(Sha(live)))
			{
				try
				{
					string path2 = Path.Combine(_dir, "base", value.File);
					if (File.Exists(path2))
					{
						return File.ReadAllBytes(path2);
					}
				}
				catch
				{
				}
			}
			return live;
		}

		public bool LiveIsOurs(string path, byte[] live)
		{
			if (_index.TryGetValue(path, out Entry value))
			{
				return value.Matches(Sha(live));
			}
			return false;
		}

		public void Save(string path, byte[] baseBytes, byte[] written, string? keepSha = null)
		{
			string text = Sha(Encoding.UTF8.GetBytes(path.ToLowerInvariant())).Substring(0, 24) + ".bin";
			File.WriteAllBytes(Path.Combine(_dir, "base", text), baseBytes);
			List<string> list = null;
			if (keepSha != null)
			{
				list = new List<string> { keepSha };
				if (_index.TryGetValue(path, out Entry value) && value.Also != null)
				{
					list.AddRange(value.Also);
				}
				list = (from x in list.Distinct()
					where x != Sha(written)
					select x).Take(8).ToList();
				if (list.Count == 0)
				{
					list = null;
				}
			}
			_index[path] = new Entry(text, Sha(written), list);
		}

		public void Forget(string path)
		{
			if (_index.TryGetValue(path, out Entry value))
			{
				try
				{
					File.Delete(Path.Combine(_dir, "base", value.File));
				}
				catch
				{
				}
				_index.Remove(path);
			}
		}

		public void Flush()
		{
			File.WriteAllText(Path.Combine(_dir, "index.json"), JsonSerializer.Serialize(_index));
		}

		public static string Sha(byte[] b)
		{
			return Convert.ToHexString(SHA256.HashData(b));
		}
	}

	public sealed record Targets(List<string> HudColour, List<string> MarkerYtd, List<string> Warnings, List<string> MinimapGfx);

	public const string PathsRpf = "x64/levels/gta5/paths.rpf";

	public const string GfxName = "minimap.gfx";

	private static readonly Regex DataFileItem = new Regex("<Item>\\s*<filename>([^<]+)</filename>(.*?)</Item>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);

	private static readonly Regex DisabledTrue = new Regex("<disabled\\s+value=\"true\"", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex FilesToEnable = new Regex("<filesToEnable>(.*?)</filesToEnable>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);

	private static readonly Regex EnableItem = new Regex("<Item>\\s*([^<]+?)\\s*</Item>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly object TargetsLock = new object();

	private static (string Key, List<string> Ytd, List<string> Hud, List<string> Outside, List<string> Gfx)? _targetsCache;

	public static Dictionary<string, byte[]> ReadYnd(string updateRpf)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		using IArchive archive = RageArchiveWrapper7.OpenRead(updateRpf);
		IArchiveDirectory archiveDirectory = archive.Root;
		string[] parts = "x64/levels/gta5/paths.rpf".Split('/');
		int i;
		for (i = 0; i < parts.Length - 1; i++)
		{
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return dictionary;
			}
		}
		if (!(archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile))
		{
			return dictionary;
		}
		using Stream stream = archiveBinaryFile.GetStream();
		using IArchive archive2 = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
		Collect(archive2.Root, "x64/levels/gta5/paths.rpf/", dictionary);
		return dictionary;
	}

	private static void Collect(IArchiveDirectory dir, string prefix, Dictionary<string, byte[]> res)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (GpsPathTransform.YndName.IsMatch(archiveFile.Name))
			{
				res[prefix + archiveFile.Name] = PatchCustomizationSupport.GetRealFileBytes(archiveFile);
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			Collect(archiveDirectory, prefix + archiveDirectory.Name + "/", res);
		}
	}

	public static Dictionary<string, byte[]>? ReadYndBases(string updateRpf, Store store)
	{
		Dictionary<string, byte[]> dictionary = ReadYnd(updateRpf);
		if (dictionary.Count == 0)
		{
			return null;
		}
		return dictionary.ToDictionary((KeyValuePair<string, byte[]> kv) => kv.Key, (KeyValuePair<string, byte[]> kv) => store.BaseFor(kv.Key, kv.Value), StringComparer.OrdinalIgnoreCase);
	}

	public static byte[]? SpliceMarkerIntoGfx(byte[] gfx, byte[] markerCell, out string? error)
	{
		error = null;
		try
		{
			byte[] array = MinimapBlipArtService.ReplaceBlipArt(MinimapMarkerService.Decompress(gfx), MinimapBlipArtService.GpsBlipExports, 64, 64, markerCell, out error, out var replaced);
			if (array == null || replaced == 0)
			{
				if (error == null)
				{
					error = "radar_waypoint не найден";
				}
				return null;
			}
			return array;
		}
		catch (Exception ex)
		{
			error = ex.Message;
			return null;
		}
	}

	private static string NormDataPath(string raw)
	{
		return raw.Trim().Replace('\\', '/');
	}

	private static string Text(string key, string ru, string? v = null)
	{
		string text = (Loc.Has(key) ? Loc.T(key) : ru);
		if (v != null)
		{
			return text.Replace("{v}", v);
		}
		return text;
	}

	public static (List<string> Inside, List<string> Outside) HudColourOverlays(byte[] contentXml)
	{
		List<string> list = new List<string>();
		List<string> list2 = new List<string>();
		string input = ZalazyService.DecodeText(contentXml);
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (Match item in FilesToEnable.Matches(input))
		{
			foreach (Match item2 in EnableItem.Matches(item.Groups[1].Value))
			{
				hashSet.Add(NormDataPath(item2.Groups[1].Value));
			}
		}
		foreach (Match item3 in DataFileItem.Matches(input))
		{
			string value = item3.Groups[2].Value;
			if (!value.Contains("HUDCOLOR_FILE", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string text = NormDataPath(item3.Groups[1].Value);
			if (DisabledTrue.IsMatch(value) && !hashSet.Contains(text))
			{
				continue;
			}
			Match match4 = Regex.Match(text, "^([a-z0-9_]+):/(.*)$", RegexOptions.IgnoreCase);
			if (match4.Success && match4.Groups[1].Value.Equals("update", StringComparison.OrdinalIgnoreCase))
			{
				string text2 = match4.Groups[2].Value.Replace("%PLATFORM%", "x64", StringComparison.OrdinalIgnoreCase).Trim('/');
				if (text2.Length > 0 && !list.Contains(text2, StringComparer.OrdinalIgnoreCase))
				{
					list.Add(text2);
				}
			}
			else if (!list2.Contains(text, StringComparer.OrdinalIgnoreCase))
			{
				list2.Add(text);
			}
		}
		return (Inside: list, Outside: list2);
	}

	private static (List<string> Ytd, List<string> Gfx) FindMinimapFiles(string updateRpf)
	{
		List<string> res = new List<string>();
		List<string> gfx = new List<string>();
		using (IArchive archive = RageArchiveWrapper7.OpenRead(updateRpf))
		{
			Walk(archive.Root, "", 0);
			return (Ytd: res, Gfx: gfx);
		}
		void Walk(IArchiveDirectory dir, string prefix, int depth)
		{
			if (depth <= 8)
			{
				IArchiveFile[] files = dir.GetFiles();
				foreach (IArchiveFile archiveFile in files)
				{
					if (archiveFile.Name.Equals("minimap.ytd", StringComparison.OrdinalIgnoreCase))
					{
						res.Add(prefix + archiveFile.Name);
					}
					else if (archiveFile.Name.Equals("minimap.gfx", StringComparison.OrdinalIgnoreCase))
					{
						gfx.Add(prefix + archiveFile.Name);
					}
					else if (archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) && archiveFile is IArchiveBinaryFile archiveBinaryFile && !archiveFile.Name.Equals("paths.rpf", StringComparison.OrdinalIgnoreCase))
					{
						try
						{
							using Stream stream = archiveBinaryFile.GetStream();
							using IArchive archive2 = RageArchiveWrapper7.Open(stream, archiveFile.Name, leaveOpen: true);
							Walk(archive2.Root, prefix + archiveFile.Name + "/", depth + 1);
						}
						catch
						{
						}
					}
				}
				IArchiveDirectory[] directories = dir.GetDirectories();
				foreach (IArchiveDirectory archiveDirectory in directories)
				{
					Walk(archiveDirectory, prefix + archiveDirectory.Name + "/", depth);
				}
			}
		}
	}

	public static Targets FindTargets(string updateRpf, Store? store = null)
	{
		FileInfo fileInfo = new FileInfo(updateRpf);
		string text = $"{Path.GetFullPath(updateRpf)}|{fileInfo.Length}|{fileInfo.LastWriteTimeUtc.Ticks}";
		List<string> list;
		List<string> list2;
		List<string> list3;
		List<string> list4;
		lock (TargetsLock)
		{
			(string, List<string>, List<string>, List<string>, List<string>)? targetsCache = _targetsCache;
			if (!targetsCache.HasValue)
			{
				goto IL_00c9;
			}
			(string, List<string>, List<string>, List<string>, List<string>) valueOrDefault = targetsCache.GetValueOrDefault();
			if (!(valueOrDefault.Item1 == text))
			{
				goto IL_00c9;
			}
			list = valueOrDefault.Item2;
			list2 = valueOrDefault.Item3;
			list3 = valueOrDefault.Item4;
			list4 = valueOrDefault.Item5;
			goto end_IL_0070;
			IL_00c9:
			list = new List<string>();
			list4 = new List<string>();
			try
			{
				(list, list4) = FindMinimapFiles(updateRpf);
			}
			catch
			{
			}
			list2 = new List<string>();
			list3 = new List<string>();
			try
			{
				if (PatchCustomizationSupport.ExtractManyFromArchive(updateRpf, new string[1] { "content.xml" }).TryGetValue("content.xml", out byte[] value))
				{
					(list2, list3) = HudColourOverlays(value);
				}
			}
			catch
			{
			}
			_targetsCache = (text, list, list2, list3, list4);
			end_IL_0070:;
		}
		StringComparer cmp = StringComparer.OrdinalIgnoreCase;
		List<string> list5 = Enumerable.Reverse(list2).ToList();
		if (!list5.Contains("common/data/ui/hudcolor.dat", cmp))
		{
			list5.Add("common/data/ui/hudcolor.dat");
		}
		List<string> list6 = list.Where((string p) => !MinimapGpsService.MarkerYtdPaths.Contains(p, cmp)).ToList();
		list6.AddRange(MinimapGpsService.MarkerYtdPaths);
		List<string> list7 = new List<string>(list4);
		if (store != null)
		{
			foreach (string item in store.Tracked)
			{
				if (item.EndsWith("minimap.ytd", StringComparison.OrdinalIgnoreCase) && !list6.Contains(item, cmp))
				{
					list6.Add(item);
				}
				else if (item.EndsWith("/minimap.gfx", StringComparison.OrdinalIgnoreCase) && !list7.Contains(item, cmp))
				{
					list7.Add(item);
				}
				else if (item.EndsWith(".dat", StringComparison.OrdinalIgnoreCase) && !item.StartsWith("x64/levels/gta5/paths.rpf/", StringComparison.OrdinalIgnoreCase) && !list5.Contains(item, cmp))
				{
					list5.Add(item);
				}
			}
		}
		List<string> warnings = list3.Select((string o) => Text("minimap.gpsHudColourOutside", "Сборка берёт цвета HUD из {v}, туда мы не пишем. Цвет метки в игре может остаться прежним.", o)).ToList();
		return new Targets(list5, list6.Distinct(cmp).ToList(), warnings, list7.Distinct(cmp).ToList());
	}

	public static Outcome Apply(string updateRpf, MinimapGps? gps, string storeDir, byte[]? markerCell, bool gfxRebuilt = false)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		WorldCoreShadow.Dry d = WorldOverlayShadow.GpsFilesBegin(updateRpf, gps, storeDir, markerCell, gfxRebuilt);
		List<string> notes = new List<string>();
		MinimapGps minimapGps = MinimapGpsService.Normalize(gps);
		Store store = new Store(storeDir);
		List<KeyValuePair<string, byte[]>> writes = new List<KeyValuePair<string, byte[]>>();
		List<Action<bool>> commits = new List<Action<bool>>();
		Targets targets = FindTargets(updateRpf, store);
		List<string> warnings = ((minimapGps?.MarkerColor != null) ? new List<string>(targets.Warnings) : new List<string>());
		IEnumerable<string> first = targets.HudColour.Concat(targets.MarkerYtd);
		IEnumerable<string> second;
		if (!gfxRebuilt)
		{
			IEnumerable<string> minimapGfx = targets.MinimapGfx;
			second = minimapGfx;
		}
		else
		{
			second = Enumerable.Empty<string>();
		}
		Dictionary<string, byte[]> dictionary = PatchCustomizationSupport.ExtractManyFromArchive(updateRpf, first.Concat(second));
		notes.Add($"[GPS] файлы цвета: {string.Join(", ", targets.HudColour.Where(dictionary.ContainsKey))}; значка: {string.Join(", ", targets.MarkerYtd.Where(dictionary.ContainsKey))}; minimap.gfx: {(gfxRebuilt ? "собран редактором" : string.Join(", ", targets.MinimapGfx.Where(dictionary.ContainsKey)))}");
		int num = 0;
		foreach (string p in targets.HudColour)
		{
			if (!dictionary.TryGetValue(p, out var value))
			{
				continue;
			}
			num++;
			string color = minimapGps?.MarkerColor;
			Plan(p, value, (color == null) ? null : ((Func<byte[], byte[]>)((byte[] b) =>
			{
				byte[] result = MinimapGpsService.PatchHudColour(b, color, out var lines);
				if (lines == 0)
				{
					notes.Add("[GPS] в " + p + " нет строк HUD_COLOUR_WAYPOINT, цвет метки не задан.");
				}
				return result;
			})));
		}
		if (num == 0 && minimapGps?.MarkerColor != null)
		{
			notes.Add("[GPS] hudcolor.dat не найден в update.rpf, цвет метки пропущен.");
			warnings.Add(Text("minimap.gpsNoHudColour", "Не нашли hudcolor.dat в игре, цвет метки не сменится."));
		}
		int num2 = 0;
		foreach (string p2 in targets.MarkerYtd)
		{
			if (!dictionary.TryGetValue(p2, out var value2))
			{
				continue;
			}
			num2++;
			Plan(p2, value2, (markerCell == null) ? null : ((Func<byte[], byte[]>)((byte[] b) =>
			{
				try
				{
					return MinimapGpsService.PatchMarkerSheet(b, markerCell);
				}
				catch (Exception ex2)
				{
					notes.Add("[GPS] значок метки не лёг в " + p2 + ": " + ex2.Message);
					warnings.Add(Text("minimap.gpsIconSkipped", "Значок метки не лёг в {v}, там останется прежний.", p2));
					return b;
				}
			})));
		}
		if (num2 == 0 && markerCell != null)
		{
			notes.Add("[GPS] minimap.ytd не найден, значок метки пропущен.");
			warnings.Add(Text("minimap.gpsNoMinimapYtd", "Не нашли minimap.ytd в игре, значок метки не сменится."));
		}
		if (gfxRebuilt)
		{
			foreach (string p3 in targets.MinimapGfx.Where(store.Tracks))
			{
				commits.Add((bool failed) =>
				{
					if (!failed)
					{
						store.Forget(p3);
					}
				});
			}
		}
		else
		{
			int num3 = 0;
			int gfxIcon = 0;
			foreach (string p4 in targets.MinimapGfx)
			{
				if (!dictionary.TryGetValue(p4, out var value3))
				{
					continue;
				}
				num3++;
				Plan(p4, value3, (markerCell == null) ? null : ((Func<byte[], byte[]>)((byte[] b) =>
				{
					byte[] array = SpliceMarkerIntoGfx(b, markerCell, out string error);
					if (array == null)
					{
						notes.Add("[GPS] значок метки не лёг в " + p4 + ": " + error);
						return b;
					}
					int num4 = gfxIcon;
					gfxIcon = num4 + 1;
					return array;
				})));
			}
			if (markerCell != null)
			{
				notes.Add($"[GPS] значок в minimap.gfx: копий {gfxIcon} из {num3}.");
			}
		}
		bool flag = minimapGps?.RouteMode == "short";
		bool flag2 = store.Tracked.Any((string text) => text.StartsWith("x64/levels/gta5/paths.rpf/", StringComparison.OrdinalIgnoreCase));
		if (flag | flag2)
		{
			Dictionary<string, byte[]> dictionary2 = ReadYnd(updateRpf);
			if (dictionary2.Count == 0)
			{
				if (flag)
				{
					notes.Add("[GPS] в update.rpf нет paths.rpf с nodes*.ynd, режим «Короче» пропущен.");
				}
			}
			else
			{
				Dictionary<string, byte[]> ynd = dictionary2.ToDictionary((KeyValuePair<string, byte[]> kv) => kv.Key, (KeyValuePair<string, byte[]> kv) => store.BaseFor(kv.Key, kv.Value), StringComparer.OrdinalIgnoreCase);
				Dictionary<string, byte[]> dictionary3 = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
				if (flag)
				{
					GpsPathTransform.Graph g = GpsPathTransform.Build(ynd);
					GpsPathTransform.Flags f = GpsPathTransform.Short(g, minimapGps.RouteKeepClosed);
					(int Nodes, int Links) tuple = GpsPathTransform.CountChanges(g, f);
					int item = tuple.Nodes;
					int item2 = tuple.Links;
					dictionary3 = GpsPathTransform.Write(g, f);
					notes.Add($"[GPS] «Короче»: узлов {item:N0}, связей {item2:N0}, файлов {dictionary3.Count} из {dictionary2.Count}.");
				}
				foreach (KeyValuePair<string, byte[]> item3 in dictionary2)
				{
					Plan(item3.Key, item3.Value, dictionary3.TryGetValue(item3.Key, out var nb) ? ((Func<byte[], byte[]>)((byte[] _) => nb)) : null);
				}
			}
		}
		int appliedCount = 0;
		bool flag3 = true;
		if (writes.Count > 0)
		{
			WorldCoreShadow.Settle();
			flag3 = PatchCustomizationSupport.ReplaceFilesInLiveArchive(updateRpf, writes, out appliedCount, out List<string> skippedPaths);
			foreach (string item4 in skippedPaths)
			{
				notes.Add("[GPS] файл не найден при записи: " + item4);
			}
			if (appliedCount == 0)
			{
				WorldOverlayShadow.GpsFilesFinish(d, writes, warnings.Count, "файлы GPS не записались", stopwatch.ElapsedMilliseconds);
				return new Outcome(Ok: false, 0, "файлы GPS не записались", notes, ChecksumOk: false, warnings);
			}
		}
		WorldOverlayShadow.GpsFilesFinish(d, writes, warnings.Count, null, stopwatch.ElapsedMilliseconds);
		foreach (Action<bool> item5 in commits)
		{
			item5(!flag3);
		}
		try
		{
			store.Flush();
		}
		catch (Exception ex)
		{
			notes.Add("[GPS] база не сохранилась: " + ex.Message);
		}
		return new Outcome(flag3, appliedCount, flag3 ? null : "перешифровка архива не удалась", notes, flag3, warnings);
		void Plan(string path, byte[] live, Func<byte[], byte[]>? transform)
		{
			byte[] array = store.BaseFor(path, live);
			bool wasOurs = store.LiveIsOurs(path, live);
			string liveSha = Store.Sha(live);
			byte[] target = transform?.Invoke(array);
			if (target != null && target.AsSpan().SequenceEqual(array))
			{
				target = null;
			}
			if (target == null)
			{
				if (wasOurs && !array.AsSpan().SequenceEqual(live))
				{
					writes.Add(new KeyValuePair<string, byte[]>(path, array));
				}
				commits.Add((bool failed) =>
				{
					if (!failed)
					{
						store.Forget(path);
					}
				});
			}
			else
			{
				if (!target.AsSpan().SequenceEqual(live))
				{
					writes.Add(new KeyValuePair<string, byte[]>(path, target));
				}
				byte[] b = array;
				commits.Add((bool failed) =>
				{
					store.Save(path, b, target, (failed & wasOurs) ? liveSha : null);
				});
			}
		}
	}
}
