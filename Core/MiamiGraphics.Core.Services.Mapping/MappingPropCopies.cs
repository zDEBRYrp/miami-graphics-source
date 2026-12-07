using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Xml;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Arena;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingPropCopies
{
	public sealed class Spec
	{
		public int V { get; set; } = 1;

		public string Loc { get; set; } = "";

		public List<Item> Items { get; set; } = new List<Item>();
	}

	public sealed class Item
	{
		public string Arch { get; set; } = "";

		public string Copy { get; set; } = "";

		public List<At> At { get; set; } = new List<At>();
	}

	public sealed class At
	{
		public string Ymap { get; set; } = "";

		public float[] P { get; set; } = Array.Empty<float>();
	}

	private static readonly string[] HdSuffixes = new string[2] { "+hidr", "+hifr" };

	public static string SpecName(string loc)
	{
		return "miami_" + loc + ".propswaps.json";
	}

	public static string CopyName(string loc, string model)
	{
		return ("miami_" + loc + "_" + model).ToLowerInvariant();
	}

	public static int Apply(MappingLocation loc, ArenaBase b, string outDir, ArenaBuilder.Report rep)
	{
		if (loc.View == "studio" || !Directory.Exists(outDir))
		{
			return 0;
		}
		List<string> list = (from path2 in Directory.GetFiles(outDir)
			select ModelOf(Path.GetFileName(path2)) into result
			where result != null
			select (result)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy((string result) => result, StringComparer.OrdinalIgnoreCase).ToList();
		Dictionary<string, XmlDocument> dictionary = new Dictionary<string, XmlDocument>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		XmlDocument xmlDocument = null;
		Spec spec = new Spec
		{
			Loc = loc.Id
		};
		int num = 0;
		foreach (string m in list)
		{
			if (!MappingSharedDefs.IsLibraryProp(m, loc) || loc.Core.Contains(m, StringComparer.OrdinalIgnoreCase))
			{
				continue;
			}
			uint h = JenkHash.GenHash(m);
			if (b.Archetypes.TryGetValue(h, out Archetype value) && !(value is MloArchetype))
			{
				string text = value.Ytyp?.RpfFileEntry?.Name;
				if (text != null && text.Length > 0)
				{
					List<ArenaEntity> list2 = b.Outside.Where((ArenaEntity e) => e.ArchetypeHash == h).ToList();
					List<ArenaMlo> list3 = b.Mlos.Where((ArenaMlo ml) => ml.Entities.Any((ArenaEntity e) => e.ArchetypeHash == h)).ToList();
					if (list2.Count == 0 && list3.Count == 0)
					{
						continue;
					}
					if (list3.Count > 0 && loc.GraftInMlo)
					{
						rep.Warnings.Add(m + ": в интерьере, описание которого подменяет сервер, - правка остаётся у всех таких пропов города");
						continue;
					}
					if (list2.Any((ArenaEntity e) => b.EntityYmap(e) == null))
					{
						rep.Warnings.Add(m + ": экземпляр без ymap в основе - правка остаётся у всех таких пропов города");
						continue;
					}
					string text2 = CopyName(loc.Id, m);
					JenkIndex.Ensure(text2);
					List<(XmlElement, string)> list4 = new List<(XmlElement, string)>();
					bool flag = true;
					foreach (ArenaMlo item3 in list3)
					{
						uint num2 = JenkHash.GenHash(item3.Name.ToLowerInvariant());
						if (b.Archetypes.TryGetValue(num2, out Archetype value2))
						{
							string mloYtyp = value2.Ytyp?.RpfFileEntry?.Name;
							if (mloYtyp != null && mloYtyp.Length > 0)
							{
								XmlElement? xmlElement = FindArchetype(Doc(mloYtyp, value2.Ytyp, outDir, dictionary), num2);
								List<(XmlElement, string)> list5 = ((xmlElement != null) ? (from XmlElement en in xmlElement.SelectNodes(".//entities/Item")
									select en.SelectSingleNode("archetypeName") as XmlElement into an
									where an != null && MetaHashOf(an.InnerText) == h
									select (an, mloYtyp: mloYtyp)).ToList() : null);
								if (list5 == null || list5.Count == 0)
								{
									flag = false;
									break;
								}
								list4.AddRange(list5);
								continue;
							}
						}
						flag = false;
						break;
					}
					XmlDocument xmlDocument2 = Doc(text, value.Ytyp, outDir, dictionary);
					XmlElement xmlElement2 = FindArchetype(xmlDocument2, h);
					if (!flag || xmlElement2 == null)
					{
						rep.Warnings.Add(m + ": экземпляры интерьера или описание пропа не найдены - правка остаётся у всех таких пропов города");
						continue;
					}
					string text3 = ((File.Exists(Path.Combine(outDir, m + ".yft")) || (!File.Exists(Path.Combine(outDir, m + ".ydr")) && b.Has(m + ".yft"))) ? ".yft" : ".ydr");
					byte[] array = ReadOut(outDir, m + text3) ?? b.Read(m + text3);
					if (array == null)
					{
						rep.Warnings.Add(m + ": нет файла модели - правка остаётся у всех таких пропов города");
						continue;
					}
					List<(string, byte[])> list6 = new List<(string, byte[])>();
					string[] hdSuffixes = HdSuffixes;
					foreach (string text4 in hdSuffixes)
					{
						byte[] array2 = ReadOut(outDir, m + text4 + ".ytd") ?? b.Read(m + text4 + ".ytd");
						if (array2 != null)
						{
							list6.Add((text4, array2));
						}
					}
					if (xmlDocument == null)
					{
						xmlDocument = OwnDoc(loc, outDir, xmlDocument2);
					}
					XmlElement xmlElement3 = (XmlElement)xmlDocument.ImportNode(xmlElement2, deep: true);
					SetText(xmlElement3, "name", text2);
					SetText(xmlElement3, "assetName", text2);
					xmlDocument.SelectSingleNode("/CMapTypes/archetypes").AppendChild(xmlElement3);
					foreach (var item4 in list4)
					{
						XmlElement item = item4.Item1;
						string item2 = item4.Item2;
						item.InnerText = text2;
						hashSet.Add(item2);
					}
					foreach (string f in new string[2]
					{
						m + ".ydr",
						m + ".yft"
					}.Concat(HdSuffixes.Select((string hd) => m + hd + ".ytd")))
					{
						string path = Path.Combine(outDir, f);
						if (File.Exists(path))
						{
							File.Delete(path);
						}
						rep.Files.RemoveAll((string x) => x.Equals(f, StringComparison.OrdinalIgnoreCase));
					}
					Write(outDir, text2 + text3, array, rep);
					foreach (var (text5, bytes) in list6)
					{
						Write(outDir, text2 + text5 + ".ytd", bytes, rep);
					}
					if (list2.Count > 0)
					{
						spec.Items.Add(new Item
						{
							Arch = m,
							Copy = text2,
							At = list2.Select((ArenaEntity e) => new At
							{
								Ymap = b.EntityYmap(e),
								P = new float[3]
								{
									e.Position.X,
									e.Position.Y,
									e.Position.Z
								}
							}).ToList()
						});
					}
					num++;
					continue;
				}
			}
			rep.Warnings.Add(m + ": нет описания пропа в основе - правка остаётся у всех таких пропов города");
		}
		if (num == 0)
		{
			return 0;
		}
		string text6 = Path.Combine(Path.GetTempPath(), "mg_propcopies_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text6);
		try
		{
			if (xmlDocument != null)
			{
				Write(outDir, MappingWorkBuilder.YtypName(loc.Id), XmlMeta.GetData(xmlDocument, MetaFormat.RSC, text6), rep);
			}
			foreach (string item5 in hashSet)
			{
				Write(outDir, item5, XmlMeta.GetData(dictionary[item5], MetaFormat.RSC, text6), rep);
			}
		}
		finally
		{
			try
			{
				Directory.Delete(text6, recursive: true);
			}
			catch
			{
			}
		}
		if (spec.Items.Count > 0)
		{
			File.WriteAllText(Path.Combine(outDir, SpecName(loc.Id)), JsonSerializer.Serialize(spec));
		}
		return num;
	}

	public static Spec? ReadSpec(byte[] rpf)
	{
		try
		{
			using MemoryStream stream = new MemoryStream(rpf, writable: false);
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, "place.rpf", leaveOpen: true);
			return ReadSpec(rageArchiveWrapper.Root);
		}
		catch
		{
			return null;
		}
	}

	public static Spec? ReadSpecFile(string rpfPath)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(rpfPath);
			return ReadSpec(rageArchiveWrapper.Root);
		}
		catch
		{
			return null;
		}
	}

	private static Spec? ReadSpec(IArchiveDirectory root)
	{
		if (!(root.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.EndsWith(".propswaps.json", StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile file))
		{
			return null;
		}
		return JsonSerializer.Deserialize<Spec>(ZalazyService.ReadEntryDecoded(file));
	}

	internal static string? ModelOf(string file)
	{
		string text = Path.GetExtension(file).ToLowerInvariant();
		string text2 = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
		if ((text == ".ydr" || text == ".yft") ? true : false)
		{
			return text2;
		}
		if (text == ".ytd")
		{
			string[] hdSuffixes = HdSuffixes;
			foreach (string text3 in hdSuffixes)
			{
				if (text2.EndsWith(text3, StringComparison.Ordinal))
				{
					string text4 = text2;
					int length = text3.Length;
					return text4.Substring(0, text4.Length - length);
				}
			}
		}
		return null;
	}

	private static byte[]? ReadOut(string outDir, string file)
	{
		string path = Path.Combine(outDir, file);
		if (!File.Exists(path))
		{
			return null;
		}
		return File.ReadAllBytes(path);
	}

	private static void Write(string outDir, string file, byte[] bytes, ArenaBuilder.Report rep)
	{
		File.WriteAllBytes(Path.Combine(outDir, file), bytes);
		if (!rep.Files.Contains(file, StringComparer.OrdinalIgnoreCase))
		{
			rep.Files.Add(file);
		}
	}

	private static XmlDocument Doc(string name, YtypFile src, string outDir, Dictionary<string, XmlDocument> docs)
	{
		if (docs.TryGetValue(name, out XmlDocument value))
		{
			return value;
		}
		value = new XmlDocument();
		byte[] array = ReadOut(outDir, name);
		string filename;
		if (array != null)
		{
			YtypFile ytypFile = new YtypFile();
			ytypFile.Load(array);
			ytypFile.Name = name;
			value.LoadXml(MetaXml.GetXml(ytypFile, out filename));
		}
		else
		{
			value.LoadXml(MetaXml.GetXml(src, out filename));
		}
		return docs[name] = value;
	}

	private static XmlDocument OwnDoc(MappingLocation loc, string outDir, XmlDocument shellFrom)
	{
		string text = MappingWorkBuilder.YtypName(loc.Id);
		XmlDocument xmlDocument = new XmlDocument();
		byte[] array = ReadOut(outDir, text);
		if (array != null)
		{
			YtypFile ytypFile = new YtypFile();
			ytypFile.Load(array);
			ytypFile.Name = text;
			xmlDocument.LoadXml(MetaXml.GetXml(ytypFile, out var _));
			return xmlDocument;
		}
		xmlDocument.LoadXml(shellFrom.OuterXml);
		XmlElement documentElement = xmlDocument.DocumentElement;
		string[] array2 = new string[4] { "extensions", "archetypes", "dependencies", "compositeEntityTypes" };
		foreach (string xpath in array2)
		{
			if (!(documentElement.SelectSingleNode(xpath) is XmlElement xmlElement))
			{
				continue;
			}
			foreach (XmlNode item in xmlElement.ChildNodes.Cast<XmlNode>().ToList())
			{
				xmlElement.RemoveChild(item);
			}
		}
		SetText(documentElement, "name", "miami_" + loc.Id);
		return xmlDocument;
	}

	private static void SetText(XmlElement parent, string tag, string text)
	{
		if (parent.SelectSingleNode(tag) is XmlElement xmlElement)
		{
			xmlElement.InnerText = text;
		}
	}

	private static XmlElement? FindArchetype(XmlDocument doc, uint hash)
	{
		return doc.SelectNodes("/CMapTypes/archetypes/Item").Cast<XmlElement>().FirstOrDefault((XmlElement it) => MetaHashOf(it.SelectSingleNode("name")?.InnerText) == hash);
	}

	internal static uint MetaHashOf(string? text)
	{
		string text2 = text?.Trim() ?? "";
		if (text2.Length == 0)
		{
			return 0u;
		}
		if (!text2.StartsWith("hash_", StringComparison.OrdinalIgnoreCase))
		{
			return JenkHash.GenHash(text2.ToLowerInvariant());
		}
		string text3 = text2;
		return Convert.ToUInt32(text3.Substring(5, text3.Length - 5), 16);
	}
}
