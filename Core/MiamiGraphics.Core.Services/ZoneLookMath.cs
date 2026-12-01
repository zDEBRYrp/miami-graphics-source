using System;
using CodeWalker.GameFiles;
using SharpDX;

namespace MiamiGraphics.Core.Services;

public static class ZoneLookMath
{
	public const double MaxGlow = 20.0;

	public static double? NormOpacity(double? o)
	{
		if (o.HasValue)
		{
			double valueOrDefault = o.GetValueOrDefault();
			if (double.IsFinite(valueOrDefault))
			{
				valueOrDefault = Math.Round(Math.Clamp(valueOrDefault, 0.0, 100.0), 1);
				if (CaptZonesPaint.AlphaOf(valueOrDefault) != 255)
				{
					return valueOrDefault;
				}
				return null;
			}
		}
		return null;
	}

	public static double? NormGlow(double? g, double packGlow)
	{
		if (g.HasValue)
		{
			double valueOrDefault = g.GetValueOrDefault();
			if (double.IsFinite(valueOrDefault))
			{
				valueOrDefault = Math.Round(Math.Clamp(valueOrDefault, 0.0, 20.0), 1);
				if (!(Math.Abs(valueOrDefault - packGlow) < 0.001))
				{
					return valueOrDefault;
				}
				return null;
			}
		}
		return null;
	}

	public static byte AlphaOf(double? opacity)
	{
		int num;
		if (opacity.HasValue)
		{
			double valueOrDefault = opacity.GetValueOrDefault();
			num = CaptZonesPaint.AlphaOf(valueOrDefault);
		}
		else
		{
			num = 255;
		}
		return (byte)num;
	}

	public static bool SetGlow(YdrFile ydr, float glow)
	{
		bool result = false;
		ShaderFX[] array = ydr.Drawable?.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		for (int i = 0; i < array.Length; i++)
		{
			ShaderParametersBlock shaderParametersBlock = array[i]?.ParametersList;
			if (shaderParametersBlock?.Parameters == null || shaderParametersBlock.Hashes == null)
			{
				continue;
			}
			for (int j = 0; j < shaderParametersBlock.Parameters.Length; j++)
			{
				if (shaderParametersBlock.Hashes[j].ToString().Equals("emissivemultiplier", StringComparison.OrdinalIgnoreCase) && shaderParametersBlock.Parameters[j]?.Data is Vector4 vector)
				{
					shaderParametersBlock.Parameters[j].Data = new Vector4(glow, vector.Y, vector.Z, vector.W);
					result = true;
				}
			}
		}
		return result;
	}

	public static float? ReadGlow(YdrFile ydr)
	{
		ShaderFX[] array = ydr.Drawable?.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		for (int i = 0; i < array.Length; i++)
		{
			ShaderParametersBlock shaderParametersBlock = array[i]?.ParametersList;
			if (shaderParametersBlock?.Parameters == null || shaderParametersBlock.Hashes == null)
			{
				continue;
			}
			for (int j = 0; j < shaderParametersBlock.Parameters.Length; j++)
			{
				if (shaderParametersBlock.Hashes[j].ToString().Equals("emissivemultiplier", StringComparison.OrdinalIgnoreCase) && shaderParametersBlock.Parameters[j]?.Data is Vector4 vector)
				{
					return vector.X;
				}
			}
		}
		return null;
	}
}
