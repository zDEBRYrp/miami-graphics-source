using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.Services.Vegetation.Formats;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;

namespace MiamiGraphics.Core.Services.Water;

public static class WaterFogPaint
{
	public sealed record BodyRefs((double R, double G, double B) Sea, (double R, double G, double B) Lakes, (double R, double G, double B) Swamp)
	{
		public static readonly BodyRefs Vanilla = new BodyRefs((R: 10.5, G: 34.2, B: 40.5), (R: 60.0, G: 55.0, B: 40.0), (R: 70.0, G: 60.0, B: 40.0));

		public (double R, double G, double B) Of(WaterBody b)
		{
			return b switch
			{
				WaterBody.Lakes => Lakes, 
				WaterBody.Swamp => Swamp, 
				_ => Sea, 
			};
		}
	}

	public sealed class BodyMask
	{
		public readonly float MinX;

		public readonly float MinY;

		public readonly float MaxX;

		public readonly float MaxY;

		public readonly int W;

		public readonly int H;

		public readonly byte[] Lakes;

		public readonly byte[] Swamp;

		public BodyMask(float minX, float minY, float maxX, float maxY)
		{
			MinX = minX;
			MinY = minY;
			MaxX = maxX;
			MaxY = maxY;
			W = Math.Max(1, (int)Math.Ceiling((maxX - minX) / 10f));
			H = Math.Max(1, (int)Math.Ceiling((maxY - minY) / 10f));
			Lakes = new byte[W * H];
			Swamp = new byte[W * H];
		}

		public (double Lakes, double Swamp) At(double x, double y)
		{
			int num = (int)((x - (double)MinX) / 10.0);
			int num2 = (int)((y - (double)MinY) / 10.0);
			if (num < 0 || num2 < 0 || num >= W || num2 >= H)
			{
				return (Lakes: 0.0, Swamp: 0.0);
			}
			int num3 = num2 * W + num;
			return (Lakes: (double)(int)Lakes[num3] / 255.0, Swamp: (double)(int)Swamp[num3] / 255.0);
		}
	}

	public const string GraphicsPath = "x64/textures/graphics.ytd";

	public const string TilesPath = "x64/textures/waterfog_txds.rpf";

	public const string TilesDxPath = "x64/textures/waterfog_txds_dx.rpf";

	public const string MapName = "waterfog";

	public const string CayoMapName = "waterfog_h4";

	public const int Cols = 17;

	public const int Rows = 24;

	public const int CayoCols = 8;

	public const int CayoRows = 8;

	public const double MaxLift = 2.5;

	public const double VisGain = 2.5;

	public const float Dilate = 120f;

	public const float Cell = 10f;

	public const int SwampFeatherCells = 10;

	private static double Luma(double r, double g, double b)
	{
		return 0.2126 * r + 0.7152 * g + 0.0722 * b;
	}

	public static (byte R, byte G, byte B) Recolor((byte R, byte G, byte B) px, WaterLook look, (double R, double G, double B) reference)
	{
		string mode = look.Mode;
		if ((mode == "tint" || mode == "fill") ? true : false)
		{
			(byte, byte, byte)? tuple = WaterProject.ParseColor(look.Color);
			if (tuple.HasValue)
			{
				(byte, byte, byte) valueOrDefault = tuple.GetValueOrDefault();
				var (v, v2, v3) = RecolorF((int)px.R, (int)px.G, (int)px.B, look.Mode, valueOrDefault, Math.Clamp(look.Strength, 0.0, 1.0), reference);
				return (R: ToByte(v), G: ToByte(v2), B: ToByte(v3));
			}
		}
		return px;
	}

	private static (double R, double G, double B) RecolorF(double r, double g, double b, string mode, (byte R, byte G, byte B) c, double s, (double R, double G, double B) reference)
	{
		double num = (double)(int)c.R / 2.5;
		double num2 = (double)(int)c.G / 2.5;
		double num3 = (double)(int)c.B / 2.5;
		if (mode == "tint")
		{
			double num4 = Math.Clamp(Luma(r, g, b) / Math.Max(1.0, Luma(reference.R, reference.G, reference.B)), 0.0, 2.5);
			num *= num4;
			num2 *= num4;
			num3 *= num4;
		}
		return (R: r + (num - r) * s, G: g + (num2 - g) * s, B: b + (num3 - b) * s);
	}

	private static byte ToByte(double v)
	{
		return (byte)Math.Clamp(Math.Round(v), 0.0, 255.0);
	}

	public static BodyMask BuildMask(WaterQuadsFile.Parsed quads, WaterTuneFile.Tune tune)
	{
		BodyMask bodyMask = new BodyMask(tune.FogMinX, tune.FogMinY, tune.FogMaxX, tune.FogMaxY);
		foreach (WaterQuadsFile.Quad item in quads.Water)
		{
			WaterBody waterBody = WaterQuadsFile.BodyOf(item);
			if (waterBody == WaterBody.Sea)
			{
				continue;
			}
			byte[] array = ((waterBody == WaterBody.Lakes) ? bodyMask.Lakes : bodyMask.Swamp);
			int num = Math.Max(0, (int)((item.MinX - 120f - bodyMask.MinX) / 10f));
			int num2 = Math.Min(bodyMask.W - 1, (int)((item.MaxX + 120f - bodyMask.MinX) / 10f));
			int num3 = Math.Max(0, (int)((item.MinY - 120f - bodyMask.MinY) / 10f));
			int num4 = Math.Min(bodyMask.H - 1, (int)((item.MaxY + 120f - bodyMask.MinY) / 10f));
			for (int i = num3; i <= num4; i++)
			{
				for (int j = num; j <= num2; j++)
				{
					array[i * bodyMask.W + j] = byte.MaxValue;
				}
			}
		}
		Blur(bodyMask.Swamp, bodyMask.W, bodyMask.H, 10);
		return bodyMask;
	}

	public static BodyMask SeaOnly(WaterTuneFile.Tune tune)
	{
		return new BodyMask(tune.FogMinX, tune.FogMinY, tune.FogMinX + 10f, tune.FogMinY + 10f);
	}

	private static void Blur(byte[] a, int w, int h, int r)
	{
		if (r <= 0)
		{
			return;
		}
		byte[] array = new byte[a.Length];
		for (int i = 0; i < 2; i++)
		{
			bool horiz = i == 0;
			byte[] array2 = (horiz ? a : array);
			byte[] array3 = (horiz ? array : a);
			int num = (horiz ? w : h);
			int num2 = (horiz ? h : w);
			int line;
			for (line = 0; line < num2; line++)
			{
				int num3 = 0;
				for (int j = -r; j <= r; j++)
				{
					num3 += array2[Idx(Math.Clamp(j, 0, num - 1))];
				}
				for (int k = 0; k < num; k++)
				{
					array3[Idx(k)] = (byte)(num3 / (2 * r + 1));
					num3 += array2[Idx(Math.Min(num - 1, k + r + 1))] - array2[Idx(Math.Max(0, k - r))];
				}
			}
			int Idx(int num4)
			{
				if (!horiz)
				{
					return num4 * w + line;
				}
				return line * w + num4;
			}
		}
	}

	public static void PaintRegion(byte[] rgba, int w, int h, double x0, double y0, double x1, double y1, WaterProject p, BodyMask mask, BodyRefs refs, bool cayo)
	{
		WaterLook sea = ((cayo && !p.Cayo) ? WaterProject.GameLook : p.Sea);
		WaterLook lake = (cayo ? sea : p.Lakes);
		WaterLook swamp = (cayo ? sea : p.Swamp);
		(byte R, byte G, byte B) cs = WaterProject.ParseColor(sea.Color) ?? (0, 0, 0);
		(byte R, byte G, byte B) cl = WaterProject.ParseColor(lake.Color) ?? (0, 0, 0);
		(byte R, byte G, byte B) cw = WaterProject.ParseColor(swamp.Color) ?? (0, 0, 0);
		bool flag = sea.Mode != "game";
		bool flag2 = lake.Mode != "game";
		bool flag3 = swamp.Mode != "game";
		if (!flag && !flag2 && !flag3)
		{
			return;
		}
		Parallel.For(0, h, (int row) =>
		{
			double y2 = y1 - ((double)row + 0.5) / (double)h * (y1 - y0);
			for (int i = 0; i < w; i++)
			{
				int num = (row * w + i) * 4;
				double r = (int)rgba[num];
				double g = (int)rgba[num + 1];
				double b = (int)rgba[num + 2];
				double num2 = 0.0;
				double num3 = 0.0;
				if (!cayo)
				{
					(num2, num3) = mask.At(x0 + ((double)i + 0.5) / (double)w * (x1 - x0), y2);
				}
				if (num2 > 0.0)
				{
					num3 = Math.Min(num3, 1.0 - num2);
				}
				double weight = 1.0 - num2 - num3;
				double or = 0.0;
				double og = 0.0;
				double ob = 0.0;
				Add(weight, sea, cs, refs.Sea);
				Add(num2, lake, cl, refs.Lakes);
				Add(num3, swamp, cw, refs.Swamp);
				rgba[num] = ToByte(or);
				rgba[num + 1] = ToByte(og);
				rgba[num + 2] = ToByte(ob);
				void Add(double num4, WaterLook look, (byte, byte, byte) c, (double, double, double) refc)
				{
					if (!(num4 <= 0.0))
					{
						double num5;
						double num6;
						double num7;
						if (!(look.Mode == "game"))
						{
							(num5, num6, num7) = RecolorF(r, g, b, look.Mode, c, Math.Clamp(look.Strength, 0.0, 1.0), refc);
						}
						else
						{
							double num8 = r;
							double num9 = g;
							double num10 = b;
							num7 = num10;
							num6 = num9;
							num5 = num8;
						}
						or += num5 * num4;
						og += num6 * num4;
						ob += num7 * num4;
					}
				}
			}
		});
	}

	public static TexFormat FormatOf(TextureFormat f)
	{
		return f switch
		{
			TextureFormat.D3DFMT_BC7 => TexFormat.BC7, 
			TextureFormat.D3DFMT_DXT1 => TexFormat.DXT1, 
			TextureFormat.D3DFMT_DXT3 => TexFormat.DXT3, 
			TextureFormat.D3DFMT_DXT5 => TexFormat.DXT5, 
			TextureFormat.D3DFMT_A8R8G8B8 => TexFormat.A8R8G8B8, 
			TextureFormat.D3DFMT_X8R8G8B8 => TexFormat.X8R8G8B8, 
			TextureFormat.D3DFMT_A8B8G8R8 => TexFormat.A8B8G8R8, 
			_ => TexFormat.Unknown, 
		};
	}

	public static Texture? Find(YtdFile y, string name)
	{
		return y.TextureDict?.Textures?.data_items?.FirstOrDefault((Texture t) => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
	}

	public static (byte[] Rgba, int W, int H)? Decode(Texture t, int level = 0)
	{
		TexFormat texFormat = FormatOf(t.Format);
		byte[] array = t.Data?.FullData;
		if (texFormat == TexFormat.Unknown || array == null)
		{
			return null;
		}
		int num = 0;
		int num2 = t.Width;
		int num3 = t.Height;
		for (int i = 0; i < level; i++)
		{
			num += TextureCodec.LevelBytes(texFormat, num2, num3);
			num2 = Math.Max(1, num2 >> 1);
			num3 = Math.Max(1, num3 >> 1);
		}
		int num4 = TextureCodec.LevelBytes(texFormat, num2, num3);
		if (num + num4 > array.Length)
		{
			return null;
		}
		return (TextureCodec.Decode(texFormat, array.AsSpan(num, num4), num2, num3), num2, num3);
	}

	public static bool Encode(Texture t, byte[] rgba, int w, int h)
	{
		TexFormat texFormat = FormatOf(t.Format);
		if (texFormat == TexFormat.Unknown || !TextureCodec.CanEncode(texFormat) || w != t.Width || h != t.Height)
		{
			return false;
		}
		using MemoryStream memoryStream = new MemoryStream();
		int num = Math.Max(1, (int)t.Levels);
		for (int i = 0; i < num; i++)
		{
			byte[] array = TextureCodec.Encode(texFormat, rgba, w, h);
			memoryStream.Write(array, 0, array.Length);
			if (i + 1 < num)
			{
				rgba = Half(rgba, w, h);
				w = Math.Max(1, w >> 1);
				h = Math.Max(1, h >> 1);
			}
		}
		t.Data = new TextureData
		{
			FullData = memoryStream.ToArray()
		};
		return true;
	}

	public static byte[] Half(byte[] src, int w, int h)
	{
		int num = Math.Max(1, w >> 1);
		int num2 = Math.Max(1, h >> 1);
		byte[] array = new byte[num * num2 * 4];
		for (int i = 0; i < num2; i++)
		{
			for (int j = 0; j < num; j++)
			{
				int num3 = Math.Min(w - 1, j * 2);
				int num4 = Math.Min(w - 1, j * 2 + 1);
				int num5 = Math.Min(h - 1, i * 2);
				int num6 = Math.Min(h - 1, i * 2 + 1);
				for (int k = 0; k < 4; k++)
				{
					int num7 = src[(num5 * w + num3) * 4 + k] + src[(num5 * w + num4) * 4 + k] + src[(num6 * w + num3) * 4 + k] + src[(num6 * w + num4) * 4 + k];
					array[(i * num + j) * 4 + k] = (byte)(num7 + 2 >> 2);
				}
			}
		}
		return array;
	}

	public static byte[] Resample(byte[] src, int w, int h, int nw, int nh)
	{
		while (w >= nw * 2 && h >= nh * 2)
		{
			src = Half(src, w, h);
			w >>= 1;
			h >>= 1;
		}
		if (w == nw && h == nh)
		{
			return src;
		}
		byte[] array = new byte[nw * nh * 4];
		for (int i = 0; i < nh; i++)
		{
			for (int j = 0; j < nw; j++)
			{
				Buffer.BlockCopy(src, (Math.Min(h - 1, i * h / nh) * w + Math.Min(w - 1, j * w / nw)) * 4, array, (i * nw + j) * 4, 4);
			}
		}
		return array;
	}

	public static bool Paints(WaterProject p, bool cayo)
	{
		if (!cayo)
		{
			return p.PaintsColor;
		}
		if (p.Cayo)
		{
			return p.Sea.Mode != "game";
		}
		return false;
	}

	public static (byte[] Rgba, int W, int H)? ReadMap(byte[] graphicsYtd, bool cayo = false)
	{
		YtdFile ytdFile = new YtdFile();
		ytdFile.Load(graphicsYtd);
		Texture texture = Find(ytdFile, cayo ? "waterfog_h4" : "waterfog");
		if (texture == null)
		{
			return null;
		}
		return Decode(texture);
	}

	public static BodyRefs Refs(byte[] map, int w, int h, BodyMask mask)
	{
		double[,] sum = new double[3, 4];
		for (int i = 0; i < h; i++)
		{
			double y = (double)mask.MaxY - ((double)i + 0.5) / (double)h * (double)(mask.MaxY - mask.MinY);
			for (int j = 0; j < w; j++)
			{
				double x = (double)mask.MinX + ((double)j + 0.5) / (double)w * (double)(mask.MaxX - mask.MinX);
				(double Lakes, double Swamp) tuple = mask.At(x, y);
				double item = tuple.Lakes;
				double item2 = tuple.Swamp;
				int num = ((item > 0.5) ? 1 : ((item2 > 0.5) ? 2 : 0));
				int num2 = (i * w + j) * 4;
				sum[num, 0] += (int)map[num2];
				sum[num, 1] += (int)map[num2 + 1];
				sum[num, 2] += (int)map[num2 + 2];
				sum[num, 3]++;
			}
		}
		return new BodyRefs(Avg(0, BodyRefs.Vanilla.Sea), Avg(1, BodyRefs.Vanilla.Lakes), Avg(2, BodyRefs.Vanilla.Swamp));
		(double, double, double) Avg(int b, (double, double, double) fb)
		{
			if (!(sum[b, 3] > 0.0))
			{
				return fb;
			}
			return (sum[b, 0] / sum[b, 3], sum[b, 1] / sum[b, 3], sum[b, 2] / sum[b, 3]);
		}
	}

	public static byte[] BuildGraphics(byte[] liveYtd, byte[] baseYtd, WaterProject p, BodyMask mask, WaterTuneFile.Tune tune, WaterTuneFile.Tune? cayoTune, BodyRefs refs)
	{
		YtdFile ytdFile = new YtdFile();
		ytdFile.Load(liveYtd);
		YtdFile ytdFile2 = new YtdFile();
		ytdFile2.Load(baseYtd);
		bool flag = false;
		(string, bool)[] array = new (string, bool)[2]
		{
			("waterfog", false),
			("waterfog_h4", true)
		};
		for (int i = 0; i < array.Length; i++)
		{
			(string, bool) tuple = array[i];
			string item = tuple.Item1;
			bool item2 = tuple.Item2;
			Texture texture = Find(ytdFile, item);
			Texture texture2 = Find(ytdFile2, item);
			if (texture == null || texture2 == null || texture2.Width != texture.Width || texture2.Height != texture.Height || texture2.Format != texture.Format || texture2.Levels != texture.Levels)
			{
				continue;
			}
			texture.Data = new TextureData
			{
				FullData = (texture2.Data?.FullData?.ToArray() ?? Array.Empty<byte>())
			};
			flag = true;
			WaterTuneFile.Tune tune2 = (item2 ? cayoTune : tune);
			if ((object)tune2 != null && Paints(p, item2))
			{
				(byte[], int, int)? tuple2 = Decode(texture);
				if (tuple2.HasValue)
				{
					(byte[], int, int) valueOrDefault = tuple2.GetValueOrDefault();
					PaintRegion(valueOrDefault.Item1, valueOrDefault.Item2, valueOrDefault.Item3, tune2.FogMinX, tune2.FogMinY, tune2.FogMaxX, tune2.FogMaxY, p, mask, refs, item2);
					Encode(texture, valueOrDefault.Item1, valueOrDefault.Item2, valueOrDefault.Item3);
				}
			}
		}
		if (!flag)
		{
			return liveYtd;
		}
		return ytdFile.Save();
	}

	public static Dictionary<string, byte[]> ReadTiles(byte[] rpf, string name)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		using MemoryStream stream = new MemoryStream(rpf, writable: false);
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, name, leaveOpen: true);
		IArchiveFile[] files = rageArchiveWrapper.Root.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			dictionary[archiveFile.Name] = RpfRealBytes.Get(archiveFile);
		}
		return dictionary;
	}

	public static (double X0, double Y0, double X1, double Y1, bool Cayo)? TileRect(string fileName, WaterTuneFile.Tune tune, WaterTuneFile.Tune? cayoTune)
	{
		string text = Path.GetFileNameWithoutExtension(fileName);
		string text2;
		if (text.EndsWith("-dx", StringComparison.OrdinalIgnoreCase))
		{
			text2 = text;
			text = text2.Substring(0, text2.Length - 3);
		}
		bool flag = text.StartsWith("waterfog_h4-", StringComparison.OrdinalIgnoreCase);
		text2 = text;
		int num = text.LastIndexOf('-') + 1;
		if (!int.TryParse(text2.Substring(num, text2.Length - num), out var result))
		{
			return null;
		}
		WaterTuneFile.Tune tune2 = (flag ? cayoTune : tune);
		if ((object)tune2 == null)
		{
			return null;
		}
		int num2 = (flag ? 8 : 17);
		int num3 = (flag ? 8 : 24);
		if (result < 0 || result >= num2 * num3)
		{
			return null;
		}
		double num4 = (tune2.FogMaxX - tune2.FogMinX) / (float)num2;
		double num5 = (tune2.FogMaxY - tune2.FogMinY) / (float)num3;
		int num6 = result % num2;
		int num7 = result / num2;
		double num8 = (double)tune2.FogMinX + (double)num6 * num4;
		double num9 = (double)tune2.FogMaxY - (double)num7 * num5;
		return (num8, num9 - num5, num8 + num4, num9, flag);
	}

	public static (byte[] Tiles, byte[] TilesDx) BuildTiles(byte[] baseTiles, byte[] baseTilesDx, WaterProject p, BodyMask mask, WaterTuneFile.Tune tune, WaterTuneFile.Tune? cayoTune, BodyRefs refs, Action<int, int>? progress = null)
	{
		Dictionary<string, byte[]> main = ReadTiles(baseTiles, "waterfog_txds.rpf");
		Dictionary<string, byte[]> dx = ReadTiles(baseTilesDx, "waterfog_txds_dx.rpf");
		Dictionary<string, byte[]> outMain = new Dictionary<string, byte[]>(main, StringComparer.OrdinalIgnoreCase);
		Dictionary<string, byte[]> outDx = new Dictionary<string, byte[]>(dx, StringComparer.OrdinalIgnoreCase);
		List<(string Key, bool Dx)> jobs = main.Keys.Select((string k) => (Key: k, Dx: false)).Concat(dx.Keys.Select((string k) => (Key: k, Dx: true))).ToList();
		int done = 0;
		object gate = new object();
		Parallel.ForEach(jobs, new ParallelOptions
		{
			MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1)
		}, ((string Key, bool Dx) job) =>
		{
			Dictionary<string, byte[]> dictionary = (job.Dx ? dx : main);
			byte[] array = null;
			(double, double, double, double, bool)? tuple = TileRect(job.Key, tune, cayoTune);
			if (tuple.HasValue)
			{
				(double, double, double, double, bool) valueOrDefault = tuple.GetValueOrDefault();
				if (Paints(p, valueOrDefault.Item5))
				{
					YtdFile ytdFile = new YtdFile();
					ytdFile.Load(dictionary[job.Key]);
					bool flag = false;
					Texture[] array2 = ytdFile.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
					foreach (Texture t in array2)
					{
						(byte[], int, int)? tuple2 = Decode(t);
						if (tuple2.HasValue)
						{
							(byte[], int, int) valueOrDefault2 = tuple2.GetValueOrDefault();
							PaintRegion(valueOrDefault2.Item1, valueOrDefault2.Item2, valueOrDefault2.Item3, valueOrDefault.Item1, valueOrDefault.Item2, valueOrDefault.Item3, valueOrDefault.Item4, p, mask, refs, valueOrDefault.Item5);
							flag |= Encode(t, valueOrDefault2.Item1, valueOrDefault2.Item2, valueOrDefault2.Item3);
						}
					}
					if (flag)
					{
						array = ytdFile.Save();
					}
				}
			}
			lock (gate)
			{
				if (array != null)
				{
					(job.Dx ? outDx : outMain)[job.Key] = array;
				}
				progress?.Invoke(++done, jobs.Count);
			}
		});
		return (Tiles: PackRpf(outMain, "waterfog_txds.rpf"), TilesDx: PackRpf(outDx, "waterfog_txds_dx.rpf"));
	}

	public static byte[] PackRpf(Dictionary<string, byte[]> files, string logical)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg-water", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		string text2 = Path.Combine(text, logical);
		try
		{
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Create(text2))
			{
				foreach (var (name, array2) in files.OrderBy((KeyValuePair<string, byte[]> kv) => kv.Key, StringComparer.OrdinalIgnoreCase))
				{
					if (array2.Length >= 4 && array2[0] == 82 && array2[1] == 83 && array2[2] == 67 && array2[3] == 55)
					{
						IArchiveResourceFile archiveResourceFile = rageArchiveWrapper.Root.CreateResourceFile();
						archiveResourceFile.Name = name;
						archiveResourceFile.Import(new MemoryStream(array2));
						continue;
					}
					IArchiveBinaryFile archiveBinaryFile = rageArchiveWrapper.Root.CreateBinaryFile();
					archiveBinaryFile.Name = name;
					archiveBinaryFile.IsEncrypted = false;
					archiveBinaryFile.IsCompressed = false;
					archiveBinaryFile.UncompressedSize = array2.LongLength;
					archiveBinaryFile.Import(new MemoryStream(array2));
				}
				rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
				rageArchiveWrapper.Flush();
			}
			ArchiveFixer.FixOrThrow(text2, logical);
			return File.ReadAllBytes(text2);
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
	}

	public static byte[]? Patch(byte[] baseTiles, WaterTuneFile.Tune tune, double cx, double cy, double half, int size)
	{
		Dictionary<string, byte[]> dictionary = ReadTiles(baseTiles, "waterfog_txds.rpf");
		Dictionary<string, (byte[], int, int)?> dictionary2 = new Dictionary<string, (byte[], int, int)?>(StringComparer.OrdinalIgnoreCase);
		double num = (tune.FogMaxX - tune.FogMinX) / 17f;
		double num2 = (tune.FogMaxY - tune.FogMinY) / 24f;
		byte[] array = new byte[size * size * 4];
		bool flag = false;
		for (int i = 0; i < size; i++)
		{
			double num3 = cy + half - ((double)i + 0.5) / (double)size * half * 2.0;
			for (int j = 0; j < size; j++)
			{
				double num4 = cx - half + ((double)j + 0.5) / (double)size * half * 2.0;
				int num5 = (int)Math.Floor((num4 - (double)tune.FogMinX) / num);
				int num6 = (int)Math.Floor(((double)tune.FogMaxY - num3) / num2);
				int num7 = (i * size + j) * 4;
				array[num7 + 3] = byte.MaxValue;
				if (num5 < 0 || num6 < 0 || num5 >= 17 || num6 >= 24)
				{
					continue;
				}
				string key = $"waterfog-{num6 * 17 + num5}.ytd";
				if (!dictionary2.TryGetValue(key, out var value))
				{
					value = null;
					if (dictionary.TryGetValue(key, out var value2))
					{
						YtdFile ytdFile = new YtdFile();
						ytdFile.Load(value2);
						Texture texture = ytdFile.TextureDict?.Textures?.data_items?.FirstOrDefault();
						if (texture != null)
						{
							value = Decode(texture);
						}
					}
					dictionary2[key] = value;
				}
				if (value.HasValue)
				{
					(byte[], int, int) valueOrDefault = value.GetValueOrDefault();
					double num8 = (num4 - ((double)tune.FogMinX + (double)num5 * num)) / num;
					double num9 = ((double)tune.FogMaxY - (double)num6 * num2 - num3) / num2;
					int num10 = Math.Clamp((int)(num8 * (double)valueOrDefault.Item2), 0, valueOrDefault.Item2 - 1);
					int num11 = Math.Clamp((int)(num9 * (double)valueOrDefault.Item3), 0, valueOrDefault.Item3 - 1);
					Buffer.BlockCopy(valueOrDefault.Item1, (num11 * valueOrDefault.Item2 + num10) * 4, array, num7, 3);
					flag = true;
				}
			}
		}
		if (!flag)
		{
			return null;
		}
		return array;
	}
}
