using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using MiamiGraphics.Core.Parser;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;

namespace MiamiGraphics.Core.Services;

public static class OverlayModDetector
{
	public enum Kind
	{
		Zalazy,
		GreenZone,
		Backpack,
		Prostrel,
		Mcl,
		Capt,
		Matka,
		Zapretki
	}

	public sealed record DetectResult(bool ForeignZalazy, bool ForeignGreenZone, IReadOnlyList<string> ZalazyPaths, IReadOnlyList<string> GreenZonePaths, bool ForeignBackpack, IReadOnlyList<string> BackpackPaths, bool ForeignProstrel = false, IReadOnlyList<string>? ProstrelPaths = null, bool ReduxZalazy = false, bool ReduxGreenZone = false, bool ReduxProstrel = false, IReadOnlyList<string>? ReduxPaths = null, bool ForeignMcl = false, bool ReduxMcl = false, IReadOnlyList<string>? MclPaths = null, bool ReduxMclHatemods = false, bool ReduxBackpack = false, bool ForeignCapt = false, bool ReduxCapt = false, IReadOnlyList<string>? CaptPaths = null, bool ForeignMatka = false, bool ReduxMatka = false, IReadOnlyList<string>? MatkaPaths = null, bool ForeignZapretki = false, bool ReduxZapretki = false, IReadOnlyList<string>? ZapretkiPaths = null);

	public sealed record RemoveResult(int FilesStripped, int RpfsEdited, int RpfsDropped, IReadOnlyList<string> EditedRpfNames);

	private static readonly HashSet<string> OwnRelPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"zalazu.rpf", "mirz.rpf", "slivkimods.rpf", "x64/patch/anim/zalaz.rpf", "zalazu_bans.rpf", "mirz_bans.rpf", "green_zone/gz.rpf", "green_zone/zz_rpf.rpf", "rukzak/miami_rukzak_v2.rpf", "rukzak/miami_rukzak.rpf",
		"prostrel_cpt.rpf", "miamibackpacks/miamibackpacks.rpf", "car_logos/miami_cars.rpf", "miami_opt/miami_opt.rpf", "miami_opt/miami_opt_map.rpf", "miami_opt/miami_opt_tex.rpf", "mcl_zones/mcl_zones.rpf", "mcl_zones/mcl.rpf", "capt_zones/heix.rpf", "matka_zones/matka_zones.rpf",
		"schedule_boards/mg_schedule.rpf"
	};

	private static readonly string[] MclDetectTokens = new string[4] { "jokerci", "hatezmcl", "hate_mcl", "mcl_zone" };

	private static readonly string[] MclHatemodsTokens = new string[2] { "hatezmcl", "hate_mcl" };

	public const string HatemodsMclYtyp = "hatezmcl.ytyp";

	private static readonly string[] MclWorkingTokens = new string[2] { "jokerci", "mcl_zone" };

	private static readonly string[] CaptDetectTokens = new string[3] { "cpt_heix", "arena_heix", "heix_" };

	public static readonly string[] CaptZoneTokens = new string[14]
	{
		"cpt_heix", "heix_cercov", "heix_farm", "heix_mirror", "heix_muraveinik", "heix_osobnyak", "heix_paleto", "heix_pirc", "heix_rockford", "heix_sandy",
		"heix_stroyka", "heix_tatu", "heix_vetryaki", "heix_zavod"
	};

	public static readonly string[] CaptArenaTokens = new string[2] { "arena_heix", "heix_angar" };

	public static readonly string[] MatkaDetectTokens = new string[3] { "yoopiyo_diller", "zakaz_diller", "parking_kitsu" };

	private static readonly string[] MclStripTokens = new string[15]
	{
		"jokerci", "hatezmcl", "hate_mcl", "mcl_zone", "mcl_txd", "hate_city", "hate_farm", "hate_ghetto", "hate_industrial", "hate_mirror",
		"hate_redwood", "hate_sandy", "hate_venograd", "hate_vinewood", "hate_windmill"
	};

	private static readonly string[] ZalazyDetectTokens = new string[20]
	{
		"firstpov", "thirdpov", "peoplehere", "teamneed", "rightclick.yd", "climbs.ymap", "climbs.ytyp", "zapret.yd", "gucci_ghetto", "gucci_mapping",
		"guccimcl", "gucciv3_", "yoopiyo_", "mirz_ghetto", "mirz_leak", "spexpov", "spexrgcl", "posltif", "pov1.yd", "pov3.yd"
	};

	private static readonly string[] ZalazyStripTokens = new string[13]
	{
		"firstpov", "thirdpov", "peoplehere", "teamneed", "rightclick", "climbs.ymap", "climbs.ytyp", "zapret", "gucci", "yoopiyo",
		"mirz", "spex", "posltif"
	};

	private static readonly HashSet<string> ZalazyStripExact = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"arrow.ydr", "arrow.ymap", "arrow.ytyp", "car.ydr", "dvoe.ydr", "dvoe.ymap", "dvoe.ytyp", "helper.ydr", "helper.ytyp", "jump.ydr",
		"jump.ymap", "jump.ytyp", "newmaps.ymap", "pov1.ydr", "pov3.ydr", "stay.ydr"
	};

	private static readonly string[] GreenZoneDetectTokens = new string[26]
	{
		"greenzone.yt", "gz_azs", "gz_unik", "gz_frmland", "gz_marketpolya", "gz_marketsh", "marketshors", "arenagz", "bankgz", "zheltigz",
		"lostgz", "azsghetto", "azsems", "gunshopz", "inkaskluch", "kluchelektrik", "zz_barbershop", "zz_bahama", "zz_auktsion", "zz_bolnitsa",
		"zz_ferma", "zz_avtoshkola", "processfeliks", "mrzfl", "zz_green_zones", "zz_gz_"
	};

	private static readonly HashSet<string> GreenZoneStripExact = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"gz_azs.ydr", "gz_azs.ymap", "gz_frmland2.ydr", "gz_frmland2.ymap", "gz_marketpolya.ydr", "gz_marketpolya.ymap", "gz_unik.ydr", "gz_unik.ymap", "marketsh.ydr", "marketshors.ymap",
		"mrkt.ytyp", "arenagz.ydr", "autosalongh.ydr", "azsems.ydr", "azsghetto.ydr", "azsshop.ydr", "bankgz.ydr", "bankinkas.ydr", "ems.ydr", "ghinkas.ydr",
		"greenzone.ytyp", "gunshopz.ydr", "inkaskluch.ydr", "keyems.ydr", "kluchelektrik.ydr", "lostgz.ydr", "map1.ymap", "subz.ydr", "taxiz.ydr", "zheltigz.ydr"
	};

	private const int BackpackMinModels = 3;

	internal const long MaxInspectBytes = 67108864L;

	private const int MaxWalkDepth = 6;

	private static readonly HashSet<string> VanillaUpdateRpfs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"x64/audio/occlusion.rpf", "x64/data/cdimages/carrec.rpf", "x64/data/cdimages/moviesubs.rpf", "x64/data/cdimages/scaleform_frontend.rpf", "x64/data/cdimages/scaleform_generic.rpf", "x64/data/cdimages/scaleform_generic_2.rpf", "x64/data/cdimages/scaleform_platform_pc.rpf", "x64/levels/gta5/lodlights.rpf", "x64/levels/gta5/paths.rpf", "x64/levels/gta5/waypointrec.rpf",
		"x64/models/cdimages/ped_mugshot_txds.rpf", "x64/patch/anim/expressions.rpf", "x64/patch/anim/networkdefs.rpf", "x64/patch/data/cdimages/scaleform_minigames.rpf", "x64/patch/data/cdimages/scaleform_minimap.rpf", "x64/patch/data/cdimages/scaleform_web.rpf", "x64/patch/data/effects/ptfx.rpf", "x64/patch/data/effects/ptfx_hi.rpf", "x64/patch/data/effects/ptfx_lo.rpf", "x64/patch/data/lang/american_rel.rpf",
		"x64/patch/data/lang/chinese_rel.rpf", "x64/patch/data/lang/chinesesimp_rel.rpf", "x64/patch/data/lang/french_rel.rpf", "x64/patch/data/lang/german_rel.rpf", "x64/patch/data/lang/italian_rel.rpf", "x64/patch/data/lang/japanese_rel.rpf", "x64/patch/data/lang/korean_rel.rpf", "x64/patch/data/lang/mexican_rel.rpf", "x64/patch/data/lang/polish_rel.rpf", "x64/patch/data/lang/portuguese_rel.rpf",
		"x64/patch/data/lang/russian_rel.rpf", "x64/patch/data/lang/spanish_rel.rpf", "x64/textures/script_txds.rpf", "x64/textures/vehicle_paint_ramps.rpf", "x64/textures/waterfog_txds.rpf", "x64/textures/waterfog_txds_dx.rpf"
	};

	private static readonly string[] HeapModelExts = new string[4] { ".ydd", ".ydr", ".yft", ".ytd" };

	private static readonly Regex BagModelStem = new Regex("(^|_)bag(_|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public static bool IsProstrelName(string name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return false;
		}
		if (name.Contains("panikamods", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (name.StartsWith("progmat_", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (name.StartsWith("panika", StringComparison.OrdinalIgnoreCase) && name.EndsWith("z.ydr", StringComparison.OrdinalIgnoreCase))
		{
			string text = name.Substring(6, name.Length - 6 - 5);
			if (text.Length > 0)
			{
				return text.All(char.IsDigit);
			}
			return false;
		}
		return false;
	}

	public static bool IsBackpackModelName(string name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return false;
		}
		if (!name.EndsWith("_u.ydd", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		if (!name.StartsWith("hand_", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		string text = name.Substring(5, name.Length - 5 - 6);
		if (text.Length > 0)
		{
			return text.All(char.IsDigit);
		}
		return false;
	}

	public static int CountBackpackModels(IReadOnlyCollection<string> names)
	{
		return Enumerable.Count(names, (string n) => IsBackpackModelName(LeafName(n)));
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

	private static string[] DetectTokens(Kind k)
	{
		return k switch
		{
			Kind.Zalazy => ZalazyDetectTokens, 
			Kind.GreenZone => GreenZoneDetectTokens, 
			Kind.Mcl => MclDetectTokens, 
			Kind.Capt => CaptDetectTokens, 
			Kind.Matka => MatkaDetectTokens, 
			_ => Array.Empty<string>(), 
		};
	}

	public static IReadOnlyDictionary<Kind, string> ClassifyNames(IReadOnlyCollection<string> names, out bool mclHatemods)
	{
		Dictionary<Kind, string> dictionary = new Dictionary<Kind, string>();
		string text = First(ZalazyDetectTokens);
		if (text != null)
		{
			dictionary[Kind.Zalazy] = text;
		}
		string text2 = First(GreenZoneDetectTokens);
		if (text2 != null)
		{
			dictionary[Kind.GreenZone] = text2;
		}
		if (CountBackpackModels(names) >= 3)
		{
			dictionary[Kind.Backpack] = names.First((string n) => IsBackpackModelName(LeafName(n ?? "")));
		}
		string text3 = names.FirstOrDefault((string n) => IsProstrelName(LeafName(n ?? "")));
		if (text3 != null)
		{
			dictionary[Kind.Prostrel] = text3;
		}
		string text4 = First(CaptDetectTokens);
		if (text4 != null)
		{
			dictionary[Kind.Capt] = text4;
		}
		mclHatemods = false;
		string text5 = First(MclDetectTokens);
		if (text5 != null)
		{
			dictionary[Kind.Mcl] = text5;
			mclHatemods = MatchesAny(names, MclHatemodsTokens) && !MatchesAny(names, MclWorkingTokens);
		}
		return dictionary;
		string? First(string[] tokens)
		{
			return names.FirstOrDefault((string n) => tokens.Any((string t) => (n ?? "").Contains(t, StringComparison.OrdinalIgnoreCase)));
		}
	}

	private static bool ClassifiesAs(Kind kind, IReadOnlyCollection<string> names)
	{
		return kind switch
		{
			Kind.Backpack => CountBackpackModels(names) >= 3, 
			Kind.Prostrel => names.Any((string n) => IsProstrelName(LeafName(n))), 
			Kind.Zapretki => ReduxShipsScanner.BansHit(names.Select(LeafName).ToList()) != null, 
			_ => MatchesAny(names, DetectTokens(kind)), 
		};
	}

	private static bool ShouldStrip(Kind kind, string name)
	{
		switch (kind)
		{
		case Kind.Backpack:
			return IsBackpackModelName(name);
		case Kind.Prostrel:
			return IsProstrelName(name);
		case Kind.Zapretki:
			return ReduxShipsScanner.IsBansFile(name);
		case Kind.Mcl:
			return MclStripTokens.Any((string t) => name.Contains(t, StringComparison.OrdinalIgnoreCase));
		case Kind.Capt:
			return name.Contains("heix", StringComparison.OrdinalIgnoreCase);
		case Kind.Matka:
			return MatkaDetectTokens.Any((string t) => name.Contains(t, StringComparison.OrdinalIgnoreCase));
		case Kind.Zalazy:
			if (!ZalazyStripTokens.Any((string t) => name.Contains(t, StringComparison.OrdinalIgnoreCase)))
			{
				return ZalazyStripExact.Contains(name);
			}
			return true;
		default:
			if (!GreenZoneStripExact.Contains(name) && !name.StartsWith("gz_", StringComparison.OrdinalIgnoreCase) && !name.StartsWith("mirz_", StringComparison.OrdinalIgnoreCase) && !name.Contains("greenzone", StringComparison.OrdinalIgnoreCase) && !name.Contains("zz_green_zones", StringComparison.OrdinalIgnoreCase) && !name.StartsWith("zz_gz_", StringComparison.OrdinalIgnoreCase) && !name.Contains("processfeliks", StringComparison.OrdinalIgnoreCase))
			{
				return name.Contains("mrzfl", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
	}

	private static bool ReduxWroteInto(string rpfPath, IReadOnlyCollection<string>? owned)
	{
		if (owned == null || owned.Count == 0)
		{
			return false;
		}
		string prefix = NormalizeArchivePath(rpfPath) + "/";
		return owned.Any((string o) => o.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
	}

	public static DetectResult Detect(string updateRpfPath, IReadOnlyCollection<string>? reduxOwnedPaths = null)
	{
		List<string> zal = new List<string>();
		List<string> gz = new List<string>();
		List<string> bp = new List<string>();
		List<string> pr = new List<string>();
		List<string> rdx = new List<string>();
		List<string> mcl = new List<string>();
		List<string> cpt = new List<string>();
		List<string> mtk = new List<string>();
		List<string> zap = new List<string>();
		bool rZal = false;
		bool rGz = false;
		bool rPr = false;
		bool rMcl = false;
		bool rMclHatemods = false;
		bool rBp = false;
		bool rCpt = false;
		bool rMtk = false;
		bool rZap = false;
		try
		{
			if (!File.Exists(updateRpfPath))
			{
				return new DetectResult(ForeignZalazy: false, ForeignGreenZone: false, zal, gz, ForeignBackpack: false, bp, ForeignProstrel: false, pr);
			}
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpfPath);
			HashSet<string> registered = RegisteredRpfPaths(rageArchiveWrapper.Root);
			WalkRpfEntries(rageArchiveWrapper.Root, "update:/", 0, (string path, IArchiveBinaryFile bin) =>
			{
				bool owned;
				if (!IsOwnPath(path) && (bin.Size <= 67108864 || ReduxWroteInto(path, reduxOwnedPaths)) && GameLoads(path, registered))
				{
					owned = IsReduxOwned(path, reduxOwnedPaths);
					List<string> list = CollectLeafNames(bin, out var viaHeap);
					if (list.Count != 0)
					{
						if (viaHeap)
						{
							if (IsHeapBackpackPack(list))
							{
								if (owned || ReduxShipsSignatureUnder(path, reduxOwnedPaths, Kind.Backpack))
								{
									rBp = true;
									rdx.Add(path);
								}
								else
								{
									bp.Add(path);
								}
							}
						}
						else
						{
							if (MatchesAny(list, ZalazyDetectTokens))
							{
								if (Redux(Kind.Zalazy))
								{
									rZal = true;
									rdx.Add(path);
								}
								else
								{
									zal.Add(path);
								}
							}
							if (MatchesAny(list, GreenZoneDetectTokens))
							{
								if (Redux(Kind.GreenZone))
								{
									rGz = true;
									rdx.Add(path);
								}
								else
								{
									gz.Add(path);
								}
							}
							if (CountBackpackModels(list) >= 3)
							{
								if (Redux(Kind.Backpack))
								{
									rBp = true;
									rdx.Add(path);
								}
								else
								{
									bp.Add(path);
								}
							}
							if (ClassifiesAs(Kind.Prostrel, list))
							{
								if (Redux(Kind.Prostrel))
								{
									rPr = true;
									rdx.Add(path);
								}
								else
								{
									pr.Add(path);
								}
							}
							if (MatchesAny(list, MclDetectTokens))
							{
								if (!Redux(Kind.Mcl))
								{
									mcl.Add(path);
								}
								else
								{
									rdx.Add(path);
									if (MatchesAny(list, MclHatemodsTokens) && !MatchesAny(list, MclWorkingTokens))
									{
										rMclHatemods = true;
									}
									else
									{
										rMcl = true;
									}
								}
							}
							if (MatchesAny(list, CaptDetectTokens))
							{
								if (Redux(Kind.Capt))
								{
									rCpt = true;
									rdx.Add(path);
								}
								else
								{
									cpt.Add(path);
								}
							}
							if (MatchesAny(list, MatkaDetectTokens))
							{
								if (Redux(Kind.Matka))
								{
									rMtk = true;
									rdx.Add(path);
								}
								else
								{
									mtk.Add(path);
								}
							}
							if (ClassifiesAs(Kind.Zapretki, list))
							{
								if (Redux(Kind.Zapretki))
								{
									rZap = true;
									rdx.Add(path);
								}
								else
								{
									zap.Add(path);
								}
							}
						}
					}
				}
				bool Redux(Kind k)
				{
					if (!owned)
					{
						return ReduxShipsSignatureUnder(path, reduxOwnedPaths, k);
					}
					return true;
				}
			});
		}
		catch
		{
		}
		return new DetectResult(zal.Count > 0, gz.Count > 0, zal, gz, bp.Count > 0, bp, pr.Count > 0, pr, rZal, rGz, rPr, rdx.Distinct(StringComparer.OrdinalIgnoreCase).ToList(), mcl.Count > 0, rMcl, mcl, rMclHatemods, rBp, cpt.Count > 0, rCpt, cpt, mtk.Count > 0, rMtk, mtk, zap.Count > 0, rZap, zap);
	}

	public static RemoveResult StripReduxHatemodsMcl(string updateRpfPath)
	{
		if (!File.Exists(updateRpfPath))
		{
			throw new FileNotFoundException("update.rpf not found", updateRpfPath);
		}
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(updateRpfPath);
		List<IArchiveBinaryFile> targets = new List<IArchiveBinaryFile>();
		WalkRpfEntries(rageArchiveWrapper.Root, "update:/", 0, (string path, IArchiveBinaryFile bin) =>
		{
			if (!IsOwnPath(path) && bin.Size <= 67108864)
			{
				targets.Add(bin);
			}
		});
		int num = 0;
		int num2 = 0;
		List<string> list = new List<string>();
		foreach (IArchiveBinaryFile item in targets)
		{
			byte[] array;
			using (MemoryStream memoryStream = new MemoryStream())
			{
				item.Export(memoryStream);
				array = memoryStream.ToArray();
			}
			int num3 = 0;
			byte[] array2 = null;
			try
			{
				using MemoryStream memoryStream2 = new MemoryStream();
				memoryStream2.Write(array, 0, array.Length);
				memoryStream2.Position = 0L;
				using (RageArchiveWrapper7 rageArchiveWrapper2 = RageArchiveWrapper7.Open(memoryStream2, item.Name, leaveOpen: true))
				{
					num3 = DeleteHatemodsMclPlacement(rageArchiveWrapper2.Root, 0);
					if (num3 == 0)
					{
						continue;
					}
					rageArchiveWrapper2.Flush();
					goto IL_00f8;
				}
				IL_00f8:
				array2 = memoryStream2.ToArray();
				goto IL_0114;
			}
			catch
			{
			}
			continue;
			IL_0114:
			if (array2 != null)
			{
				item.Import(new MemoryStream(array2));
				item.IsCompressed = false;
				item.IsEncrypted = false;
				item.UncompressedSize = (uint)array2.Length;
				num += num3;
				num2++;
				if (!string.IsNullOrEmpty(item.Name))
				{
					list.Add(item.Name);
				}
			}
		}
		if (num == 0)
		{
			return new RemoveResult(0, 0, 0, Array.Empty<string>());
		}
		rageArchiveWrapper.Flush();
		return new RemoveResult(num, num2, 0, list);
	}

	private static int DeleteHatemodsMclPlacement(IArchiveDirectory dir, int depth)
	{
		if (depth > 4)
		{
			return 0;
		}
		int num = 0;
		List<IArchiveFile> list = dir.GetFiles().ToList();
		if (list.Any((IArchiveFile f) => string.Equals(f.Name, "hatezmcl.ytyp", StringComparison.OrdinalIgnoreCase)))
		{
			foreach (IArchiveFile item in list)
			{
				string text = item.Name ?? "";
				if (text.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase) || text.Equals("_manifest.ymf", StringComparison.OrdinalIgnoreCase))
				{
					try
					{
						dir.DeleteFile(item);
						num++;
					}
					catch
					{
					}
				}
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory dir2 in directories)
		{
			num += DeleteHatemodsMclPlacement(dir2, depth + 1);
		}
		return num;
	}

	public static RemoveResult RemoveForeign(string updateRpfPath, Kind kind, IReadOnlyCollection<string>? reduxOwnedPaths = null, bool includeRedux = false)
	{
		if (!File.Exists(updateRpfPath))
		{
			throw new FileNotFoundException("update.rpf not found", updateRpfPath);
		}
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(updateRpfPath);
		HashSet<string> registered = RegisteredRpfPaths(rageArchiveWrapper.Root);
		List<IArchiveBinaryFile> targets = new List<IArchiveBinaryFile>();
		WalkRpfEntries(rageArchiveWrapper.Root, "update:/", 0, (string path, IArchiveBinaryFile bin) =>
		{
			if (!IsOwnPath(path) && GameLoads(path, registered) && (includeRedux || !IsReduxOwned(path, reduxOwnedPaths)) && (includeRedux || !ReduxShipsSignatureUnder(path, reduxOwnedPaths, kind)) && (bin.Size <= 67108864 || (includeRedux && ReduxWroteInto(path, reduxOwnedPaths))))
			{
				targets.Add(bin);
			}
		});
		int num = 0;
		int num2 = 0;
		List<string> list = new List<string>();
		foreach (IArchiveBinaryFile item in targets)
		{
			byte[] array;
			using (MemoryStream memoryStream = new MemoryStream())
			{
				item.Export(memoryStream);
				array = memoryStream.ToArray();
			}
			if (ReduxShipsScanner.HasShiftedNames(array, array.Length))
			{
				if (kind != Kind.Backpack)
				{
					continue;
				}
				List<string> list2 = ReduxShipsScanner.NamesFromBytes(array, array.Length, item.Name);
				if (list2 != null && IsHeapBackpackPack(list2))
				{
					byte[] array2;
					try
					{
						array2 = BuildEmptyRpf(item.Name);
					}
					catch
					{
						continue;
					}
					item.Import(new MemoryStream(array2));
					item.IsCompressed = false;
					item.IsEncrypted = false;
					item.UncompressedSize = (uint)array2.Length;
					num += CountBackpackModels(list2);
					num2++;
					if (!string.IsNullOrEmpty(item.Name))
					{
						list.Add(item.Name);
					}
				}
				continue;
			}
			int num3 = 0;
			byte[] array3 = null;
			try
			{
				using MemoryStream memoryStream2 = new MemoryStream();
				memoryStream2.Write(array, 0, array.Length);
				memoryStream2.Position = 0L;
				using (RageArchiveWrapper7 rageArchiveWrapper2 = RageArchiveWrapper7.Open(memoryStream2, item.Name, leaveOpen: true))
				{
					List<string> list3 = new List<string>();
					WalkNames(rageArchiveWrapper2.Root, list3, 0);
					if (ClassifiesAs(kind, list3))
					{
						num3 = DeleteSignatureFiles(rageArchiveWrapper2.Root, kind, 0);
						if (num3 != 0)
						{
							rageArchiveWrapper2.Flush();
							goto IL_0204;
						}
					}
				}
				goto end_IL_017f;
				IL_0204:
				array3 = memoryStream2.ToArray();
				goto IL_0220;
				end_IL_017f:;
			}
			catch
			{
			}
			continue;
			IL_0220:
			if (array3 != null)
			{
				item.Import(new MemoryStream(array3));
				item.IsCompressed = false;
				item.IsEncrypted = false;
				item.UncompressedSize = (uint)array3.Length;
				num += num3;
				num2++;
				if (!string.IsNullOrEmpty(item.Name))
				{
					list.Add(item.Name);
				}
			}
		}
		if (num == 0)
		{
			return new RemoveResult(0, 0, 0, Array.Empty<string>());
		}
		rageArchiveWrapper.Flush();
		return new RemoveResult(num, num2, 0, list);
	}

	private static void WalkRpfEntries(IArchiveDirectory dir, string prefix, int depth, Action<string, IArchiveBinaryFile> action)
	{
		if (depth > 6)
		{
			return;
		}
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (archiveFile.Name != null && archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) && archiveFile is IArchiveBinaryFile arg)
			{
				try
				{
					action(prefix + archiveFile.Name, arg);
				}
				catch
				{
				}
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			WalkRpfEntries(archiveDirectory, prefix + archiveDirectory.Name + "/", depth + 1, action);
		}
	}

	private static bool IsReduxOwned(string path, IReadOnlyCollection<string>? owned)
	{
		if (owned == null || owned.Count == 0)
		{
			return false;
		}
		return owned.Contains(NormalizeArchivePath(path));
	}

	public static string NormalizeArchivePath(string path)
	{
		string text = (path ?? string.Empty).Replace('\\', '/').Trim().TrimStart('/');
		if (text.StartsWith("update:/", StringComparison.OrdinalIgnoreCase))
		{
			text = text.Substring("update:/".Length);
		}
		return text.Trim('/').ToLowerInvariant();
	}

	internal static HashSet<string> RegisteredRpfPaths(IArchiveDirectory root)
	{
		byte[] contentXml = null;
		byte[] imagesMeta = null;
		try
		{
			IArchiveFile archiveFile = root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
			if (archiveFile != null)
			{
				contentXml = ZalazyService.ReadEntryDecoded(archiveFile);
			}
		}
		catch
		{
		}
		try
		{
			IArchiveDirectory archiveDirectory = root;
			string[] parts = "common/data/levels/gta5/images.meta".Split('/');
			int i;
			for (i = 0; i < parts.Length - 1; i++)
			{
				if (archiveDirectory == null)
				{
					break;
				}
				archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory x) => x.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
			}
			IArchiveFile archiveFile2 = archiveDirectory?.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
			if (archiveFile2 != null)
			{
				imagesMeta = ZalazyService.ReadEntryDecoded(archiveFile2);
			}
		}
		catch
		{
		}
		return RegisteredRpfPaths(contentXml, imagesMeta);
	}

	public static HashSet<string> RegisteredRpfPaths(byte[]? contentXml, byte[]? imagesMeta)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		try
		{
			if (contentXml != null)
			{
				foreach (XElement item in XDocument.Parse(ZalazyService.DecodeText(contentXml)).Root?.Element("dataFiles")?.Elements("Item") ?? Enumerable.Empty<XElement>())
				{
					string text = ZalazyService.UpdateRelPath(item.Element("filename")?.Value);
					if (text != null)
					{
						hashSet.Add(text);
					}
				}
			}
		}
		catch
		{
		}
		try
		{
			if (imagesMeta != null)
			{
				foreach (string item2 in VectorMapDetector.ImagesMetaRpfs(ZalazyService.DecodeText(imagesMeta)))
				{
					hashSet.Add(item2.ToLowerInvariant());
				}
			}
		}
		catch
		{
		}
		return hashSet;
	}

	public static bool GameLoads(string path, HashSet<string> registered)
	{
		string text = NormalizeArchivePath((path ?? string.Empty).Replace("%PLATFORM%", "x64", StringComparison.OrdinalIgnoreCase));
		if (!registered.Contains(text) && !VanillaUpdateRpfs.Contains(text) && !text.StartsWith("dlc_patch/", StringComparison.OrdinalIgnoreCase))
		{
			return text.Contains("dlcpacks/", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static bool IsOwnPath(string path)
	{
		return OwnRelPaths.Contains(NormalizeArchivePath((path ?? string.Empty).Replace("%PLATFORM%", "x64", StringComparison.OrdinalIgnoreCase)));
	}

	private static bool ReduxShipsSignatureUnder(string rpfPath, IReadOnlyCollection<string>? owned, Kind kind)
	{
		if (owned == null || owned.Count == 0)
		{
			return false;
		}
		string value = NormalizeArchivePath(rpfPath) + "/";
		foreach (string item in owned)
		{
			if (item.StartsWith(value, StringComparison.OrdinalIgnoreCase))
			{
				string leaf = LeafName(item);
				if (kind switch
				{
					Kind.Backpack => IsBackpackModelName(leaf), 
					Kind.Prostrel => IsProstrelName(leaf), 
					Kind.Zapretki => ReduxShipsScanner.IsBansFile(leaf), 
					_ => DetectTokens(kind).Any((string t) => leaf.Contains(t, StringComparison.OrdinalIgnoreCase)), 
				})
				{
					return true;
				}
			}
		}
		return false;
	}

	private static bool MatchesAny(IReadOnlyCollection<string> names, string[] tokens)
	{
		return names.Any((string n) => tokens.Any((string t) => n.Contains(t, StringComparison.OrdinalIgnoreCase)));
	}

	private static List<string> CollectLeafNames(IArchiveBinaryFile rpfEntry)
	{
		bool viaHeap;
		return CollectLeafNames(rpfEntry, out viaHeap);
	}

	private static List<string> CollectLeafNames(IArchiveBinaryFile rpfEntry, out bool viaHeap)
	{
		viaHeap = false;
		List<string> list = new List<string>();
		try
		{
			using MemoryStream memoryStream = new MemoryStream();
			rpfEntry.Export(memoryStream);
			if (memoryStream.TryGetBuffer(out var buffer))
			{
				byte[] array = buffer.Array;
				if (array != null && ReduxShipsScanner.HasShiftedNames(array, (int)memoryStream.Length))
				{
					List<string> list2 = ReduxShipsScanner.NamesFromBytes(array, (int)memoryStream.Length, rpfEntry.Name);
					if (list2 != null)
					{
						viaHeap = true;
						list.AddRange(list2);
					}
					return list;
				}
			}
			memoryStream.Position = 0L;
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(memoryStream, rpfEntry.Name, leaveOpen: true);
			WalkNames(rageArchiveWrapper.Root, list, 0);
		}
		catch
		{
		}
		return list;
	}

	internal static bool IsHeapBackpackPack(IReadOnlyCollection<string> names)
	{
		if (CountBackpackModels(names) < 3)
		{
			return false;
		}
		foreach (string name in names)
		{
			string text = name;
			if (text == null)
			{
				text = "";
			}
			string text2 = LeafName(text);
			string ext = Path.GetExtension(text2);
			if (HeapModelExts.Any((string e) => e.Equals(ext, StringComparison.OrdinalIgnoreCase)) && !text2.StartsWith("hand_", StringComparison.OrdinalIgnoreCase) && !BagModelStem.IsMatch(Path.GetFileNameWithoutExtension(text2)))
			{
				return false;
			}
		}
		return true;
	}

	internal static byte[] BuildEmptyRpf(string name)
	{
		using MemoryStream memoryStream = new MemoryStream();
		using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Create(memoryStream, name, leaveOpen: true))
		{
			rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
			rageArchiveWrapper.Flush();
		}
		return memoryStream.ToArray();
	}

	private static void WalkNames(IArchiveDirectory dir, List<string> acc, int depth)
	{
		if (depth > 4 || acc.Count > 8000)
		{
			return;
		}
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			acc.Add(archiveFile.Name);
			if (archiveFile.Name == null || !archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !(archiveFile is IArchiveBinaryFile archiveBinaryFile))
			{
				continue;
			}
			try
			{
				using MemoryStream memoryStream = new MemoryStream();
				archiveBinaryFile.Export(memoryStream);
				memoryStream.Position = 0L;
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(memoryStream, archiveFile.Name, leaveOpen: true);
				WalkNames(rageArchiveWrapper.Root, acc, depth + 1);
			}
			catch
			{
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		for (int i = 0; i < directories.Length; i++)
		{
			WalkNames(directories[i], acc, depth);
		}
	}

	private static int DeleteSignatureFiles(IArchiveDirectory dir, Kind kind, int depth)
	{
		if (depth > 4)
		{
			return 0;
		}
		int num = 0;
		foreach (IArchiveFile item in dir.GetFiles().ToList())
		{
			string text = item.Name ?? "";
			if (text.Length > 0 && ShouldStrip(kind, text))
			{
				try
				{
					dir.DeleteFile(item);
					num++;
				}
				catch
				{
				}
			}
		}
		if (kind == Kind.Capt && num > 0)
		{
			List<IArchiveFile> list = dir.GetFiles().ToList();
			if (list.Count == 1 && string.Equals(list[0].Name, "_manifest.ymf", StringComparison.OrdinalIgnoreCase))
			{
				try
				{
					dir.DeleteFile(list[0]);
					num++;
				}
				catch
				{
				}
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory dir2 in directories)
		{
			num += DeleteSignatureFiles(dir2, kind, depth + 1);
		}
		return num;
	}
}
