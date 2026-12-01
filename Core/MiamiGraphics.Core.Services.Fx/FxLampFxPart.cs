using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxLampFxPart
{
	public static readonly IReadOnlyList<string> Sprites = new string[4] { "snow", "sakura", "butterfly", "image" };

	public static readonly IReadOnlyList<string> Motions = new string[3] { "fall", "circle", "float" };

	public static readonly (double Min, double Max) CountRange = (Min: 0.25, Max: 3.0);

	public static readonly (double Min, double Max) SizeRange = (Min: 0.25, Max: 3.0);

	private static readonly JsonSerializerOptions Opts = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true
	};

	[JsonPropertyName("sprite")]
	public string Sprite { get; set; } = "snow";

	[JsonPropertyName("motion")]
	public string? Motion { get; set; }

	[JsonPropertyName("colour")]
	public string? Colour { get; set; }

	[JsonPropertyName("count")]
	public double Count { get; set; } = 1.0;

	[JsonPropertyName("size")]
	public double Size { get; set; } = 1.0;

	[JsonPropertyName("image")]
	public string? Image { get; set; }

	public static FxLampFxPart? Parse(string? json)
	{
		if (string.IsNullOrWhiteSpace(json))
		{
			return null;
		}
		try
		{
			return Normalize(JsonSerializer.Deserialize<FxLampFxPart>(json, Opts));
		}
		catch
		{
			return null;
		}
	}

	public static FxLampFxPart? Normalize(FxLampFxPart? p)
	{
		if (p == null)
		{
			return null;
		}
		string text = (p.Sprite ?? "").Trim().ToLowerInvariant();
		string text2 = (p.Motion ?? "").Trim().ToLowerInvariant();
		if (!Sprites.Contains(text))
		{
			return null;
		}
		if (!Motions.Contains(text2))
		{
			text2 = DefaultMotion(text);
		}
		string text3 = ((text == "image") ? (p.Image ?? "").Trim().ToLowerInvariant() : null);
		if (text == "image" && (text3 == null || text3.Length != 64 || !text3.All(Uri.IsHexDigit)))
		{
			return null;
		}
		string colour = ((p.Colour != null && Regex.IsMatch(p.Colour.Trim(), "^#[0-9a-fA-F]{6}$")) ? p.Colour.Trim().ToLowerInvariant() : null);
		return new FxLampFxPart
		{
			Sprite = text,
			Motion = text2,
			Colour = colour,
			Image = text3,
			Count = Clamp(p.Count, CountRange),
			Size = Clamp(p.Size, SizeRange)
		};
	}

	public static string DefaultMotion(string sprite)
	{
		if (!(sprite == "butterfly"))
		{
			return "fall";
		}
		return "circle";
	}

	private static double Clamp(double v, (double Min, double Max) r)
	{
		if (!double.IsFinite(v))
		{
			return 1.0;
		}
		return Math.Round(Math.Clamp(v, r.Min, r.Max), 3);
	}

	public string Json()
	{
		StringBuilder stringBuilder = new StringBuilder("{");
		stringBuilder.Append("\"sprite\":\"").Append(Sprite).Append("\",\"motion\":\"")
			.Append(Motion)
			.Append('"');
		if (Colour != null)
		{
			stringBuilder.Append(",\"colour\":\"").Append(Colour).Append('"');
		}
		stringBuilder.Append(",\"count\":").Append(Count.ToString("0.###", CultureInfo.InvariantCulture));
		stringBuilder.Append(",\"size\":").Append(Size.ToString("0.###", CultureInfo.InvariantCulture));
		if (Image != null)
		{
			stringBuilder.Append(",\"image\":\"").Append(Image).Append('"');
		}
		return stringBuilder.Append('}').ToString();
	}
}
