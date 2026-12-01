using System;
using System.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Gunsmith;

namespace MiamiGraphics.Core.Services.Sky;

public static class SkyMoonPhase
{
	public const double EarthShine = 0.035;

	public const double Soft = 0.06;

	public static double Light(double x, double y, double phase)
	{
		double num = x * x + y * y;
		if (num >= 1.0)
		{
			return 1.0;
		}
		double num2 = Math.Sqrt(1.0 - num);
		double num3 = Math.Clamp(2.0 * phase - 1.0, -1.0, 1.0);
		double num4 = Math.Sqrt(Math.Max(0.0, 1.0 - num3 * num3));
		double num5 = Math.Clamp((x * num4 + num2 * num3 + 0.06) / 0.12, 0.0, 1.0);
		num5 = num5 * num5 * (3.0 - 2.0 * num5);
		return 0.035 + 0.965 * num5;
	}

	public static void Apply(byte[] bgra, int w, int h, double phase)
	{
		if (bgra.Length < w * h * 4)
		{
			throw new ArgumentException("bgra");
		}
		for (int i = 0; i < h; i++)
		{
			double y = 1.0 - ((double)i + 0.5) / (double)h * 2.0;
			for (int j = 0; j < w; j++)
			{
				double num = Light(((double)j + 0.5) / (double)w * 2.0 - 1.0, y, phase);
				int num2 = (i * w + j) * 4;
				for (int k = 0; k < 3; k++)
				{
					bgra[num2 + k] = (byte)Math.Round((double)(int)bgra[num2 + k] * num);
				}
			}
		}
	}

	public static byte[]? MoonPng(byte[] skydomeYtd)
	{
		byte[] data = skydomeYtd;
		RpfResourceFileEntry entry = RpfFile.CreateResourceFileEntry(ref data, 0u);
		data = ResourceBuilder.Decompress(data);
		YtdFile ytdFile = new YtdFile();
		ytdFile.Load(data, entry);
		Texture texture = (ytdFile.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>()).FirstOrDefault((Texture t) => string.Equals(t.Name, "moon-new", StringComparison.OrdinalIgnoreCase));
		if (texture != null)
		{
			return TextureCodec.ToPng(texture);
		}
		return null;
	}

	public static byte[]? Bake(byte[] skydomeYtd, double phase, out string why)
	{
		byte[] array;
		try
		{
			array = MoonPng(skydomeYtd);
		}
		catch (Exception ex)
		{
			why = "skydome.ytd не читается: " + ex.Message;
			return null;
		}
		if (array == null)
		{
			why = "в skydome.ytd нет moon-new";
			return null;
		}
		var (bgra, w, h) = TextureCodec.PngToBgra(array);
		Apply(bgra, w, h, phase);
		return SkyExtrasApplier.ReplaceMoon(skydomeYtd, TextureCodec.BgraToPng(bgra, w, h), out why);
	}
}
