using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ImageMagick;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxKillSignStore
{
	private sealed class Meta
	{
		public int W { get; set; }

		public int H { get; set; }

		public List<int> Delays { get; set; } = new List<int>();

		public string Preview { get; set; } = "preview.png";
	}

	public const int MaxBytes = 33554432;

	public const int MaxSideStatic = 720;

	public const int MaxSideAnim = 320;

	public const int MaxFrames = 60;

	public const int MaxLoopMs = 8000;

	public const int MaxDecodeFrames = 600;

	public const int HeavyKb = 4096;

	private static readonly Regex IdRx = new Regex("^ks_[0-9a-f]{16}$", RegexOptions.CultureInvariant);

	internal static string? DirOverride;

	public static string Dir => DirOverride ?? Path.Combine(FxState.Root, "signs");

	public static bool IsId(string? id)
	{
		if (id != null)
		{
			return IdRx.IsMatch(id);
		}
		return false;
	}

	public static bool Exists(string? id)
	{
		if (IsId(id))
		{
			return ReadMeta(Path.Combine(Dir, id)) != null;
		}
		return false;
	}

	public static FxKillSignInfo Import(byte[] bytes)
	{
		if (bytes == null || bytes.Length == 0)
		{
			throw new FxException("killSignImageEmpty");
		}
		if (bytes.Length > 33554432)
		{
			throw new FxException("killSignImageSize");
		}
		(int, int, int, int) crop;
		return Store(Normalize(Decode(bytes), out crop));
	}

	public static FxKillSignInfo ImportSheet(byte[] sheet, int cellW, int cellH, int cols, IReadOnlyList<int> timeline, int fps, out (int X, int Y, int W, int H) crop)
	{
		if (sheet == null || sheet.Length == 0)
		{
			throw new FxException("killSignImageEmpty");
		}
		if (sheet.Length > 33554432)
		{
			throw new FxException("killSignImageSize");
		}
		if (cellW <= 0 || cellH <= 0 || cols <= 0 || fps <= 0 || cellW > 2048 || cellH > 2048 || timeline.Count == 0)
		{
			throw new FxException("killSignImageBad");
		}
		int i = 0;
		int num;
		for (num = timeline.Count - 1; i <= num && timeline[i] < 0; i++)
		{
		}
		while (num >= i && timeline[num] < 0)
		{
			num--;
		}
		if (i > num)
		{
			throw new FxException("killSignImageEmpty");
		}
		MagickImage magickImage;
		try
		{
			magickImage = new MagickImage(sheet);
		}
		catch
		{
			throw new FxException("killSignImageBad");
		}
		using (magickImage)
		{
			int sw = (int)magickImage.Width;
			int sh = (int)magickImage.Height;
			byte[] px = Rgba8(magickImage);
			Dictionary<int, byte[]> cells = new Dictionary<int, byte[]>();
			List<FxKillSignFrame> list = new List<FxKillSignFrame>();
			int num2 = i;
			while (num2 <= num)
			{
				int j;
				for (j = num2; j + 1 <= num && timeline[j + 1] == timeline[num2]; j++)
				{
				}
				int val = (int)Math.Round((double)(j + 1 - i) * 1000.0 / (double)fps) - (int)Math.Round((double)(num2 - i) * 1000.0 / (double)fps);
				list.Add(new FxKillSignFrame(Cell(timeline[num2]), cellW, cellH, Math.Max(1, val)));
				num2 = j + 1;
			}
			list = Normalize(list, out crop);
			return Store(list);
			byte[] Cell(int c)
			{
				if (cells.TryGetValue(c, out byte[] value))
				{
					return value;
				}
				byte[] array = new byte[cellW * cellH * 4];
				if (c >= 0)
				{
					int num3 = c % cols * cellW;
					int num4 = c / cols * cellH;
					for (int k = 0; k < cellH && num4 + k < sh; k++)
					{
						int num5 = Math.Min(cellW, sw - num3);
						if (num5 > 0)
						{
							Buffer.BlockCopy(px, ((num4 + k) * sw + num3) * 4, array, k * cellW * 4, num5 * 4);
						}
					}
				}
				return cells[c] = array;
			}
		}
	}

	private static FxKillSignInfo Store(List<FxKillSignFrame> frames)
	{
		string text = IdOf(frames);
		string text2 = Path.Combine(Dir, text);
		if (!File.Exists(Path.Combine(text2, "meta.json")))
		{
			Save(text2, frames);
		}
		return Get(text) ?? throw new FxException("killSignImageBad");
	}

	public static FxKillSignInfo? Get(string id)
	{
		if (!IsId(id))
		{
			return null;
		}
		string text = Path.Combine(Dir, id);
		Meta meta = ReadMeta(text);
		if (meta == null)
		{
			return null;
		}
		string path = Path.Combine(text, meta.Preview);
		string preview = "";
		try
		{
			if (File.Exists(path))
			{
				preview = "data:image/" + (meta.Preview.EndsWith(".webp", StringComparison.Ordinal) ? "webp" : "png") + ";base64," + Convert.ToBase64String(File.ReadAllBytes(path));
			}
		}
		catch
		{
		}
		long num = 0L;
		try
		{
			for (int i = 0; i < meta.Delays.Count; i++)
			{
				FileInfo fileInfo = new FileInfo(Path.Combine(text, i.ToString("000", CultureInfo.InvariantCulture) + ".png"));
				if (fileInfo.Exists)
				{
					num += fileInfo.Length;
				}
			}
		}
		catch
		{
		}
		return new FxKillSignInfo
		{
			Id = id,
			Width = meta.W,
			Height = meta.H,
			Frames = meta.Delays.Count,
			DurationMs = ((meta.Delays.Count > 1) ? meta.Delays.Sum() : 0),
			Preview = preview,
			WeightKb = (int)Math.Min(2147483647L, (num + 1023) / 1024)
		};
	}

	public static List<FxKillSignFrame>? LoadFrames(string id)
	{
		if (!IsId(id))
		{
			return null;
		}
		string text = Path.Combine(Dir, id);
		Meta meta = ReadMeta(text);
		if (meta == null || meta.Delays.Count == 0)
		{
			return null;
		}
		List<FxKillSignFrame> list = new List<FxKillSignFrame>();
		try
		{
			for (int i = 0; i < meta.Delays.Count; i++)
			{
				using MagickImage magickImage = new MagickImage(Path.Combine(text, i.ToString("000", CultureInfo.InvariantCulture) + ".png"));
				if (magickImage.Width != (uint)meta.W || magickImage.Height != (uint)meta.H)
				{
					return null;
				}
				list.Add(new FxKillSignFrame(Rgba8(magickImage), meta.W, meta.H, meta.Delays[i]));
			}
			return list;
		}
		catch
		{
			return null;
		}
	}

	private static Meta? ReadMeta(string dir)
	{
		try
		{
			string path = Path.Combine(dir, "meta.json");
			if (!File.Exists(path))
			{
				return null;
			}
			Meta meta = JsonSerializer.Deserialize<Meta>(File.ReadAllText(path), new JsonSerializerOptions
			{
				PropertyNameCaseInsensitive = true
			});
			return (meta != null && meta.W > 0 && meta.H > 0 && meta.Delays.Count > 0) ? meta : null;
		}
		catch
		{
			return null;
		}
	}

	private static List<FxKillSignFrame> Decode(byte[] bytes)
	{
		MagickImageCollection magickImageCollection;
		try
		{
			magickImageCollection = new MagickImageCollection(bytes);
		}
		catch
		{
			throw new FxException("killSignImageBad");
		}
		using (magickImageCollection)
		{
			if (magickImageCollection.Count == 0)
			{
				throw new FxException("killSignImageBad");
			}
			if (magickImageCollection.Count > 1)
			{
				magickImageCollection.Coalesce();
			}
			List<FxKillSignFrame> list = new List<FxKillSignFrame>();
			int num = Math.Max(1, (magickImageCollection.Count + 600 - 1) / 600);
			int num2 = 0;
			foreach (IMagickImage<ushort> item in magickImageCollection)
			{
				if (item.Width == 0 || item.Height == 0 || item.Width > 8192 || item.Height > 8192)
				{
					throw new FxException("killSignImageBad");
				}
				int num3 = ((item.AnimationTicksPerSecond > 0) ? item.AnimationTicksPerSecond : 100);
				int num4 = ((magickImageCollection.Count > 1) ? ((int)Math.Round((double)item.AnimationDelay * 1000.0 / (double)num3)) : 0);
				if (magickImageCollection.Count > 1 && num4 <= 10)
				{
					num4 = 100;
				}
				if (num2++ % num != 0 && list.Count > 0)
				{
					int index = list.Count - 1;
					FxKillSignFrame fxKillSignFrame = list[list.Count - 1] with { };
					fxKillSignFrame = fxKillSignFrame with { DelayMs = list[list.Count - 1].DelayMs + num4 };
					list[index] = fxKillSignFrame;
				}
				else
				{
					item.AutoOrient();
					using MagickImage magickImage = (MagickImage)item.Clone();
					list.Add(new FxKillSignFrame(Rgba8(magickImage), (int)magickImage.Width, (int)magickImage.Height, num4));
				}
			}
			return list;
		}
	}

	private static List<FxKillSignFrame> Normalize(List<FxKillSignFrame> frames, out (int X, int Y, int W, int H) crop)
	{
		if (frames.Count > 60)
		{
			int num = frames.Sum((FxKillSignFrame f) => f.DelayMs);
			List<FxKillSignFrame> list = new List<FxKillSignFrame>();
			int delayMs = Math.Max(1, (int)Math.Round((double)num / 60.0));
			for (int num2 = 0; num2 < 60; num2++)
			{
				int num3 = num2 * num / 60;
				int num4 = 0;
				int num5 = 0;
				while (num5 < frames.Count - 1 && num4 + frames[num5].DelayMs <= num3)
				{
					num4 += frames[num5++].DelayMs;
				}
				list.Add(frames[num5]with
				{
					DelayMs = delayMs
				});
			}
			frames = list;
		}
		int width = frames[0].Width;
		int height = frames[0].Height;
		int num6 = width;
		int num7 = height;
		int num8 = -1;
		int num9 = -1;
		foreach (FxKillSignFrame frame in frames)
		{
			for (int num10 = 0; num10 < height; num10++)
			{
				int num11 = num10 * width * 4;
				for (int num12 = 0; num12 < width; num12++)
				{
					if (frame.Rgba[num11 + num12 * 4 + 3] > 8)
					{
						if (num12 < num6)
						{
							num6 = num12;
						}
						if (num12 > num8)
						{
							num8 = num12;
						}
						if (num10 < num7)
						{
							num7 = num10;
						}
						if (num10 > num9)
						{
							num9 = num10;
						}
					}
				}
			}
		}
		if (num8 < 0)
		{
			throw new FxException("killSignImageEmpty");
		}
		int num13 = num8 - num6 + 1;
		int num14 = num9 - num7 + 1;
		crop = (X: num6, Y: num7, W: num13, H: num14);
		int num15 = ((frames.Count > 1) ? 320 : 720);
		double num16 = Math.Min(1.0, (double)num15 / (double)Math.Max(num13, num14));
		int num17 = Math.Max(1, (int)Math.Round((double)num13 * num16));
		int num18 = Math.Max(1, (int)Math.Round((double)num14 * num16));
		List<FxKillSignFrame> list2 = new List<FxKillSignFrame>();
		foreach (FxKillSignFrame frame2 in frames)
		{
			byte[] array = new byte[num13 * num14 * 4];
			for (int num19 = 0; num19 < num14; num19++)
			{
				Buffer.BlockCopy(frame2.Rgba, ((num7 + num19) * width + num6) * 4, array, num19 * num13 * 4, num13 * 4);
			}
			byte[] rgba = ((num17 == num13 && num18 == num14) ? array : Resize(array, num13, num14, num17, num18));
			list2.Add(new FxKillSignFrame(rgba, num17, num18, frame2.DelayMs));
		}
		return list2;
	}

	private static string IdOf(List<FxKillSignFrame> frames)
	{
		using IncrementalHash incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
		incrementalHash.AppendData(Encoding.ASCII.GetBytes($"ks1|{frames[0].Width}x{frames[0].Height}|{string.Join(",", frames.Select((FxKillSignFrame f) => f.DelayMs))}|"));
		foreach (FxKillSignFrame frame in frames)
		{
			incrementalHash.AppendData(frame.Rgba);
		}
		return "ks_" + Convert.ToHexString(incrementalHash.GetHashAndReset()).ToLowerInvariant().Substring(0, 16);
	}

	private static void Save(string dir, List<FxKillSignFrame> frames)
	{
		string text = dir + ".tmp" + Guid.NewGuid().ToString("N").Substring(0, 6);
		Directory.CreateDirectory(text);
		try
		{
			for (int i = 0; i < frames.Count; i++)
			{
				using MagickImage magickImage = FromRgba(frames[i]);
				magickImage.Write(Path.Combine(text, i.ToString("000", CultureInfo.InvariantCulture) + ".png"), MagickFormat.Png32);
			}
			string text2 = "preview.png";
			if (frames.Count > 1)
			{
				try
				{
					using MagickImageCollection magickImageCollection = new MagickImageCollection();
					foreach (FxKillSignFrame frame in frames)
					{
						MagickImage magickImage2 = FromRgba(frame);
						magickImage2.AnimationDelay = (uint)Math.Max(1.0, Math.Round((double)frame.DelayMs / 10.0));
						magickImage2.AnimationTicksPerSecond = 100;
						magickImage2.GifDisposeMethod = GifDisposeMethod.Background;
						magickImageCollection.Add(magickImage2);
					}
					magickImageCollection.Write(Path.Combine(text, "preview.webp"), MagickFormat.WebP);
					text2 = "preview.webp";
				}
				catch (Exception ex)
				{
					Console.WriteLine("[FxKillSign] анимация превью не записалась: " + ex.Message);
				}
			}
			if (text2 == "preview.png")
			{
				File.Copy(Path.Combine(text, "000.png"), Path.Combine(text, "preview.png"));
			}
			Meta value = new Meta
			{
				W = frames[0].Width,
				H = frames[0].Height,
				Delays = frames.Select((FxKillSignFrame f) => f.DelayMs).ToList(),
				Preview = text2
			};
			File.WriteAllText(Path.Combine(text, "meta.json"), JsonSerializer.Serialize(value));
			if (Directory.Exists(dir))
			{
				Directory.Delete(dir, recursive: true);
			}
			Directory.Move(text, dir);
		}
		catch
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
			throw;
		}
	}

	internal static byte[] Rgba8(MagickImage img)
	{
		if (!img.HasAlpha)
		{
			img.Alpha(AlphaOption.Set);
		}
		using IPixelCollection<ushort> pixelCollection = img.GetPixels();
		return pixelCollection.ToByteArray(PixelMapping.RGBA) ?? throw new InvalidDataException("пиксели не прочитаны");
	}

	internal static MagickImage FromRgba(FxKillSignFrame f)
	{
		MagickImage magickImage = new MagickImage();
		magickImage.ReadPixels(f.Rgba, new PixelReadSettings((uint)f.Width, (uint)f.Height, StorageType.Char, PixelMapping.RGBA));
		return magickImage;
	}

	internal static byte[] Resize(byte[] rgba, int w, int h, int tw, int th)
	{
		using MagickImage magickImage = FromRgba(new FxKillSignFrame(rgba, w, h, 0));
		magickImage.FilterType = FilterType.Lanczos;
		magickImage.Resize(new MagickGeometry((uint)tw, (uint)th)
		{
			IgnoreAspectRatio = true
		});
		return Rgba8(magickImage);
	}
}
