using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using ImageMagick;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Gunsmith;

public static class TextureCodec
{
	public static byte[] ToPng(Texture tex)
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
			throw new InvalidOperationException(Loc.T("error.textureDecodeFailed", ("name", tex.Name), ("format", tex.Format)));
		}
		using MagickImage magickImage = new MagickImage(dDSFile);
		magickImage.Format = MagickFormat.Png32;
		using MemoryStream memoryStream = new MemoryStream();
		magickImage.Write(memoryStream, MagickFormat.Png);
		return memoryStream.ToArray();
	}

	public static byte[] BgraToPng(byte[] bgra, int w, int h)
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

	public static byte[] ResizePng(byte[] png, int max)
	{
		using MemoryStream stream = new MemoryStream(png);
		using Bitmap bitmap = new Bitmap(stream);
		if (bitmap.Width <= max && bitmap.Height <= max)
		{
			return png;
		}
		double num = Math.Min((double)max / (double)bitmap.Width, (double)max / (double)bitmap.Height);
		int width = Math.Max(1, (int)((double)bitmap.Width * num));
		int height = Math.Max(1, (int)((double)bitmap.Height * num));
		using Bitmap bitmap2 = new Bitmap(width, height, PixelFormat.Format32bppArgb);
		using (Graphics graphics = Graphics.FromImage(bitmap2))
		{
			graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
			graphics.DrawImage(bitmap, 0, 0, width, height);
		}
		using MemoryStream memoryStream = new MemoryStream();
		bitmap2.Save(memoryStream, ImageFormat.Png);
		return memoryStream.ToArray();
	}

	public static (byte[] Bgra, int Width, int Height) PngToBgra(byte[] png)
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
