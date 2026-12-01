using System;
using System.IO;
using ImageMagick;

namespace MiamiGraphics.Core.Services.ReduxShots;

public sealed class MinimapCard
{
	public sealed class Layout
	{
		public required ShotImage Base { get; init; }

		public int Sw { get; init; }

		public int Sh { get; init; }

		public int X { get; init; }

		public int Y { get; init; }
	}

	public sealed class PairLayout
	{
		public required ShotImage Base { get; init; }

		public int Sw { get; init; }

		public int Sh { get; init; }

		public int Sx { get; init; }

		public int Sy { get; init; }

		public int Bw { get; init; }

		public int Bh { get; init; }

		public int Bx { get; init; }

		public int By { get; init; }
	}

	public const int W = 1920;

	public const int H = 1080;

	private readonly ShotImage _bg;

	public MinimapCard(string backdropPng)
	{
		using MagickImage magickImage = new MagickImage(backdropPng);
		magickImage.Alpha(AlphaOption.Off);
		magickImage.FilterType = FilterType.Lanczos;
		if (magickImage.Width != 1920 || magickImage.Height != 1080)
		{
			magickImage.Resize(new MagickGeometry(1920u, 1080u)
			{
				IgnoreAspectRatio = true
			});
		}
		magickImage.VirtualPixelMethod = VirtualPixelMethod.Edge;
		magickImage.Blur(0.0, 18.0);
		ShotImage shotImage = ShotImage.FromMagick(magickImage);
		for (int i = 0; i < shotImage.Px.Length; i += 4)
		{
			for (int j = 0; j < 3; j++)
			{
				shotImage.Px[i + j] = (byte)(int)((float)(int)shotImage.Px[i + j] * 0.7f);
			}
		}
		_bg = shotImage;
	}

	public Layout LayoutFor(ShotImage mm)
	{
		int num = 799;
		int num2 = (int)Math.Round((double)mm.Width * (double)num / (double)mm.Height);
		ShotImage shotImage = mm.Resize(num2, num);
		int num3 = (1920 - num2) / 2;
		int num4 = (1080 - num) / 2;
		byte[] array = new byte[2073600];
		byte[] array2 = new byte[num2 * num];
		for (int i = 0; i < array2.Length; i++)
		{
			array2[i] = (byte)((shotImage.Px[i * 4 + 3] > 0) ? 150 : 0);
		}
		ShotMask.Paste(array, 1920, 1080, array2, num2, num, num3 + (int)Math.Round(10.0), num4 + (int)Math.Round(16.0));
		array = ShotMask.Blur(array, 1920, 1080, 24.0);
		ShotImage shotImage2 = _bg.Clone();
		shotImage2.AlphaComposite(ShotImage.FromMask(array, 1920, 1080, 0, 0, 0, 255.0), 0, 0);
		return new Layout
		{
			Base = shotImage2,
			Sw = num2,
			Sh = num,
			X = num3,
			Y = num4
		};
	}

	public static ShotImage Compose(ShotImage mm, Layout l)
	{
		ShotImage shotImage = l.Base.Clone();
		shotImage.AlphaComposite(mm.Resize(l.Sw, l.Sh), l.X, l.Y);
		for (int i = 3; i < shotImage.Px.Length; i += 4)
		{
			shotImage.Px[i] = byte.MaxValue;
		}
		return shotImage;
	}

	public void Still(string mmPng, string outWebp)
	{
		ShotImage mm = ShotImage.Load(mmPng);
		Compose(mm, LayoutFor(mm)).SaveWebp(outWebp);
	}

	public void Video(string framesDir, int frames, double fps, string outMp4)
	{
		ShotImage first = ShotImage.Load(Path.Combine(framesDir, "f0000.png"));
		Layout l = LayoutFor(first);
		Mp4Writer.Encode(outMp4, 1920, 1080, (int)Math.Round(fps), frames, (int i) => Compose((i == 0) ? first : ShotImage.Load(Path.Combine(framesDir, $"f{i:0000}.png")), l).Px);
	}

	public PairLayout PairLayoutFor(ShotImage s0, ShotImage b0, double k = 2.43)
	{
		double num = 96.0;
		double num2 = Math.Min(864.0 / ((double)b0.Height * k), (1728.0 - num) / ((double)s0.Width + (double)b0.Width * k));
		int num3 = (int)Math.Round((double)s0.Width * num2);
		int num4 = (int)Math.Round((double)s0.Height * num2);
		int num5 = (int)Math.Round((double)b0.Width * num2 * k);
		int num6 = (int)Math.Round((double)b0.Height * num2 * k);
		int num7 = (int)Math.Round((1920.0 - ((double)num3 + num + (double)num5)) / 2.0);
		int num8 = num7 + num3 + (int)Math.Round(num);
		int num9 = (1080 - num6) / 2;
		int num10 = num7;
		int num11 = Math.Min(num9 + num6 - num4, (int)Math.Round((double)num9 + 0.6 * (double)num6 - (double)num4 / 2.0));
		byte[] array = new byte[2073600];
		(ShotImage, int, int, int, int)[] array2 = new (ShotImage, int, int, int, int)[2]
		{
			(s0, num3, num4, num10, num11),
			(b0, num5, num6, num8, num9)
		};
		for (int i = 0; i < array2.Length; i++)
		{
			(ShotImage, int, int, int, int) tuple = array2[i];
			ShotImage item = tuple.Item1;
			int item2 = tuple.Item2;
			int item3 = tuple.Item3;
			int item4 = tuple.Item4;
			int item5 = tuple.Item5;
			ShotImage shotImage = item.Resize(item2, item3);
			byte[] array3 = new byte[item2 * item3];
			for (int j = 0; j < array3.Length; j++)
			{
				array3[j] = (byte)Math.Min(150, shotImage.Px[j * 4 + 3] * 150 / 96);
			}
			ShotMask.PasteMasked(array, 1920, 1080, array3, array3, item2, item3, item4 + (int)Math.Round(10.0), item5 + (int)Math.Round(16.0));
		}
		array = ShotMask.Blur(array, 1920, 1080, 24.0);
		ShotImage shotImage2 = _bg.Clone();
		shotImage2.AlphaComposite(ShotImage.FromMask(array, 1920, 1080, 0, 0, 0, 255.0), 0, 0);
		return new PairLayout
		{
			Base = shotImage2,
			Sw = num3,
			Sh = num4,
			Sx = num10,
			Sy = num11,
			Bw = num5,
			Bh = num6,
			Bx = num8,
			By = num9
		};
	}

	public static ShotImage ComposePair(ShotImage s, ShotImage big, PairLayout l)
	{
		ShotImage shotImage = l.Base.Clone();
		shotImage.AlphaComposite(s.Resize(l.Sw, l.Sh), l.Sx, l.Sy);
		shotImage.AlphaComposite(big.Resize(l.Bw, l.Bh), l.Bx, l.By);
		for (int i = 3; i < shotImage.Px.Length; i += 4)
		{
			shotImage.Px[i] = byte.MaxValue;
		}
		return shotImage;
	}

	public string Pair(MinimapPreviewRenderer.Result small, MinimapPreviewRenderer.Result big, string outNoExt)
	{
		ShotImage s0 = ShotImage.Load(FrameOf(small, 0));
		ShotImage b0 = ShotImage.Load(FrameOf(big, 0));
		PairLayout l = PairLayoutFor(s0, b0);
		if (!small.Multi && !big.Multi)
		{
			string text = outNoExt + ".webp";
			ComposePair(s0, b0, l).SaveWebp(text);
			return text;
		}
		int frames = Math.Max((!small.Multi) ? 1 : small.Frames, (!big.Multi) ? 1 : big.Frames);
		double a = (small.Multi ? small.Fps : big.Fps);
		string text2 = outNoExt + ".mp4";
		Mp4Writer.Encode(text2, 1920, 1080, (int)Math.Round(a), frames, (int i) =>
		{
			ShotImage s1 = ((i == 0 || !small.Multi) ? s0 : ShotImage.Load(FrameOf(small, i)));
			ShotImage big2 = ((i == 0 || !big.Multi) ? b0 : ShotImage.Load(FrameOf(big, i)));
			return ComposePair(s1, big2, l).Px;
		});
		return text2;
		static string FrameOf(MinimapPreviewRenderer.Result r, int i)
		{
			if (!r.Multi)
			{
				return r.Out;
			}
			return Path.Combine(r.Out, $"f{i % Math.Max(1, r.Frames):0000}.png");
		}
	}
}
