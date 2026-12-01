using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.I18n;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundGameIndex
{
	public const uint CategoryPlayer = 1862763509u;

	public const uint CategoryOther = 840853377u;

	public const uint NullSound = 3817852694u;

	public const string OwnRelPrefix = "mgsnd";

	public const string OwnWaveFolder = "dlc_mgsnd";

	public const string OwnWaveFolderPrefix = "dlc_mgsnd";

	private readonly Action<string>? _log;

	private readonly bool _trim;

	private readonly string? _stockSfxDir;

	private static readonly object CacheLock = new object();

	private static (string root, string fingerprint, GunSoundGameIndex index)? _cache;

	private static readonly Regex InfoSplit = new Regex("<Item\\s+type=\"(CWeaponInfo|CWeaponComponentSuppressorInfo)\"\\s*>", RegexOptions.Compiled);

	private readonly Dictionary<uint, double> _catDb = new Dictionary<uint, double>();

	public string GtaRoot { get; }

	public GunSoundIndexParts Parts { get; }

	public IReadOnlyList<string> DlcOrder { get; private set; } = Array.Empty<string>();

	public List<GunSoundRelSource> Rels { get; } = new List<GunSoundRelSource>();

	public Dictionary<uint, GunSoundRelEntry> Game { get; } = new Dictionary<uint, GunSoundRelEntry>();

	public Dictionary<uint, List<GunSoundRelEntry>> GameDefiners { get; } = new Dictionary<uint, List<GunSoundRelEntry>>();

	public Dictionary<uint, GunSoundRelEntry> Sounds { get; } = new Dictionary<uint, GunSoundRelEntry>();

	public Dictionary<string, GunSoundArchiveRef> Containers { get; } = new Dictionary<string, GunSoundArchiveRef>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, GunSoundArchiveRef> StockSfxContainers { get; } = new Dictionary<string, GunSoundArchiveRef>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, string> MissingSfxArchives { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public string? StockSfxDirectory => _stockSfxDir;

	public Dictionary<uint, string> ContainerByHash { get; } = new Dictionary<uint, string>();

	public Dictionary<string, GunSoundWeaponMeta> Weapons { get; } = new Dictionary<string, GunSoundWeaponMeta>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, (double Fire, double Wanting)> WeaponAnimRates { get; } = new Dictionary<string, (double, double)>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<uint, (double VolumeDb, uint Parent)> Categories { get; } = new Dictionary<uint, (double, uint)>();

	public HashSet<string> SuppressorComponents { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, GunSoundPackMeta> PackMetas { get; } = new Dictionary<string, GunSoundPackMeta>(StringComparer.OrdinalIgnoreCase);

	public List<string> Log { get; } = new List<string>();

	public static Func<string?>? StockSfxDir { get; set; }

	public static bool IsOwnRelName(string? fileName)
	{
		return Path.GetFileName(fileName ?? "").StartsWith("mgsnd", StringComparison.OrdinalIgnoreCase);
	}

	public static bool IsOwnWaveFolder(string? folder)
	{
		return (folder ?? "").StartsWith("dlc_mgsnd", StringComparison.OrdinalIgnoreCase);
	}

	private GunSoundGameIndex(string gtaRoot, GunSoundIndexParts parts, Action<string>? log, bool trim, string? stockSfxDir)
	{
		GtaRoot = Path.GetFullPath(gtaRoot);
		Parts = parts;
		_log = log;
		_trim = trim;
		_stockSfxDir = (string.IsNullOrWhiteSpace(stockSfxDir) ? null : Path.GetFullPath(stockSfxDir));
	}

	private void L(string s)
	{
		Log.Add(s);
		_log?.Invoke(s);
	}

	private bool Want(GunSoundIndexParts p)
	{
		return (Parts & p) != 0;
	}

	public static GunSoundGameIndex Build(string gtaRoot, GunSoundIndexParts parts = GunSoundIndexParts.All, Action<string>? log = null, bool trimMemory = false, string? stockSfxDir = null)
	{
		if (string.IsNullOrWhiteSpace(gtaRoot) || !Directory.Exists(gtaRoot))
		{
			throw new DirectoryNotFoundException(Loc.T("error.gunSounds.gtaFolderNotFoundAt", ("path", gtaRoot)));
		}
		if (!File.Exists(Path.Combine(gtaRoot, "update", "update.rpf")))
		{
			throw new FileNotFoundException(Loc.T("error.gunSounds.noUpdateRpfInGta"), Path.Combine(gtaRoot, "update", "update.rpf"));
		}
		GunSoundKeys.Ensure();
		GunSoundGameIndex gunSoundGameIndex = new GunSoundGameIndex(gtaRoot, parts, log, trimMemory, stockSfxDir);
		gunSoundGameIndex.Scan();
		return gunSoundGameIndex;
	}

	public static GunSoundGameIndex GetCached(string gtaRoot, Action<string>? log = null)
	{
		string fullPath = Path.GetFullPath(gtaRoot);
		string stockSfxDir = null;
		try
		{
			stockSfxDir = StockSfxDir?.Invoke();
		}
		catch
		{
		}
		string text = Fingerprint(fullPath, stockSfxDir);
		lock (CacheLock)
		{
			(string, string, GunSoundGameIndex)? cache = _cache;
			if (cache.HasValue)
			{
				(string, string, GunSoundGameIndex) valueOrDefault = cache.GetValueOrDefault();
				if (valueOrDefault.Item1.Equals(fullPath, StringComparison.OrdinalIgnoreCase) && valueOrDefault.Item2 == text)
				{
					return valueOrDefault.Item3;
				}
			}
			GunSoundGameIndex gunSoundGameIndex = Build(fullPath, GunSoundIndexParts.Game | GunSoundIndexParts.Sounds | GunSoundIndexParts.Containers, log, trimMemory: true, stockSfxDir);
			_cache = (fullPath, text, gunSoundGameIndex);
			return gunSoundGameIndex;
		}
	}

	public static void ClearCache()
	{
		lock (CacheLock)
		{
			_cache = null;
		}
	}

	internal static string Fingerprint(string root, string? stockSfxDir = null)
	{
		StringBuilder sb = new StringBuilder();
		Add(Path.Combine(root, "update", "update.rpf"));
		Add(Path.Combine(root, "x64", "audio", "audio_rel.rpf"));
		foreach (string item in SafeFiles(root, "x64*.rpf", SearchOption.TopDirectoryOnly))
		{
			Add(item);
		}
		foreach (string item2 in SafeFiles(Path.Combine(root, "x64", "audio", "sfx"), "*.rpf", SearchOption.TopDirectoryOnly))
		{
			Add(item2);
		}
		foreach (string item3 in SafeFiles(Path.Combine(root, "update", "x64", "dlcpacks"), "*.rpf", SearchOption.AllDirectories))
		{
			Add(item3);
		}
		if (!string.IsNullOrWhiteSpace(stockSfxDir))
		{
			sb.Append("stock|");
			foreach (string item4 in SafeFiles(stockSfxDir, "*.rpf", SearchOption.TopDirectoryOnly))
			{
				Add(item4);
			}
		}
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
		void Add(string p)
		{
			try
			{
				FileInfo fileInfo = new FileInfo(p);
				if (fileInfo.Exists)
				{
					sb.Append(p).Append('|').Append(fileInfo.Length)
						.Append('|')
						.Append(fileInfo.LastWriteTimeUtc.Ticks)
						.Append('\n');
				}
			}
			catch
			{
			}
		}
	}

	private static IEnumerable<string> SafeFiles(string dir, string pattern, SearchOption opt)
	{
		try
		{
			if (!Directory.Exists(dir))
			{
				return Array.Empty<string>();
			}
			return Directory.GetFiles(dir, pattern, opt).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase).ToArray();
		}
		catch
		{
			return Array.Empty<string>();
		}
	}

	private string Rel(string disk)
	{
		return Path.GetRelativePath(GtaRoot, disk).Replace('\\', '/');
	}

	private void Scan()
	{
		string text = Path.Combine(GtaRoot, "update", "update.rpf");
		using RageArchiveWrapper7 rageArchiveWrapper = GunSoundArchives.OpenRead(text);
		IArchiveDirectory root = rageArchiveWrapper.Root;
		string text2 = ((root != null) ? GunSoundArchives.TryReadText(root, "common/data/dlclist.xml") : null);
		if (text2 == null)
		{
			throw new InvalidDataException(Loc.T("error.gunSounds.noDlclist"));
		}
		DlcOrder = ParseDlcList(text2);
		L($"dlclist: {DlcOrder.Count} паков");
		if (Want(GunSoundIndexParts.Game) || Want(GunSoundIndexParts.Sounds))
		{
			ScanBaseRels(rageArchiveWrapper, text);
		}
		if (Want(GunSoundIndexParts.Sounds))
		{
			LoadCategories(rageArchiveWrapper);
		}
		if (Want(GunSoundIndexParts.Containers))
		{
			ScanBaseContainers(rageArchiveWrapper, text);
		}
		if (Want(GunSoundIndexParts.Weapons))
		{
			string text3 = Path.Combine(GtaRoot, "common.rpf");
			if (File.Exists(text3))
			{
				try
				{
					using RageArchiveWrapper7 rageArchiveWrapper2 = GunSoundArchives.OpenRead(text3);
					ScanMetaDir(rageArchiveWrapper2.Root, "data/ai", Rel(text3));
				}
				catch (Exception ex)
				{
					L("common.rpf: " + ex.Message);
				}
			}
			ScanMetaDir(rageArchiveWrapper.Root, "common/data/ai", "update/update.rpf");
		}
		Dictionary<string, (string, string, List<string>)> dictionary = FindPlatformPacks();
		for (int i = 0; i < DlcOrder.Count; i++)
		{
			string text4 = DlcOrder[i];
			bool flag = text4.StartsWith("platform:", StringComparison.Ordinal);
			string text5;
			if (!flag)
			{
				text5 = text4;
			}
			else
			{
				string text6 = text4;
				int length = "platform:".Length;
				text5 = text6.Substring(length, text6.Length - length);
			}
			string text7 = text5;
			if (flag)
			{
				if (!dictionary.TryGetValue(text7, out var value))
				{
					L($"dlclist #{i} {text4}: не найден ни в одном x64*.rpf");
					continue;
				}
				foreach (string item in value.Item3)
				{
					ScanPackArchive(i, text7, value.Item1, value.Item2 + "/" + item);
				}
			}
			else
			{
				string text8 = Path.Combine(GtaRoot, "update", "x64", "dlcpacks", text7);
				if (!Directory.Exists(text8))
				{
					L($"dlclist #{i} {text4}: папки нет");
					continue;
				}
				foreach (string item2 in SafeFiles(text8, "*.rpf", SearchOption.TopDirectoryOnly))
				{
					ScanPackArchive(i, text7, item2, "");
				}
			}
			if (Want(GunSoundIndexParts.Weapons))
			{
				ScanMetaDir(rageArchiveWrapper.Root, "dlc_patch/" + text7 + "/common/data/ai", "update/update.rpf");
			}
		}
		foreach (string item3 in StockSfxContainers.Keys.ToList())
		{
			if (!Containers.TryGetValue(item3, out GunSoundArchiveRef value2) || !string.Equals(value2.ArchiveRel, StockSfxContainers[item3].ArchiveRel, StringComparison.OrdinalIgnoreCase))
			{
				StockSfxContainers.Remove(item3);
				L(item3 + ": банк перекрыт в " + (Containers.TryGetValue(item3, out GunSoundArchiveRef value3) ? (value3.ArchiveRel + "::" + value3.Inner) : "?") + " - стоковая копия не нужна");
			}
		}
		foreach (string key in Containers.Keys)
		{
			ContainerByHash[JenkHash.GenHash(key.ToLowerInvariant())] = key.ToLowerInvariant();
		}
		L($"rel {Rels.Count}, dat151 {Game.Count}, dat54 {Sounds.Count}, банков {Containers.Count}, стволов {Weapons.Count}, глушителей {SuppressorComponents.Count}");
	}

	internal static List<string> ParseDlcList(string xml)
	{
		return (from m in Regex.Matches(xml, "<Item>\\s*(platform|dlcpacks):[\\\\/]+(?:dlcPacks[\\\\/]+)?([^\\\\/<]+)[\\\\/]*\\s*</Item>", RegexOptions.IgnoreCase)
			select (m.Groups[1].Value.Equals("platform", StringComparison.OrdinalIgnoreCase) ? "platform:" : "") + m.Groups[2].Value.Trim().ToLowerInvariant()).ToList();
	}

	private void ScanBaseRels(RageArchiveWrapper7 update, string updatePath)
	{
		Dictionary<string, (int, string, GunSoundArchiveRef, byte[])> dictionary = new Dictionary<string, (int, string, GunSoundArchiveRef, byte[])>(StringComparer.OrdinalIgnoreCase);
		string text = Path.Combine(GtaRoot, "x64", "audio", "audio_rel.rpf");
		if (File.Exists(text))
		{
			try
			{
				using RageArchiveWrapper7 rageArchiveWrapper = GunSoundArchives.OpenRead(text);
				foreach (var (inner, archiveFile) in GunSoundArchives.List(rageArchiveWrapper.Root))
				{
					if (IsWantedRel(archiveFile.Name))
					{
						dictionary[archiveFile.Name] = (-2, "(audio_rel)", new GunSoundArchiveRef(text, Rel(text), inner), GunSoundArchives.Read(archiveFile));
					}
				}
			}
			catch (Exception ex)
			{
				L("audio_rel.rpf: " + ex.Message);
			}
		}
		string[] array = new string[2] { "x64/audio/config", "x64/audio" };
		foreach (string text2 in array)
		{
			IArchiveDirectory archiveDirectory = GunSoundArchives.Dir(update.Root, text2);
			if (archiveDirectory == null)
			{
				continue;
			}
			IArchiveFile[] files = archiveDirectory.GetFiles();
			foreach (IArchiveFile archiveFile2 in files)
			{
				if (IsWantedRel(archiveFile2.Name))
				{
					dictionary[archiveFile2.Name] = (-1, "(update)", new GunSoundArchiveRef(updatePath, "update/update.rpf", text2 + "/" + archiveFile2.Name), GunSoundArchives.Read(archiveFile2));
				}
			}
		}
		foreach (KeyValuePair<string, (int, string, GunSoundArchiveRef, byte[])> item in dictionary.OrderBy((KeyValuePair<string, (int order, string pack, GunSoundArchiveRef where, byte[] bytes)> k) => k.Value.order).ThenBy((KeyValuePair<string, (int order, string pack, GunSoundArchiveRef where, byte[] bytes)> k) => k.Key.StartsWith("dlc", StringComparison.OrdinalIgnoreCase) ? 1 : 0).ThenBy((KeyValuePair<string, (int order, string pack, GunSoundArchiveRef where, byte[] bytes)> k) => k.Key, StringComparer.OrdinalIgnoreCase))
		{
			AddRel(item.Value.Item1, item.Value.Item2, item.Value.Item3, item.Value.Item4);
		}
	}

	private bool IsWantedRel(string fileName)
	{
		string text = fileName.ToLowerInvariant();
		if (!text.EndsWith(".rel"))
		{
			return false;
		}
		if (IsOwnRelName(text))
		{
			return false;
		}
		if (text.Contains(".dat151"))
		{
			return Want(GunSoundIndexParts.Game);
		}
		if (text.Contains(".dat54"))
		{
			return Want(GunSoundIndexParts.Sounds);
		}
		return false;
	}

	private void AddRel(int order, string pack, GunSoundArchiveRef where, byte[] bytes, string? packInner = null, GunSoundPackMeta? meta = null)
	{
		RelFile relFile;
		try
		{
			relFile = new RelFile();
			relFile.Load(bytes, new RpfBinaryFileEntry
			{
				Name = Path.GetFileName(where.Inner)
			});
		}
		catch (Exception ex)
		{
			L($"rel не разобран {where.ArchiveRel}::{where.Inner}: {ex.Message}");
			return;
		}
		bool flag = relFile.RelType == RelDatFileType.Dat54DataEntries;
		bool flag2 = relFile.RelType == RelDatFileType.Dat151;
		if (!flag && !flag2)
		{
			return;
		}
		if (_trim)
		{
			relFile.RawFileData = null;
			relFile.DataBlock = null;
		}
		GunSoundRelSource gunSoundRelSource = new GunSoundRelSource
		{
			Order = order,
			Pack = pack,
			Where = where,
			Rel = relFile,
			PackInner = (packInner ?? where.Inner),
			PackMeta = meta
		};
		Rels.Add(gunSoundRelSource);
		if (relFile.RelDatas == null)
		{
			return;
		}
		RelData[] relDatas = relFile.RelDatas;
		foreach (RelData relData in relDatas)
		{
			if (relData == null)
			{
				continue;
			}
			GunSoundRelEntry gunSoundRelEntry = new GunSoundRelEntry(gunSoundRelSource, relData);
			if (flag)
			{
				Sounds[relData.NameHash] = gunSoundRelEntry;
				continue;
			}
			Game[relData.NameHash] = gunSoundRelEntry;
			if (!GameDefiners.TryGetValue(relData.NameHash, out List<GunSoundRelEntry> value))
			{
				value = (GameDefiners[relData.NameHash] = new List<GunSoundRelEntry>());
			}
			value.Add(gunSoundRelEntry);
		}
	}

	private void ScanBaseContainers(RageArchiveWrapper7 update, string updatePath)
	{
		string text = Path.Combine(GtaRoot, "x64", "audio", "sfx");
		foreach (string item in SafeFiles(text, "*.rpf", SearchOption.TopDirectoryOnly))
		{
			try
			{
				using RageArchiveWrapper7 rageArchiveWrapper = GunSoundArchives.OpenRead(item);
				string text2 = Path.GetFileNameWithoutExtension(item).ToLowerInvariant();
				foreach (var (inner, archiveFile) in GunSoundArchives.List(rageArchiveWrapper.Root))
				{
					if (archiveFile.Name.EndsWith(".awc", StringComparison.OrdinalIgnoreCase))
					{
						Containers[text2 + "/" + Path.GetFileNameWithoutExtension(archiveFile.Name).ToLowerInvariant()] = new GunSoundArchiveRef(item, Rel(item), inner);
					}
				}
			}
			catch (Exception ex)
			{
				L(Rel(item) + ": " + ex.Message);
			}
			ScanStockSfx(item);
		}
		ScanMissingSfxFromStock(text);
		IArchiveDirectory archiveDirectory = GunSoundArchives.Dir(update.Root, "x64/audio/sfx");
		if (archiveDirectory == null)
		{
			return;
		}
		IArchiveDirectory[] directories = archiveDirectory.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory2 in directories)
		{
			if (IsOwnWaveFolder(archiveDirectory2.Name))
			{
				continue;
			}
			IArchiveFile[] files = archiveDirectory2.GetFiles();
			foreach (IArchiveFile archiveFile2 in files)
			{
				if (archiveFile2.Name.EndsWith(".awc", StringComparison.OrdinalIgnoreCase))
				{
					Containers[archiveDirectory2.Name.ToLowerInvariant() + "/" + Path.GetFileNameWithoutExtension(archiveFile2.Name).ToLowerInvariant()] = new GunSoundArchiveRef(updatePath, "update/update.rpf", "x64/audio/sfx/" + archiveDirectory2.Name + "/" + archiveFile2.Name);
				}
			}
		}
	}

	private void ScanStockSfx(string liveRpf)
	{
		if (_stockSfxDir == null)
		{
			return;
		}
		string text = Path.Combine(_stockSfxDir, Path.GetFileName(liveRpf));
		try
		{
			if (!File.Exists(text) || string.Equals(Path.GetFullPath(text), Path.GetFullPath(liveRpf), StringComparison.OrdinalIgnoreCase))
			{
				return;
			}
			using RageArchiveWrapper7 rageArchiveWrapper = GunSoundArchives.OpenRead(text);
			string text2 = Path.GetFileNameWithoutExtension(liveRpf).ToLowerInvariant();
			List<string> list = new List<string>();
			foreach (var (inner, archiveFile) in GunSoundArchives.List(rageArchiveWrapper.Root))
			{
				if (archiveFile.Name.EndsWith(".awc", StringComparison.OrdinalIgnoreCase))
				{
					string text3 = text2 + "/" + Path.GetFileNameWithoutExtension(archiveFile.Name).ToLowerInvariant();
					if (!Containers.ContainsKey(text3))
					{
						Containers[text3] = new GunSoundArchiveRef(liveRpf, Rel(liveRpf), inner);
						StockSfxContainers[text3] = new GunSoundArchiveRef(text, Rel(liveRpf), inner);
						list.Add(text3);
					}
				}
			}
			if (list.Count > 0)
			{
				L($"{Rel(liveRpf)}: нет банков {list.Count} ({string.Join(", ", list.Take(8))}) - берём из стоковой копии");
			}
		}
		catch (Exception ex)
		{
			L("стоковая копия " + Path.GetFileName(liveRpf) + ": " + ex.Message);
		}
	}

	private void ScanMissingSfxFromStock(string sfxDir)
	{
		if (_stockSfxDir == null)
		{
			return;
		}
		foreach (string item in SafeFiles(_stockSfxDir, "*.rpf", SearchOption.TopDirectoryOnly))
		{
			string text = Path.Combine(sfxDir, Path.GetFileName(item));
			try
			{
				if (File.Exists(text))
				{
					continue;
				}
				using RageArchiveWrapper7 rageArchiveWrapper = GunSoundArchives.OpenRead(item);
				string text2 = Path.GetFileNameWithoutExtension(item).ToLowerInvariant();
				int num = 0;
				foreach (var (inner, archiveFile) in GunSoundArchives.List(rageArchiveWrapper.Root))
				{
					if (archiveFile.Name.EndsWith(".awc", StringComparison.OrdinalIgnoreCase))
					{
						string key = text2 + "/" + Path.GetFileNameWithoutExtension(archiveFile.Name).ToLowerInvariant();
						if (!Containers.ContainsKey(key))
						{
							Containers[key] = new GunSoundArchiveRef(text, Rel(text), inner);
							StockSfxContainers[key] = new GunSoundArchiveRef(item, Rel(text), inner);
							num++;
						}
					}
				}
				if (num != 0)
				{
					MissingSfxArchives[Path.GetFileName(item)] = item;
					L($"{Rel(text)}: архива нет в игре - банков {num} берём из стоковой копии");
				}
			}
			catch (Exception ex)
			{
				L("стоковая копия " + Path.GetFileName(item) + ": " + ex.Message);
			}
		}
	}

	private Dictionary<string, (string disk, string dir, List<string> rpfs)> FindPlatformPacks()
	{
		Dictionary<string, (string, string, List<string>)> dictionary = new Dictionary<string, (string, string, List<string>)>(StringComparer.OrdinalIgnoreCase);
		if (!DlcOrder.Any((string x) => x.StartsWith("platform:", StringComparison.Ordinal)))
		{
			return dictionary;
		}
		List<string> list = (from p in SafeFiles(GtaRoot, "x64*.rpf", SearchOption.TopDirectoryOnly)
			orderby (!Path.GetFileName(p).Equals("x64w.rpf", StringComparison.OrdinalIgnoreCase)) ? 1 : 0
			select p).ToList();
		HashSet<string> hashSet = DlcOrder.Where((string x) => x.StartsWith("platform:", StringComparison.Ordinal)).Select((string x) =>
		{
			int length = "platform:".Length;
			return x.Substring(length, x.Length - length);
		}).ToHashSet(StringComparer.OrdinalIgnoreCase);
		foreach (string item2 in list)
		{
			if (hashSet.All(dictionary.ContainsKey))
			{
				break;
			}
			try
			{
				using RageArchiveWrapper7 rageArchiveWrapper = GunSoundArchives.OpenRead(item2);
				IArchiveDirectory archiveDirectory = GunSoundArchives.Dir(rageArchiveWrapper.Root, "dlcpacks");
				if (archiveDirectory == null)
				{
					continue;
				}
				IArchiveDirectory[] directories = archiveDirectory.GetDirectories();
				foreach (IArchiveDirectory archiveDirectory2 in directories)
				{
					if (hashSet.Contains(archiveDirectory2.Name) && !dictionary.ContainsKey(archiveDirectory2.Name))
					{
						List<string> item = (from f in archiveDirectory2.GetFiles()
							where f.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase)
							select f.Name).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase).ToList();
						dictionary[archiveDirectory2.Name] = (item2, "dlcpacks/" + archiveDirectory2.Name, item);
					}
				}
			}
			catch (Exception ex)
			{
				L(Path.GetFileName(item2) + ": " + ex.Message);
			}
		}
		return dictionary;
	}

	private void ScanPackArchive(int order, string pack, string disk, string nested)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = GunSoundArchives.OpenRead(disk);
			using GunSoundArchives.NestedHolder holder = new GunSoundArchives.NestedHolder();
			IArchiveDirectory archiveDirectory = ((nested.Length == 0) ? rageArchiveWrapper.Root : GunSoundArchives.OpenNestedRoot(rageArchiveWrapper.Root, nested, holder));
			if (archiveDirectory == null)
			{
				L(Rel(disk) + "::" + nested + ": вложенный архив не открылся");
				return;
			}
			string text = ((nested.Length == 0) ? "" : (nested + "/"));
			List<(GunSoundArchiveRef, byte[], string)> list = new List<(GunSoundArchiveRef, byte[], string)>();
			foreach (var item6 in GunSoundArchives.List(archiveDirectory))
			{
				string item = item6.path;
				IArchiveFile item2 = item6.file;
				string text2 = item2.Name.ToLowerInvariant();
				GunSoundArchiveRef gunSoundArchiveRef = new GunSoundArchiveRef(disk, Rel(disk), text + item);
				if (text2.EndsWith(".rel"))
				{
					if (IsWantedRel(item2.Name))
					{
						list.Add((gunSoundArchiveRef, GunSoundArchives.Read(item2), item));
					}
					else if (IsOwnRelName(text2))
					{
						L("пропущен наш файл " + gunSoundArchiveRef.ArchiveRel + "::" + gunSoundArchiveRef.Inner);
					}
				}
				else if (text2.EndsWith(".awc") && Want(GunSoundIndexParts.Containers))
				{
					string[] array = item.ToLowerInvariant().Split('/');
					if (array.Length >= 2)
					{
						string text3 = array[^2];
						if (IsOwnWaveFolder(text3))
						{
							L("пропущен наш банк " + gunSoundArchiveRef.ArchiveRel + "::" + gunSoundArchiveRef.Inner);
						}
						else
						{
							Containers[text3 + "/" + Path.GetFileNameWithoutExtension(text2)] = gunSoundArchiveRef;
						}
					}
				}
				else if (text2.StartsWith("weapon") && text2.EndsWith(".meta") && Want(GunSoundIndexParts.Weapons))
				{
					try
					{
						ParseWeaponMeta(GunSoundArchives.DecodeXmlText(GunSoundArchives.Read(item2)), gunSoundArchiveRef.ArchiveRel + "::" + gunSoundArchiveRef.Inner);
					}
					catch (Exception ex)
					{
						L($"meta {gunSoundArchiveRef.ArchiveRel}::{gunSoundArchiveRef.Inner}: {ex.Message}");
					}
				}
			}
			GunSoundPackMeta value = null;
			if (Want(GunSoundIndexParts.Game))
			{
				string text4 = GunSoundArchives.TryReadText(archiveDirectory, "setup2.xml");
				string text5 = GunSoundArchives.TryReadText(archiveDirectory, "content.xml");
				if (text4 != null || text5 != null)
				{
					value = GunSoundPackMeta.Parse(pack, text4, text5, L);
					PackMetas.TryAdd(pack, value);
				}
				else
				{
					PackMetas.TryGetValue(pack, out value);
				}
			}
			foreach (var item7 in list.OrderBy(((GunSoundArchiveRef, byte[], string) r) => r.Item1.Inner, StringComparer.OrdinalIgnoreCase))
			{
				GunSoundArchiveRef item3 = item7.Item1;
				byte[] item4 = item7.Item2;
				string item5 = item7.Item3;
				GunSoundPackMeta gunSoundPackMeta = value;
				if (gunSoundPackMeta != null && !gunSoundPackMeta.Lookup(item5).Listed && PackMetas.TryGetValue(pack, out GunSoundPackMeta value2))
				{
					gunSoundPackMeta = value2;
				}
				AddRel(order, pack, item3, item4, item5, gunSoundPackMeta);
			}
		}
		catch (Exception ex2)
		{
			L(Rel(disk) + ((nested.Length > 0) ? ("::" + nested) : "") + ": " + ex2.Message);
		}
	}

	public GunSoundDefiner DescribeDefiner(GunSoundRelSource src)
	{
		GunSoundDefiner gunSoundDefiner = new GunSoundDefiner
		{
			Kind = "base",
			Pack = src.Pack,
			DlcOrder = src.Order
		};
		if (src.Order < 0)
		{
			return gunSoundDefiner;
		}
		bool num = src.Order < DlcOrder.Count && DlcOrder[src.Order].StartsWith("platform:", StringComparison.Ordinal);
		GunSoundPackMeta packMeta = src.PackMeta;
		if (packMeta != null)
		{
			gunSoundDefiner.SetupOrder = packMeta.SetupOrder;
			(string? ChangeSet, string? Group, bool Listed, bool Disabled) tuple = packMeta.Lookup(src.PackInner);
			string item = tuple.ChangeSet;
			string item2 = tuple.Group;
			gunSoundDefiner.ChangeSet = item;
			gunSoundDefiner.Group = item2;
		}
		if (num)
		{
			return gunSoundDefiner;
		}
		if (packMeta != null && packMeta.Type.Equals("EXTRACONTENT_COMPAT_PACK", StringComparison.OrdinalIgnoreCase))
		{
			gunSoundDefiner.Kind = "compat";
		}
		else
		{
			gunSoundDefiner.Kind = "level";
			if (packMeta == null || !packMeta.Type.Equals("EXTRACONTENT_LEVEL_PACK", StringComparison.OrdinalIgnoreCase))
			{
				L(src.Pack + ": тип пака «" + packMeta?.Type + "» не распознан - считаю level");
			}
		}
		return gunSoundDefiner;
	}

	private void ScanMetaDir(IArchiveDirectory root, string dirPath, string archiveRel)
	{
		IArchiveDirectory archiveDirectory = GunSoundArchives.Dir(root, dirPath);
		if (archiveDirectory == null)
		{
			return;
		}
		foreach (IArchiveFile item in archiveDirectory.GetFiles().OrderBy((IArchiveFile f) => f.Name, StringComparer.OrdinalIgnoreCase))
		{
			string text = item.Name.ToLowerInvariant();
			if (text.StartsWith("weapon") && text.EndsWith(".meta"))
			{
				try
				{
					ParseWeaponMeta(GunSoundArchives.DecodeXmlText(GunSoundArchives.Read(item)), archiveRel + "::" + dirPath + "/" + item.Name);
				}
				catch (Exception ex)
				{
					L($"meta {archiveRel}::{dirPath}/{item.Name}: {ex.Message}");
				}
			}
		}
	}

	private void SetSuppressor(string name, bool silences)
	{
		if (silences)
		{
			SuppressorComponents.Add(name);
		}
		else
		{
			SuppressorComponents.Remove(name);
		}
	}

	internal void ParseWeaponMeta(string text, string source)
	{
		XDocument xDocument = null;
		try
		{
			xDocument = XDocument.Parse(text);
		}
		catch
		{
		}
		if (xDocument?.Root?.Name.LocalName == "CWeaponAnimationsSets")
		{
			ParseWeaponAnimations(xDocument);
			return;
		}
		if (xDocument != null)
		{
			foreach (XElement item in xDocument.Descendants("Item"))
			{
				string text2 = (string?)item.Attribute("type");
				if (text2 == "CWeaponComponentSuppressorInfo")
				{
					string text3 = item.Element("Name")?.Value.Trim();
					string a = (string?)item.Element("ShouldSilence")?.Attribute("value");
					if (!string.IsNullOrEmpty(text3))
					{
						SetSuppressor(text3, !string.Equals(a, "false", StringComparison.OrdinalIgnoreCase));
					}
				}
				else if (text2 == "CWeaponInfo")
				{
					string text4 = item.Element("Name")?.Value.Trim();
					if (!string.IsNullOrEmpty(text4) && text4.StartsWith("WEAPON_", StringComparison.OrdinalIgnoreCase))
					{
						double? timeBetweenShots = null;
						string text5 = (string?)item.Element("TimeBetweenShots")?.Attribute("value");
						if (text5 != null && double.TryParse(text5, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
						{
							timeBetweenShots = result;
						}
						List<string> attachComponents = item.Element("AttachPoints")?.Elements("Item").SelectMany((XElement ap) => ap.Element("Components")?.Elements("Item") ?? Enumerable.Empty<XElement>()).Select((XElement c) => c.Element("Name")?.Value.Trim() ?? "")
							.Where((string c) => c.Length > 0)
							.ToList() ?? new List<string>();
						Weapons[text4.ToUpperInvariant()] = new GunSoundWeaponMeta
						{
							Name = text4.ToUpperInvariant(),
							Audio = (item.Element("Audio")?.Value.Trim() ?? ""),
							TimeBetweenShots = timeBetweenShots,
							WeaponFlags = (item.Element("WeaponFlags")?.Value.Trim() ?? ""),
							AttachComponents = attachComponents,
							Source = source
						};
					}
				}
			}
			return;
		}
		string[] array = InfoSplit.Split(text);
		for (int num = 1; num + 1 < array.Length; num += 2)
		{
			string text6 = array[num];
			string input = array[num + 1];
			Match match = Regex.Match(input, "<Name>\\s*([A-Za-z0-9_]+)\\s*</Name>");
			if (!match.Success)
			{
				continue;
			}
			if (text6 == "CWeaponComponentSuppressorInfo")
			{
				SetSuppressor(match.Groups[1].Value, !Regex.IsMatch(input, "<ShouldSilence\\s+value=\"false\"", RegexOptions.IgnoreCase));
			}
			else if (match.Groups[1].Value.StartsWith("WEAPON_", StringComparison.OrdinalIgnoreCase))
			{
				Match match2 = Regex.Match(input, "<Audio>\\s*([A-Za-z0-9_]*)\\s*</Audio>");
				Match match3 = Regex.Match(input, "<TimeBetweenShots\\s+value=\"([^\"]+)\"");
				Match match4 = Regex.Match(input, "<WeaponFlags>([^<]*)</WeaponFlags>");
				Match match5 = Regex.Match(input, "<AttachPoints>(.*?)</AttachPoints>", RegexOptions.Singleline);
				List<string> attachComponents2 = (match5.Success ? (from m in Regex.Matches(match5.Groups[1].Value, "<Name>\\s*([A-Za-z0-9_]+)\\s*</Name>")
					select m.Groups[1].Value).ToList() : new List<string>());
				double? timeBetweenShots2 = ((match3.Success && double.TryParse(match3.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result2)) ? new double?(result2) : ((double?)null));
				Weapons[match.Groups[1].Value.ToUpperInvariant()] = new GunSoundWeaponMeta
				{
					Name = match.Groups[1].Value.ToUpperInvariant(),
					Audio = (match2.Success ? match2.Groups[1].Value : ""),
					TimeBetweenShots = timeBetweenShots2,
					WeaponFlags = (match4.Success ? match4.Groups[1].Value.Trim() : ""),
					AttachComponents = attachComponents2,
					Source = source
				};
			}
		}
	}

	private void ParseWeaponAnimations(XDocument doc)
	{
		string[] array = new string[2] { "Default", "MP_F_Freemode" };
		foreach (string set in array)
		{
			foreach (XElement item2 in (doc.Root.Element("WeaponAnimationsSets")?.Elements("Item").FirstOrDefault((XElement x) => (string?)x.Attribute("key") == set))?.Element("WeaponAnimations")?.Elements("Item") ?? Enumerable.Empty<XElement>())
			{
				XElement wa = item2;
				string text = (string?)wa.Attribute("key");
				if (string.IsNullOrEmpty(text) || !text.StartsWith("WEAPON_", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				double? num = Val("AnimFireRateModifier");
				double? num2 = Val("AnimWantingToShootFireRateModifier");
				if (num.HasValue || num2.HasValue)
				{
					(double, double) tuple = (WeaponAnimRates.TryGetValue(text, out (double, double) value) ? value : (1.0, -1.0));
					Dictionary<string, (double Fire, double Wanting)> weaponAnimRates = WeaponAnimRates;
					string key = text.ToUpperInvariant();
					double? num3 = num;
					double item;
					if (!num3.HasValue)
					{
						(item, _) = tuple;
					}
					else
					{
						item = num3.GetValueOrDefault();
					}
					weaponAnimRates[key] = (item, num2 ?? tuple.Item2);
				}
				double? Val(string n)
				{
					if (!double.TryParse((string?)wa.Element(n)?.Attribute("value"), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
					{
						return null;
					}
					return result;
				}
			}
		}
	}

	public int HoldIntervalMs(string weaponName)
	{
		if (Weapons.TryGetValue(weaponName, out GunSoundWeaponMeta value))
		{
			double? timeBetweenShots = value.TimeBetweenShots;
			if (timeBetweenShots.HasValue)
			{
				double valueOrDefault = timeBetweenShots.GetValueOrDefault();
				if (!(valueOrDefault <= 0.0))
				{
					double num = valueOrDefault * 1000.0;
					if (!value.IsAutomatic && WeaponAnimRates.TryGetValue(weaponName, out (double, double) value2) && value2.Item2 <= 0.0 && value2.Item1 > 0.0 && value2.Item1 < 1.0)
					{
						num /= value2.Item1;
					}
					return (int)Math.Round(num, MidpointRounding.AwayFromZero);
				}
			}
		}
		return 0;
	}

	private void LoadCategories(RageArchiveWrapper7 update)
	{
		try
		{
			byte[] array = null;
			if (update.Root != null)
			{
				IArchiveFile archiveFile = GunSoundArchives.File(update.Root, "x64/audio/config/categories.dat22.rel");
				if (archiveFile != null)
				{
					array = GunSoundArchives.Read(archiveFile);
				}
			}
			if (array == null)
			{
				string path = Path.Combine(GtaRoot, "x64", "audio", "audio_rel.rpf");
				if (File.Exists(path))
				{
					using RageArchiveWrapper7 rageArchiveWrapper = GunSoundArchives.OpenRead(path);
					if (rageArchiveWrapper.Root != null)
					{
						IArchiveFile archiveFile2 = GunSoundArchives.File(rageArchiveWrapper.Root, "categories.dat22.rel");
						if (archiveFile2 != null)
						{
							array = GunSoundArchives.Read(archiveFile2);
						}
					}
				}
			}
			if (array == null)
			{
				L("categories.dat22.rel не найден - громкость категорий в превью не учитывается");
				return;
			}
			RelFile relFile = new RelFile();
			relFile.Load(array, new RpfBinaryFileEntry
			{
				Name = "categories.dat22.rel"
			});
			Dictionary<uint, uint> dictionary = new Dictionary<uint, uint>();
			List<Dat22Category> list = (relFile.RelDatas ?? Array.Empty<RelData>()).OfType<Dat22Category>().ToList();
			foreach (Dat22Category item in list)
			{
				MetaHash[] array2 = item.SubCategories ?? Array.Empty<MetaHash>();
				foreach (MetaHash metaHash in array2)
				{
					dictionary[metaHash.Hash] = item.NameHash.Hash;
				}
			}
			foreach (Dat22Category item2 in list)
			{
				Categories[item2.NameHash.Hash] = ((double)item2.Volume / 100.0, dictionary.TryGetValue(item2.NameHash.Hash, out var value) ? value : 0u);
			}
			L($"категории звука: {Categories.Count}");
		}
		catch (Exception ex)
		{
			L("categories.dat22.rel: " + ex.Message);
		}
	}

	public double CategoryVolumeDb(uint category)
	{
		if (category == 0)
		{
			return 0.0;
		}
		lock (_catDb)
		{
			if (_catDb.TryGetValue(category, out var value))
			{
				return value;
			}
			double num = 0.0;
			HashSet<uint> hashSet = new HashSet<uint>();
			uint num2 = category;
			(double, uint) value2;
			while (num2 != 0 && hashSet.Add(num2) && Categories.TryGetValue(num2, out value2))
			{
				num += value2.Item1;
				num2 = value2.Item2;
			}
			_catDb[category] = num;
			return num;
		}
	}

	public static uint Hash(string s)
	{
		return JenkHash.GenHash(s.Replace('\\', '/').ToLowerInvariant());
	}

	public bool TryGetPlayerSettings(string audioItem, out uint settingsHash, out GunSoundRelEntry winner)
	{
		settingsHash = 0u;
		winner = default;
		if (string.IsNullOrEmpty(audioItem))
		{
			return false;
		}
		if (!Game.TryGetValue(Hash(audioItem), out var value) || !(value.Data is Dat151ItemAudioSettings { Weapons: var weapons }))
		{
			return false;
		}
		Dat151ItemAudioSettingsItem? dat151ItemAudioSettingsItem = weapons?.FirstOrDefault((Dat151ItemAudioSettingsItem x) => x.Category.Hash == 1862763509);
		if (!dat151ItemAudioSettingsItem.HasValue || dat151ItemAudioSettingsItem.Value.Weapon.Hash == 0)
		{
			return false;
		}
		settingsHash = dat151ItemAudioSettingsItem.Value.Weapon.Hash;
		if (!Game.TryGetValue(settingsHash, out winner) || !(winner.Data is Dat151WeaponSettings))
		{
			return false;
		}
		return true;
	}

	public Dat151WeaponSettings? GetWeaponSettings(uint settingsHash)
	{
		if (!Game.TryGetValue(settingsHash, out var value))
		{
			return null;
		}
		return value.Data as Dat151WeaponSettings;
	}

	public string? ContainerName(uint hash)
	{
		if (!ContainerByHash.TryGetValue(hash, out string value))
		{
			return null;
		}
		return value;
	}

	public List<GunSoundLeaf> Leaves(uint soundHash)
	{
		List<GunSoundLeaf> list = new List<GunSoundLeaf>();
		CollectLeaves(soundHash, 0, new HashSet<uint>(), list);
		return list;
	}

	private void CollectLeaves(uint h, int depth, HashSet<uint> seen, List<GunSoundLeaf> res)
	{
		if (h == 0 || depth > 32 || !seen.Add(h) || !Sounds.TryGetValue(h, out var value))
		{
			return;
		}
		if (value.Data is Dat54SimpleSound dat54SimpleSound)
		{
			res.Add(new GunSoundLeaf(h, dat54SimpleSound.ContainerName.Hash, ContainerName(dat54SimpleSound.ContainerName.Hash), dat54SimpleSound.FileName.Hash & 0x1FFFFFFF));
			return;
		}
		MetaHash[] soundHashes = value.Data.GetSoundHashes();
		if (soundHashes != null)
		{
			MetaHash[] array = soundHashes;
			foreach (MetaHash metaHash in array)
			{
				CollectLeaves(metaHash.Hash, depth + 1, seen, res);
			}
		}
	}

	public int? FindRetriggerDelayMs(uint soundHash)
	{
		Queue<(uint, int)> queue = new Queue<(uint, int)>();
		HashSet<uint> hashSet = new HashSet<uint>();
		queue.Enqueue((soundHash, 0));
		while (queue.Count > 0)
		{
			var (num, num2) = queue.Dequeue();
			if (num == 0 || num2 > 6 || !hashSet.Add(num) || !Sounds.TryGetValue(num, out var value))
			{
				continue;
			}
			if (value.Data is Dat54RetriggeredOverlappedSound dat54RetriggeredOverlappedSound)
			{
				return dat54RetriggeredOverlappedSound.DelayTime;
			}
			if (!(value.Data is Dat54SimpleSound))
			{
				MetaHash[] array = value.Data.GetSoundHashes() ?? Array.Empty<MetaHash>();
				foreach (MetaHash metaHash in array)
				{
					queue.Enqueue((metaHash.Hash, num2 + 1));
				}
			}
		}
		return null;
	}

	public byte[]? ReadContainer(string container)
	{
		if (StockSfxContainers.TryGetValue(container, out GunSoundArchiveRef value))
		{
			return GunSoundArchives.TryRead(value);
		}
		if (!Containers.TryGetValue(container, out GunSoundArchiveRef value2))
		{
			return null;
		}
		return GunSoundArchives.TryRead(value2);
	}
}
