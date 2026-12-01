using System;
using System.Globalization;

namespace MiamiGraphics.Core.Services;

public sealed record MinimapBorder(bool Enabled = false, string Style = "solid", string Color = "#FFFFFF", string Fill = "flat", string? Color2 = null, string? Color3 = null, double Angle = 0.0, double Width = 1.0, int Opacity = 100, MinimapBorderSides? Sides = null, double Offset = 0.0, double Radius = 0.0, double Gap = 1.0, double Dash = 4.0, double CornerLength = 0.25, bool Shadow = false, string Anim = "none", double AnimSpeed = 1.0, string? AnimColor = null, bool LowHpPulse = false, string? LowHpColor = null, bool DamageFlash = false, bool WantedFlash = false, string Layer = "under", bool SkipUnderBar = true)
{
	public static readonly string[] Styles = new string[6] { "solid", "double", "dashed", "dotted", "corners", "soft" };

	public static readonly string[] Fills = new string[3] { "flat", "gradient", "rainbow" };

	public static readonly string[] Anims = new string[7] { "none", "pulse", "breathe", "blink", "flow", "shimmer", "runner" };

	private static double C(double v, double lo, double hi, double def)
	{
		if (!double.IsFinite(v))
		{
			return def;
		}
		return Math.Clamp(v, lo, hi);
	}

	private static string? Hex(string? h)
	{
		if (string.IsNullOrWhiteSpace(h))
		{
			return null;
		}
		string text = h.Trim().TrimStart('#');
		if (text.Length != 6 || !int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var _))
		{
			return null;
		}
		return "#" + text.ToUpperInvariant();
	}

	public MinimapBorder Normalize()
	{
		string style = ((Array.IndexOf(Styles, Style) >= 0) ? Style : "solid");
		string text = ((Array.IndexOf(Fills, Fill) >= 0) ? Fill : "flat");
		string text2 = ((Array.IndexOf(Anims, Anim) >= 0) ? Anim : "none");
		if (text2 == "flow" && text == "flat")
		{
			text = "gradient";
		}
		return this with
		{
			Style = style,
			Fill = text,
			Color = (Hex(Color) ?? "#FFFFFF"),
			Color2 = Hex(Color2),
			Color3 = Hex(Color3),
			Angle = (double.IsFinite(Angle) ? ((Angle % 360.0 + 360.0) % 360.0) : 0.0),
			Width = C(Width, 0.33, 4.0, 1.0),
			Opacity = Math.Clamp(Opacity, 10, 100),
			Sides = (Sides ?? new MinimapBorderSides()),
			Offset = C(Offset, -3.0, 4.0, 0.0),
			Radius = C(Radius, 0.0, 12.0, 0.0),
			Gap = C(Gap, 0.33, 4.0, 1.0),
			Dash = C(Dash, 1.0, 12.0, 4.0),
			CornerLength = C(CornerLength, 0.1, 0.5, 0.25),
			Anim = text2,
			AnimSpeed = C(AnimSpeed, 0.25, 3.0, 1.0),
			AnimColor = Hex(AnimColor),
			LowHpColor = Hex(LowHpColor),
			Layer = ((Layer == "over") ? "over" : "under")
		};
	}
}
