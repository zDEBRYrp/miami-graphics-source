using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services.Sky;

public static class GameXmlEditApplier
{
	public sealed record XmlEdit([property: JsonPropertyName("f")] string File, [property: JsonPropertyName("p")] string Path, [property: JsonPropertyName("v")] double Value);

	public sealed record ModEdit([property: JsonPropertyName("m")] string Modifier, [property: JsonPropertyName("v")] string Var, [property: JsonPropertyName("k")] double[] Keys);

	public sealed record Edits(IReadOnlyList<XmlEdit> Xml, IReadOnlyList<ModEdit> Mods)
	{
		public bool Any
		{
			get
			{
				if (Xml.Count <= 0)
				{
					return Mods.Count > 0;
				}
				return true;
			}
		}
	}

	private sealed class Node
	{
		public string Name = "";

		public string? ItemName;

		public int AttrStart;

		public int AttrLength;

		public Node? Parent;

		public readonly List<Node> Children = new List<Node>();
	}

	public const string WeatherXml = "common/data/levels/gta5/weather.xml";

	public const string WaterTuneXml = "common/data/watertune.xml";

	public const string LightningXml = "common/data/effects/vfxlightningsettings.xml";

	public const string ParticleDir = "common/data/levels/gta5/weather/";

	private static readonly Regex ParticleFile = new Regex("^common/data/levels/gta5/weather/[a-z_]+_render_(drop|ground|mist)\\.xml$", RegexOptions.Compiled);

	private static readonly Regex ModsFile = new Regex("^common/data/timecycle/timecycle_mods_[1-4]\\.xml$", RegexOptions.Compiled);

	private static readonly Regex PathRx = new Regex("^([A-Za-z_][A-Za-z0-9_]*(\\[[A-Za-z0-9_]{1,40}\\])?)(/[A-Za-z_][A-Za-z0-9_]*(\\[[A-Za-z0-9_]{1,40}\\])?){0,6}(\\.[xyzw])?$", RegexOptions.Compiled);

	private static readonly Regex VarRx = new Regex("^[a-z0-9_]{2,64}$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex ModNameRx = new Regex("^[A-Za-z0-9_\\-]{1,64}$", RegexOptions.Compiled);

	private static readonly Regex TagRx = new Regex("<(?<close>/)?(?<name>[A-Za-z_][\\w\\-\\.]*)(?<attrs>(?:\\s+[^\\s=/>]+\\s*=\\s*\"[^\"]*\")*)\\s*(?<self>/)?>", RegexOptions.Compiled);

	private static readonly Regex CommentRx = new Regex("<!--.*?-->|<\\?.*?\\?>", RegexOptions.Compiled | RegexOptions.Singleline);

	private static readonly Regex NameText = new Regex("\\G\\s*<Name>\\s*(?<n>[^<]*?)\\s*</Name>", RegexOptions.Compiled);

	private static readonly Regex AttrRx = new Regex("(?<k>[^\\s=/>]+)\\s*=\\s*\"(?<v>[^\"]*)\"", RegexOptions.Compiled);

	private static readonly HashSet<string> FlattenSkip = new HashSet<string>(StringComparer.Ordinal) { "variations", "KeyFrameData", "VersionNumber", "lightningTimeCycleMods" };

	private static readonly Regex ModOpen = new Regex("<modifier\\s+name\\s*=\\s*\"(?<name>[^\"]*)\"(?<rest>[^>]*)>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex NumMods = new Regex("numMods\\s*=\\s*\"(?<n>\\d+)\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex ModLine = new Regex("^(?<ind>\\s*)<(?<var>[a-z0-9_]+)>(?<vals>[^<]*)</\\k<var>>\\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	public static bool AllowedFiles(string rel)
	{
		string text = Norm(rel);
		switch (text)
		{
		default:
			return ParticleFile.IsMatch(text);
		case "common/data/levels/gta5/weather.xml":
		case "common/data/watertune.xml":
		case "common/data/effects/vfxlightningsettings.xml":
			return true;
		}
	}

	public static Edits Parse(string? json)
	{
		List<XmlEdit> list = new List<XmlEdit>();
		List<ModEdit> list2 = new List<ModEdit>();
		if (string.IsNullOrWhiteSpace(json))
		{
			return new Edits(list, list2);
		}
		using JsonDocument jsonDocument = JsonDocument.Parse(json);
		if (jsonDocument.RootElement.ValueKind != JsonValueKind.Object)
		{
			return new Edits(list, list2);
		}
		if (jsonDocument.RootElement.TryGetProperty("xml", out var value) && value.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value.EnumerateArray())
			{
				if (item.ValueKind == JsonValueKind.Object)
				{
					string text = ((item.TryGetProperty("f", out var value2) && value2.ValueKind == JsonValueKind.String) ? Norm(value2.GetString()) : null);
					string text2 = ((item.TryGetProperty("p", out var value3) && value3.ValueKind == JsonValueKind.String) ? value3.GetString().Trim() : null);
					if (text != null && text2 != null && AllowedFiles(text) && PathRx.IsMatch(text2) && item.TryGetProperty("v", out var value4) && value4.ValueKind == JsonValueKind.Number && value4.TryGetDouble(out var value5) && double.IsFinite(value5))
					{
						list.Add(new XmlEdit(text, text2, value5));
					}
				}
			}
		}
		if (jsonDocument.RootElement.TryGetProperty("mods", out var value6) && value6.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item2 in value6.EnumerateArray())
			{
				if (item2.ValueKind != JsonValueKind.Object)
				{
					continue;
				}
				string text3 = ((item2.TryGetProperty("m", out var value7) && value7.ValueKind == JsonValueKind.String) ? value7.GetString().Trim() : null);
				string text4 = ((item2.TryGetProperty("v", out var value8) && value8.ValueKind == JsonValueKind.String) ? value8.GetString().Trim() : null);
				if (text3 != null && text4 != null && ModNameRx.IsMatch(text3) && VarRx.IsMatch(text4) && !TimecycleEditApplier.IsLockedVar(text4) && item2.TryGetProperty("k", out var value9) && value9.ValueKind == JsonValueKind.Array)
				{
					double[] array = (from x in value9.EnumerateArray()
						select (x.ValueKind != JsonValueKind.Number || !x.TryGetDouble(out var value10)) ? double.NaN : value10).ToArray();
					if (array.Length == 2 && array.All(double.IsFinite))
					{
						list2.Add(new ModEdit(text3, text4.ToLowerInvariant(), array));
					}
				}
			}
		}
		return new Edits(list, list2);
	}

	private static string Norm(string p)
	{
		return p.Replace('\\', '/').TrimStart('/').ToLowerInvariant();
	}

	private static Node ParseTree(string text)
	{
		string input = CommentRx.Replace(text, (Match m) => new string(' ', m.Length));
		Node node = new Node
		{
			Name = "#root"
		};
		Node node2 = node;
		foreach (Match item in TagRx.Matches(input))
		{
			string value = item.Groups["name"].Value;
			if (item.Groups["close"].Success)
			{
				Node node3 = node2;
				while (node3 != null && node3 != node)
				{
					if (node3.Name == value)
					{
						node2 = node3.Parent ?? node;
						break;
					}
					node3 = node3.Parent;
				}
				continue;
			}
			Node node4 = new Node
			{
				Name = value,
				Parent = node2,
				AttrStart = item.Groups["attrs"].Index,
				AttrLength = item.Groups["attrs"].Length
			};
			node2.Children.Add(node4);
			if (value == "Item")
			{
				Match match2 = NameText.Match(input, item.Index + item.Length);
				if (match2.Success)
				{
					node4.ItemName = match2.Groups["n"].Value.Trim();
				}
			}
			if (!item.Groups["self"].Success)
			{
				node2 = node4;
			}
		}
		return node;
	}

	private static IEnumerable<Node> Find(Node root, string[] segs)
	{
		IEnumerable<Node> enumerable = new Node[1] { root };
		for (int i = 0; i < segs.Length; i++)
		{
			string tag;
			string text = (tag = segs[i]);
			string item = null;
			int num = text.IndexOf('[');
			if (num > 0)
			{
				tag = text.Substring(0, num);
				string text2 = text;
				int num2 = num + 1;
				item = text2.Substring(num2, text2.Length - 1 - num2);
			}
			enumerable = enumerable.SelectMany((Node n) => n.Children.Where((Node c) => c.Name == tag && (item == null || string.Equals(c.ItemName, item, StringComparison.OrdinalIgnoreCase)))).ToList();
			if (i == 0 && !enumerable.Any())
			{
				enumerable = (from c in root.Children.SelectMany((Node r) => r.Children)
					where c.Name == tag && (item == null || string.Equals(c.ItemName, item, StringComparison.OrdinalIgnoreCase))
					select c).ToList();
			}
		}
		return enumerable;
	}

	internal static string FormatLike(string original, double v)
	{
		string text = original.Trim();
		if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			return "0x" + ((uint)Math.Clamp(Math.Round(v), 0.0, 4294967295.0)).ToString("X8", CultureInfo.InvariantCulture);
		}
		if (text.Equals("true", StringComparison.OrdinalIgnoreCase) || text.Equals("false", StringComparison.OrdinalIgnoreCase))
		{
			if (v == 0.0)
			{
				return "false";
			}
			return "true";
		}
		int num = text.IndexOf('.');
		if (num < 0 && !text.Contains('e') && !text.Contains('E'))
		{
			return Math.Round(v).ToString("0", CultureInfo.InvariantCulture);
		}
		int digits = Math.Clamp((num < 0) ? 6 : (text.Length - num - 1), 1, 6);
		double num2 = Math.Round(v, digits, MidpointRounding.AwayFromZero);
		if (num2 == 0.0)
		{
			num2 = 0.0;
		}
		return num2.ToString("F" + digits, CultureInfo.InvariantCulture);
	}

	internal static bool TryValue(string s, out double v)
	{
		s = s.Trim();
		if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			string text = s;
			bool result = uint.TryParse(text.Substring(2, text.Length - 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result2);
			v = result2;
			return result;
		}
		if (s.Equals("true", StringComparison.OrdinalIgnoreCase))
		{
			v = 1.0;
			return true;
		}
		if (s.Equals("false", StringComparison.OrdinalIgnoreCase))
		{
			v = 0.0;
			return true;
		}
		if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
		{
			return double.IsFinite(v);
		}
		return false;
	}

	public static Dictionary<string, double> Flatten(string text)
	{
		Dictionary<string, double> outD = new Dictionary<string, double>(StringComparer.Ordinal);
		foreach (Node child in ParseTree(text).Children)
		{
			Walk(child, "");
		}
		return outD;
		void Walk(Node n, string prefix)
		{
			foreach (Node child2 in n.Children)
			{
				if (!FlattenSkip.Contains(child2.Name))
				{
					string text2;
					if (child2.Name == "Item")
					{
						if (string.IsNullOrEmpty(child2.ItemName))
						{
							continue;
						}
						text2 = "Item[" + child2.ItemName + "]";
					}
					else
					{
						text2 = child2.Name;
					}
					string text3 = ((prefix.Length == 0) ? text2 : (prefix + "/" + text2));
					if (child2.AttrLength > 0)
					{
						foreach (Match item in AttrRx.Matches(text.Substring(child2.AttrStart, child2.AttrLength)))
						{
							string value = item.Groups["k"].Value;
							if ((!(value != "value") || !(value != "x") || !(value != "y") || !(value != "z") || !(value != "w")) && TryValue(item.Groups["v"].Value, out var v))
							{
								outD[(value == "value") ? text3 : (text3 + "." + value)] = v;
							}
						}
					}
					Walk(child2, text3);
				}
			}
		}
	}

	public static string ApplyFields(string text, IEnumerable<XmlEdit> edits, out int changed, List<string>? missing = null)
	{
		changed = 0;
		Node root = ParseTree(text);
		List<(int, int, string)> list = new List<(int, int, string)>();
		foreach (XmlEdit edit in edits)
		{
			string text2 = edit.Path;
			string b = "value";
			int num = text2.LastIndexOf('.');
			if (num > 0 && text2.Length - num == 2)
			{
				string text3 = text2;
				int num2 = num + 1;
				b = text3.Substring(num2, text3.Length - num2);
				text2 = text2.Substring(0, num);
			}
			List<Node> list2 = Find(root, text2.Split('/')).ToList();
			bool flag = false;
			foreach (Node item in list2)
			{
				string input = text.Substring(item.AttrStart, item.AttrLength);
				foreach (Match item2 in AttrRx.Matches(input))
				{
					if (string.Equals(item2.Groups["k"].Value, b, StringComparison.Ordinal))
					{
						string value = item2.Groups["v"].Value;
						string text4 = FormatLike(value, edit.Value);
						flag = true;
						if (!(text4 == value))
						{
							list.Add((item.AttrStart + item2.Groups["v"].Index, value.Length, text4));
						}
						break;
					}
				}
			}
			if (!flag)
			{
				missing?.Add(edit.Path);
			}
		}
		if (list.Count == 0)
		{
			return text;
		}
		StringBuilder stringBuilder = new StringBuilder(text);
		foreach (var item3 in list.OrderByDescending(((int Start, int Length, string Value) r) => r.Start).GroupBy(((int Start, int Length, string Value) r) => r.Start).Select((IGrouping<int, (int Start, int Length, string Value)> g) => g.Last()))
		{
			stringBuilder.Remove(item3.Start, item3.Length).Insert(item3.Start, item3.Value);
			changed++;
		}
		return stringBuilder.ToString();
	}

	private static string ModNum(double v)
	{
		double num = Math.Round(v, 4);
		if (num == 0.0)
		{
			num = 0.0;
		}
		return num.ToString("0.000###", CultureInfo.InvariantCulture);
	}

	public static string ApplyMods(string text, IReadOnlyList<ModEdit> edits, out int changed, ISet<string>? done = null)
	{
		changed = 0;
		if (edits.Count == 0)
		{
			return text;
		}
		Dictionary<string, Dictionary<string, ModEdit>> dictionary = edits.GroupBy((ModEdit e) => e.Modifier, StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, ModEdit> g) => g.Key, (IGrouping<string, ModEdit> g) => g.GroupBy((ModEdit e) => e.Var, StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, ModEdit> x) => x.Key, (IGrouping<string, ModEdit> x) => x.Last(), StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
		List<string> list = text.Split('\n').ToList();
		for (int num = 0; num < list.Count; num++)
		{
			Match match = ModOpen.Match(list[num]);
			if (!match.Success || !dictionary.TryGetValue(match.Groups["name"].Value, out var value))
			{
				continue;
			}
			done?.Add(match.Groups["name"].Value);
			int index = num;
			Dictionary<string, ModEdit> dictionary2 = new Dictionary<string, ModEdit>(value, StringComparer.OrdinalIgnoreCase);
			string indent = "    ";
			bool cr = list[num].EndsWith("\r");
			int num2;
			for (num2 = num + 1; num2 < list.Count; num2++)
			{
				string text2 = list[num2];
				if (text2.Contains("</modifier>", StringComparison.OrdinalIgnoreCase))
				{
					break;
				}
				string input = text2.TrimEnd('\r');
				Match match2 = ModLine.Match(input);
				if (!match2.Success)
				{
					continue;
				}
				indent = match2.Groups["ind"].Value;
				if (dictionary2.Remove(match2.Groups["var"].Value, out var value2))
				{
					string text3 = $"{indent}<{match2.Groups["var"].Value}>{ModNum(value2.Keys[0])} {ModNum(value2.Keys[1])}</{match2.Groups["var"].Value}>" + (text2.EndsWith("\r") ? "\r" : "");
					if (text3 != text2)
					{
						list[num2] = text3;
						changed++;
					}
				}
			}
			if (num2 >= list.Count)
			{
				break;
			}
			if (dictionary2.Count > 0)
			{
				List<string> list2 = dictionary2.Values.Select((ModEdit e) => $"{indent}<{e.Var}>{ModNum(e.Keys[0])} {ModNum(e.Keys[1])}</{e.Var}>" + (cr ? "\r" : "")).ToList();
				list.InsertRange(num2, list2);
				Match match3 = NumMods.Match(list[index]);
				if (match3.Success)
				{
					int num3 = int.Parse(match3.Groups["n"].Value, CultureInfo.InvariantCulture) + list2.Count;
					string text4 = list[index].Substring(0, match3.Groups["n"].Index);
					string text5 = num3.ToString(CultureInfo.InvariantCulture);
					string text6 = list[index];
					int num4 = match3.Groups["n"].Index + match3.Groups["n"].Length;
					list[index] = text4 + text5 + text6.Substring(num4, text6.Length - num4);
				}
				changed += list2.Count;
				num2 += list2.Count;
			}
			num = num2;
		}
		return string.Join("\n", list);
	}

	public static List<string> ApplyToPatch(string patchDir, Edits edits, Func<string, byte[]?>? vanilla)
	{
		List<string> notes = new List<string>();
		if (!edits.Any)
		{
			return notes;
		}
		JsonSerializerOptions jsonSerializerOptions = new JsonSerializerOptions
		{
			PropertyNameCaseInsensitive = true,
			WriteIndented = true
		};
		jsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
		string path = Path.Combine(patchDir, "manifest.json");
		DiffManifest manifest = JsonSerializer.Deserialize<DiffManifest>(File.ReadAllText(path), jsonSerializerOptions) ?? throw new InvalidOperationException("manifest.json");
		string patchFiles = Path.Combine(patchDir, "patch_files");
		foreach (IGrouping<string, XmlEdit> g in from e in edits.Xml
			group e by e.File)
		{
			List<string> missing = new List<string>();
			int n = 0;
			Edit(g.Key, (string t) => (Text: ApplyFields(t, g, out n, missing), Changed: n));
			notes.Add($"{g.Key}: полей {n}" + ((missing.Count > 0) ? (", нет в файле: " + string.Join(", ", missing.Take(5))) : ""));
		}
		if (edits.Mods.Count > 0)
		{
			List<string> list = (from a in manifest.Actions
				where a.Type != ActionType.Delete
				select Norm(a.TargetPath) into p
				where ModsFile.IsMatch(p)
				select p).Concat(from i in Enumerable.Range(1, 4)
				select $"common/data/timecycle/timecycle_mods_{i}.xml").Distinct().ToList();
			HashSet<string> found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			int num = 0;
			foreach (string item in list)
			{
				int n2 = 0;
				Edit(item, (string t) => (Text: ApplyMods(t, edits.Mods, out n2, found), Changed: n2));
				num += n2;
			}
			List<string> list2 = (from m in edits.Mods.Select((ModEdit e) => e.Modifier).Distinct(StringComparer.OrdinalIgnoreCase)
				where !found.Contains(m)
				select m).ToList();
			notes.Add($"модификаторы: строк {num}" + ((list2.Count > 0) ? (", не найдены: " + string.Join(", ", list2.Take(5))) : ""));
		}
		manifest.TotalPatchSize = manifest.Actions.Where((PatchAction a) => a.Type != ActionType.Delete).Sum((PatchAction a) => a.Size);
		File.WriteAllText(path, JsonSerializer.Serialize(manifest, jsonSerializerOptions));
		return notes;
		bool Edit(string rel, Func<string, (string Text, int Changed)> apply)
		{
			string path2 = FileOf(rel);
			bool flag = false;
			if (!File.Exists(path2))
			{
				byte[] array = vanilla?.Invoke(rel);
				if (array == null)
				{
					notes.Add(rel + ": нет файла");
					return false;
				}
				Directory.CreateDirectory(Path.GetDirectoryName(path2));
				File.WriteAllBytes(path2, array);
				flag = true;
			}
			string arg = TimecycleModsMerger.ReadAllTextPreserving(path2, out var hadBom);
			(string, int) tuple = apply(arg);
			var (text, _) = tuple;
			if (tuple.Item2 == 0)
			{
				if (flag)
				{
					try
					{
						File.Delete(path2);
					}
					catch
					{
					}
				}
				return false;
			}
			TimecycleModsMerger.WriteAllTextPreserving(path2, text, hadBom);
			byte[] array2 = File.ReadAllBytes(path2);
			PatchAction patchAction = manifest.Actions.FirstOrDefault((PatchAction a) => Norm(a.TargetPath) == rel);
			if (patchAction != null)
			{
				manifest.Actions.Remove(patchAction);
			}
			List<PatchAction> actions = manifest.Actions;
			PatchAction patchAction2 = new PatchAction();
			PatchAction patchAction3 = patchAction2;
			PatchAction patchAction4 = default;
			bool flag2;
			if (patchAction != null)
			{
				ActionType type = patchAction.Type;
				if ((uint)type <= 1u)
				{
					patchAction4 = patchAction;
					flag2 = true;
					goto IL_0121;
				}
			}
			flag2 = false;
			goto IL_0121;
			IL_0121:
			patchAction3.Type = (flag2 ? patchAction4.Type : ActionType.Import);
			patchAction2.TargetPath = rel;
			patchAction2.SourcePath = "patch_files/" + RpfDiffEngine.DiskSafePath(rel);
			patchAction2.Size = array2.LongLength;
			patchAction2.Sha256 = Convert.ToHexString(SHA256.HashData(array2)).ToLowerInvariant();
			patchAction2.IsWholeReplaceNestedRpf = false;
			actions.Add(patchAction2);
			return true;
		}
		string FileOf(string rel)
		{
			return Path.Combine(patchFiles, RpfDiffEngine.DiskSafePath(rel).Replace('/', '\\'));
		}
	}
}
