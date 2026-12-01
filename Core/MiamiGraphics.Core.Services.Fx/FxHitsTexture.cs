using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using ImageMagick;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxHitsTexture
{
	public const string YtdPath = "x64/textures/graphics.ytd";

	public const string TextureName = "dmg_overlay_fade";

	public static byte[]? Extract(byte[]? ytd)
	{
		return Inspect(ytd).Dds;
	}

	public static bool FieldsLost(byte[]? ytd)
	{
		return Inspect(ytd).Lost;
	}

	public static bool InPlace(byte[]? ytd, byte[] dds)
	{
		(byte[]? Dds, bool Lost) tuple = Inspect(ytd);
		var (a, _) = tuple;
		if (!tuple.Lost)
		{
			return Same(a, dds);
		}
		return false;
	}

	private static (byte[]? Dds, bool Lost) Inspect(byte[]? ytd)
	{
		if (ytd == null || ytd.Length == 0)
		{
			return (Dds: null, Lost: false);
		}
		try
		{
			YtdFile ytdFile = new YtdFile();
			ytdFile.Load(ytd);
			List<Texture> list = ytdFile.TextureDict?.Textures?.data_items?.Where((Texture x) => x != null).ToList() ?? new List<Texture>();
			Texture texture = list.FirstOrDefault((Texture x) => string.Equals(x.Name, "dmg_overlay_fade", StringComparison.OrdinalIgnoreCase));
			return (texture == null) ? (Dds: null, Lost: false) : (Dds: DDSIO.GetDDSFile(texture), Lost: FieldsDonor(list, texture) != null);
		}
		catch (Exception ex)
		{
			Console.WriteLine("[FxHits] graphics.ytd не читается: " + ex.Message);
			return (Dds: null, Lost: false);
		}
	}

	private static Texture? FieldsDonor(List<Texture> items, Texture overlay)
	{
		if (overlay.VFT == 0)
		{
			return items.FirstOrDefault((Texture x) => x != overlay && x.VFT != 0);
		}
		return null;
	}

	private static void CopyFields(Texture from, Texture to)
	{
		to.VFT = from.VFT;
		to.Unknown_4h = from.Unknown_4h;
		to.Unknown_30h = from.Unknown_30h;
		to.Unknown_32h = from.Unknown_32h;
	}

	public static byte[] Apply(byte[] baseYtd, byte[] dds)
	{
		try
		{
			YtdFile ytdFile = new YtdFile();
			ytdFile.Load(baseYtd);
			List<Texture> list = ytdFile.TextureDict?.Textures?.data_items?.Where((Texture t) => t != null).ToList() ?? throw new InvalidDataException("в graphics.ytd нет текстур");
			Texture texture = DDSIO.GetTexture(dds);
			byte[] array = texture?.Data?.FullData;
			if (array == null || array.Length <= 0)
			{
				throw new InvalidDataException("пустая картинка");
			}
			int num = list.FindIndex((Texture t) => string.Equals(t.Name, "dmg_overlay_fade", StringComparison.OrdinalIgnoreCase));
			if (num >= 0)
			{
				Texture texture2 = list[num];
				texture2.Width = texture.Width;
				texture2.Height = texture.Height;
				texture2.Depth = texture.Depth;
				texture2.Stride = texture.Stride;
				texture2.Format = texture.Format;
				texture2.Levels = texture.Levels;
				texture2.Data = texture.Data;
				Texture texture3 = FieldsDonor(list, texture2);
				if (texture3 != null)
				{
					CopyFields(texture3, texture2);
				}
			}
			else
			{
				texture.Name = "dmg_overlay_fade";
				texture.NameHash = JenkHash.GenHash("dmg_overlay_fade");
				Texture texture4 = list.FirstOrDefault();
				if (texture4 != null)
				{
					CopyFields(texture4, texture);
				}
				list.Add(texture);
			}
			ytdFile.TextureDict.BuildFromTextureList(list);
			byte[] array2 = ytdFile.Save();
			if (array2 == null || array2.Length == 0)
			{
				throw new InvalidDataException("пустой graphics.ytd после сборки");
			}
			return array2;
		}
		catch (FxException)
		{
			throw;
		}
		catch (Exception ex2)
		{
			Console.WriteLine($"[FxHits] картинка не встала: {ex2}");
			throw new FxException("hitsTexture", ("message", ex2.Message));
		}
	}

	public static bool Same(byte[]? a, byte[]? b)
	{
		if (a != null && b != null)
		{
			return a.AsSpan().SequenceEqual(b);
		}
		return false;
	}

	public static byte[] PreviewPng(byte[] dds)
	{
		Texture texture = DDSIO.GetTexture(dds) ?? throw new InvalidDataException("картинка не читается");
		byte[] pixels = DDSIO.GetPixels(texture, 0);
		int width = texture.Width;
		int height = texture.Height;
		byte[] array = new byte[width * height];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = pixels[i * 4 + 2];
		}
		using MagickImage magickImage = new MagickImage(array, new MagickReadSettings
		{
			Width = (uint)width,
			Height = (uint)height,
			Format = MagickFormat.Gray,
			Depth = 8u
		});
		if (magickImage.Width > 256 || magickImage.Height > 256)
		{
			magickImage.Resize(new MagickGeometry(256u, 256u));
		}
		magickImage.ColorType = ColorType.Grayscale;
		return magickImage.ToByteArray(MagickFormat.Png);
	}

	public static int PeakRed(byte[] dds)
	{
		try
		{
			Texture texture = DDSIO.GetTexture(dds);
			if (texture == null)
			{
				return 255;
			}
			byte[] pixels = DDSIO.GetPixels(texture, 0);
			int num = 0;
			for (int i = 2; i < pixels.Length; i += 4)
			{
				if (num >= 255)
				{
					break;
				}
				if (pixels[i] > num)
				{
					num = pixels[i];
				}
			}
			return num;
		}
		catch
		{
			return 255;
		}
	}
}
