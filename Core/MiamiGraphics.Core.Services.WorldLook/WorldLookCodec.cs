using System;
using System.Globalization;
using System.IO;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using ImageMagick;
using MiamiGraphics.Core.Native;

namespace MiamiGraphics.Core.Services.WorldLook;

public static class WorldLookCodec
{
	public static bool CanEncode(TextureFormat f)
	{
		switch (f)
		{
		case TextureFormat.D3DFMT_DXT1:
		case TextureFormat.D3DFMT_DXT5:
			return true;
		case TextureFormat.D3DFMT_BC7:
			return MgNative.Available;
		case TextureFormat.D3DFMT_A8R8G8B8:
		case TextureFormat.D3DFMT_X8R8G8B8:
		case TextureFormat.D3DFMT_A8B8G8R8:
			return true;
		default:
			return false;
		}
	}

	public static int DataLength(TextureFormat f, int w, int h, int levels)
	{
		int num = 0;
		for (int i = 0; i < Math.Max(1, levels); i++)
		{
			int num2 = Math.Max(1, w >> i);
			int num3 = Math.Max(1, h >> i);
			int num4 = num;
			int num5;
			switch (f)
			{
			case TextureFormat.D3DFMT_ATI1:
			case TextureFormat.D3DFMT_DXT1:
				num5 = Math.Max(1, (num2 + 3) / 4) * Math.Max(1, (num3 + 3) / 4) * 8;
				break;
			case TextureFormat.D3DFMT_BC7:
			case TextureFormat.D3DFMT_ATI2:
			case TextureFormat.D3DFMT_DXT3:
			case TextureFormat.D3DFMT_DXT5:
				num5 = Math.Max(1, (num2 + 3) / 4) * Math.Max(1, (num3 + 3) / 4) * 16;
				break;
			case TextureFormat.D3DFMT_A8R8G8B8:
			case TextureFormat.D3DFMT_X8R8G8B8:
			case TextureFormat.D3DFMT_A8B8G8R8:
				num5 = num2 * num3 * 4;
				break;
			case TextureFormat.D3DFMT_A8:
			case TextureFormat.D3DFMT_L8:
				num5 = num2 * num3;
				break;
			default:
				num5 = num2 * num3 * 2;
				break;
			}
			num = num4 + num5;
		}
		return num;
	}

	public static byte[] DecodeRgba(Texture tex)
	{
		byte[] array = null;
		try
		{
			array = DDSIO.GetPixels(tex, 0);
		}
		catch
		{
		}
		long num = (long)tex.Width * (long)tex.Height * 4;
		if (array == null || array.Length < num)
		{
			using (MagickImage magickImage = new MagickImage(DDSIO.GetDDSFile(tex)))
			{
				magickImage.Alpha(AlphaOption.Set);
				return magickImage.GetPixelsUnsafe().ToByteArray(PixelMapping.RGBA) ?? throw new WorldLookException("unsupported", $"лист {tex.Name} ({tex.Format}) не декодируется");
			}
		}
		byte[] array2 = new byte[num];
		for (long num2 = 0L; num2 < num; num2 += 4)
		{
			array2[num2] = array[num2 + 2];
			array2[num2 + 1] = array[num2 + 1];
			array2[num2 + 2] = array[num2];
			array2[num2 + 3] = array[num2 + 3];
		}
		return array2;
	}

	public static byte[] Encode(byte[] rgba, int w, int h, int levels, TextureFormat format)
	{
		if (rgba == null || rgba.Length != w * h * 4)
		{
			throw new WorldLookException("bad_input", $"пикселей {rgba?.Length ?? 0}, ждали {w * h * 4}");
		}
		levels = Math.Max(1, levels);
		int num = DataLength(format, w, h, levels);
		byte[] array;
		switch (format)
		{
		case TextureFormat.D3DFMT_DXT1:
			array = Bc(rgba, w, h, levels, BcFormat.Bc1);
			break;
		case TextureFormat.D3DFMT_DXT5:
			array = Bc(rgba, w, h, levels, BcFormat.Bc3);
			break;
		case TextureFormat.D3DFMT_BC7:
			array = Bc(rgba, w, h, levels, BcFormat.Bc7);
			break;
		case TextureFormat.D3DFMT_A8R8G8B8:
		case TextureFormat.D3DFMT_X8R8G8B8:
			array = Raw32(rgba, w, h, levels, bgra: true);
			break;
		case TextureFormat.D3DFMT_A8B8G8R8:
			array = Raw32(rgba, w, h, levels, bgra: false);
			break;
		default:
			throw new WorldLookException("unsupported", $"формат {format} не записывается");
		}
		byte[] array2 = array;
		if (array2.Length != num)
		{
			throw new WorldLookException("sheet_mismatch", $"кодек дал {array2.Length} байт, лист {format} {w}x{h} L{levels} - {num}");
		}
		return array2;
	}

	private static byte[] ToBgra(byte[] rgba)
	{
		byte[] array = new byte[rgba.Length];
		for (int i = 0; i < rgba.Length; i += 4)
		{
			array[i] = rgba[i + 2];
			array[i + 1] = rgba[i + 1];
			array[i + 2] = rgba[i];
			array[i + 3] = rgba[i + 3];
		}
		return array;
	}

	private static byte[] Bc(byte[] rgba, int w, int h, int levels, BcFormat f)
	{
		if (MgNative.Available)
		{
			byte[] array = MgNative.TryEncode(rgba, w, h, f, levels, BcQuality.Normal, MipFilter.Box, 0.5f, rgba: true);
			if (array != null)
			{
				return array;
			}
		}
		if (f == BcFormat.Bc7)
		{
			throw new WorldLookException("unsupported", "BC7 без mg_native не кодируется");
		}
		bool flag = f == BcFormat.Bc1;
		byte[] array2 = ToBgra(rgba);
		if (!flag)
		{
			bool flag2 = false;
			for (int i = 3; i < array2.Length; i += 4)
			{
				if (array2[i] != byte.MaxValue)
				{
					flag2 = true;
					break;
				}
			}
			if (!flag2)
			{
				array2[3] = 254;
			}
		}
		using MagickImage magickImage = new MagickImage();
		magickImage.ReadPixels(array2, new PixelReadSettings((uint)w, (uint)h, StorageType.Char, PixelMapping.BGRA));
		magickImage.Settings.SetDefine(MagickFormat.Dds, "compression", flag ? "dxt1" : "dxt5");
		magickImage.Settings.SetDefine(MagickFormat.Dds, "mipmaps", (levels - 1).ToString(CultureInfo.InvariantCulture));
		if (flag)
		{
			magickImage.Alpha(AlphaOption.Off);
		}
		magickImage.Format = MagickFormat.Dds;
		byte[] array3 = magickImage.ToByteArray();
		if (array3.Length <= 128)
		{
			throw new WorldLookException("error", "Magick не закодировал лист");
		}
		return array3.AsSpan(128).ToArray();
	}

	private static byte[] Raw32(byte[] rgba, int w, int h, int levels, bool bgra)
	{
		using MemoryStream memoryStream = new MemoryStream();
		using MagickImage magickImage = new MagickImage();
		magickImage.ReadPixels(rgba, new PixelReadSettings((uint)w, (uint)h, StorageType.Char, PixelMapping.RGBA));
		for (int i = 0; i < levels; i++)
		{
			int num = Math.Max(1, w >> i);
			int num2 = Math.Max(1, h >> i);
			byte[] array;
			if (i == 0)
			{
				array = rgba;
			}
			else
			{
				using MagickImage magickImage2 = (MagickImage)magickImage.Clone();
				magickImage2.FilterType = FilterType.Box;
				magickImage2.Resize(new MagickGeometry((uint)num, (uint)num2)
				{
					IgnoreAspectRatio = true
				});
				array = magickImage2.GetPixelsUnsafe().ToByteArray(PixelMapping.RGBA) ?? new byte[num * num2 * 4];
			}
			memoryStream.Write(bgra ? ToBgra(array) : array);
		}
		return memoryStream.ToArray();
	}

	public static byte[] ToPng(byte[] rgba, int w, int h)
	{
		using MagickImage magickImage = new MagickImage();
		magickImage.ReadPixels(rgba, new PixelReadSettings((uint)w, (uint)h, StorageType.Char, PixelMapping.RGBA));
		magickImage.Format = MagickFormat.Png32;
		return magickImage.ToByteArray();
	}

	public static (byte[] Rgba, int W, int H) FromPng(byte[] png)
	{
		using MagickImage magickImage = new MagickImage(png);
		magickImage.Alpha(AlphaOption.Set);
		return (Rgba: magickImage.GetPixelsUnsafe().ToByteArray(PixelMapping.RGBA) ?? throw new WorldLookException("bad_input", "картинка не читается"), W: (int)magickImage.Width, H: (int)magickImage.Height);
	}

	public static byte[] Resize(byte[] rgba, int w, int h, int tw, int th)
	{
		if (w == tw && h == th)
		{
			return rgba;
		}
		using MagickImage magickImage = new MagickImage();
		magickImage.ReadPixels(rgba, new PixelReadSettings((uint)w, (uint)h, StorageType.Char, PixelMapping.RGBA));
		magickImage.FilterType = FilterType.Lanczos;
		magickImage.Resize(new MagickGeometry((uint)tw, (uint)th)
		{
			IgnoreAspectRatio = true
		});
		return magickImage.GetPixelsUnsafe().ToByteArray(PixelMapping.RGBA) ?? throw new WorldLookException("error", "уменьшение не вышло");
	}
}
