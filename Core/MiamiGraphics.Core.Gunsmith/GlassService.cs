using System;
using System.Collections.Generic;
using System.Linq;
using CodeWalker.GameFiles;
using SharpDX;

namespace MiamiGraphics.Core.Gunsmith;

public static class GlassService
{
	public static readonly uint AlphaSpsFile = JenkHash.GenHash("normal_spec_alpha.sps");

	public static readonly uint AlphaSpsName = JenkHash.GenHash("normal_spec");

	public static readonly uint NormalSpecFile = JenkHash.GenHash("normal_spec.sps");

	public static byte[] TransformYdr(byte[] bytes, GlassState glass)
	{
		if (glass == null || !glass.Any)
		{
			return null;
		}
		YdrFile ydrFile = new YdrFile();
		ydrFile.Load(bytes);
		Drawable drawable = ydrFile.Drawable;
		bool flag = false;
		Texture flatN = null;
		Texture flatS = null;
		ShaderFX[] array = drawable?.ShaderGroup?.Shaders?.data_items;
		if (array != null)
		{
			ShaderFX[] array2 = array;
			foreach (ShaderFX shaderFX in array2)
			{
				if (shaderFX == null || shaderFX.RenderBucket != 0)
				{
					continue;
				}
				string text = DiffuseName(shaderFX);
				if (text != null && glass.Textures.ContainsKey(text))
				{
					if ((uint)shaderFX.FileName != NormalSpecFile)
					{
						EnsureFlatHelpers(drawable, ref flatN, ref flatS);
						RebuildAlphaParams(shaderFX, flatN, flatS);
					}
					shaderFX.FileName = AlphaSpsFile;
					shaderFX.Name = AlphaSpsName;
					shaderFX.RenderBucket = 1;
					shaderFX.RenderBucketMask = 65282u;
					flag = true;
				}
			}
		}
		if (BakeDict(drawable?.ShaderGroup?.TextureDictionary, glass))
		{
			flag = true;
		}
		if (!flag)
		{
			return null;
		}
		return ydrFile.Save();
	}

	public static byte[] TransformYtd(byte[] bytes, GlassState glass)
	{
		if (glass == null || !glass.Any)
		{
			return null;
		}
		YtdFile ytdFile = new YtdFile();
		ytdFile.Load(bytes);
		if (!BakeDict(ytdFile.TextureDict, glass))
		{
			return null;
		}
		return ytdFile.Save();
	}

	private static string DiffuseName(ShaderFX sh)
	{
		ShaderParametersBlock parametersList = sh.ParametersList;
		if (parametersList?.Parameters == null || parametersList.Hashes == null)
		{
			return null;
		}
		string text = null;
		for (int i = 0; i < parametersList.Parameters.Length; i++)
		{
			if (parametersList.Parameters[i]?.Data is TextureBase textureBase && !string.IsNullOrEmpty(textureBase.Name))
			{
				if (parametersList.Hashes[i].ToString().ToLowerInvariant().Contains("diffuse"))
				{
					return textureBase.Name;
				}
				if (text == null)
				{
					text = textureBase.Name;
				}
			}
		}
		return text;
	}

	private static void RebuildAlphaParams(ShaderFX sh, TextureBase flatNormal, TextureBase flatSpec)
	{
		TextureBase textureBase = null;
		TextureBase textureBase2 = null;
		TextureBase textureBase3 = null;
		ShaderParametersBlock parametersList = sh.ParametersList;
		if (parametersList?.Parameters != null && parametersList.Hashes != null)
		{
			for (int i = 0; i < parametersList.Parameters.Length; i++)
			{
				if (!(parametersList.Parameters[i]?.Data is TextureBase textureBase4))
				{
					continue;
				}
				string text = parametersList.Hashes[i].ToString().ToLowerInvariant();
				if (text.Contains("diffuse"))
				{
					if (textureBase == null)
					{
						textureBase = textureBase4;
					}
				}
				else if (text.Contains("bump") || text.Contains("normal"))
				{
					if (textureBase2 == null)
					{
						textureBase2 = textureBase4;
					}
				}
				else if (text.Contains("spec"))
				{
					if (textureBase3 == null)
					{
						textureBase3 = textureBase4;
					}
				}
				else if (textureBase == null)
				{
					textureBase = textureBase4;
				}
			}
		}
		if (textureBase == null)
		{
			return;
		}
		if (textureBase2 == null)
		{
			textureBase2 = flatNormal ?? textureBase;
		}
		if (textureBase3 == null)
		{
			textureBase3 = flatSpec ?? textureBase;
		}
		List<ShaderParamNames> names = new List<ShaderParamNames>();
		List<ShaderParameter> vals = new List<ShaderParameter>();
		Add(ShaderParamNames.DiffuseSampler, textureBase);
		Add(ShaderParamNames.BumpSampler, textureBase2);
		Add(ShaderParamNames.SpecSampler, textureBase3);
		Add(ShaderParamNames.HardAlphaBlend, new Vector4(1f, 0f, 0f, 0f));
		Add(ShaderParamNames.useTessellation, new Vector4(0f, 0f, 0f, 0f));
		Add(ShaderParamNames.wetnessMultiplier, new Vector4(1f, 0f, 0f, 0f));
		Add(ShaderParamNames.bumpiness, new Vector4(1f, 0f, 0f, 0f));
		Add(ShaderParamNames.specMapIntMask, new Vector4(1f, 0f, 0f, 0f));
		Add(ShaderParamNames.specularIntensityMult, new Vector4(1f, 0f, 0f, 0f));
		Add(ShaderParamNames.specularFalloffMult, new Vector4(100f, 0f, 0f, 0f));
		Add(ShaderParamNames.specularFresnel, new Vector4(0.75f, 0f, 0f, 0f));
		for (int j = 0; j < vals.Count; j++)
		{
			if (vals[j].DataType == 1)
			{
				vals[j].Unknown_1h = (byte)(160 + (vals.Count - 1 - j));
			}
		}
		ShaderParametersBlock shaderParametersBlock = (sh.ParametersList = new ShaderParametersBlock
		{
			Hashes = names.Select((ShaderParamNames x) => (MetaName)x).ToArray(),
			Parameters = vals.ToArray(),
			Count = vals.Count
		});
		sh.ParameterSize = shaderParametersBlock.ParametersSize;
		sh.ParameterDataSize = (ushort)(shaderParametersBlock.BlockLength + 36);
		sh.ParameterCount = (byte)vals.Count;
		sh.TextureParametersCount = shaderParametersBlock.TextureParamsCount;
		void Add(ShaderParamNames name, object val)
		{
			ShaderParameter shaderParameter = new ShaderParameter
			{
				Data = val
			};
			if (val is TextureBase)
			{
				shaderParameter.DataType = 0;
				shaderParameter.Unknown_1h = (byte)((names.Count > 0) ? ((uint)(names.Count + 1)) : 0u);
			}
			else
			{
				shaderParameter.DataType = 1;
			}
			names.Add(name);
			vals.Add(shaderParameter);
		}
	}

	private static void EnsureFlatHelpers(Drawable d, ref Texture flatN, ref Texture flatS)
	{
		Texture donor;
		if (flatN == null || flatS == null)
		{
			TextureDictionary textureDictionary = d.ShaderGroup.TextureDictionary;
			if (textureDictionary == null)
			{
				textureDictionary = new TextureDictionary();
				d.ShaderGroup.TextureDictionary = textureDictionary;
			}
			List<Texture> list = (textureDictionary.Textures?.data_items ?? Array.Empty<Texture>()).ToList();
			donor = list.FirstOrDefault();
			flatN = list.FirstOrDefault((Texture t) => t.Name == "mg_glass_flatn") ?? Make("mg_glass_flatn", byte.MaxValue, 128, 128);
			flatS = list.FirstOrDefault((Texture t) => t.Name == "mg_glass_flats") ?? Make("mg_glass_flats", 0, 0, 0);
			if (!list.Contains(flatN))
			{
				list.Add(flatN);
			}
			if (!list.Contains(flatS))
			{
				list.Add(flatS);
			}
			textureDictionary.BuildFromTextureList(list);
		}
		Texture Make(string name, byte b, byte g, byte r)
		{
			byte[] array = new byte[64];
			for (int i = 0; i < array.Length; i += 4)
			{
				array[i] = b;
				array[i + 1] = g;
				array[i + 2] = r;
				array[i + 3] = byte.MaxValue;
			}
			return new Texture
			{
				Name = name,
				NameHash = JenkHash.GenHash(name.ToLowerInvariant()),
				Width = 4,
				Height = 4,
				Depth = 1,
				Levels = 1,
				Format = TextureFormat.D3DFMT_A8R8G8B8,
				Stride = 16,
				Data = new TextureData
				{
					FullData = array
				},
				VFT = (uint)(((int?)donor?.VFT) ?? (-1811184064)),
				Unknown_4h = (donor?.Unknown_4h ?? 32760),
				Unknown_30h = (donor?.Unknown_30h ?? 1),
				Unknown_32h = (donor?.Unknown_32h ?? 128),
				Usage = (donor?.Usage ?? TextureUsage.UNKNOWN),
				UsageData = (donor?.UsageData ?? 538269056)
			};
		}
	}

	private static bool BakeDict(TextureDictionary td, GlassState glass)
	{
		Texture[] array = td?.Textures?.data_items;
		if (array == null)
		{
			return false;
		}
		bool result = false;
		Texture[] array2 = array;
		foreach (Texture texture in array2)
		{
			if (texture != null && texture.Name != null && glass.Textures.TryGetValue(texture.Name, out var value))
			{
				BakeAlpha(texture, value);
				result = true;
			}
		}
		return result;
	}

	private static void BakeAlpha(Texture tex, GlassTex g)
	{
		(byte[] Bgra, int Width, int Height) tuple = TextureCodec.PngToBgra(TextureCodec.ToPng(tex));
		byte[] item = tuple.Bgra;
		int item2 = tuple.Width;
		int item3 = tuple.Height;
		byte b = (byte)Math.Clamp((int)Math.Round(g.Opacity * 255f), 8, 255);
		for (int i = 3; i < item.Length; i += 4)
		{
			item[i] = b;
		}
		tex.Width = (ushort)item2;
		tex.Height = (ushort)item3;
		tex.Depth = 1;
		tex.Stride = (ushort)(item2 * 4);
		tex.Format = TextureFormat.D3DFMT_A8R8G8B8;
		tex.Levels = 1;
		tex.Data = new TextureData
		{
			FullData = item
		};
	}
}
