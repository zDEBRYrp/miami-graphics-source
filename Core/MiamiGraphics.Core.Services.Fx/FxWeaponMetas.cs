using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxWeaponMetas
{
	public sealed class Entry
	{
		public string Weapon = "";

		public string? GroupTag;

		public Match? Tracer;

		public Match? Sp;

		public Match? Mp;

		public int? Bullets;

		public FxTracerValue Value
		{
			get
			{
				string? tracerFx;
				if (Tracer == null)
				{
					tracerFx = null;
				}
				else
				{
					tracerFx = (Tracer.Groups[1].Success ? Tracer.Groups[1].Value.Trim() : "");
				}
				return new FxTracerValue(tracerFx, (Sp == null) ? ((double?)null) : ParseNum(Sp.Groups[1].Value), (Mp == null) ? ((double?)null) : ParseNum(Mp.Groups[1].Value));
			}
		}
	}

	public sealed class UpdateIndex
	{
		public Dictionary<string, byte[]> Metas { get; } = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

		public Dictionary<string, string> PatchContent { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

		public string? DlcList { get; set; }

		public HashSet<string> Paths { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
	}

	private static readonly Regex ItemRx = new Regex("<Item\\s+type\\s*=\\s*\"CWeaponInfo\"\\s*>", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex NameRx = new Regex("<Name>\\s*([^<]+?)\\s*</Name>", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex GroupRx = new Regex("<Group>\\s*(GROUP_[A-Za-z0-9_]+)\\s*</Group>", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex TracerRx = new Regex("<TracerFx\\s*/>|<TracerFx>([^<]*)</TracerFx>", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex SpRx = new Regex("<TracerFxChanceSP\\s+value\\s*=\\s*\"([^\"]*)\"", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex MpRx = new Regex("<TracerFxChanceMP\\s+value\\s*=\\s*\"([^\"]*)\"", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex BatchRx = new Regex("<BulletsInBatch\\s+value\\s*=\\s*\"([^\"]*)\"", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex DlcListItem = new Regex("<Item>\\s*dlcpacks:[\\\\/]+([^\\\\/<]+)[\\\\/]*\\s*</Item>", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex ContentFile = new Regex("<filename>([^<]+)</filename>", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public const string DlcListPath = "common/data/dlclist.xml";

	private static readonly Dictionary<string, List<(string Rel, byte[] Bytes)>> PackCache = new Dictionary<string, List<(string, byte[])>>(StringComparer.OrdinalIgnoreCase);

	private static readonly object PackLock = new object();

	public static string Decode(byte[] b)
	{
		return Encoding.Latin1.GetString(b);
	}

	public static bool IsWeaponMeta(string text)
	{
		if (!text.Contains("CWeaponInfo", StringComparison.Ordinal))
		{
			return text.Contains("CWeaponComponentSuppressorInfo", StringComparison.Ordinal);
		}
		return true;
	}

	public static byte[] Encode(string s)
	{
		return Encoding.Latin1.GetBytes(s);
	}

	public static List<Entry> Parse(string text)
	{
		List<Entry> list = new List<Entry>();
		MatchCollection matchCollection = ItemRx.Matches(text);
		for (int i = 0; i < matchCollection.Count; i++)
		{
			int num = matchCollection[i].Index + matchCollection[i].Length;
			int num2 = ((i + 1 < matchCollection.Count) ? matchCollection[i + 1].Index : text.Length);
			Match match = NameRx.Match(text, num, num2 - num);
			if (!match.Success)
			{
				continue;
			}
			Entry entry = new Entry
			{
				Weapon = match.Groups[1].Value.Trim().ToUpperInvariant()
			};
			Match match2 = GroupRx.Match(text, num, num2 - num);
			if (match2.Success)
			{
				entry.GroupTag = match2.Groups[1].Value.ToUpperInvariant();
			}
			Match match3 = TracerRx.Match(text, num, num2 - num);
			if (match3.Success)
			{
				entry.Tracer = match3;
			}
			Match match4 = SpRx.Match(text, num, num2 - num);
			if (match4.Success)
			{
				entry.Sp = match4;
			}
			Match match5 = MpRx.Match(text, num, num2 - num);
			if (match5.Success)
			{
				entry.Mp = match5;
			}
			Match match6 = BatchRx.Match(text, num, num2 - num);
			if (match6.Success)
			{
				double? num3 = ParseNum(match6.Groups[1].Value);
				if (num3.HasValue)
				{
					double valueOrDefault = num3.GetValueOrDefault();
					entry.Bullets = (int)Math.Round(valueOrDefault);
				}
			}
			list.Add(entry);
		}
		return list;
	}

	public static double? ParseNum(string s)
	{
		if (!double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return null;
		}
		return result;
	}

	public static string FormatChance(double v)
	{
		return Math.Clamp(v, 0.0, 1.0).ToString("0.000000", CultureInfo.InvariantCulture);
	}

	public static string Edit(string text, IReadOnlyDictionary<string, FxMetaWant> wants, out int changed)
	{
		changed = 0;
		if (wants.Count == 0)
		{
			return text;
		}
		List<(int, int, string)> list = new List<(int, int, string)>();
		foreach (Entry item in Parse(text))
		{
			if (!wants.TryGetValue(item.Weapon, out FxMetaWant value))
			{
				continue;
			}
			if (value.TracerFx != null && item.Tracer != null && !string.Equals(item.Value.TracerFx ?? "", value.TracerFx, StringComparison.Ordinal))
			{
				list.Add((item.Tracer.Index, item.Tracer.Length, (value.TracerFx.Length == 0) ? "<TracerFx />" : ("<TracerFx>" + value.TracerFx + "</TracerFx>")));
				changed++;
			}
			double? sp = value.Sp;
			if (sp.HasValue)
			{
				double valueOrDefault = sp.GetValueOrDefault();
				if (item.Sp != null)
				{
					Group obj = item.Sp.Groups[1];
					string text2 = FormatChance(valueOrDefault);
					if (obj.Value != text2)
					{
						sp = ParseNum(obj.Value);
						if (sp.HasValue)
						{
							double valueOrDefault2 = sp.GetValueOrDefault();
							if (Math.Abs(valueOrDefault2 - valueOrDefault) < 5E-07)
							{
								goto IL_0170;
							}
						}
						list.Add((obj.Index, obj.Length, text2));
						changed++;
					}
				}
			}
			goto IL_0170;
			IL_0170:
			sp = value.Mp;
			if (!sp.HasValue)
			{
				continue;
			}
			double valueOrDefault3 = sp.GetValueOrDefault();
			if (item.Mp == null)
			{
				continue;
			}
			Group obj2 = item.Mp.Groups[1];
			string text3 = FormatChance(valueOrDefault3);
			if (!(obj2.Value != text3))
			{
				continue;
			}
			sp = ParseNum(obj2.Value);
			if (sp.HasValue)
			{
				double valueOrDefault4 = sp.GetValueOrDefault();
				if (Math.Abs(valueOrDefault4 - valueOrDefault3) < 5E-07)
				{
					continue;
				}
			}
			list.Add((obj2.Index, obj2.Length, text3));
			changed++;
		}
		if (list.Count == 0)
		{
			return text;
		}
		StringBuilder stringBuilder = new StringBuilder(text);
		foreach (var (num, length, value2) in list.OrderByDescending(((int At, int Len, string With) r) => r.At))
		{
			stringBuilder.Remove(num, length);
			stringBuilder.Insert(num, value2);
		}
		return stringBuilder.ToString();
	}

	public static byte[]? CarryTracers(byte[] liveBytes, byte[] newBytes, out int changed)
	{
		changed = 0;
		Dictionary<string, FxMetaWant> dictionary = new Dictionary<string, FxMetaWant>(StringComparer.Ordinal);
		foreach (var (key, fxTracerValue2) in Values(Decode(liveBytes)))
		{
			if (fxTracerValue2.TracerFx != null || fxTracerValue2.Sp.HasValue || fxTracerValue2.Mp.HasValue)
			{
				dictionary[key] = new FxMetaWant(fxTracerValue2.TracerFx, fxTracerValue2.Sp, fxTracerValue2.Mp);
			}
		}
		if (dictionary.Count == 0)
		{
			return null;
		}
		string s = Edit(Decode(newBytes), dictionary, out changed);
		if (changed != 0)
		{
			return Encode(s);
		}
		return null;
	}

	public static Dictionary<string, FxTracerValue> Values(string text)
	{
		Dictionary<string, FxTracerValue> dictionary = new Dictionary<string, FxTracerValue>(StringComparer.Ordinal);
		foreach (Entry item in Parse(text))
		{
			dictionary[item.Weapon] = item.Value;
		}
		return dictionary;
	}

	public static string GroupOf(string weapon, string? groupTag)
	{
		switch (groupTag)
		{
		case "GROUP_PISTOL":
			return "pistol";
		case "GROUP_SMG":
			return "smg";
		case "GROUP_RIFLE":
			return "rifle";
		case "GROUP_MG":
			return "mg";
		case "GROUP_SNIPER":
			return "sniper";
		case "GROUP_SHOTGUN":
			return "shotgun";
		default:
		{
			string text = weapon.ToUpperInvariant();
			if (text.Contains("SHOTGUN"))
			{
				return "shotgun";
			}
			if (text.Contains("SNIPER") || text.Contains("MARKSMANRIFLE") || text.Contains("PRECISIONRIFLE"))
			{
				return "sniper";
			}
			if (text.Contains("SMG") || text.Contains("PDW") || text.Contains("MACHINEPISTOL"))
			{
				return "smg";
			}
			if (text.Contains("PISTOL") || text.Contains("REVOLVER"))
			{
				return "pistol";
			}
			if (text.Contains("MG") || text.Contains("MINIGUN") || text.Contains("GUSENBERG"))
			{
				return "mg";
			}
			if (text.Contains("RIFLE") || text.Contains("CARBINE"))
			{
				return "rifle";
			}
			return "other";
		}
		}
	}

	public static UpdateIndex IndexUpdate(string rpfPath)
	{
		UpdateIndex ix = new UpdateIndex();
		using (IArchive archive = RageArchiveWrapper7.OpenRead(rpfPath))
		{
			Walk(archive.Root, "");
			return ix;
		}
		void Walk(IArchiveDirectory dir, string prefix)
		{
			IArchiveFile[] files = dir.GetFiles();
			foreach (IArchiveFile archiveFile in files)
			{
				string text = prefix + archiveFile.Name;
				ix.Paths.Add(text);
				string text2 = text.ToLowerInvariant();
				try
				{
					if (text2.EndsWith(".meta", StringComparison.Ordinal) && text2.Contains("/data/ai/", StringComparison.Ordinal))
					{
						byte[] realFileBytes = PatchCustomizationSupport.GetRealFileBytes(archiveFile);
						if (realFileBytes != null && IsWeaponMeta(Decode(realFileBytes)))
						{
							ix.Metas[text] = realFileBytes;
						}
					}
					else if (text2.StartsWith("dlc_patch/", StringComparison.Ordinal) && text2.EndsWith("/content.xml", StringComparison.Ordinal) && text2.Count((char c) => c == '/') == 2)
					{
						byte[] realFileBytes2 = PatchCustomizationSupport.GetRealFileBytes(archiveFile);
						if (realFileBytes2 != null)
						{
							ix.PatchContent[text2.Split('/')[1]] = Decode(realFileBytes2);
						}
					}
					else if (text2 == "common/data/dlclist.xml")
					{
						byte[] realFileBytes3 = PatchCustomizationSupport.GetRealFileBytes(archiveFile);
						if (realFileBytes3 != null)
						{
							ix.DlcList = Decode(realFileBytes3);
						}
					}
				}
				catch (Exception ex)
				{
					Console.WriteLine("[FxMetas] " + text + " не прочитан: " + ex.Message);
				}
			}
			IArchiveDirectory[] directories = dir.GetDirectories();
			foreach (IArchiveDirectory archiveDirectory in directories)
			{
				Walk(archiveDirectory, prefix + archiveDirectory.Name + "/");
			}
		}
	}

	public static List<string>? DlcPacks(string? dlcList)
	{
		if (dlcList == null)
		{
			return null;
		}
		return (from m in DlcListItem.Matches(dlcList)
			select m.Groups[1].Value.Trim().ToLowerInvariant() into s
			where s.Length > 0
			select s).Distinct().ToList();
	}

	public static List<(string Rel, byte[] Bytes)> PackMetas(string gtaRoot, string pack, out string? source)
	{
		source = null;
		string[] array = new string[2]
		{
			Path.Combine(gtaRoot, "update", "x64", "dlcpacks"),
			Path.Combine(gtaRoot, "x64", "dlcpacks")
		};
		for (int i = 0; i < array.Length; i++)
		{
			string text = Path.Combine(array[i], pack, "dlc.rpf");
			if (!File.Exists(text))
			{
				continue;
			}
			source = "dlcpacks/" + pack;
			FileInfo fileInfo = new FileInfo(text);
			string key = text + "|" + fileInfo.Length + "|" + fileInfo.LastWriteTimeUtc.Ticks;
			lock (PackLock)
			{
				if (PackCache.TryGetValue(key, out List<(string, byte[])> value))
				{
					return value;
				}
			}
			List<(string, byte[])> list = new List<(string, byte[])>();
			try
			{
				using IArchive archive = RageArchiveWrapper7.OpenRead(text);
				CollectAi(archive.Root, list);
			}
			catch (Exception ex)
			{
				Console.WriteLine("[FxMetas] " + text + ": " + ex.Message);
			}
			lock (PackLock)
			{
				PackCache[key] = list;
				return list;
			}
		}
		string text2 = Path.Combine(gtaRoot, "x64w.rpf");
		if (File.Exists(text2))
		{
			FileInfo fileInfo2 = new FileInfo(text2);
			string key2 = text2 + "|" + pack + "|" + fileInfo2.Length + "|" + fileInfo2.LastWriteTimeUtc.Ticks;
			lock (PackLock)
			{
				if (PackCache.TryGetValue(key2, out List<(string, byte[])> value2))
				{
					source = "x64w/" + pack;
					return value2;
				}
			}
			List<(string, byte[])> list2 = new List<(string, byte[])>();
			bool flag = false;
			try
			{
				using IArchive archive2 = RageArchiveWrapper7.OpenRead(text2);
				IArchiveDirectory? archiveDirectory = Sub(archive2.Root, "dlcpacks", pack);
				IArchiveBinaryFile archiveBinaryFile = ((archiveDirectory != null) ? archiveDirectory.GetFiles().OfType<IArchiveBinaryFile>().FirstOrDefault((IArchiveBinaryFile f) => f.Name.Equals("dlc.rpf", StringComparison.OrdinalIgnoreCase)) : null);
				if (archiveBinaryFile != null)
				{
					flag = true;
					using Stream stream = archiveBinaryFile.GetStream();
					using IArchive archive3 = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
					CollectAi(archive3.Root, list2);
				}
			}
			catch (Exception ex2)
			{
				Console.WriteLine("[FxMetas] x64w.rpf/" + pack + ": " + ex2.Message);
			}
			if (flag)
			{
				source = "x64w/" + pack;
				lock (PackLock)
				{
					PackCache[key2] = list2;
					return list2;
				}
			}
		}
		return new List<(string, byte[])>();
	}

	private static IArchiveDirectory? Sub(IArchiveDirectory root, params string[] names)
	{
		IArchiveDirectory archiveDirectory = root;
		foreach (string n in names)
		{
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(n, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return null;
			}
		}
		return archiveDirectory;
	}

	private static void CollectAi(IArchiveDirectory root, List<(string, byte[])> list)
	{
		IArchiveDirectory archiveDirectory = Sub(root, "common", "data", "ai");
		if (archiveDirectory == null)
		{
			return;
		}
		IArchiveFile[] files = archiveDirectory.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (!archiveFile.Name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			try
			{
				byte[] realFileBytes = PatchCustomizationSupport.GetRealFileBytes(archiveFile);
				if (realFileBytes != null && IsWeaponMeta(Decode(realFileBytes)))
				{
					list.Add(("common/data/ai/" + archiveFile.Name, realFileBytes));
				}
			}
			catch
			{
			}
		}
	}

	public static bool IsRegistered(UpdateIndex ix, string pack, string rel)
	{
		if (!ix.PatchContent.TryGetValue(pack, out string value))
		{
			return false;
		}
		foreach (Match item in ContentFile.Matches(value))
		{
			string text = item.Groups[1].Value.Trim().Replace('\\', '/');
			int num = text.IndexOf(":/", StringComparison.Ordinal);
			string text2;
			if (num < 0)
			{
				text2 = text;
			}
			else
			{
				string text3 = text;
				int num2 = num + 2;
				text2 = text3.Substring(num2, text3.Length - num2);
			}
			if (text2.TrimStart('/').Equals(rel, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		return false;
	}

	public static FxMetaScan Scan(UpdateIndex ix, string gtaRoot, FxVanillaTable? vanilla, bool dlcMount, bool shotgunOk)
	{
		FxMetaScan fxMetaScan = new FxMetaScan();
		List<FxMetaFile> list = new List<FxMetaFile>();
		string key;
		byte[] value;
		foreach (KeyValuePair<string, byte[]> item3 in ix.Metas.Where((KeyValuePair<string, byte[]> kv) => !kv.Key.StartsWith("dlc_patch/", StringComparison.OrdinalIgnoreCase)).OrderBy((KeyValuePair<string, byte[]> kv) => kv.Key, StringComparer.OrdinalIgnoreCase))
		{
			item3.Deconstruct(out key, out value);
			string path = key;
			byte[] b = value;
			list.Add(new FxMetaFile
			{
				Path = path,
				Text = Decode(b),
				InUpdate = true,
				Source = "update.rpf",
				Registered = true
			});
		}
		List<string>? obj = DlcPacks(ix.DlcList) ?? ix.PatchContent.Keys.Select((string k) => k.ToLowerInvariant()).ToList();
		HashSet<string> donePatch = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string item4 in obj)
		{
			string source;
			foreach (var item5 in PackMetas(gtaRoot, item4, out source))
			{
				string item = item5.Rel;
				byte[] item2 = item5.Bytes;
				string text = "dlc_patch/" + item4 + "/" + item;
				if (ix.Metas.TryGetValue(text, out byte[] value2))
				{
					list.Add(new FxMetaFile
					{
						Path = text,
						Text = Decode(value2),
						InUpdate = true,
						Pack = item4,
						Source = "update.rpf",
						Registered = true
					});
					donePatch.Add(text);
				}
				else
				{
					list.Add(new FxMetaFile
					{
						Path = text,
						Text = Decode(item2),
						InUpdate = false,
						Pack = item4,
						Source = (source ?? ("dlcpacks/" + item4)),
						Registered = IsRegistered(ix, item4, item)
					});
				}
			}
		}
		foreach (KeyValuePair<string, byte[]> item6 in ix.Metas.Where((KeyValuePair<string, byte[]> kv) => kv.Key.StartsWith("dlc_patch/", StringComparison.OrdinalIgnoreCase) && !donePatch.Contains(kv.Key)).OrderBy((KeyValuePair<string, byte[]> kv) => kv.Key, StringComparer.OrdinalIgnoreCase))
		{
			item6.Deconstruct(out key, out value);
			string text2 = key;
			byte[] b2 = value;
			list.Add(new FxMetaFile
			{
				Path = text2,
				Text = Decode(b2),
				InUpdate = true,
				Pack = text2.Split('/')[1],
				Source = "update.rpf",
				Registered = true
			});
		}
		foreach (FxMetaFile item7 in list)
		{
			fxMetaScan.Files[item7.Path] = item7;
			foreach (Entry item8 in Parse(item7.Text))
			{
				if (item8.Weapon.StartsWith("WEAPON_", StringComparison.Ordinal) && (item8.Tracer != null || !fxMetaScan.Weapons.ContainsKey(item8.Weapon)))
				{
					fxMetaScan.Weapons[item8.Weapon] = new FxWeaponMeta
					{
						Id = item8.Weapon,
						Group = GroupOf(item8.Weapon, item8.GroupTag),
						Value = item8.Value,
						Path = item7.Path,
						Source = item7.Source + "/" + item7.Path,
						BulletsInBatch = item8.Bullets
					};
				}
			}
		}
		foreach (FxWeaponMeta item9 in fxMetaScan.Weapons.Values.ToList())
		{
			FxTracerValue fxTracerValue = vanilla?.Get(item9.Id);
			if (!(item9.Group != "other") && string.IsNullOrEmpty(fxTracerValue?.TracerFx) && string.IsNullOrEmpty(item9.Value.TracerFx))
			{
				fxMetaScan.Weapons.Remove(item9.Id);
				continue;
			}
			FxMetaFile fxMetaFile = fxMetaScan.Files[item9.Path];
			if (item9.Value.TracerFx == null)
			{
				item9.Reachable = false;
				item9.Reason = "missing";
			}
			else if (!fxMetaFile.InUpdate && !fxMetaFile.Registered && !dlcMount)
			{
				item9.Reachable = false;
				item9.Reason = "dlcUnregistered";
			}
			else if (Buckshot(item9) && !shotgunOk)
			{
				item9.Reachable = false;
				item9.Reason = "shotgun";
			}
			else
			{
				item9.Reachable = true;
			}
		}
		foreach (KeyValuePair<string, FxTracerValue> item10 in vanilla?.Weapons ?? new Dictionary<string, FxTracerValue>())
		{
			item10.Deconstruct(out key, out var value3);
			string text3 = key;
			FxTracerValue fxTracerValue2 = value3;
			if (!fxMetaScan.Weapons.ContainsKey(text3) && !string.IsNullOrEmpty(fxTracerValue2.TracerFx))
			{
				fxMetaScan.Weapons[text3] = new FxWeaponMeta
				{
					Id = text3,
					Group = GroupOf(text3, null),
					Value = new FxTracerValue(null, null, null),
					Reachable = false,
					Reason = "missing"
				};
			}
		}
		return fxMetaScan;
	}

	public static bool Buckshot(FxWeaponMeta w)
	{
		if (w.Group == "shotgun")
		{
			int? bulletsInBatch = w.BulletsInBatch;
			if (bulletsInBatch.HasValue)
			{
				int valueOrDefault = bulletsInBatch.GetValueOrDefault();
				return valueOrDefault > 1;
			}
			return true;
		}
		return false;
	}

	public static string OwnerOf(string? tracerFx, string? vanillaFx)
	{
		if (string.IsNullOrEmpty(tracerFx))
		{
			return "none";
		}
		if (tracerFx.StartsWith("mg_tracer_", StringComparison.OrdinalIgnoreCase))
		{
			return "mg";
		}
		if ((vanillaFx != null) ? string.Equals(tracerFx, vanillaFx, StringComparison.OrdinalIgnoreCase) : FxVanillaTable.CoreTracers.Contains(tracerFx))
		{
			return "vanilla";
		}
		return "redux";
	}
}
