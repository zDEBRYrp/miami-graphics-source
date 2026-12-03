using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Sky;

public sealed class SkyEditorSettings
{
	private static readonly Regex HexRx = new Regex("^#[0-9a-fA-F]{6}$", RegexOptions.Compiled);

	[JsonPropertyName("clouds")]
	public SkyCloudsSettings Clouds { get; set; } = new SkyCloudsSettings();

	[JsonPropertyName("moon")]
	public SkyMoonSettings Moon { get; set; } = new SkyMoonSettings();

	[JsonPropertyName("rainbow")]
	public SkyRainbowSettings Rainbow { get; set; } = new SkyRainbowSettings();

	[JsonPropertyName("comet")]
	public SkyCometSettings Comet { get; set; } = new SkyCometSettings();

	[JsonIgnore]
	public bool IsNeutral
	{
		get
		{
			if (Clouds.IsNeutral && Moon.IsNeutral && !Rainbow.On)
			{
				return !Comet.On;
			}
			return false;
		}
	}

	[JsonIgnore]
	public bool HasObjects
	{
		get
		{
			if (!Rainbow.On)
			{
				return Comet.On;
			}
			return true;
		}
	}

	public static SkyEditorSettings Parse(string? json)
	{
		if (string.IsNullOrWhiteSpace(json))
		{
			return new SkyEditorSettings();
		}
		JsonDocument jsonDocument;
		try
		{
			jsonDocument = JsonDocument.Parse(json);
		}
		catch (JsonException)
		{
			return new SkyEditorSettings();
		}
		using (jsonDocument)
		{
			JsonElement root = jsonDocument.RootElement;
			if (root.ValueKind != JsonValueKind.Object)
			{
				return new SkyEditorSettings();
			}
			JsonElement o = Sec("clouds");
			JsonElement o2 = Sec("moon");
			JsonElement o3 = Sec("rainbow");
			JsonElement o4 = Sec("comet");
			return Normalize(new SkyEditorSettings
			{
				Clouds = new SkyCloudsSettings
				{
					Hat = Str(o, "hat"),
					HatNone = True(o, "hatNone"),
					HatTint = Str(o, "hatTint"),
					Density = Num(o, "density", 1.0),
					DomeTint = Str(o, "domeTint")
				},
				Moon = new SkyMoonSettings
				{
					Size = Num(o2, "size", 1.0),
					Tint = Str(o2, "tint"),
					Brightness = Num(o2, "brightness", 1.0),
					Phase = NumOrNull(o2, "phase")
				},
				Rainbow = new SkyRainbowSettings
				{
					On = True(o3, "on"),
					Schedule = (Str(o3, "schedule") ?? "evening"),
					Hours = Ints(o3, "hours"),
					Brightness = Num(o3, "brightness", 1.0),
					Azimuth = Num(o3, "azimuth", 40.0)
				},
				Comet = new SkyCometSettings
				{
					On = True(o4, "on"),
					Colour = Str(o4, "colour"),
					Tail = Num(o4, "tail", 1.0),
					Brightness = Num(o4, "brightness", 1.0),
					Azimuth = Num(o4, "azimuth", 300.0)
				}
			});
			JsonElement Sec(string n)
			{
				if (!root.TryGetProperty(n, out var value) || value.ValueKind != JsonValueKind.Object)
				{
					return default;
				}
				return value;
			}
		}
		static List<int> Ints(JsonElement jsonElement, string n)
		{
			if (jsonElement.ValueKind != JsonValueKind.Object || !jsonElement.TryGetProperty(n, out var value) || value.ValueKind != JsonValueKind.Array)
			{
				return new List<int>();
			}
			return (from x in value.EnumerateArray()
				where x.ValueKind == JsonValueKind.Number && x.TryGetInt32(out var _)
				select x.GetInt32()).ToList();
		}
		static double Num(JsonElement jsonElement, string n, double d)
		{
			if (jsonElement.ValueKind != JsonValueKind.Object || !jsonElement.TryGetProperty(n, out var value) || value.ValueKind != JsonValueKind.Number)
			{
				return d;
			}
			return value.GetDouble();
		}
		static double? NumOrNull(JsonElement jsonElement, string n)
		{
			if (jsonElement.ValueKind != JsonValueKind.Object || !jsonElement.TryGetProperty(n, out var value) || value.ValueKind != JsonValueKind.Number)
			{
				return null;
			}
			return value.GetDouble();
		}
		static string? Str(JsonElement jsonElement, string n)
		{
			if (jsonElement.ValueKind != JsonValueKind.Object || !jsonElement.TryGetProperty(n, out var value) || value.ValueKind != JsonValueKind.String)
			{
				return null;
			}
			return value.GetString();
		}
		static bool True(JsonElement jsonElement, string n)
		{
			if (jsonElement.ValueKind == JsonValueKind.Object && jsonElement.TryGetProperty(n, out var value))
			{
				return value.ValueKind == JsonValueKind.True;
			}
			return false;
		}
	}

	public string ToJson()
	{
		return JsonSerializer.Serialize(Normalize(this));
	}

	public static SkyEditorSettings Normalize(SkyEditorSettings? s)
	{
		if (s == null)
		{
			s = new SkyEditorSettings();
		}
		SkyCloudsSettings skyCloudsSettings = s.Clouds ?? new SkyCloudsSettings();
		SkyMoonSettings skyMoonSettings = s.Moon ?? new SkyMoonSettings();
		SkyRainbowSettings skyRainbowSettings = s.Rainbow ?? new SkyRainbowSettings();
		SkyCometSettings skyCometSettings = s.Comet ?? new SkyCometSettings();
		SkyEditorSettings skyEditorSettings = new SkyEditorSettings
		{
			Clouds = new SkyCloudsSettings
			{
				HatNone = skyCloudsSettings.HatNone,
				Hat = ((skyCloudsSettings.HatNone || string.IsNullOrWhiteSpace(skyCloudsSettings.Hat)) ? null : skyCloudsSettings.Hat.Trim()),
				HatTint = Hex(skyCloudsSettings.HatTint),
				Density = Clamp(skyCloudsSettings.Density, 0.0, 3.0, 1.0),
				DomeTint = Hex(skyCloudsSettings.DomeTint)
			}
		};
		SkyMoonSettings skyMoonSettings2 = new SkyMoonSettings
		{
			Size = Clamp(skyMoonSettings.Size, 0.25, 3.0, 1.0),
			Tint = Hex(skyMoonSettings.Tint),
			Brightness = Clamp(skyMoonSettings.Brightness, 0.0, 4.0, 1.0)
		};
		double? phase = skyMoonSettings.Phase;
		double? phase2;
		if (phase.HasValue)
		{
			double valueOrDefault = phase.GetValueOrDefault();
			if (double.IsFinite(valueOrDefault))
			{
				phase2 = Math.Round(Math.Clamp(valueOrDefault, 0.0, 1.0), 3);
				goto IL_01a0;
			}
		}
		phase2 = null;
		goto IL_01a0;
		IL_01a0:
		skyMoonSettings2.Phase = phase2;
		skyEditorSettings.Moon = skyMoonSettings2;
		skyEditorSettings.Rainbow = new SkyRainbowSettings
		{
			On = skyRainbowSettings.On,
			Schedule = (Enumerable.Contains(SkyRainbowSettings.Schedules, skyRainbowSettings.Schedule) ? skyRainbowSettings.Schedule : "evening"),
			Hours = (from h in (skyRainbowSettings.Hours ?? new List<int>()).Where((int h) => h >= 0 && h < 24).Distinct()
				orderby h
				select h).ToList(),
			Brightness = Clamp(skyRainbowSettings.Brightness, 0.25, 3.0, 1.0),
			Azimuth = Wrap(skyRainbowSettings.Azimuth, 40.0)
		};
		skyEditorSettings.Comet = new SkyCometSettings
		{
			On = skyCometSettings.On,
			Colour = (Hex(skyCometSettings.Colour) ?? "#bfe3ff"),
			Tail = Clamp(skyCometSettings.Tail, 0.5, 2.0, 1.0),
			Brightness = Clamp(skyCometSettings.Brightness, 0.25, 3.0, 1.0),
			Azimuth = Wrap(skyCometSettings.Azimuth, 300.0)
		};
		return skyEditorSettings;
	}

	private static double Clamp(double v, double min, double max, double fallback)
	{
		if (!double.IsFinite(v))
		{
			return fallback;
		}
		return Math.Round(Math.Clamp(v, min, max), 3);
	}

	private static double Wrap(double v, double fallback)
	{
		if (!double.IsFinite(v))
		{
			return fallback;
		}
		return Math.Round((v % 360.0 + 360.0) % 360.0, 1);
	}

	public static string? Hex(string? v)
	{
		if (v == null || !HexRx.IsMatch(v.Trim()))
		{
			return null;
		}
		string text = v.Trim().ToLowerInvariant();
		if (!(text == "#ffffff"))
		{
			return text;
		}
		return null;
	}
}
