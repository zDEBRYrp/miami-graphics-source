using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Water;

public static class WaterTuneFile
{
	public sealed record Tune(uint WaterColor, double RippleScale, double OceanFoamScale, double RefractionBlend, double DisturbFoamScale, double SpecularFalloff, float FogMinX, float FogMinY, float FogMaxX, float FogMaxY);

	public const string MainPath = "common/data/watertune.xml";

	public const string MainCommonPath = "data/watertune.xml";

	public const string CayoPath = "common/data/watertune_heistisland.xml";

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private static readonly Regex Color = new Regex("(<WaterColor\\s+value\\s*=\\s*\")0x([0-9A-Fa-f]{8})(\")", RegexOptions.CultureInvariant);

	private static Regex Value(string tag)
	{
		return new Regex("(<" + tag + "\\s+value\\s*=\\s*\")([^\"]*)(\")", RegexOptions.CultureInvariant);
	}

	private static Regex Xy(string tag)
	{
		return new Regex("<" + tag + "\\s+x\\s*=\\s*\"([^\"]*)\"\\s+y\\s*=\\s*\"([^\"]*)\"", RegexOptions.CultureInvariant);
	}

	private static double Num(string s, string tag, double fallback)
	{
		Match match = Value(tag).Match(s);
		if (!match.Success || !double.TryParse(match.Groups[2].Value.Trim(), NumberStyles.Float, Inv, out var result))
		{
			return fallback;
		}
		return result;
	}

	private static (float X, float Y) Pair(string s, string tag, (float, float) fallback)
	{
		Match match = Xy(tag).Match(s);
		if (!match.Success || !float.TryParse(match.Groups[1].Value, NumberStyles.Float, Inv, out var result) || !float.TryParse(match.Groups[2].Value, NumberStyles.Float, Inv, out var result2))
		{
			return fallback;
		}
		return (X: result, Y: result2);
	}

	public static Tune Read(byte[] xml)
	{
		string text = Encoding.UTF8.GetString(xml);
		if (!text.Contains("<MainWaterTune", StringComparison.OrdinalIgnoreCase))
		{
			throw new FormatException("watertune.xml: нет MainWaterTune");
		}
		uint waterColor = 436214044u;
		Match match = Color.Match(text);
		if (match != null && match.Success)
		{
			waterColor = uint.Parse(match.Groups[2].Value, NumberStyles.HexNumber, Inv);
		}
		(float, float) tuple = Pair(text, "FogMin", (-4000f, -4000f));
		(float, float) tuple2 = Pair(text, "FogMax", (4500f, 8000f));
		return new Tune(waterColor, Num(text, "RippleScale", 0.04), Num(text, "OceanFoamScale", 0.05), Num(text, "RefractionBlend", 0.7), Num(text, "DisturbFoamScale", 0.05), Num(text, "SpecularFalloff", 1118.0), tuple.Item1, tuple.Item2, tuple2.Item1, tuple2.Item2);
	}

	private static string Set(string s, string tag, double v)
	{
		return Value(tag).Replace(s, (Match m) => m.Groups[1].Value + v.ToString("0.000000", Inv) + m.Groups[3].Value, 1);
	}

	public static byte[] Apply(byte[] baseXml, WaterProject p, WaterFogPaint.BodyRefs refs)
	{
		p = p.Normalized();
		string text = Encoding.UTF8.GetString(baseXml);
		Tune tune = Read(baseXml);
		string text2 = text;
		if (p.Sea.Mode != "game")
		{
			(byte R, byte G, byte B) tuple = WaterFogPaint.Recolor((R: (byte)((tune.WaterColor >> 16) & 0xFF), G: (byte)((tune.WaterColor >> 8) & 0xFF), B: (byte)(tune.WaterColor & 0xFF)), p.Sea, refs.Sea);
			byte item = tuple.R;
			byte item2 = tuple.G;
			byte item3 = tuple.B;
			uint color = (tune.WaterColor & 0xFF000000u) | (uint)(item << 16) | (uint)(item2 << 8) | item3;
			text2 = Color.Replace(text2, (Match m) => m.Groups[1].Value + "0x" + color.ToString("X8", Inv) + m.Groups[3].Value, 1);
		}
		double? refraction = p.Refraction;
		if (refraction.HasValue)
		{
			double valueOrDefault = refraction.GetValueOrDefault();
			text2 = Set(text2, "RefractionBlend", valueOrDefault);
		}
		if (Math.Abs(p.Ripple - 1.0) > 0.001)
		{
			text2 = Set(text2, "RippleScale", tune.RippleScale * p.Ripple);
		}
		if (Math.Abs(p.OceanFoam - 1.0) > 0.001)
		{
			text2 = Set(text2, "OceanFoamScale", tune.OceanFoamScale * p.OceanFoam);
		}
		if (Math.Abs(p.BoatFoam - 1.0) > 0.001)
		{
			text2 = Set(text2, "DisturbFoamScale", tune.DisturbFoamScale * p.BoatFoam);
		}
		if (!(text2 == text))
		{
			return Encoding.UTF8.GetBytes(text2);
		}
		return baseXml;
	}
}
