using System;
using ImageMagick;

namespace MiamiGraphics.Core.Services.ReduxShots;

public sealed class ShotImage
{
	public int Width { get; }

	public int Height { get; }

	public byte[] Px { get; }

	public ShotImage(int width, int height, byte[]? px = null)
	{
		Width = width;
		Height = height;
		Px = px ?? new byte[width * height * 4];
	}

	public static ShotImage Load(string path)
	{
		using MagickImage m = new MagickImage(path);
		return FromMagick(m);
	}

	public static ShotImage FromMagick(MagickImage m)
	{
		if (!m.HasAlpha)
		{
			m.Alpha(AlphaOption.Opaque);
		}
		using IUnsafePixelCollection<ushort> unsafePixelCollection = m.GetPixelsUnsafe();
		byte[] px = unsafePixelCollection.ToByteArray(PixelMapping.RGBA) ?? throw new InvalidOperationException("пустой кадр");
		return new ShotImage((int)m.Width, (int)m.Height, px);
	}

	public MagickImage ToMagick()
	{
		MagickImage magickImage = new MagickImage();
		magickImage.ReadPixels(Px, new PixelReadSettings((uint)Width, (uint)Height, StorageType.Char, PixelMapping.RGBA));
		return magickImage;
	}

	public ShotImage Clone()
	{
		return new ShotImage(Width, Height, (byte[])Px.Clone());
	}

	public void SavePng(string path)
	{
		using MagickImage magickImage = ToMagick();
		magickImage.Write(path, MagickFormat.Png);
	}

	public void SaveWebp(string path, int quality = 92)
	{
		using MagickImage magickImage = ToMagick();
		magickImage.Alpha(AlphaOption.Off);
		magickImage.Quality = (uint)quality;
		magickImage.Settings.SetDefine(MagickFormat.WebP, "method", "6");
		magickImage.Write(path, MagickFormat.WebP);
	}

	public ShotImage Resize(int w, int h)
	{
		using MagickImage magickImage = ToMagick();
		magickImage.FilterType = FilterType.Lanczos;
		magickImage.Resize(new MagickGeometry((uint)w, (uint)h)
		{
			IgnoreAspectRatio = true
		});
		return FromMagick(magickImage);
	}

	public ShotImage Crop(int x, int y, int w, int h)
	{
		ShotImage shotImage = new ShotImage(w, h);
		for (int i = 0; i < h; i++)
		{
			int num = y + i;
			if (num < 0 || num >= Height)
			{
				continue;
			}
			for (int j = 0; j < w; j++)
			{
				int num2 = x + j;
				if (num2 >= 0 && num2 < Width)
				{
					Buffer.BlockCopy(Px, (num * Width + num2) * 4, shotImage.Px, (i * w + j) * 4, 4);
				}
			}
		}
		return shotImage;
	}

	public void AlphaComposite(ShotImage src, int dx, int dy)
	{
		int num = Math.Max(0, -dx);
		int num2 = Math.Max(0, -dy);
		int num3 = Math.Max(0, dx);
		int num4 = Math.Max(0, dy);
		int num5 = Math.Min(src.Width - num, Width - num3);
		int num6 = Math.Min(src.Height - num2, Height - num4);
		if (num5 <= 0 || num6 <= 0)
		{
			return;
		}
		byte[] px = src.Px;
		byte[] px2 = Px;
		for (int i = 0; i < num6; i++)
		{
			int num7 = ((num2 + i) * src.Width + num) * 4;
			int num8 = ((num4 + i) * Width + num3) * 4;
			int num9 = 0;
			while (num9 < num5)
			{
				uint num10 = px[num7 + 3];
				if (num10 != 0)
				{
					uint num11 = px2[num8 + 3] * (255 - num10);
					uint num12 = num10 * 255 + num11;
					uint num13 = num10 * 255 * 255 * 128 / num12;
					uint num14 = 32640 - num13;
					for (int j = 0; j < 3; j++)
					{
						uint num15 = px[num7 + j] * num13 + px2[num8 + j] * num14 + 16384;
						px2[num8 + j] = (byte)((num15 >> 8) + num15 >> 8 >> 7);
					}
					uint num16 = num12 + 128;
					px2[num8 + 3] = (byte)((num16 >> 8) + num16 >> 8);
				}
				num9++;
				num7 += 4;
				num8 += 4;
			}
		}
	}

	public void Paste(ShotImage src, int dx, int dy)
	{
		for (int i = 0; i < src.Height; i++)
		{
			int num = dy + i;
			if (num >= 0 && num < Height)
			{
				int num2 = Math.Max(0, -dx);
				int num3 = Math.Min(src.Width, Width - dx);
				if (num3 > num2)
				{
					Buffer.BlockCopy(src.Px, (i * src.Width + num2) * 4, Px, (num * Width + dx + num2) * 4, (num3 - num2) * 4);
				}
			}
		}
	}

	public void PasteMasked(ShotImage src, int dx, int dy)
	{
		for (int i = 0; i < src.Height; i++)
		{
			int num = dy + i;
			if (num < 0 || num >= Height)
			{
				continue;
			}
			for (int j = 0; j < src.Width; j++)
			{
				int num2 = dx + j;
				if (num2 < 0 || num2 >= Width)
				{
					continue;
				}
				int num3 = (i * src.Width + j) * 4;
				int num4 = (num * Width + num2) * 4;
				int num5 = src.Px[num3 + 3];
				if (num5 != 0)
				{
					for (int k = 0; k < 4; k++)
					{
						int num6 = Px[num4 + k] * (255 - num5) + src.Px[num3 + k] * num5 + 128;
						Px[num4 + k] = (byte)((num6 >> 8) + num6 >> 8);
					}
				}
			}
		}
	}

	public void FillMask(byte[] mask, int mw, int mh, int dx, int dy, byte r, byte g, byte b, byte a = byte.MaxValue)
	{
		Span<int> span = stackalloc int[4] { r, g, b, a };
		for (int i = 0; i < mh; i++)
		{
			int num = dy + i;
			if (num < 0 || num >= Height)
			{
				continue;
			}
			for (int j = 0; j < mw; j++)
			{
				int num2 = dx + j;
				if (num2 < 0 || num2 >= Width)
				{
					continue;
				}
				int num3 = mask[i * mw + j];
				if (num3 != 0)
				{
					int num4 = (num * Width + num2) * 4;
					for (int k = 0; k < 4; k++)
					{
						int num5 = Px[num4 + k] * (255 - num3) + span[k] * num3 + 128;
						Px[num4 + k] = (byte)((num5 >> 8) + num5 >> 8);
					}
				}
			}
		}
	}

	public (int X0, int Y0, int X1, int Y1)? BBox()
	{
		int num = int.MaxValue;
		int num2 = int.MaxValue;
		int num3 = -1;
		int num4 = -1;
		for (int i = 0; i < Height; i++)
		{
			for (int j = 0; j < Width; j++)
			{
				if (Px[(i * Width + j) * 4 + 3] != 0)
				{
					if (j < num)
					{
						num = j;
					}
					if (j > num3)
					{
						num3 = j;
					}
					if (i < num2)
					{
						num2 = i;
					}
					if (i > num4)
					{
						num4 = i;
					}
				}
			}
		}
		if (num3 >= 0)
		{
			return (num, num2, num3 + 1, num4 + 1);
		}
		return null;
	}

	public ShotImage ResizeBox(int w, int h)
	{
		double[] array = new double[Width * Height * 4];
		for (int i = 0; i < Px.Length; i += 4)
		{
			int num = Px[i + 3];
			for (int j = 0; j < 3; j++)
			{
				int num2 = Px[i + j] * num + 128;
				array[i + j] = (num2 >> 8) + num2 >> 8;
			}
			array[i + 3] = num;
		}
		double[] array2 = new double[w * Height * 4];
		double num3 = (double)Width / (double)w;
		for (int k = 0; k < w; k++)
		{
			double num4 = (double)k * num3;
			double num5 = num4 + num3;
			for (int l = (int)Math.Floor(num4); l < Math.Min(Width, (int)Math.Ceiling(num5)); l++)
			{
				double num6 = Math.Min(num5, l + 1) - Math.Max(num4, l);
				if (num6 <= 0.0)
				{
					continue;
				}
				for (int m = 0; m < Height; m++)
				{
					for (int n = 0; n < 4; n++)
					{
						array2[(m * w + k) * 4 + n] += array[(m * Width + l) * 4 + n] * num6;
					}
				}
			}
			for (int num7 = 0; num7 < Height; num7++)
			{
				for (int num8 = 0; num8 < 4; num8++)
				{
					array2[(num7 * w + k) * 4 + num8] /= num3;
				}
			}
		}
		ShotImage shotImage = new ShotImage(w, h);
		double num9 = (double)Height / (double)h;
		double[] array3 = new double[4];
		for (int num10 = 0; num10 < h; num10++)
		{
			double num11 = (double)num10 * num9;
			double num12 = num11 + num9;
			for (int num13 = 0; num13 < w; num13++)
			{
				Array.Clear(array3);
				for (int num14 = (int)Math.Floor(num11); num14 < Math.Min(Height, (int)Math.Ceiling(num12)); num14++)
				{
					double num15 = Math.Min(num12, num14 + 1) - Math.Max(num11, num14);
					if (!(num15 <= 0.0))
					{
						for (int num16 = 0; num16 < 4; num16++)
						{
							array3[num16] += array2[(num14 * w + num13) * 4 + num16] * num15;
						}
					}
				}
				int num17 = (num10 * w + num13) * 4;
				int num18 = Math.Clamp((int)Math.Round(array3[3] / num9), 0, 255);
				shotImage.Px[num17 + 3] = (byte)num18;
				for (int num19 = 0; num19 < 3; num19++)
				{
					int num20 = Math.Clamp((int)Math.Round(array3[num19] / num9), 0, 255);
					shotImage.Px[num17 + num19] = (byte)((num18 != 0) ? ((byte)Math.Min(255, 255 * num20 / num18)) : 0);
				}
			}
		}
		return shotImage;
	}

	public ShotImage ScaleNearest(int k)
	{
		ShotImage shotImage = new ShotImage(Width * k, Height * k);
		for (int i = 0; i < shotImage.Height; i++)
		{
			for (int j = 0; j < shotImage.Width; j++)
			{
				Buffer.BlockCopy(Px, (i / k * Width + j / k) * 4, shotImage.Px, (i * shotImage.Width + j) * 4, 4);
			}
		}
		return shotImage;
	}

	public static ShotImage FromMask(byte[] mask, int w, int h, byte r, byte g, byte b, double k)
	{
		ShotImage shotImage = new ShotImage(w, h);
		int num = 0;
		int num2 = 0;
		while (num < mask.Length)
		{
			shotImage.Px[num2] = r;
			shotImage.Px[num2 + 1] = g;
			shotImage.Px[num2 + 2] = b;
			shotImage.Px[num2 + 3] = (byte)(int)((double)(int)mask[num] * k / 255.0);
			num++;
			num2 += 4;
		}
		return shotImage;
	}
}
