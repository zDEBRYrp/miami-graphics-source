using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.Sky;

public static class SkyPackBuilder
{
	public sealed class Result
	{
		public byte[] PackJson = Array.Empty<byte>();

		public string Hash = "";

		public Dictionary<string, byte[]> Textures = new Dictionary<string, byte[]>();

		public List<string> Notes = new List<string>();
	}

	public static readonly IReadOnlyDictionary<string, string> VanillaTex = new Dictionary<string, string>
	{
		["noise"] = "d93b0acde51997be6524.png",
		["detail"] = "68644cd56dab88826afd.png",
		["stars"] = "740e905d239b40eb5a81.png",
		["dither"] = "b0217fa20cc35aceb5cc.png",
		["moon"] = "0f885fcb5a36f4670699.png"
	};

	private static readonly (string Key, string Name)[] TexNames = new (string, string)[5]
	{
		("noise", "baseperlinnoise3channel"),
		("detail", "noise16_p"),
		("stars", "starfield"),
		("dither", "dither"),
		("moon", "moon-new")
	};

	private static readonly string[] CoreWeathers = new string[10] { "w_clear", "w_extrasunny", "w_clouds", "w_overcast", "w_clearing", "w_neutral", "w_smog", "w_foggy", "w_rain", "w_thunder" };

	private static readonly Regex TcKeep = new Regex("^(sky_|fog_|far_clip$|postfx_|light_dir_col|light_dir_mult$|light_natural_amb_up)", RegexOptions.Compiled);

	private static readonly Regex VsKeep = new Regex("^(Exposure\\.curve\\.|Tonemapping\\.(bright|dark)\\.filmic\\.|cloud\\.speed\\.|cloudgen\\.(edge|overlay)\\.detail\\.scale$)", RegexOptions.Compiled);

	private static readonly Regex RegionRx = new Regex("<region name=\"([^\"]+)\"", RegexOptions.Compiled);

	private static readonly Regex ParamRx = new Regex("^\\s*<([a-z0-9_]+)>([^<]*)</\\1>", RegexOptions.Compiled);

	private static readonly Lazy<Dictionary<string, double>> Defaults = new Lazy<Dictionary<string, double>>(() =>
	{
		Assembly executingAssembly = Assembly.GetExecutingAssembly();
		string name = executingAssembly.GetManifestResourceNames().First((string n) => n.EndsWith("tc_defaults.json", StringComparison.OrdinalIgnoreCase));
		using Stream utf8Json = executingAssembly.GetManifestResourceStream(name);
		return JsonSerializer.Deserialize<Dictionary<string, double>>(utf8Json) ?? new Dictionary<string, double>();
	});

	public static Result? Build(string workDir, Func<string, byte[]?> vanilla)
	{
		string compDir = Path.Combine(workDir, "components", "timecycle");
		if (!Directory.Exists(compDir))
		{
			return null;
		}
		Result result = new Result();
		List<(string Rel, string Full)> files = (from f in Directory.EnumerateFiles(compDir, "*", SearchOption.AllDirectories)
			select (Rel: Path.GetRelativePath(compDir, f).Replace('\\', '/'), Full: f)).ToList();
		byte[] array = Comp("common/data/timecycle/w_extrasunny.xml");
		if (array == null)
		{
			array = vanilla("common/data/timecycle/w_extrasunny.xml");
			result.Notes.Add("tc: vanilla");
		}
		SortedDictionary<string, object> value = ((array == null) ? new SortedDictionary<string, object>(StringComparer.Ordinal) : TcParams(Encoding.UTF8.GetString(array), result.Notes));
		byte[] array2 = Comp("common/data/visualsettings.dat") ?? vanilla("common/data/visualsettings.dat");
		SortedDictionary<string, object> value2 = ((array2 == null) ? new SortedDictionary<string, object>(StringComparer.Ordinal) : VsParams(Encoding.UTF8.GetString(array2)));
		List<(string Target, string? Source)> actions = ReadActions(workDir);
		byte[] array3 = Comp("x64/textures/skydome.ytd");
		if (array3 == null)
		{
			array3 = FromPatch("x64/textures/skydome.ytd");
			result.Notes.Add((array3 == null) ? "sky: vanilla" : "sky: patch");
		}
		SortedDictionary<string, object> sortedDictionary = new SortedDictionary<string, object>(StringComparer.Ordinal);
		foreach (KeyValuePair<string, string> item2 in VanillaTex)
		{
			sortedDictionary[item2.Key] = item2.Value;
		}
		if (array3 != null)
		{
			YtdTextures(array3, sortedDictionary, result);
		}
		byte[] array4 = Comp("common/data/clouds.xml");
		byte[] array5 = Comp("common/data/cloudkeyframes.xml");
		Dictionary<string, string> weatherXmlByName = files.Where(((string Rel, string Full) x) => Regex.IsMatch(x.Rel, "common/data/timecycle/w_[^/]*\\.xml$", RegexOptions.IgnoreCase)).ToDictionary(((string Rel, string Full) x) => Path.GetFileNameWithoutExtension(x.Rel).ToLowerInvariant(), ((string Rel, string Full) x) => File.ReadAllText(x.Full, Encoding.UTF8));
		object value3 = null;
		if (array4 == null && CloudHatPolicy.WeatherWantsNoClouds(weatherXmlByName))
		{
			result.Notes.Add("hats: облака обнулены, своего clouds.xml нет - лаунчер кладёт clouds.xml без слоёв");
		}
		else
		{
			byte[] array6 = FromPatch("common/data/levels/gta5/weather.xml") ?? vanilla("common/data/levels/gta5/weather.xml");
			if (array4 == null)
			{
				array4 = vanilla("common/data/clouds.xml");
			}
			if (array5 == null)
			{
				array5 = vanilla("common/data/cloudkeyframes.xml");
			}
			if (array4 == null || array5 == null || array6 == null)
			{
				result.Notes.Add("hats: нет ванильных файлов игры");
			}
			else
			{
				value3 = HatsData(array4, array5, array6, out string why);
				if (why != null)
				{
					result.Notes.Add("hats: " + why);
				}
			}
		}
		SortedDictionary<string, object> v = new SortedDictionary<string, object>(StringComparer.Ordinal)
		{
			["hats"] = value3,
			["tc"] = value,
			["tex"] = sortedDictionary,
			["v"] = 1,
			["vs"] = value2
		};
		StringBuilder stringBuilder = new StringBuilder();
		Canon(stringBuilder, v);
		result.PackJson = Encoding.UTF8.GetBytes(stringBuilder.ToString());
		result.Hash = Convert.ToHexString(SHA1.HashData(result.PackJson)).ToLowerInvariant().Substring(0, 16);
		return result;
		byte[]? Comp(string suffix)
		{
			string item = files.FirstOrDefault(((string Rel, string Full) x) => x.Rel.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)).Full;
			if (item == null)
			{
				return null;
			}
			return File.ReadAllBytes(item);
		}
		byte[]? FromPatch(string targetSuffix)
		{
			(string, string) tuple = actions.FirstOrDefault(((string Target, string Source) x) => x.Target.EndsWith(targetSuffix, StringComparison.OrdinalIgnoreCase));
			if (tuple.Item2 == null)
			{
				return null;
			}
			string path = Path.Combine(workDir, tuple.Item2.Replace('/', Path.DirectorySeparatorChar));
			if (!File.Exists(path))
			{
				return null;
			}
			return File.ReadAllBytes(path);
		}
	}

	private static SortedDictionary<string, object> TcParams(string xml, List<string> notes)
	{
		Dictionary<string, Dictionary<string, double[]>> dictionary = new Dictionary<string, Dictionary<string, double[]>>();
		Dictionary<string, double[]> value = null;
		string[] array = xml.Split('\n');
		foreach (string input in array)
		{
			Match match = RegionRx.Match(input);
			if (match.Success)
			{
				string key = match.Groups[1].Value.ToUpperInvariant();
				if (!dictionary.TryGetValue(key, out value))
				{
					value = (dictionary[key] = new Dictionary<string, double[]>());
				}
				continue;
			}
			Match match2 = ParamRx.Match(input);
			if (!match2.Success || value == null)
			{
				continue;
			}
			string[] array2 = match2.Groups[2].Value.Replace('>', ' ').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
			if (array2.Length == 13 && TcKeep.IsMatch(match2.Groups[1].Value))
			{
				double[] array3 = new double[13];
				bool flag = true;
				for (int j = 0; (j < 13) & flag; j++)
				{
					flag = double.TryParse(array2[j], NumberStyles.Float, CultureInfo.InvariantCulture, out array3[j]);
				}
				if (flag)
				{
					value[match2.Groups[1].Value] = array3.Select(PyRound5).ToArray();
				}
			}
		}
		Dictionary<string, double[]> dictionary3;
		if (dictionary.TryGetValue("URBAN", out var value2) && value2.Count > 0)
		{
			dictionary3 = value2;
		}
		else
		{
			dictionary3 = ((dictionary.TryGetValue("GLOBAL", out var value3) && value3.Count > 0) ? value3 : new Dictionary<string, double[]>());
		}
		notes.Add("region: " + ((dictionary3 == value2) ? "URBAN" : "GLOBAL"));
		foreach (var (text2, x) in Defaults.Value)
		{
			if (!dictionary3.ContainsKey(text2) && TcKeep.IsMatch(text2))
			{
				dictionary3[text2] = Enumerable.Repeat(PyRound5(x), 13).ToArray();
			}
		}
		SortedDictionary<string, object> sortedDictionary = new SortedDictionary<string, object>(StringComparer.Ordinal);
		foreach (KeyValuePair<string, double[]> item in dictionary3)
		{
			sortedDictionary[item.Key] = item.Value;
		}
		return sortedDictionary;
	}

	private static SortedDictionary<string, object> VsParams(string text)
	{
		SortedDictionary<string, object> sortedDictionary = new SortedDictionary<string, object>(StringComparer.Ordinal);
		string[] array = text.Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text2 = array[i].Split('#')[0];
			int num = text2.IndexOf("//", StringComparison.Ordinal);
			if (num >= 0)
			{
				text2 = text2.Substring(0, num);
			}
			text2 = text2.Trim();
			Match match = Regex.Match(text2, "^([A-Za-z0-9_.]+)\\s+(-?[0-9.]+)");
			if (match.Success && VsKeep.IsMatch(match.Groups[1].Value) && double.TryParse(match.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
			{
				sortedDictionary[match.Groups[1].Value] = result;
			}
		}
		return sortedDictionary;
	}

	internal static XElement Xml(byte[] b)
	{
		return XElement.Parse(Regex.Replace(Regex.Replace(Encoding.UTF8.GetString(b).TrimStart('\ufeff'), "<\\?xml[^>]*\\?>", ""), "<!--.*?-->", "", RegexOptions.Singleline));
	}

	private static double Attr(XElement? e, string a)
	{
		XAttribute xAttribute = e?.Attribute(a);
		if (xAttribute == null || !double.TryParse(xAttribute.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return 0.0;
		}
		return result;
	}

	private static double[] V3(XElement? e)
	{
		return new double[3]
		{
			Attr(e, "x"),
			Attr(e, "y"),
			Attr(e, "z")
		};
	}

	private static object? HatsData(byte[] cloudsB, byte[] keysB, byte[] weatherB, out string? why)
	{
		why = null;
		string text = null;
		try
		{
			foreach (XElement item in Xml(weatherB).Descendants("Item"))
			{
				XElement xElement = item.Element("Name");
				if (xElement != null && xElement.Value.Trim().Equals("extrasunny", StringComparison.OrdinalIgnoreCase))
				{
					XElement xElement2 = item.Element("CloudSettingsName");
					if (xElement2 != null)
					{
						text = xElement2.Value;
					}
				}
			}
		}
		catch (Exception ex)
		{
			why = "weather.xml битый: " + ex.Message;
			return null;
		}
		if (string.IsNullOrEmpty(text))
		{
			why = "нет CloudSettingsName у EXTRASUNNY";
			return null;
		}
		XElement xElement3;
		try
		{
			xElement3 = Xml(keysB);
		}
		catch (Exception ex2)
		{
			why = "cloudkeyframes.xml битый: " + ex2.Message;
			return null;
		}
		XElement xElement4;
		try
		{
			xElement4 = Xml(cloudsB);
		}
		catch (Exception ex3)
		{
			why = "clouds.xml битый: " + ex3.Message;
			return null;
		}
		XElement xElement5 = xElement3.Element("SettingsMap");
		XElement xElement6 = xElement4.Element("mCloudHatFrags");
		if (xElement5 == null || xElement6 == null)
		{
			why = "в cloudkeyframes.xml/clouds.xml нет SettingsMap/mCloudHatFrags";
			return null;
		}
		XElement xElement7 = null;
		foreach (XElement item2 in xElement5.Elements("Item"))
		{
			if (item2.Element("Name")?.Value == text)
			{
				xElement7 = item2.Element("Settings");
			}
		}
		if (xElement7 == null)
		{
			why = "нет набора " + text;
			return null;
		}
		SortedDictionary<string, object> value = KeysOf(xElement7);
		string text2 = xElement7.Element("CloudList")?.Element("mBits")?.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "0";
		string s;
		if (!text2.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			s = text2;
		}
		else
		{
			string text3 = text2;
			s = text3.Substring(2, text3.Length - 2);
		}
		long num = long.Parse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
		List<object> list = new List<object>();
		int num2 = 0;
		foreach (XElement item3 in xElement6.Elements("Item"))
		{
			int num3 = num2++;
			if (((num >> num3) & 1) != 0L)
			{
				object obj = FragOf(item3, num3);
				if (obj != null)
				{
					list.Add(obj);
				}
			}
		}
		if (list.Count == 0)
		{
			why = "у набора " + text + " нет фрагментов со слоями";
			return null;
		}
		SortedDictionary<string, object> sortedDictionary = new SortedDictionary<string, object>(StringComparer.Ordinal);
		XElement xElement8 = xElement4.Element("mCamPositionScaler");
		sortedDictionary["camScaler"] = ((xElement8 != null) ? V3(xElement8) : new double[3] { 1.0, 1.0, 1.0 });
		sortedDictionary["frags"] = list;
		sortedDictionary["keys"] = value;
		sortedDictionary["set"] = text;
		return sortedDictionary;
	}

	private static SortedDictionary<string, object> KeysOf(XElement settings)
	{
		SortedDictionary<string, object> sortedDictionary = new SortedDictionary<string, object>(StringComparer.Ordinal);
		foreach (XElement item in settings.Elements())
		{
			XElement xElement = item.Element("keyData")?.Element("keyEntryData");
			if (xElement != null)
			{
				double[] array = (from x in xElement.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
					select double.Parse(x, NumberStyles.Float, CultureInfo.InvariantCulture)).ToArray();
				List<double[]> list = new List<double[]>();
				for (int num = 0; num + 4 < array.Length; num += 5)
				{
					list.Add(array.Skip(num).Take(5).Select(PyRound5)
						.ToArray());
				}
				sortedDictionary[item.Name.LocalName] = list;
			}
		}
		return sortedDictionary;
	}

	private static object? FragOf(XElement fr, int i)
	{
		if (fr.Element("mEnabled")?.Attribute("value")?.Value == "false")
		{
			return null;
		}
		double[] array = (from x in (fr.Element("mUVVelocity")?.Value ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
			select double.Parse(x, NumberStyles.Float, CultureInfo.InvariantCulture)).ToArray();
		XElement xElement = fr.Element("mAnimMode");
		List<object> value = ((xElement != null) ? ((IEnumerable<string>)xElement.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Select((Func<string, object>)((string x) => long.Parse(x, CultureInfo.InvariantCulture))).ToList() : new List<object> { 0L, 0L, 0L });
		List<object> list = new List<object>();
		foreach (XElement item in fr.Element("mLayers")?.Elements("Item") ?? Enumerable.Empty<XElement>())
		{
			string text = item.Element("mFilename")?.Value;
			if (text != null && !(text == "-"))
			{
				list.Add(new SortedDictionary<string, object>(StringComparer.Ordinal)
				{
					["camAdj"] = Attr(item.Element("mCamPositionScalerAdjust"), "value"),
					["file"] = text.ToLowerInvariant(),
					["rotScale"] = Attr(item.Element("mRotationScale"), "value"),
					["trig"] = Attr(item.Element("mHeightTigger"), "value")
				});
			}
		}
		if (list.Count == 0)
		{
			return null;
		}
		List<double[]> list2 = new List<double[]>();
		for (int num = 0; num < array.Length; num += 2)
		{
			list2.Add(array.Skip(num).Take(2).ToArray());
		}
		SortedDictionary<string, object> sortedDictionary = new SortedDictionary<string, object>(StringComparer.Ordinal);
		XElement xElement2 = fr.Element("mAngularVelocity");
		sortedDictionary["angVel"] = ((xElement2 != null) ? V3(xElement2) : new double[3]);
		XElement xElement3 = fr.Element("mAnimBlendWeights");
		sortedDictionary["animBlend"] = ((xElement3 != null) ? V3(xElement3) : new double[3] { 1.0, 0.0, 0.0 });
		sortedDictionary["animMode"] = value;
		sortedDictionary["i"] = (long)i;
		sortedDictionary["layers"] = list;
		sortedDictionary["name"] = fr.Element("mName")?.Value;
		sortedDictionary["pos"] = V3(fr.Element("mPosition"));
		sortedDictionary["rot"] = V3(fr.Element("mRotation"));
		sortedDictionary["scale"] = V3(fr.Element("mScale"));
		sortedDictionary["uvVel"] = list2;
		return sortedDictionary;
	}

	public static string HatCatalogJson(byte[] cloudsB, byte[] keysB)
	{
		XElement xElement = Xml(cloudsB);
		List<object> list = new List<object>();
		int num = 0;
		foreach (XElement item in xElement.Element("mCloudHatFrags")?.Elements("Item") ?? Enumerable.Empty<XElement>())
		{
			object obj = FragOf(item, num++);
			if (obj != null)
			{
				list.Add(obj);
			}
		}
		object value = new SortedDictionary<string, object>(StringComparer.Ordinal);
		try
		{
			foreach (XElement item2 in Xml(keysB).Element("SettingsMap")?.Elements("Item") ?? Enumerable.Empty<XElement>())
			{
				if (string.Equals(item2.Element("Name")?.Value, "LIGHTclouds", StringComparison.OrdinalIgnoreCase))
				{
					XElement xElement2 = item2.Element("Settings");
					if (xElement2 != null)
					{
						value = KeysOf(xElement2);
					}
				}
			}
		}
		catch
		{
		}
		SortedDictionary<string, object> sortedDictionary = new SortedDictionary<string, object>(StringComparer.Ordinal);
		XElement xElement3 = xElement.Element("mCamPositionScaler");
		sortedDictionary["camScaler"] = ((xElement3 != null) ? V3(xElement3) : new double[3] { 1.0, 1.0, 1.0 });
		sortedDictionary["frags"] = list;
		sortedDictionary["keys"] = value;
		SortedDictionary<string, object> v = sortedDictionary;
		StringBuilder stringBuilder = new StringBuilder();
		Canon(stringBuilder, v);
		return stringBuilder.ToString();
	}

	private static List<(string Target, string? Source)> ReadActions(string workDir)
	{
		List<(string, string)> list = new List<(string, string)>();
		string path = Path.Combine(workDir, "manifest.json");
		if (!File.Exists(path))
		{
			return list;
		}
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllBytes(path));
			if (!jsonDocument.RootElement.TryGetProperty("Actions", out var value))
			{
				return list;
			}
			foreach (JsonElement item in value.EnumerateArray())
			{
				string text = (item.TryGetProperty("Type", out var value2) ? value2.GetString() : null);
				if ((text == "Replace" || text == "Import") ? true : false)
				{
					string text2 = (item.TryGetProperty("TargetPath", out var value3) ? value3.GetString() : null);
					string text3 = (item.TryGetProperty("SourcePath", out var value4) ? value4.GetString() : null);
					if (text2 != null)
					{
						list.Add((text2.Replace('\\', '/'), text3?.Replace('\\', '/')));
					}
				}
			}
		}
		catch
		{
		}
		return list;
	}

	private static void YtdTextures(byte[] ytd, SortedDictionary<string, object> tex, Result res)
	{
		try
		{
			byte[] data = ytd;
			RpfResourceFileEntry entry = RpfFile.CreateResourceFileEntry(ref data, 0u);
			data = ResourceBuilder.Decompress(data);
			YtdFile ytdFile = new YtdFile();
			ytdFile.Load(data, entry);
			Dictionary<string, Texture> dictionary = (from t in ytdFile.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>()
				group t by (t.Name ?? "").ToLowerInvariant()).ToDictionary((IGrouping<string, Texture> g) => g.Key, (IGrouping<string, Texture> g) => g.First());
			(string, string)[] texNames = TexNames;
			for (int num = 0; num < texNames.Length; num++)
			{
				var (key, text) = texNames[num];
				if (dictionary.TryGetValue(text, out var value))
				{
					byte[] array = YdrToGltfConverter.DecodeTexturePng(value);
					if (array == null)
					{
						res.Notes.Add("tex " + text + ": не декодировалась - ванильная");
						continue;
					}
					string key2 = (string)(tex[key] = Convert.ToHexString(SHA1.HashData(array)).ToLowerInvariant().Substring(0, 20) + ".png");
					res.Textures[key2] = array;
				}
			}
		}
		catch (Exception ex)
		{
			res.Notes.Add("skydome.ytd не читается: " + ex.Message + " - текстуры ванильные");
		}
	}

	internal static double PyRound5(double x)
	{
		if (double.IsNaN(x) || double.IsInfinity(x))
		{
			return x;
		}
		long num = BitConverter.DoubleToInt64Bits(x);
		bool flag = num < 0;
		int num2 = (int)((num >> 52) & 0x7FF);
		long num3 = num & 0xFFFFFFFFFFFFFL;
		if (num2 == 0)
		{
			num2 = 1;
		}
		else
		{
			num3 |= 0x10000000000000L;
		}
		num2 -= 1075;
		BigInteger dividend = new BigInteger(num3) * 100000;
		BigInteger one = BigInteger.One;
		if (num2 >= 0)
		{
			dividend <<= num2;
		}
		else
		{
			one <<= -num2;
		}
		BigInteger bigInteger = BigInteger.DivRem(dividend, one, out var remainder);
		BigInteger bigInteger2 = remainder * 2;
		if (bigInteger2 > one || (bigInteger2 == one && !bigInteger.IsEven))
		{
			bigInteger += (BigInteger)1;
		}
		double num4 = double.Parse(bigInteger.ToString(CultureInfo.InvariantCulture) + "e-5", NumberStyles.Float, CultureInfo.InvariantCulture);
		if (!flag)
		{
			return num4;
		}
		return 0.0 - num4;
	}

	private static string PyFloat(double d)
	{
		string text = d.ToString("R", CultureInfo.InvariantCulture).Replace("E", "e");
		if (text.Contains('e'))
		{
			int num = text.IndexOf('e');
			string text2 = text.Substring(0, num);
			string text3 = text;
			int num2 = num + 1;
			string text4 = text3.Substring(num2, text3.Length - num2);
			string text5 = (text4.StartsWith('-') ? "-" : "+");
			text4 = text4.TrimStart('+', '-').PadLeft(2, '0');
			return text2 + "e" + text5 + text4;
		}
		if (!text.Contains('.') && !text.Contains("Infinity") && !text.Contains("NaN"))
		{
			return text + ".0";
		}
		return text;
	}

	private static void Str(StringBuilder sb, string s)
	{
		sb.Append('"');
		foreach (char c in s)
		{
			switch (c)
			{
			case '"':
				sb.Append("\\\"");
				continue;
			case '\\':
				sb.Append("\\\\");
				continue;
			case '\n':
				sb.Append("\\n");
				continue;
			case '\r':
				sb.Append("\\r");
				continue;
			case '\t':
				sb.Append("\\t");
				continue;
			case '\b':
				sb.Append("\\b");
				continue;
			case '\f':
				sb.Append("\\f");
				continue;
			}
			if (c < ' ' || c > '~')
			{
				StringBuilder stringBuilder = sb.Append("\\u");
				int num = c;
				stringBuilder.Append(num.ToString("x4"));
			}
			else
			{
				sb.Append(c);
			}
		}
		sb.Append('"');
	}

	private static void Canon(StringBuilder sb, object? v)
	{
		if (v != null)
		{
			if (!(v is string s))
			{
				if (!(v is bool flag))
				{
					if (!(v is int num))
					{
						if (!(v is long num2))
						{
							if (!(v is double d))
							{
								if (!(v is IDictionary dictionary))
								{
									if (v is IEnumerable enumerable)
									{
										sb.Append('[');
										bool flag2 = true;
										foreach (object item in enumerable)
										{
											if (!flag2)
											{
												sb.Append(',');
											}
											flag2 = false;
											Canon(sb, item);
										}
										sb.Append(']');
										return;
									}
									throw new InvalidOperationException("Canon: " + v.GetType());
								}
								sb.Append('{');
								bool flag3 = true;
								foreach (string item2 in dictionary.Keys.Cast<string>().OrderBy((string x) => x, StringComparer.Ordinal))
								{
									if (!flag3)
									{
										sb.Append(',');
									}
									flag3 = false;
									Str(sb, item2);
									sb.Append(':');
									Canon(sb, dictionary[item2]);
								}
								sb.Append('}');
							}
							else
							{
								sb.Append(PyFloat(d));
							}
						}
						else
						{
							sb.Append(num2.ToString(CultureInfo.InvariantCulture));
						}
					}
					else
					{
						sb.Append(num.ToString(CultureInfo.InvariantCulture));
					}
				}
				else
				{
					sb.Append(flag ? "true" : "false");
				}
			}
			else
			{
				Str(sb, s);
			}
		}
		else
		{
			sb.Append("null");
		}
	}
}
