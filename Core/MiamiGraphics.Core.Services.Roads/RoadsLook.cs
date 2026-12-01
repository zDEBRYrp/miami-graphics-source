using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Roads;

public sealed class RoadsLook
{
	public static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = true,
		WriteIndented = false,
		DefaultIgnoreCondition = JsonIgnoreCondition.Never
	};

	public int Version { get; set; } = 1;

	public RoadBase Base { get; set; }

	public RoadPartLook Asphalt { get; set; } = new RoadPartLook();

	public RoadPartLook Sidewalk { get; set; } = new RoadPartLook
	{
		Color = "#8a8782"
	};

	public RoadPartLook Dirt { get; set; } = new RoadPartLook
	{
		Color = "#7a6a55"
	};

	public RoadMarkingsLook Markings { get; set; } = new RoadMarkingsLook();

	public Dictionary<string, RoadPartLook> PartGroups { get; set; } = new Dictionary<string, RoadPartLook>();

	public Dictionary<string, RoadMarkingsLook> MarkingGroups { get; set; } = new Dictionary<string, RoadMarkingsLook>();

	private bool MarkingsTouched
	{
		get
		{
			if (!Touched(Markings.Yellow))
			{
				return Touched(Markings.White);
			}
			return true;
		}
	}

	public bool Any
	{
		get
		{
			if (!Asphalt.Enabled && !Sidewalk.Enabled && !Dirt.Enabled && !MarkingsTouched && !PartGroups.Values.Any((RoadPartLook p) => p?.Enabled ?? false))
			{
				return MarkingGroups.Values.Any((RoadMarkingsLook m) => m != null && (Touched(m.Yellow) || Touched(m.White)));
			}
			return true;
		}
	}

	public RoadPartLook Part(RoadPart part)
	{
		return part switch
		{
			RoadPart.Asphalt => Asphalt, 
			RoadPart.Sidewalk => Sidewalk, 
			RoadPart.Dirt => Dirt, 
			_ => throw new ArgumentOutOfRangeException("part"), 
		};
	}

	public RoadsLook ForSheet(RoadPart part, string family)
	{
		if (PartGroups.Count == 0 && MarkingGroups.Count == 0)
		{
			return this;
		}
		RoadsLook roadsLook = new RoadsLook
		{
			Version = Version,
			Base = Base,
			Asphalt = Asphalt,
			Sidewalk = Sidewalk,
			Dirt = Dirt,
			Markings = Markings
		};
		if (part != RoadPart.Markings && PartGroups.TryGetValue(RoadGroups.Key(part, RoadGroups.Of(part, family)), out RoadPartLook value) && value != null)
		{
			switch (part)
			{
			case RoadPart.Asphalt:
				roadsLook.Asphalt = value;
				break;
			case RoadPart.Sidewalk:
				roadsLook.Sidewalk = value;
				break;
			default:
				roadsLook.Dirt = value;
				break;
			}
		}
		if (MarkingGroups.TryGetValue(RoadGroups.MarkingOf(part, family), out RoadMarkingsLook value2) && value2 != null)
		{
			roadsLook.Markings = new RoadMarkingsLook
			{
				Yellow = value2.Yellow,
				White = value2.White,
				KerbsFollow = Markings.KerbsFollow
			};
		}
		return roadsLook;
	}

	public bool Touches(RoadPart part, bool far)
	{
		if (part == RoadPart.Markings)
		{
			return MarkingsTouched;
		}
		RoadPartLook roadPartLook = Part(part);
		if (!roadPartLook.Enabled || (far && !roadPartLook.Far))
		{
			return MarkingsTouchedInSheets(part);
		}
		return true;
	}

	private bool MarkingsTouchedInSheets(RoadPart part)
	{
		return part switch
		{
			RoadPart.Asphalt => MarkingsTouched, 
			RoadPart.Sidewalk => Markings.KerbsFollow && Touched(Markings.Yellow), 
			_ => false, 
		};
	}

	private static bool Touched(RoadMarkingLook m)
	{
		if (!m.Hide && m.Color == null)
		{
			return Math.Abs(m.Brightness) > 0.001;
		}
		return true;
	}

	public string ToJson()
	{
		return JsonSerializer.Serialize(this, Json);
	}

	public static RoadsLook FromJson(string json)
	{
		return JsonSerializer.Deserialize<RoadsLook>(json, Json) ?? throw new InvalidOperationException("вид дорог не прочитан");
	}

	public string Hash()
	{
		RoadsLook roadsLook = FromJson(ToJson());
		roadsLook.Base = RoadBase.Game;
		roadsLook.PartGroups = roadsLook.PartGroups.OrderBy((KeyValuePair<string, RoadPartLook> kv) => kv.Key, StringComparer.Ordinal).ToDictionary((KeyValuePair<string, RoadPartLook> kv) => kv.Key, (KeyValuePair<string, RoadPartLook> kv) => kv.Value);
		roadsLook.MarkingGroups = roadsLook.MarkingGroups.OrderBy((KeyValuePair<string, RoadMarkingsLook> kv) => kv.Key, StringComparer.Ordinal).ToDictionary((KeyValuePair<string, RoadMarkingsLook> kv) => kv.Key, (KeyValuePair<string, RoadMarkingsLook> kv) => kv.Value);
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(roadsLook.ToJson()))).Substring(0, 16).ToLowerInvariant();
	}

	public IEnumerable<string> ImageIds()
	{
		foreach (RoadPartLook item in new RoadPartLook[3] { Asphalt, Sidewalk, Dirt }.Concat(PartGroups.Values.Where((RoadPartLook v) => v != null)))
		{
			bool flag = item.Enabled;
			if (flag)
			{
				RoadFillMode mode = item.Mode;
				bool flag2 = (uint)(mode - 2) <= 1u;
				flag = flag2;
			}
			if (flag && !string.IsNullOrEmpty(item.ImageId))
			{
				yield return item.ImageId;
			}
		}
	}

	public static (double R, double G, double B) ParseColor(string? hex)
	{
		string text = (hex ?? "").Trim().TrimStart('#');
		if (text.Length == 3)
		{
			text = string.Concat(text[0], text[0], text[1], text[1], text[2], text[2]);
		}
		if (text.Length != 6 || !int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result))
		{
			throw new FormatException("цвет «" + hex + "» не в виде #rrggbb");
		}
		return (R: (double)((result >> 16) & 0xFF) / 255.0, G: (double)((result >> 8) & 0xFF) / 255.0, B: (double)(result & 0xFF) / 255.0);
	}
}
