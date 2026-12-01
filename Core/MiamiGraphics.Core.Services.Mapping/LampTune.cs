using System;
using System.Collections.Generic;
using System.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Arena;

namespace MiamiGraphics.Core.Services.Mapping;

public static class LampTune
{
	public const uint FlagShadowAny = 64u;

	public const uint FlagShadowStatic = 128u;

	public const uint FlagShadowDynamic = 256u;

	public const uint FlagShadowHigh = 1048576u;

	public const uint FlagShadowLow = 2097152u;

	public const uint FlagShadowIfPossible = 16777216u;

	public const uint ShadowFlags = 19923392u;

	public const uint FlagDrawVolume = 4096u;

	public const uint FlagCoronaOnly = 32768u;

	public const uint HoursMask = 16777215u;

	public const double BeamReferenceIntensity = 32.0;

	public static uint HoursOf(int from, int to)
	{
		from = (from % 24 + 24) % 24;
		to = (to % 24 + 24) % 24;
		if (from == to)
		{
			return 16777215u;
		}
		uint num = 0u;
		for (int num2 = from; num2 != to; num2 = (num2 + 1) % 24)
		{
			num |= (uint)(1 << num2);
		}
		return num;
	}

	public static double Compensation(double falloff0, double exponent0, double falloff1, double exponent1)
	{
		double d = 0.5 * Math.Min(falloff0, falloff1);
		double num = F(falloff0, exponent0);
		double num2 = F(falloff1, exponent1);
		if (!(num > 1E-09) || !(num2 > 1E-09))
		{
			return 1.0;
		}
		return Math.Clamp(num / num2, 0.1, 10.0);
		double F(double r, double n)
		{
			if (r <= 0.001)
			{
				return 0.0;
			}
			double num3 = Math.Min(d / r, 0.999);
			return (1.0 - num3 * num3) / (0.669 + n * num3 * num3);
		}
	}

	public static (byte r, byte g, byte b)? ColorFor(LampRecipe r, string? group, string? model = null)
	{
		if (group != null && r.GroupColors != null && r.GroupColors.TryGetValue(group, out string value) && !string.IsNullOrWhiteSpace(value))
		{
			return ArenaBuilder.ParseHex(value);
		}
		if (r.Rainbow && !string.IsNullOrWhiteSpace(model))
		{
			return LampRecipeGuard.RainbowColour(model);
		}
		return ArenaBuilder.ParseHex(r.Color);
	}

	public static bool TouchesLights(LampRecipe r)
	{
		if (string.IsNullOrWhiteSpace(r.Color) && !r.Rainbow)
		{
			Dictionary<string, string?>? groupColors = r.GroupColors;
			if ((groupColors == null || !groupColors.Values.Any((string c) => !string.IsNullOrWhiteSpace(c))) && !(Math.Abs(r.Intensity - 1.0) > 0.001) && !(Math.Abs(r.Range - 1.0) > 0.001) && !(Math.Abs(r.Cone - 1.0) > 0.001) && !(Math.Abs(r.Softness - 1.0) > 0.001) && !(r.Beam > 0.001) && !(Math.Abs(r.Corona - 1.0) > 0.001))
			{
				double? glareSize = r.GlareSize;
				if (glareSize.HasValue)
				{
					double valueOrDefault = glareSize.GetValueOrDefault();
					if (Math.Abs(valueOrDefault - 1.0) > 0.001)
					{
						goto IL_016d;
					}
				}
				if (r.Glare && !r.Off && r.Hours == null && r.Flicker == null)
				{
					return r.Fps;
				}
			}
		}
		goto IL_016d;
		IL_016d:
		return true;
	}

	public static void Apply(LightAttributes l, string model, LampRecipe r)
	{
		string text = LampFamilies.GroupOf(model);
		bool flag = (l.Flags & 0x8000) != 0;
		(byte, byte, byte)? tuple = ColorFor(r, text, model);
		if (tuple.HasValue)
		{
			(byte, byte, byte) valueOrDefault = tuple.GetValueOrDefault();
			(l.ColorR, l.ColorG, l.ColorB) = valueOrDefault;
			(l.VolumeOuterColorR, l.VolumeOuterColorG, l.VolumeOuterColorB) = valueOrDefault;
		}
		if (r.Off)
		{
			l.Intensity = 0f;
			l.CoronaIntensity = 0f;
			l.Flags &= 4294963199u;
			return;
		}
		double num = l.Falloff;
		double num2 = l.FalloffExponent;
		double num3 = num;
		double num4 = num2;
		if (!flag)
		{
			num3 = Math.Clamp(num * r.Range, 0.5, 120.0);
			num4 = Math.Clamp(num2 * r.Softness, 1.0, 256.0);
			l.Falloff = (float)num3;
			l.FalloffExponent = (float)num4;
			if (l.Type == LightType.Spot && Math.Abs(r.Cone - 1.0) > 0.001)
			{
				l.ConeOuterAngle = (float)Math.Clamp((double)l.ConeOuterAngle * r.Cone, 5.0, 89.0);
				l.ConeInnerAngle = (float)Math.Clamp((double)l.ConeInnerAngle * r.Cone, 0.0, l.ConeOuterAngle);
			}
		}
		double num5 = (flag ? 1.0 : Compensation(num, num2, num3, num4));
		l.Intensity = (float)Math.Clamp((double)l.Intensity * r.Intensity * num5, 0.0, 256.0);
		if (!r.Glare)
		{
			l.CoronaIntensity = 0f;
		}
		else
		{
			l.CoronaIntensity = (float)Math.Clamp((double)l.CoronaIntensity * Math.Max(r.Corona, 0.0), 0.0, 20.0);
			l.CoronaSize = (float)Math.Clamp((double)l.CoronaSize * Math.Max(r.GlareSize ?? r.Corona, 0.0), 0.0, 20.0);
		}
		if (r.Beam > 0.001 && !flag && !r.Fps)
		{
			l.Flags |= 4096u;
			double num6 = Math.Max(l.Intensity, 0.5);
			l.VolumeIntensity = (float)Math.Clamp(r.Beam * Math.Pow(32.0 / num6, 2.0), 0.0, 20.0);
			double? beamWidth = r.BeamWidth;
			float volumeSizeScale;
			if (beamWidth.HasValue)
			{
				double valueOrDefault2 = beamWidth.GetValueOrDefault();
				volumeSizeScale = (float)Math.Clamp(valueOrDefault2, 0.1, 2.0);
			}
			else
			{
				volumeSizeScale = Math.Max(1f, l.VolumeSizeScale);
			}
			l.VolumeSizeScale = volumeSizeScale;
		}
		if (r.Fps)
		{
			l.Flags &= 4275039807u;
		}
		LampHours hours = r.Hours;
		if (hours != null)
		{
			l.TimeFlags = (l.TimeFlags & 0xFF000000u) | HoursOf(hours.From, hours.To);
		}
		LampFlicker flicker = r.Flicker;
		if (flicker != null && LampFamilies.Flicker.TryGetValue(flicker.Level ?? "", out IReadOnlyList<string> value) && value.Contains(model, StringComparer.OrdinalIgnoreCase) && !flag)
		{
			l.Flashiness = (byte)((flicker.Kind == "random") ? 1 : 19);
		}
	}
}
