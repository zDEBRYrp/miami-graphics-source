using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using MiamiGraphics.Core.System;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.Overlays;

public static class OverlayCollections
{
	public sealed record Place(string Coll, string UpdatePath, string Rel, string? Pack, string? MountDlc, bool Day11 = false);

	private sealed class Patched
	{
		public string Coll { get; set; } = "";

		public string UpdatePath { get; set; } = "";

		public string Rel { get; set; } = "";

		public string? MountDlc { get; set; }

		public bool HadOrig { get; set; }

		public bool Day11 { get; set; }
	}

	public sealed record Edit(OverlayItem Target, string Txd, string Txt, OverlayItem? Place);

	public const string MajesticColl = "majestic_overlays";

	private static readonly Dictionary<string, (string Dlc, string Rel, string Male, string Female)> MajesticColls = new Dictionary<string, (string, string, string, string)>(StringComparer.OrdinalIgnoreCase)
	{
		["majestic_overlays"] = ("majesticOverlays1", "common/data/majestic_overlays.xml", "MALE", "FEMALE"),
		["overlays_majestic"] = ("majesticOverlays", "common/data/overlays_majestic.xml", "GENDER_MALE", "GENDER_FEMALE")
	};

	private const string BaseColl = "multiplayer_overlays";

	private const string PedsDir = "common/data/effects/peds";

	private const string Marker = "miami_graphics tattoo swaps";

	private static readonly Dictionary<string, string> Zones = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["torso"] = "ZONE_TORSO",
		["head"] = "ZONE_HEAD",
		["left-arm"] = "ZONE_LEFT_ARM",
		["right-arm"] = "ZONE_RIGHT_ARM",
		["left-leg"] = "ZONE_LEFT_LEG",
		["right-leg"] = "ZONE_RIGHT_LEG"
	};

	private static string StateDir => Path.Combine(OverlayWorks.Root, "collections");

	private static string StatePath => Path.Combine(StateDir, "patched.json");

	public static string RockstarDay11Flag => Path.Combine(StateDir, "rockstar_patchday11.flag");

	private static string Day11BackupPath => Path.Combine(AppDataRoot.BackupDir("overlays"), "patchday11ng_dlc.rpf");

	public static List<Edit> Edits(IEnumerable<OverlayWork> works)
	{
		List<Edit> list = new List<Edit>();
		foreach (OverlayWork item in from w in works
			where w.Installed && w.Kind == "tattoo"
			orderby w.UpdatedAt
			select w)
		{
			OverlayItem overlayItem = OverlayCatalog.Find(item.ItemId, item.Gender);
			if (overlayItem == null || overlayItem.Coll == null)
			{
				continue;
			}
			if (item.Source != null)
			{
				OverlayItem overlayItem2 = OverlayCatalog.Find(item.Source, item.SourceGender ?? item.Gender);
				if (overlayItem2 == null || overlayItem2.Zone == null)
				{
					continue;
				}
				double[] uv = overlayItem2.Uv;
				if (uv != null && uv.Length == 2)
				{
					double[] sc = overlayItem2.Sc;
					if (sc != null && sc.Length == 2)
					{
						list.Add(new Edit(overlayItem, overlayItem2.Txd, overlayItem2.Txt, overlayItem2));
					}
				}
			}
			else if (OverlayWorks.OwnTxd(item) && OverlayWorks.HasPicture(item))
			{
				string text = OverlayWorks.OwnTxdName(item);
				list.Add(new Edit(overlayItem, text, text, null));
			}
		}
		return list;
	}

	public static bool Pending(IEnumerable<OverlayWork> works)
	{
		if (Edits(works).Count <= 0)
		{
			return LoadState().Count > 0;
		}
		return true;
	}

	public static bool Apply(string gtaRoot, string updateRpfPath, IEnumerable<OverlayWork> works)
	{
		List<Patched> list = LoadState();
		bool flag = false;
		Dictionary<string, (Place Place, byte[] Xml)> want = new Dictionary<string, (Place, byte[])>(StringComparer.OrdinalIgnoreCase);
		foreach (IGrouping<string, Edit> g in Edits(works).GroupBy((Edit x) => x.Target.Coll, StringComparer.OrdinalIgnoreCase))
		{
			Place place = Locate(gtaRoot, updateRpfPath, g.Key);
			Patched patched = list.FirstOrDefault((Patched p) => p.Coll.Equals(g.Key, StringComparison.OrdinalIgnoreCase));
			if (place != null && patched != null)
			{
				if (patched.Day11 == place.Day11)
				{
					if (!IsLower(patched.UpdatePath) || !IsLower(patched.Rel))
					{
						patched.UpdatePath = patched.UpdatePath.ToLowerInvariant();
						patched.Rel = patched.Rel.ToLowerInvariant();
						SaveState(list);
					}
					place = place with
					{
						UpdatePath = patched.UpdatePath,
						MountDlc = patched.MountDlc
					};
				}
				else
				{
					flag |= Restore(gtaRoot, updateRpfPath, patched);
					list.Remove(patched);
					SaveState(list);
				}
			}
			string text = ((place == null) ? null : ReadBase(gtaRoot, updateRpfPath, place));
			if (place == null || text == null)
			{
				Console.WriteLine("[Тату] коллекция " + g.Key + " не найдена - правки в ней пропущены");
			}
			else
			{
				want[g.Key] = (place, Encoding.UTF8.GetBytes(Modify(text, g)));
			}
		}
		foreach (Patched item in list.Where((Patched p) => !want.ContainsKey(p.Coll)).ToList())
		{
			flag |= Restore(gtaRoot, updateRpfPath, item);
			list.Remove(item);
			SaveState(list);
		}
		foreach (KeyValuePair<string, (Place, byte[])> item2 in want)
		{
			item2.Deconstruct(out var key, out var value);
			(Place, byte[]) tuple = value;
			string coll = key;
			var (place2, array) = tuple;
			if (!list.Any((Patched p) => p.Coll.Equals(coll, StringComparison.OrdinalIgnoreCase)))
			{
				byte[] array2 = ReadLive(gtaRoot, updateRpfPath, place2);
				bool flag2 = !place2.Day11 && array2 != null && !IsOurs(array2);
				if (flag2)
				{
					Directory.CreateDirectory(Path.GetDirectoryName(OrigPath(place2)));
					File.WriteAllBytes(OrigPath(place2), array2);
				}
				list.Add(new Patched
				{
					Coll = coll,
					UpdatePath = place2.UpdatePath,
					Rel = place2.Rel,
					MountDlc = place2.MountDlc,
					HadOrig = flag2,
					Day11 = place2.Day11
				});
				SaveState(list);
			}
			byte[] array3 = ReadLive(gtaRoot, updateRpfPath, place2);
			if (array3 == null || !array3.AsSpan().SequenceEqual(array) || (place2.MountDlc != null && !DlcPatchService.IsApplied(updateRpfPath, place2.MountDlc, place2.Rel)) || (!place2.Day11 && place2.MountDlc == null && OddCase(updateRpfPath, place2.UpdatePath)))
			{
				flag |= Write(gtaRoot, updateRpfPath, place2, array);
			}
		}
		return flag;
	}

	private static Place ToPlace(Patched p)
	{
		return new Place(p.Coll, p.UpdatePath, p.Rel, null, p.MountDlc, p.Day11);
	}

	private static bool Restore(string gtaRoot, string updateRpfPath, Patched p)
	{
		Place place = ToPlace(p);
		byte[] bytes = ((p.HadOrig && File.Exists(OrigPath(place))) ? File.ReadAllBytes(OrigPath(place)) : null);
		return Write(gtaRoot, updateRpfPath, place, bytes);
	}

	public static Place? Locate(string gtaRoot, string updateRpfPath, string coll)
	{
		if (MajesticColls.TryGetValue(coll, out (string, string, string, string) value))
		{
			return new Place(coll, value.Item2, value.Item2, null, null, Day11: true);
		}
		if (coll.Equals("multiplayer_overlays", StringComparison.OrdinalIgnoreCase))
		{
			return new Place(coll, "common/data/effects/peds/multiplayer_overlays.xml", "common/data/effects/peds/multiplayer_overlays.xml", null, null);
		}
		if (!coll.EndsWith("_overlays", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		int length = "_overlays".Length;
		string text = coll.Substring(0, coll.Length - length).ToLowerInvariant();
		string[] array = new string[2]
		{
			"update/x64/dlcpacks/" + text + "/dlc.rpf",
			"x64w.rpf/dlcpacks/" + text + "/dlc.rpf"
		};
		foreach (string text2 in array)
		{
			byte[] array2 = OverlayWorks.ReadFromGame(gtaRoot, text2, "setup2.xml");
			if (array2 != null)
			{
				string text3 = XDocument.Parse(ZalazyService.DecodeText(array2)).Root?.Element("deviceName")?.Value.Trim();
				Place place = ((text3 == null) ? null : InPack(updateRpfPath, coll, text3, "common/data/effects/peds/" + text + "_overlays.xml", text2));
				if (!(place != null) || !File.Exists(RockstarDay11Flag))
				{
					return place;
				}
				return place with
				{
					MountDlc = null,
					Day11 = true
				};
			}
		}
		return null;
	}

	private static Place? InPack(string updateRpfPath, string coll, string device, string rel, string? pack)
	{
		byte[] array = ReadUpdateFile(updateRpfPath, "common/data/ExtraTitleUpdateData.meta");
		string text = ((array == null) ? null : XDocument.Parse(ZalazyService.DecodeText(array)).Root?.Element("Mounts")?.Elements("Item").FirstOrDefault((XElement it) => string.Equals(it.Element("deviceName")?.Value.Trim(), device + ":/", StringComparison.OrdinalIgnoreCase))?.Element("path")?.Value.Trim());
		string text2;
		if (text != null && text.StartsWith("update:/", StringComparison.OrdinalIgnoreCase))
		{
			text2 = text;
			int length = "update:/".Length;
			return new Place(coll, (text2.Substring(length, text2.Length - length).TrimEnd('/') + "/" + rel).ToLowerInvariant(), rel, pack, null);
		}
		if (!device.StartsWith("dlc_", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		text2 = device;
		string updatePath = ("dlc_patch/" + text2.Substring(4, text2.Length - 4) + "/" + rel).ToLowerInvariant();
		text2 = device;
		return new Place(coll, updatePath, rel, pack, text2.Substring(4, text2.Length - 4));
	}

	private static string? ReadBase(string gtaRoot, string updateRpfPath, Place place)
	{
		if (MajesticColls.ContainsKey(place.Coll))
		{
			return MajesticXml(place.Coll);
		}
		if (File.Exists(OrigPath(place)))
		{
			return ZalazyService.DecodeText(File.ReadAllBytes(OrigPath(place)));
		}
		byte[] array = ReadUpdateFile(updateRpfPath, place.UpdatePath);
		if (array != null && !IsOurs(array))
		{
			return ZalazyService.DecodeText(array);
		}
		if (place.Pack == null)
		{
			return null;
		}
		string[] array2 = place.Rel.Split('/');
		byte[] array3 = OverlayWorks.ReadFromGame(gtaRoot, place.Pack + "/" + string.Join('/', array2[..^1]), array2[^1]);
		if (array3 != null)
		{
			return ZalazyService.DecodeText(array3);
		}
		return null;
	}

	public static string Modify(string xml, IEnumerable<Edit> edits)
	{
		XDocument xDocument = XDocument.Parse(xml, LoadOptions.PreserveWhitespace);
		List<XElement> source = xDocument.Root?.Element("presets")?.Elements("Item").ToList() ?? new List<XElement>();
		foreach (Edit e in edits)
		{
			XElement xElement = source.FirstOrDefault((XElement x) => string.Equals(x.Element("nameHash")?.Value.Trim(), e.Target.Id, StringComparison.OrdinalIgnoreCase));
			if (xElement == null)
			{
				continue;
			}
			OverlayItem place = e.Place;
			if (place != null)
			{
				if (!Zones.TryGetValue(place.Zone ?? "", out string value))
				{
					continue;
				}
				SetXY(xElement, "uvPos", place.Uv);
				SetXY(xElement, "scale", place.Sc);
				(xElement.Element("rotation") ?? Add(xElement, "rotation")).SetAttributeValue("value", Num(place.Rot.GetValueOrDefault()));
				(xElement.Element("zone") ?? Add(xElement, "zone")).Value = value;
			}
			(xElement.Element("txdHash") ?? Add(xElement, "txdHash")).Value = e.Txd;
			(xElement.Element("txtHash") ?? Add(xElement, "txtHash")).Value = e.Txt;
		}
		xDocument.Root.AddFirst(new XComment(" miami_graphics tattoo swaps "));
		return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n\n" + xDocument.Root.ToString(SaveOptions.DisableFormatting).Replace("\r\n", "\n") + "\n";
	}

	public static string MajesticXml(string coll = "majestic_overlays")
	{
		(string, string, string, string) tuple = MajesticColls[coll];
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n\n<PedDecorationCollection>\n  <bRequiredForSync value=\"true\" />\n\n  <presets>\n");
		StringBuilder stringBuilder9;
		StringBuilder.AppendInterpolatedStringHandler handler;
		foreach (OverlayItem item in OverlayCatalog.All.Where((OverlayItem i) => coll.Equals(i.Coll, StringComparison.OrdinalIgnoreCase)))
		{
			double[]? uv = item.Uv;
			if (uv != null && uv.Length == 2)
			{
				double[]? sc = item.Sc;
				if (sc != null && sc.Length == 2 && Zones.TryGetValue(item.Zone ?? "", out string value))
				{
					StringBuilder stringBuilder2 = stringBuilder.Append("    <Item>\n");
					handler = new StringBuilder.AppendInterpolatedStringHandler(26, 2, stringBuilder2);
					handler.AppendLiteral("      <uvPos x=\"");
					handler.AppendFormatted(Num(item.Uv[0]));
					handler.AppendLiteral("\" y=\"");
					handler.AppendFormatted(Num(item.Uv[1]));
					handler.AppendLiteral("\" />\n");
					StringBuilder stringBuilder3 = stringBuilder2.Append(ref handler);
					StringBuilder.AppendInterpolatedStringHandler handler2 = new StringBuilder.AppendInterpolatedStringHandler(26, 2, stringBuilder3);
					handler2.AppendLiteral("      <scale x=\"");
					handler2.AppendFormatted(Num(item.Sc[0]));
					handler2.AppendLiteral("\" y=\"");
					handler2.AppendFormatted(Num(item.Sc[1]));
					handler2.AppendLiteral("\" />\n");
					StringBuilder stringBuilder4 = stringBuilder3.Append(ref handler2);
					StringBuilder.AppendInterpolatedStringHandler handler3 = new StringBuilder.AppendInterpolatedStringHandler(28, 1, stringBuilder4);
					handler3.AppendLiteral("      <rotation value=\"");
					handler3.AppendFormatted(Num(item.Rot.GetValueOrDefault()));
					handler3.AppendLiteral("\" />\n");
					StringBuilder stringBuilder5 = stringBuilder4.Append(ref handler3);
					StringBuilder.AppendInterpolatedStringHandler handler4 = new StringBuilder.AppendInterpolatedStringHandler(28, 1, stringBuilder5);
					handler4.AppendLiteral("      <nameHash>");
					handler4.AppendFormatted(item.Id);
					handler4.AppendLiteral("</nameHash>\n");
					StringBuilder stringBuilder6 = stringBuilder5.Append(ref handler4);
					StringBuilder.AppendInterpolatedStringHandler handler5 = new StringBuilder.AppendInterpolatedStringHandler(26, 1, stringBuilder6);
					handler5.AppendLiteral("      <txdHash>");
					handler5.AppendFormatted(item.Txd);
					handler5.AppendLiteral("</txdHash>\n");
					StringBuilder stringBuilder7 = stringBuilder6.Append(ref handler5);
					StringBuilder.AppendInterpolatedStringHandler handler6 = new StringBuilder.AppendInterpolatedStringHandler(26, 1, stringBuilder7);
					handler6.AppendLiteral("      <txtHash>");
					handler6.AppendFormatted(item.Txt);
					handler6.AppendLiteral("</txtHash>\n");
					StringBuilder stringBuilder8 = stringBuilder7.Append(ref handler6);
					StringBuilder.AppendInterpolatedStringHandler handler7 = new StringBuilder.AppendInterpolatedStringHandler(20, 1, stringBuilder8);
					handler7.AppendLiteral("      <zone>");
					handler7.AppendFormatted(value);
					handler7.AppendLiteral("</zone>\n");
					stringBuilder9 = stringBuilder8.Append(ref handler7).Append("      <type>TYPE_TATTOO</type>\n      <faction>FM</faction>\n      <garment>All</garment>\n");
					StringBuilder stringBuilder10 = stringBuilder9;
					StringBuilder.AppendInterpolatedStringHandler handler8 = new StringBuilder.AppendInterpolatedStringHandler(24, 1, stringBuilder9);
					handler8.AppendLiteral("      <gender>");
					handler8.AppendFormatted((item.Gender == "f") ? tuple.Item4 : tuple.Item3);
					handler8.AppendLiteral("</gender>\n");
					stringBuilder10.Append(ref handler8).Append("      <award />\n      <awardLevel />\n    </Item>\n");
				}
			}
		}
		stringBuilder9 = stringBuilder;
		StringBuilder stringBuilder11 = stringBuilder9;
		handler = new StringBuilder.AppendInterpolatedStringHandler(82, 1, stringBuilder9);
		handler.AppendLiteral("  </presets>\n\n  <nameHash>");
		handler.AppendFormatted(coll);
		handler.AppendLiteral("</nameHash>\n\n  <medalLocations content=\"vector2_array\">\n");
		stringBuilder11.Append(ref handler);
		string[] array = new string[3] { "0.070000", "0.150000", "0.230000" };
		foreach (string value2 in array)
		{
			string[] array2 = new string[4] { "0.140000", "0.370000", "0.600000", "0.835000" };
			foreach (string value3 in array2)
			{
				stringBuilder9 = stringBuilder;
				StringBuilder stringBuilder12 = stringBuilder9;
				handler = new StringBuilder.AppendInterpolatedStringHandler(6, 2, stringBuilder9);
				handler.AppendLiteral("    ");
				handler.AppendFormatted(value3);
				handler.AppendLiteral("\t");
				handler.AppendFormatted(value2);
				handler.AppendLiteral("\n");
				stringBuilder12.Append(ref handler);
			}
		}
		array = new string[4] { "0.100000", "0.300000", "0.500000", "0.700000" };
		foreach (string value4 in array)
		{
			stringBuilder9 = stringBuilder;
			StringBuilder stringBuilder13 = stringBuilder9;
			handler = new StringBuilder.AppendInterpolatedStringHandler(14, 1, stringBuilder9);
			handler.AppendLiteral("    ");
			handler.AppendFormatted(value4);
			handler.AppendLiteral("\t0.700000\n");
			stringBuilder13.Append(ref handler);
		}
		stringBuilder.Append("  </medalLocations>\n\n  <medalScale x=\"0.240000\" y=\"0.100000\" />\n</PedDecorationCollection>\n");
		return stringBuilder.ToString();
	}

	private static string Num(double v)
	{
		return v.ToString("R", CultureInfo.InvariantCulture);
	}

	private static void SetXY(XElement item, string name, double[] v)
	{
		XElement? obj = item.Element(name) ?? Add(item, name);
		obj.SetAttributeValue("x", Num(v[0]));
		obj.SetAttributeValue("y", Num(v[1]));
	}

	private static XElement Add(XElement item, string name)
	{
		XElement xElement = new XElement(name);
		item.Add(xElement);
		return xElement;
	}

	private static bool IsOurs(byte[] bytes)
	{
		return ZalazyService.DecodeText(bytes).Contains("miami_graphics tattoo swaps", StringComparison.Ordinal);
	}

	private static string OrigPath(Place p)
	{
		return Path.Combine(StateDir, "orig", p.UpdatePath.ToLowerInvariant().Replace('/', Path.DirectorySeparatorChar));
	}

	private static List<Patched> LoadState()
	{
		try
		{
			return File.Exists(StatePath) ? (JsonSerializer.Deserialize<List<Patched>>(File.ReadAllText(StatePath)) ?? new List<Patched>()) : new List<Patched>();
		}
		catch
		{
			return new List<Patched>();
		}
	}

	private static void SaveState(List<Patched> state)
	{
		Directory.CreateDirectory(StateDir);
		string text = StatePath + ".tmp";
		File.WriteAllText(text, JsonSerializer.Serialize(state, new JsonSerializerOptions
		{
			WriteIndented = true
		}));
		File.Move(text, StatePath, overwrite: true);
	}

	private static bool Write(string gtaRoot, string updateRpfPath, Place place, byte[]? bytes)
	{
		if (place.Day11)
		{
			if (bytes == null)
			{
				BackpackDlcService.UnmergeDataFile(gtaRoot, place.Rel);
			}
			else
			{
				BackpackDlcService.MergeDataFile(gtaRoot, place.Rel, bytes, "PED_OVERLAY_FILE", Day11BackupPath);
			}
			return false;
		}
		if (place.MountDlc != null)
		{
			DlcPatchService.Set(updateRpfPath, place.MountDlc, place.Rel, bytes);
			return true;
		}
		string[] parts;
		using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(updateRpfPath))
		{
			parts = place.UpdatePath.ToLowerInvariant().Split('/');
			IArchiveDirectory archiveDirectory = rageArchiveWrapper.Root;
			string[] subArray = parts[..^1];
			foreach (string part in subArray)
			{
				IArchiveDirectory archiveDirectory2 = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
				if (archiveDirectory2 == null)
				{
					if (bytes == null)
					{
						return false;
					}
					archiveDirectory2 = archiveDirectory.CreateDirectory();
				}
				if (bytes != null)
				{
					archiveDirectory2.Name = part;
				}
				archiveDirectory = archiveDirectory2;
			}
			bool flag = false;
			while (true)
			{
				IArchiveFile archiveFile = archiveDirectory.GetFiles().FirstOrDefault(Same);
				if (archiveFile == null)
				{
					break;
				}
				archiveDirectory.DeleteFile(archiveFile);
				flag = true;
			}
			if (bytes == null)
			{
				if (!flag)
				{
					return false;
				}
			}
			else
			{
				IArchiveBinaryFile archiveBinaryFile = archiveDirectory.CreateBinaryFile();
				archiveBinaryFile.Name = parts[^1];
				archiveBinaryFile.Import(new MemoryStream(bytes));
				archiveBinaryFile.IsCompressed = false;
				archiveBinaryFile.IsEncrypted = false;
				archiveBinaryFile.UncompressedSize = (uint)bytes.Length;
			}
			rageArchiveWrapper.Flush();
			return true;
		}
		bool Same(IArchiveFile f)
		{
			return f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase);
		}
	}

	private static bool IsLower(string s)
	{
		return string.Equals(s, s.ToLowerInvariant(), StringComparison.Ordinal);
	}

	private static bool OddCase(string updateRpfPath, string path)
	{
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpfPath);
		string[] parts = path.Split('/');
		IArchiveDirectory archiveDirectory = rageArchiveWrapper.Root;
		string[] subArray = parts[..^1];
		foreach (string part in subArray)
		{
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return false;
			}
			if (!IsLower(archiveDirectory.Name))
			{
				return true;
			}
		}
		List<IArchiveFile> list = (from f in archiveDirectory.GetFiles()
			where f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase)
			select f).ToList();
		return list.Count > 1 || list.Any((IArchiveFile f) => !IsLower(f.Name));
	}

	private static byte[]? ReadLive(string gtaRoot, string updateRpfPath, Place place)
	{
		if (!place.Day11)
		{
			return ReadUpdateFile(updateRpfPath, place.UpdatePath);
		}
		string text = BackpackDlcService.ResolvePath(gtaRoot);
		if (!File.Exists(text))
		{
			return null;
		}
		return ReadUpdateFile(text, place.Rel);
	}

	private static byte[]? ReadUpdateFile(string updateRpfPath, string path)
	{
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpfPath);
		string[] parts = path.Split('/');
		IArchiveDirectory archiveDirectory = rageArchiveWrapper.Root;
		string[] subArray = parts[..^1];
		foreach (string part in subArray)
		{
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return null;
			}
		}
		IArchiveFile archiveFile = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
		return (archiveFile == null) ? null : ZalazyService.ReadEntryDecoded(archiveFile);
	}
}
