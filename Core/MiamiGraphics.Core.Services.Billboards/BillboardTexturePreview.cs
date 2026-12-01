using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using ImageMagick;

namespace MiamiGraphics.Core.Services.Billboards;

public static class BillboardTexturePreview
{
	private static readonly int[] Sizes = new int[5] { 64, 128, 256, 512, 1024 };

	public static int ClampSize(int size)
	{
		int[] sizes = Sizes;
		foreach (int num in sizes)
		{
			if (size <= num)
			{
				return num;
			}
		}
		return Sizes[^1];
	}

	public static byte[]? Get(BillboardGameReader reader, string file, string at, string textureName, int size, string cacheDir)
	{
		if (reader == null || string.IsNullOrWhiteSpace(textureName))
		{
			return null;
		}
		size = ClampSize(size);
		string text = null;
		try
		{
			string text2 = reader.IdentityOf(file, at);
			if (text2.StartsWith("missing:", StringComparison.Ordinal))
			{
				return null;
			}
			string s = $"{text2}|{file}|{textureName}|{size}".ToLowerInvariant();
			string path = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant() + ".webp";
			if (!string.IsNullOrEmpty(cacheDir))
			{
				text = Path.Combine(cacheDir, path);
				if (File.Exists(text))
				{
					return File.ReadAllBytes(text);
				}
			}
		}
		catch
		{
			text = null;
		}
		BillboardSource billboardSource = reader.ReadEffective(file, at);
		if ((object)billboardSource == null)
		{
			return null;
		}
		ResourceEditor resourceEditor;
		try
		{
			resourceEditor = ResourceEditor.Open(billboardSource.Bytes, file);
		}
		catch (InvalidDataException)
		{
			return null;
		}
		ResTexture resTexture = resourceEditor.Find(textureName);
		if (resTexture == null || resTexture.Format == ResTexFormat.Other)
		{
			return null;
		}
		int level = 0;
		for (int i = 0; i < resTexture.Levels; i++)
		{
			int val = Math.Max(1, resTexture.Width >> i);
			int val2 = Math.Max(1, resTexture.Height >> i);
			level = i;
			if (Math.Max(val, val2) <= size)
			{
				break;
			}
		}
		var (array, width, height) = resourceEditor.DecodeLevel(resTexture, level);
		byte[] array2;
		using (MagickImage magickImage = new MagickImage(array, new PixelReadSettings((uint)width, (uint)height, StorageType.Char, PixelMapping.RGBA)))
		{
			magickImage.Format = MagickFormat.WebP;
			magickImage.Quality = 90u;
			array2 = magickImage.ToByteArray();
		}
		if (text != null)
		{
			try
			{
				Directory.CreateDirectory(Path.GetDirectoryName(text));
				string text3 = text + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
				File.WriteAllBytes(text3, array2);
				File.Move(text3, text, overwrite: true);
			}
			catch
			{
			}
		}
		return array2;
	}
}
