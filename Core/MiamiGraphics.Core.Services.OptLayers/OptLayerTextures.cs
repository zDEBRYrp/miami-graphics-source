using System;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;
using CodeWalker.Utils;

namespace MiamiGraphics.Core.Services.OptLayers;

public static class OptLayerTextures
{
	public sealed record Result(byte[]? Bytes, int Textures, int Shrunk, int Skipped, long BytesBefore, long BytesAfter);

	public enum Drop
	{
		AlreadySmall,
		Done,
		Skipped
	}

	public static readonly int[] Caps = new int[4] { 128, 64, 32, 16 };

	private static readonly Regex LookupName = new Regex("(_pal$|_pal_|_lut$|palette)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public static bool IsLookupTexture(string? name, int width, int height)
	{
		if (name != null && LookupName.IsMatch(name))
		{
			return true;
		}
		if (height <= 8)
		{
			return width >= 16 * height;
		}
		return false;
	}

	private static bool IsBlock(TextureFormat f)
	{
		switch (f)
		{
		case TextureFormat.D3DFMT_BC7:
		case TextureFormat.D3DFMT_ATI1:
		case TextureFormat.D3DFMT_DXT1:
		case TextureFormat.D3DFMT_ATI2:
		case TextureFormat.D3DFMT_DXT3:
		case TextureFormat.D3DFMT_DXT5:
			return true;
		default:
			return false;
		}
	}

	public static Result ShrinkTo(byte[] ytdRsc, int cap)
	{
		if (Array.IndexOf(Caps, cap) < 0)
		{
			throw new ArgumentOutOfRangeException("cap");
		}
		YtdFile ytdFile;
		try
		{
			ytdFile = new YtdFile();
			ytdFile.Load(ytdRsc);
		}
		catch
		{
			return new Result(null, 0, 0, 0, ytdRsc.Length, ytdRsc.Length);
		}
		Texture[] array = ytdFile.TextureDict?.Textures?.data_items;
		if (array == null || array.Length == 0)
		{
			return new Result(null, 0, 0, 0, ytdRsc.Length, ytdRsc.Length);
		}
		int num = 0;
		int num2 = 0;
		Texture[] array2 = array;
		foreach (Texture texture in array2)
		{
			if (texture != null)
			{
				switch (DropTo(texture, cap))
				{
				case Drop.Done:
					num++;
					break;
				case Drop.Skipped:
					num2++;
					break;
				}
			}
		}
		if (num == 0)
		{
			return new Result(null, array.Length, 0, num2, ytdRsc.Length, ytdRsc.Length);
		}
		try
		{
			byte[] array3 = ytdFile.Save();
			return new Result(array3, array.Length, num, num2, ytdRsc.Length, array3.Length);
		}
		catch
		{
			return new Result(null, array.Length, 0, array.Length, ytdRsc.Length, ytdRsc.Length);
		}
	}

	public static Drop DropTo(Texture tex, int cap)
	{
		if (Math.Max(tex.Width, tex.Height) <= cap)
		{
			return Drop.AlreadySmall;
		}
		byte[] array = tex.Data?.FullData;
		if (array == null)
		{
			return Drop.Skipped;
		}
		if (tex.Format == 0 || tex.Depth > 1 || tex.Levels < 2)
		{
			return Drop.Skipped;
		}
		if (IsLookupTexture(tex.Name, tex.Width, tex.Height))
		{
			return Drop.Skipped;
		}
		int num = tex.CalcDataSize();
		if (num <= 0 || array.Length != num)
		{
			return Drop.Skipped;
		}
		int num2 = ((!IsBlock(tex.Format)) ? 1 : 4);
		DDSIO.DXGI_FORMAT dXGIFormat = DDSIO.GetDXGIFormat(tex.Format);
		int num3 = tex.Width;
		int num4 = tex.Height;
		int num5 = tex.Levels;
		int num6 = 0;
		int num7 = 0;
		while (Math.Max(num3, num4) > cap && num5 > 1 && Math.Min(num3, num4) / 2 >= num2)
		{
			DDSIO.DXTex.ComputePitch(dXGIFormat, num3, num4, out var _, out var slicePitch, 0u);
			if (slicePitch <= 0)
			{
				return Drop.Skipped;
			}
			num6 += slicePitch;
			num3 /= 2;
			num4 /= 2;
			num5--;
			num7++;
		}
		if (num7 == 0)
		{
			return Drop.Skipped;
		}
		if (num6 >= array.Length)
		{
			return Drop.Skipped;
		}
		ushort width = tex.Width;
		ushort height = tex.Height;
		byte levels = tex.Levels;
		ushort stride = tex.Stride;
		tex.Width = (ushort)num3;
		tex.Height = (ushort)num4;
		tex.Levels = (byte)num5;
		if (tex.CalcDataSize() != array.Length - num6)
		{
			tex.Width = width;
			tex.Height = height;
			tex.Levels = levels;
			tex.Stride = stride;
			return Drop.Skipped;
		}
		tex.Data.FullData = array[num6..];
		tex.Stride = (ushort)(stride >> num7);
		return Drop.Done;
	}
}
