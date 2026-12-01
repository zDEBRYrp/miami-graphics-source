using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Gunsmith;

namespace MiamiGraphics.Core.Services.Armor;

public static class PedTextureEncoder
{
	public const int DefaultMaxSide = 2048;

	public const int MinSide = 4;

	internal const uint VanillaVft = 1080137320u;

	internal const uint VanillaUnknown4h = 1u;

	internal const ushort VanillaUnknown30h = 1;

	internal const ushort VanillaUnknown32h = 128;

	internal const uint VanillaDiffuseUsageData = 537047060u;

	internal const uint VanillaNormalUsageData = 537047062u;

	internal const uint VanillaSpecUsageData = 536915991u;

	public static string LetterName(int index)
	{
		if (index < 0 || 97 + index > 255)
		{
			throw new ArgumentOutOfRangeException("index", index, "буква - байт 0x61..0xFF");
		}
		return ((char)(97 + index)).ToString();
	}

	public static string DiffuseName(string component, int drawable, int letterIndex, string race = "uni")
	{
		return $"{component}_diff_{drawable:000}_{LetterName(letterIndex)}_{race}";
	}

	public static byte[] NameBytes(string name)
	{
		byte[] array = new byte[name.Length];
		for (int i = 0; i < name.Length; i++)
		{
			if (name[i] > 'ÿ')
			{
				throw new ArgumentException($"Символ U+{name[i]:X4} в имени текстуры «{name}» не записать байтом.", "name");
			}
			array[i] = (byte)name[i];
		}
		return array;
	}

	public static Texture Encode(byte[] bgra, int width, int height, string name, PedTextureFormat format = PedTextureFormat.Auto, Texture? donor = null, int maxSide = 2048)
	{
		if (string.IsNullOrEmpty(name))
		{
			throw new ArgumentException("Пустое имя текстуры.", "name");
		}
		if (width < 1 || height < 1)
		{
			throw new ArgumentOutOfRangeException("width", $"{width}×{height}");
		}
		if (bgra == null || bgra.Length < width * height * 4)
		{
			throw new ArgumentException($"BGRA {width}×{height}: мало байт ({bgra?.Length ?? 0}).", "bgra");
		}
		if (maxSide < 4)
		{
			throw new ArgumentOutOfRangeException("maxSide", maxSide, $"меньше {4}");
		}
		if (RpfManager.IsGen9)
		{
			throw new InvalidOperationException("Включён формат Gen9 (RpfManager.IsGen9): ped-файлы пишем только в legacy.");
		}
		var (array, num, num2) = ToPowerOfTwo(bgra, width, height);
		while (Math.Max(num, num2) > maxSide && Math.Min(num, num2) > 4)
		{
			(array, num, num2) = Half(array, num, num2);
		}
		bool flag = format switch
		{
			PedTextureFormat.Bc1 => false, 
			PedTextureFormat.Bc3 => true, 
			_ => HasAlpha(array), 
		};
		int num3 = MipLevels(num, num2);
		int num4 = (flag ? 16 : 8);
		List<byte[]> list = new List<byte[]>(num3);
		byte[] array2 = array;
		int w = num;
		int h = num2;
		for (int i = 0; i < num3; i++)
		{
			if (i > 0)
			{
				(array2, w, h) = Half(array2, w, h);
			}
			list.Add(BcBlockEncoder.Encode(array2, w, h, flag));
		}
		byte[] array3 = new byte[list.Sum((byte[] d) => d.Length)];
		int num5 = 0;
		foreach (byte[] item in list)
		{
			Buffer.BlockCopy(item, 0, array3, num5, item.Length);
			num5 += item.Length;
		}
		string text = LowerAscii(name);
		NameBytes(text);
		return new Texture
		{
			Name = text,
			NameHash = JenkHash.GenHash(text),
			Width = (ushort)num,
			Height = (ushort)num2,
			Depth = 1,
			Levels = (byte)num3,
			Format = (flag ? TextureFormat.D3DFMT_DXT5 : TextureFormat.D3DFMT_DXT1),
			Stride = (ushort)(Math.Max(1, num / 4) * num4 / 4),
			Data = new TextureData
			{
				FullData = array3
			},
			VFT = (donor?.VFT ?? 1080137320),
			Unknown_4h = (donor?.Unknown_4h ?? 1),
			Unknown_30h = (donor?.Unknown_30h ?? 1),
			Unknown_32h = (donor?.Unknown_32h ?? 128),
			UsageData = (donor?.UsageData ?? 537047060),
			ExtraFlags = (donor?.ExtraFlags ?? 0)
		};
	}

	public static Texture EncodeRgba(byte[] rgba, int width, int height, string name, PedTextureFormat format = PedTextureFormat.Auto, Texture? donor = null, int maxSide = 2048)
	{
		if (rgba == null || rgba.Length < width * height * 4)
		{
			throw new ArgumentException($"RGBA {width}×{height}: мало байт ({rgba?.Length ?? 0}).", "rgba");
		}
		byte[] array = new byte[width * height * 4];
		for (int i = 0; i < array.Length; i += 4)
		{
			array[i] = rgba[i + 2];
			array[i + 1] = rgba[i + 1];
			array[i + 2] = rgba[i];
			array[i + 3] = rgba[i + 3];
		}
		return Encode(array, width, height, name, format, donor, maxSide);
	}

	public static Texture EncodePng(byte[] png, string name, PedTextureFormat format = PedTextureFormat.Auto, Texture? donor = null, int maxSide = 2048)
	{
		var (bgra, width, height) = TextureCodec.PngToBgra(png);
		return Encode(bgra, width, height, name, format, donor, maxSide);
	}

	public static byte[] EncodeYtd(byte[] png, string baseName, Texture? donor, int maxSide, PedTextureFormat kind, out PedTextureReport report)
	{
		Texture texture = EncodePng(png, baseName, kind, donor, maxSide);
		report = Report(texture);
		return BuildYtd(new Texture[1] { texture });
	}

	public static byte[] BuildYtd(IEnumerable<Texture> textures)
	{
		List<Texture> list = textures.ToList();
		if (list.Count == 0)
		{
			throw new ArgumentException("Пустой словарь текстур.", "textures");
		}
		IGrouping<uint, Texture> grouping = (from t in list
			group t by t.NameHash).FirstOrDefault((IGrouping<uint, Texture> g) => g.Count() > 1);
		if (grouping != null)
		{
			throw new ArgumentException("Две текстуры с одним именем: " + grouping.First().Name + ".", "textures");
		}
		if (RpfManager.IsGen9)
		{
			throw new InvalidOperationException("Включён формат Gen9 (RpfManager.IsGen9): ped-файлы пишем только в legacy.");
		}
		TextureDictionary textureDictionary = new TextureDictionary();
		textureDictionary.BuildFromTextureList(list);
		return new YtdFile
		{
			TextureDict = textureDictionary
		}.Save();
	}

	public static PedTextureReport Report(Texture t)
	{
		return new PedTextureReport(t.Name, t.Width, t.Height, t.Format, t.Levels, (t.Data?.FullData?.Length).GetValueOrDefault());
	}

	public static int MipLevels(int w, int h)
	{
		int num = 1;
		for (int num2 = Math.Min(w, h); num2 > 4; num2 >>= 1)
		{
			num++;
		}
		return num;
	}

	private static string LowerAscii(string s)
	{
		StringBuilder stringBuilder = new StringBuilder(s.Length);
		foreach (char c in s)
		{
			stringBuilder.Append((c >= 'A' && c <= 'Z') ? ((char)(c + 32)) : c);
		}
		return stringBuilder.ToString();
	}

	private static bool HasAlpha(byte[] bgra)
	{
		for (int i = 3; i < bgra.Length; i += 4)
		{
			if (bgra[i] != byte.MaxValue)
			{
				return true;
			}
		}
		return false;
	}

	private static bool IsPow2(int v)
	{
		if (v > 0)
		{
			return (v & (v - 1)) == 0;
		}
		return false;
	}

	internal static (byte[] Bgra, int W, int H) ToPowerOfTwo(byte[] bgra, int w, int h)
	{
		int num = Math.Max(4, FloorPow2(w));
		int num2 = Math.Max(4, FloorPow2(h));
		if (num == w && num2 == h && IsPow2(w) && IsPow2(h))
		{
			return (Bgra: bgra, W: w, H: h);
		}
		return (Bgra: ResampleArea(bgra, w, h, num, num2), W: num, H: num2);
	}

	private static int FloorPow2(int v)
	{
		int num = 1;
		while (num * 2 <= v)
		{
			num *= 2;
		}
		return num;
	}

	internal static (byte[] Bgra, int W, int H) Half(byte[] src, int w, int h)
	{
		int nw = Math.Max(1, w / 2);
		int num = Math.Max(1, h / 2);
		int sx = w / nw;
		int sy = h / num;
		byte[] dst = new byte[nw * num * 4];
		Parallel.For(0, num, (int y) =>
		{
			for (int i = 0; i < nw; i++)
			{
				long num2 = 0L;
				long num3 = 0L;
				long num4 = 0L;
				long num5 = 0L;
				long num6 = 0L;
				long num7 = 0L;
				long num8 = 0L;
				int num9 = 0;
				for (int j = 0; j < sy; j++)
				{
					for (int k = 0; k < sx; k++)
					{
						int num10 = ((y * sy + j) * w + i * sx + k) * 4;
						int num11 = src[num10 + 3];
						num2 += src[num10];
						num3 += src[num10 + 1];
						num4 += src[num10 + 2];
						num5 += num11;
						num6 += src[num10] * num11;
						num7 += src[num10 + 1] * num11;
						num8 += src[num10 + 2] * num11;
						num9++;
					}
				}
				int num12 = (y * nw + i) * 4;
				if (num5 > 0)
				{
					dst[num12] = (byte)((num6 + num5 / 2) / num5);
					dst[num12 + 1] = (byte)((num7 + num5 / 2) / num5);
					dst[num12 + 2] = (byte)((num8 + num5 / 2) / num5);
				}
				else
				{
					dst[num12] = (byte)((num2 + num9 / 2) / num9);
					dst[num12 + 1] = (byte)((num3 + num9 / 2) / num9);
					dst[num12 + 2] = (byte)((num4 + num9 / 2) / num9);
				}
				dst[num12 + 3] = (byte)((num5 + num9 / 2) / num9);
			}
		});
		return (Bgra: dst, W: nw, H: num);
	}

	internal static byte[] ResampleArea(byte[] src, int w, int h, int nw, int nh)
	{
		return ResampleAxis(ResampleAxis(src, w, h, nw, horizontal: true), nw, h, nh, horizontal: false);
	}

	private static byte[] ResampleAxis(byte[] src, int w, int h, int n, bool horizontal)
	{
		int len = (horizontal ? w : h);
		int toExclusive = (horizontal ? h : w);
		int ow = (horizontal ? n : w);
		int num = (horizontal ? h : n);
		byte[] dst = new byte[ow * num * 4];
		double scale = (double)len / (double)n;
		Parallel.For(0, toExclusive, (int o) =>
		{
			for (int i = 0; i < n; i++)
			{
				double num2 = (double)i * scale;
				double num3 = (double)(i + 1) * scale;
				double num4 = 0.0;
				double num5 = 0.0;
				double num6 = 0.0;
				double num7 = 0.0;
				double num8 = 0.0;
				for (int j = (int)Math.Floor(num2); j < Math.Min(len, (int)Math.Ceiling(num3)); j++)
				{
					double num9 = Math.Min(num3, j + 1) - Math.Max(num2, j);
					if (!(num9 <= 0.0))
					{
						int num10 = (horizontal ? ((o * w + j) * 4) : ((j * w + o) * 4));
						num4 += (double)(int)src[num10] * num9;
						num5 += (double)(int)src[num10 + 1] * num9;
						num6 += (double)(int)src[num10 + 2] * num9;
						num7 += (double)(int)src[num10 + 3] * num9;
						num8 += num9;
					}
				}
				int num11 = (horizontal ? ((o * ow + i) * 4) : ((i * ow + o) * 4));
				dst[num11] = (byte)Math.Round(num4 / num8);
				dst[num11 + 1] = (byte)Math.Round(num5 / num8);
				dst[num11 + 2] = (byte)Math.Round(num6 / num8);
				dst[num11 + 3] = (byte)Math.Round(num7 / num8);
			}
		});
		return dst;
	}
}
