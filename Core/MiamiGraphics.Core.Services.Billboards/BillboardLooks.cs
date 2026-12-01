using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Billboards;

public static class BillboardLooks
{
	public const int Schema = 1;

	public const int NameLimit = 60;

	public const int ImageNameLimit = 120;

	public const int StudioLimit = 262144;

	public const int BrightnessMin = 40;

	public const int BrightnessMax = 160;

	public const int BrightnessStandard = 100;

	public const int GlowMin = 0;

	public const int GlowMax = 300;

	public const int GlowStandard = 100;

	public const string DefaultBackground = "#101114";

	public const string DefaultColour = "#f4f2ec";

	public const string DefaultColour2 = "#2f80ed";

	public static readonly IReadOnlyList<string> Modes = new string[4] { "standard", "image", "colour", "gradient" };

	public static readonly IReadOnlyList<string> Fits = new string[3] { "cover", "contain", "stretch" };

	public static readonly IReadOnlyList<string> Directions = new string[2] { "right", "down" };

	private static readonly Regex AssetRx = new Regex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant);

	private static readonly Regex Hex6 = new Regex("^#[0-9a-f]{6}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex Hex3 = new Regex("^#[0-9a-f]{3}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public static readonly BbLook Default = new BbLook("standard", BbImage.Empty, "cover", "#101114", "#f4f2ec", "#2f80ed", "right", 100, 100, null);

	private static readonly IReadOnlyDictionary<string, BbLook> NoOwn = new Dictionary<string, BbLook>(StringComparer.Ordinal);

	public static readonly IReadOnlySet<string> BannerKinds = new HashSet<string>(StringComparer.Ordinal) { "vertical", "giant", "banner" };

	public static readonly IReadOnlyList<BbPreset> Presets = new BbPreset[8]
	{
		new BbPreset("game", null, null, null, null, null, null, null, null),
		new BbPreset("logo", "image", "contain", "#0e0f12", null, null, null, null, 120),
		new BbPreset("photo", "image", "cover", null, null, null, null, null, null),
		new BbPreset("dark", "colour", null, null, "#121317", null, null, null, 0),
		new BbPreset("clean", "colour", null, null, "#e9e5dc", null, null, null, 60),
		new BbPreset("neon", "gradient", null, null, "#ff2bd6", "#22d3ee", "right", null, 300),
		new BbPreset("night", null, null, null, null, null, null, null, 200),
		new BbPreset("faded", null, null, null, null, null, null, 65, null)
	};

	public static IReadOnlySet<string> BannerIdsOf(BillboardInventory inv)
	{
		return (from b in inv.Boards
			where BannerKinds.Contains(b.Kind)
			select b.Id).ToHashSet(StringComparer.Ordinal);
	}

	public static string NormalizeHex(string? value, string fallback)
	{
		string text = (value ?? "").Trim();
		if (Hex6.IsMatch(text))
		{
			return text.ToLowerInvariant();
		}
		if (Hex3.IsMatch(text))
		{
			return string.Concat("#", string.Concat(from c in text.Skip(1)
				select new string(c, 2))).ToLowerInvariant();
		}
		return fallback;
	}

	public static BbLook NormalizeLook(JsonElement? e)
	{
		JsonElement? obj = Plain(e);
		return new BbLook(Choice(StrProp(obj, "mode"), Modes, "standard"), NormalizeImage(Prop(obj, "image")), Choice(StrProp(obj, "fit"), Fits, "cover"), NormalizeHex(StrProp(obj, "background"), "#101114"), NormalizeHex(StrProp(obj, "colour"), "#f4f2ec"), NormalizeHex(StrProp(obj, "colour2"), "#2f80ed"), Choice(StrProp(obj, "direction"), Directions, "right"), ClampInt(Prop(obj, "brightness"), 40, 160, 100), ClampInt(Prop(obj, "glow"), 0, 300, 100), NormalizeStudio(Prop(obj, "studio")));
	}

	private static BbImage NormalizeImage(JsonElement? e)
	{
		JsonElement? obj = Plain(e);
		string text = StrProp(obj, "asset");
		if (text == null || !AssetRx.IsMatch(text))
		{
			return BbImage.Empty;
		}
		string text2 = JsString(Prop(obj, "name"));
		if (text2.Length > 120)
		{
			text2 = text2.Substring(0, 120);
		}
		return new BbImage(text, text2, Dim(Prop(obj, "width")), Dim(Prop(obj, "height")));
	}

	private static int Dim(JsonElement? e)
	{
		double num = JsNumber(e);
		if (double.IsNaN(num) || num == 0.0)
		{
			return 0;
		}
		double num2 = Math.Max(0.0, Math.Floor(num + 0.5));
		if (!(num2 >= 2147483647.0))
		{
			return (int)num2;
		}
		return int.MaxValue;
	}

	private static JsonElement? NormalizeStudio(JsonElement? e)
	{
		if (e.HasValue)
		{
			JsonElement valueOrDefault = e.GetValueOrDefault();
			if (valueOrDefault.ValueKind == JsonValueKind.Object)
			{
				if (valueOrDefault.GetRawText().Length > 262144)
				{
					return null;
				}
				return valueOrDefault.Clone();
			}
		}
		return null;
	}

	public static BbProject Normalize(JsonElement? e, BillboardInventory inv)
	{
		JsonElement? obj = Plain(e);
		JsonElement? obj2 = Plain(Prop(obj, "boards"));
		Dictionary<string, BbLook> dictionary = new Dictionary<string, BbLook>(StringComparer.Ordinal);
		foreach (BbBoard board in inv.Boards)
		{
			JsonElement? jsonElement = Plain(Prop(obj2, board.Id));
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
				if (valueOrDefault.TryGetProperty("own", out var value) && value.ValueKind == JsonValueKind.True)
				{
					dictionary[board.Id] = NormalizeLook(valueOrDefault);
				}
			}
		}
		foreach (BbBoard board2 in inv.Boards)
		{
			IReadOnlyList<string> readOnlyList = inv.Linked(board2.Id);
			if (readOnlyList.Count < 2)
			{
				continue;
			}
			string text = null;
			foreach (string item in readOnlyList)
			{
				if (dictionary.ContainsKey(item))
				{
					text = item;
					break;
				}
			}
			if (text == null)
			{
				continue;
			}
			BbLook value2 = dictionary[text];
			foreach (string item2 in readOnlyList)
			{
				dictionary[item2] = value2;
			}
		}
		Dictionary<string, BbLook> dictionary2 = new Dictionary<string, BbLook>(StringComparer.Ordinal);
		foreach (BbBoard board3 in inv.Boards)
		{
			if (dictionary.TryGetValue(board3.Id, out var value3))
			{
				dictionary2[board3.Id] = value3;
			}
		}
		string text2 = JsString(Prop(obj, "name")).Trim();
		if (text2.Length > 60)
		{
			text2 = text2.Substring(0, 60);
		}
		string name = text2;
		BbLook all = NormalizeLook(Prop(obj, "all"));
		JsonElement? jsonElement2 = Prop(obj, "derustFrames");
		return new BbProject(1, name, all, dictionary2, jsonElement2.HasValue && jsonElement2.GetValueOrDefault().ValueKind == JsonValueKind.True, NormalizeLook(Prop(obj, "banners")), BannerIdsOf(inv));
	}

	public static BbProject Parse(string? json, BillboardInventory inv)
	{
		if (!string.IsNullOrWhiteSpace(json))
		{
			try
			{
				using JsonDocument jsonDocument = JsonDocument.Parse(json, new JsonDocumentOptions
				{
					AllowTrailingCommas = true,
					MaxDepth = 256
				});
				return Normalize(jsonDocument.RootElement, inv);
			}
			catch (Exception)
			{
			}
		}
		return Empty();
	}

	public static BbProject Empty()
	{
		return new BbProject(1, "", Default, NoOwn);
	}

	public static string Serialize(BbProject p)
	{
		using MemoryStream memoryStream = new MemoryStream();
		using (Utf8JsonWriter utf8JsonWriter = new Utf8JsonWriter(memoryStream, new JsonWriterOptions
		{
			Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
		}))
		{
			utf8JsonWriter.WriteStartObject();
			utf8JsonWriter.WriteNumber("schema", p.Schema);
			utf8JsonWriter.WriteString("name", p.Name ?? "");
			utf8JsonWriter.WritePropertyName("all");
			WriteLook(utf8JsonWriter, p.All, own: false);
			utf8JsonWriter.WritePropertyName("banners");
			WriteLook(utf8JsonWriter, p.Banners ?? Default, own: false);
			utf8JsonWriter.WritePropertyName("boards");
			utf8JsonWriter.WriteStartObject();
			foreach (var (propertyName, l) in p.Own)
			{
				utf8JsonWriter.WritePropertyName(propertyName);
				WriteLook(utf8JsonWriter, l, own: true);
			}
			utf8JsonWriter.WriteEndObject();
			if (p.DerustFrames)
			{
				utf8JsonWriter.WriteBoolean("derustFrames", value: true);
			}
			utf8JsonWriter.WriteEndObject();
		}
		return Encoding.UTF8.GetString(memoryStream.ToArray());
	}

	private static void WriteLook(Utf8JsonWriter w, BbLook l, bool own)
	{
		w.WriteStartObject();
		if (own)
		{
			w.WriteBoolean("own", value: true);
		}
		w.WriteString("mode", l.Mode);
		w.WritePropertyName("image");
		w.WriteStartObject();
		w.WriteString("asset", l.Image.Asset);
		w.WriteString("name", l.Image.Name);
		w.WriteNumber("width", l.Image.Width);
		w.WriteNumber("height", l.Image.Height);
		w.WriteEndObject();
		w.WriteString("fit", l.Fit);
		w.WriteString("background", l.Background);
		w.WriteString("colour", l.Colour);
		w.WriteString("colour2", l.Colour2);
		w.WriteString("direction", l.Direction);
		w.WriteNumber("brightness", l.Brightness);
		w.WriteNumber("glow", l.Glow);
		JsonElement? studio = l.Studio;
		if (studio.HasValue)
		{
			JsonElement valueOrDefault = studio.GetValueOrDefault();
			if (valueOrDefault.ValueKind != JsonValueKind.Undefined && valueOrDefault.ValueKind != JsonValueKind.Null)
			{
				w.WritePropertyName("studio");
				valueOrDefault.WriteTo(w);
			}
		}
		w.WriteEndObject();
	}

	public static BbLook LookOf(BbProject p, string id)
	{
		BbLook bbLook;
		if (p.Own == null || !p.Own.TryGetValue(id, out BbLook value))
		{
			if (p.BannerIds == null || !p.BannerIds.Contains(id))
			{
				return p.All;
			}
			bbLook = p.Banners;
			if ((object)bbLook == null)
			{
				return Default;
			}
		}
		else
		{
			bbLook = value;
		}
		return bbLook;
	}

	public static bool IsOwn(BbProject p, string id)
	{
		if (p.Own != null)
		{
			return p.Own.ContainsKey(id);
		}
		return false;
	}

	public static bool IsStock(BbLook l)
	{
		if ((l.Mode == "standard" || (l.Mode == "image" && string.IsNullOrEmpty(l.Image.Asset))) && l.Brightness == 100)
		{
			return l.Glow == 100;
		}
		return false;
	}

	public static bool Paints(BbLook l)
	{
		if (!(l.Mode == "colour") && !(l.Mode == "gradient") && (!(l.Mode == "image") || string.IsNullOrEmpty(l.Image.Asset)))
		{
			return l.Brightness != 100;
		}
		return true;
	}

	private static string? LookSignature(BbLook l, bool withGlow)
	{
		if (IsStock(l))
		{
			return null;
		}
		StringBuilder stringBuilder = new StringBuilder("{");
		if (l.Mode == "image" && !string.IsNullOrEmpty(l.Image.Asset))
		{
			stringBuilder.Append("\"mode\":\"image\",\"asset\":").Append(Q(l.Image.Asset)).Append(",\"fit\":")
				.Append(Q(l.Fit));
			if (l.Fit == "contain")
			{
				stringBuilder.Append(",\"background\":").Append(Q(l.Background));
			}
		}
		else if (l.Mode == "colour")
		{
			stringBuilder.Append("\"mode\":\"colour\",\"colour\":").Append(Q(l.Colour));
		}
		else if (l.Mode == "gradient")
		{
			stringBuilder.Append("\"mode\":\"gradient\",\"colour\":").Append(Q(l.Colour)).Append(",\"colour2\":")
				.Append(Q(l.Colour2))
				.Append(",\"direction\":")
				.Append(Q(l.Direction));
		}
		else
		{
			stringBuilder.Append("\"mode\":\"standard\"");
		}
		stringBuilder.Append(",\"brightness\":").Append(l.Brightness.ToString(CultureInfo.InvariantCulture));
		if (withGlow)
		{
			stringBuilder.Append(",\"glow\":").Append(l.Glow.ToString(CultureInfo.InvariantCulture));
		}
		return stringBuilder.Append('}').ToString();
	}

	public static string PaintKey(BbLook l)
	{
		if (!Paints(l))
		{
			return "stock";
		}
		return LookSignature(l, withGlow: false);
	}

	public static string Signature(BbProject p, BillboardInventory inv)
	{
		StringBuilder stringBuilder = new StringBuilder("{\"all\":");
		stringBuilder.Append(LookSignature(p.All, withGlow: true) ?? "null");
		string text = LookSignature(p.Banners ?? Default, withGlow: true);
		if (text != null)
		{
			stringBuilder.Append(",\"banners\":").Append(text);
		}
		stringBuilder.Append(",\"own\":{");
		bool flag = true;
		foreach (BbBoard board in inv.Boards)
		{
			if (IsOwn(p, board.Id))
			{
				if (!flag)
				{
					stringBuilder.Append(',');
				}
				flag = false;
				stringBuilder.Append(Q(board.Id)).Append(':').Append(LookSignature(LookOf(p, board.Id), withGlow: true) ?? "null");
			}
		}
		stringBuilder.Append('}');
		if (p.DerustFrames)
		{
			stringBuilder.Append(",\"derustFrames\":true");
		}
		return stringBuilder.Append('}').ToString();
	}

	public static IReadOnlyList<string> Changed(BbProject p, BillboardInventory inv)
	{
		return (from b in inv.Boards
			where !IsStock(LookOf(p, b.Id))
			select b.Id).ToList().AsReadOnly();
	}

	public static bool Applies(BbProject p, BillboardInventory inv)
	{
		if (!p.DerustFrames)
		{
			return Changed(p, inv).Count > 0;
		}
		return true;
	}

	public static IReadOnlyList<string> ImageAssets(BbProject p, BillboardInventory inv)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		List<string> list = new List<string>();
		foreach (string item in Changed(p, inv))
		{
			BbLook bbLook = LookOf(p, item);
			if (bbLook.Mode == "image" && !string.IsNullOrEmpty(bbLook.Image.Asset) && hashSet.Add(bbLook.Image.Asset))
			{
				list.Add(bbLook.Image.Asset);
			}
		}
		return list.AsReadOnly();
	}

	public static IReadOnlyList<string> StudioAssets(BbProject p)
	{
		HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
		List<string> list = new List<string>();
		JsonElement? studio = p.All.Studio;
		if (studio.HasValue)
		{
			JsonElement valueOrDefault = studio.GetValueOrDefault();
			Walk(valueOrDefault, 0);
		}
		studio = p.Banners?.Studio;
		if (studio.HasValue)
		{
			JsonElement valueOrDefault2 = studio.GetValueOrDefault();
			Walk(valueOrDefault2, 0);
		}
		if (p.Own != null)
		{
			foreach (BbLook value in p.Own.Values)
			{
				studio = value.Studio;
				if (studio.HasValue)
				{
					JsonElement valueOrDefault3 = studio.GetValueOrDefault();
					Walk(valueOrDefault3, 0);
				}
			}
		}
		return list.AsReadOnly();
		void Walk(JsonElement e, int depth)
		{
			if (depth <= 64)
			{
				if (e.ValueKind == JsonValueKind.Object)
				{
					foreach (JsonProperty item in e.EnumerateObject())
					{
						if (item.NameEquals("asset") && item.Value.ValueKind == JsonValueKind.String)
						{
							string text = item.Value.GetString();
							if (text != null && AssetRx.IsMatch(text) && seen.Add(text))
							{
								list.Add(text);
							}
						}
						else
						{
							Walk(item.Value, depth + 1);
						}
					}
					return;
				}
				if (e.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement item2 in e.EnumerateArray())
					{
						Walk(item2, depth + 1);
					}
				}
			}
		}
	}

	public static BbProject ApplyPreset(BbProject p, string id)
	{
		BbPreset bbPreset = Presets.FirstOrDefault((BbPreset x) => x.Id == id);
		if (bbPreset == null)
		{
			return p;
		}
		BbLook bbLook = p.All with
		{
			Mode = "standard",
			Fit = "cover",
			Background = "#101114",
			Brightness = 100,
			Glow = 100
		};
		BbLook all = bbLook with
		{
			Mode = (bbPreset.Mode ?? bbLook.Mode),
			Fit = (bbPreset.Fit ?? bbLook.Fit),
			Background = (bbPreset.Background ?? bbLook.Background),
			Colour = (bbPreset.Colour ?? bbLook.Colour),
			Colour2 = (bbPreset.Colour2 ?? bbLook.Colour2),
			Direction = (bbPreset.Direction ?? bbLook.Direction),
			Brightness = (bbPreset.Brightness ?? bbLook.Brightness),
			Glow = (bbPreset.Glow ?? bbLook.Glow)
		};
		return p with
		{
			All = all,
			Own = NoOwn
		};
	}

	private static JsonElement? Plain(JsonElement? e)
	{
		if (e.HasValue)
		{
			JsonElement valueOrDefault = e.GetValueOrDefault();
			if (valueOrDefault.ValueKind == JsonValueKind.Object)
			{
				return valueOrDefault;
			}
		}
		return null;
	}

	private static JsonElement? Prop(JsonElement? obj, string name)
	{
		if (obj.HasValue)
		{
			JsonElement valueOrDefault = obj.GetValueOrDefault();
			if (valueOrDefault.ValueKind == JsonValueKind.Object && valueOrDefault.TryGetProperty(name, out var value))
			{
				return value;
			}
		}
		return null;
	}

	private static string? StrProp(JsonElement? obj, string name)
	{
		JsonElement? jsonElement = Prop(obj, name);
		if (jsonElement.HasValue)
		{
			JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
			if (valueOrDefault.ValueKind == JsonValueKind.String)
			{
				return valueOrDefault.GetString();
			}
		}
		return null;
	}

	private static string Choice(string? value, IReadOnlyList<string> list, string fallback)
	{
		if (value == null || !list.Contains(value))
		{
			return fallback;
		}
		return value;
	}

	private static string JsString(JsonElement? e)
	{
		if (e.HasValue)
		{
			JsonElement valueOrDefault = e.GetValueOrDefault();
			switch (valueOrDefault.ValueKind)
			{
			case JsonValueKind.String:
				return valueOrDefault.GetString() ?? "";
			case JsonValueKind.Number:
			{
				JsonElement jsonElement = valueOrDefault;
				return jsonElement.GetRawText();
			}
			case JsonValueKind.True:
				return "true";
			case JsonValueKind.False:
				return "false";
			}
		}
		return "";
	}

	internal static double JsNumber(JsonElement? e)
	{
		if (e.HasValue)
		{
			JsonElement valueOrDefault = e.GetValueOrDefault();
			switch (valueOrDefault.ValueKind)
			{
			case JsonValueKind.Number:
				return valueOrDefault.GetDouble();
			case JsonValueKind.True:
				return 1.0;
			case JsonValueKind.False:
			case JsonValueKind.Null:
				return 0.0;
			case JsonValueKind.String:
			{
				string text = (valueOrDefault.GetString() ?? "").Trim();
				if (text.Length == 0)
				{
					return 0.0;
				}
				if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
				{
					return double.NaN;
				}
				return result;
			}
			case JsonValueKind.Array:
				switch (valueOrDefault.GetArrayLength())
				{
				case 0:
					return 0.0;
				case 1:
				{
					JsonElement value = valueOrDefault[0];
					JsonValueKind valueKind = value.ValueKind;
					if (valueKind - 3 > JsonValueKind.Object)
					{
						return double.NaN;
					}
					return JsNumber(value);
				}
				default:
					return double.NaN;
				}
			default:
				return double.NaN;
			}
		}
		return double.NaN;
	}

	private static int ClampInt(JsonElement? e, int min, int max, int standard)
	{
		double num = JsNumber(e);
		if (double.IsNaN(num) || double.IsInfinity(num))
		{
			return standard;
		}
		return (int)Math.Floor(Math.Min(max, Math.Max(min, num)) + 0.5);
	}

	private static string Q(string s)
	{
		return JsonSerializer.Serialize(s);
	}
}
