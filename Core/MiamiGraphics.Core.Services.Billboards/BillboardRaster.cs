using System;

namespace MiamiGraphics.Core.Services.Billboards;

public static class BillboardRaster
{
	public static byte ClampByte(double v)
	{
		if (double.IsNaN(v) || v <= 0.0)
		{
			return 0;
		}
		if (v >= 255.0)
		{
			return byte.MaxValue;
		}
		return (byte)Math.Round(v, MidpointRounding.ToEven);
	}

	public static (byte R, byte G, byte B) HexBytes(string hex)
	{
		string text = BillboardLooks.NormalizeHex(hex, "#000000");
		return (R: Convert.ToByte(text.Substring(1, 2), 16), G: Convert.ToByte(text.Substring(3, 2), 16), B: Convert.ToByte(text.Substring(5, 2), 16));
	}

	private static double JsRound(double v)
	{
		return Math.Floor(v + 0.5);
	}

	public static (int W, int H) Pixels(BbEntry e, int sheetW, int sheetH)
	{
		double[] array = e.Map[0];
		double[] array2 = e.Map[1];
		double[] array3 = e.Map[2];
		double val = JsRound(Hypot((array2[0] - array[0]) * (double)sheetW, (array2[1] - array[1]) * (double)sheetH));
		double val2 = JsRound(Hypot((array3[0] - array[0]) * (double)sheetW, (array3[1] - array[1]) * (double)sheetH));
		return (W: (int)Math.Max(1.0, Math.Min(2147483647.0, val)), H: (int)Math.Max(1.0, Math.Min(2147483647.0, val2)));
	}

	private static double Hypot(double x, double y)
	{
		return Math.Sqrt(x * x + y * y);
	}

	private static void Sample(byte[] rgba, int iw, int ih, double u, double v, double[] o)
	{
		double num = u * (double)iw - 0.5;
		double num2 = v * (double)ih - 0.5;
		int num3 = (int)Math.Floor(num);
		int num4 = (int)Math.Floor(num2);
		double num5 = num - (double)num3;
		double num6 = num2 - (double)num4;
		o[0] = (o[1] = (o[2] = (o[3] = 0.0)));
		Acc(num3, num4, (1.0 - num5) * (1.0 - num6));
		Acc(num3 + 1, num4, num5 * (1.0 - num6));
		Acc(num3, num4 + 1, (1.0 - num5) * num6);
		Acc(num3 + 1, num4 + 1, num5 * num6);
		void Acc(int px, int py, double weight)
		{
			int num7 = Math.Clamp(px, 0, iw - 1);
			int num8 = (Math.Clamp(py, 0, ih - 1) * iw + num7) * 4;
			o[0] += (double)(int)rgba[num8] * weight;
			o[1] += (double)(int)rgba[num8 + 1] * weight;
			o[2] += (double)(int)rgba[num8 + 2] * weight;
			o[3] += (double)(int)rgba[num8 + 3] * weight;
		}
	}

	private static BbRgba Reduce(BbRgba image, double width, double height)
	{
		double num = (double)image.Width / width;
		double num2 = (double)image.Height / height;
		if (num < 2.0 && num2 < 2.0)
		{
			return image;
		}
		int num3 = Math.Max(1, (int)Math.Floor(num / 1.5));
		int num4 = Math.Max(1, (int)Math.Floor(num2 / 1.5));
		int num5 = Math.Max(1, image.Width / num3);
		int num6 = Math.Max(1, image.Height / num4);
		byte[] data = image.Data;
		byte[] array = new byte[num5 * num6 * 4];
		double num7 = num3 * num4;
		Span<double> span = stackalloc double[4];
		for (int i = 0; i < num6; i++)
		{
			for (int j = 0; j < num5; j++)
			{
				span.Clear();
				for (int k = 0; k < num4; k++)
				{
					int num8 = (i * num4 + k) * image.Width;
					for (int l = 0; l < num3; l++)
					{
						int num9 = (num8 + j * num3 + l) * 4;
						span[0] += (int)data[num9];
						span[1] += (int)data[num9 + 1];
						span[2] += (int)data[num9 + 2];
						span[3] += (int)data[num9 + 3];
					}
				}
				int num10 = (i * num5 + j) * 4;
				for (int m = 0; m < 4; m++)
				{
					array[num10 + m] = ClampByte(span[m] / num7);
				}
			}
		}
		return new BbRgba(array, num5, num6);
	}

	public static BbRgba FitImage(BbRgba image, int width, int height, string fit, string background, double aspect)
	{
		ArgumentNullException.ThrowIfNull(image, "image");
		byte[] array = new byte[width * height * 4];
		(byte R, byte G, byte B) tuple = HexBytes(background);
		byte item = tuple.R;
		byte item2 = tuple.G;
		byte item3 = tuple.B;
		double num = ((aspect > 0.0) ? aspect : ((double)width / (double)height));
		double num2 = (double)image.Width / (double)Math.Max(1, image.Height);
		double num3 = 0.0;
		double num4 = 0.0;
		double num5 = 1.0;
		double num6 = 1.0;
		double num7 = 0.0;
		double num8 = 0.0;
		double num9 = 1.0;
		double num10 = 1.0;
		if (fit == "cover")
		{
			if (num2 > num)
			{
				double num11 = num / num2;
				num3 = (1.0 - num11) / 2.0;
				num5 = (1.0 + num11) / 2.0;
			}
			else
			{
				double num12 = num2 / num;
				num4 = (1.0 - num12) / 2.0;
				num6 = (1.0 + num12) / 2.0;
			}
		}
		else if (fit == "contain")
		{
			if (num2 > num)
			{
				double num13 = num / num2;
				num8 = (1.0 - num13) / 2.0;
				num10 = (1.0 + num13) / 2.0;
			}
			else
			{
				double num14 = num2 / num;
				num7 = (1.0 - num14) / 2.0;
				num9 = (1.0 + num14) / 2.0;
			}
		}
		double num15 = Math.Max(1.0, JsRound((num9 - num7) * (double)width));
		double num16 = Math.Max(1.0, JsRound((num10 - num8) * (double)height));
		BbRgba bbRgba = Reduce(image, Math.Max(1.0, num15 / (num5 - num3)), Math.Max(1.0, num16 / (num6 - num4)));
		double[] array2 = new double[4];
		for (int i = 0; i < height; i++)
		{
			for (int j = 0; j < width; j++)
			{
				int num17 = (i * width + j) * 4;
				double num18 = ((double)j + 0.5) / (double)width;
				double num19 = ((double)i + 0.5) / (double)height;
				array[num17] = item;
				array[num17 + 1] = item2;
				array[num17 + 2] = item3;
				array[num17 + 3] = byte.MaxValue;
				if (!(num18 < num7) && !(num18 > num9) && !(num19 < num8) && !(num19 > num10))
				{
					double u = num3 + (num18 - num7) / (num9 - num7) * (num5 - num3);
					double v = num4 + (num19 - num8) / (num10 - num8) * (num6 - num4);
					Sample(bbRgba.Data, bbRgba.Width, bbRgba.Height, u, v, array2);
					double num20 = array2[3] / 255.0;
					array[num17] = ClampByte(array2[0] * num20 + (double)(int)item * (1.0 - num20));
					array[num17 + 1] = ClampByte(array2[1] * num20 + (double)(int)item2 * (1.0 - num20));
					array[num17 + 2] = ClampByte(array2[2] * num20 + (double)(int)item3 * (1.0 - num20));
				}
			}
		}
		return new BbRgba(array, width, height);
	}

	public static BbRgba? Picture(BbLook look, BbRgba? image, int width, int height, double aspect)
	{
		byte[] array;
		switch (look.Mode)
		{
		case "image":
			if (image == null)
			{
				return null;
			}
			array = FitImage(image, width, height, look.Fit, look.Background, aspect).Data;
			break;
		case "colour":
		{
			array = new byte[width * height * 4];
			(byte R, byte G, byte B) tuple3 = HexBytes(look.Colour);
			byte item7 = tuple3.R;
			byte item8 = tuple3.G;
			byte item9 = tuple3.B;
			for (int k = 0; k < array.Length; k += 4)
			{
				array[k] = item7;
				array[k + 1] = item8;
				array[k + 2] = item9;
				array[k + 3] = byte.MaxValue;
			}
			break;
		}
		case "gradient":
		{
			array = new byte[width * height * 4];
			(byte R, byte G, byte B) tuple = HexBytes(look.Colour);
			byte item = tuple.R;
			byte item2 = tuple.G;
			byte item3 = tuple.B;
			(byte R, byte G, byte B) tuple2 = HexBytes(look.Colour2);
			byte item4 = tuple2.R;
			byte item5 = tuple2.G;
			byte item6 = tuple2.B;
			bool flag = look.Direction == "down";
			for (int i = 0; i < height; i++)
			{
				for (int j = 0; j < width; j++)
				{
					double num = (flag ? (((double)i + 0.5) / (double)height) : (((double)j + 0.5) / (double)width));
					int num2 = (i * width + j) * 4;
					array[num2] = ClampByte((double)(int)item + (double)(item4 - item) * num);
					array[num2 + 1] = ClampByte((double)(int)item2 + (double)(item5 - item2) * num);
					array[num2 + 2] = ClampByte((double)(int)item3 + (double)(item6 - item3) * num);
					array[num2 + 3] = byte.MaxValue;
				}
			}
			break;
		}
		default:
			return null;
		}
		double num3 = (double)look.Brightness / 100.0;
		if (num3 != 1.0)
		{
			for (int l = 0; l < array.Length; l += 4)
			{
				array[l] = ClampByte((double)(int)array[l] * num3);
				array[l + 1] = ClampByte((double)(int)array[l + 1] * num3);
				array[l + 2] = ClampByte((double)(int)array[l + 2] * num3);
			}
		}
		return new BbRgba(array, width, height);
	}

	public static void ForEachTexel(int W, int H, BbEntry e, TexelVisitor visit)
	{
		double[] array = e.Map[0];
		double[] obj = e.Map[1];
		double[] array2 = e.Map[2];
		double num = obj[0] - array[0];
		double num2 = obj[1] - array[1];
		double num3 = array2[0] - array[0];
		double num4 = array2[1] - array[1];
		double num5 = num * num4 - num2 * num3;
		if (Math.Abs(num5) < 1E-12)
		{
			return;
		}
		int num6 = (int)Math.Max(0.0, Math.Floor(e.Clip[0] * (double)W));
		int num7 = (int)Math.Max(0.0, Math.Floor(e.Clip[1] * (double)H));
		int num8 = (int)Math.Min(W, Math.Ceiling(e.Clip[2] * (double)W));
		int num9 = (int)Math.Min(H, Math.Ceiling(e.Clip[3] * (double)H));
		double num10 = 0.75 / (double)Math.Max(W, H);
		for (int i = num7; i < num9; i++)
		{
			double num11 = ((double)i + 0.5) / (double)H - array[1];
			for (int j = num6; j < num8; j++)
			{
				double num12 = ((double)j + 0.5) / (double)W - array[0];
				double num13 = (num12 * num4 - num11 * num3) / num5;
				double num14 = (num * num11 - num2 * num12) / num5;
				if (!(num13 < 0.0 - num10) && !(num13 > 1.0 + num10) && !(num14 < 0.0 - num10) && !(num14 > 1.0 + num10))
				{
					visit((i * W + j) * 4, Math.Min(1.0, Math.Max(0.0, num13)), Math.Min(1.0, Math.Max(0.0, num14)));
				}
			}
		}
	}

	private static void SamplePicture(BbRgba p, double s, double t, double stepS, double stepT, double[] o)
	{
		double num = s * (double)p.Width - 0.5;
		double num2 = t * (double)p.Height - 0.5;
		int num3 = Math.Max(0, (int)Math.Floor(stepS * (double)p.Width / 2.0));
		int num4 = Math.Max(0, (int)Math.Floor(stepT * (double)p.Height / 2.0));
		byte[] d = p.Data;
		o[0] = (o[1] = (o[2] = 0.0));
		if (num3 > 0 || num4 > 0)
		{
			int num5 = (int)JsRound(num);
			int num6 = (int)JsRound(num2);
			int num7 = 0;
			for (int i = num6 - num4; i <= num6 + num4; i++)
			{
				for (int j = num5 - num3; j <= num5 + num3; j++)
				{
					int num8 = (Math.Clamp(i, 0, p.Height - 1) * p.Width + Math.Clamp(j, 0, p.Width - 1)) * 4;
					o[0] += (int)d[num8];
					o[1] += (int)d[num8 + 1];
					o[2] += (int)d[num8 + 2];
					num7++;
				}
			}
			o[0] /= num7;
			o[1] /= num7;
			o[2] /= num7;
		}
		else
		{
			int num9 = (int)Math.Floor(num);
			int num10 = (int)Math.Floor(num2);
			double num11 = num - (double)num9;
			double num12 = num2 - (double)num10;
			Acc(num9, num10, (1.0 - num11) * (1.0 - num12));
			Acc(num9 + 1, num10, num11 * (1.0 - num12));
			Acc(num9, num10 + 1, (1.0 - num11) * num12);
			Acc(num9 + 1, num10 + 1, num11 * num12);
		}
		void Acc(int px, int py, double weight)
		{
			int num13 = (Math.Clamp(py, 0, p.Height - 1) * p.Width + Math.Clamp(px, 0, p.Width - 1)) * 4;
			o[0] += (double)(int)d[num13] * weight;
			o[1] += (double)(int)d[num13 + 1] * weight;
			o[2] += (double)(int)d[num13 + 2] * weight;
		}
	}

	public static void PlacePicture(byte[] sheet, int W, int H, BbEntry e, BbRgba picture)
	{
		if (picture != null)
		{
			(int W, int H) tuple = Pixels(e, W, H);
			int item = tuple.W;
			int item2 = tuple.H;
			double stepS = 1.0 / (double)item;
			double stepT = 1.0 / (double)item2;
			double[] colour = new double[3];
			ForEachTexel(W, H, e, (int at, double s, double t) =>
			{
				SamplePicture(picture, s, t, stepS, stepT, colour);
				sheet[at] = ClampByte(colour[0]);
				sheet[at + 1] = ClampByte(colour[1]);
				sheet[at + 2] = ClampByte(colour[2]);
				sheet[at + 3] = byte.MaxValue;
			});
		}
	}

	public static void ShadeRegion(byte[] sheet, int W, int H, BbEntry e, int brightness)
	{
		double factor = (double)brightness / 100.0;
		if (factor != 1.0)
		{
			ForEachTexel(W, H, e, (int at, double _, double _) =>
			{
				sheet[at] = ClampByte((double)(int)sheet[at] * factor);
				sheet[at + 1] = ClampByte((double)(int)sheet[at + 1] * factor);
				sheet[at + 2] = ClampByte((double)(int)sheet[at + 2] * factor);
			});
		}
	}

	public static void PaintOnSheet(byte[] sheet, int W, int H, BbEntry e, BbLook look, Func<BbEntry, BbRgba?> pictureOf)
	{
		if (look.Mode == "standard" || (look.Mode == "image" && string.IsNullOrEmpty(look.Image.Asset)))
		{
			ShadeRegion(sheet, W, H, e, look.Brightness);
			return;
		}
		BbRgba bbRgba = pictureOf(e);
		if (bbRgba != null)
		{
			PlacePicture(sheet, W, H, e, bbRgba);
		}
	}

	public static float GlowMultiplier(double standard, BbLook look)
	{
		return (float)(Math.Floor(standard * (double)look.Glow + 0.5) / 100.0);
	}
}
