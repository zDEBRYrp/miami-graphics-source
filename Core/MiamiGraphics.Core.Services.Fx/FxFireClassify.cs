using System;
using System.Linq;
using System.Xml;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxFireClassify
{
	private static readonly string[] FireWords = new string[8] { "fireball", "ptfx_fire", "flipbook_fire", "fire_tail", "ribbon_fire", "candle_flame", "afterburner", "flame" };

	private static readonly string[] SparkWords = new string[7] { "ember", "spark", "muzzle_core", "starburst", "ptfx_star", "flare", "cinder" };

	private static readonly string[] GlowWords = new string[1] { "glow" };

	private static readonly string[] SmokeWords = new string[8] { "smoke", "steam", "mist", "cig_", "wispy", "dust", "cloud", "spikes" };

	private static readonly string[] DebrisWords = new string[6] { "debris", "rubble", "glass", "ash", "shard", "grey_square" };

	public static bool IsColouredSheet(string texture)
	{
		string text = texture.ToLowerInvariant();
		if (!text.Contains("fireball") && !text.StartsWith("ptfx_fire", StringComparison.Ordinal) && !text.Contains("flipbook_fire") && !text.Contains("fire_tail") && !text.Contains("ribbon_fire") && !text.Contains("ember") && !text.Contains("muzzle_core") && !(text == "ptfx_sparks") && !text.Contains("sparks_arcing") && !text.Contains("afterburner"))
		{
			return text.Contains("candle_flame");
		}
		return true;
	}

	public static string Of(string? texture, bool hasLight, bool hasModel)
	{
		string t = (texture ?? "").ToLowerInvariant();
		if (hasModel && !Any(t, FireWords) && !Any(t, SmokeWords))
		{
			return "debris";
		}
		if (Any(t, FireWords))
		{
			return "fire";
		}
		if (Any(t, SparkWords))
		{
			return "sparks";
		}
		if (hasLight || Any(t, GlowWords))
		{
			return "glow";
		}
		if (Any(t, DebrisWords))
		{
			return "debris";
		}
		if (Any(t, SmokeWords))
		{
			return "smoke";
		}
		return "debris";
	}

	private static bool Any(string t, string[] words)
	{
		return words.Any((string w) => t.Contains(w, StringComparison.Ordinal));
	}

	public static string? DiffuseOf(XmlNode particle)
	{
		foreach (XmlElement item in particle.SelectNodes("ShaderVars/Item"))
		{
			if ((item.SelectSingleNode("Type") as XmlElement)?.GetAttribute("value") != "Texture")
			{
				continue;
			}
			string text = item.SelectSingleNode("Name")?.InnerText ?? "";
			if (!text.Contains("normal", StringComparison.OrdinalIgnoreCase) && !text.Contains("refract", StringComparison.OrdinalIgnoreCase))
			{
				string text2 = item.SelectSingleNode("TextureName")?.InnerText;
				if (!string.IsNullOrWhiteSpace(text2))
				{
					return text2.Trim();
				}
			}
		}
		return null;
	}

	public static bool HasLight(XmlNode particle)
	{
		return FxControls.Behaviour(particle, "Light") != null;
	}

	public static bool HasModel(XmlNode particle)
	{
		return particle.SelectNodes("Drawables/Item").Count > 0;
	}
}
