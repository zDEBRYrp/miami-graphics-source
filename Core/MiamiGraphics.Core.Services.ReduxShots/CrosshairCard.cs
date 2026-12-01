using System;
using System.Collections.Generic;
using System.Linq;
using ImageMagick;

namespace MiamiGraphics.Core.Services.ReduxShots;

public sealed class CrosshairCard
{
	private sealed record TileInfo(bool Sniper, string Wg, double Sc, bool Clean, ShotImage? Full, int N);

	public const int W = 1920;

	public const int H = 1080;

	public const int TW = 960;

	public const int TH = 540;

	public const int Gap = 6;

	public const int Fps = 30;

	private const double Real = 16.0;

	private const double Loop = 4.0;

	private const double AimFrom = 1.0;

	private const double AimTo = 3.0;

	private const double HitAt = 1.5;

	private const double KillAt = 0.4;

	private const double KillTail = 0.6;

	private static readonly (string G, string Name)[] Tiles = new (string, string)[4]
	{
		("shotgun", "HEAVY SHOTGUN"),
		("rifle", "SPECIAL CARBINE MK II"),
		("sniper", "MARKSMAN RIFLE"),
		("sniper_max", "HEAVY SNIPER / MK II")
	};

	private readonly CrosshairLayers _p;

	private readonly string _font;

	private readonly ShotImage _src;

	private readonly ShotImage _scene;

	private readonly ShotImage _zoomed;

	private readonly Dictionary<string, TileInfo> _tiles = new Dictionary<string, TileInfo>();

	private readonly Dictionary<(string, bool, int), ShotImage> _tileCache = new Dictionary<(string, bool, int), ShotImage>();

	private ShotImage? _killBg;

	private ShotImage? _killRet;

	public CrosshairCard(CrosshairLayers p, string mode, string background, string fontTtf, double backgroundBlur = 0.0)
	{
		_p = p;
		_font = fontTtf;
		_src = ShotImage.Load(background);
		for (int i = 3; i < _src.Px.Length; i += 4)
		{
			_src.Px[i] = byte.MaxValue;
		}
		ShotImage shotImage = Cover(_src, 960, 540);
		using (MagickImage magickImage = shotImage.ToMagick())
		{
			magickImage.VirtualPixelMethod = VirtualPixelMethod.Edge;
			if (backgroundBlur > 0.0)
			{
				magickImage.GaussianBlur(0.0, backgroundBlur);
			}
			shotImage = ShotImage.FromMagick(magickImage);
		}
		ShotImage im = Cover(_src.Crop(_src.Width / 4, _src.Height / 4, _src.Width * 3 / 4 - _src.Width / 4, _src.Height * 3 / 4 - _src.Height / 4), 960, 540);
		_scene = Blend(shotImage, 10, 13, 18, 0.25f);
		_zoomed = Blend(im, 10, 13, 18, 0.25f);
		(string, string)[] tiles = Tiles;
		for (int j = 0; j < tiles.Length; j++)
		{
			string item = tiles[j].Item1;
			if ((item == "shotgun" || item == "rifle") ? true : false)
			{
				string text = ((mode == "simple") ? "simple_mp" : item);
				if (!p.GroupInfo[text].Frame.HasValue)
				{
					text = item;
				}
				ShotImage[] images = new ShotImage[2]
				{
					Weapon(text, p.Idle),
					Weapon(text, p.Aim)
				};
				_tiles[item] = new TileInfo(Sniper: false, text, FitScale(images, p.Weapon?.Zoom ?? 1), Clean: true, null, 0);
				continue;
			}
			p.Full.TryGetValue(item, out ShotImage value);
			bool flag = value == null || AlphaCoverage(value) < 0.01;
			int count = HitFrames(item).Count;
			List<ShotImage> list = new List<ShotImage> { Centre(item, p.Idle, 0) };
			for (int k = 0; k < count; k++)
			{
				list.Add(Centre(item, p.Aim, k));
			}
			int num = p.Sniper?.Zoom ?? 1;
			double sc = (flag ? FitScale(list, num) : (960.0 / (double)p.FullW / (double)num));
			_tiles[item] = new TileInfo(Sniper: true, item, sc, flag, value, count);
		}
	}

	public int FrameCount()
	{
		double num = 4.0;
		CrosshairLayers.Kill killFx = _p.KillFx;
		if ((object)killFx != null)
		{
			List<CrosshairLayers.KillFrame> frames = killFx.Frames;
			if (frames != null && frames.Count > 0)
			{
				num += 0.4 + (double)killFx.Frames.Count / killFx.Fps + 0.6;
			}
		}
		return (int)(num * 30.0);
	}

	public ShotImage Frame(double t)
	{
		if (t >= 4.0)
		{
			return KillFrame(t - 4.0);
		}
		bool aim = 1.0 <= t && t < 3.0;
		ShotImage shotImage = new ShotImage(1920, 1080);
		for (int i = 0; i < shotImage.Px.Length; i += 4)
		{
			shotImage.Px[i] = 14;
			shotImage.Px[i + 1] = 18;
			shotImage.Px[i + 2] = 24;
			shotImage.Px[i + 3] = byte.MaxValue;
		}
		for (int j = 0; j < Tiles.Length; j++)
		{
			string item = Tiles[j].G;
			TileInfo tileInfo = _tiles[item];
			int hitIdx = 0;
			if (tileInfo.Sniper && tileInfo.N > 1 && t >= 1.5)
			{
				int num = (int)((t - 1.5) * _p.Fps);
				if (num < tileInfo.N - 1)
				{
					hitIdx = num + 1;
				}
			}
			shotImage.AlphaComposite(Tile(item, aim, hitIdx), j % 2 * 963, j / 2 * 543);
		}
		return Opaque(shotImage);
	}

	private ShotImage Weapon(string g, int[] colour)
	{
		int num = _p.Weapon?.Half ?? 1;
		ShotImage shotImage = new ShotImage(2 * num, 2 * num);
		if (_p.Weapon != null && _p.Weapon.Layers.TryGetValue(g, out (ShotImage, ShotImage) value))
		{
			if (value.Item1 != null)
			{
				shotImage.AlphaComposite(value.Item1, 0, 0);
			}
			if (value.Item2 != null)
			{
				shotImage.AlphaComposite(CrosshairLayers.Colourise(value.Item2, colour), 0, 0);
			}
		}
		return shotImage;
	}

	private List<CrosshairLayers.HitFrame> HitFrames(string g)
	{
		if (_p.Sniper == null || !_p.Sniper.Hit.TryGetValue(g, out CrosshairLayers.HitPlacement value) || !_p.Sniper.HitFrames.TryGetValue(value.Id, out List<CrosshairLayers.HitFrame> value2))
		{
			return new List<CrosshairLayers.HitFrame>();
		}
		return value2;
	}

	private ShotImage Centre(string g, int[] colour, int hitIdx)
	{
		CrosshairLayers.Pass sniper = _p.Sniper;
		int num = sniper?.Half ?? 1;
		ShotImage shotImage = new ShotImage(2 * num, 2 * num);
		if (sniper == null)
		{
			return shotImage;
		}
		if (sniper.Layers.TryGetValue(g, out (ShotImage, ShotImage) value))
		{
			if (value.Item1 != null)
			{
				shotImage.AlphaComposite(value.Item1, 0, 0);
			}
			if (value.Item2 != null)
			{
				shotImage.AlphaComposite(CrosshairLayers.Colourise(value.Item2, colour), 0, 0);
			}
		}
		List<CrosshairLayers.HitFrame> list = HitFrames(g);
		if (list.Count > 0)
		{
			CrosshairLayers.HitFrame hitFrame = list[Math.Min(hitIdx, list.Count - 1)];
			if (hitFrame.Img != null)
			{
				CrosshairLayers.HitPlacement hitPlacement = sniper.Hit[g];
				ShotImage shotImage2 = hitFrame.Img;
				double num2 = hitFrame.Dx;
				double num3 = hitFrame.Dy;
				if (hitPlacement.Sx != 1.0 || hitPlacement.Sy != 1.0)
				{
					shotImage2 = shotImage2.Resize(Math.Max(1, (int)((double)shotImage2.Width * hitPlacement.Sx)), Math.Max(1, (int)((double)shotImage2.Height * hitPlacement.Sy)));
					num2 *= hitPlacement.Sx;
					num3 *= hitPlacement.Sy;
				}
				ShotImage shotImage3 = new ShotImage(shotImage.Width, shotImage.Height);
				shotImage3.PasteMasked(shotImage2, (int)Math.Round((double)num + hitPlacement.Tx + num2), (int)Math.Round((double)num + hitPlacement.Ty + num3));
				shotImage.AlphaComposite(shotImage3, 0, 0);
			}
		}
		return shotImage;
	}

	private static double FitScale(IEnumerable<ShotImage> images, int zoom)
	{
		double val = 12.0 / (double)zoom;
		double num = 1.0;
		foreach (ShotImage image in images)
		{
			(int, int, int, int)? tuple = image.BBox();
			if (tuple.HasValue)
			{
				(int, int, int, int) valueOrDefault = tuple.GetValueOrDefault();
				double num2 = (double)image.Width / 2.0;
				num = Math.Max(num, Math.Max(Math.Max(Math.Abs((double)valueOrDefault.Item1 - num2), Math.Abs((double)valueOrDefault.Item3 - num2)), Math.Max(Math.Abs((double)valueOrDefault.Item2 - num2), Math.Abs((double)valueOrDefault.Item4 - num2))));
			}
		}
		return Math.Min(val, 248.4 / num);
	}

	private static double AlphaCoverage(ShotImage full)
	{
		byte[] array = new byte[full.Width * full.Height];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = full.Px[i * 4 + 3];
		}
		using MagickImage magickImage = new MagickImage();
		magickImage.ReadPixels(array, new PixelReadSettings((uint)full.Width, (uint)full.Height, StorageType.Char, "R"));
		magickImage.FilterType = FilterType.Catrom;
		magickImage.Resize(new MagickGeometry(160u, 90u)
		{
			IgnoreAspectRatio = true
		});
		using IUnsafePixelCollection<ushort> unsafePixelCollection = magickImage.GetPixelsUnsafe();
		byte[] array2 = unsafePixelCollection.ToByteArray("R") ?? Array.Empty<byte>();
		return (array2.Length == 0) ? 0.0 : ((double)array2.Count((byte v) => v > 40) / (double)array2.Length);
	}

	private static ShotImage SnapPixels(ShotImage g)
	{
		int width = g.Width;
		int height = g.Height;
		ShotImage shotImage = g.Clone();
		bool flag = false;
		for (int i = 3; i < g.Px.Length; i += 4)
		{
			if (g.Px[i] > 0)
			{
				flag = true;
				break;
			}
		}
		if (!flag)
		{
			return shotImage;
		}
		for (int j = 0; j < height; j++)
		{
			for (int k = 0; k < width; k++)
			{
				int num = 0;
				for (int l = Math.Max(0, j - 1); l <= Math.Min(height - 1, j + 1); l++)
				{
					for (int m = Math.Max(0, k - 1); m <= Math.Min(width - 1, k + 1); m++)
					{
						num = Math.Max(num, g.Px[(l * width + m) * 4 + 3]);
					}
				}
				int num2 = (j * width + k) * 4 + 3;
				shotImage.Px[num2] = (byte)Math.Min(g.Px[num2] * 2, num);
			}
		}
		return shotImage;
	}

	private static ShotImage Symmetrize(ShotImage im, double tol = 0.12)
	{
		int w = im.Width;
		int h = im.Height;
		int num = w * h;
		double[] array = new double[num * 4];
		double num2 = 0.0;
		for (int i = 0; i < num; i++)
		{
			double num3 = (double)(int)im.Px[i * 4 + 3] / 255.0;
			for (int j = 0; j < 3; j++)
			{
				array[i * 4 + j] = (double)(int)im.Px[i * 4 + j] / 255.0 * num3;
			}
			array[i * 4 + 3] = num3;
			num2 += num3;
		}
		if (num2 <= 0.0)
		{
			return im;
		}
		bool flag = false;
		bool[] array2 = new bool[2] { true, false };
		foreach (bool horizontal in array2)
		{
			double num4 = 0.0;
			for (int l = 0; l < num; l++)
			{
				num4 += Math.Abs(array[l * 4 + 3] - array[Mirror(l) * 4 + 3]);
			}
			if (num4 / (2.0 * num2) >= tol)
			{
				continue;
			}
			double[] array3 = new double[array.Length];
			for (int m = 0; m < num; m++)
			{
				int num5 = Mirror(m);
				for (int n = 0; n < 4; n++)
				{
					array3[m * 4 + n] = (array[m * 4 + n] + array[num5 * 4 + n]) / 2.0;
				}
			}
			array = array3;
			flag = true;
			int Mirror(int num10)
			{
				int num9 = num10 % w;
				int num11 = num10 / w;
				if (!horizontal)
				{
					return (h - 1 - num11) * w + num9;
				}
				return num11 * w + (w - 1 - num9);
			}
		}
		if (!flag)
		{
			return im;
		}
		byte[] array4 = new byte[num * 4];
		for (int num6 = 0; num6 < num; num6++)
		{
			double num7 = array[num6 * 4 + 3];
			for (int num8 = 0; num8 < 3; num8++)
			{
				array4[num6 * 4 + num8] = Byte01((num7 > 0.0001) ? (array[num6 * 4 + num8] / num7) : 0.0);
			}
			array4[num6 * 4 + 3] = Byte01(num7);
		}
		return new ShotImage(w, h, array4);
	}

	private static ShotImage Fatten(ShotImage v, double px)
	{
		int num = Math.Max(1, (int)Math.Round(px / 4.0, MidpointRounding.ToEven));
		int width = v.Width;
		int height = v.Height;
		int num2 = width * height;
		byte[] array = new byte[num2];
		for (int i = 0; i < num2; i++)
		{
			array[i] = v.Px[i * 4 + 3];
		}
		byte[] array2 = new byte[num2];
		for (int j = 0; j < height; j++)
		{
			for (int k = 0; k < width; k++)
			{
				byte b = 0;
				for (int l = Math.Max(0, k - num); l <= Math.Min(width - 1, k + num); l++)
				{
					b = Math.Max(b, array[j * width + l]);
				}
				array2[j * width + k] = b;
			}
		}
		byte[] array3 = new byte[num2];
		for (int m = 0; m < height; m++)
		{
			for (int n = 0; n < width; n++)
			{
				byte b2 = 0;
				for (int num3 = Math.Max(0, m - num); num3 <= Math.Min(height - 1, m + num); num3++)
				{
					b2 = Math.Max(b2, array2[num3 * width + n]);
				}
				array3[m * width + n] = b2;
			}
		}
		byte[][] array4 = new byte[4][];
		for (int num4 = 0; num4 < 4; num4++)
		{
			byte[] array5 = new byte[num2];
			for (int num5 = 0; num5 < num2; num5++)
			{
				array5[num5] = ((num4 == 3) ? array[num5] : ((byte)(v.Px[num5 * 4 + num4] * array[num5] / 255)));
			}
			array4[num4] = ShotMask.Blur(array5, width, height, num + 1);
		}
		byte[] array6 = new byte[num2 * 4];
		for (int num6 = 0; num6 < num2; num6++)
		{
			bool flag = array[num6] > 127;
			for (int num7 = 0; num7 < 3; num7++)
			{
				array6[num6 * 4 + num7] = (flag ? v.Px[num6 * 4 + num7] : Byte01((array4[3][num6] > 0) ? ((double)(int)array4[num7][num6] / (double)(int)array4[3][num6]) : 0.0));
			}
			array6[num6 * 4 + 3] = Math.Max(array[num6], array3[num6]);
		}
		return new ShotImage(width, height, array6);
	}

	private static byte Byte01(double v)
	{
		return (byte)Math.Clamp((int)(v * 255.0 + 0.5), 0, 255);
	}

	private static int FloorDiv(int a, int b)
	{
		return (int)Math.Floor((double)a / (double)b);
	}

	private static void PasteCentre(ShotImage tile, ShotImage im, double sc, int? zoom)
	{
		if (zoom.HasValue)
		{
			int valueOrDefault = zoom.GetValueOrDefault();
			double num = 1.5 / (double)valueOrDefault;
			int num2 = Math.Max(2, 2 * (int)Math.Round((double)im.Width * sc / 2.0));
			ShotImage src = Fatten(Symmetrize(im).Resize(num2, num2), sc / num);
			tile.PasteMasked(src, FloorDiv(960 - num2, 2), FloorDiv(540 - num2, 2));
		}
		else
		{
			int num3 = Math.Max(1, (int)((double)im.Width * sc));
			ShotImage src2 = im.Resize(num3, num3);
			tile.PasteMasked(src2, FloorDiv(960 - num3, 2), FloorDiv(540 - num3, 2));
		}
	}

	private ShotImage Tile(string g, bool aim, int hitIdx)
	{
		if (_tileCache.TryGetValue((g, aim, hitIdx), out ShotImage value))
		{
			return value;
		}
		TileInfo tileInfo = _tiles[g];
		string item = Tiles.First(((string G, string Name) x) => x.G == g).Name;
		int[] colour = (aim ? _p.Aim : _p.Idle);
		ShotImage shotImage;
		if (!tileInfo.Sniper)
		{
			shotImage = _scene.Clone();
			PasteCentre(shotImage, Weapon(tileInfo.Wg, colour), tileInfo.Sc, _p.Weapon?.Zoom ?? 1);
		}
		else
		{
			shotImage = _zoomed.Clone();
			if (!tileInfo.Clean && tileInfo.Full != null)
			{
				shotImage.AlphaComposite(tileInfo.Full.Resize(960, 540), 0, 0);
			}
			PasteCentre(shotImage, Centre(g, colour, hitIdx), tileInfo.Sc, tileInfo.Clean ? new int?(_p.Sniper?.Zoom ?? 1) : ((int?)null));
		}
		int num = Pill(shotImage, item, 24, 28, 478, (R: 240, G: 242, B: 245), (R: 10, G: 14, B: 20, A: 150));
		if (tileInfo.Sniper && tileInfo.Clean)
		{
			Pill(shotImage, "CLEAN SCOPE", 24, num + 30, 478, (R: byte.MaxValue, G: 210, B: 0), (R: 10, G: 14, B: 20, A: 150));
		}
		string text;
		if (hitIdx > 0)
		{
			text = "ПОПАДАНИЕ";
		}
		else
		{
			text = (aim ? "НАЦЕЛЕН" : null);
		}
		if (text != null)
		{
			double item2 = ShotMask.Text(_font, 24, text).Advance;
			Pill(shotImage, text, 24, (int)(929.0 - item2), 478, (R: byte.MaxValue, G: byte.MaxValue, B: byte.MaxValue), ((byte R, byte G, byte B, byte A))((hitIdx > 0) ? (R: 200, G: 40, B: 50, A: 210) : (R: 10, G: 14, B: 20, A: 190)));
		}
		shotImage = shotImage.Crop(0, 0, 957, 537);
		_tileCache[(g, aim, hitIdx)] = shotImage;
		return shotImage;
	}

	private ShotImage KillFrame(double t)
	{
		CrosshairLayers.Kill killFx = _p.KillFx;
		if (_killBg == null)
		{
			_killBg = Cover(_src, 1920, 1080);
			ShotImage shotImage = Weapon("rifle", _p.Aim);
			double num = 1.5 / (double)(_p.Weapon?.Zoom ?? 1);
			int num2 = Math.Max(2, 2 * (int)Math.Round((double)shotImage.Width * num / 2.0));
			_killRet = SnapPixels(shotImage.ResizeBox(num2, num2));
		}
		ShotImage shotImage2 = _killBg.Clone();
		shotImage2.AlphaComposite(_killRet, FloorDiv(1920 - _killRet.Width, 2), FloorDiv(1080 - _killRet.Height, 2));
		int num3 = (int)((t - 0.4) * killFx.Fps);
		bool flag = num3 >= 0 && num3 < killFx.Frames.Count;
		if (flag)
		{
			CrosshairLayers.KillFrame killFrame = killFx.Frames[num3];
			if ((object)killFrame != null)
			{
				shotImage2.PasteMasked(killFrame.Img, (int)Math.Round(960.0 + killFrame.X), (int)Math.Round(540.0 + killFrame.Y));
			}
		}
		string text = (flag ? "УБИЙСТВО" : "НАЦЕЛЕН");
		double item = ShotMask.Text(_font, 30, text).Advance;
		Pill(shotImage2, text, 30, (int)(1880.0 - item), 1000, (R: byte.MaxValue, G: byte.MaxValue, B: byte.MaxValue), ((byte R, byte G, byte B, byte A))(flag ? (R: 200, G: 40, B: 50, A: 210) : (R: 10, G: 14, B: 20, A: 190)));
		Pill(shotImage2, "SPECIAL CARBINE MK II", 30, 44, 1000, (R: 240, G: 242, B: 245), (R: 10, G: 14, B: 20, A: 150));
		return Opaque(shotImage2);
	}

	private int Pill(ShotImage dst, string text, int size, int x, int y, (byte R, byte G, byte B) fill, (byte R, byte G, byte B, byte A) bg)
	{
		(byte[] Mask, int W, int H, double Advance) tuple = ShotMask.Text(_font, size, text);
		byte[] item = tuple.Mask;
		int item2 = tuple.W;
		int item3 = tuple.H;
		ShotImage shotImage = new ShotImage((int)tuple.Advance + 32, 40);
		for (int i = 0; i < shotImage.Px.Length; i += 4)
		{
			shotImage.Px[i] = bg.R;
			shotImage.Px[i + 1] = bg.G;
			shotImage.Px[i + 2] = bg.B;
			shotImage.Px[i + 3] = bg.A;
		}
		dst.AlphaComposite(shotImage, x - 16, y - 7);
		dst.FillMask(item, item2, item3, x, y, fill.R, fill.G, fill.B);
		return x - 16 + shotImage.Width;
	}

	private static ShotImage Cover(ShotImage im, int w, int h)
	{
		double num = Math.Max((double)w / (double)im.Width, (double)h / (double)im.Height);
		int num2 = Math.Max(w, (int)((double)im.Width * num + 0.5));
		int num3 = Math.Max(h, (int)((double)im.Height * num + 0.5));
		return im.Resize(num2, num3).Crop((num2 - w) / 2, (num3 - h) / 2, w, h);
	}

	private static ShotImage Blend(ShotImage im, byte r, byte g, byte b, float alpha)
	{
		ShotImage shotImage = im.Clone();
		Span<byte> span = stackalloc byte[4]
		{
			r,
			g,
			b,
			byte.MaxValue
		};
		for (int i = 0; i < shotImage.Px.Length; i += 4)
		{
			for (int j = 0; j < 4; j++)
			{
				shotImage.Px[i + j] = (byte)((float)(int)shotImage.Px[i + j] + alpha * (float)(span[j] - shotImage.Px[i + j]));
			}
		}
		return shotImage;
	}

	private static ShotImage Opaque(ShotImage im)
	{
		for (int i = 3; i < im.Px.Length; i += 4)
		{
			im.Px[i] = byte.MaxValue;
		}
		return im;
	}
}
