using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using ImageMagick;

namespace MiamiGraphics.Core.Services;

public static class GunSkinTextures
{
	public sealed record TexInfo(string Name, int Width, int Height, string Role, byte[] Png);

	public static List<TexInfo> List(string gunDir)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		List<TexInfo> list = new List<TexInfo>();
		foreach (string item in EnumerateResourceFiles(gunDir))
		{
			Texture[] array = LoadDict(item)?.Textures?.data_items;
			if (array == null)
			{
				continue;
			}
			Texture[] array2 = array;
			foreach (Texture texture in array2)
			{
				if (texture != null && texture.Name != null && hashSet.Add(texture.Name))
				{
					byte[] png;
					try
					{
						png = ToPng(texture);
					}
					catch
					{
						continue;
					}
					list.Add(new TexInfo(texture.Name, texture.Width, texture.Height, RoleOf(texture.Name), png));
				}
			}
		}
		return list;
	}

	public static List<string> Replace(string gunDir, string name, byte[] pngBytes)
	{
		(byte[] Bgra, int Width, int Height) tuple = PngToBgra(pngBytes);
		byte[] item = tuple.Bgra;
		int item2 = tuple.Width;
		int item3 = tuple.Height;
		List<(string, byte[])> list = new List<(string, byte[])>();
		foreach (string item4 in EnumerateResourceFiles(gunDir))
		{
			if (item4.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase))
			{
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(File.ReadAllBytes(item4));
				if (Mutate(ydrFile.Drawable?.ShaderGroup?.TextureDictionary, name, item, item2, item3))
				{
					list.Add((item4, ydrFile.Save()));
				}
			}
			else
			{
				YtdFile ytdFile = new YtdFile();
				ytdFile.Load(File.ReadAllBytes(item4));
				if (Mutate(ytdFile.TextureDict, name, item, item2, item3))
				{
					list.Add((item4, ytdFile.Save()));
				}
			}
		}
		List<string> list2 = new List<string>();
		foreach (var (path, bytes) in list)
		{
			File.WriteAllBytes(path, bytes);
			list2.Add(Path.GetFileName(path));
		}
		return list2;
	}

	private static IEnumerable<string> EnumerateResourceFiles(string dir)
	{
		return from f in Directory.GetFiles(dir)
			where f.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)
			orderby f
			select f;
	}

	private static TextureDictionary LoadDict(string file)
	{
		try
		{
			if (file.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase))
			{
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(File.ReadAllBytes(file));
				return ydrFile.Drawable?.ShaderGroup?.TextureDictionary;
			}
			YtdFile ytdFile = new YtdFile();
			ytdFile.Load(File.ReadAllBytes(file));
			return ytdFile.TextureDict;
		}
		catch
		{
			return null;
		}
	}

	private static bool Mutate(TextureDictionary td, string name, byte[] bgra, int w, int h)
	{
		Texture texture = td?.Textures?.data_items?.FirstOrDefault((Texture t) => string.Equals(t?.Name, name, StringComparison.OrdinalIgnoreCase));
		if (texture == null)
		{
			return false;
		}
		texture.Width = (ushort)w;
		texture.Height = (ushort)h;
		texture.Depth = 1;
		texture.Stride = (ushort)(w * 4);
		texture.Format = TextureFormat.D3DFMT_A8R8G8B8;
		texture.Levels = 1;
		texture.Data = new TextureData
		{
			FullData = bgra
		};
		return true;
	}

	private static string RoleOf(string name)
	{
		string text = (name ?? string.Empty).ToLowerInvariant();
		if (text.Contains("_n") || text.Contains("normal") || text.Contains("bump"))
		{
			return "normal";
		}
		if (text.Contains("spec") || text.Contains("_s"))
		{
			return "spec";
		}
		return "diffuse";
	}

	internal static byte[] ToPng(Texture tex)
	{
		byte[] array = null;
		try
		{
			array = DDSIO.GetPixels(tex, 0);
		}
		catch
		{
		}
		int width = tex.Width;
		int height = tex.Height;
		if (array != null && width > 0 && height > 0 && array.Length >= (long)width * (long)height * 4)
		{
			return BgraToPng(array, width, height);
		}
		byte[] dDSFile = DDSIO.GetDDSFile(tex);
		if (dDSFile == null || dDSFile.Length == 0)
		{
			throw new InvalidOperationException($"decode failed '{tex.Name}' ({tex.Format})");
		}
		using MagickImage magickImage = new MagickImage(dDSFile, new MagickReadSettings
		{
			Format = MagickFormat.Dds
		});
		magickImage.Format = MagickFormat.Png32;
		using MemoryStream memoryStream = new MemoryStream();
		magickImage.Write(memoryStream, MagickFormat.Png);
		return memoryStream.ToArray();
	}

	private static byte[] BgraToPng(byte[] bgra, int w, int h)
	{
		using Bitmap bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);
		Rectangle rect = new Rectangle(0, 0, w, h);
		BitmapData bitmapData = bitmap.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
		try
		{
			int num = w * 4;
			for (int i = 0; i < h; i++)
			{
				Marshal.Copy(bgra, i * num, bitmapData.Scan0 + i * bitmapData.Stride, num);
			}
		}
		finally
		{
			bitmap.UnlockBits(bitmapData);
		}
		using MemoryStream memoryStream = new MemoryStream();
		bitmap.Save(memoryStream, ImageFormat.Png);
		return memoryStream.ToArray();
	}

	internal static (byte[] Bgra, int Width, int Height) PngToBgra(byte[] png)
	{
		using MemoryStream stream = new MemoryStream(png);
		using Bitmap bitmap = new Bitmap(stream);
		using Bitmap bitmap2 = new Bitmap(bitmap.Width, bitmap.Height, PixelFormat.Format32bppArgb);
		using (Graphics graphics = Graphics.FromImage(bitmap2))
		{
			graphics.CompositingMode = CompositingMode.SourceCopy;
			graphics.DrawImage(bitmap, 0, 0, bitmap.Width, bitmap.Height);
		}
		int width = bitmap2.Width;
		int height = bitmap2.Height;
		Rectangle rect = new Rectangle(0, 0, width, height);
		BitmapData bitmapData = bitmap2.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			byte[] array = new byte[width * height * 4];
			int num = width * 4;
			for (int i = 0; i < height; i++)
			{
				Marshal.Copy(bitmapData.Scan0 + i * bitmapData.Stride, array, i * num, num);
			}
			return (Bgra: array, Width: width, Height: height);
		}
		finally
		{
			bitmap2.UnlockBits(bitmapData);
		}
	}
}
