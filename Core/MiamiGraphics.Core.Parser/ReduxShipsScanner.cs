using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using MiamiGraphics.Core.Services;
using MiamiGraphics.Core.Services.Mapping;
using RageLib.Archives;
using RageLib.Cryptography;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core.Parser;

public static class ReduxShipsScanner
{
	private sealed class Group
	{
		public string Path = "";

		public bool Whole;

		public int FileEdits;

		public long Size;

		public bool Readable = true;

		public bool Partial;

		public int Models;

		public int Stubs;

		public readonly List<string> Names = new List<string>();

		public void Merge(Group other)
		{
			foreach (string name in other.Names)
			{
				if (Names.Count >= 20000)
				{
					break;
				}
				Names.Add(name);
			}
			Models += other.Models;
			Stubs += other.Stubs;
		}

		public void Add(string name, long size, bool resource)
		{
			if (Names.Count >= 20000)
			{
				return;
			}
			Names.Add(name);
			string extension = global::System.IO.Path.GetExtension(name);
			if (extension.Equals(".ydr", StringComparison.OrdinalIgnoreCase) || extension.Equals(".ydd", StringComparison.OrdinalIgnoreCase) || extension.Equals(".yft", StringComparison.OrdinalIgnoreCase))
			{
				Models++;
				if (resource && size > 0 && size < 1024)
				{
					Stubs++;
				}
			}
		}
	}

	private sealed class TocOnlyStream : Stream
	{
		private readonly byte[] _toc;

		private readonly long _length;

		private long _pos;

		public override bool CanRead => true;

		public override bool CanSeek => true;

		public override bool CanWrite => false;

		public override long Length => _length;

		public override long Position
		{
			get
			{
				return _pos;
			}
			set
			{
				_pos = value;
			}
		}

		public TocOnlyStream(byte[] toc, long length)
		{
			_toc = toc;
			_length = length;
		}

		public override int Read(byte[] buffer, int offset, int count)
		{
			if (_pos >= _length)
			{
				return 0;
			}
			int num = (int)Math.Min(count, _length - _pos);
			int num2 = (int)Math.Max(0L, Math.Min(num, _toc.Length - _pos));
			if (num2 > 0)
			{
				Buffer.BlockCopy(_toc, (int)_pos, buffer, offset, num2);
			}
			if (num > num2)
			{
				Array.Clear(buffer, offset + num2, num - num2);
			}
			_pos += num;
			return num;
		}

		public override long Seek(long offset, SeekOrigin origin)
		{
			return _pos = origin switch
			{
				SeekOrigin.Begin => offset, 
				SeekOrigin.Current => _pos + offset, 
				_ => _length + offset, 
			};
		}

		public override void Flush()
		{
		}

		public override void SetLength(long value)
		{
			throw new NotSupportedException();
		}

		public override void Write(byte[] buffer, int offset, int count)
		{
			throw new NotSupportedException();
		}
	}

	public const int SchemaVersion = 4;

	[ThreadStatic]
	public static bool KeepNames;

	public const long MaxFullReadBytes = 67108864L;

	private const int MaxDepth = 4;

	private const int MaxNames = 20000;

	private static readonly Regex OptimizationName = new Regex("optim|(?<![a-z])opt(?!ion|ic)|opt\\d|opti|trash|musor|mysor|^fps|clean", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex WeaponName = new Regex("^w_(pi|ar|sb|sg|sr|mg|lr|me|ex|am|at)_[a-z0-9_]+(\\+hi)?\\.(ydr|yft|ytd)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private const int MinVectorMapTiles = 10;

	private const int MinWeaponFiles = 3;

	private const int MinBansModels = 3;

	private static readonly string[] BansBuildingSuffixes = new string[5] { "_apa_ss1_02_building01.ydr", "_bh1_02_fsgrnd.ydr", "_bh1_02_office1.ydr", "_dt1_05_carparkshell.ydr", "_dt1_05_ground.ydr" };

	internal static readonly HashSet<string> VanillaPropYtyps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"v_rubbish.ytyp", "v_storage.ytyp", "v_utility.ytyp", "v_construction.ytyp", "v_sports.ytyp", "v_bush.ytyp", "v_proc1.ytyp", "procobj.ytyp", "v_fastfood.ytyp", "v_bar.ytyp",
		"v_office.ytyp", "lev_des.ytyp", "int_retail.ytyp", "v_industrial.ytyp", "v_seating.ytyp", "v_minigame.ytyp", "v_residential.ytyp", "v_coin_op.ytyp", "v_electrical.ytyp", "v_garden.ytyp",
		"v_kitchen.ytyp", "v_trailer.ytyp", "v_trolley.ytyp"
	};

	private static readonly Regex GrassYmap = new Regex("_grass_\\d+\\.ymap$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private const int MinGrassYmaps = 50;

	private static readonly HashSet<string> NoneRegistered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public static ShipsScanResult ScanPatch(IReadOnlyList<PatchAction> actions, Func<PatchAction, Stream?> openPatchFile, byte[]? contentXml, byte[]? imagesMeta, ContentXmlInfo? contentInfo)
	{
		ShipsScanResult shipsScanResult = new ShipsScanResult();
		HashSet<string> registered = OverlayModDetector.RegisteredRpfPaths(contentXml, imagesMeta);
		HashSet<string> hashSet = FilesToEnable(contentXml);
		foreach (string item in contentInfo?.AllFilesToEnable ?? new List<string>())
		{
			hashSet.Add(OverlayModDetector.NormalizeArchivePath(item.Replace("%PLATFORM%", "x64", StringComparison.OrdinalIgnoreCase)));
		}
		HashSet<string> hashSet2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		try
		{
			if (imagesMeta != null)
			{
				foreach (string item2 in VectorMapDetector.ImagesMetaRpfs(ZalazyService.DecodeText(imagesMeta)))
				{
					hashSet2.Add(OverlayModDetector.NormalizeArchivePath(item2));
				}
			}
		}
		catch
		{
		}
		List<PatchAction> list = actions.Where((PatchAction a) => a.Type != ActionType.Delete && !string.IsNullOrWhiteSpace(a.TargetPath)).ToList();
		Dictionary<string, Group> groups = new Dictionary<string, Group>(StringComparer.OrdinalIgnoreCase);
		SortedSet<string> sortedSet = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (PatchAction item3 in list)
		{
			string text = item3.TargetPath.Replace('\\', '/').TrimStart('/');
			if (text.StartsWith("x64/audio/sfx/", StringComparison.OrdinalIgnoreCase))
			{
				sortedSet.Add(TopOf(text) ?? text);
			}
			int num = text.IndexOf(".rpf/", StringComparison.OrdinalIgnoreCase);
			if (num < 0)
			{
				if (text.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
				{
					Group obj2 = G(text);
					obj2.Whole = true;
					obj2.Size = item3.Size;
					ReadInto(obj2, item3, openPatchFile, text, shipsScanResult.Errors);
				}
				continue;
			}
			Group obj3 = G(text.Substring(0, num + 4));
			obj3.FileEdits++;
			string text2 = LeafName(text);
			if (text2.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) && item3.IsWholeReplaceNestedRpf)
			{
				obj3.Add(text2, item3.Size, resource: false);
				ReadInto(obj3, item3, openPatchFile, text, shipsScanResult.Errors);
			}
			else
			{
				obj3.Add(text2, item3.Size, IsResourceExt(text2));
			}
		}
		ReduxShipsInfo ships = shipsScanResult.Ships;
		SortedSet<string> sortedSet2 = new SortedSet<string>(StringComparer.Ordinal);
		foreach (Group item4 in groups.Values.OrderBy((Group x) => x.Path, StringComparer.OrdinalIgnoreCase))
		{
			string norm = OverlayModDetector.NormalizeArchivePath(item4.Path.Replace("%PLATFORM%", "x64", StringComparison.OrdinalIgnoreCase));
			bool flag = OverlayModDetector.GameLoads(item4.Path, registered);
			bool flag2 = OverlayModDetector.IsOwnPath(item4.Path);
			ShipsArchive shipsArchive = new ShipsArchive
			{
				Path = item4.Path,
				Source = ((!item4.Whole) ? "files" : ((item4.FileEdits > 0) ? "whole+files" : "whole")),
				Size = item4.Size,
				Entries = item4.Names.Count,
				Loaded = flag,
				How = HowLoaded(norm, registered, hashSet, hashSet2),
				Our = flag2,
				Readable = item4.Readable,
				Partial = item4.Partial,
				Models = item4.Models,
				Stubs = item4.Stubs,
				Ymaps = Enumerable.Count(item4.Names, (string n) => n.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase)),
				Ytyps = Enumerable.Count(item4.Names, (string n) => n.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase)),
				Ytds = Enumerable.Count(item4.Names, (string n) => n.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)),
				MinimapYdd = Enumerable.Count(item4.Names, (string n) => n.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase) && BigMapService.LooksLikeMinimapAsset(n)),
				WeaponFiles = Enumerable.Count(item4.Names, (string n) => WeaponName.IsMatch(n)),
				Sample = item4.Names.Where((string n) => !n.EndsWith(".ymf", StringComparison.OrdinalIgnoreCase)).Take(12).ToList(),
				Names = (KeepNames ? item4.Names.ToList() : null)
			};
			bool mclHatemods;
			foreach (KeyValuePair<OverlayModDetector.Kind, string> item5 in OverlayModDetector.ClassifyNames(item4.Names, out mclHatemods))
			{
				string text3 = item5.Key switch
				{
					OverlayModDetector.Kind.Zalazy => "zalazy", 
					OverlayModDetector.Kind.GreenZone => "green_zones", 
					OverlayModDetector.Kind.Mcl => "mcl_ground", 
					OverlayModDetector.Kind.Prostrel => "prostrel", 
					OverlayModDetector.Kind.Backpack => "backpack_removal", 
					OverlayModDetector.Kind.Capt => "capt_zones", 
					_ => item5.Key.ToString().ToLowerInvariant(), 
				};
				shipsArchive.Kinds.Add(text3);
				shipsArchive.Hits[text3] = item5.Value;
			}
			string text4 = BansHit(item4.Names);
			if (text4 != null)
			{
				shipsArchive.Kinds.Add("zapretki");
				shipsArchive.Hits["zapretki"] = text4;
			}
			string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(item4.Path);
			if (OptimizationName.IsMatch(fileNameWithoutExtension))
			{
				shipsArchive.Kinds.Add("optimization");
				shipsArchive.Hits["optimization"] = LeafName(item4.Path);
			}
			else if (Enumerable.Count(item4.Names, (string n) => GrassYmap.IsMatch(n)) >= 50)
			{
				shipsArchive.Kinds.Add("optimization");
				shipsArchive.Hits["optimization"] = item4.Names.First((string n) => GrassYmap.IsMatch(n));
			}
			else
			{
				string text5 = OptimizationByContent(item4.Path, item4.Names, item4.Models, item4.Stubs);
				if (text5 != null)
				{
					shipsArchive.Kinds.Add("optimization");
					shipsArchive.Hits["optimization"] = text5;
				}
			}
			if (shipsArchive.WeaponFiles >= 3)
			{
				shipsArchive.Kinds.Add("weapons");
				shipsArchive.Hits["weapons"] = item4.Names.First((string n) => WeaponName.IsMatch(n));
			}
			string text6 = item4.Names.FirstOrDefault(IsMajesticArenaFile);
			if (text6 != null)
			{
				shipsArchive.Kinds.Add("arena_majestic");
				shipsArchive.Hits["arena_majestic"] = text6;
			}
			string text7 = item4.Names.FirstOrDefault(IsGta5rpArenaFile);
			if (text7 != null)
			{
				shipsArchive.Kinds.Add("arena_gta5rp");
				shipsArchive.Hits["arena_gta5rp"] = text7;
			}
			foreach (MappingLocation item6 in MappingLocations.All)
			{
				if (!(item6.ShipKey == "arena_gta5rp") && !shipsArchive.Kinds.Contains(item6.ShipKey))
				{
					string text8 = LeafName(item4.Path);
					string text9 = item4.Names.FirstOrDefault(item6.IsSignature) ?? (item6.IsSignature(text8) ? text8 : null);
					if (text9 != null)
					{
						shipsArchive.Kinds.Add(item6.ShipKey);
						shipsArchive.Hits[item6.ShipKey] = text9;
					}
				}
			}
			bool flag3 = shipsArchive.How != "not-loaded";
			if ((shipsArchive.MinimapYdd >= 10) & flag3)
			{
				ReduxShipsInfo reduxShipsInfo = ships;
				Add(reduxShipsInfo.VectorMap ?? (reduxShipsInfo.VectorMap = new List<string>()), item4.Path);
			}
			shipsScanResult.Archives.Add(shipsArchive);
			if (shipsArchive.Kinds.Count == 0)
			{
				if (flag && !flag2 && LooksLikeOverlay(item4, shipsArchive))
				{
					shipsScanResult.Suspicious.Add(item4.Path);
				}
				continue;
			}
			if (!flag)
			{
				shipsScanResult.Dead.Add(item4.Path + ": " + string.Join(",", shipsArchive.Kinds));
				continue;
			}
			if (flag2)
			{
				sortedSet2.Add("our_pack");
			}
			foreach (string kind in shipsArchive.Kinds)
			{
				switch (kind)
				{
				case "zalazy":
				{
					ReduxShipsInfo reduxShipsInfo = ships;
					Add(reduxShipsInfo.Zalazy ?? (reduxShipsInfo.Zalazy = new List<string>()), item4.Path);
					break;
				}
				case "green_zones":
				{
					ReduxShipsInfo reduxShipsInfo = ships;
					Add(reduxShipsInfo.GreenZones ?? (reduxShipsInfo.GreenZones = new List<string>()), item4.Path);
					break;
				}
				case "mcl_ground":
				{
					ReduxShipsInfo reduxShipsInfo = ships;
					Add(reduxShipsInfo.MclGround ?? (reduxShipsInfo.MclGround = new List<string>()), item4.Path);
					if (mclHatemods)
					{
						sortedSet2.Add("mcl_hatemods");
					}
					break;
				}
				case "prostrel":
				{
					ReduxShipsInfo reduxShipsInfo = ships;
					Add(reduxShipsInfo.Prostrel ?? (reduxShipsInfo.Prostrel = new List<string>()), item4.Path);
					break;
				}
				case "capt_zones":
				{
					ReduxShipsInfo reduxShipsInfo = ships;
					Add(reduxShipsInfo.CaptZones ?? (reduxShipsInfo.CaptZones = new List<string>()), item4.Path);
					break;
				}
				case "zapretki":
				{
					ReduxShipsInfo reduxShipsInfo = ships;
					Add(reduxShipsInfo.Zapretki ?? (reduxShipsInfo.Zapretki = new List<string>()), item4.Path);
					break;
				}
				case "backpack_removal":
				{
					ReduxShipsInfo reduxShipsInfo = ships;
					Add(reduxShipsInfo.BackpackRemoval ?? (reduxShipsInfo.BackpackRemoval = new List<string>()), item4.Path);
					break;
				}
				case "optimization":
				{
					ReduxShipsInfo reduxShipsInfo = ships;
					Add(reduxShipsInfo.Optimization ?? (reduxShipsInfo.Optimization = new List<string>()), item4.Path);
					break;
				}
				case "weapons":
				{
					ReduxShipsInfo reduxShipsInfo = ships;
					Add(reduxShipsInfo.Weapons ?? (reduxShipsInfo.Weapons = new List<string>()), item4.Path);
					break;
				}
				case "arena_majestic":
				{
					ReduxShipsInfo reduxShipsInfo = ships;
					Add(reduxShipsInfo.ArenaMajestic ?? (reduxShipsInfo.ArenaMajestic = new List<string>()), item4.Path);
					break;
				}
				case "arena_gta5rp":
				{
					ReduxShipsInfo reduxShipsInfo = ships;
					Add(reduxShipsInfo.ArenaGta5rp ?? (reduxShipsInfo.ArenaGta5rp = new List<string>()), item4.Path);
					break;
				}
				case "bus_stops":
				{
					ReduxShipsInfo reduxShipsInfo = ships;
					Add(reduxShipsInfo.BusStops ?? (reduxShipsInfo.BusStops = new List<string>()), item4.Path);
					break;
				}
				case "banners":
				{
					ReduxShipsInfo reduxShipsInfo = ships;
					Add(reduxShipsInfo.Banners ?? (reduxShipsInfo.Banners = new List<string>()), item4.Path);
					break;
				}
				case "gg_hangar":
				{
					ReduxShipsInfo reduxShipsInfo = ships;
					Add(reduxShipsInfo.GgHangar ?? (reduxShipsInfo.GgHangar = new List<string>()), item4.Path);
					break;
				}
				case "gg_lift":
				{
					ReduxShipsInfo reduxShipsInfo = ships;
					Add(reduxShipsInfo.GgLift ?? (reduxShipsInfo.GgLift = new List<string>()), item4.Path);
					break;
				}
				case "lamps":
				{
					ReduxShipsInfo reduxShipsInfo = ships;
					Add(reduxShipsInfo.Lamps ?? (reduxShipsInfo.Lamps = new List<string>()), item4.Path);
					break;
				}
				case "megamall":
				{
					ReduxShipsInfo reduxShipsInfo = ships;
					Add(reduxShipsInfo.MegaMall ?? (reduxShipsInfo.MegaMall = new List<string>()), item4.Path);
					break;
				}
				case "gunshop":
				{
					ReduxShipsInfo reduxShipsInfo = ships;
					Add(reduxShipsInfo.Gunshop ?? (reduxShipsInfo.Gunshop = new List<string>()), item4.Path);
					break;
				}
				case "booths":
				{
					ReduxShipsInfo reduxShipsInfo = ships;
					Add(reduxShipsInfo.Booths ?? (reduxShipsInfo.Booths = new List<string>()), item4.Path);
					break;
				}
				case "auchan":
				{
					ReduxShipsInfo reduxShipsInfo = ships;
					Add(reduxShipsInfo.Auchan ?? (reduxShipsInfo.Auchan = new List<string>()), item4.Path);
					break;
				}
				case "bank":
				{
					ReduxShipsInfo reduxShipsInfo = ships;
					Add(reduxShipsInfo.Bank ?? (reduxShipsInfo.Bank = new List<string>()), item4.Path);
					break;
				}
				case "atms":
				{
					ReduxShipsInfo reduxShipsInfo = ships;
					Add(reduxShipsInfo.Atms ?? (reduxShipsInfo.Atms = new List<string>()), item4.Path);
					break;
				}
				}
			}
		}
		if (sortedSet.Count > 0)
		{
			ships.Sounds = sortedSet.ToList();
		}
		if (sortedSet2.Count > 0)
		{
			ships.Flags = sortedSet2.ToList();
		}
		return shipsScanResult;
		Group G(string top)
		{
			if (!groups.TryGetValue(top, out Group value))
			{
				Dictionary<string, Group> dictionary = groups;
				Group obj4 = new Group
				{
					Path = top
				};
				value = obj4;
				dictionary[top] = obj4;
			}
			return value;
		}
	}

	public static ShipsScanResult ScanLocalPatch(IReadOnlyList<PatchAction> actions, string patchDir, byte[]? contentXml, byte[]? imagesMeta, ContentXmlInfo? contentInfo)
	{
		return ScanPatch(actions, (PatchAction a) =>
		{
			string text = (a.TargetPath ?? "").Replace('\\', '/').TrimStart('/');
			string path = Path.Combine(patchDir, text.Replace('/', Path.DirectorySeparatorChar));
			return (!File.Exists(path)) ? null : new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
		}, contentXml, imagesMeta, contentInfo);
	}

	public static byte[]? ReadArchiveFile(IArchiveDirectory root, string relPath)
	{
		try
		{
			IArchiveDirectory archiveDirectory = root;
			string[] parts = relPath.Split('/');
			int i;
			for (i = 0; i < parts.Length - 1; i++)
			{
				if (archiveDirectory == null)
				{
					break;
				}
				archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory x) => x.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
			}
			IArchiveFile archiveFile = archiveDirectory?.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
			return (archiveFile == null) ? null : ZalazyService.ReadEntryDecoded(archiveFile);
		}
		catch
		{
			return null;
		}
	}

	private static void Add(List<string> list, string path)
	{
		if (!list.Contains(path, StringComparer.OrdinalIgnoreCase))
		{
			list.Add(path);
		}
	}

	internal static string? BansHit(IReadOnlyCollection<string> names)
	{
		string text = names.FirstOrDefault((string n) => n.Contains("bansmcl", StringComparison.OrdinalIgnoreCase) || n.Contains("bans_mcl", StringComparison.OrdinalIgnoreCase) || n.Contains("zapret", StringComparison.OrdinalIgnoreCase));
		if (text != null)
		{
			return text;
		}
		List<string> list = names.Where((string n) => n.StartsWith("bans_", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase)).ToList();
		if (list.Count >= 3)
		{
			return list[0];
		}
		List<string> bySuffix = names.Where((string n) => BansBuildingSuffixes.Any((string s) => n.Length > s.Length && n.EndsWith(s, StringComparison.OrdinalIgnoreCase))).ToList();
		if (BansBuildingSuffixes.Count((string s) => bySuffix.Any((string n) => n.EndsWith(s, StringComparison.OrdinalIgnoreCase))) < 3)
		{
			return null;
		}
		return bySuffix[0];
	}

	internal static bool IsBansFile(string name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return false;
		}
		if (name.Contains("bansmcl", StringComparison.OrdinalIgnoreCase) || name.Contains("bans_mcl", StringComparison.OrdinalIgnoreCase) || name.Contains("zapret", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if ((name.StartsWith("bans_", StringComparison.OrdinalIgnoreCase) || name.StartsWith("ban_", StringComparison.OrdinalIgnoreCase)) && name.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		return BansBuildingSuffixes.Any((string s) => name.Length > s.Length && name.EndsWith(s, StringComparison.OrdinalIgnoreCase));
	}

	public static string? OptimizationByContent(string archivePath, IReadOnlyCollection<string> names, int models, int stubs)
	{
		string leafStem = Path.GetFileNameWithoutExtension(LeafName(archivePath));
		if (names.Any((string n) => n.Equals(leafStem + ".ytyp", StringComparison.OrdinalIgnoreCase)))
		{
			return null;
		}
		string text = names.FirstOrDefault(VanillaPropYtyps.Contains);
		if (text == null)
		{
			return null;
		}
		if (models > 0 && stubs * 2 < models)
		{
			return null;
		}
		if (names.Any(IsComponentFile))
		{
			return null;
		}
		return text;
	}

	public static bool IsComponentFile(string name)
	{
		string text = name.ToLowerInvariant();
		string extension = Path.GetExtension(text);
		if (extension == ".ypt")
		{
			return !text.StartsWith("cut_");
		}
		if (IsMajesticArenaFile(text) || IsGta5rpArenaFile(text) || text.StartsWith("sp1_10_"))
		{
			return true;
		}
		bool flag;
		switch (extension)
		{
		case ".ydr":
		case ".ydd":
		case ".yft":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		bool flag2 = flag;
		if (flag2 && (text.Contains("_slod") || text.Contains("_lod")))
		{
			return true;
		}
		if ((flag2 || extension == ".ytd") && (text.StartsWith("w_") || text.StartsWith("hand_") || text.StartsWith("task_")))
		{
			return true;
		}
		if (BigMapService.LooksLikeMinimapAsset(text))
		{
			return true;
		}
		return false;
	}

	public static bool IsOptimizationArchive(string archivePath, IReadOnlyCollection<string> names, int models, int stubs)
	{
		if (!OptimizationName.IsMatch(Path.GetFileNameWithoutExtension(archivePath)) && Enumerable.Count(names, (string n) => GrassYmap.IsMatch(n)) < 50)
		{
			return OptimizationByContent(archivePath, names, models, stubs) != null;
		}
		return true;
	}

	public static bool IsMajesticArenaFile(string name)
	{
		if (!name.StartsWith("mj_ma_", StringComparison.OrdinalIgnoreCase))
		{
			return name.StartsWith("mazearena_", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static bool IsGta5rpArenaFile(string name)
	{
		if (!name.StartsWith("v_62_", StringComparison.OrdinalIgnoreCase))
		{
			return name.StartsWith("v_int_62", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	private static bool LooksLikeOverlay(Group g, ShipsArchive a)
	{
		if (a.Ymaps > 0 && a.Ytyps > 0 && g.Names.Count <= 600)
		{
			return g.Whole;
		}
		return false;
	}

	private static string HowLoaded(string norm, HashSet<string> registered, HashSet<string> enabled, HashSet<string> imagesMeta)
	{
		if (norm.Equals("x64/levels/gta5/minimap.rpf", StringComparison.OrdinalIgnoreCase) || norm.Equals("x64/levels/gta5/spexvector.rpf", StringComparison.OrdinalIgnoreCase))
		{
			return "canonical";
		}
		if (OverlayModDetector.GameLoads(norm, NoneRegistered))
		{
			if (norm.StartsWith("dlc_patch/", StringComparison.OrdinalIgnoreCase))
			{
				return "dlc_patch";
			}
			if (norm.Contains("dlcpacks/", StringComparison.OrdinalIgnoreCase))
			{
				return "dlcpacks";
			}
			return "vanilla";
		}
		if (imagesMeta.Contains(norm))
		{
			return "images.meta";
		}
		if (registered.Contains(norm))
		{
			if (!enabled.Contains(norm))
			{
				return "registered-not-enabled";
			}
			return "registered";
		}
		if (enabled.Contains(norm))
		{
			return "enabled-not-registered";
		}
		return "not-loaded";
	}

	private static HashSet<string> FilesToEnable(byte[]? contentXml)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		if (contentXml == null)
		{
			return hashSet;
		}
		try
		{
			foreach (XElement item in XDocument.Parse(ZalazyService.DecodeText(contentXml)).Descendants("filesToEnable").SelectMany((XElement f) => f.Elements("Item")))
			{
				string text = ZalazyService.UpdateRelPath(item.Value);
				if (text != null)
				{
					hashSet.Add(text);
				}
			}
		}
		catch
		{
		}
		return hashSet;
	}

	private static string? TopOf(string path)
	{
		int num = path.IndexOf(".rpf/", StringComparison.OrdinalIgnoreCase);
		if (num >= 0)
		{
			return path.Substring(0, num + 4);
		}
		return null;
	}

	private static string LeafName(string path)
	{
		int num = path.LastIndexOfAny(new char[2] { '/', '\\' });
		if (num < 0)
		{
			return path;
		}
		return path.Substring(num + 1);
	}

	private static bool IsResourceExt(string name)
	{
		string text = Path.GetExtension(name).ToLowerInvariant();
		if (text != null)
		{
			int length = text.Length;
			if (length != 4)
			{
				if (length == 5)
				{
					char c = text[2];
					if (c != 'm')
					{
						if (c == 't' && text == ".ytyp")
						{
							goto IL_011e;
						}
					}
					else if (text == ".ymap")
					{
						goto IL_011e;
					}
				}
			}
			else
			{
				switch (text[2])
				{
				case 'd':
					break;
				case 'f':
					goto IL_00a8;
				case 't':
					goto IL_00b7;
				case 'b':
					goto IL_00c6;
				case 'p':
					goto IL_00d5;
				case 'c':
					goto IL_00e4;
				case 'n':
					goto IL_00f3;
				default:
					goto IL_0122;
				}
				if (text == ".ydr" || text == ".ydd")
				{
					goto IL_011e;
				}
			}
		}
		goto IL_0122;
		IL_00a8:
		if (text == ".yft")
		{
			goto IL_011e;
		}
		goto IL_0122;
		IL_00f3:
		if (text == ".ynv")
		{
			goto IL_011e;
		}
		goto IL_0122;
		IL_00d5:
		if (text == ".ypt")
		{
			goto IL_011e;
		}
		goto IL_0122;
		IL_00b7:
		if (text == ".ytd")
		{
			goto IL_011e;
		}
		goto IL_0122;
		IL_00c6:
		if (text == ".ybn")
		{
			goto IL_011e;
		}
		goto IL_0122;
		IL_00e4:
		if (text == ".ycd")
		{
			goto IL_011e;
		}
		goto IL_0122;
		IL_011e:
		return true;
		IL_0122:
		return false;
	}

	private static void ReadInto(Group g, PatchAction a, Func<PatchAction, Stream?> open, string path, List<string> errors)
	{
		Stream stream = null;
		try
		{
			stream = open(a);
		}
		catch (Exception ex)
		{
			errors.Add($"{path}: не открылся в патче ({ex.GetType().Name}: {ex.Message})");
		}
		if (stream == null)
		{
			g.Readable = false;
			if (errors.Count < 200 && !errors.Any((string e) => e.StartsWith(path + ":")))
			{
				errors.Add(path + ": нет в патче");
			}
			return;
		}
		using (stream)
		{
			try
			{
				long length;
				if (a.Size > 0)
				{
					length = a.Size;
				}
				else
				{
					length = (stream.CanSeek ? stream.Length : 0);
				}
				string text = ReadRpfNames(stream, LeafName(path), length, g, out var partial);
				if (text != null)
				{
					g.Readable = false;
					errors.Add(path + ": не читается (" + text + ")");
				}
				if (partial)
				{
					g.Partial = true;
				}
			}
			catch (Exception ex2)
			{
				g.Readable = false;
				errors.Add($"{path}: оглавление не прочиталось ({ex2.GetType().Name}: {ex2.Message})");
			}
		}
	}

	private static string? ReadRpfNames(Stream s, string name, long length, Group g, out bool partial)
	{
		partial = false;
		if (length < 16)
		{
			return "меньше 16 байт";
		}
		byte[] array = new byte[16];
		s.ReadExactly(array, 0, 16);
		if (BitConverter.ToUInt32(array, 0) != 1380992567)
		{
			return "не RPF7: " + BitConverter.ToString(array, 0, 4);
		}
		bool flag = !NormalizeHeader(array);
		long num = 16 + (long)BitConverter.ToUInt32(array, 4) * 16L + (BitConverter.ToUInt32(array, 8) & 0xFFFFFFF);
		if (num > length || num > 67108864)
		{
			return $"оглавление {num} байт при длине {length}";
		}
		byte[] array2 = new byte[num];
		Buffer.BlockCopy(array, 0, array2, 0, 16);
		s.ReadExactly(array2, 16, (int)num - 16);
		Group obj = new Group();
		bool partial2 = false;
		string text = null;
		if (!flag)
		{
			try
			{
				using TocOnlyStream stream = new TocOnlyStream(array2, length);
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, name, leaveOpen: true);
				Walk(rageArchiveWrapper.Root, obj, 0, full: false, ref partial2);
			}
			catch (Exception ex)
			{
				text = ex.GetType().Name;
				obj = new Group();
				partial2 = false;
			}
		}
		if (flag || text != null)
		{
			List<string> list = NamesHeap(array2, name, length);
			if (list == null)
			{
				return text ?? $"сдвиг имён 0x{BitConverter.ToUInt32(array, 8):X8}, таблица имён не расшифровалась";
			}
			foreach (string item in list)
			{
				g.Add(item, 0L, resource: false);
			}
			partial = list.Any((string n) => n.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase));
			return null;
		}
		if (!partial2 || length > 67108864)
		{
			partial = partial2;
			g.Merge(obj);
			return null;
		}
		byte[] array3 = new byte[length];
		Buffer.BlockCopy(array2, 0, array3, 0, array2.Length);
		s.ReadExactly(array3, array2.Length, (int)(length - array2.Length));
		using MemoryStream stream2 = new MemoryStream(array3, writable: false);
		using RageArchiveWrapper7 rageArchiveWrapper2 = RageArchiveWrapper7.Open(stream2, name, leaveOpen: true);
		Walk(rageArchiveWrapper2.Root, g, 0, full: true, ref partial);
		return null;
	}

	internal static bool NormalizeHeader(byte[] b)
	{
		uint num = BitConverter.ToUInt32(b, 8);
		if ((num & 0x70000000) != 0)
		{
			return false;
		}
		if ((num & 0x80000000u) != 0)
		{
			BitConverter.TryWriteBytes(b.AsSpan(8, 4), num & 0xFFFFFFF);
		}
		return true;
	}

	internal static bool HasShiftedNames(byte[] bytes, int length)
	{
		if (length >= 16 && BitConverter.ToUInt32(bytes, 0) == 1380992567)
		{
			return (BitConverter.ToUInt32(bytes, 8) & 0x70000000) != 0;
		}
		return false;
	}

	internal static List<string>? NamesFromBytes(byte[] bytes, int length, string name)
	{
		if (length < 16 || BitConverter.ToUInt32(bytes, 0) != 1380992567)
		{
			return null;
		}
		long num = 16 + (long)BitConverter.ToUInt32(bytes, 4) * 16L + (BitConverter.ToUInt32(bytes, 8) & 0xFFFFFFF);
		if (num > length || num > 67108864)
		{
			return null;
		}
		byte[] array = new byte[num];
		Buffer.BlockCopy(bytes, 0, array, 0, (int)num);
		return NamesHeap(array, name, length);
	}

	private static List<string>? NamesHeap(byte[] toc, string name, long length)
	{
		try
		{
			uint num = BitConverter.ToUInt32(toc, 4);
			int num2 = (int)(BitConverter.ToUInt32(toc, 8) & 0xFFFFFFF);
			uint num3 = BitConverter.ToUInt32(toc, 12);
			long num4 = 16 + (long)num * 16L;
			if (num2 <= 0 || num4 + num2 > toc.Length)
			{
				return null;
			}
			byte[] array = new byte[num2];
			Buffer.BlockCopy(toc, (int)num4, array, 0, num2);
			byte[] bytes;
			switch (num3)
			{
			case 1313165391u:
				bytes = array;
				break;
			case 268435449u:
			{
				byte[] pC_AES_KEY = GTA5Constants.PC_AES_KEY;
				if (pC_AES_KEY == null)
				{
					return null;
				}
				bytes = AesEncryption.DecryptData(array, pC_AES_KEY);
				break;
			}
			default:
			{
				byte[][] pC_NG_KEYS = GTA5Constants.PC_NG_KEYS;
				if (pC_NG_KEYS == null)
				{
					return null;
				}
				uint num5 = (uint)((int)GTA5Hash.CalculateHash(name) + (int)length + 61) % 101u;
				bytes = GTA5Crypto.Decrypt(array, pC_NG_KEYS[num5]);
				break;
			}
			}
			List<string> list = (from n in Encoding.ASCII.GetString(bytes).Split('\0', StringSplitOptions.RemoveEmptyEntries)
				where n.Length > 0 && n.All((char c) => c >= ' ' && c < '\u007f')
				select n).ToList();
			return (Enumerable.Count(list, (string n) => n.Contains('.')) == 0) ? null : list;
		}
		catch
		{
			return null;
		}
	}

	private static void Walk(IArchiveDirectory dir, Group g, int depth, bool full, ref bool partial)
	{
		if (depth > 4 || g.Names.Count >= 20000)
		{
			return;
		}
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			string text = archiveFile.Name ?? "";
			g.Add(text, archiveFile.Size, archiveFile is IArchiveResourceFile);
			if (!text.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !(archiveFile is IArchiveBinaryFile archiveBinaryFile))
			{
				continue;
			}
			if (!full)
			{
				partial = true;
				continue;
			}
			try
			{
				byte[] array;
				using (MemoryStream memoryStream = new MemoryStream())
				{
					archiveBinaryFile.Export(memoryStream);
					array = memoryStream.ToArray();
				}
				if (array.Length < 16 || !NormalizeHeader(array))
				{
					partial = true;
					continue;
				}
				using MemoryStream stream = new MemoryStream(array, writable: false);
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, text, leaveOpen: true);
				Walk(rageArchiveWrapper.Root, g, depth + 1, full: true, ref partial);
			}
			catch
			{
				partial = true;
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		for (int i = 0; i < directories.Length; i++)
		{
			Walk(directories[i], g, depth, full, ref partial);
		}
	}
}
