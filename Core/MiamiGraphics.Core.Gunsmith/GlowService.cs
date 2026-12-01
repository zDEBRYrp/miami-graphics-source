using System;
using System.Collections.Generic;
using System.Linq;
using CodeWalker.GameFiles;
using SharpDX;

namespace MiamiGraphics.Core.Gunsmith;

public static class GlowService
{
	public const float MinIntensity = 0.5f;

	public const float MaxIntensity = 8f;

	public const float DefaultIntensity = 2f;

	public const int MaxParts = 32;

	public static readonly uint EmissiveName = JenkHash.GenHash("emissive");

	public static readonly uint EmissiveFile = JenkHash.GenHash("emissive.sps");

	public static readonly uint NightName = JenkHash.GenHash("emissivenight");

	public static readonly uint NightFile = JenkHash.GenHash("emissivenight.sps");

	public static byte[] TransformYdr(byte[] bytes, GlowState glow)
	{
		if (glow == null || !glow.Any)
		{
			return null;
		}
		YdrFile ydrFile = new YdrFile();
		ydrFile.Load(bytes);
		if (ApplyToDrawable(ydrFile.Drawable, glow) <= 0)
		{
			return null;
		}
		return ydrFile.Save();
	}

	public static int ApplyToDrawable(Drawable d, GlowState glow)
	{
		if (d == null || glow == null || !glow.Any)
		{
			return 0;
		}
		ShaderFX[] array = d.ShaderGroup?.Shaders?.data_items;
		if (array == null)
		{
			return 0;
		}
		int num = 0;
		ShaderFX[] array2 = array;
		foreach (ShaderFX shaderFX in array2)
		{
			if (shaderFX != null && shaderFX.RenderBucket == 0)
			{
				TextureBase textureBase = DiffuseTexture(shaderFX);
				if (textureBase != null && textureBase.Name != null && glow.Textures.TryGetValue(textureBase.Name, out var value) && value != null && value.Mode != GlowMode.Off)
				{
					Rebuild(shaderFX, textureBase, value);
					num++;
				}
			}
		}
		return num;
	}

	internal static TextureBase DiffuseTexture(ShaderFX sh)
	{
		ShaderParametersBlock parametersList = sh.ParametersList;
		if (parametersList?.Parameters == null || parametersList.Hashes == null)
		{
			return null;
		}
		TextureBase textureBase = null;
		for (int i = 0; i < parametersList.Parameters.Length && i < parametersList.Hashes.Length; i++)
		{
			if (parametersList.Parameters[i]?.Data is TextureBase textureBase2 && !string.IsNullOrEmpty(textureBase2.Name))
			{
				if (parametersList.Hashes[i] == MetaName.diffusesampler)
				{
					return textureBase2;
				}
				if (textureBase == null)
				{
					textureBase = textureBase2;
				}
			}
		}
		return textureBase;
	}

	public static Vector4? VectorParam(ShaderFX sh, ShaderParamNames name)
	{
		ShaderParametersBlock shaderParametersBlock = sh?.ParametersList;
		if (shaderParametersBlock?.Parameters == null || shaderParametersBlock.Hashes == null)
		{
			return null;
		}
		for (int i = 0; i < shaderParametersBlock.Parameters.Length && i < shaderParametersBlock.Hashes.Length; i++)
		{
			if (shaderParametersBlock.Hashes[i] == (MetaName)name)
			{
				object obj = shaderParametersBlock.Parameters[i]?.Data;
				if (obj is Vector4)
				{
					return (Vector4)obj;
				}
			}
		}
		return null;
	}

	private static void Rebuild(ShaderFX sh, TextureBase diffuse, GlowTex g)
	{
		bool flag = g.Mode == GlowMode.Night;
		float x = ClampIntensity(g.Intensity);
		Vector4 vector = VectorParam(sh, ShaderParamNames.matMaterialColorScale) ?? new Vector4(1f, 0f, 0f, 1f);
		List<ShaderParamNames> list = new List<ShaderParamNames>
		{
			ShaderParamNames.DiffuseSampler,
			ShaderParamNames.matMaterialColorScale,
			ShaderParamNames.HardAlphaBlend,
			ShaderParamNames.useTessellation,
			ShaderParamNames.emissiveMultiplier
		};
		List<ShaderParameter> list2 = new List<ShaderParameter>
		{
			new ShaderParameter
			{
				DataType = 0,
				Data = diffuse
			},
			new ShaderParameter
			{
				DataType = 1,
				Data = vector
			},
			new ShaderParameter
			{
				DataType = 1,
				Data = new Vector4(1f, 0f, 0f, 0f)
			},
			new ShaderParameter
			{
				DataType = 1,
				Data = Vector4.Zero
			},
			new ShaderParameter
			{
				DataType = 1,
				Data = new Vector4(x, 0f, 0f, 0f)
			}
		};
		if (!flag)
		{
			list.Add(ShaderParamNames.globalAnimUV1);
			list2.Add(new ShaderParameter
			{
				DataType = 1,
				Data = new Vector4(0f, 1f, 0f, 0f)
			});
			list.Add(ShaderParamNames.globalAnimUV0);
			list2.Add(new ShaderParameter
			{
				DataType = 1,
				Data = new Vector4(1f, 0f, 0f, 0f)
			});
		}
		list2[0].Unknown_1h = 2;
		for (int i = 1; i < list2.Count; i++)
		{
			list2[i].Unknown_1h = (byte)(160 + (list2.Count - 1 - i));
		}
		ShaderParametersBlock shaderParametersBlock = (sh.ParametersList = new ShaderParametersBlock
		{
			Hashes = list.Select((ShaderParamNames result) => (MetaName)result).ToArray(),
			Parameters = list2.ToArray(),
			Count = list2.Count
		});
		sh.ParameterSize = shaderParametersBlock.ParametersSize;
		sh.ParameterDataSize = shaderParametersBlock.ParametersDataSize;
		sh.ParameterCount = (byte)list2.Count;
		sh.TextureParametersCount = shaderParametersBlock.TextureParamsCount;
		sh.Name = (flag ? NightName : EmissiveName);
		sh.FileName = (flag ? NightFile : EmissiveFile);
		sh.RenderBucket = 0;
		sh.RenderBucketMask = 65281u;
	}

	public static float ClampIntensity(float v)
	{
		if (!float.IsFinite(v))
		{
			return 2f;
		}
		return Math.Clamp(v, 0.5f, 8f);
	}

	public static GlowMode ParseMode(string s)
	{
		string text = (s ?? "").Trim().ToLowerInvariant();
		if (!(text == "off"))
		{
			if (text == "night")
			{
				return GlowMode.Night;
			}
			return GlowMode.Always;
		}
		return GlowMode.Off;
	}
}
