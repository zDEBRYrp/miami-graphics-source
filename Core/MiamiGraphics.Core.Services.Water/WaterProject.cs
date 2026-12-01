using System;
using System.Globalization;

namespace MiamiGraphics.Core.Services.Water;

public sealed record WaterProject(WaterLook Sea, WaterLook Lakes, WaterLook Swamp, bool Cayo, double WaveHeight, double? WaveDirection, double Calm, double? Refraction, double Ripple, double OceanFoam, double BoatFoam, double Specular, double Reflection)
{
	public static WaterProject Base => new WaterProject(GameLook, GameLook with
	{
		Color = "#3f5f64"
	}, GameLook with
	{
		Color = "#686160"
	}, Cayo: true, 1.0, null, 1.0, null, 1.0, 1.0, 1.0, 1.0, 1.0);

	public bool PaintsColor
	{
		get
		{
			if (!(Sea.Mode != "game") && !(Lakes.Mode != "game"))
			{
				return Swamp.Mode != "game";
			}
			return true;
		}
	}

	public bool EditsQuads
	{
		get
		{
			if (!Sea.Alpha.HasValue && !Lakes.Alpha.HasValue && !Swamp.Alpha.HasValue && One(WaveHeight) && !WaveDirection.HasValue)
			{
				return !One(Calm);
			}
			return true;
		}
	}

	public bool EditsTune
	{
		get
		{
			if (!Refraction.HasValue && One(Ripple) && One(OceanFoam) && One(BoatFoam))
			{
				return Sea.Mode != "game";
			}
			return true;
		}
	}

	public bool EditsTimecycle
	{
		get
		{
			if (One(Specular))
			{
				return !One(Reflection);
			}
			return true;
		}
	}

	public bool IsBase
	{
		get
		{
			if (!PaintsColor && !EditsQuads && !EditsTune)
			{
				return !EditsTimecycle;
			}
			return false;
		}
	}

	public const int MinAlpha = 1;

	public const int MaxAlpha = 160;

	public const double MaxMult = 3.0;

	public const double MaxReflection = 2.0;

	public static readonly WaterLook GameLook = new WaterLook("game", "#1a5565", 1.0, null);

	public WaterLook Of(WaterBody body)
	{
		return body switch
		{
			WaterBody.Lakes => Lakes, 
			WaterBody.Swamp => Swamp, 
			_ => Sea, 
		};
	}

	public WaterProject Normalized()
	{
		double? waveDirection = WaveDirection;
		double? num;
		if (waveDirection.HasValue)
		{
			double valueOrDefault = waveDirection.GetValueOrDefault();
			if (double.IsFinite(valueOrDefault))
			{
				num = Math.Round((valueOrDefault % 360.0 + 360.0) % 360.0, 1);
				goto IL_0057;
			}
		}
		num = null;
		goto IL_0057;
		IL_0057:
		double? waveDirection2 = num;
		waveDirection = Refraction;
		double? num2;
		if (waveDirection.HasValue)
		{
			double valueOrDefault2 = waveDirection.GetValueOrDefault();
			if (double.IsFinite(valueOrDefault2))
			{
				num2 = Math.Round(Math.Clamp(valueOrDefault2, 0.0, 1.0), 3);
				goto IL_00a8;
			}
		}
		num2 = null;
		goto IL_00a8;
		IL_00a8:
		double? refraction = num2;
		return new WaterProject(L(Sea), L(Lakes), L(Swamp), Cayo, M(WaveHeight, 3.0), waveDirection2, M(Calm, 3.0), refraction, M(Ripple, 3.0), M(OceanFoam, 3.0), M(BoatFoam, 3.0), M(Specular, 3.0), M(Reflection, 2.0));
		static WaterLook L(WaterLook? l)
		{
			if ((object)l == null)
			{
				l = GameLook;
			}
			string mode = l.Mode;
			bool flag = ((mode == "tint" || mode == "fill") ? true : false);
			string mode2 = (flag ? l.Mode : "game");
			(byte, byte, byte)? tuple = ParseColor(l.Color);
			string text;
			if (tuple.HasValue)
			{
				(byte, byte, byte) valueOrDefault3 = tuple.GetValueOrDefault();
				text = $"#{valueOrDefault3.Item1:x2}{valueOrDefault3.Item2:x2}{valueOrDefault3.Item3:x2}";
			}
			else
			{
				text = GameLook.Color;
			}
			string color = text;
			double strength = (double.IsFinite(l.Strength) ? Math.Round(Math.Clamp(l.Strength, 0.0, 1.0), 3) : 1.0);
			int? alpha = l.Alpha;
			int? num3;
			if (alpha.HasValue)
			{
				int valueOrDefault4 = alpha.GetValueOrDefault();
				num3 = Math.Clamp(valueOrDefault4, 1, 160);
			}
			else
			{
				num3 = null;
			}
			int? alpha2 = num3;
			return new WaterLook(mode2, color, strength, alpha2);
		}
		static double M(double v, double max)
		{
			if (!double.IsFinite(v))
			{
				return 1.0;
			}
			return Math.Round(Math.Clamp(v, 0.0, max), 3);
		}
	}

	private static bool One(double v)
	{
		return Math.Abs(v - 1.0) < 0.001;
	}

	public static (byte R, byte G, byte B)? ParseColor(string? hex)
	{
		string text = (hex ?? "").Trim().TrimStart('#');
		if (text.Length != 6 || !uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result))
		{
			return null;
		}
		return ((byte)(result >> 16), (byte)(result >> 8), (byte)result);
	}

	public static double VisibilityMetres(int alpha)
	{
		double num = 78.433 * Math.Pow((double)Math.Clamp(alpha, 1, 255) / 255.0, 2.0);
		return Math.Log2(10.0) / num;
	}
}
