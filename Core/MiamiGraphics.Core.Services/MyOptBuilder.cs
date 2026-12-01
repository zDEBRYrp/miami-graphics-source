using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using MiamiGraphics.Core.Injector;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core.Services;

public static class MyOptBuilder
{
	public sealed record Source(string Path, string ArchiveName, bool IsBase);

	public sealed class ItemStat
	{
		public string Key { get; init; } = "";

		public bool FromBase { get; set; }

		public int Files { get; set; }

		public int Models { get; set; }

		public int Textures { get; set; }

		public int Ymaps { get; set; }

		public int Interiors { get; set; }

		public int Sets { get; set; }

		public long Bytes { get; set; }
	}

	private sealed record Entry(string Name, long Size, string Item, bool IsBase, IArchiveFile File);

	public const string MainFile = "my_opt.rpf";

	public const string TexFile = "my_opt_tex.rpf";

	public const int MaxTexLevel = 2;

	public const int MinSide = 128;

	private const int StubBytes = 2048;

	private const int YtdStubBytes = 4096;

	public static readonly IReadOnlyList<string> Items = new string[26]
	{
		"tex.buildings", "tex.roads", "grass", "light", "litter.trash", "litter.bins", "litter.weeds", "shops.shelves", "shops.fridges", "shops.liquor",
		"shops.clothes", "shops.guns", "int.shops", "int.gunshops", "int.barber", "int.tattoo", "int.other", "props.signs", "props.barrels", "props.barriers",
		"props.boxes", "props.booths", "props.hydrants", "props.bushes", "props.other", "base.other"
	};

	private const RegexOptions Rx = RegexOptions.Compiled | RegexOptions.CultureInvariant;

	private static readonly (string Item, Regex Re)[] ModelRules = new (string, Regex)[19]
	{
		("shops.fridges", new Regex("^(v_\\w*fridge|prop_bar_\\w*fridge|prop_\\w*beerfridge|prop_vend_fridge)", RegexOptions.Compiled | RegexOptions.CultureInvariant)),
		("shops.liquor", new Regex("^(v_ret_ml_(liq|beer|win|spirit|whisk|vodka|bott)|v_10_)", RegexOptions.Compiled | RegexOptions.CultureInvariant)),
		("shops.guns", new Regex("^(v_7_|v_22_|v_ilev_gc_|v_ret_gc_|v_ilev_gunhook|v_gun_|prop_gun_case|prop_box_ammo|prop_ld_ammo)", RegexOptions.Compiled | RegexOptions.CultureInvariant)),
		("shops.clothes", new Regex("^(v_ret_ps_|v_ret_csr_|v_ret_ch_|v_\\w*clothes|prop_\\w*clothes|v_ret_\\w*(shoe|shirt|jean|hat|rail|rack))", RegexOptions.Compiled | RegexOptions.CultureInvariant)),
		("int.tattoo", new Regex("^(v_ret_ta_|v_\\w*tattoo|prop_tattoo)", RegexOptions.Compiled | RegexOptions.CultureInvariant)),
		("int.barber", new Regex("^(v_ret_hd_|v_\\w*barber|v_38_|prop_barber)", RegexOptions.Compiled | RegexOptions.CultureInvariant)),
		("shops.shelves", new Regex("^(v_ret_247|v_66_|v_68_|v_ret_ml_|v_ret_gs_|v_ret_\\w*shelf|v_ret_\\w*donut)", RegexOptions.Compiled | RegexOptions.CultureInvariant)),
		("litter.bins", new Regex("^(prop_bin|prop_recyclebin|prop_cs_bin|prop_dumpster|prop_wheelie|p_bin)", RegexOptions.Compiled | RegexOptions.CultureInvariant)),
		("litter.weeds", new Regex("^(prop_weed|prop_dryweed|prop_dry_weed|weeddry|prop_veg_crop|prop_grass_dry|prop_tall_drygrass)", RegexOptions.Compiled | RegexOptions.CultureInvariant)),
		("grass", new Regex("^(prop_veg_grass|prop_grass_|prop_tall_grass|prop_bush_grass)", RegexOptions.Compiled | RegexOptions.CultureInvariant)),
		("litter.trash", new Regex("^(prop_rub|prop_litter|prop_cs_(rub|litter|paper|bottle|can_|cup|burger|crisps|cig|fries|food|cardbox)|rub_|prop_binbag|prop_cardpile|prop_cardbord(?!box)|prop_paper|ng_proc_|prop_food_|prop_ff_|prop_bottle|prop_beer_bot|prop_can_|prop_cup|prop_cigar|prop_rag|prop_trolley|prop_skid_trolley|prop_shopping|prop_news_(?!disp)|prop_amb_|prop_bread|p_cs_|prop_ld_(rub|bottle|can|cup|paper|litter)|prop_sack)", RegexOptions.Compiled | RegexOptions.CultureInvariant)),
		("props.signs", new Regex("^(prop_\\w*sign|prop_bollard|prop_traffic_?div|prop_warn|prop_parknmeter|prop_road_?post)", RegexOptions.Compiled | RegexOptions.CultureInvariant)),
		("props.barrels", new Regex("^(prop_barrel|prop_oil|prop_jerrycan|prop_ld_jerrycan|prop_gascan|prop_gas_can|prop_paint|prop_cs_paint|prop_drum)", RegexOptions.Compiled | RegexOptions.CultureInvariant)),
		("props.barriers", new Regex("^(prop_barrier|prop_barier|prop_mp_barrier|prop_mp_arrow_barrier|prop_roadcone|prop_mp_cone|prop_conc_?block|prop_mp_conc|prop_plas_barier|prop_barricade|prop_fncconstruc|prop_traffic_cone|prop_cone|prop_road_?barrier|prop_sec_barrier|prop_water_barrier)", RegexOptions.Compiled | RegexOptions.CultureInvariant)),
		("props.boxes", new Regex("^(prop_box|prop_crate|prop_cratepile|prop_cardbordbox|prop_pallet|prop_skid_box|prop_woodpile|prop_mb_crate|prop_lev_crate|prop_ld_crate|prop_ld_box|prop_cs_box|prop_cash_crate|prop_mb_cargo)", RegexOptions.Compiled | RegexOptions.CultureInvariant)),
		("props.booths", new Regex("^(prop_phonebox|prop_phone_?booth|prop_news_disp|prop_newsstand|prop_postbox|prop_mailbox|prop_telebox)", RegexOptions.Compiled | RegexOptions.CultureInvariant)),
		("props.hydrants", new Regex("^(prop_fire_hydrant|prop_hydrant)", RegexOptions.Compiled | RegexOptions.CultureInvariant)),
		("props.bushes", new Regex("^(prop_bush|prop_veg_|prop_shrub|prop_hedge|prop_plant_|prop_pot_plant|prop_potted|prop_agave|prop_cactus|prop_fern|prop_desert_?(bush|plant))", RegexOptions.Compiled | RegexOptions.CultureInvariant)),
		("props.other", new Regex("^(prop_elecbox|prop_elec_box|prop_fire_exting|prop_extinguisher|prop_tyre|prop_tire|prop_utilbox)", RegexOptions.Compiled | RegexOptions.CultureInvariant))
	};

	private static readonly Dictionary<string, string> PropSets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["v_rubbish"] = "litter.trash",
		["procobj"] = "litter.trash",
		["v_fastfood"] = "litter.trash",
		["v_bush"] = "litter.weeds",
		["v_construction"] = "props.barriers",
		["v_storage"] = "props.boxes",
		["int_retail"] = "shops.shelves",
		["v_utility"] = "props.other",
		["v_office"] = "props.other"
	};

	private static readonly Dictionary<string, string> Interiors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["v_int_7"] = "int.gunshops",
		["v_int_22"] = "int.gunshops",
		["v_int_38"] = "int.barber",
		["v_int_10"] = "int.shops",
		["v_int_66"] = "int.shops",
		["v_int_68"] = "int.shops"
	};

	private static readonly Dictionary<uint, string> MloNames = BuildMloNames();

	private static readonly Regex GrassYmap = new Regex("grass", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex RegionName = new Regex("^[a-z]{2,3}\\d_\\d", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex InteriorYtyp = new Regex("^v_int_\\d+$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex RoadTex = new Regex("(^|_)(rd|rds|road|roads|roadsb|rdb|hw|hwy|highway|freeway|frwy|street|streets|junc|jnc|pavement|pave|kerb|curb|sidewalk|asphalt|tarmac|roadlines|lines|bridge|tunnel)(\\d+[a-z]?)?($|_)|^hw\\d|^rd\\d|road", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static Dictionary<uint, string> BuildMloNames()
	{
		Dictionary<uint, string> map = new Dictionary<uint, string>();
		Add("int.tattoo", new string[5] { "v_tattoo", "v_tattoo2", "v_tattoo_2", "v_tattoo_01", "v_tattooparlour" });
		Add("int.barber", new string[4] { "v_barbers", "v_barber", "v_barbershop", "v_hairdresser" });
		Add("int.gunshops", new string[5] { "v_gun", "v_gun2", "v_gunshop", "v_gunclub", "v_ammunation" });
		Add("int.shops", new string[16]
		{
			"v_247", "v_shop_247", "v_247shop", "v_gasstation", "v_gas_station", "v_ltd", "v_liquor", "v_liquorstore", "v_robsliquor", "v_clotheslo",
			"v_clothesmid", "v_clotheshi", "v_ponsonbys", "v_suburban", "v_binco", "v_discount"
		});
		return map;
		void Add(string item, string[] names)
		{
			foreach (string text in names)
			{
				map[JenkHash.GenHash(text)] = item;
			}
		}
	}

	public static bool IsModel(string ext)
	{
		switch (ext)
		{
		case ".ydr":
		case ".yft":
		case ".ydd":
			return true;
		default:
			return false;
		}
	}

	public static string Classify(string fileName, long size, Func<byte[]?>? readYtyp = null)
	{
		string path = Path.GetFileName(fileName).ToLowerInvariant();
		string extension = Path.GetExtension(path);
		string text = Path.GetFileNameWithoutExtension(path);
		int num = text.IndexOf('+');
		if (num > 0)
		{
			text = text.Substring(0, num);
		}
		switch (extension)
		{
		case ".ymap":
			if (!GrassYmap.IsMatch(text))
			{
				return "base.other";
			}
			return "grass";
		case ".ytyp":
		{
			if (PropSets.TryGetValue(text, out string value))
			{
				return value;
			}
			if (Interiors.TryGetValue(text, out string value2))
			{
				return value2;
			}
			if (InteriorYtyp.IsMatch(text))
			{
				return InteriorByMlo(readYtyp?.Invoke()) ?? "int.other";
			}
			if (!RegionName.IsMatch(text))
			{
				return "props.other";
			}
			return "base.other";
		}
		case ".ytd":
			if (size < 4096)
			{
				string text3 = ByModelName(text);
				if (text3 != null)
				{
					return text3;
				}
			}
			if (!RoadTex.IsMatch(text))
			{
				return "tex.buildings";
			}
			return "tex.roads";
		case ".ydr":
		case ".ydd":
		case ".yft":
		case ".ybn":
		{
			string text2 = ByModelName(text);
			if (text2 != null)
			{
				return text2;
			}
			if (extension == ".ybn")
			{
				return "base.other";
			}
			if (size < 2048 && ModPackSanitizer.IsVanillaLikeName(text))
			{
				return "props.other";
			}
			if (!ModPackSanitizer.IsVanillaLikeName(text))
			{
				return "base.other";
			}
			return "light";
		}
		default:
			return "base.other";
		}
	}

	private static string? ByModelName(string stem)
	{
		(string, Regex)[] modelRules = ModelRules;
		for (int i = 0; i < modelRules.Length; i++)
		{
			(string, Regex) tuple = modelRules[i];
			var (result, _) = tuple;
			if (tuple.Item2.IsMatch(stem))
			{
				return result;
			}
		}
		return null;
	}

	private static string? InteriorByMlo(byte[]? ytyp)
	{
		if (ytyp == null)
		{
			return null;
		}
		try
		{
			YtypFile ytypFile = new YtypFile();
			ytypFile.Load(ytyp);
			foreach (MloArchetype item in (ytypFile.AllArchetypes ?? Array.Empty<Archetype>()).OfType<MloArchetype>())
			{
				if (MloNames.TryGetValue(item._BaseArchetypeDef.name.Hash, out string value))
				{
					return value;
				}
			}
		}
		catch
		{
		}
		return null;
	}

	private static int GroupOrder(string item)
	{
		return (!item.StartsWith("tex.", StringComparison.Ordinal)) ? 1 : 0;
	}

	private static List<Entry> Walk(IReadOnlyList<(RageArchiveWrapper7 Arc, bool IsBase)> archives)
	{
		List<Entry> list = new List<Entry>();
		foreach (var archive in archives)
		{
			RageArchiveWrapper7 item = archive.Arc;
			bool isBase = archive.IsBase;
			Dictionary<string, Entry> mine = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
			Dir(item.Root);
			list.AddRange(mine.Values);
			void Dir(IArchiveDirectory d)
			{
				IArchiveFile[] files = d.GetFiles();
				foreach (IArchiveFile f in files)
				{
					string text = f.Name ?? "";
					if (text.Length != 0)
					{
						string text2 = Path.GetExtension(text).ToLowerInvariant();
						string item2 = ((text2 == ".rpf") ? "base.other" : Classify(text, f.Size, (text2 == ".ytyp") ? ((Func<byte[]>)(() => InteriorVanillaSource.Read(f))) : null));
						mine[text] = new Entry(text.ToLowerInvariant(), f.Size, item2, isBase, f);
					}
				}
				IArchiveDirectory[] directories = d.GetDirectories();
				for (int i = 0; i < directories.Length; i++)
				{
					Dir(directories[i]);
				}
			}
		}
		return list;
	}

	private static List<Entry> Pick(List<Entry> all, ISet<string>? items)
	{
		HashSet<string> hashSet = (from e in all
			where e.IsBase
			select e.Item).ToHashSet(StringComparer.Ordinal);
		HashSet<string> hashSet2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		List<Entry> list = new List<Entry>();
		foreach (Entry item in all.OrderBy((Entry e) => (!e.IsBase) ? 1 : 0))
		{
			if ((items == null || items.Contains(item.Item)) && (item.IsBase || !hashSet.Contains(item.Item)) && hashSet2.Add(item.Name))
			{
				list.Add(item);
			}
		}
		return list;
	}

	private static List<(RageArchiveWrapper7 Arc, bool IsBase)> OpenAll(IReadOnlyList<Source> sources)
	{
		List<(RageArchiveWrapper7, bool)> list = new List<(RageArchiveWrapper7, bool)>();
		try
		{
			foreach (Source source in sources)
			{
				FileStream fileStream = new FileStream(source.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
				try
				{
					list.Add((RageArchiveWrapper7.Open(fileStream, source.ArchiveName), source.IsBase));
				}
				catch
				{
					fileStream.Dispose();
					throw;
				}
			}
			return list;
		}
		catch
		{
			foreach (var item in list)
			{
				item.Item1.Dispose();
			}
			throw;
		}
	}

	public static List<ItemStat> Scan(IReadOnlyList<Source> sources, IReadOnlyList<(RageArchiveWrapper7 Arc, bool IsBase)>? opened = null)
	{
		List<(RageArchiveWrapper7, bool)> list = OpenAll(sources);
		try
		{
			List<Entry> list2 = Pick(Walk(list.Concat(opened ?? Array.Empty<(RageArchiveWrapper7, bool)>()).ToList()), null);
			Dictionary<string, ItemStat> stats = new Dictionary<string, ItemStat>(StringComparer.Ordinal);
			foreach (Entry item2 in list2)
			{
				if (!stats.TryGetValue(item2.Item, out ItemStat value))
				{
					Dictionary<string, ItemStat> dictionary = stats;
					string item = item2.Item;
					ItemStat itemStat = new ItemStat
					{
						Key = item2.Item,
						FromBase = item2.IsBase
					};
					value = itemStat;
					dictionary[item] = itemStat;
				}
				value.Files++;
				value.Bytes += item2.Size;
				string extension = Path.GetExtension(item2.Name);
				if (IsModel(extension))
				{
					value.Models++;
					continue;
				}
				switch (extension)
				{
				case ".ytd":
					value.Textures++;
					break;
				case ".ymap":
					value.Ymaps++;
					break;
				case ".ytyp":
					if (InteriorYtyp.IsMatch(Path.GetFileNameWithoutExtension(item2.Name)))
					{
						value.Interiors++;
					}
					else
					{
						value.Sets++;
					}
					break;
				}
			}
			return (from k in Items.Where(stats.ContainsKey)
				select stats[k]).ToList();
		}
		finally
		{
			foreach (var item3 in list)
			{
				item3.Item1.Dispose();
			}
		}
	}

	public static List<string> Build(IReadOnlyList<Source> sources, ISet<string> items, int texLevel, string outDir, Action<int, string>? progress = null)
	{
		texLevel = Math.Clamp(texLevel, 0, 2);
		Directory.CreateDirectory(outDir);
		List<(RageArchiveWrapper7, bool)> list = OpenAll(sources);
		int total;
		int done;
		try
		{
			List<Entry> list2 = Pick(Walk(list), items);
			List<Entry> list3 = list2.Where((Entry e) => GroupOrder(e.Item) != 0).ToList();
			List<Entry> list4 = list2.Where((Entry e) => GroupOrder(e.Item) == 0).ToList();
			List<string> list5 = new List<string>();
			total = Math.Max(1, list2.Count);
			done = 0;
			if (list3.Count > 0)
			{
				list5.Add(WritePack(list3, Path.Combine(outDir, "my_opt.rpf"), 0, Tick));
			}
			if (list4.Count > 0)
			{
				list5.Add(WritePack(list4, Path.Combine(outDir, "my_opt_tex.rpf"), texLevel, Tick));
			}
			return list5;
		}
		finally
		{
			foreach (var item in list)
			{
				item.Item1.Dispose();
			}
		}
		void Tick(string what)
		{
			done++;
			if (progress != null && (done % 50 == 0 || done == total))
			{
				progress(done * 100 / total, what);
			}
		}
	}

	private static string WritePack(List<Entry> entries, string path, int texLevel, Action<string> tick)
	{
		string fileName = Path.GetFileName(path);
		string text = Path.Combine(Path.GetTempPath(), "mg_my_opt_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		string text2 = Path.Combine(text, fileName);
		try
		{
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Create(text2))
			{
				foreach (Entry item in entries.OrderBy((Entry e) => e.Name, StringComparer.OrdinalIgnoreCase))
				{
					if (item.File is IArchiveResourceFile)
					{
						byte[] array = InteriorVanillaSource.Read(item.File);
						if (array == null)
						{
							tick(item.Name);
							continue;
						}
						if (texLevel > 0 && item.Name.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
						{
							array = ShrinkYtd(array, texLevel);
						}
						IArchiveResourceFile archiveResourceFile = rageArchiveWrapper.Root.CreateResourceFile();
						archiveResourceFile.Name = item.Name;
						archiveResourceFile.Import(new MemoryStream(array, writable: false));
					}
					else if (item.File is IArchiveBinaryFile bin)
					{
						byte[] array2 = ReadBinaryDecoded(bin);
						IArchiveBinaryFile archiveBinaryFile = rageArchiveWrapper.Root.CreateBinaryFile();
						archiveBinaryFile.Name = item.Name;
						archiveBinaryFile.Import(new MemoryStream(array2, writable: false));
						archiveBinaryFile.IsCompressed = false;
						archiveBinaryFile.IsEncrypted = false;
						archiveBinaryFile.UncompressedSize = (uint)array2.Length;
					}
					tick(item.Name);
				}
				rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
				rageArchiveWrapper.Flush();
			}
			ArchiveFixer.FixOrThrow(text2, fileName);
			File.Move(text2, path, overwrite: true);
			return path;
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
	}

	private static byte[] ReadBinaryDecoded(IArchiveBinaryFile bin)
	{
		using MemoryStream memoryStream = new MemoryStream();
		bin.Export(memoryStream);
		byte[] array = memoryStream.ToArray();
		if (bin.IsEncrypted)
		{
			uint num = (uint)((int)RageLib.GTA5.Cryptography.GTA5Hash.CalculateHash(bin.Name) + (int)bin.UncompressedSize + 61) % 101u;
			byte[][] pC_NG_KEYS = GTA5Constants.PC_NG_KEYS;
			byte[] array2 = ((pC_NG_KEYS != null) ? pC_NG_KEYS[num] : null);
			if (array2 != null && array2.Length != 0)
			{
				array = GTA5Crypto.Decrypt(array, array2);
			}
		}
		if (!bin.IsCompressed)
		{
			return array;
		}
		using DeflateStream deflateStream = new DeflateStream(new MemoryStream(array), CompressionMode.Decompress);
		using MemoryStream memoryStream2 = new MemoryStream();
		deflateStream.CopyTo(memoryStream2);
		return memoryStream2.ToArray();
	}

	public static byte[] ShrinkYtd(byte[] rsc, int drops)
	{
		if (drops <= 0)
		{
			return rsc;
		}
		try
		{
			YtdFile ytdFile = new YtdFile();
			ytdFile.Load(rsc);
			Texture[] array = ytdFile.TextureDict?.Textures?.data_items;
			if (array == null || array.Length == 0)
			{
				return rsc;
			}
			bool flag = false;
			Texture[] array2 = array;
			foreach (Texture texture in array2)
			{
				for (int j = 0; j < drops; j++)
				{
					byte[] array3 = texture?.Data?.FullData;
					if (array3 == null || texture.Levels < 2 || texture.Depth > 1 || texture.Format == 0 || Math.Min(texture.Width, texture.Height) / 2 < 128)
					{
						break;
					}
					int num = texture.CalcDataSize();
					if (num <= 0 || array3.Length < num || array3.Length >= num * 6)
					{
						break;
					}
					DDSIO.DXTex.ComputePitch(DDSIO.GetDXGIFormat(texture.Format), texture.Width, texture.Height, out var _, out var slicePitch, 0u);
					if (slicePitch <= 0 || slicePitch >= array3.Length)
					{
						break;
					}
					texture.Data.FullData = array3[slicePitch..];
					texture.Width /= 2;
					texture.Height /= 2;
					texture.Levels--;
					texture.Stride >>= 1;
					flag = true;
				}
			}
			return flag ? ytdFile.Save() : rsc;
		}
		catch
		{
			return rsc;
		}
	}

	public static string Signature(string miamiVersion, string? baseVersionId, IEnumerable<string> items, int texLevel)
	{
		string s = $"{miamiVersion}|{baseVersionId ?? "miami"}|{texLevel}|{string.Join(",", items.OrderBy((string i) => i, StringComparer.Ordinal))}";
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).Substring(0, 16);
	}
}
