using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MiamiGraphics.Core.Services.Vegetation.Contract;

public static class VegetationProject
{
	public const int Schema = 1;

	public const int NameLimit = 60;

	public const string CodePrefix = "MGV1:";

	public const int SignatureVersion = 2;

	public const string AllGrassKey = "all";

	public static readonly IReadOnlyList<string> LookModes = new string[5] { "solid", "gradient", "rainbow", "shimmer", "line" };

	public static readonly IReadOnlyList<string> Directions = new string[3] { "along", "across", "height" };

	public static readonly IReadOnlyList<string> BushModes = new string[3] { "foliage", "own", "game" };

	public static readonly IReadOnlyList<string> GrassModes = new string[3] { "game", "green", "own" };

	public static readonly IReadOnlyList<string> GrassScopes = new string[2] { "all", "areas" };

	public static readonly IReadOnlyList<string> FlowerModes = new string[3] { "game", "add", "none" };

	public static readonly VegLook DefaultFoliageLook = new VegLook("solid", "#d9741e", "#f2c94c", "along", 2.0, 0);

	public static readonly VegLook DefaultBushLook = new VegLook("solid", "#8e44ad", "#f2c94c", "along", 2.0, 0);

	public static readonly VegLook DefaultGrassLook = new VegLook("solid", "#c0392b", "#f2c94c", "along", 10.0, 0);

	public static readonly VegGrassLook DefaultGrassAll = new VegGrassLook("game", DefaultGrassLook, 100, 100, 100);

	public static readonly IReadOnlyList<string> DefaultFlowerKinds = new string[4] { "poppy", "lupin", "dandelion", "meadow" };

	public const int DefaultFlowerShare = 35;

	private static readonly JsonDocumentOptions ParseOptions = new JsonDocumentOptions
	{
		MaxDepth = 4096
	};

	private const string B64 = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";

	public static VegProject Default => Normalize((string?)null);

	public static VegProject Normalize(string? json)
	{
		if (string.IsNullOrEmpty(json))
		{
			return NormalizeObject(null);
		}
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(VegMath.WellFormed(json), ParseOptions);
			return Normalize(jsonDocument.RootElement);
		}
		catch (Exception ex) when ((ex is JsonException || ex is ArgumentException || ex is InvalidOperationException) ? true : false)
		{
			return NormalizeObject(null);
		}
	}

	public static VegProject Normalize(JsonElement element)
	{
		return NormalizeObject((element.ValueKind == JsonValueKind.Object) ? new JsonElement?(element) : ((JsonElement?)null));
	}

	public static VegProject Normalize(VegProject project)
	{
		return Normalize(Serialize(project));
	}

	private static VegProject NormalizeObject(JsonElement? source)
	{
		JsonElement? obj = Obj(Prop(source, "foliage"));
		JsonElement? obj2 = Obj(Prop(source, "bushes"));
		JsonElement? obj3 = Obj(Prop(source, "grass"));
		JsonElement? obj4 = Obj(Prop(source, "flowers"));
		JsonElement? obj5 = Obj(Prop(obj, "species"));
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (string paintableSpecy in VegetationWorld.PaintableSpecies)
		{
			string text = Str(Prop(obj5, paintableSpecy));
			string text2 = ((text == null) ? null : VegetationColour.NormalizeHex(text));
			if (text2 != null)
			{
				dictionary[paintableSpecy] = text2;
			}
		}
		VegGrassLook vegGrassLook = NormalizeGrassLook(Prop(obj3, "all"), DefaultGrassAll);
		JsonElement? obj6 = Obj(Prop(obj3, "areas"));
		Dictionary<string, VegGrassLook> dictionary2 = new Dictionary<string, VegGrassLook>(StringComparer.Ordinal);
		foreach (string areaId in VegetationWorld.AreaIds)
		{
			JsonElement? input = Prop(obj6, areaId);
			if (input.HasValue && input.GetValueOrDefault().ValueKind == JsonValueKind.Object)
			{
				dictionary2[areaId] = NormalizeGrassLook(input, vegGrassLook);
			}
		}
		HashSet<string> hashSet = StringSet(Prop(obj4, "kinds"));
		string[] array = VegetationWorld.FlowerKindIds.Where(hashSet.Contains).ToArray();
		return new VegProject(1, CleanName(Str(Prop(source, "name"))), new VegFoliage(Bool(Prop(obj, "tint")) == true, NormalizeLook(Prop(obj, "look"), DefaultFoliageLook), Stepped(Prop(obj, "density"), 0.0, 100.0, 5.0, 100), dictionary), new VegBushes(Pick(Prop(obj2, "mode"), BushModes, "foliage"), NormalizeLook(Prop(obj2, "look"), DefaultBushLook), Bool(Prop(obj2, "hedges")) ?? true), new VegGrass(Pick(Prop(obj3, "scope"), GrassScopes, "all"), vegGrassLook, dictionary2), new VegFlowers(Pick(Prop(obj4, "mode"), FlowerModes, "game"), (array.Length != 0) ? array : DefaultFlowerKinds.ToArray(), Stepped(Prop(obj4, "share"), 5.0, 100.0, 5.0, 35), NormalizeAreas(Prop(obj4, "areas"))));
	}

	public static VegLook NormalizeLook(JsonElement? input, VegLook fallback)
	{
		JsonElement? obj = Obj(input);
		double? num = Num(Prop(obj, "width"));
		double? num2 = Num(Prop(obj, "shift"));
		string text = Str(Prop(obj, "colour"));
		string text2 = Str(Prop(obj, "colour2"));
		string mode = Pick(Prop(obj, "mode"), LookModes, fallback.Mode);
		string? colour = ((text == null) ? null : VegetationColour.NormalizeHex(text)) ?? fallback.Colour;
		string? colour2 = ((text2 == null) ? null : VegetationColour.NormalizeHex(text2)) ?? fallback.Colour2;
		string direction = Pick(Prop(obj, "direction"), Directions, fallback.Direction);
		double width;
		if (num.HasValue)
		{
			double valueOrDefault = num.GetValueOrDefault();
			width = VegMath.Round(Math.Min(20.0, Math.Max(0.2, valueOrDefault)) * 10.0) / 10.0;
		}
		else
		{
			width = fallback.Width;
		}
		int shift;
		if (num2.HasValue)
		{
			double valueOrDefault2 = num2.GetValueOrDefault();
			shift = (int)VegMath.Round((valueOrDefault2 % 360.0 + 360.0) % 360.0) % 360;
		}
		else
		{
			shift = fallback.Shift;
		}
		return new VegLook(mode, colour, colour2, direction, width, shift);
	}

	private static VegGrassLook NormalizeGrassLook(JsonElement? input, VegGrassLook fallback)
	{
		JsonElement? obj = Obj(input);
		return new VegGrassLook(Pick(Prop(obj, "mode"), GrassModes, fallback.Mode), NormalizeLook(Prop(obj, "look"), fallback.Look), Stepped(Prop(obj, "density"), 0.0, 100.0, 5.0, fallback.Density), Stepped(Prop(obj, "height"), 50.0, 150.0, 5.0, fallback.Height), Stepped(Prop(obj, "reach"), 50.0, 150.0, 5.0, fallback.Reach));
	}

	public static IReadOnlyList<string> NormalizeAreas(JsonElement? input)
	{
		HashSet<string> hashSet = StringSet(input);
		string[] array = VegetationWorld.AreaIds.Where(hashSet.Contains).ToArray();
		if (array.Length == 0)
		{
			return VegetationWorld.AreaIds.ToArray();
		}
		return array;
	}

	public static string CleanName(string? value)
	{
		if (value == null)
		{
			return "";
		}
		string text = VegMath.JsTrim(VegMath.WellFormed(value));
		if (text.Length > 60)
		{
			text = text.Substring(0, 60);
		}
		if (text.Length > 0)
		{
			string text2 = text;
			if (char.IsHighSurrogate(text2[text2.Length - 1]))
			{
				string text3 = text;
				text = text3.Substring(0, text3.Length - 1);
			}
		}
		return text;
	}

	private static int Stepped(JsonElement? value, double low, double high, double step, int fallback)
	{
		double? num = Num(value);
		if (num.HasValue)
		{
			double valueOrDefault = num.GetValueOrDefault();
			return (int)(VegMath.Round(Math.Min(high, Math.Max(low, valueOrDefault)) / step) * step);
		}
		return fallback;
	}

	private static string Pick(JsonElement? value, IReadOnlyList<string> list, string fallback)
	{
		string text = Str(value);
		if (text == null || !list.Contains(text))
		{
			return fallback;
		}
		return text;
	}

	private static JsonElement? Obj(JsonElement? value)
	{
		if (!value.HasValue || value.GetValueOrDefault().ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		return value;
	}

	private static JsonElement? Prop(JsonElement? obj, string name)
	{
		if (obj.HasValue)
		{
			JsonElement valueOrDefault = obj.GetValueOrDefault();
			if (valueOrDefault.ValueKind == JsonValueKind.Object)
			{
				JsonElement? result = null;
				{
					foreach (JsonProperty item in valueOrDefault.EnumerateObject())
					{
						if (item.NameEquals(name))
						{
							result = item.Value;
						}
					}
					return result;
				}
			}
		}
		return null;
	}

	private static double? Num(JsonElement? value)
	{
		if (value.HasValue)
		{
			JsonElement valueOrDefault = value.GetValueOrDefault();
			if (valueOrDefault.ValueKind == JsonValueKind.Number)
			{
				if (!valueOrDefault.TryGetDouble(out var value2) || !double.IsFinite(value2))
				{
					return null;
				}
				return value2;
			}
		}
		return null;
	}

	private static bool? Bool(JsonElement? value)
	{
		return value?.ValueKind switch
		{
			JsonValueKind.True => (bool?)true, 
			JsonValueKind.False => false, 
			_ => null, 
		};
	}

	private static string? Str(JsonElement? value)
	{
		if (value.HasValue)
		{
			JsonElement valueOrDefault = value.GetValueOrDefault();
			if (valueOrDefault.ValueKind == JsonValueKind.String)
			{
				try
				{
					return valueOrDefault.GetString();
				}
				catch (InvalidOperationException)
				{
					return UnescapeRaw(valueOrDefault.GetRawText());
				}
			}
		}
		return null;
	}

	private static HashSet<string> StringSet(JsonElement? value)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		if (value.HasValue)
		{
			JsonElement valueOrDefault = value.GetValueOrDefault();
			if (valueOrDefault.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item in valueOrDefault.EnumerateArray())
				{
					string text = Str(item);
					if (text != null)
					{
						hashSet.Add(text);
					}
				}
			}
		}
		return hashSet;
	}

	private static string UnescapeRaw(string raw)
	{
		StringBuilder stringBuilder = new StringBuilder(raw.Length);
		for (int i = 1; i < raw.Length - 1; i++)
		{
			char c = raw[i];
			if (c != '\\')
			{
				stringBuilder.Append(c);
				continue;
			}
			char c2 = raw[++i];
			switch (c2)
			{
			case 'b':
				stringBuilder.Append('\b');
				break;
			case 'f':
				stringBuilder.Append('\f');
				break;
			case 'n':
				stringBuilder.Append('\n');
				break;
			case 'r':
				stringBuilder.Append('\r');
				break;
			case 't':
				stringBuilder.Append('\t');
				break;
			case 'u':
				stringBuilder.Append((char)int.Parse(raw.AsSpan(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
				i += 4;
				break;
			default:
				stringBuilder.Append(c2);
				break;
			}
		}
		return stringBuilder.ToString();
	}

	public static string Serialize(VegProject project)
	{
		return CanonicalJson.Write(ToTree(project));
	}

	private static SortedDictionary<string, object?> LookTree(VegLook look)
	{
		return CanonicalJson.Obj(("colour", look.Colour), ("colour2", look.Colour2), ("direction", look.Direction), ("mode", look.Mode), ("shift", look.Shift), ("width", look.Width));
	}

	private static SortedDictionary<string, object?> GrassTree(VegGrassLook look)
	{
		return CanonicalJson.Obj(("density", look.Density), ("height", look.Height), ("look", LookTree(look.Look)), ("mode", look.Mode), ("reach", look.Reach));
	}

	private static SortedDictionary<string, object?> ToTree(VegProject p)
	{
		SortedDictionary<string, object> sortedDictionary = new SortedDictionary<string, object>(StringComparer.Ordinal);
		string key2;
		foreach (KeyValuePair<string, string> item in p.Foliage.Species)
		{
			item.Deconstruct(out var key, out key2);
			string key3 = key;
			string value = key2;
			sortedDictionary[key3] = value;
		}
		SortedDictionary<string, object> sortedDictionary2 = new SortedDictionary<string, object>(StringComparer.Ordinal);
		foreach (KeyValuePair<string, VegGrassLook> area in p.Grass.Areas)
		{
			area.Deconstruct(out key2, out var value2);
			string key4 = key2;
			VegGrassLook look = value2;
			sortedDictionary2[key4] = GrassTree(look);
		}
		return CanonicalJson.Obj(("bushes", CanonicalJson.Obj(("hedges", p.Bushes.Hedges), ("look", LookTree(p.Bushes.Look)), ("mode", p.Bushes.Mode))), ("flowers", CanonicalJson.Obj(("areas", p.Flowers.Areas.ToArray()), ("kinds", p.Flowers.Kinds.ToArray()), ("mode", p.Flowers.Mode), ("share", p.Flowers.Share))), ("foliage", CanonicalJson.Obj(("density", p.Foliage.Density), ("look", LookTree(p.Foliage.Look)), ("species", sortedDictionary), ("tint", p.Foliage.Tint))), ("grass", CanonicalJson.Obj(("all", GrassTree(p.Grass.All)), ("areas", sortedDictionary2), ("scope", p.Grass.Scope))), ("name", p.Name), ("schema", p.Schema));
	}

	public static bool FoliageActive(VegProject p)
	{
		if (!p.Foliage.Tint && p.Foliage.Density >= 100)
		{
			return p.Foliage.Species.Count > 0;
		}
		return true;
	}

	public static VegBushStyle? BushStyle(VegProject p)
	{
		if (p.Bushes.Mode == "own")
		{
			return new VegBushStyle(Follow: false, p.Bushes.Look, p.Bushes.Hedges);
		}
		if (p.Bushes.Mode == "foliage" && (p.Foliage.Tint || p.Foliage.Density < 100))
		{
			return new VegBushStyle(Follow: true, null, p.Bushes.Hedges);
		}
		return null;
	}

	public static VegGrassLook EffectiveGrass(VegProject p, string area)
	{
		if (!(p.Grass.Scope == "all"))
		{
			if (!p.Grass.Areas.TryGetValue(area, out VegGrassLook value))
			{
				return p.Grass.All;
			}
			return value;
		}
		return p.Grass.All;
	}

	public static bool GrassLookActive(VegGrassLook look)
	{
		if (!(look.Mode != "game") && look.Density == 100 && look.Height == 100)
		{
			return look.Reach != 100;
		}
		return true;
	}

	public static string GrassKey(VegProject p, string? area)
	{
		if (!(p.Grass.Scope == "areas") || area == null || !p.Grass.Areas.ContainsKey(area))
		{
			return "all";
		}
		return area;
	}

	public static bool GrassFrameMatters(VegGrassLook look)
	{
		if (look.Mode == "own")
		{
			return look.Look.Mode != "solid";
		}
		return false;
	}

	public static VegGrassLook? PlantsGrass(VegProject p)
	{
		if (!(p.Grass.All.Mode == "own"))
		{
			return null;
		}
		return p.Grass.All;
	}

	public static string SignaturePayload(VegProject p)
	{
		SortedDictionary<string, object> sortedDictionary = CanonicalJson.Obj(("v", 2));
		if (FoliageActive(p))
		{
			SortedDictionary<string, object> sortedDictionary2 = new SortedDictionary<string, object>(StringComparer.Ordinal);
			foreach (var (key, value) in p.Foliage.Species)
			{
				sortedDictionary2[key] = value;
			}
			sortedDictionary["foliage"] = CanonicalJson.Obj(("density", p.Foliage.Density), ("look", p.Foliage.Tint ? LookTree(p.Foliage.Look) : null), ("species", sortedDictionary2), ("tint", p.Foliage.Tint));
		}
		VegBushStyle vegBushStyle = BushStyle(p);
		if (vegBushStyle != null)
		{
			sortedDictionary["bushes"] = (vegBushStyle.Follow ? CanonicalJson.Obj(("hedges", vegBushStyle.Hedges), ("mode", "foliage")) : CanonicalJson.Obj(("hedges", vegBushStyle.Hedges), ("look", LookTree(vegBushStyle.Look)), ("mode", "own")));
		}
		SortedDictionary<string, object> sortedDictionary3 = new SortedDictionary<string, object>(StringComparer.Ordinal);
		foreach (string areaId in VegetationWorld.AreaIds)
		{
			VegGrassLook vegGrassLook = EffectiveGrass(p, areaId);
			if (GrassLookActive(vegGrassLook))
			{
				sortedDictionary3[areaId] = CanonicalJson.Obj(("density", vegGrassLook.Density), ("frame", GrassFrameMatters(vegGrassLook) ? GrassKey(p, areaId) : null), ("height", vegGrassLook.Height), ("look", (vegGrassLook.Mode == "own") ? LookTree(vegGrassLook.Look) : null), ("mode", vegGrassLook.Mode), ("reach", vegGrassLook.Reach));
			}
		}
		if (sortedDictionary3.Count > 0)
		{
			sortedDictionary["grass"] = sortedDictionary3;
		}
		VegGrassLook vegGrassLook2 = PlantsGrass(p);
		if ((object)vegGrassLook2 != null)
		{
			sortedDictionary["plants"] = LookTree(vegGrassLook2.Look);
		}
		if (p.Flowers.Mode != "game")
		{
			bool flag = p.Flowers.Mode == "add";
			sortedDictionary["flowers"] = CanonicalJson.Obj(("areas", p.Flowers.Areas.ToArray()), ("kinds", flag ? p.Flowers.Kinds.ToArray() : null), ("mode", p.Flowers.Mode), ("share", flag ? ((object)p.Flowers.Share) : null));
		}
		return CanonicalJson.Write(sortedDictionary);
	}

	public static string Signature(VegProject p)
	{
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(SignaturePayload(p)))).ToLowerInvariant().Substring(0, 16);
	}

	public static bool IsVanilla(VegProject p)
	{
		if (!FoliageActive(p) && BushStyle(p) == null && p.Flowers.Mode == "game" && PlantsGrass(p) == null)
		{
			return VegetationWorld.AreaIds.All((string id) => !GrassLookActive(EffectiveGrass(p, id)));
		}
		return false;
	}

	public static string ToCode(VegProject p)
	{
		return "MGV1:" + Base64UrlEncode(Encoding.UTF8.GetBytes(Serialize(p)));
	}

	public static VegProject? FromCode(string? code)
	{
		if (code == null)
		{
			return null;
		}
		string text = VegMath.JsTrim(code);
		if (!text.StartsWith("MGV1:", StringComparison.Ordinal))
		{
			return null;
		}
		string text2 = text;
		int length = "MGV1:".Length;
		byte[] array = Base64UrlDecode(text2.Substring(length, text2.Length - length));
		if (array == null)
		{
			return null;
		}
		int num = ((array.Length >= 3 && array[0] == 239 && array[1] == 187 && array[2] == 191) ? 3 : 0);
		string json = Encoding.UTF8.GetString(array, num, array.Length - num);
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json, ParseOptions);
			return (jsonDocument.RootElement.ValueKind == JsonValueKind.Object) ? Normalize(jsonDocument.RootElement) : null;
		}
		catch (Exception ex) when ((ex is JsonException || ex is ArgumentException || ex is InvalidOperationException) ? true : false)
		{
			return null;
		}
	}

	public static string Base64UrlEncode(byte[] bytes)
	{
		return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-')
			.Replace('/', '_');
	}

	public static byte[]? Base64UrlDecode(string text)
	{
		string text2 = text.TrimEnd('=');
		if (text2.Length % 4 == 1)
		{
			return null;
		}
		byte[] array = new byte[text2.Length * 3 / 4];
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		string text3 = text2;
		foreach (char c in text3)
		{
			int num4 = c switch
			{
				'/' => 63, 
				'+' => 62, 
				_ => "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_".IndexOf(c), 
			};
			if (num4 < 0)
			{
				return null;
			}
			num2 = (num2 << 6) | num4;
			num += 6;
			if (num >= 8)
			{
				num -= 8;
				array[num3++] = (byte)((num2 >> num) & 0xFF);
			}
		}
		return array;
	}
}
