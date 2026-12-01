using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Interiors;

public sealed class InteriorDesign
{
	public const int MaxProps = 64;

	public const int MaxRemoved = 200;

	public const int MaxFinish = 64;

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true,
		NumberHandling = JsonNumberHandling.AllowReadingFromString
	};

	private static readonly JsonSerializerOptions Canonical = new JsonSerializerOptions
	{
		WriteIndented = false
	};

	private static readonly Regex IdRx = new Regex("^[a-z0-9_-]{1,32}$", RegexOptions.CultureInvariant);

	private static readonly Regex TexRx = new Regex("^[a-z0-9_.-]{1,64}$", RegexOptions.CultureInvariant);

	private static readonly Regex HexRx = new Regex("^#[0-9a-f]{6}$", RegexOptions.CultureInvariant);

	private static readonly Regex RemovedRx = new Regex("^[a-z0-9_]{1,64}\\|[a-z0-9_]{1,64}\\|-?\\d{1,5}\\.\\d{2},-?\\d{1,5}\\.\\d{2},-?\\d{1,5}\\.\\d{2}$", RegexOptions.CultureInvariant);

	[JsonPropertyName("v")]
	public int V { get; set; } = 1;

	[JsonPropertyName("interior")]
	public string Interior { get; set; } = "";

	[JsonPropertyName("props")]
	public List<InteriorPlacedProp> Props { get; set; } = new List<InteriorPlacedProp>();

	[JsonPropertyName("removed")]
	public List<string> Removed { get; set; } = new List<string>();

	[JsonPropertyName("finish")]
	public Dictionary<string, InteriorFinish> Finish { get; set; } = new Dictionary<string, InteriorFinish>(StringComparer.OrdinalIgnoreCase);

	[JsonPropertyName("light")]
	public InteriorLight Light { get; set; } = new InteriorLight();

	[JsonIgnore]
	public bool IsEmpty
	{
		get
		{
			if (Props.Count == 0 && Removed.Count == 0 && Finish.Count == 0)
			{
				return !Light.Touches;
			}
			return false;
		}
	}

	public static InteriorDesign Parse(string json, List<string>? warnings = null)
	{
		return (JsonSerializer.Deserialize<InteriorDesign>(json, Json) ?? throw new FormatException("пустой макет")).Normalize(warnings);
	}

	public InteriorDesign Normalize(List<string>? warnings = null)
	{
		if (warnings == null)
		{
			warnings = new List<string>();
		}
		V = 1;
		Interior = (Interior ?? "").Trim().ToLowerInvariant();
		if (InteriorCatalog.ById(Interior) == null)
		{
			throw new FormatException("неизвестный интерьер «" + Interior + "»");
		}
		List<InteriorPlacedProp> list = new List<InteriorPlacedProp>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		foreach (InteriorPlacedProp item in Props ?? new List<InteriorPlacedProp>())
		{
			if (item == null)
			{
				continue;
			}
			item.Id = (item.Id ?? "").Trim().ToLowerInvariant();
			item.A = (item.A ?? "").Trim().ToLowerInvariant();
			if (!IdRx.IsMatch(item.Id))
			{
				warnings.Add("предмет без id - пропущен");
				continue;
			}
			if (!InteriorCatalog.IsArchetypeName(item.A))
			{
				warnings.Add(item.Id + ": не модель игры «" + item.A + "»");
				continue;
			}
			double[] p = item.P;
			if (p == null || p.Length != 3 || item.P.Any((double x) => !double.IsFinite(x)))
			{
				warnings.Add(item.Id + ": нет точки");
				continue;
			}
			if (!hashSet.Add(item.Id))
			{
				warnings.Add(item.Id + ": повтор");
				continue;
			}
			if (list.Count >= 64)
			{
				warnings.Add($"больше {64} предметов - лишние пропущены");
				break;
			}
			item.P = new double[3]
			{
				Round(Math.Clamp(item.P[0], -60.0, 60.0)),
				Round(Math.Clamp(item.P[1], -60.0, 60.0)),
				Round(Math.Clamp(item.P[2], -10.0, 20.0))
			};
			item.Yaw = (double.IsFinite(item.Yaw) ? Math.Round((item.Yaw % 360.0 + 360.0) % 360.0, 2) : 0.0);
			if (item.Yaw >= 360.0)
			{
				item.Yaw = 0.0;
			}
			list.Add(item);
		}
		Props = list;
		Removed = (Removed ?? new List<string>()).Select((string k) => (k ?? "").Trim().ToLowerInvariant()).Where((string k) =>
		{
			if (RemovedRx.IsMatch(k))
			{
				return true;
			}
			if (k.Length > 0)
			{
				warnings.Add("кривой ключ убранного предмета «" + k + "»");
			}
			return false;
		}).Distinct(StringComparer.Ordinal)
			.Take(200)
			.ToList();
		Dictionary<string, InteriorFinish> dictionary = new Dictionary<string, InteriorFinish>(StringComparer.OrdinalIgnoreCase);
		foreach (KeyValuePair<string, InteriorFinish> item2 in Finish ?? new Dictionary<string, InteriorFinish>())
		{
			item2.Deconstruct(out var key, out var value);
			string text = key;
			InteriorFinish interiorFinish = value;
			string text2 = (text ?? "").Trim().ToLowerInvariant();
			if (interiorFinish == null || !TexRx.IsMatch(text2))
			{
				warnings.Add("кривое имя текстуры «" + text + "»");
				continue;
			}
			interiorFinish.Mode = (interiorFinish.Mode ?? "").Trim().ToLowerInvariant();
			interiorFinish.Color = (interiorFinish.Color ?? "").Trim().ToLowerInvariant();
			key = interiorFinish.Mode;
			bool flag = ((key == "tint" || key == "fill") ? true : false);
			if (!flag || !HexRx.IsMatch(interiorFinish.Color))
			{
				warnings.Add(text2 + ": отделка без цвета");
				continue;
			}
			if (dictionary.Count >= 64)
			{
				warnings.Add($"больше {64} поверхностей - лишние пропущены");
				break;
			}
			dictionary[text2] = new InteriorFinish
			{
				Mode = interiorFinish.Mode,
				Color = interiorFinish.Color
			};
		}
		Finish = dictionary;
		if (Light == null)
		{
			InteriorLight interiorLight = (Light = new InteriorLight());
		}
		Light.Color = (string.IsNullOrWhiteSpace(Light.Color) ? null : Light.Color.Trim().ToLowerInvariant());
		if (Light.Color != null && !HexRx.IsMatch(Light.Color))
		{
			warnings.Add("свет: кривой цвет");
			Light.Color = null;
		}
		Light.Intensity = Math.Round(Math.Clamp(double.IsFinite(Light.Intensity) ? Light.Intensity : 1.0, 0.1, 4.0), 3);
		Light.Range = Math.Round(Math.Clamp(double.IsFinite(Light.Range) ? Light.Range : 1.0, 0.25, 3.0), 3);
		return this;
	}

	private static double Round(double v)
	{
		return Math.Round(v, 3);
	}

	public string ToCanonicalJson()
	{
		return JsonSerializer.Serialize(new InteriorDesign
		{
			V = V,
			Interior = Interior,
			Props = Props,
			Removed = Removed.OrderBy((string x) => x, StringComparer.Ordinal).ToList(),
			Finish = Finish.OrderBy((KeyValuePair<string, InteriorFinish> kv) => kv.Key, StringComparer.Ordinal).ToDictionary((KeyValuePair<string, InteriorFinish> kv) => kv.Key, (KeyValuePair<string, InteriorFinish> kv) => kv.Value),
			Light = Light
		}, Canonical);
	}

	public string Hash()
	{
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ToCanonicalJson()))).ToLowerInvariant();
	}

	public static string RemovedKey(string mlo, string archetype, double x, double y, double z)
	{
		return string.Join("|", mlo.ToLowerInvariant(), archetype.ToLowerInvariant(), string.Join(",", new double[3] { x, y, z }.Select((double v) => v.ToString("0.00", CultureInfo.InvariantCulture))));
	}
}
