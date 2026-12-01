using System;
using System.Linq;
using System.Text;
using ImageMagick;
using ImageMagick.Drawing;

namespace MiamiGraphics.Core.Services.ReduxShots;

public static class ShotMask
{
	public static byte[] Blur(byte[] mask, int w, int h, double sigma)
	{
		using MagickImage magickImage = new MagickImage();
		magickImage.ReadPixels(mask, new PixelReadSettings((uint)w, (uint)h, StorageType.Char, "R"));
		magickImage.VirtualPixelMethod = VirtualPixelMethod.Edge;
		magickImage.Blur(0.0, sigma);
		using IUnsafePixelCollection<ushort> unsafePixelCollection = magickImage.GetPixelsUnsafe();
		return unsafePixelCollection.ToByteArray("R") ?? new byte[w * h];
	}

	public static byte[] Shift(byte[] mask, int w, int h, int dx, int dy)
	{
		byte[] array = new byte[mask.Length];
		for (int i = 0; i < h; i++)
		{
			int num = i - dy;
			if (num < 0 || num >= h)
			{
				continue;
			}
			for (int j = 0; j < w; j++)
			{
				int num2 = j - dx;
				if (num2 >= 0 && num2 < w)
				{
					array[i * w + j] = mask[num * w + num2];
				}
			}
		}
		return array;
	}

	public static void Paste(byte[] dst, int w, int h, byte[] src, int gw, int gh, int x, int y)
	{
		for (int i = 0; i < gh; i++)
		{
			int num = y + i;
			if (num < 0 || num >= h)
			{
				continue;
			}
			for (int j = 0; j < gw; j++)
			{
				int num2 = x + j;
				if (num2 >= 0 && num2 < w)
				{
					dst[num * w + num2] = src[i * gw + j];
				}
			}
		}
	}

	public static (byte[] Mask, int W, int H, double Advance) Text(string ttf, int sizePx, string text, int pad = 4)
	{
		double ascent;
		double descent;
		double textWidth;
		using (MagickImage magickImage = new MagickImage(MagickColors.Black, 1u, 1u))
		{
			magickImage.Settings.Font = ttf;
			magickImage.Settings.FontPointsize = sizePx;
			ITypeMetric? typeMetric = magickImage.FontTypeMetrics(text) ?? throw new InvalidOperationException("метрики шрифта");
			ascent = typeMetric.Ascent;
			descent = typeMetric.Descent;
			textWidth = typeMetric.TextWidth;
		}
		int num = (int)Math.Ceiling(ascent);
		int num2 = Math.Max(1, (int)Math.Ceiling(textWidth) + sizePx / 2 + pad);
		int num3 = Math.Max(1, num + (int)Math.Ceiling(Math.Abs(descent)) + sizePx / 4 + pad);
		using MagickImage magickImage2 = new MagickImage(MagickColors.Black, (uint)num2, (uint)num3);
		new Drawables().Font(ttf).FontPointSize(sizePx).FillColor(MagickColors.White)
			.Text(0.0, num, text)
			.Draw(magickImage2);
		using IUnsafePixelCollection<ushort> unsafePixelCollection = magickImage2.GetPixelsUnsafe();
		return (Mask: unsafePixelCollection.ToByteArray("R") ?? new byte[num2 * num3], W: num2, H: num3, Advance: textWidth);
	}

	public static (byte[] Mask, int W) StretchX(byte[] mask, int w, int h, double k)
	{
		int num = Math.Max(1, (int)Math.Round((double)w * k));
		using MagickImage magickImage = new MagickImage();
		magickImage.ReadPixels(mask, new PixelReadSettings((uint)w, (uint)h, StorageType.Char, "R"));
		magickImage.FilterType = FilterType.Lanczos;
		magickImage.Resize(new MagickGeometry((uint)num, (uint)h)
		{
			IgnoreAspectRatio = true
		});
		using IUnsafePixelCollection<ushort> unsafePixelCollection = magickImage.GetPixelsUnsafe();
		return (Mask: unsafePixelCollection.ToByteArray("R") ?? new byte[num * h], W: num);
	}

	public static void PasteMasked(byte[] dst, int w, int h, byte[] src, byte[] mask, int gw, int gh, int x, int y)
	{
		for (int i = 0; i < gh; i++)
		{
			int num = y + i;
			if (num < 0 || num >= h)
			{
				continue;
			}
			for (int j = 0; j < gw; j++)
			{
				int num2 = x + j;
				if (num2 >= 0 && num2 < w)
				{
					int num3 = mask[i * gw + j];
					if (num3 != 0)
					{
						int num4 = num * w + num2;
						int num5 = dst[num4] * (255 - num3) + src[i * gw + j] * num3 + 128;
						dst[num4] = (byte)((num5 >> 8) + num5 >> 8);
					}
				}
			}
		}
	}

	public static bool HasGlyphs(string ttf, string text)
	{
		byte[] array = Glyph('\ue000'.ToString());
		foreach (string item in (from r in text.EnumerateRunes()
			where !Rune.IsWhiteSpace(r)
			select r.ToString()).Distinct())
		{
			if (Glyph(item).AsSpan().SequenceEqual(array))
			{
				return false;
			}
		}
		return true;
		byte[] Glyph(string ch)
		{
			using MagickImage magickImage = new MagickImage(MagickColors.Black, 80u, 80u);
			new Drawables().Font(ttf).FontPointSize(40.0).FillColor(MagickColors.White)
				.Text(10.0, 50.0, ch)
				.Draw(magickImage);
			using IUnsafePixelCollection<ushort> unsafePixelCollection = magickImage.GetPixelsUnsafe();
			return unsafePixelCollection.ToByteArray("R") ?? Array.Empty<byte>();
		}
	}

	public static bool HasDigits(string ttf)
	{
		byte[] notdef = Glyph("\ue000");
		return "0123456789".Count((char d) => !Glyph(d.ToString()).AsSpan().SequenceEqual(notdef)) >= 9;
		byte[] Glyph(string ch)
		{
			using MagickImage magickImage = new MagickImage(MagickColors.Black, 80u, 80u);
			new Drawables().Font(ttf).FontPointSize(40.0).FillColor(MagickColors.White)
				.Text(10.0, 50.0, ch)
				.Draw(magickImage);
			using IUnsafePixelCollection<ushort> unsafePixelCollection = magickImage.GetPixelsUnsafe();
			return unsafePixelCollection.ToByteArray("R") ?? Array.Empty<byte>();
		}
	}
}
