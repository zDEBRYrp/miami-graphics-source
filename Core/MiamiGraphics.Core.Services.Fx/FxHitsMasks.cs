using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ImageMagick;
using MiamiGraphics.Core.Gunsmith;
using MiamiGraphics.Core.Native;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxHitsMasks
{
	private sealed class Rng
	{
		private uint _s;

		public Rng(uint seed)
		{
			_s = ((seed == 0) ? 2654435769u : seed);
		}

		public float Next()
		{
			_s ^= _s << 13;
			_s ^= _s >> 17;
			_s ^= _s << 5;
			return (float)(_s >> 8) / 16777216f;
		}

		public float Range(float a, float b)
		{
			return a + (b - a) * Next();
		}
	}

	public const int Side = 256;

	public const int Mips = 7;

	private const int Border = 3;

	public static readonly IReadOnlyCollection<string> Shapes = new HashSet<string>(StringComparer.Ordinal) { "soft", "splash", "drops", "scratches", "cracks", "haze" };

	private static readonly Dictionary<(string, int), byte[]> Cache = new Dictionary<(string, int), byte[]>();

	public const int MaxPictureBytes = 16777216;

	public static bool Counted(string shape)
	{
		switch (shape)
		{
		case "splash":
		case "drops":
		case "scratches":
		case "cracks":
		case "haze":
			return true;
		default:
			return false;
		}
	}

	public static byte[] Dds(string shape, int count)
	{
		if (!Shapes.Contains(shape))
		{
			throw new ArgumentOutOfRangeException("shape", shape);
		}
		count = Math.Clamp(count, 1, 8);
		lock (Cache)
		{
			if (Cache.TryGetValue((shape, count), out byte[] value))
			{
				return value;
			}
		}
		byte[] array = Encode(Mask(shape, count));
		lock (Cache)
		{
			Cache[(shape, count)] = array;
			return array;
		}
	}

	public static float[] Mask(string shape, int count)
	{
		float[] array = new float[65536];
		Rng r = new Rng((uint)(((int)Seed(shape) * -1640531535) ^ (count * 40503)));
		switch (shape)
		{
		case "soft":
			Soft(array);
			break;
		case "splash":
			Splash(array, r, count);
			break;
		case "drops":
			Drops(array, r, count);
			break;
		case "scratches":
			Scratches(array, r, count);
			break;
		case "cracks":
			Cracks(array, r, count);
			break;
		case "haze":
			Haze(array, r, count);
			break;
		}
		bool flag = ((shape == "soft" || shape == "haze") ? true : false);
		float num = (flag ? 0.15f : 0.55f);
		for (int i = 0; i < 256; i++)
		{
			float num2 = num + (1f - num) * Smooth(0.05f, 0.7f, ((float)i + 0.5f) / 256f);
			for (int j = 0; j < 256; j++)
			{
				int num3 = i * 256 + j;
				bool flag2 = j < 3 || i < 3 || j >= 253 || i >= 253;
				array[num3] = (flag2 ? 0f : Math.Clamp(array[num3] * num2, 0f, 1f));
			}
		}
		return array;
	}

	private static uint Seed(string shape)
	{
		uint num = 2166136261u;
		foreach (char c in shape)
		{
			num = (num ^ c) * 16777619;
		}
		return num;
	}

	private static float Smooth(float a, float b, float v)
	{
		float num = Math.Clamp((v - a) / (b - a), 0f, 1f);
		return num * num * (3f - 2f * num);
	}

	private static float Cover(float d, float aa = 1.2f)
	{
		return Math.Clamp(0.5f - d / (2f * aa), 0f, 1f);
	}

	private static void Max(float[] f, int x, int y, float v)
	{
		if ((uint)x < 256u && (uint)y < 256u)
		{
			int num = y * 256 + x;
			if (v > f[num])
			{
				f[num] = v;
			}
		}
	}

	private static void Box(float cx, float cy, float r, out int x0, out int x1, out int y0, out int y1)
	{
		x0 = Math.Max(0, (int)MathF.Floor(cx - r));
		x1 = Math.Min(255, (int)MathF.Ceiling(cx + r));
		y0 = Math.Max(0, (int)MathF.Floor(cy - r));
		y1 = Math.Min(255, (int)MathF.Ceiling(cy + r));
	}

	private static void Dot(float[] f, float cx, float cy, float r, float v = 1f)
	{
		Box(cx, cy, r + 2f, out var x, out var x2, out var y, out var y2);
		for (int i = y; i <= y2; i++)
		{
			for (int j = x; j <= x2; j++)
			{
				Max(f, j, i, v * Cover(MathF.Sqrt(((float)j + 0.5f - cx) * ((float)j + 0.5f - cx) + ((float)i + 0.5f - cy) * ((float)i + 0.5f - cy)) - r));
			}
		}
	}

	private static void Stroke(float[] f, float ax, float ay, float bx, float by, float ra, float rb, float v = 1f)
	{
		float num = Math.Max(ra, rb) + 2f;
		int num2 = Math.Max(0, (int)MathF.Floor(Math.Min(ax, bx) - num));
		int num3 = Math.Min(255, (int)MathF.Ceiling(Math.Max(ax, bx) + num));
		int num4 = Math.Max(0, (int)MathF.Floor(Math.Min(ay, by) - num));
		int num5 = Math.Min(255, (int)MathF.Ceiling(Math.Max(ay, by) + num));
		float num6 = bx - ax;
		float num7 = by - ay;
		float num8 = Math.Max(1E-06f, num6 * num6 + num7 * num7);
		for (int i = num4; i <= num5; i++)
		{
			for (int j = num2; j <= num3; j++)
			{
				float num9 = (float)j + 0.5f - ax;
				float num10 = (float)i + 0.5f - ay;
				float num11 = Math.Clamp((num9 * num6 + num10 * num7) / num8, 0f, 1f);
				float num12 = num9 - num6 * num11;
				float num13 = num10 - num7 * num11;
				Max(f, j, i, v * Cover(MathF.Sqrt(num12 * num12 + num13 * num13) - (ra + (rb - ra) * num11)));
			}
		}
	}

	private static void Soft(float[] f)
	{
		for (int i = 0; i < 256; i++)
		{
			for (int j = 0; j < 256; j++)
			{
				float num = ((float)j + 0.5f) / 256f - 0.5f;
				float num2 = ((float)i + 0.5f) / 256f - 0.6f;
				f[i * 256 + j] = MathF.Exp((0f - num * num) / 0.07f - num2 * num2 / 0.16f);
			}
		}
	}

	private static void Splash(float[] f, Rng r, int count)
	{
		float num = 128f + r.Range(-8f, 8f);
		float num2 = 160f;
		float num3 = 36f;
		float num4 = r.Range(0f, 6.283f);
		float num5 = r.Range(0f, 6.283f);
		Box(num, num2, num3 * 1.4f, out var x, out var x2, out var y, out var y2);
		for (int i = y; i <= y2; i++)
		{
			for (int j = x; j <= x2; j++)
			{
				float num6 = (float)j + 0.5f - num;
				float num7 = (float)i + 0.5f - num2;
				float num8 = MathF.Atan2(num7, num6);
				float num9 = num3 * (1f + 0.12f * MathF.Sin(4f * num8 + num4) + 0.07f * MathF.Sin(9f * num8 + num5));
				Max(f, j, i, Cover(MathF.Sqrt(num6 * num6 + num7 * num7) - num9, 1.5f));
			}
		}
		int num10 = 3 + count * 2;
		for (int k = 0; k < num10; k++)
		{
			float x3 = -(float)Math.PI / 2f + r.Range(-1.3f, 1.3f);
			float num11 = r.Range(44f, 128f);
			float num12 = Math.Clamp(num + MathF.Cos(x3) * num11, 12f, 244f);
			float num13 = Math.Clamp(num2 + MathF.Sin(x3) * num11, 12f, 244f);
			float num14 = Math.Max(2.5f, r.Range(4f, 11f) * (1.25f - num11 / 170f));
			if (num11 < 85f)
			{
				Stroke(f, num + MathF.Cos(x3) * 28f, num2 + MathF.Sin(x3) * 28f, num12, num13, num14 * 0.6f, num14 * 0.4f, 0.85f);
			}
			Dot(f, num12, num13, num14);
		}
	}

	private static void Drops(float[] f, Rng r, int count)
	{
		float num = 1.1f - (float)count * 0.05f;
		for (int i = 0; i < count; i++)
		{
			float num2 = 36f + ((float)i + 0.5f) * 184f / (float)count + r.Range(-8f, 8f);
			float num3 = r.Range(150f, 222f);
			float num4 = r.Range(11f, 19f) * num;
			float num5 = num4 * r.Range(5f, 7.5f);
			Stroke(f, num2, num3, num2 + r.Range(-3f, 3f), num3 - num5, num4 * 0.75f, Math.Max(1.2f, num4 * 0.12f));
			Dot(f, num2, num3, num4);
		}
	}

	private static void Scratches(float[] f, Rng r, int count)
	{
		float num = Math.Min(30f, 160f / (float)count);
		float num2 = Math.Min(1f, 0.5f + 2f / (float)count);
		float num3 = 128f + r.Range(-10f, 10f);
		float num4 = r.Range(-0.25f, 0.25f);
		for (int i = 0; i < count; i++)
		{
			float num5 = num3 + ((float)i - (float)(count - 1) / 2f) * num;
			float num6 = r.Range(14f, 44f);
			float num7 = r.Range(-12f, 12f);
			float? num8 = null;
			float? num9 = null;
			float? num10 = null;
			for (int j = 0; j <= 18; j++)
			{
				float num11 = (float)j / 18f;
				float num12 = 234f + (num6 - 234f) * num11;
				float num13 = Math.Clamp(num5 + num4 * (234f - num12) + num7 * 4f * num11 * (1f - num11), 10f, 246f);
				float num14 = (2f + 6.5f * MathF.Sin((float)Math.PI * Math.Min(1f, num11 * 1.1f))) * num2;
				if (num8.HasValue)
				{
					float valueOrDefault = num8.GetValueOrDefault();
					Stroke(f, valueOrDefault, num9.Value, num13, num12, num10.Value, num14);
				}
				num8 = num13;
				num9 = num12;
				num10 = num14;
			}
		}
	}

	private static void Cracks(float[] f, Rng r, int count)
	{
		float num = 128f + r.Range(-14f, 14f);
		float num2 = 234f;
		Dot(f, num, num2, 6f);
		int num3 = count + 2;
		for (int i = 0; i < num3; i++)
		{
			Grow(num, num2, -2.5915928f + ((float)i + 0.5f) * 2.0415926f / (float)num3 + r.Range(-0.1f, 0.1f), 2.3f, 7 + (int)(r.Next() * 4f), branch: true);
		}
		void Grow(float x, float y, float a, float w, int steps, bool branch)
		{
			for (int j = 0; j < steps; j++)
			{
				float num4 = r.Range(15f, 26f);
				float num5 = a + r.Range(-0.25f, 0.25f);
				float num6 = x + MathF.Cos(num5) * num4;
				float num7 = y + MathF.Sin(num5) * num4;
				if (num6 < 6f || num6 > 250f || num7 < 6f || num7 > 250f)
				{
					break;
				}
				Stroke(f, x, y, num6, num7, w, w * 0.88f);
				if (branch && j > 1 && r.Next() < 0.35f)
				{
					Grow(num6, num7, num5 + (float)((!(r.Next() < 0.5f)) ? 1 : (-1)) * r.Range(0.45f, 0.85f), w * 0.7f, 3 + (int)(r.Next() * 3f), branch: false);
				}
				x = num6;
				y = num7;
				a = num5;
				w *= 0.9f;
			}
		}
	}

	private static void Haze(float[] f, Rng r, int count)
	{
		int num = 3 + count * 2;
		for (int i = 0; i < num; i++)
		{
			float num2 = r.Range(36f, 220f);
			float num3 = r.Range(50f, 230f);
			float num4 = r.Range(26f, 64f);
			float num5 = r.Range(0.5f, 1f) * 0.6f;
			Box(num2, num3, num4 * 2f, out var x, out var x2, out var y, out var y2);
			for (int j = y; j <= y2; j++)
			{
				for (int k = x; k <= x2; k++)
				{
					float num6 = ((float)k + 0.5f - num2) / num4;
					float num7 = ((float)j + 0.5f - num3) / num4;
					int num8 = j * 256 + k;
					f[num8] = Math.Min(1f, f[num8] + MathF.Exp(-2f * (num6 * num6 + num7 * num7)) * num5);
				}
			}
		}
		float[] array = new float[289];
		for (int l = 0; l < array.Length; l++)
		{
			array[l] = r.Next();
		}
		for (int m = 0; m < 256; m++)
		{
			for (int n = 0; n < 256; n++)
			{
				float num9 = (float)n / 16f;
				float num10 = (float)m / 16f;
				int num11 = Math.Min(15, (int)num9);
				int num12 = Math.Min(15, (int)num10);
				float num13 = num9 - (float)num11;
				float num14 = num10 - (float)num12;
				float num15 = array[num12 * 17 + num11] + (array[num12 * 17 + num11 + 1] - array[num12 * 17 + num11]) * num13;
				float num16 = array[(num12 + 1) * 17 + num11] + (array[(num12 + 1) * 17 + num11 + 1] - array[(num12 + 1) * 17 + num11]) * num13;
				f[m * 256 + n] *= 0.55f + 0.45f * (num15 + (num16 - num15) * num14);
			}
		}
	}

	public static float[] FromPicture(byte[] bytes)
	{
		if (bytes == null || bytes.Length == 0 || bytes.Length > 16777216)
		{
			throw new FxException("hitsPicture");
		}
		MagickImage magickImage;
		try
		{
			magickImage = new MagickImage(bytes);
		}
		catch
		{
			throw new FxException("hitsPicture");
		}
		using (magickImage)
		{
			int num = 246;
			magickImage.Resize(new MagickGeometry((uint)num, (uint)num));
			int width = (int)magickImage.Width;
			int height = (int)magickImage.Height;
			byte[] array = FxKillSignStore.Rgba8(magickImage);
			int num2 = 0;
			float num3 = 0f;
			for (int i = 0; i < width * height; i++)
			{
				if (array[i * 4 + 3] < 250)
				{
					num2++;
				}
				if (array[i * 4 + 3] > 16)
				{
					num3 = Math.Max(num3, Lum(array, i));
				}
			}
			bool flag = num2 > width * height / 20;
			float[] array2 = new float[65536];
			int num4 = (256 - width) / 2;
			int num5 = (256 - height) / 2;
			for (int j = 0; j < height; j++)
			{
				for (int k = 0; k < width; k++)
				{
					int num6 = j * width + k;
					float num7 = Lum(array, num6);
					float num8 = (float)(int)array[num6 * 4 + 3] / 255f;
					float value = (flag ? (num8 * (0.35f + 0.65f * ((num3 > 0f) ? Math.Min(1f, num7 / num3) : 1f))) : num7);
					array2[(num5 + j) * 256 + num4 + k] = Math.Clamp(value, 0f, 1f);
				}
			}
			return array2;
		}
	}

	private static float Lum(byte[] rgba, int i)
	{
		return (0.2126f * (float)(int)rgba[i * 4] + 0.7152f * (float)(int)rgba[i * 4 + 1] + 0.0722f * (float)(int)rgba[i * 4 + 2]) / 255f;
	}

	public static byte[] Encode(float[] mask)
	{
		if (mask.Length != 65536)
		{
			throw new ArgumentException("маска не 256x256", "mask");
		}
		byte[] array = new byte[262144];
		for (int i = 0; i < mask.Length; i++)
		{
			array[i * 4 + 2] = (array[i * 4 + 1] = (array[i * 4] = (byte)Math.Round(Math.Clamp(mask[i], 0f, 1f) * 255f, MidpointRounding.AwayFromZero)));
			array[i * 4 + 3] = byte.MaxValue;
		}
		using MemoryStream memoryStream = new MemoryStream();
		int num = 256;
		for (int j = 0; j < 7; j++)
		{
			memoryStream.Write(BcBlockEncoder.Encode(array, num, num, bc3: false));
			if (j == 6)
			{
				break;
			}
			array = Half(array, num);
			num /= 2;
		}
		return DdsFile.Wrap(BcFormat.Bc1, 256, 256, 7, memoryStream.ToArray());
	}

	private static byte[] Half(byte[] src, int w)
	{
		int num = w / 2;
		byte[] array = new byte[num * num * 4];
		for (int i = 0; i < num; i++)
		{
			for (int j = 0; j < num; j++)
			{
				for (int k = 0; k < 4; k++)
				{
					int num2 = src[(2 * i * w + 2 * j) * 4 + k] + src[(2 * i * w + 2 * j + 1) * 4 + k] + src[((2 * i + 1) * w + 2 * j) * 4 + k] + src[((2 * i + 1) * w + 2 * j + 1) * 4 + k];
					array[(i * num + j) * 4 + k] = (byte)((num2 + 2) / 4);
				}
			}
		}
		return array;
	}
}
