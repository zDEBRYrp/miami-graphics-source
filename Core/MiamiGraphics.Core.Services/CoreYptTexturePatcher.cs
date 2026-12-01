using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MiamiGraphics.Core.I18n;
using RageLib.Compression;
using RageLib.Resources.GTA5;
using RageLib.Resources.GTA5.PC.Particles;
using RageLib.Resources.GTA5.PC.Textures;

namespace MiamiGraphics.Core.Services;

public static class CoreYptTexturePatcher
{
	public readonly record struct TextureSource(byte[] Pixels, int Width, int Height, uint Format);

	private const long GraphicsBase = 1610612736L;

	private const uint FmtDxt1 = 827611204u;

	private const uint FmtDxt3 = 861165636u;

	private const uint FmtDxt5 = 894720068u;

	private const uint FmtA8R8G8B8 = 21u;

	private const uint FmtA8B8G8R8 = 32u;

	public const int MinRealTextureSide = 32;

	private const int TransparentAlpha = 8;

	public static Dictionary<string, byte[]> ExtractPixelData(string yptPath, IEnumerable<string> names)
	{
		HashSet<string> hashSet = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		if (!File.Exists(yptPath))
		{
			return dictionary;
		}
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc.Load(yptPath);
		foreach (TextureDX11 item in EnumerateTextures(resourceFile_GTA5_pc))
		{
			string text = item.Name?.Value ?? "";
			if (hashSet.Contains(text))
			{
				byte[] array = item.Data?.FullData;
				if (array != null && array.Length != 0)
				{
					dictionary[text] = (byte[])array.Clone();
				}
			}
		}
		return dictionary;
	}

	public static int ReplacePixelDataInPlace(string yptPath, IReadOnlyDictionary<string, byte[]> pixelsByName)
	{
		int matchedNames;
		int lengthSkipped;
		return ReplacePixelDataInPlace(yptPath, pixelsByName, out matchedNames, out lengthSkipped);
	}

	public static int ReplacePixelDataInPlace(string yptPath, IReadOnlyDictionary<string, byte[]> pixelsByName, out int matchedNames, out int lengthSkipped, IReadOnlyDictionary<string, TextureSource>? adaptSources = null)
	{
		matchedNames = 0;
		lengthSkipped = 0;
		if (!File.Exists(yptPath))
		{
			return 0;
		}
		if (pixelsByName == null || pixelsByName.Count == 0)
		{
			return 0;
		}
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc.Load(yptPath);
		byte[] graphicsData = resourceFile_GTA5_pc.GraphicsData;
		if (graphicsData == null || graphicsData.Length == 0)
		{
			Console.WriteLine("[CoreYptTex] " + Path.GetFileName(yptPath) + ": пустой графический сегмент - skip");
			return 0;
		}
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		foreach (TextureDX11 item in EnumerateTextures(resourceFile_GTA5_pc))
		{
			string text = item.Name?.Value ?? "";
			if (!pixelsByName.TryGetValue(text, out byte[] value) || value == null)
			{
				continue;
			}
			matchedNames++;
			byte[] array = item.Data?.FullData;
			if (array == null)
			{
				continue;
			}
			if (array.Length != value.Length)
			{
				byte[] array2 = null;
				if (adaptSources != null && adaptSources.TryGetValue(text, out var value2))
				{
					array2 = TryAdaptToTexture(value2, item, array.Length);
				}
				if (array2 == null)
				{
					Console.WriteLine($"[CoreYptTex] {text}: длина не совпала ({value.Length} против {array.Length}) - пропускаю");
					num2++;
					continue;
				}
				Console.WriteLine($"[CoreYptTex] {text}: пережата под живую текстуру {item.Width}x{item.Height} fmt=0x{item.Format:X} ({value.Length} → {array2.Length} б)");
				value = array2;
			}
			long num4 = item.Data.Position - 1610612736;
			if (num4 < 0 || num4 + array.Length > graphicsData.Length)
			{
				num3++;
				continue;
			}
			if (!SpansEqual(graphicsData, (int)num4, array))
			{
				num3++;
				continue;
			}
			Buffer.BlockCopy(value, 0, graphicsData, (int)num4, value.Length);
			dictionary[text] = value;
			num++;
		}
		if (num3 > 0)
		{
			throw new InvalidOperationException(Loc.T("error.coreYptOffsetSelfCheck", ("count", num3), ("path", yptPath)));
		}
		lengthSkipped = num2;
		if (num == 0)
		{
			Console.WriteLine($"[CoreYptTex] {Path.GetFileName(yptPath)}: заменять нечего (имён совпало {matchedNames}, по длине отсеяно {num2})");
			return 0;
		}
		SaveRaw(resourceFile_GTA5_pc, graphicsData, yptPath);
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc2 = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc2.Load(yptPath);
		int num5 = EnumerateTextures(resourceFile_GTA5_pc2).Count();
		if (num5 == 0)
		{
			throw new InvalidOperationException(Loc.T("error.coreYptTexturesUnreadable", ("path", yptPath)));
		}
		foreach (TextureDX11 item2 in EnumerateTextures(resourceFile_GTA5_pc2))
		{
			string text2 = item2.Name?.Value ?? "";
			if (dictionary.TryGetValue(text2, out var value3) && value3 != null)
			{
				byte[] array3 = item2.Data?.FullData;
				if (array3 == null || array3.Length != value3.Length || !SpansEqual(array3, 0, value3))
				{
					throw new InvalidOperationException(Loc.T("error.coreYptTextureMismatch", ("name", text2), ("path", yptPath)));
				}
			}
		}
		Console.WriteLine($"[CoreYptTex] {Path.GetFileName(yptPath)}: заменено {num}, текстур после перечтения {num5}");
		return num;
	}

	private static byte[]? TryAdaptToTexture(TextureSource src, TextureDX11 t, int targetLen)
	{
		try
		{
			if (IsStubSize(t.Width, t.Height))
			{
				Console.WriteLine($"[CoreYptTex] {t.Name?.Value}: живая текстура - заглушка {t.Width}x{t.Height}, пережимать под неё нельзя");
				return null;
			}
			byte[] array = DecodeBaseRgba(src);
			if (array == null)
			{
				return null;
			}
			using MemoryStream memoryStream = new MemoryStream(targetLen);
			int num = t.Width;
			int num2 = t.Height;
			if (num <= 0 || num2 <= 0)
			{
				return null;
			}
			while (memoryStream.Length < targetLen)
			{
				byte[] array2 = EncodeLevel(ResampleRgba(array, src.Width, src.Height, num, num2), num, num2, t.Format);
				if (array2 == null)
				{
					return null;
				}
				if (memoryStream.Length + array2.Length > targetLen)
				{
					break;
				}
				memoryStream.Write(array2, 0, array2.Length);
				if (num == 1 && num2 == 1)
				{
					break;
				}
				num = Math.Max(1, num / 2);
				num2 = Math.Max(1, num2 / 2);
			}
			long num3 = targetLen - memoryStream.Length;
			if (num3 > 0 && num3 <= 16)
			{
				memoryStream.Write(new byte[num3], 0, (int)num3);
			}
			return (memoryStream.Length == targetLen) ? memoryStream.ToArray() : null;
		}
		catch
		{
			return null;
		}
	}

	public static bool IsStubSize(int width, int height)
	{
		if (width >= 32)
		{
			return height < 32;
		}
		return true;
	}

	public static bool HasStubTexture(string yptPath, IEnumerable<string> names)
	{
		try
		{
			return DescribeTextures(yptPath, names).Any(((string Name, int Width, int Height, uint Format, int Length) t) => IsStubSize(t.Width, t.Height));
		}
		catch
		{
			return false;
		}
	}

	public static List<string> CutReasons(string yptPath, IEnumerable<string> names)
	{
		List<string> list = new List<string>();
		Dictionary<string, TextureSource> dictionary;
		try
		{
			dictionary = ExtractSources(yptPath, names);
		}
		catch
		{
			return list;
		}
		foreach (var (value, src) in dictionary)
		{
			if (IsStubSize(src.Width, src.Height))
			{
				list.Add($"{value} {src.Width}x{src.Height}");
				continue;
			}
			byte[] array = DecodeBaseRgba(src);
			if (array != null && MaxAlpha(array) < 8)
			{
				list.Add($"{value} прозрачная {src.Width}x{src.Height}");
			}
		}
		return list;
	}

	private static int MaxAlpha(byte[] rgba)
	{
		int num = 0;
		for (int i = 3; i < rgba.Length; i += 4)
		{
			if (rgba[i] > num)
			{
				num = rgba[i];
				if (num >= 8)
				{
					break;
				}
			}
		}
		return num;
	}

	private static byte[]? DecodeBaseRgba(TextureSource src)
	{
		int width = src.Width;
		int height = src.Height;
		if (width <= 0 || height <= 0 || src.Pixels == null)
		{
			return null;
		}
		int num = (width + 3) / 4;
		int num2 = (height + 3) / 4;
		switch (src.Format)
		{
		case 827611204u:
		{
			long num4 = (long)num * (long)num2 * 8;
			if (src.Pixels.Length < num4)
			{
				return null;
			}
			return TextureCompressionHelper.DecompressBC1(Slice(src.Pixels, (int)num4), width, height);
		}
		case 861165636u:
		{
			long num7 = (long)num * (long)num2 * 16;
			if (src.Pixels.Length < num7)
			{
				return null;
			}
			return TextureCompressionHelper.DecompressBC2(Slice(src.Pixels, (int)num7), width, height);
		}
		case 894720068u:
		{
			long num5 = (long)num * (long)num2 * 16;
			if (src.Pixels.Length < num5)
			{
				return null;
			}
			return TextureCompressionHelper.DecompressBC3(Slice(src.Pixels, (int)num5), width, height);
		}
		case 21u:
		{
			long num6 = (long)width * (long)height * 4;
			if (src.Pixels.Length < num6)
			{
				return null;
			}
			return SwapRB(Slice(src.Pixels, (int)num6));
		}
		case 32u:
		{
			long num3 = (long)width * (long)height * 4;
			if (src.Pixels.Length < num3)
			{
				return null;
			}
			return Slice(src.Pixels, (int)num3);
		}
		default:
			return null;
		}
	}

	private static byte[]? EncodeLevel(byte[] rgba, int w, int h, uint format)
	{
		int num = (w + 3) / 4;
		int num2 = (h + 3) / 4;
		return format switch
		{
			827611204u => FitLen(TextureCompressionHelper.CompressBC1(rgba, w, h), (long)num * (long)num2 * 8), 
			861165636u => FitLen(TextureCompressionHelper.CompressBC2(rgba, w, h), (long)num * (long)num2 * 16), 
			894720068u => FitLen(TextureCompressionHelper.CompressBC3(rgba, w, h), (long)num * (long)num2 * 16), 
			21u => SwapRB(rgba), 
			32u => (byte[])rgba.Clone(), 
			_ => null, 
		};
	}

	private static byte[]? FitLen(byte[]? data, long want)
	{
		if (data == null || want < 0 || data.Length < want)
		{
			return null;
		}
		if (data.Length != want)
		{
			return Slice(data, (int)want);
		}
		return data;
	}

	private static byte[] Slice(byte[] src, int len)
	{
		byte[] array = new byte[len];
		Buffer.BlockCopy(src, 0, array, 0, len);
		return array;
	}

	private static byte[] SwapRB(byte[] rgba)
	{
		byte[] array = new byte[rgba.Length];
		for (int i = 0; i + 3 < rgba.Length; i += 4)
		{
			array[i] = rgba[i + 2];
			array[i + 1] = rgba[i + 1];
			array[i + 2] = rgba[i];
			array[i + 3] = rgba[i + 3];
		}
		return array;
	}

	private static byte[] ResampleRgba(byte[] src, int sw, int sh, int dw, int dh)
	{
		if (sw == dw && sh == dh)
		{
			return (byte[])src.Clone();
		}
		byte[] array = new byte[dw * dh * 4];
		for (int i = 0; i < dh; i++)
		{
			int num = i * sh / dh;
			int num2 = Math.Max(num + 1, (i + 1) * sh / dh);
			for (int j = 0; j < dw; j++)
			{
				int num3 = j * sw / dw;
				int num4 = Math.Max(num3 + 1, (j + 1) * sw / dw);
				long num5 = 0L;
				long num6 = 0L;
				long num7 = 0L;
				long num8 = 0L;
				int num9 = 0;
				for (int k = num; k < num2; k++)
				{
					for (int l = num3; l < num4; l++)
					{
						int num10 = (k * sw + l) * 4;
						num5 += src[num10];
						num6 += src[num10 + 1];
						num7 += src[num10 + 2];
						num8 += src[num10 + 3];
						num9++;
					}
				}
				int num11 = (i * dw + j) * 4;
				array[num11] = (byte)(num5 / num9);
				array[num11 + 1] = (byte)(num6 / num9);
				array[num11 + 2] = (byte)(num7 / num9);
				array[num11 + 3] = (byte)(num8 / num9);
			}
		}
		return array;
	}

	public static Dictionary<string, TextureSource> ExtractSources(string yptPath, IEnumerable<string> names)
	{
		HashSet<string> hashSet = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
		Dictionary<string, TextureSource> dictionary = new Dictionary<string, TextureSource>(StringComparer.OrdinalIgnoreCase);
		if (!File.Exists(yptPath))
		{
			return dictionary;
		}
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc.Load(yptPath);
		foreach (TextureDX11 item in EnumerateTextures(resourceFile_GTA5_pc))
		{
			string text = item.Name?.Value ?? "";
			if (hashSet.Contains(text))
			{
				byte[] array = item.Data?.FullData;
				if (array != null && array.Length != 0)
				{
					dictionary[text] = new TextureSource((byte[])array.Clone(), item.Width, item.Height, item.Format);
				}
			}
		}
		return dictionary;
	}

	public static List<(string Name, int Width, int Height, uint Format, int Length)> DescribeTextures(string yptPath, IEnumerable<string> names)
	{
		HashSet<string> hashSet = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
		List<(string, int, int, uint, int)> list = new List<(string, int, int, uint, int)>();
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc.Load(yptPath);
		foreach (TextureDX11 item in EnumerateTextures(resourceFile_GTA5_pc))
		{
			string text = item.Name?.Value ?? "";
			if (hashSet.Contains(text))
			{
				list.Add((text, item.Width, item.Height, item.Format, (item.Data?.FullData?.Length).GetValueOrDefault()));
			}
		}
		return list;
	}

	public static TextureSource ParseDds(byte[] dds)
	{
		byte[] pixels = DdsPixelData(dds);
		int height = BitConverter.ToInt32(dds, 12);
		int width = BitConverter.ToInt32(dds, 16);
		uint format = (((BitConverter.ToUInt32(dds, 80) & 4) != 0) ? BitConverter.ToUInt32(dds, 84) : 21u);
		return new TextureSource(pixels, width, height, format);
	}

	public static byte[] DdsPixelData(byte[] dds)
	{
		if (dds == null || dds.Length < 128)
		{
			throw new ArgumentException(Loc.T("error.ddsTooShort"), "dds");
		}
		if (dds[0] != 68 || dds[1] != 68 || dds[2] != 83 || dds[3] != 32)
		{
			throw new ArgumentException(Loc.T("error.ddsNoSignature"), "dds");
		}
		int num = 128;
		if (dds[84] == 68 && dds[85] == 88 && dds[86] == 49 && dds[87] == 48)
		{
			num += 20;
		}
		if (dds.Length <= num)
		{
			throw new ArgumentException(Loc.T("error.ddsNoDataAfterHeader"), "dds");
		}
		byte[] array = new byte[dds.Length - num];
		Buffer.BlockCopy(dds, num, array, 0, array.Length);
		return array;
	}

	private static IEnumerable<TextureDX11> EnumerateTextures(ResourceFile_GTA5_pc<ParticleEffectsList> res)
	{
		List<TextureDX11> list = res?.ResourceData?.TextureDictionary?.Textures?.Entries?.data_items;
		if (list == null)
		{
			yield break;
		}
		foreach (TextureDX11 item in list)
		{
			if (item != null)
			{
				yield return item;
			}
		}
	}

	private static bool SpansEqual(byte[] buf, int offset, byte[] expect)
	{
		if (offset < 0 || offset + expect.Length > buf.Length)
		{
			return false;
		}
		for (int i = 0; i < expect.Length; i++)
		{
			if (buf[offset + i] != expect[i])
			{
				return false;
			}
		}
		return true;
	}

	internal static void SaveRaw(ResourceFile_GTA5_pc<ParticleEffectsList> src, byte[] patchedGraphics, string outPath)
	{
		ResourceFile_GTA5_pc resourceFile_GTA5_pc = new ResourceFile_GTA5_pc();
		resourceFile_GTA5_pc.Version = src.Version;
		resourceFile_GTA5_pc.SystemData = src.SystemData;
		resourceFile_GTA5_pc.GraphicsData = patchedGraphics;
		resourceFile_GTA5_pc.SystemPagesDiv16 = src.SystemPagesDiv16;
		resourceFile_GTA5_pc.SystemPagesDiv8 = src.SystemPagesDiv8;
		resourceFile_GTA5_pc.SystemPagesDiv4 = src.SystemPagesDiv4;
		resourceFile_GTA5_pc.SystemPagesDiv2 = src.SystemPagesDiv2;
		resourceFile_GTA5_pc.SystemPagesMul1 = src.SystemPagesMul1;
		resourceFile_GTA5_pc.SystemPagesMul2 = src.SystemPagesMul2;
		resourceFile_GTA5_pc.SystemPagesMul4 = src.SystemPagesMul4;
		resourceFile_GTA5_pc.SystemPagesMul8 = src.SystemPagesMul8;
		resourceFile_GTA5_pc.SystemPagesMul16 = src.SystemPagesMul16;
		resourceFile_GTA5_pc.SystemPagesSizeShift = src.SystemPagesSizeShift;
		resourceFile_GTA5_pc.GraphicsPagesDiv16 = src.GraphicsPagesDiv16;
		resourceFile_GTA5_pc.GraphicsPagesDiv8 = src.GraphicsPagesDiv8;
		resourceFile_GTA5_pc.GraphicsPagesDiv4 = src.GraphicsPagesDiv4;
		resourceFile_GTA5_pc.GraphicsPagesDiv2 = src.GraphicsPagesDiv2;
		resourceFile_GTA5_pc.GraphicsPagesMul1 = src.GraphicsPagesMul1;
		resourceFile_GTA5_pc.GraphicsPagesMul2 = src.GraphicsPagesMul2;
		resourceFile_GTA5_pc.GraphicsPagesMul4 = src.GraphicsPagesMul4;
		resourceFile_GTA5_pc.GraphicsPagesMul8 = src.GraphicsPagesMul8;
		resourceFile_GTA5_pc.GraphicsPagesMul16 = src.GraphicsPagesMul16;
		resourceFile_GTA5_pc.GraphicsPagesSizeShift = src.GraphicsPagesSizeShift;
		resourceFile_GTA5_pc.Save(outPath);
	}
}
