using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using CodeWalker.GameFiles;
using CodeWalker.Utils;

namespace MiamiGraphics.Core.Services;

public static class TracerGraftService
{
	public sealed class Report
	{
		public List<string> Effects { get; } = new List<string>();

		public List<string> Textures { get; } = new List<string>();

		public int Emitters { get; set; }

		public int Particles { get; set; }

		public int Drawables { get; set; }

		public int Replaced { get; set; }

		public int Added { get; set; }

		public List<string> Warnings { get; } = new List<string>();

		public List<string> TextureFixes { get; } = new List<string>();

		public Dictionary<string, string> Aliases { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

		public int SameAsBase { get; set; }

		public Dictionary<string, string> EffectAliases { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

		public int StrippedAliases { get; set; }

		public bool AddedEmptyDrawableDictionary { get; set; }

		public override string ToString()
		{
			return $"эффектов {Effects.Count} [{string.Join(", ", Effects)}], излучателей {Emitters}, частиц {Particles}, " + ((Drawables > 0) ? $"моделей {Drawables}, " : "") + $"текстур {Textures.Count} [{string.Join(", ", Textures)}]" + ((SameAsBase > 0) ? $"; как у базы: {SameAsBase}" : "") + (AddedEmptyDrawableDictionary ? "; у базы не было словаря моделей - добавлен пустой" : "") + ((Aliases.Count > 0) ? ("; под своим именем (у базы ими пользуются другие эффекты): " + string.Join(", ", Aliases.Values)) : "") + ((TextureFixes.Count > 0) ? ("; текстуры поправлены: " + string.Join("; ", TextureFixes)) : "") + ((Warnings.Count > 0) ? ("; предупреждения: " + string.Join("; ", Warnings)) : "");
		}
	}

	private enum Take
	{
		Keep,
		Replace,
		Add,
		Alias
	}

	private const string Effects = "EffectRuleDictionary";

	private const string Emitters = "EmitterRuleDictionary";

	private const string Particles = "ParticleRuleDictionary";

	private const string Textures = "TextureDictionary";

	private const string Drawables = "DrawableDictionary";

	private const string DrawableTextureRefs = "ShaderGroup/Shaders/Item/Parameters/Item[@type='Texture']/Name";

	private static readonly Regex MixAliasName = new Regex("_mgm\\d+$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public static byte[] Graft(byte[] baseCore, byte[] donorCore, out Report report)
	{
		return Graft(baseCore, donorCore, (string n) => n.Contains("tracer", StringComparison.OrdinalIgnoreCase), out report);
	}

	public static byte[] GraftHitEffects(byte[] baseCore, byte[] donorCore, string? donorBloodFx, string? donorWeaponFx, out Report report)
	{
		HashSet<string> hashSet = HitEffectNames(donorBloodFx, donorWeaponFx);
		return Graft(baseCore, donorCore, hashSet.Contains, out report, isolate: true);
	}

	public static HashSet<string> HitEffectNames(string? bloodFx, string? weaponFx)
	{
		HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		Scan(bloodFx, "BLOODFX_ENTRY_INFO_START", "BLOODFX_ENTRY_INFO_END");
		Scan(bloodFx, "BLOODFX_EXIT_INFO_START", "BLOODFX_EXIT_INFO_END");
		Scan(weaponFx, "WEAPONFX_INFO_START", "WEAPONFX_INFO_END");
		return names;
		void Scan(string? text, string start, string end)
		{
			if (text != null)
			{
				int num = text.IndexOf(start, StringComparison.Ordinal);
				int num2 = ((num < 0) ? (-1) : text.IndexOf(end, num, StringComparison.Ordinal));
				if (num >= 0 && num2 >= 0)
				{
					string[] array = text.Substring(num + start.Length, num2 - num - start.Length).Split('\n');
					for (int i = 0; i < array.Length; i++)
					{
						string text2 = array[i].Trim();
						if (text2.Length != 0 && text2[0] != '#')
						{
							string[] array2 = text2.Split(new char[3] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
							foreach (string text3 in array2)
							{
								if (text3.Length > 2 && char.IsLetter(text3[0]) && text3.Contains('_') && text3.All((char c) => char.IsLetterOrDigit(c) || c == '_'))
								{
									names.Add(text3);
								}
							}
						}
					}
				}
			}
		}
	}

	public static byte[] Graft(byte[] baseCore, byte[] donorCore, Func<string, bool> pick, out Report report, bool isolate = false, string? aliasSuffix = null, bool stripOldAliases = false)
	{
		report = new Report();
		string text = Path.Combine(Path.GetTempPath(), "mg_tracergraft_" + Guid.NewGuid().ToString("N"));
		string text2 = Path.Combine(text, "base");
		string text3 = Path.Combine(text, "donor");
		Directory.CreateDirectory(text2);
		Directory.CreateDirectory(text3);
		try
		{
			XmlDocument doc = Export(baseCore, text2, "база", report);
			XmlDocument ddoc = Export(donorCore, text3, "донор", report);
			if (stripOldAliases)
			{
				report.StrippedAliases = StripMixAliases(doc);
			}
			if (isolate)
			{
				MergeIsolated(doc, ddoc, text2, text3, pick, report, aliasSuffix);
			}
			else
			{
				Merge(doc, ddoc, text2, text3, pick, report);
			}
			report.AddedEmptyDrawableDictionary = EnsureDrawableDictionary(doc);
			byte[] array = XmlYpt.GetYpt(doc, text2).Save();
			YptFile yptFile = new YptFile();
			yptFile.Load(array);
			int valueOrDefault = (yptFile.PtfxList?.EffectRuleDictionary?.EffectRules?.data_items?.Length).GetValueOrDefault();
			if (yptFile.ErrorMessage != null || valueOrDefault == 0)
			{
				throw new InvalidDataException("TracerGraft: result does not parse back (" + (yptFile.ErrorMessage ?? "no effect rules") + ")");
			}
			return array;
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

	public static string MergeClipRegions(string baseText, string donorText, IEnumerable<string> textureNames, out List<string> changed, IReadOnlyDictionary<string, string>? aliases = null)
	{
		changed = new List<string>();
		HashSet<string> hashSet = new HashSet<string>(textureNames, StringComparer.OrdinalIgnoreCase);
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (string item in Entries(donorText))
		{
			dictionary[NameOf(item)] = item;
		}
		foreach (var (text3, key) in aliases ?? new Dictionary<string, string>())
		{
			if (hashSet.Contains(text3) && dictionary.TryGetValue(key, out var value))
			{
				dictionary[text3] = text3 + value.Substring(NameOf(value).Length);
			}
		}
		List<string> list = new List<string>();
		HashSet<string> hashSet2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string item2 in Entries(baseText))
		{
			string text4 = NameOf(item2);
			if (hashSet.Contains(text4) && dictionary.TryGetValue(text4, out var value2))
			{
				if (!string.Equals(value2.TrimEnd(), item2.TrimEnd(), StringComparison.Ordinal))
				{
					changed.Add(text4);
				}
				list.Add(value2);
				hashSet2.Add(text4);
			}
			else
			{
				list.Add(item2);
			}
		}
		foreach (string item3 in hashSet.OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase))
		{
			if (!hashSet2.Contains(item3) && dictionary.TryGetValue(item3, out var value3))
			{
				list.Add(value3);
				changed.Add(item3);
			}
		}
		long num = 0L;
		foreach (string item4 in list)
		{
			string[] array = item4.Split(new char[2] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
			if (array.Length > 2 && int.TryParse(array[1], out var result) && int.TryParse(array[2], out var result2))
			{
				num += (long)result * (long)result2;
			}
		}
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append(list.Count).Append("\r\n").Append(num)
			.Append("\r\n");
		foreach (string item5 in list)
		{
			stringBuilder.Append(item5).Append("\r\n");
		}
		return stringBuilder.ToString();
		static List<string> Entries(string text5)
		{
			return (from l in text5.Replace("\r\n", "\n").Split('\n').Skip(2)
				where l.Trim().Length > 0
				select l).ToList();
		}
		static string NameOf(string line)
		{
			return line.Split(' ', '\t')[0];
		}
	}

	internal static bool EnsureDrawableDictionary(XmlDocument doc)
	{
		XmlElement documentElement = doc.DocumentElement;
		if (documentElement == null || documentElement.SelectSingleNode("DrawableDictionary") != null)
		{
			return false;
		}
		if (documentElement.SelectSingleNode("ParticleRuleDictionary/Item/Drawables/Item") == null)
		{
			return false;
		}
		documentElement.AppendChild(doc.CreateElement("DrawableDictionary"));
		return true;
	}

	internal static XmlDocument Export(byte[] core, string dir, string who, Report report)
	{
		YptFile yptFile = new YptFile();
		yptFile.Load(core);
		if (yptFile.PtfxList == null)
		{
			throw new InvalidDataException($"TracerGraft: {who} core.ypt does not parse ({yptFile.ErrorMessage})");
		}
		FixTextures(yptFile, who, report);
		XmlDocument xmlDocument = new XmlDocument();
		xmlDocument.LoadXml(YptXml.GetXml(yptFile, dir));
		return xmlDocument;
	}

	private static void FixTextures(YptFile y, string who, Report report)
	{
		Texture[] array = y.PtfxList?.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>();
		foreach (Texture texture in array)
		{
			if (texture != null && !CanExport(texture))
			{
				byte levels = texture.Levels;
				bool flag = false;
				int num = levels - 1;
				while (num >= 1 && !flag)
				{
					texture.Levels = (byte)num;
					flag = CanExport(texture);
					num--;
				}
				if (flag)
				{
					report.TextureFixes.Add($"{who} {texture.Name}: мипов {levels} -> {texture.Levels}");
				}
				else
				{
					texture.Levels = levels;
					report.Warnings.Add(who + ": текстура " + texture.Name + " не выгружается");
				}
			}
		}
	}

	internal static bool CanExport(Texture t)
	{
		try
		{
			DDSIO.GetDDSFile(t);
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static XmlNode? Find(XmlElement root, string dict, string name)
	{
		foreach (XmlNode item in root.SelectNodes(dict + "/Item"))
		{
			if (item.SelectSingleNode("Name")?.InnerText == name)
			{
				return item;
			}
		}
		return null;
	}

	private static XmlNode Dict(XmlDocument doc, string dict)
	{
		return doc.DocumentElement.SelectSingleNode(dict) ?? doc.DocumentElement.AppendChild(doc.CreateElement(dict));
	}

	private static Dictionary<string, XmlNode> Index(XmlElement root, string dict)
	{
		Dictionary<string, XmlNode> dictionary = new Dictionary<string, XmlNode>(StringComparer.Ordinal);
		foreach (XmlNode item in root.SelectNodes(dict + "/Item"))
		{
			string text = item.SelectSingleNode("Name")?.InnerText;
			if (!string.IsNullOrEmpty(text) && !dictionary.ContainsKey(text))
			{
				dictionary[text] = item;
			}
		}
		return dictionary;
	}

	private static IEnumerable<(string dict, XmlNode node)> Refs(string dict, XmlNode item)
	{
		switch (dict)
		{
		case "EffectRuleDictionary":
			foreach (XmlNode ev in item.SelectNodes("EventEmitters/Item"))
			{
				XmlNode xmlNode5 = ev.SelectSingleNode("EmitterRule");
				if (xmlNode5 != null && xmlNode5.InnerText.Length > 0)
				{
					yield return (dict: "EmitterRuleDictionary", node: xmlNode5);
				}
				XmlNode xmlNode6 = ev.SelectSingleNode("ParticleRule");
				if (xmlNode6 != null && xmlNode6.InnerText.Length > 0)
				{
					yield return (dict: "ParticleRuleDictionary", node: xmlNode6);
				}
			}
			break;
		case "ParticleRuleDictionary":
			foreach (XmlNode item2 in item.SelectNodes(".//TextureName"))
			{
				if (item2.InnerText.Length > 0)
				{
					yield return (dict: "TextureDictionary", node: item2);
				}
			}
			foreach (XmlNode item3 in item.SelectNodes("Drawables/Item/Name"))
			{
				if (item3.InnerText.Length > 0)
				{
					yield return (dict: "DrawableDictionary", node: item3);
				}
			}
			foreach (XmlNode item4 in item.SelectNodes("EffectSpawnerAtRatio/EffectRule | EffectSpawnerOnCollision/EffectRule"))
			{
				if (item4.InnerText.Length > 0)
				{
					yield return (dict: "EffectRuleDictionary", node: item4);
				}
			}
			break;
		case "DrawableDictionary":
			foreach (XmlNode item5 in item.SelectNodes("ShaderGroup/Shaders/Item/Parameters/Item[@type='Texture']/Name"))
			{
				if (item5.InnerText.Length > 0)
				{
					yield return (dict: "TextureDictionary", node: item5);
				}
			}
			break;
		}
	}

	private static Dictionary<string, HashSet<string>> Walk(Dictionary<string, Dictionary<string, XmlNode>> idx, IEnumerable<string> start)
	{
		Dictionary<string, HashSet<string>> dictionary = new string[5] { "EffectRuleDictionary", "EmitterRuleDictionary", "ParticleRuleDictionary", "TextureDictionary", "DrawableDictionary" }.ToDictionary((string d) => d, (string _) => new HashSet<string>(StringComparer.Ordinal));
		Queue<(string, string)> queue = new Queue<(string, string)>(start.Select((string n) => (Effects: "EffectRuleDictionary", n: n)));
		while (queue.Count > 0)
		{
			var (text, text2) = queue.Dequeue();
			if (!dictionary[text].Add(text2) || !idx[text].TryGetValue(text2, out XmlNode value))
			{
				continue;
			}
			foreach (var (item, xmlNode) in Refs(text, value))
			{
				queue.Enqueue((item, xmlNode.InnerText));
			}
		}
		return dictionary;
	}

	private static string Normalized(XmlNode item)
	{
		XmlNode xmlNode = item.CloneNode(deep: true);
		foreach (XmlNode item2 in xmlNode.SelectNodes(".//RandomIndex").Cast<XmlNode>().ToList())
		{
			item2.ParentNode.RemoveChild(item2);
		}
		return xmlNode.OuterXml;
	}

	private static byte[]? TextureFile(XmlNode item, string dir)
	{
		string text = item.SelectSingleNode("FileName")?.InnerText;
		if (string.IsNullOrEmpty(text))
		{
			return null;
		}
		string path = Path.Combine(dir, text);
		if (!File.Exists(path))
		{
			return null;
		}
		return File.ReadAllBytes(path);
	}

	public static bool IsMixAlias(string? name)
	{
		if (!string.IsNullOrEmpty(name))
		{
			return MixAliasName.IsMatch(name);
		}
		return false;
	}

	private static int StripMixAliases(XmlDocument doc)
	{
		int num = 0;
		XmlElement documentElement = doc.DocumentElement;
		string[] array = new string[5] { "EffectRuleDictionary", "EmitterRuleDictionary", "ParticleRuleDictionary", "TextureDictionary", "DrawableDictionary" };
		foreach (string text in array)
		{
			foreach (XmlNode item in documentElement.SelectNodes(text + "/Item").Cast<XmlNode>().ToList())
			{
				string text2 = item.SelectSingleNode("Name")?.InnerText;
				if (text2 != null && MixAliasName.IsMatch(text2))
				{
					item.ParentNode.RemoveChild(item);
					num++;
				}
			}
		}
		return num;
	}

	private static void MergeIsolated(XmlDocument doc, XmlDocument ddoc, string dirA, string dirB, Func<string, bool> pick, Report report, string? forceSuffix = null)
	{
		XmlElement root = doc.DocumentElement;
		XmlElement droot = ddoc.DocumentElement;
		string[] array = new string[5] { "EffectRuleDictionary", "EmitterRuleDictionary", "ParticleRuleDictionary", "TextureDictionary", "DrawableDictionary" };
		Dictionary<string, Dictionary<string, XmlNode>> B = array.ToDictionary((string d) => d, (string d) => Index(root, d));
		Dictionary<string, Dictionary<string, XmlNode>> D = array.ToDictionary((string d) => d, (string d) => Index(droot, d));
		HashSet<string> roots = new HashSet<string>(D["EffectRuleDictionary"].Keys.Where(pick), StringComparer.Ordinal);
		Dictionary<string, HashSet<string>> dictionary = Walk(D, roots);
		Dictionary<string, HashSet<string>> dictionary2 = Walk(B, B["EffectRuleDictionary"].Keys.Where((string n) => !roots.Contains(n)));
		Dictionary<string, Dictionary<string, Take>> take = array.ToDictionary((string d) => d, (string _) => new Dictionary<string, Take>(StringComparer.Ordinal));
		string[] array2 = array;
		foreach (string text in array2)
		{
			foreach (string item in dictionary[text])
			{
				if (!D[text].TryGetValue(item, out var value))
				{
					if (text != "DrawableDictionary")
					{
						report.Warnings.Add("у донора нет " + text.Replace("RuleDictionary", "").Replace("Dictionary", "") + "/" + item);
					}
					continue;
				}
				if (text == "EffectRuleDictionary" && roots.Contains(item))
				{
					take[text][item] = ((forceSuffix != null) ? Take.Alias : (B[text].ContainsKey(item) ? Take.Replace : Take.Add));
					continue;
				}
				if (!B[text].TryGetValue(item, out var value2))
				{
					take[text][item] = Take.Add;
					continue;
				}
				bool num2;
				if (!(text == "TextureDictionary"))
				{
					num2 = Normalized(value2) == Normalized(value);
					goto IL_02f9;
				}
				byte[] array3 = TextureFile(value2, dirA);
				if (array3 != null)
				{
					byte[] array4 = TextureFile(value, dirB);
					if (array4 != null)
					{
						num2 = array3.AsSpan().SequenceEqual(array4);
						goto IL_02f9;
					}
				}
				goto IL_0325;
				IL_0325:
				take[text][item] = ((!(text == "EffectRuleDictionary") && !dictionary2[text].Contains(item) && forceSuffix == null) ? Take.Replace : Take.Alias);
				continue;
				IL_02f9:
				if (num2)
				{
					take[text][item] = Take.Keep;
					report.SameAsBase++;
					continue;
				}
				goto IL_0325;
			}
		}
		bool flag = true;
		while (flag)
		{
			flag = false;
			array2 = new string[3] { "EffectRuleDictionary", "ParticleRuleDictionary", "DrawableDictionary" };
			foreach (string text2 in array2)
			{
				foreach (string item2 in (from kv in take[text2]
					where kv.Value == Take.Keep
					select kv.Key).ToList())
				{
					if (Refs(text2, D[text2][item2]).Any(((string dict, XmlNode node) r) => take[r.dict].TryGetValue(r.node.InnerText, out var value8) && value8 == Take.Alias))
					{
						take[text2][item2] = ((!(text2 == "EffectRuleDictionary") && !dictionary2[text2].Contains(item2) && forceSuffix == null) ? Take.Replace : Take.Alias);
						report.SameAsBase--;
						flag = true;
					}
				}
			}
		}
		Dictionary<string, Dictionary<string, string>> dictionary3 = array.ToDictionary((string d) => d, (string d) => take[d].Where((KeyValuePair<string, Take> kv) => kv.Value == Take.Alias).ToDictionary((KeyValuePair<string, Take> kv) => kv.Key, (KeyValuePair<string, Take> kv) => AliasOf(d, kv.Key), StringComparer.Ordinal));
		array2 = array;
		string key2;
		string value3;
		foreach (string key in array2)
		{
			foreach (KeyValuePair<string, string> item3 in dictionary3[key])
			{
				item3.Deconstruct(out key2, out value3);
				string value4 = key2;
				string key3 = value3;
				report.Aliases[key3] = value4;
			}
		}
		if (forceSuffix != null)
		{
			foreach (KeyValuePair<string, string> item4 in dictionary3["EffectRuleDictionary"])
			{
				item4.Deconstruct(out value3, out key2);
				string key4 = value3;
				string value5 = key2;
				report.EffectAliases[key4] = value5;
			}
		}
		array2 = array;
		foreach (string text3 in array2)
		{
			if (!take[text3].Values.Any((Take t) => t != Take.Keep))
			{
				continue;
			}
			XmlNode xmlNode = Dict(doc, text3);
			foreach (KeyValuePair<string, Take> item5 in take[text3])
			{
				item5.Deconstruct(out key2, out var value6);
				string text4 = key2;
				Take take2 = value6;
				if (take2 == Take.Keep)
				{
					continue;
				}
				XmlNode xmlNode2 = doc.ImportNode(D[text3][text4], deep: true);
				foreach (var (key5, xmlNode3) in Refs(text3, xmlNode2))
				{
					if (dictionary3[key5].TryGetValue(xmlNode3.InnerText, out var value7))
					{
						xmlNode3.InnerText = value7;
					}
				}
				string text5 = ((take2 == Take.Alias) ? dictionary3[text3][text4] : text4);
				xmlNode2.SelectSingleNode("Name").InnerText = text5;
				switch (text3)
				{
				case "TextureDictionary":
				{
					string path = xmlNode2.SelectSingleNode("FileName")?.InnerText ?? (text4 + ".dds");
					if (!File.Exists(Path.Combine(dirB, path)))
					{
						report.Warnings.Add("текстура донора " + text4 + " не выгрузилась - останется базы");
						continue;
					}
					xmlNode2.SelectSingleNode("FileName").InnerText = Path.GetRelativePath(dirA, Path.Combine(dirB, path));
					report.Textures.Add(text5);
					break;
				}
				case "EffectRuleDictionary":
					report.Effects.Add(text5);
					break;
				case "EmitterRuleDictionary":
					report.Emitters++;
					break;
				case "DrawableDictionary":
					report.Drawables++;
					break;
				default:
					report.Particles++;
					break;
				}
				if (take2 == Take.Replace)
				{
					xmlNode.ReplaceChild(xmlNode2, B[text3][text4]);
					report.Replaced++;
				}
				else
				{
					xmlNode.AppendChild(xmlNode2);
					report.Added++;
				}
			}
		}
		string AliasOf(string d, string n)
		{
			string text6 = forceSuffix ?? "_mgh";
			string text7 = n + text6;
			int num3 = 2;
			while (B[d].ContainsKey(text7) || D[d].ContainsKey(text7))
			{
				text7 = $"{n}{text6}{num3}";
				num3++;
			}
			return text7;
		}
	}

	private static void Merge(XmlDocument doc, XmlDocument ddoc, string dirA, string dirB, Func<string, bool> pick, Report report)
	{
		XmlElement root = doc.DocumentElement;
		XmlElement droot = ddoc.DocumentElement;
		List<string> list = new List<string>();
		List<string> list2 = new List<string>();
		List<string> list3 = new List<string>();
		List<string> list4 = new List<string>();
		List<string> list5 = new List<string>();
		Queue<string> queue = new Queue<string>();
		foreach (XmlNode item in droot.SelectNodes("EffectRuleDictionary/Item"))
		{
			string text = item.SelectSingleNode("Name")?.InnerText ?? "";
			if (pick(text))
			{
				queue.Enqueue(text);
			}
		}
		while (queue.Count > 0)
		{
			string text2 = queue.Dequeue();
			if (list.Contains(text2))
			{
				continue;
			}
			list.Add(text2);
			XmlNode xmlNode = Find(droot, "EffectRuleDictionary", text2);
			if (xmlNode == null)
			{
				report.Warnings.Add("у донора нет эффекта " + text2);
				continue;
			}
			foreach (XmlNode item2 in xmlNode.SelectNodes("EventEmitters/Item"))
			{
				string text3 = item2.SelectSingleNode("EmitterRule")?.InnerText;
				string text4 = item2.SelectSingleNode("ParticleRule")?.InnerText;
				if (!string.IsNullOrEmpty(text3) && !list2.Contains(text3))
				{
					list2.Add(text3);
				}
				if (string.IsNullOrEmpty(text4) || list3.Contains(text4))
				{
					continue;
				}
				list3.Add(text4);
				XmlNode xmlNode3 = Find(droot, "ParticleRuleDictionary", text4);
				if (xmlNode3 == null)
				{
					continue;
				}
				foreach (XmlNode item3 in xmlNode3.SelectNodes(".//TextureName"))
				{
					if (!string.IsNullOrEmpty(item3.InnerText) && !list4.Contains(item3.InnerText))
					{
						list4.Add(item3.InnerText);
					}
				}
				foreach (XmlNode item4 in xmlNode3.SelectNodes("EffectSpawnerAtRatio/EffectRule | EffectSpawnerOnCollision/EffectRule"))
				{
					if (!string.IsNullOrEmpty(item4.InnerText))
					{
						queue.Enqueue(item4.InnerText);
					}
				}
				foreach (XmlNode item5 in xmlNode3.SelectNodes("Drawables/Item/Name"))
				{
					if (string.IsNullOrEmpty(item5.InnerText) || list5.Contains(item5.InnerText))
					{
						continue;
					}
					XmlNode xmlNode7 = Find(droot, "DrawableDictionary", item5.InnerText);
					if (xmlNode7 == null)
					{
						continue;
					}
					list5.Add(item5.InnerText);
					foreach (XmlNode item6 in xmlNode7.SelectNodes("ShaderGroup/Shaders/Item/Parameters/Item[@type='Texture']/Name"))
					{
						if (!string.IsNullOrEmpty(item6.InnerText) && !list4.Contains(item6.InnerText))
						{
							list4.Add(item6.InnerText);
						}
					}
				}
			}
		}
		Copy("EffectRuleDictionary", list);
		report.Effects.AddRange(list);
		report.Emitters = Copy("EmitterRuleDictionary", list2);
		report.Particles = Copy("ParticleRuleDictionary", list3);
		report.Drawables = Copy("DrawableDictionary", list5);
		XmlNode xmlNode9 = root.SelectSingleNode("TextureDictionary");
		foreach (string item7 in list4)
		{
			XmlNode xmlNode10 = Find(droot, "TextureDictionary", item7);
			if (xmlNode10 == null)
			{
				report.Warnings.Add("у донора нет текстуры " + item7 + " - останется базы");
				continue;
			}
			string path = xmlNode10.SelectSingleNode("FileName")?.InnerText ?? (item7 + ".dds");
			if (!File.Exists(Path.Combine(dirB, path)))
			{
				report.Warnings.Add("текстура донора " + item7 + " не выгрузилась - останется базы");
				continue;
			}
			XmlNode xmlNode11 = doc.ImportNode(xmlNode10, deep: true);
			xmlNode11.SelectSingleNode("FileName").InnerText = Path.GetRelativePath(dirA, Path.Combine(dirB, path));
			XmlNode xmlNode12 = Find(root, "TextureDictionary", item7);
			if (xmlNode12 != null)
			{
				xmlNode9.ReplaceChild(xmlNode11, xmlNode12);
			}
			else
			{
				xmlNode9.AppendChild(xmlNode11);
			}
			report.Textures.Add(item7);
		}
		int Copy(string dict, IEnumerable<string> names)
		{
			int num = 0;
			if (!names.Any())
			{
				return 0;
			}
			XmlNode xmlNode13 = Dict(doc, dict);
			foreach (string name in names)
			{
				XmlNode xmlNode14 = Find(droot, dict, name);
				if (xmlNode14 == null)
				{
					report.Warnings.Add("у донора нет " + dict.Replace("RuleDictionary", "") + "/" + name);
				}
				else
				{
					XmlNode xmlNode15 = Find(root, dict, name);
					XmlNode newChild = doc.ImportNode(xmlNode14, deep: true);
					if (xmlNode15 != null)
					{
						xmlNode13.ReplaceChild(newChild, xmlNode15);
						report.Replaced++;
					}
					else
					{
						xmlNode13.AppendChild(newChild);
						report.Added++;
					}
					num++;
				}
			}
			return num;
		}
	}
}
