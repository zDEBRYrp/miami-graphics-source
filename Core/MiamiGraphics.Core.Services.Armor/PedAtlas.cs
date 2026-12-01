using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using MiamiGraphics.Core.Gunsmith;
using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

public static class PedAtlas
{
	public const int DefaultMinSide = 128;

	public const int DefaultMargin = 4;

	private static readonly byte[] FlatNormal = new byte[4] { 255, 128, 128, 255 };

	private static readonly byte[] FlatSpec = new byte[4] { 0, 0, 0, 255 };

	public static AtlasPlan Plan(Drawable d, int texW, int texH, int minSide = 128, int margin = 4)
	{
		UvReport uvReport = PedUvReport.Report(d);
		if (uvReport.AnyOutOfRange)
		{
			throw new InvalidOperationException("UV жилета выходят за [0,1] (текстура повторяется): атлас для брелков запрещён.\n" + uvReport);
		}
		var (x, y, num) = PedUvReport.LargestFreeSquare(PedUvReport.IslandMask(d, texW, texH, margin), texW, texH);
		if (num >= minSide)
		{
			return new AtlasPlan(AtlasKind.FreeRect, texW, texH, texW, texH, x, y, num);
		}
		int size = Math.Min(texW, texH) - 2 * margin;
		return new AtlasPlan(AtlasKind.DoubledHeight, texW, texH, texW, texH * 2, margin, texH + margin, size);
	}

	public static void Prepare(Drawable d, AtlasPlan plan)
	{
		List<(Texture, Texture)> list = (from m in VestDetailMaps(d)
			select (Tex: m.Tex, New: (plan.Kind == AtlasKind.DoubledHeight) ? ExtendHeight(m.Tex, m.Flat) : FlattenRect(m.Tex, m.Flat, plan))).ToList();
		if (plan.Kind == AtlasKind.DoubledHeight)
		{
			foreach (var item2 in PedGeometryWriter.Lods(d))
			{
				DrawableModel[] item = item2.Models;
				foreach (var item3 in PedGeometryWriter.VestGeometries(d, item))
				{
					VertexData vertexData = item3.Geom.VertexData;
					for (int num = 0; num < vertexData.VertexCount; num++)
					{
						Vector2 vector = PedVertexData.Uv0(vertexData, num);
						PedVertexData.SetUv0(vertexData, num, new Vector2(vector.X, vector.Y * 0.5f));
					}
				}
			}
		}
		foreach (var (t, built) in list)
		{
			Replace(t, built);
		}
	}

	public static (byte[] Bgra, int Width, int Height) ComposeLetter(byte[] letter, int w, int h, AtlasPlan plan, byte[] charm, int cw, int ch)
	{
		if (w != plan.SourceWidth || h != plan.SourceHeight)
		{
			throw new ArgumentException($"Буква {w}×{h}, а план считан для {plan.SourceWidth}×{plan.SourceHeight}.");
		}
		int texWidth = plan.TexWidth;
		int texHeight = plan.TexHeight;
		byte[] array = new byte[texWidth * texHeight * 4];
		Buffer.BlockCopy(letter, 0, array, 0, w * h * 4);
		if (plan.Kind == AtlasKind.DoubledHeight)
		{
			for (int i = 0; i < h; i++)
			{
				Buffer.BlockCopy(letter, (h - 1 - i) * w * 4, array, (h + i) * w * 4, w * 4);
			}
		}
		float num = Math.Min((float)plan.Size / (float)cw, (float)plan.Size / (float)ch);
		int num2 = Math.Max(1, (int)Math.Round((float)cw * num));
		int num3 = Math.Max(1, (int)Math.Round((float)ch * num));
		byte[] array2 = ((num2 == cw && num3 == ch) ? charm : PedTextureEncoder.ResampleArea(charm, cw, ch, num2, num3));
		int num4 = plan.X + (plan.Size - num2) / 2;
		int num5 = plan.Y + (plan.Size - num3) / 2;
		for (int j = 0; j < num3; j++)
		{
			for (int k = 0; k < num2; k++)
			{
				int num6 = (j * num2 + k) * 4;
				int num7 = ((num5 + j) * texWidth + num4 + k) * 4;
				int num8 = array2[num6 + 3];
				for (int l = 0; l < 3; l++)
				{
					array[num7 + l] = (byte)((array2[num6 + l] * num8 + array[num7 + l] * (255 - num8) + 127) / 255);
				}
				array[num7 + 3] = byte.MaxValue;
			}
		}
		return (Bgra: array, Width: texWidth, Height: texHeight);
	}

	private static List<(Texture Tex, byte[] Flat)> VestDetailMaps(Drawable d)
	{
		List<(Texture, byte[])> list = new List<(Texture, byte[])>();
		HashSet<Texture> hashSet = new HashSet<Texture>();
		ShaderFX[] array = d.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		foreach (ShaderFX shaderFX in array)
		{
			if (!PedGeometryWriter.IsVestShader(shaderFX))
			{
				continue;
			}
			ShaderParametersBlock parametersList = shaderFX.ParametersList;
			for (int j = 0; j < (parametersList?.Parameters?.Length).GetValueOrDefault(); j++)
			{
				if (parametersList.Parameters[j]?.Data is Texture texture && hashSet.Add(texture))
				{
					switch ((uint)parametersList.Hashes[j])
					{
					case 1186448975u:
						list.Add((texture, FlatNormal));
						break;
					case 1619499462u:
						list.Add((texture, FlatSpec));
						break;
					}
				}
			}
		}
		return list;
	}

	private static Texture ExtendHeight(Texture t, byte[] flat)
	{
		bool flag = t.Format == TextureFormat.D3DFMT_DXT1;
		bool flag2 = t.Format == TextureFormat.D3DFMT_DXT5;
		if (!flag && !flag2)
		{
			byte[] pixels = DDSIO.GetPixels(t, 0);
			int width = t.Width;
			int height = t.Height;
			byte[] array = new byte[width * height * 8];
			Buffer.BlockCopy(pixels, 0, array, 0, width * height * 4);
			Fill(array, width, height * 2, 0, height, width, height, flat);
			return PedTextureEncoder.Encode(array, width, height * 2, t.Name, PedTextureFormat.Auto, t, Math.Max(width, height * 2));
		}
		int num = (flag ? 8 : 16);
		byte[] fullData = t.Data.FullData;
		List<byte[]> list = new List<byte[]>();
		int num2 = 0;
		for (int i = 0; i < t.Levels; i++)
		{
			int num3 = Math.Max(1, t.Width >> i);
			int num4 = Math.Max(1, t.Height >> i);
			int num5 = Math.Max(1, (num3 + 3) / 4) * Math.Max(1, (num4 + 3) / 4) * num;
			if (num2 + num5 > fullData.Length)
			{
				throw new InvalidDataException($"{t.Name}: данные уровня {i} оборваны.");
			}
			list.Add(fullData.AsSpan(num2, num5).ToArray());
			num2 += num5;
			byte[] bgra = new byte[num3 * num4 * 4];
			Fill(bgra, num3, num4, 0, 0, num3, num4, flat);
			list.Add(BcBlockEncoder.Encode(bgra, num3, num4, flag2));
		}
		return new Texture
		{
			Width = t.Width,
			Height = (ushort)(t.Height * 2),
			Levels = t.Levels,
			Format = t.Format,
			Stride = t.Stride,
			Data = new TextureData
			{
				FullData = list.SelectMany((byte[] b) => b).ToArray()
			}
		};
	}

	private static Texture FlattenRect(Texture t, byte[] flat, AtlasPlan plan)
	{
		int width = t.Width;
		int height = t.Height;
		int num = (int)Math.Floor(plan.U0 * (float)width);
		int num2 = (int)Math.Floor(plan.V0 * (float)height);
		int num3 = (int)Math.Ceiling(plan.U1 * (float)width);
		int num4 = (int)Math.Ceiling(plan.V1 * (float)height);
		byte[] pixels = DDSIO.GetPixels(t, 0);
		Fill(pixels, width, height, num, num2, num3 - num, num4 - num2, flat);
		bool flag = t.Format == TextureFormat.D3DFMT_DXT1;
		bool flag2 = t.Format == TextureFormat.D3DFMT_DXT5;
		if (!flag && !flag2)
		{
			return PedTextureEncoder.Encode(pixels, width, height, t.Name, PedTextureFormat.Auto, t, Math.Max(width, height));
		}
		int num5 = (flag ? 8 : 16);
		byte[] fullData = t.Data.FullData;
		List<byte[]> list = new List<byte[]>();
		byte[] array = pixels;
		int num6 = width;
		int num7 = height;
		int num8 = 0;
		for (int i = 0; i < t.Levels; i++)
		{
			if (i > 0)
			{
				(array, num6, num7) = PedTextureEncoder.Half(array, num6, num7);
			}
			int num9 = Math.Max(1, (num6 + 3) / 4);
			int num10 = Math.Max(1, (num7 + 3) / 4);
			if (num8 + num9 * num10 * num5 > fullData.Length)
			{
				throw new InvalidDataException($"{t.Name}: данные уровня {i} оборваны.");
			}
			bool[] array2 = new bool[num9 * num10];
			int num11 = 1 << i;
			for (int j = 0; j < num10; j++)
			{
				for (int k = 0; k < num9; k++)
				{
					int num12 = k * 4 * num11;
					int num13 = j * 4 * num11;
					int num14 = num12 + 4 * num11;
					int num15 = num13 + 4 * num11;
					array2[j * num9 + k] = num14 > num - num11 && num12 < num3 + num11 && num15 > num2 - num11 && num13 < num4 + num11;
				}
			}
			list.Add(BcBlockEncoder.Encode(array, num6, num7, flag2, fullData, num8, array2));
			num8 += num9 * num10 * num5;
		}
		return new Texture
		{
			Width = t.Width,
			Height = t.Height,
			Levels = t.Levels,
			Format = t.Format,
			Stride = t.Stride,
			Data = new TextureData
			{
				FullData = list.SelectMany((byte[] b) => b).ToArray()
			}
		};
	}

	private static void Fill(byte[] bgra, int w, int h, int x0, int y0, int rw, int rh, byte[] c)
	{
		for (int i = Math.Max(0, y0); i < Math.Min(h, y0 + rh); i++)
		{
			for (int j = Math.Max(0, x0); j < Math.Min(w, x0 + rw); j++)
			{
				Buffer.BlockCopy(c, 0, bgra, (i * w + j) * 4, 4);
			}
		}
	}

	private static void Replace(Texture t, Texture built)
	{
		t.Width = built.Width;
		t.Height = built.Height;
		t.Levels = built.Levels;
		t.Format = built.Format;
		t.Stride = built.Stride;
		t.Data = built.Data;
	}
}
