using System;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services;

public sealed record WheelSmokeLook(WheelSmokePart Burnout, WheelSmokePart Drift)
{
	public bool IsStock
	{
		get
		{
			if (Burnout.IsStock)
			{
				return Drift.IsStock;
			}
			return false;
		}
	}

	public static readonly WheelSmokeLook Stock = new WheelSmokeLook(WheelSmokePart.Stock, WheelSmokePart.Stock);

	public const double MinDensity = 0.0;

	public const double MaxDensity = 150.0;

	private static readonly Regex Hex = new Regex("^#?([0-9a-fA-F]{6})$", RegexOptions.Compiled);

	public static string? NormColour(string? hex)
	{
		Match match = Hex.Match((hex ?? "").Trim());
		if (!match.Success)
		{
			return null;
		}
		return "#" + match.Groups[1].Value.ToUpperInvariant();
	}

	public static WheelSmokePart NormPart(WheelSmokePart? p)
	{
		if ((object)p == null)
		{
			return WheelSmokePart.Stock;
		}
		double density = (double.IsFinite(p.Density) ? Math.Round(Math.Clamp(p.Density, 0.0, 150.0)) : 100.0);
		return new WheelSmokePart(NormColour(p.Colour), density);
	}

	public static WheelSmokeLook Normalize(WheelSmokeLook? l)
	{
		if ((object)l != null)
		{
			return new WheelSmokeLook(NormPart(l.Burnout), NormPart(l.Drift));
		}
		return Stock;
	}

	public static string? Serialize(WheelSmokeLook? l)
	{
		WheelSmokeLook wheelSmokeLook = Normalize(l);
		if (!wheelSmokeLook.IsStock)
		{
			return JsonSerializer.Serialize(wheelSmokeLook);
		}
		return null;
	}

	public static WheelSmokeLook Parse(string? json)
	{
		if (string.IsNullOrWhiteSpace(json))
		{
			return Stock;
		}
		try
		{
			return Normalize(JsonSerializer.Deserialize<WheelSmokeLook>(json));
		}
		catch
		{
			return Stock;
		}
	}
}
