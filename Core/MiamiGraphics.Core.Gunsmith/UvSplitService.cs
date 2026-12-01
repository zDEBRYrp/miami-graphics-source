using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services;
using SharpDX;

namespace MiamiGraphics.Core.Gunsmith;

public static class UvSplitService
{
	public sealed class Result
	{
		[JsonPropertyName("version")]
		public int Version { get; set; } = 1;

		[JsonPropertyName("changed")]
		public bool Changed { get; set; }

		[JsonPropertyName("units")]
		public List<UnitResult> Units { get; set; } = new List<UnitResult>();

		[JsonPropertyName("ms")]
		public long Ms { get; set; }

		[JsonIgnore]
		public bool Fresh { get; set; }
	}

	public sealed class UnitResult
	{
		[JsonPropertyName("texture")]
		public string Texture { get; set; }

		[JsonPropertyName("textures")]
		public List<string> Textures { get; set; } = new List<string>();

		[JsonPropertyName("charts")]
		public int Charts { get; set; }

		[JsonPropertyName("shared")]
		public double Shared { get; set; }

		[JsonPropertyName("from")]
		public int[] From { get; set; }

		[JsonPropertyName("to")]
		public int[] To { get; set; }

		[JsonPropertyName("scale")]
		public double Scale { get; set; } = 1.0;

		[JsonPropertyName("downscaled")]
		public int Downscaled { get; set; }

		[JsonPropertyName("followers")]
		public double Followers { get; set; } = 1.0;

		[JsonPropertyName("split")]
		public bool Split { get; set; }

		[JsonPropertyName("skip")]
		public string Skip { get; set; }
	}

	private sealed class Doc
	{
		public string Path;

		public YdrFile Ydr;

		public YtdFile Ytd;

		public bool Dirty;

		public IEnumerable<Texture> Textures()
		{
			return ((Ydr == null) ? Ytd?.TextureDict?.Textures?.data_items : Ydr.Drawable?.ShaderGroup?.TextureDictionary?.Textures?.data_items) ?? Array.Empty<Texture>();
		}
	}

	private sealed class GeoRef
	{
		public Doc Doc;

		public DrawableGeometry G;

		public ShaderFX Shader;

		public int Lod;

		public string Diffuse;

		public ulong Key;
	}

	private sealed class Mesh
	{
		public List<GeoRef> Refs = new List<GeoRef>();

		public bool Primary;

		public bool SameSpace;

		public int Vc;

		public float[] P;

		public float[] Uv;

		public int[] Idx;

		public int[] Canon;

		public int[] TriChart;

		public int[] TriShiftU;

		public int[] TriShiftV;

		public ushort[] NewIdx;

		public byte[] NewVerts;

		public int NewVc;
	}

	private sealed class Chart
	{
		public int Id;

		public Mesh Mesh;

		public List<int> Tris = new List<int>();

		public int Sign;

		public int ShiftU;

		public int ShiftV;

		public double MinU = 1000000000.0;

		public double MinV = 1000000000.0;

		public double MaxU = -1000000000.0;

		public double MaxV = -1000000000.0;

		public double Area3;

		public double AreaTex;

		public double K = 1.0;

		public HashSet<int> Cells = new HashSet<int>();

		public Chart Alias;

		public int AliasShiftU;

		public int AliasShiftV;

		public List<Chart> Aliases = new List<Chart>();

		public bool Kept;

		public int AnchorX;

		public int AnchorY;

		public int MaskW;

		public int MaskH;

		public int PlaceX;

		public int PlaceY;

		public double E;

		public bool[] Mask;

		public List<(int Y, int X0, int X1)> Spans;

		public List<(int A, int B)>[] Runs;

		public Chart Root
		{
			get
			{
				if (Alias != null)
				{
					return Alias.Root;
				}
				return this;
			}
		}
	}

	private sealed class Unit
	{
		public string Diffuse;

		public List<GeoRef> Geos;

		public List<Mesh> Meshes = new List<Mesh>();

		public int RefW;

		public int RefH;

		public int Cell;

		public int Gutter;

		public int Align = 1;

		public List<string> TexNames = new List<string>();

		public List<ShaderFX> Shaders = new List<ShaderFX>();

		public List<Chart> Charts = new List<Chart>();

		public int OutW;

		public int OutH;

		public double Scale = 1.0;

		public bool InPlace;

		public List<(Texture Src, List<(Doc Doc, Texture Tex)> Targets, bool Follower)> Sources = new List<(Texture, List<(Doc, Texture)>, bool)>();

		public Dictionary<long, int> Pairs;

		public UnitResult Res;
	}

	private sealed class BitGrid
	{
		private readonly int _w;

		private readonly int _h;

		private readonly int _words;

		private readonly ulong[] _bits;

		private readonly int[] _free;

		private readonly int[] _first;

		public static long StatRows;

		public static long StatRoom;

		public static long StatIters;

		public static long StatCalls;

		public BitGrid(int w, int h)
		{
			_w = w;
			_h = h;
			_words = w + 63 >> 6;
			_bits = new ulong[_words * h];
			_free = new int[h];
			Array.Fill(_free, w);
			_first = new int[h];
		}

		private void AdvanceFirst(int y)
		{
			_first[y] = FirstClear(y, _first[y]);
		}

		private int FirstSet(int row, int a, int b)
		{
			int num = row * _words;
			int num2 = a >> 6;
			int num3 = b >> 6;
			for (int i = num2; i <= num3; i++)
			{
				ulong num4 = _bits[num + i];
				if (num4 != 0L)
				{
					if (i == num2)
					{
						num4 &= (ulong)(-1L << (a & 0x3F));
					}
					if (i == num3 && (b & 0x3F) != 63)
					{
						num4 &= (ulong)((1L << (b & 0x3F) + 1) - 1);
					}
					if (num4 != 0L)
					{
						return (i << 6) + BitOperations.TrailingZeroCount(num4);
					}
				}
			}
			return -1;
		}

		private int FirstClear(int row, int from)
		{
			for (int num = from; num < _w; num = (num >> 6) + 1 << 6)
			{
				ulong num2 = ~_bits[row * _words + (num >> 6)] & (ulong)(-1L << num);
				if (num2 != 0L)
				{
					return Math.Min(_w, (num >> 6 << 6) + BitOperations.TrailingZeroCount(num2));
				}
			}
			return _w;
		}

		public bool FindFirstFit(List<(int A, int B)>[] runs, int mw, int mh, out int px, out int py, int align = 1, int phaseX = 0, int phaseY = 0)
		{
			int[] array = new int[mh];
			int[] array2 = new int[mh];
			for (int i = 0; i < mh; i++)
			{
				foreach (var (num, num2) in runs[i])
				{
					array[i] += num2 - num + 1;
				}
				array2[i] = ((runs[i].Count > 0) ? runs[i][0].A : (-1));
			}
			for (int j = Up(0, phaseY); j + mh <= _h; j += align)
			{
				bool flag = true;
				int num3 = 0;
				for (int k = 0; (k < mh) & flag; k++)
				{
					flag = _free[j + k] >= array[k];
					if (array2[k] >= 0)
					{
						num3 = Math.Max(num3, _first[j + k] - array2[k]);
					}
				}
				StatRows++;
				if (!flag)
				{
					continue;
				}
				StatRoom++;
				int num4 = 0;
				num3 = Up(Math.Max(0, num3), phaseX);
				while (num3 + mw <= _w)
				{
					int num5 = -1;
					StatIters++;
					for (int l = 0; l < mh; l++)
					{
						if (num5 >= 0)
						{
							break;
						}
						int num6 = (num4 + l) % mh;
						foreach (var (num7, num8) in runs[num6])
						{
							StatCalls++;
							int num9 = FirstSet(j + num6, num3 + num7, num3 + num8);
							if (num9 >= 0)
							{
								num5 = FirstClear(j + num6, num9) - num7;
								num4 = num6;
								break;
							}
						}
					}
					if (num5 < 0)
					{
						px = num3;
						py = j;
						return true;
					}
					num3 = Up(Math.Max(num3 + 1, num5), phaseX);
				}
			}
			px = (py = -1);
			return false;
			int Up(int v, int ph)
			{
				if (align > 1)
				{
					return v + Mod(ph - v, align);
				}
				return v;
			}
		}

		public void MarkBorder(int m)
		{
			for (int i = 0; i < _h; i++)
			{
				for (int j = 0; j < _w; j++)
				{
					if (j >= m && i >= m && j < _w - m && i < _h - m)
					{
						j = _w - m - 1;
						continue;
					}
					ref ulong reference = ref _bits[i * _words + (j >> 6)];
					ulong num = (ulong)(1L << (j & 0x3F));
					if ((reference & num) == 0L)
					{
						reference |= num;
						_free[i]--;
					}
				}
			}
			for (int k = 0; k < _h; k++)
			{
				AdvanceFirst(k);
			}
		}

		public void Set(List<(int A, int B)>[] runs, int px, int py, bool wrap = false)
		{
			for (int i = 0; i < runs.Length; i++)
			{
				int num = (wrap ? Mod(py + i, _h) : (py + i));
				foreach (var item3 in runs[i])
				{
					int item = item3.A;
					int item2 = item3.B;
					for (int j = px + item; j <= px + item2; j++)
					{
						int num2 = (wrap ? Mod(j, _w) : j);
						ref ulong reference = ref _bits[num * _words + (num2 >> 6)];
						ulong num3 = (ulong)(1L << num2);
						if ((reference & num3) == 0L)
						{
							reference |= num3;
							_free[num]--;
						}
					}
				}
				AdvanceFirst(num);
			}
		}
	}

	public const string MarkerFile = "_uv_split.json";

	public const int MarkerVersion = 1;

	private const double SharedThreshold = 0.005;

	private const double DensityCap = 2.0;

	private const int MaxSide = 8192;

	private const long FileTextureBudget = 94371840L;

	internal static Action<string> Trace;

	internal static bool StrictTouch;

	private static readonly JsonSerializerOptions MarkerJson = new JsonSerializerOptions
	{
		WriteIndented = true
	};

	public static bool HasMarker(string dir)
	{
		try
		{
			string path = Path.Combine(dir, "_uv_split.json");
			if (!File.Exists(path))
			{
				return false;
			}
			Result result = JsonSerializer.Deserialize<Result>(File.ReadAllText(path));
			return result != null && result.Version >= 1;
		}
		catch
		{
			return false;
		}
	}

	public static Result ReadMarker(string dir)
	{
		try
		{
			string path = Path.Combine(dir, "_uv_split.json");
			return File.Exists(path) ? JsonSerializer.Deserialize<Result>(File.ReadAllText(path)) : null;
		}
		catch
		{
			return null;
		}
	}

	public static Result Analyze(string dir, Action<string> log = null)
	{
		return Run(dir, write: false, log);
	}

	public static Result Apply(string dir, Action<string> log = null)
	{
		Result result;
		try
		{
			result = Run(dir, write: true, log);
			result.Fresh = true;
		}
		catch (Exception ex)
		{
			result = new Result
			{
				Fresh = true,
				Units = 
				{
					new UnitResult
					{
						Skip = "ошибка: " + ex.Message
					}
				}
			};
			log?.Invoke("разделение не удалось: " + ex);
		}
		File.WriteAllText(Path.Combine(dir, "_uv_split.json"), JsonSerializer.Serialize(result, MarkerJson));
		return result;
	}

	private static Result Run(string dir, bool write, Action<string> log)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		Result result = new Result();
		string text = TextureStudio.PickSourceYdr(dir);
		if (text == null)
		{
			return result;
		}
		List<Unit> list = new List<Unit>();
		List<Doc> list2 = new List<Doc>();
		foreach (string item in Directory.GetFiles(dir).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase))
		{
			if (item.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase))
			{
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(File.ReadAllBytes(item));
				list2.Add(new Doc
				{
					Path = item,
					Ydr = ydrFile
				});
			}
			else if (item.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
			{
				YtdFile ytdFile = new YtdFile();
				ytdFile.Load(File.ReadAllBytes(item));
				list2.Add(new Doc
				{
					Path = item,
					Ytd = ytdFile
				});
			}
		}
		List<GeoRef> list3 = CollectGeometry(list2);
		string srcStem = Stem(text);
		foreach (IGrouping<string, GeoRef> item2 in list3.Where((GeoRef g) => g.Diffuse != null).GroupBy((GeoRef g) => g.Diffuse, StringComparer.OrdinalIgnoreCase))
		{
			Unit unit = new Unit
			{
				Diffuse = item2.Key,
				Geos = item2.ToList()
			};
			unit.Res = new UnitResult
			{
				Texture = item2.Key
			};
			try
			{
				if (!Prepare(unit, list2, list3, text, srcStem))
				{
					if (unit.Res.Skip != null)
					{
						result.Units.Add(unit.Res);
					}
					continue;
				}
				result.Units.Add(unit.Res);
				long elapsedMilliseconds = stopwatch.ElapsedMilliseconds;
				BuildCharts(unit);
				long elapsedMilliseconds2 = stopwatch.ElapsedMilliseconds;
				bool flag = Decide(unit);
				long elapsedMilliseconds3 = stopwatch.ElapsedMilliseconds;
				log?.Invoke($"{unit.Diffuse}: острова {elapsedMilliseconds2 - elapsedMilliseconds} мс, разбор {elapsedMilliseconds3 - elapsedMilliseconds2} мс");
				if (!flag)
				{
					continue;
				}
				bool flag2 = Pack(unit, list2);
				log?.Invoke($"{unit.Diffuse}: упаковка {stopwatch.ElapsedMilliseconds - elapsedMilliseconds3} мс");
				if (!flag2)
				{
					continue;
				}
				unit.Res.Split = true;
				log?.Invoke($"{unit.Diffuse}: {unit.RefW}x{unit.RefH} -> {unit.OutW}x{unit.OutH}, островов {unit.Charts.Count}");
				if (write)
				{
					if (!RemapGeometry(unit))
					{
						unit.Res.Split = false;
						continue;
					}
					CaptureSources(unit, list2);
					RebuildTextures(unit, 1.0, followersOnly: false);
					FixDetailScale(unit);
					list.Add(unit);
					result.Changed = true;
				}
			}
			catch (Exception ex)
			{
				unit.Res.Split = false;
				unit.Res.Skip = "ошибка: " + ex.Message;
				if (write)
				{
					throw;
				}
			}
		}
		if (write && result.Changed)
		{
			List<(string Path, byte[] Bytes)> pending = SaveAll(list2);
			HashSet<Doc> overDocs = list2.Where((Doc d) => d.Dirty && InstallPayload(d, pending) > 100663296).ToHashSet();
			if (overDocs.Count > 0)
			{
				foreach (Unit item3 in list.Where((Unit u) => u.Sources.Any(((Texture Src, List<(Doc Doc, Texture Tex)> Targets, bool Follower) s) => s.Follower && s.Targets.Any(((Doc Doc, Texture Tex) t) => overDocs.Contains(t.Doc)))))
				{
					RebuildTextures(item3, 0.5, followersOnly: true);
					item3.Res.Followers = 0.5;
					log?.Invoke(item3.Diffuse + ": файл больше потолка записи, карты " + string.Join(", ", item3.TexNames.Skip(1)) + " вдвое меньше");
				}
				pending = SaveAll(list2);
				foreach (Doc item4 in overDocs)
				{
					long num = InstallPayload(item4, pending);
					if (num > 100663296)
					{
						log?.Invoke($"{Path.GetFileName(item4.Path)}: {(double)num / 1048576.0:0.0} МБ по флагам и после пережатия - установщик ужмёт дальше");
					}
				}
			}
			foreach (var (path, bytes) in pending)
			{
				File.WriteAllBytes(path, bytes);
			}
		}
		result.Ms = stopwatch.ElapsedMilliseconds;
		return result;
	}

	private static long InstallPayload(Doc d, List<(string Path, byte[] Bytes)> saved)
	{
		if (!d.Textures().Any((Texture t) =>
		{
			switch (t?.Format)
			{
			case TextureFormat.D3DFMT_A8R8G8B8:
			case TextureFormat.D3DFMT_A8B8G8R8:
				return true;
			default:
				return false;
			}
		}))
		{
			return OversizedResourceShrinker.PayloadSizeFromHeader(saved.First(((string Path, byte[] Bytes) x) => x.Path == d.Path).Bytes);
		}
		List<(Texture, TextureFormat, byte, ushort, TextureData)> list = new List<(Texture, TextureFormat, byte, ushort, TextureData)>();
		try
		{
			foreach (Texture item6 in d.Textures())
			{
				bool flag = item6?.Data?.FullData == null;
				if (!flag)
				{
					TextureFormat format = item6.Format;
					bool flag2 = ((format == TextureFormat.D3DFMT_A8R8G8B8 || format == TextureFormat.D3DFMT_A8B8G8R8) ? true : false);
					flag = !flag2;
				}
				if (flag)
				{
					continue;
				}
				bool flag3 = true;
				byte[] fullData = item6.Data.FullData;
				for (int num = 3; num < Math.Min(fullData.Length, (long)item6.Width * (long)item6.Height * 4); num += 4)
				{
					if (fullData[num] != byte.MaxValue)
					{
						flag3 = false;
						break;
					}
				}
				int num2 = (flag3 ? 8 : 16);
				int width = item6.Width;
				int height = item6.Height;
				int num3 = 1;
				int num4 = 0;
				for (int num5 = Math.Max(width, height); num5 > 4; num5 >>= 1)
				{
					num3++;
				}
				for (int num6 = 0; num6 < num3; num6++)
				{
					num4 += Math.Max(1, (Math.Max(1, width >> num6) + 3) / 4) * Math.Max(1, (Math.Max(1, height >> num6) + 3) / 4) * num2;
				}
				list.Add((item6, item6.Format, item6.Levels, item6.Stride, item6.Data));
				item6.Format = (flag3 ? TextureFormat.D3DFMT_DXT1 : TextureFormat.D3DFMT_DXT5);
				item6.Levels = (byte)num3;
				item6.Stride = (ushort)(Math.Max(1, (width + 3) / 4) * num2 * Math.Max(1, (height + 3) / 4) / height);
				item6.Data = new TextureData
				{
					FullData = new byte[num4]
				};
			}
			return OversizedResourceShrinker.PayloadSizeFromHeader((d.Ydr != null) ? d.Ydr.Save() : d.Ytd.Save());
		}
		finally
		{
			foreach (var item7 in list)
			{
				Texture item = item7.Item1;
				TextureFormat item2 = item7.Item2;
				byte item3 = item7.Item3;
				ushort item4 = item7.Item4;
				TextureData item5 = item7.Item5;
				item.Format = item2;
				item.Levels = item3;
				item.Stride = item4;
				item.Data = item5;
			}
		}
	}

	private static List<(string Path, byte[] Bytes)> SaveAll(List<Doc> docs)
	{
		return (from d in docs
			where d.Dirty
			select (Path: d.Path, (d.Ydr != null) ? d.Ydr.Save() : d.Ytd.Save())).ToList();
	}

	private static string Stem(string path)
	{
		string text = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
		if (text.EndsWith("_hi") || text.EndsWith("+hi"))
		{
			string text2 = text;
			text = text2.Substring(0, text2.Length - 3);
		}
		return text;
	}

	private static List<GeoRef> CollectGeometry(List<Doc> docs)
	{
		List<GeoRef> list = new List<GeoRef>();
		foreach (Doc item in docs.Where((Doc d) => d.Ydr != null))
		{
			Drawable drawable = item.Ydr.Drawable;
			ShaderFX[] array = drawable?.ShaderGroup?.Shaders?.data_items;
			DrawableModel[][] array2 = new DrawableModel[4][]
			{
				drawable?.DrawableModels?.High,
				drawable?.DrawableModels?.Med,
				drawable?.DrawableModels?.Low,
				drawable?.DrawableModels?.VLow
			};
			for (int num = 0; num < array2.Length; num++)
			{
				if (array2[num] == null)
				{
					continue;
				}
				DrawableModel[] array3 = array2[num];
				for (int num2 = 0; num2 < array3.Length; num2++)
				{
					DrawableGeometry[] array4 = array3[num2]?.Geometries ?? Array.Empty<DrawableGeometry>();
					foreach (DrawableGeometry drawableGeometry in array4)
					{
						if (drawableGeometry?.VertexData?.VertexBytes != null && drawableGeometry.IndexBuffer?.Indices != null)
						{
							ShaderFX shaderFX = drawableGeometry.Shader ?? ((array != null && drawableGeometry.ShaderID < array.Length) ? array[drawableGeometry.ShaderID] : null);
							list.Add(new GeoRef
							{
								Doc = item,
								G = drawableGeometry,
								Shader = shaderFX,
								Lod = num,
								Diffuse = DiffuseName(shaderFX),
								Key = ContentKey(drawableGeometry)
							});
						}
					}
				}
			}
		}
		return list;
	}

	private static ulong ContentKey(DrawableGeometry g)
	{
		ulong num = 1469598103934665603uL;
		num = (num ^ (ulong)g.VertexData.VertexStride) * 1099511628211L;
		byte[] vertexBytes = g.VertexData.VertexBytes;
		foreach (byte b in vertexBytes)
		{
			num = (num ^ b) * 1099511628211L;
		}
		ushort[] indices = g.IndexBuffer.Indices;
		foreach (ushort num2 in indices)
		{
			num = (num ^ num2) * 1099511628211L;
		}
		return num;
	}

	internal static string DiffuseName(ShaderFX sh)
	{
		ShaderParametersBlock shaderParametersBlock = sh?.ParametersList;
		if (shaderParametersBlock?.Parameters == null || shaderParametersBlock.Hashes == null)
		{
			return null;
		}
		string text = null;
		for (int i = 0; i < shaderParametersBlock.Parameters.Length; i++)
		{
			if (shaderParametersBlock.Parameters[i]?.Data is TextureBase textureBase && !string.IsNullOrEmpty(textureBase.Name))
			{
				if (shaderParametersBlock.Hashes[i].ToString().ToLowerInvariant().Contains("diffuse"))
				{
					return textureBase.Name;
				}
				if (text == null)
				{
					text = textureBase.Name;
				}
			}
		}
		return text;
	}

	private static bool IsLayoutSampler(string hashName, string texName)
	{
		if (texName.EndsWith("pal", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		if (hashName.Contains("detail") || hashName.Contains("pal") || hashName.Contains("tint"))
		{
			return false;
		}
		if (!hashName.Contains("diffuse") && !hashName.Contains("bump") && !hashName.Contains("normal"))
		{
			return hashName.Contains("spec");
		}
		return true;
	}

	private static bool Prepare(Unit unit, List<Doc> docs, List<GeoRef> all, string src, string srcStem)
	{
		if (unit.Diffuse.StartsWith("brelok", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		HashSet<ulong> hashSet = (from g in unit.Geos
			where g.Lod == 0 && string.Equals(g.Doc.Path, src, StringComparison.OrdinalIgnoreCase)
			select g.Key).ToHashSet();
		if (hashSet.Count == 0)
		{
			return false;
		}
		List<Texture> list = (from t in docs.SelectMany((Doc d) => d.Textures())
			where t != null && string.Equals(t.Name, unit.Diffuse, StringComparison.OrdinalIgnoreCase)
			select t).ToList();
		if (list.Count == 0)
		{
			unit.Res.Skip = "текстура не найдена в файлах гана";
			return false;
		}
		Texture texture = list.OrderByDescending((Texture t) => t.Width * t.Height).First();
		unit.RefW = texture.Width;
		unit.RefH = texture.Height;
		unit.Res.From = new int[2] { unit.RefW, unit.RefH };
		if (unit.RefW < 16 || unit.RefH < 16)
		{
			unit.Res.Skip = "текстура меньше 16 пикселей";
			return false;
		}
		int num = Math.Max(unit.RefW, unit.RefH);
		unit.Cell = Math.Max(1, num / 1024);
		unit.Gutter = ((unit.Cell >= 4) ? 1 : 2);
		unit.Align = Math.Max(1, 8 / unit.Cell);
		HashSet<string> hashSet2 = (from g in all
			where g.Diffuse != null && !string.Equals(g.Diffuse, unit.Diffuse, StringComparison.OrdinalIgnoreCase)
			select g.Diffuse).ToHashSet(StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet3 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (ShaderFX item in (from g in unit.Geos
			select g.Shader into s
			where s != null
			select s).Distinct())
		{
			unit.Shaders.Add(item);
			ShaderParametersBlock parametersList = item.ParametersList;
			for (int num2 = 0; num2 < (parametersList?.Parameters?.Length).GetValueOrDefault(); num2++)
			{
				string text = parametersList.Hashes[num2].ToString().ToLowerInvariant();
				object obj = parametersList.Parameters[num2]?.Data;
				if (obj is TextureBase textureBase && !string.IsNullOrEmpty(textureBase.Name) && IsLayoutSampler(text, textureBase.Name))
				{
					hashSet3.Add(textureBase.Name);
				}
				if (text == "globalanimuv0" && obj is SharpDX.Vector4 vector && (vector.X != 1f || vector.Y != 0f || vector.Z != 0f))
				{
					unit.Res.Skip = "у шейдера анимация UV";
					return false;
				}
				if (text == "globalanimuv1" && obj is SharpDX.Vector4 vector2 && (vector2.X != 0f || vector2.Y != 1f || vector2.Z != 0f))
				{
					unit.Res.Skip = "у шейдера анимация UV";
					return false;
				}
			}
		}
		hashSet3.Add(unit.Diffuse);
		foreach (string n in hashSet3)
		{
			if (!string.Equals(n, unit.Diffuse, StringComparison.OrdinalIgnoreCase) && hashSet2.Contains(n))
			{
				unit.Res.Skip = "карта " + n + " - диффуз другой детали";
				return false;
			}
			if (!docs.SelectMany((Doc d) => d.Textures()).Any((Texture t) => t != null && string.Equals(t.Name, n, StringComparison.OrdinalIgnoreCase)))
			{
				unit.Res.Skip = "карты " + n + " нет в файлах гана (общая игровая)";
				return false;
			}
		}
		unit.TexNames = hashSet3.OrderBy((string a) => (!string.Equals(a, unit.Diffuse, StringComparison.OrdinalIgnoreCase)) ? 1 : 0).ThenBy((string result) => result).ToList();
		unit.Res.Textures = unit.TexNames.ToList();
		foreach (IGrouping<ulong, GeoRef> item2 in from g in unit.Geos
			group g by g.Key)
		{
			Mesh mesh = ReadMesh(item2.First().G);
			mesh.Refs.AddRange(item2);
			mesh.Primary = hashSet.Contains(item2.Key);
			mesh.SameSpace = item2.Any((GeoRef g) => Stem(g.Doc.Path) == srcStem);
			unit.Meshes.Add(mesh);
		}
		return true;
	}

	private static Mesh ReadMesh(DrawableGeometry g)
	{
		VertexData vertexData = g.VertexData;
		VertexDeclaration info = vertexData.Info;
		int vertexStride = vertexData.VertexStride;
		int vertexCount = vertexData.VertexCount;
		byte[] vertexBytes = vertexData.VertexBytes;
		int componentOffset = info.GetComponentOffset(0);
		int componentOffset2 = info.GetComponentOffset(6);
		VertexComponentType componentType = info.GetComponentType(0);
		VertexComponentType componentType2 = info.GetComponentType(6);
		if (componentOffset2 < 0 || (componentType2 != VertexComponentType.Float2 && componentType2 != VertexComponentType.Half2))
		{
			throw new InvalidOperationException(Loc.T("error.uvSplit.noUv0"));
		}
		Mesh mesh = new Mesh
		{
			Vc = vertexCount,
			P = new float[vertexCount * 3],
			Uv = new float[vertexCount * 2]
		};
		for (int i = 0; i < vertexCount; i++)
		{
			int num = i * vertexStride + componentOffset;
			for (int j = 0; j < 3; j++)
			{
				mesh.P[i * 3 + j] = ((componentType == VertexComponentType.Half4 || componentType == VertexComponentType.Half2) ? ((float)BitConverter.ToHalf(vertexBytes, num + j * 2)) : BitConverter.ToSingle(vertexBytes, num + j * 4));
			}
			int num2 = i * vertexStride + componentOffset2;
			if (componentType2 == VertexComponentType.Half2)
			{
				mesh.Uv[i * 2] = (float)BitConverter.ToHalf(vertexBytes, num2);
				mesh.Uv[i * 2 + 1] = (float)BitConverter.ToHalf(vertexBytes, num2 + 2);
			}
			else
			{
				mesh.Uv[i * 2] = BitConverter.ToSingle(vertexBytes, num2);
				mesh.Uv[i * 2 + 1] = BitConverter.ToSingle(vertexBytes, num2 + 4);
			}
		}
		ushort[] indices = g.IndexBuffer.Indices;
		mesh.Idx = new int[indices.Length - indices.Length % 3];
		for (int k = 0; k < mesh.Idx.Length; k++)
		{
			mesh.Idx[k] = ((indices[k] < vertexCount) ? indices[k] : 0);
		}
		mesh.Canon = new int[vertexCount];
		Dictionary<(long, long, long, long, long), int> dictionary = new Dictionary<(long, long, long, long, long), int>();
		for (int l = 0; l < vertexCount; l++)
		{
			(long, long, long, long, long) key = ((long)Math.Round((double)mesh.P[l * 3] * 10000.0), (long)Math.Round((double)mesh.P[l * 3 + 1] * 10000.0), (long)Math.Round((double)mesh.P[l * 3 + 2] * 10000.0), (long)Math.Round((double)mesh.Uv[l * 2] * 100000.0), (long)Math.Round((double)mesh.Uv[l * 2 + 1] * 100000.0));
			if (!dictionary.TryGetValue(key, out var value))
			{
				value = (dictionary[key] = dictionary.Count);
			}
			mesh.Canon[l] = value;
		}
		int num3 = mesh.Idx.Length / 3;
		mesh.TriChart = Enumerable.Repeat(-1, num3).ToArray();
		mesh.TriShiftU = new int[num3];
		mesh.TriShiftV = new int[num3];
		return mesh;
	}

	private static void BuildCharts(Unit unit)
	{
		int nx = Math.Max(1, unit.RefW / unit.Cell);
		int ny = Math.Max(1, unit.RefH / unit.Cell);
		foreach (Mesh item in unit.Meshes.Where((Mesh m) => m.Primary))
		{
			int num = item.Idx.Length / 3;
			int[] array = new int[num];
			for (int num2 = 0; num2 < num; num2++)
			{
				double value = UvArea2(item, num2);
				array[num2] = ((!(Math.Abs(value) < 1E-14)) ? Math.Sign(value) : 0);
			}
			Dictionary<(int, int), List<int>> dictionary = new Dictionary<(int, int), List<int>>();
			for (int num3 = 0; num3 < num; num3++)
			{
				for (int num4 = 0; num4 < 3; num4++)
				{
					int num5 = item.Canon[item.Idx[num3 * 3 + num4]];
					int num6 = item.Canon[item.Idx[num3 * 3 + (num4 + 1) % 3]];
					(int, int) key = ((num5 < num6) ? (num5, num6) : (num6, num5));
					if (!dictionary.TryGetValue(key, out var value2))
					{
						value2 = (dictionary[key] = new List<int>(2));
					}
					value2.Add(num3);
				}
			}
			bool[] array2 = new bool[num];
			Queue<int> queue = new Queue<int>();
			for (int num7 = 0; num7 < num; num7++)
			{
				if (array2[num7] || array[num7] == 0)
				{
					continue;
				}
				Chart chart = new Chart
				{
					Id = unit.Charts.Count,
					Mesh = item,
					Sign = array[num7]
				};
				chart.ShiftU = (int)Math.Floor(Math.Min(item.Uv[item.Idx[num7 * 3] * 2], Math.Min(item.Uv[item.Idx[num7 * 3 + 1] * 2], item.Uv[item.Idx[num7 * 3 + 2] * 2])));
				chart.ShiftV = (int)Math.Floor(Math.Min(item.Uv[item.Idx[num7 * 3] * 2 + 1], Math.Min(item.Uv[item.Idx[num7 * 3 + 1] * 2 + 1], item.Uv[item.Idx[num7 * 3 + 2] * 2 + 1])));
				array2[num7] = true;
				queue.Enqueue(num7);
				List<int> list2 = new List<int>();
				Dictionary<int, int> dictionary2 = new Dictionary<int, int>();
				while (queue.Count > 0)
				{
					int num8 = queue.Dequeue();
					list2.Clear();
					RasterTri(item, num8, 0, 0, unit.RefW, unit.RefH, unit.Cell, nx, ny, list2);
					bool flag = false;
					foreach (int item2 in list2)
					{
						if (dictionary2.TryGetValue(item2, out var value3) && !SharesVertex(item, value3, num8))
						{
							flag = true;
							break;
						}
					}
					if (flag)
					{
						array2[num8] = false;
						continue;
					}
					chart.Tris.Add(num8);
					item.TriChart[num8] = chart.Id;
					foreach (int item3 in list2)
					{
						chart.Cells.Add(item3);
						dictionary2.TryAdd(item3, num8);
					}
					for (int num9 = 0; num9 < 3; num9++)
					{
						int num10 = item.Canon[item.Idx[num8 * 3 + num9]];
						int num11 = item.Canon[item.Idx[num8 * 3 + (num9 + 1) % 3]];
						foreach (int item4 in dictionary[(num10 < num11) ? (num10, num11) : (num11, num10)])
						{
							if (!array2[item4] && array[item4] == chart.Sign)
							{
								array2[item4] = true;
								queue.Enqueue(item4);
							}
						}
					}
				}
				unit.Charts.Add(chart);
			}
			Dictionary<int, int> dictionary3 = new Dictionary<int, int>();
			for (int num12 = 0; num12 < num; num12++)
			{
				if (item.TriChart[num12] >= 0)
				{
					for (int num13 = 0; num13 < 3; num13++)
					{
						dictionary3.TryAdd(item.Canon[item.Idx[num12 * 3 + num13]], item.TriChart[num12]);
					}
				}
			}
			bool flag2 = true;
			while (flag2)
			{
				flag2 = false;
				for (int num14 = 0; num14 < num; num14++)
				{
					if (item.TriChart[num14] >= 0)
					{
						continue;
					}
					for (int num15 = 0; num15 < 3; num15++)
					{
						if (item.TriChart[num14] >= 0)
						{
							break;
						}
						if (dictionary3.TryGetValue(item.Canon[item.Idx[num14 * 3 + num15]], out var value4))
						{
							item.TriChart[num14] = value4;
						}
					}
					if (item.TriChart[num14] >= 0)
					{
						unit.Charts[item.TriChart[num14]].Tris.Add(num14);
						for (int num16 = 0; num16 < 3; num16++)
						{
							dictionary3.TryAdd(item.Canon[item.Idx[num14 * 3 + num16]], item.TriChart[num14]);
						}
						flag2 = true;
					}
				}
			}
			for (int num17 = 0; num17 < num; num17++)
			{
				if (item.TriChart[num17] >= 0)
				{
					continue;
				}
				Chart chart2 = new Chart
				{
					Id = unit.Charts.Count,
					Mesh = item
				};
				chart2.ShiftU = (int)Math.Floor(Math.Min(item.Uv[item.Idx[num17 * 3] * 2], Math.Min(item.Uv[item.Idx[num17 * 3 + 1] * 2], item.Uv[item.Idx[num17 * 3 + 2] * 2])));
				chart2.ShiftV = (int)Math.Floor(Math.Min(item.Uv[item.Idx[num17 * 3] * 2 + 1], Math.Min(item.Uv[item.Idx[num17 * 3 + 1] * 2 + 1], item.Uv[item.Idx[num17 * 3 + 2] * 2 + 1])));
				chart2.Tris.Add(num17);
				item.TriChart[num17] = chart2.Id;
				List<int> list3 = new List<int>();
				RasterTri(item, num17, 0, 0, unit.RefW, unit.RefH, unit.Cell, nx, ny, list3);
				foreach (int item5 in list3)
				{
					chart2.Cells.Add(item5);
				}
				unit.Charts.Add(chart2);
			}
		}
		foreach (Chart chart3 in unit.Charts)
		{
			Mesh mesh = chart3.Mesh;
			foreach (int tri in chart3.Tris)
			{
				for (int num18 = 0; num18 < 3; num18++)
				{
					int num19 = mesh.Idx[tri * 3 + num18];
					double val = mesh.Uv[num19 * 2] - (float)chart3.ShiftU;
					double val2 = mesh.Uv[num19 * 2 + 1] - (float)chart3.ShiftV;
					chart3.MinU = Math.Min(chart3.MinU, val);
					chart3.MaxU = Math.Max(chart3.MaxU, val);
					chart3.MinV = Math.Min(chart3.MinV, val2);
					chart3.MaxV = Math.Max(chart3.MaxV, val2);
				}
				chart3.AreaTex += Math.Abs(UvArea2(mesh, tri)) / 2.0 * (double)unit.RefW * (double)unit.RefH;
				chart3.Area3 += Area3(mesh, tri);
			}
		}
	}

	private static bool SharesVertex(Mesh m, int a, int b)
	{
		for (int i = 0; i < 3; i++)
		{
			int num = m.Canon[m.Idx[a * 3 + i]];
			if (num == m.Canon[m.Idx[b * 3]] || num == m.Canon[m.Idx[b * 3 + 1]] || num == m.Canon[m.Idx[b * 3 + 2]])
			{
				return true;
			}
		}
		return false;
	}

	private static double UvArea2(Mesh m, int t)
	{
		int num = m.Idx[t * 3];
		int num2 = m.Idx[t * 3 + 1];
		int num3 = m.Idx[t * 3 + 2];
		double num4 = m.Uv[num * 2];
		double num5 = m.Uv[num * 2 + 1];
		return ((double)m.Uv[num2 * 2] - num4) * ((double)m.Uv[num3 * 2 + 1] - num5) - ((double)m.Uv[num3 * 2] - num4) * ((double)m.Uv[num2 * 2 + 1] - num5);
	}

	private static double Area3(Mesh m, int t)
	{
		int num = m.Idx[t * 3];
		int num2 = m.Idx[t * 3 + 1];
		int num3 = m.Idx[t * 3 + 2];
		double num4 = m.P[num2 * 3] - m.P[num * 3];
		double num5 = m.P[num2 * 3 + 1] - m.P[num * 3 + 1];
		double num6 = m.P[num2 * 3 + 2] - m.P[num * 3 + 2];
		double num7 = m.P[num3 * 3] - m.P[num * 3];
		double num8 = m.P[num3 * 3 + 1] - m.P[num * 3 + 1];
		double num9 = m.P[num3 * 3 + 2] - m.P[num * 3 + 2];
		double num10 = num5 * num9 - num6 * num8;
		double num11 = num6 * num7 - num4 * num9;
		double num12 = num4 * num8 - num5 * num7;
		return Math.Sqrt(num10 * num10 + num11 * num11 + num12 * num12) / 2.0;
	}

	private static void RasterTri(Mesh m, int t, int shiftU, int shiftV, int w, int h, int cell, int nx, int ny, List<int> outCells)
	{
		Span<double> span = stackalloc double[3];
		Span<double> span2 = stackalloc double[3];
		for (int i = 0; i < 3; i++)
		{
			int num = m.Idx[t * 3 + i];
			span[i] = (m.Uv[num * 2] - (float)shiftU) * (float)w / (float)cell;
			span2[i] = (m.Uv[num * 2 + 1] - (float)shiftV) * (float)h / (float)cell;
		}
		int num2 = (int)Math.Floor(Math.Min(span[0], Math.Min(span[1], span[2])));
		int num3 = (int)Math.Ceiling(Math.Max(span[0], Math.Max(span[1], span[2])));
		int num4 = (int)Math.Floor(Math.Min(span2[0], Math.Min(span2[1], span2[2])));
		int num5 = (int)Math.Ceiling(Math.Max(span2[0], Math.Max(span2[1], span2[2])));
		if ((long)(num3 - num2 + 1) * (long)(num5 - num4 + 1) > 4L * (long)nx * ny)
		{
			return;
		}
		int count = outCells.Count;
		for (int j = num4; j <= num5; j++)
		{
			for (int k = num2; k <= num3; k++)
			{
				double qx = (double)k + 0.5;
				double qy = (double)j + 0.5;
				if (Inside(span, span2, qx, qy))
				{
					outCells.Add(Mod(j, ny) * nx + Mod(k, nx));
				}
			}
		}
		if (outCells.Count == count)
		{
			int a = (int)Math.Floor((span[0] + span[1] + span[2]) / 3.0);
			int a2 = (int)Math.Floor((span2[0] + span2[1] + span2[2]) / 3.0);
			outCells.Add(Mod(a2, ny) * nx + Mod(a, nx));
		}
	}

	private static bool Inside(ReadOnlySpan<double> u, ReadOnlySpan<double> v, double qx, double qy)
	{
		double num = (u[1] - qx) * (v[2] - qy) - (u[2] - qx) * (v[1] - qy);
		double num2 = (u[2] - qx) * (v[0] - qy) - (u[0] - qx) * (v[2] - qy);
		double num3 = (u[0] - qx) * (v[1] - qy) - (u[1] - qx) * (v[0] - qy);
		if (!(num >= 0.0) || !(num2 >= 0.0) || !(num3 >= 0.0))
		{
			if (num <= 0.0 && num2 <= 0.0)
			{
				return num3 <= 0.0;
			}
			return false;
		}
		return true;
	}

	private static int Mod(int a, int n)
	{
		return (a % n + n) % n;
	}

	private static bool Decide(Unit unit)
	{
		List<Chart> charts = unit.Charts;
		unit.Res.Charts = charts.Count;
		if (charts.Count == 0)
		{
			return false;
		}
		int num = Math.Max(1, unit.RefW / unit.Cell) * Math.Max(1, unit.RefH / unit.Cell);
		int[] array = new int[num];
		Array.Fill(array, -1);
		int[] array2 = new int[charts.Sum((Chart c) => c.Cells.Count)];
		int[] array3 = new int[array2.Length];
		int num2 = 0;
		foreach (Chart item in charts)
		{
			foreach (int cell in item.Cells)
			{
				array3[num2] = item.Id;
				array2[num2] = array[cell];
				array[cell] = num2++;
			}
		}
		Dictionary<long, int> dictionary = new Dictionary<long, int>();
		List<int> list = new List<int>(8);
		for (int num3 = 0; num3 < num; num3++)
		{
			if (array[num3] < 0 || array2[array[num3]] < 0)
			{
				continue;
			}
			list.Clear();
			for (int num4 = array[num3]; num4 >= 0; num4 = array2[num4])
			{
				list.Add(array3[num4]);
			}
			for (int num5 = 0; num5 < list.Count; num5++)
			{
				for (int num6 = num5 + 1; num6 < list.Count; num6++)
				{
					CollectionsMarshal.GetValueRefOrAddDefault(dictionary, (list[num5] < list[num6]) ? (((long)list[num5] << 32) | (uint)list[num6]) : (((long)list[num6] << 32) | (uint)list[num5]), out var _)++;
				}
			}
		}
		foreach (long item2 in dictionary.Keys.ToList())
		{
			int index = (int)(item2 >> 32);
			int index2 = (int)(item2 & 0xFFFFFFFFu);
			int num7 = dictionary[item2];
			if (!StrictTouch && num7 < 3 && (double)num7 < 0.5 * (double)Math.Min(charts[index].Cells.Count, charts[index2].Cells.Count))
			{
				dictionary.Remove(item2);
			}
		}
		unit.Pairs = dictionary;
		Trace?.Invoke($"  пар {dictionary.Count}, членств {array2.Length}");
		Dictionary<int, HashSet<(long, long, long)>> posCache = new Dictionary<int, HashSet<(long, long, long)>>();
		foreach (var (num10, _) in dictionary.OrderByDescending((KeyValuePair<long, int> p) => p.Value))
		{
			int index3 = (int)(num10 >> 32);
			int index4 = (int)(num10 & 0xFFFFFFFFu);
			Chart small;
			Chart chart3;
			if (charts[index3].Cells.Count < charts[index4].Cells.Count)
			{
				Chart chart = charts[index4];
				Chart chart2 = charts[index3];
				small = chart2;
				chart3 = chart;
			}
			else
			{
				Chart chart4 = charts[index3];
				Chart chart2 = charts[index4];
				small = chart2;
				chart3 = chart4;
			}
			if (small.Alias != null || chart3.Root == small)
			{
				continue;
			}
			HashSet<(long, long, long)> hashSet = Pos(chart3.Root);
			int num11 = 0;
			int num12 = 0;
			foreach (var item3 in Pos(small))
			{
				num12++;
				if (hashSet.Contains(item3))
				{
					num11++;
				}
			}
			if (num12 == 0 || (double)num11 < (double)num12 * 0.9)
			{
				continue;
			}
			Chart root = chart3.Root;
			small.Alias = root;
			small.AliasShiftU = (int)Math.Round((double)root.ShiftU + (root.MinU + root.MaxU) / 2.0 - (double)small.ShiftU - (small.MinU + small.MaxU) / 2.0);
			small.AliasShiftV = (int)Math.Round((double)root.ShiftV + (root.MinV + root.MaxV) / 2.0 - (double)small.ShiftV - (small.MinV + small.MaxV) / 2.0);
			foreach (Chart item4 in charts.Where((Chart c) => c.Alias == small))
			{
				item4.Alias = root;
				item4.AliasShiftU += small.AliasShiftU;
				item4.AliasShiftV += small.AliasShiftV;
			}
		}
		foreach (Chart item5 in charts.Where((Chart c) => c.Alias != null))
		{
			Chart alias = item5.Alias;
			alias.Aliases.Add(item5);
			double num13 = item5.ShiftU + item5.AliasShiftU - alias.ShiftU;
			double num14 = item5.ShiftV + item5.AliasShiftV - alias.ShiftV;
			alias.MinU = Math.Min(alias.MinU, item5.MinU + num13);
			alias.MaxU = Math.Max(alias.MaxU, item5.MaxU + num13);
			alias.MinV = Math.Min(alias.MinV, item5.MinV + num14);
			alias.MaxV = Math.Max(alias.MaxV, item5.MaxV + num14);
		}
		bool flag = dictionary.Keys.Any((long k) => charts[(int)(k >> 32)].Root != charts[(int)(k & 0xFFFFFFFFu)].Root);
		long num15 = 0L;
		long num16 = 0L;
		for (int num17 = 0; num17 < num; num17++)
		{
			if (array[num17] < 0)
			{
				continue;
			}
			num15++;
			int id = charts[array3[array[num17]]].Root.Id;
			for (int num18 = array2[array[num17]]; num18 >= 0; num18 = array2[num18])
			{
				if (charts[array3[num18]].Root.Id != id)
				{
					num16++;
					break;
				}
			}
		}
		if (!flag)
		{
			num16 = 0L;
		}
		unit.Res.Shared = ((num15 == 0L) ? 0.0 : Math.Round((double)num16 / (double)num15, 4));
		if (!StrictTouch && (num16 < 16 || (double)num16 < (double)num15 * 0.005))
		{
			unit.Res.Skip = "общих пикселей нет";
			return false;
		}
		return true;
		HashSet<(long, long, long)> Pos(Chart c)
		{
			if (posCache.TryGetValue(c.Id, out var value))
			{
				return value;
			}
			value = new HashSet<(long, long, long)>();
			foreach (int tri in c.Tris)
			{
				for (int i = 0; i < 3; i++)
				{
					int v = c.Mesh.Idx[tri * 3 + i];
					value.Add(Q(c.Mesh, v));
				}
			}
			return posCache[c.Id] = value;
		}
	}

	private static (long, long, long) Q(Mesh m, int v)
	{
		return ((long)Math.Round(m.P[v * 3] * 1000f), (long)Math.Round(m.P[v * 3 + 1] * 1000f), (long)Math.Round(m.P[v * 3 + 2] * 1000f));
	}

	private static bool Pack(Unit unit, List<Doc> docs)
	{
		List<Chart> list = unit.Charts.Where((Chart c) => c.Alias == null).ToList();
		double all3 = list.Sum((Chart c) => c.Area3);
		if (list.Any((Chart c) => (c.MaxU - c.MinU > 1.5 || c.MaxV - c.MinV > 1.5) && c.Area3 > all3 * 0.01))
		{
			unit.Res.Skip = "текстура повторяется по детали";
			return false;
		}
		List<(Chart c, double d)> list2 = (from c in list
			where c.Area3 > 1E-10 && c.AreaTex > 0.0
			select (c: c, d: Math.Sqrt(c.AreaTex / c.Area3)) into x
			orderby x.d
			select x).ToList();
		double num = list2.Sum(((Chart c, double d) x) => x.c.Area3);
		double num2 = 0.0;
		double num3 = 0.0;
		foreach (var item in list2)
		{
			num2 += item.c.Area3;
			if (num2 >= num / 2.0)
			{
				num3 = item.d;
				break;
			}
		}
		int num4 = 0;
		foreach (Chart item2 in list)
		{
			double num5 = 1.0;
			if (item2.Area3 > 1E-10 && item2.AreaTex > 0.0 && num3 > 0.0)
			{
				num5 = Math.Min(1.0, 2.0 * num3 / Math.Sqrt(item2.AreaTex / item2.Area3));
			}
			else if (item2.AreaTex > 0.0)
			{
				num5 = Math.Min(1.0, Math.Sqrt(4.0 * (double)unit.Cell * (double)unit.Cell / item2.AreaTex));
			}
			item2.K = num5;
			if (num5 < 0.999)
			{
				num4++;
			}
		}
		unit.Res.Downscaled = num4;
		if (TryPackInPlace(unit, list))
		{
			Done(unit.RefW, unit.RefH, 1.0);
			unit.InPlace = true;
			return true;
		}
		List<(int, int)> list3 = new List<(int, int)>
		{
			(unit.RefW, unit.RefH),
			(unit.RefW * 2, unit.RefH),
			(unit.RefW, unit.RefH * 2),
			(unit.RefW * 2, unit.RefH * 2)
		}.Where(((int W, int H) c) => c.W <= 8192 && c.H <= 8192 && FitsBudget(unit, docs, c.W, c.H)).ToList();
		if (list3.Count == 0)
		{
			list3.Add((unit.RefW, unit.RefH));
		}
		if (Math.Max(unit.RefW, unit.RefH) <= 1024)
		{
			double[] array = new double[2] { 1.15, 1.3 };
			foreach (double num7 in array)
			{
				list3.Add((R((double)(unit.RefW * 2) * num7), R((double)(unit.RefH * 2) * num7)));
			}
		}
		foreach (var (num8, num9) in list3)
		{
			if (TryPack(unit, list, num8, num9, 1.0))
			{
				Done(num8, num9, 1.0);
				return true;
			}
		}
		(int, int) tuple2 = list3.OrderByDescending(((int W, int H) c) => (long)c.W * (long)c.H).First();
		double num10 = list.Sum((Chart c) => c.AreaTex * c.K * c.K) + 1.0;
		double num11 = (double)tuple2.Item1 * (double)tuple2.Item2;
		double num12 = Math.Min(0.97, Math.Sqrt(num11 * 0.7 / num10));
		int num13 = 0;
		while (num13 < 12 && num12 > 0.2)
		{
			if (TryPack(unit, list, tuple2.Item1, tuple2.Item2, num12))
			{
				Done(tuple2.Item1, tuple2.Item2, num12);
				return true;
			}
			num13++;
			num12 *= 0.93;
		}
		unit.Res.Skip = "острова не уложились";
		return false;
		void Done(int w, int h, double sc)
		{
			unit.OutW = w;
			unit.OutH = h;
			unit.Scale = sc;
			unit.Res.To = new int[2] { w, h };
			unit.Res.Scale = Math.Round(sc, 3);
		}
		static int R(double v)
		{
			return (int)Math.Ceiling(v / 4.0) * 4;
		}
	}

	private static bool FitsBudget(Unit unit, List<Doc> docs, int w, int h)
	{
		double num = (double)w / (double)unit.RefW;
		double num2 = (double)h / (double)unit.RefH;
		foreach (Doc doc in docs)
		{
			List<Texture> list = (from t in doc.Textures()
				where t != null
				select t).ToList();
			if (!list.Any((Texture t) => unit.TexNames.Contains(t.Name, StringComparer.OrdinalIgnoreCase)))
			{
				continue;
			}
			double num3 = 0.0;
			foreach (Texture item in list)
			{
				bool flag = unit.TexNames.Contains(item.Name, StringComparer.OrdinalIgnoreCase);
				double num4 = (double)(int)item.Width * (double)(int)item.Height * (flag ? (num * num2) : 1.0);
				double num5 = ((item.Format == TextureFormat.D3DFMT_DXT1) ? 0.5 : 1.0);
				num3 += num4 * num5 * 4.0 / 3.0;
			}
			if (num3 > 94371840.0)
			{
				return false;
			}
		}
		return true;
	}

	private static int BorderCells(Unit unit)
	{
		return Math.Max(1, 8 / unit.Cell);
	}

	private static int AlignOf(Unit unit, Chart c)
	{
		if (!(Math.Abs(c.E - 1.0) < 1E-09))
		{
			return 1;
		}
		return unit.Align;
	}

	private static bool TryPackInPlace(Unit unit, List<Chart> roots)
	{
		int cell = unit.Cell;
		int gutter = unit.Gutter;
		int num = unit.RefW / cell;
		int num2 = unit.RefH / cell;
		Dictionary<Chart, HashSet<Chart>> dictionary = roots.ToDictionary((Chart result) => result, (Chart _) => new HashSet<Chart>());
		foreach (long key2 in unit.Pairs.Keys)
		{
			Chart root = unit.Charts[(int)(key2 >> 32)].Root;
			Chart root2 = unit.Charts[(int)(key2 & 0xFFFFFFFFu)].Root;
			if (root != root2)
			{
				dictionary[root].Add(root2);
				dictionary[root2].Add(root);
			}
		}
		HashSet<Chart> kept = new HashSet<Chart>();
		foreach (Chart item in roots.OrderByDescending((Chart chart) => chart.AreaTex))
		{
			if (!dictionary[item].Any(kept.Contains))
			{
				kept.Add(item);
			}
		}
		List<Chart> list = roots.Where((Chart item) => !kept.Contains(item)).ToList();
		Trace?.Invoke($"  на месте? стоят {kept.Count}, спорных {list.Count}, их площадь {list.Sum((Chart chart) => chart.AreaTex * chart.K * chart.K) / ((double)unit.RefW * (double)unit.RefH):P1}");
		if (Trace != null && list.Count < 12)
		{
			foreach (Chart c in list)
			{
				foreach (Chart o in dictionary[c].Where(kept.Contains))
				{
					List<int> ov = o.Tris.SelectMany((int t) => new int[3]
					{
						o.Mesh.Idx[t * 3],
						o.Mesh.Idx[t * 3 + 1],
						o.Mesh.Idx[t * 3 + 2]
					}).Distinct().ToList();
					List<double> list2 = (from v in c.Tris.SelectMany((int t) => new int[3]
						{
							c.Mesh.Idx[t * 3],
							c.Mesh.Idx[t * 3 + 1],
							c.Mesh.Idx[t * 3 + 2]
						}).Distinct()
						select ov.Min((int w) => Math.Sqrt(Math.Pow(c.Mesh.P[v * 3] - o.Mesh.P[w * 3], 2.0) + Math.Pow(c.Mesh.P[v * 3 + 1] - o.Mesh.P[w * 3 + 1], 2.0) + Math.Pow(c.Mesh.P[v * 3 + 2] - o.Mesh.P[w * 3 + 2], 2.0))) into x
						orderby x
						select x).ToList();
					long key = ((c.Id < o.Id) ? (((long)c.Id << 32) | (uint)o.Id) : (((long)o.Id << 32) | (uint)c.Id));
					Action<string> trace = Trace;
					DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(96, 11);
					defaultInterpolatedStringHandler.AppendLiteral("    #");
					defaultInterpolatedStringHandler.AppendFormatted(c.Id);
					defaultInterpolatedStringHandler.AppendLiteral(" (");
					defaultInterpolatedStringHandler.AppendFormatted(c.Tris.Count);
					defaultInterpolatedStringHandler.AppendLiteral(" тр, ");
					defaultInterpolatedStringHandler.AppendFormatted(c.Area3 * 10000.0, "0.0");
					defaultInterpolatedStringHandler.AppendLiteral(" см2, знак ");
					defaultInterpolatedStringHandler.AppendFormatted(c.Sign);
					defaultInterpolatedStringHandler.AppendLiteral(") vs #");
					defaultInterpolatedStringHandler.AppendFormatted(o.Id);
					defaultInterpolatedStringHandler.AppendLiteral(" (");
					defaultInterpolatedStringHandler.AppendFormatted(o.Tris.Count);
					defaultInterpolatedStringHandler.AppendLiteral(" тр, ");
					defaultInterpolatedStringHandler.AppendFormatted(o.Area3 * 10000.0, "0.0");
					defaultInterpolatedStringHandler.AppendLiteral(" см2, знак ");
					defaultInterpolatedStringHandler.AppendFormatted(o.Sign);
					defaultInterpolatedStringHandler.AppendLiteral("): общих клеток ");
					defaultInterpolatedStringHandler.AppendFormatted(unit.Pairs.GetValueOrDefault(key));
					defaultInterpolatedStringHandler.AppendLiteral(", до соседа медиана ");
					defaultInterpolatedStringHandler.AppendFormatted(list2[list2.Count / 2] * 1000.0, "0.0");
					defaultInterpolatedStringHandler.AppendLiteral(" мм, макс ");
					defaultInterpolatedStringHandler.AppendFormatted(list2[list2.Count - 1] * 1000.0, "0.0");
					defaultInterpolatedStringHandler.AppendLiteral(" мм");
					trace(defaultInterpolatedStringHandler.ToStringAndClear());
				}
			}
		}
		if (list.Count == 0)
		{
			return false;
		}
		if (list.Sum((Chart chart) => chart.AreaTex * chart.K * chart.K) > 0.35 * (double)unit.RefW * (double)unit.RefH)
		{
			return false;
		}
		BitGrid bitGrid = new BitGrid(num, num2);
		bitGrid.MarkBorder(BorderCells(unit));
		foreach (Chart item2 in kept)
		{
			BuildMask(unit, item2, 1.0);
			item2.PlaceX = item2.AnchorX / cell - gutter;
			item2.PlaceY = item2.AnchorY / cell - gutter;
			bitGrid.Set(item2.Runs, item2.PlaceX, item2.PlaceY, wrap: true);
		}
		foreach (Chart item3 in list)
		{
			BuildMask(unit, item3, item3.K);
			if (item3.MaskW > num || item3.MaskH > num2)
			{
				return false;
			}
		}
		foreach (Chart item4 in from chart in list
			orderby chart.MaskH descending, chart.MaskW descending
			select chart)
		{
			if (!bitGrid.FindFirstFit(item4.Runs, item4.MaskW, item4.MaskH, out var px, out var py, AlignOf(unit, item4), item4.AnchorX / cell - gutter, item4.AnchorY / cell - gutter))
			{
				Trace?.Invoke($"  на месте не влез остров {item4.MaskW}x{item4.MaskH}");
				return false;
			}
			bitGrid.Set(item4.Runs, px, py);
			item4.PlaceX = px;
			item4.PlaceY = py;
		}
		foreach (Chart item5 in kept)
		{
			item5.Kept = true;
		}
		Trace?.Invoke($"  на месте: стоят {kept.Count}, переехали {list.Count}");
		return true;
	}

	private static bool TryPack(Unit unit, List<Chart> roots, int outW, int outH, double globalScale)
	{
		int cell = unit.Cell;
		int gutter = unit.Gutter;
		int num = outW / cell;
		int num2 = outH / cell;
		Stopwatch stopwatch = Stopwatch.StartNew();
		long num3 = 0L;
		foreach (Chart root in roots)
		{
			BuildMask(unit, root, root.K * globalScale);
			num3 += root.Mask.Count((bool b) => b);
		}
		Trace?.Invoke($"  маски {stopwatch.ElapsedMilliseconds} мс, {outW}x{outH} s={globalScale:0.###}, клеток {num3} из {(long)num * (long)num2}");
		if (num3 > (long)num * (long)num2)
		{
			return false;
		}
		List<Chart> list = (from c in roots
			orderby c.MaskH descending, c.MaskW descending
			select c).ToList();
		BitGrid bitGrid = new BitGrid(num, num2);
		bitGrid.MarkBorder(BorderCells(unit));
		bool flag = true;
		foreach (Chart item in list)
		{
			if (item.MaskW > num || item.MaskH > num2 || !bitGrid.FindFirstFit(item.Runs, item.MaskW, item.MaskH, out var px, out var py, AlignOf(unit, item), item.AnchorX / cell - gutter, item.AnchorY / cell - gutter))
			{
				flag = false;
				break;
			}
			bitGrid.Set(item.Runs, px, py);
			item.PlaceX = px;
			item.PlaceY = py;
		}
		Trace?.Invoke($"  укладка {stopwatch.ElapsedMilliseconds} мс: {(flag ? "влезло" : "нет")}; строк {BitGrid.StatRows} с местом {BitGrid.StatRoom} шагов {BitGrid.StatIters} вызовов {BitGrid.StatCalls}");
		BitGrid.StatRows = (BitGrid.StatRoom = (BitGrid.StatIters = (BitGrid.StatCalls = 0L)));
		return flag;
	}

	private static void BuildMask(Unit unit, Chart c, double e)
	{
		int cell = unit.Cell;
		int gutter = unit.Gutter;
		c.E = e;
		double num = c.MinU * (double)unit.RefW;
		double num2 = c.MinV * (double)unit.RefH;
		double num3 = c.MaxU * (double)unit.RefW;
		double num4 = c.MaxV * (double)unit.RefH;
		c.AnchorX = (int)Math.Floor(num / (double)cell) * cell;
		c.AnchorY = (int)Math.Floor(num2 / (double)cell) * cell;
		int num5 = (int)Math.Ceiling((num3 - (double)c.AnchorX) * e / (double)cell) + 1;
		int num6 = (int)Math.Ceiling((num4 - (double)c.AnchorY) * e / (double)cell) + 1;
		c.MaskW = num5 + 2 * gutter;
		c.MaskH = num6 + 2 * gutter;
		bool[] array = new bool[c.MaskW * c.MaskH];
		Span<double> span = stackalloc double[3];
		Span<double> span2 = stackalloc double[3];
		foreach (var item6 in c.Tris.Select((int t) => (Mesh: c.Mesh, t: t, 0, 0)).Concat(c.Aliases.SelectMany((Chart a) => a.Tris.Select((int t) => (Mesh: a.Mesh, t: t, AliasShiftU: a.AliasShiftU, AliasShiftV: a.AliasShiftV)))))
		{
			Mesh item = item6.Mesh;
			int item2 = item6.t;
			int item3 = item6.Item3;
			int item4 = item6.Item4;
			for (int num7 = 0; num7 < 3; num7++)
			{
				int num8 = item.Idx[item2 * 3 + num7];
				span[num7] = (double)((item.Uv[num8 * 2] + (float)item3 - (float)c.ShiftU) * (float)unit.RefW - (float)c.AnchorX) * e / (double)cell + (double)gutter;
				span2[num7] = (double)((item.Uv[num8 * 2 + 1] + (float)item4 - (float)c.ShiftV) * (float)unit.RefH - (float)c.AnchorY) * e / (double)cell + (double)gutter;
			}
			if (Math.Abs((span[1] - span[0]) * (span2[2] - span2[0]) - (span[2] - span[0]) * (span2[1] - span2[0])) < 1E-09)
			{
				for (int num9 = 0; num9 < 3; num9++)
				{
					double num10 = span[num9];
					double num11 = span2[num9];
					double num12 = span[(num9 + 1) % 3];
					double num13 = span2[(num9 + 1) % 3];
					int num14 = Math.Max(1, (int)Math.Ceiling(Math.Max(Math.Abs(num12 - num10), Math.Abs(num13 - num11)) * 2.0));
					for (int num15 = 0; num15 <= num14; num15++)
					{
						int num16 = (int)Math.Floor(num10 + (num12 - num10) * (double)num15 / (double)num14);
						int num17 = (int)Math.Floor(num11 + (num13 - num11) * (double)num15 / (double)num14);
						if (num16 >= 0 && num17 >= 0 && num16 < c.MaskW && num17 < c.MaskH)
						{
							array[num17 * c.MaskW + num16] = true;
						}
					}
				}
				continue;
			}
			int num18 = Math.Max(0, (int)Math.Floor(Math.Min(span[0], Math.Min(span[1], span[2]))));
			int num19 = Math.Min(c.MaskW - 1, (int)Math.Floor(Math.Max(span[0], Math.Max(span[1], span[2]))));
			int num20 = Math.Max(0, (int)Math.Floor(Math.Min(span2[0], Math.Min(span2[1], span2[2]))));
			int num21 = Math.Min(c.MaskH - 1, (int)Math.Floor(Math.Max(span2[0], Math.Max(span2[1], span2[2]))));
			for (int num22 = num20; num22 <= num21; num22++)
			{
				for (int num23 = num18; num23 <= num19; num23++)
				{
					if (!array[num22 * c.MaskW + num23] && TriBoxOverlap(span, span2, num23, num22, num23 + 1, num22 + 1))
					{
						array[num22 * c.MaskW + num23] = true;
					}
				}
			}
		}
		bool[] array2 = new bool[array.Length];
		for (int num24 = 0; num24 < c.MaskH; num24++)
		{
			for (int num25 = 0; num25 < c.MaskW; num25++)
			{
				if (!array[num24 * c.MaskW + num25])
				{
					continue;
				}
				for (int num26 = -gutter; num26 <= gutter; num26++)
				{
					int num27 = num24 + num26;
					if (num27 < 0 || num27 >= c.MaskH)
					{
						continue;
					}
					for (int num28 = -gutter; num28 <= gutter; num28++)
					{
						int num29 = num25 + num28;
						if (num29 >= 0 && num29 < c.MaskW)
						{
							array2[num27 * c.MaskW + num29] = true;
						}
					}
				}
			}
		}
		c.Mask = array2;
		c.Runs = new List<(int, int)>[c.MaskH];
		for (int num30 = 0; num30 < c.MaskH; num30++)
		{
			List<(int, int)> list = new List<(int, int)>();
			int num31 = 0;
			while (num31 < c.MaskW)
			{
				for (; num31 < c.MaskW && !array2[num30 * c.MaskW + num31]; num31++)
				{
				}
				if (num31 >= c.MaskW)
				{
					break;
				}
				int item5 = num31;
				for (; num31 < c.MaskW && array2[num30 * c.MaskW + num31]; num31++)
				{
				}
				list.Add((item5, num31 - 1));
			}
			c.Runs[num30] = list;
		}
	}

	private static bool TriBoxOverlap(ReadOnlySpan<double> u, ReadOnlySpan<double> v, double x0, double y0, double x1, double y1)
	{
		if (Math.Max(u[0], Math.Max(u[1], u[2])) < x0 || Math.Min(u[0], Math.Min(u[1], u[2])) > x1)
		{
			return false;
		}
		if (Math.Max(v[0], Math.Max(v[1], v[2])) < y0 || Math.Min(v[0], Math.Min(v[1], v[2])) > y1)
		{
			return false;
		}
		for (int i = 0; i < 3; i++)
		{
			int index = (i + 1) % 3;
			int index2 = (i + 2) % 3;
			double num = v[index] - v[i];
			double num2 = 0.0 - (u[index] - u[i]);
			double value = num * (u[index2] - u[i]) + num2 * (v[index2] - v[i]);
			if (Math.Abs(value) < 1E-18)
			{
				continue;
			}
			double num3 = double.NegativeInfinity;
			(double, double)[] array = new (double, double)[4]
			{
				(x0, y0),
				(x1, y0),
				(x0, y1),
				(x1, y1)
			};
			for (int j = 0; j < array.Length; j++)
			{
				(double, double) tuple = array[j];
				double item = tuple.Item1;
				double item2 = tuple.Item2;
				double num4 = (num * (item - u[i]) + num2 * (item2 - v[i])) * (double)Math.Sign(value);
				if (num4 > num3)
				{
					num3 = num4;
				}
			}
			if (num3 < 0.0)
			{
				return false;
			}
		}
		return true;
	}

	private static (double U, double V) Transform(Unit unit, Chart c, double u, double v)
	{
		double num = (u - (double)c.ShiftU) * (double)unit.RefW;
		double num2 = (v - (double)c.ShiftV) * (double)unit.RefH;
		double num3 = (num - (double)c.AnchorX) * c.E + (double)((c.PlaceX + unit.Gutter) * unit.Cell);
		return new ValueTuple<double, double>(item2: ((num2 - (double)c.AnchorY) * c.E + (double)((c.PlaceY + unit.Gutter) * unit.Cell)) / (double)unit.OutH, item1: num3 / (double)unit.OutW);
	}

	private static bool RemapGeometry(Unit unit)
	{
		List<Chart> charts = unit.Charts;
		int num = Math.Max(1, unit.RefW / unit.Cell);
		int n = Math.Max(1, unit.RefH / unit.Cell);
		Dictionary<int, List<Chart>> dictionary = new Dictionary<int, List<Chart>>();
		foreach (Chart item in charts.Where((Chart c) => c.Alias == null))
		{
			foreach (int cell in item.Cells)
			{
				List<Chart> list3;
				if (!dictionary.TryGetValue(cell, out var value))
				{
					List<Chart> list = (dictionary[cell] = new List<Chart>(2));
					list3 = list;
				}
				else
				{
					list3 = value;
				}
				list3.Add(item);
			}
		}
		Dictionary<int, List<(double, double, double)>> centers = new Dictionary<int, List<(double, double, double)>>();
		foreach (Mesh mesh in unit.Meshes)
		{
			int num2 = mesh.Idx.Length / 3;
			for (int num3 = 0; num3 < num2; num3++)
			{
				if (mesh.Primary && mesh.TriChart[num3] >= 0)
				{
					Chart chart = charts[mesh.TriChart[num3]];
					mesh.TriChart[num3] = chart.Root.Id;
					if (chart.Alias != null)
					{
						mesh.TriShiftU[num3] = chart.AliasShiftU;
						mesh.TriShiftV[num3] = chart.AliasShiftV;
					}
					continue;
				}
				double num4 = 0.0;
				double num5 = 0.0;
				for (int num6 = 0; num6 < 3; num6++)
				{
					int num7 = mesh.Idx[num3 * 3 + num6];
					num4 += (double)(mesh.Uv[num7 * 2] / 3f);
					num5 += (double)(mesh.Uv[num7 * 2 + 1] / 3f);
				}
				int num8 = Mod((int)Math.Floor(num4 * (double)unit.RefW / (double)unit.Cell), num);
				int num9 = Mod((int)Math.Floor(num5 * (double)unit.RefH / (double)unit.Cell), n);
				Chart chart2 = null;
				for (int num10 = 0; num10 <= 3; num10++)
				{
					if (chart2 != null)
					{
						break;
					}
					List<Chart> list4 = new List<Chart>();
					for (int num11 = -num10; num11 <= num10; num11++)
					{
						for (int num12 = -num10; num12 <= num10; num12++)
						{
							if (dictionary.TryGetValue(Mod(num9 + num11, n) * num + Mod(num8 + num12, num), out var value2))
							{
								list4.AddRange(value2);
							}
						}
					}
					if (list4.Count == 0)
					{
						continue;
					}
					if (list4.Count == 1 || !mesh.SameSpace)
					{
						chart2 = list4[0];
						break;
					}
					(double, double, double) p = Centroid(mesh, num3);
					chart2 = (from c in list4.Distinct()
						orderby Centers(c).Min(((double, double, double) q) => Sq(q, p))
						select c).First();
				}
				if (chart2 == null)
				{
					chart2 = charts.First((Chart c) => c.Alias == null);
				}
				mesh.TriChart[num3] = chart2.Id;
				AlignShift(mesh, num3, chart2);
			}
			VertexData vertexData = mesh.Refs[0].G.VertexData;
			int vertexStride = vertexData.VertexStride;
			int componentOffset = vertexData.Info.GetComponentOffset(6);
			VertexComponentType componentType = vertexData.Info.GetComponentType(6);
			Dictionary<(int, int, int, int), int> dictionary2 = new Dictionary<(int, int, int, int), int>();
			List<byte> list5 = new List<byte>(vertexData.VertexBytes.Length + 1024);
			ushort[] array = new ushort[mesh.Idx.Length];
			for (int num13 = 0; num13 < num2; num13++)
			{
				Chart chart3 = charts[mesh.TriChart[num13]];
				for (int num14 = 0; num14 < 3; num14++)
				{
					int num15 = mesh.Idx[num13 * 3 + num14];
					(int, int, int, int) key = (num15, chart3.Id, mesh.TriShiftU[num13], mesh.TriShiftV[num13]);
					if (!dictionary2.TryGetValue(key, out var value3))
					{
						value3 = dictionary2.Count;
						if (value3 > 65535)
						{
							unit.Res.Skip = "после копий вершин больше 65535";
							return false;
						}
						dictionary2[key] = value3;
						byte[] array2 = new byte[vertexStride];
						Buffer.BlockCopy(vertexData.VertexBytes, num15 * vertexStride, array2, 0, vertexStride);
						var (num16, num17) = Transform(unit, chart3, mesh.Uv[num15 * 2] + (float)mesh.TriShiftU[num13], mesh.Uv[num15 * 2 + 1] + (float)mesh.TriShiftV[num13]);
						if (componentType == VertexComponentType.Half2)
						{
							BitConverter.TryWriteBytes(array2.AsSpan(componentOffset, 2), (global::System.Half)num16);
							BitConverter.TryWriteBytes(array2.AsSpan(componentOffset + 2, 2), (global::System.Half)num17);
						}
						else
						{
							BitConverter.TryWriteBytes(array2.AsSpan(componentOffset, 4), (float)num16);
							BitConverter.TryWriteBytes(array2.AsSpan(componentOffset + 4, 4), (float)num17);
						}
						list5.AddRange(array2);
					}
					array[num13 * 3 + num14] = (ushort)value3;
				}
			}
			mesh.NewVerts = list5.ToArray();
			mesh.NewIdx = array;
			mesh.NewVc = dictionary2.Count;
		}
		foreach (Mesh mesh2 in unit.Meshes)
		{
			foreach (GeoRef @ref in mesh2.Refs)
			{
				DrawableGeometry g = @ref.G;
				g.VertexData.VertexBytes = (byte[])mesh2.NewVerts.Clone();
				g.VertexData.VertexCount = mesh2.NewVc;
				if (g.VertexBuffer != null)
				{
					g.VertexBuffer.VertexCount = (uint)mesh2.NewVc;
					if (g.VertexBuffer.Data1 != null && g.VertexBuffer.Data1 != g.VertexData)
					{
						g.VertexBuffer.Data1.VertexBytes = g.VertexData.VertexBytes;
						g.VertexBuffer.Data1.VertexCount = mesh2.NewVc;
					}
					if (g.VertexBuffer.Data2 != null && g.VertexBuffer.Data2 != g.VertexData)
					{
						g.VertexBuffer.Data2.VertexBytes = g.VertexData.VertexBytes;
						g.VertexBuffer.Data2.VertexCount = mesh2.NewVc;
					}
				}
				g.VerticesCount = (ushort)Math.Min(65535, mesh2.NewVc);
				g.IndexBuffer.Indices = (ushort[])mesh2.NewIdx.Clone();
				g.IndexBuffer.IndicesCount = (uint)mesh2.NewIdx.Length;
				@ref.Doc.Dirty = true;
			}
		}
		return true;
		List<(double, double, double)> Centers(Chart c)
		{
			if (centers.TryGetValue(c.Id, out var value4))
			{
				return value4;
			}
			value4 = new List<(double, double, double)>();
			foreach (int tri in c.Tris)
			{
				value4.Add(Centroid(c.Mesh, tri));
			}
			foreach (Chart item2 in charts.Where((Chart a) => a.Alias != null && a.Root == c))
			{
				foreach (int tri2 in item2.Tris)
				{
					value4.Add(Centroid(item2.Mesh, tri2));
				}
			}
			return centers[c.Id] = value4;
		}
	}

	private static void AlignShift(Mesh m, int t, Chart c)
	{
		double num = 0.0;
		double num2 = 0.0;
		for (int i = 0; i < 3; i++)
		{
			int num3 = m.Idx[t * 3 + i];
			num += (double)(m.Uv[num3 * 2] / 3f);
			num2 += (double)(m.Uv[num3 * 2 + 1] / 3f);
		}
		double num4 = (double)c.ShiftU + (c.MinU + c.MaxU) / 2.0;
		double num5 = (double)c.ShiftV + (c.MinV + c.MaxV) / 2.0;
		m.TriShiftU[t] = (int)Math.Round(num4 - num);
		m.TriShiftV[t] = (int)Math.Round(num5 - num2);
	}

	private static (double, double, double) Centroid(Mesh m, int t)
	{
		double num = 0.0;
		double num2 = 0.0;
		double num3 = 0.0;
		for (int i = 0; i < 3; i++)
		{
			int num4 = m.Idx[t * 3 + i];
			num += (double)m.P[num4 * 3];
			num2 += (double)m.P[num4 * 3 + 1];
			num3 += (double)m.P[num4 * 3 + 2];
		}
		return (num / 3.0, num2 / 3.0, num3 / 3.0);
	}

	private static double Sq((double, double, double) a, (double, double, double) b)
	{
		double num = a.Item1 - b.Item1;
		double num2 = a.Item2 - b.Item2;
		double num3 = a.Item3 - b.Item3;
		return num * num + num2 * num2 + num3 * num3;
	}

	private static void CaptureSources(Unit unit, List<Doc> docs)
	{
		foreach (string name in unit.TexNames)
		{
			foreach (IGrouping<(ushort, ushort), (Doc, Texture)> item4 in from x in docs.SelectMany((Doc d) => from t in d.Textures()
					where t != null && string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)
					select (d: d, t: t)).ToList()
				group x by (Width: x.t.Width, Height: x.t.Height))
			{
				Texture item = item4.First().Item2;
				Texture item2 = new Texture
				{
					Name = item.Name,
					Width = item.Width,
					Height = item.Height,
					Depth = item.Depth,
					Levels = item.Levels,
					Format = item.Format,
					Stride = item.Stride,
					Data = new TextureData
					{
						FullData = item.Data?.FullData
					}
				};
				bool item3 = !string.Equals(name, unit.Diffuse, StringComparison.OrdinalIgnoreCase);
				unit.Sources.Add((item2, item4.ToList(), item3));
			}
		}
	}

	private static void RebuildTextures(Unit unit, double followerScale, bool followersOnly)
	{
		List<Chart> list = unit.Charts.Where((Chart c) => c.Alias == null).ToList();
		if (list.Any((Chart c) => c.Spans == null))
		{
			PrepareSpans(unit, list);
		}
		foreach (var (tex, list2, flag) in unit.Sources)
		{
			if (followersOnly && !flag)
			{
				continue;
			}
			Texture texture = BuildTexture(unit, list, tex, flag ? followerScale : 1.0);
			foreach (var item3 in list2)
			{
				Doc item = item3.Item1;
				Texture item2 = item3.Item2;
				item2.Width = texture.Width;
				item2.Height = texture.Height;
				item2.Depth = 1;
				item2.Levels = texture.Levels;
				item2.Format = texture.Format;
				item2.Stride = texture.Stride;
				item2.Data = new TextureData
				{
					FullData = texture.Data.FullData
				};
				item.Dirty = true;
			}
		}
	}

	private static void PrepareSpans(Unit unit, List<Chart> roots)
	{
		int num = unit.OutW / unit.Cell;
		int num2 = unit.OutH / unit.Cell;
		List<Chart> list = roots.Where((Chart c) => !c.Kept).ToList();
		for (int num3 = 0; num3 < list.Count; num3++)
		{
			Chart chart = list[num3];
			chart.Spans = new List<(int, int, int)>();
			for (int num4 = 0; num4 < chart.MaskH; num4++)
			{
				int num5 = chart.PlaceY + num4;
				if (num5 < 0 || num5 >= num2)
				{
					continue;
				}
				foreach (var item3 in chart.Runs[num4])
				{
					int item = item3.A;
					int item2 = item3.B;
					int num6 = Math.Max(0, chart.PlaceX + item);
					int num7 = Math.Min(num - 1, chart.PlaceX + item2);
					if (num7 >= num6)
					{
						chart.Spans.Add((num5, num6, num7));
					}
				}
			}
		}
	}

	private static byte[] DecodeBgra(Texture tex)
	{
		try
		{
			byte[] pixels = DDSIO.GetPixels(tex, 0);
			if (pixels != null && pixels.Length >= (long)tex.Width * (long)tex.Height * 4)
			{
				return pixels;
			}
		}
		catch
		{
		}
		return TextureCodec.PngToBgra(TextureCodec.ToPng(tex)).Bgra;
	}

	private static Texture BuildTexture(Unit unit, List<Chart> roots, Texture tex, double extraScale)
	{
		int sw = tex.Width;
		int sh = tex.Height;
		double sfx = (double)sw / (double)unit.RefW;
		double sfy = (double)sh / (double)unit.RefH;
		double fx = sfx * extraScale;
		double fy = sfy * extraScale;
		int dw = Math.Max(4, (int)Math.Round((double)unit.OutW * fx));
		int dh = Math.Max(4, (int)Math.Round((double)unit.OutH * fy));
		byte[] srcPx = DecodeBgra(tex);
		byte[] dst = (unit.InPlace ? ((byte[])srcPx.Clone()) : new byte[dw * dh * 4]);
		bool[] owned = new bool[dw * dh];
		int cell = unit.Cell;
		int g = unit.Gutter;
		List<(byte[] Px, int W, int H)> pyramid = new List<(byte[], int, int)> { (srcPx, sw, sh) };
		List<Chart> list = roots.Where((Chart c) => !c.Kept).ToList();
		Level(pyramid, list.Select(LevelOf).DefaultIfEmpty(0).Max());
		Parallel.ForEach(list, (Chart c) =>
		{
			double num22 = (c.PlaceX + g) * cell;
			double num23 = (c.PlaceY + g) * cell;
			double num24 = (num22 - (double)c.AnchorX) * fx;
			double num25 = (num23 - (double)c.AnchorY) * fy;
			bool flag5 = Math.Abs(c.E - 1.0) < 1E-09 && extraScale == 1.0 && Math.Abs(num24 - Math.Round(num24)) < 1E-06 && Math.Abs(num25 - Math.Round(num25)) < 1E-06;
			int num26 = (int)Math.Round(num24);
			int num27 = (int)Math.Round(num25);
			(byte[], int, int) tuple2 = pyramid[(!flag5) ? LevelOf(c) : 0];
			double num28 = (double)tuple2.Item2 / (double)sw;
			double num29 = (double)tuple2.Item3 / (double)sh;
			foreach (var span in c.Spans)
			{
				int item4 = span.Y;
				int item5 = span.X0;
				int item6 = span.X1;
				int num30 = (int)Math.Floor((double)(item4 * cell) * fy);
				int num31 = Math.Min(dh, (int)Math.Floor((double)((item4 + 1) * cell) * fy));
				int num32 = (int)Math.Floor((double)(item5 * cell) * fx);
				int num33 = Math.Min(dw, (int)Math.Floor((double)((item6 + 1) * cell) * fx));
				if (num33 > num32)
				{
					for (int i = num30; i < num31; i++)
					{
						Array.Fill(owned, value: true, i * dw + num32, num33 - num32);
						if (flag5)
						{
							int num34 = Mod(i - num27, sh);
							int num36;
							for (int j = num32; j < num33; j += num36)
							{
								int num35 = Mod(j - num26, sw);
								num36 = Math.Min(num33 - j, sw - num35);
								Buffer.BlockCopy(srcPx, (num34 * sw + num35) * 4, dst, (i * dw + j) * 4, num36 * 4);
							}
						}
						else
						{
							for (int k = num32; k < num33; k++)
							{
								double num37 = ((double)k + 0.5) / fx;
								double num38 = ((double)i + 0.5) / fy;
								double num39 = (num37 - num22) / c.E + (double)c.AnchorX;
								double num40 = (num38 - num23) / c.E + (double)c.AnchorY;
								Bilinear(tuple2.Item1, tuple2.Item2, tuple2.Item3, num39 * sfx * num28 - 0.5, num40 * sfy * num29 - 0.5, dst, (i * dw + k) * 4);
							}
						}
					}
				}
			}
		});
		if (!unit.InPlace)
		{
			FillEmpty(dst, owned, dw, dh);
		}
		int num = ((tex.Levels <= 1) ? 1 : Math.Max(1, 1 + (int)Math.Floor(Math.Log2(Math.Max(1.0, (double)Math.Min(dw, dh) / 4.0)))));
		TextureFormat format = tex.Format;
		bool flag = format == TextureFormat.D3DFMT_DXT1;
		bool flag2 = flag || format == TextureFormat.D3DFMT_DXT3 || format == TextureFormat.D3DFMT_DXT5;
		if (flag2 && !flag && (long)dw * (long)dh > (long)sw * (long)sh && Opaque(srcPx))
		{
			flag = true;
		}
		TextureFormat textureFormat;
		if (flag2)
		{
			textureFormat = (flag ? TextureFormat.D3DFMT_DXT1 : TextureFormat.D3DFMT_DXT5);
		}
		else
		{
			textureFormat = ((format == TextureFormat.D3DFMT_A8B8G8R8) ? TextureFormat.D3DFMT_A8B8G8R8 : TextureFormat.D3DFMT_A8R8G8B8);
		}
		bool flag3 = (unit.InPlace & flag2) && format == textureFormat && dw == sw && dh == sh;
		if (flag3)
		{
			num = tex.Levels;
		}
		int num2 = (flag ? 8 : 16);
		int[] array = new int[num + 1];
		for (int num3 = 0; num3 < num; num3++)
		{
			array[num3 + 1] = array[num3] + Math.Max(1, (Math.Max(1, sw >> num3) + 3) / 4) * Math.Max(1, (Math.Max(1, sh >> num3) + 3) / 4) * num2;
		}
		if (flag3 && tex.Data?.FullData?.Length < array[num])
		{
			flag3 = false;
		}
		bool[] array2 = null;
		int num4 = 0;
		int num5 = 0;
		if (flag3)
		{
			num4 = Math.Max(1, (dw + 3) / 4);
			num5 = Math.Max(1, (dh + 3) / 4);
			array2 = new bool[num4 * num5];
			for (int num6 = 0; num6 < dh; num6++)
			{
				for (int num7 = 0; num7 < dw; num7++)
				{
					if (owned[num6 * dw + num7])
					{
						array2[num6 / 4 * num4 + num7 / 4] = true;
					}
				}
			}
		}
		int[] array3 = null;
		bool flag4 = !unit.InPlace && extraScale == 1.0 && sw == unit.RefW && sh == unit.RefH && tex.Levels > 1;
		int num8 = unit.OutW / cell;
		int num9 = unit.OutH / cell;
		if (flag4)
		{
			array3 = new int[num8 * num9];
			Array.Fill(array3, -1);
			for (int num10 = 0; num10 < list.Count; num10++)
			{
				foreach (var span2 in list[num10].Spans)
				{
					int item = span2.Y;
					int item2 = span2.X0;
					int item3 = span2.X1;
					for (int num11 = item2; num11 <= item3; num11++)
					{
						array3[item * num8 + num11] = num10;
					}
				}
			}
		}
		List<byte[]> list2 = new List<byte[]>();
		byte[] array4 = dst;
		int num12 = dw;
		int num13 = dh;
		for (int num14 = 0; num14 < num; num14++)
		{
			if (num14 > 0)
			{
				(array4, num12, num13) = Downsample(array4, num12, num13);
			}
			if (flag4 && num14 > 0 && num14 <= 4)
			{
				CopyModMips(tex, num14, array4, num12, num13, unit, list, array3, num8, num9);
			}
			if (flag3)
			{
				int num15 = Math.Max(1, (num12 + 3) / 4);
				int num16 = Math.Max(1, (num13 + 3) / 4);
				bool[] array5 = new bool[num15 * num16];
				for (int num17 = 0; num17 < num5; num17++)
				{
					for (int num18 = 0; num18 < num4; num18++)
					{
						if (array2[num17 * num4 + num18])
						{
							array5[Math.Min(num16 - 1, num17 >> num14) * num15 + Math.Min(num15 - 1, num18 >> num14)] = true;
						}
					}
				}
				list2.Add(BcBlockEncoder.Encode(array4, num12, num13, !flag, tex.Data.FullData, array[num14], array5));
			}
			else if (flag2)
			{
				list2.Add(BcBlockEncoder.Encode(array4, num12, num13, !flag));
			}
			else if (textureFormat == TextureFormat.D3DFMT_A8B8G8R8)
			{
				byte[] array6 = new byte[array4.Length];
				for (int num19 = 0; num19 < array4.Length; num19 += 4)
				{
					array6[num19] = array4[num19 + 2];
					array6[num19 + 1] = array4[num19 + 1];
					array6[num19 + 2] = array4[num19];
					array6[num19 + 3] = array4[num19 + 3];
				}
				list2.Add(array6);
			}
			else
			{
				list2.Add((byte[])array4.Clone());
			}
		}
		byte[] array7 = new byte[list2.Sum((byte[] x) => x.Length)];
		int num20 = 0;
		foreach (byte[] item7 in list2)
		{
			Buffer.BlockCopy(item7, 0, array7, num20, item7.Length);
			num20 += item7.Length;
		}
		int num21 = (flag2 ? (Math.Max(1, (dw + 3) / 4) * (flag ? 8 : 16) * Math.Max(1, (dh + 3) / 4) / dh) : (dw * 4));
		return new Texture
		{
			Width = (ushort)dw,
			Height = (ushort)dh,
			Depth = 1,
			Levels = (byte)num,
			Format = textureFormat,
			Stride = (ushort)num21,
			Data = new TextureData
			{
				FullData = array7
			}
		};
		int LevelOf(Chart c)
		{
			if (!(c.E * extraScale < 0.75))
			{
				return 0;
			}
			return Math.Min(12, (int)Math.Floor(Math.Log2(1.0 / (c.E * extraScale))));
		}
	}

	private static void CopyModMips(Texture tex, int l, byte[] cur, int cw, int chh, Unit unit, List<Chart> movers, int[] owner, int wcells, int hcells)
	{
		if (l >= tex.Levels)
		{
			return;
		}
		byte[] orig;
		try
		{
			orig = DDSIO.GetPixels(tex, l);
		}
		catch
		{
			return;
		}
		int ow = Math.Max(1, tex.Width >> l);
		int oh = Math.Max(1, tex.Height >> l);
		int step = 1 << l;
		int cell = unit.Cell;
		int g = unit.Gutter;
		if (orig == null || orig.Length < ow * oh * 4)
		{
			return;
		}
		(bool ok, int x, int y)[] shift = movers.Select((Chart c) =>
		{
			if (Math.Abs(c.E - 1.0) > 1E-09)
			{
				return (ok: false, x: 0, y: 0);
			}
			int num = (c.PlaceX + g) * cell - c.AnchorX;
			int num2 = (c.PlaceY + g) * cell - c.AnchorY;
			return (ok: num % step == 0 && num2 % step == 0, x: num / step, y: num2 / step);
		}).ToArray();
		Parallel.For(0, chh, (int y) =>
		{
			int num = y * step / cell;
			int num2 = Math.Min(hcells - 1, ((y + 1) * step - 1) / cell);
			for (int i = 0; i < cw; i++)
			{
				int num3 = i * step / cell;
				int num4 = Math.Min(wcells - 1, ((i + 1) * step - 1) / cell);
				int num5 = owner[num * wcells + num3];
				if (num5 >= 0 && shift[num5].ok)
				{
					bool flag = true;
					for (int j = num; (j <= num2) & flag; j++)
					{
						for (int k = num3; (k <= num4) & flag; k++)
						{
							flag = owner[j * wcells + k] == num5;
						}
					}
					if (flag)
					{
						int num6 = Mod(i - shift[num5].x, ow);
						int num7 = Mod(y - shift[num5].y, oh);
						Buffer.BlockCopy(orig, (num7 * ow + num6) * 4, cur, (y * cw + i) * 4, 4);
					}
				}
			}
		});
	}

	private static bool Opaque(byte[] bgra)
	{
		for (int i = 3; i < bgra.Length; i += 4)
		{
			if (bgra[i] != byte.MaxValue)
			{
				return false;
			}
		}
		return true;
	}

	private static (byte[] Px, int W, int H) Level(List<(byte[] Px, int W, int H)> pyr, int level)
	{
		while (pyr.Count <= level)
		{
			var (src, num, num2) = pyr[pyr.Count - 1];
			if (num <= 1 && num2 <= 1)
			{
				return pyr[pyr.Count - 1];
			}
			pyr.Add(Downsample(src, num, num2));
		}
		return pyr[level];
	}

	private static (byte[], int, int) Downsample(byte[] src, int w, int h)
	{
		int nw = Math.Max(1, w / 2);
		int num = Math.Max(1, h / 2);
		byte[] o = new byte[nw * num * 4];
		Parallel.For(0, num, (int y) =>
		{
			int num2 = Math.Min(h - 1, y * 2);
			int num3 = Math.Min(h - 1, y * 2 + 1);
			for (int i = 0; i < nw; i++)
			{
				int num4 = Math.Min(w - 1, i * 2);
				int num5 = Math.Min(w - 1, i * 2 + 1);
				for (int j = 0; j < 4; j++)
				{
					o[(y * nw + i) * 4 + j] = (byte)((src[(num2 * w + num4) * 4 + j] + src[(num2 * w + num5) * 4 + j] + src[(num3 * w + num4) * 4 + j] + src[(num3 * w + num5) * 4 + j] + 2) / 4);
				}
			}
		});
		return (o, nw, num);
	}

	private static void Bilinear(byte[] px, int w, int h, double x, double y, byte[] dst, int di)
	{
		int num = (int)Math.Floor(x);
		int num2 = (int)Math.Floor(y);
		double num3 = x - (double)num;
		double num4 = y - (double)num2;
		int num5 = Mod(num, w);
		int num6 = Mod(num + 1, w);
		int num7 = Mod(num2, h);
		int num8 = Mod(num2 + 1, h);
		for (int i = 0; i < 4; i++)
		{
			double num9 = (double)(int)px[(num7 * w + num5) * 4 + i] * (1.0 - num3) + (double)(int)px[(num7 * w + num6) * 4 + i] * num3;
			double num10 = (double)(int)px[(num8 * w + num5) * 4 + i] * (1.0 - num3) + (double)(int)px[(num8 * w + num6) * 4 + i] * num3;
			dst[di + i] = (byte)Math.Clamp((int)Math.Round(num9 * (1.0 - num4) + num10 * num4), 0, 255);
		}
	}

	private static void FillEmpty(byte[] px, bool[] owned, int w, int h)
	{
		int num = (w + 4 - 1) / 4;
		int num2 = (h + 4 - 1) / 4;
		float[] array = new float[num * num2 * 4];
		float[] array2 = new float[num * num2];
		for (int i = 0; i < h; i++)
		{
			for (int j = 0; j < w; j++)
			{
				int num3 = i * w + j;
				if (owned[num3])
				{
					int num4 = i / 4 * num + j / 4;
					array2[num4]++;
					for (int k = 0; k < 4; k++)
					{
						array[num4 * 4 + k] += (int)px[num3 * 4 + k];
					}
				}
			}
		}
		List<(float[], float[], int, int)> list = new List<(float[], float[], int, int)> { (array, array2, num, num2) };
		Span<float> span = stackalloc float[4];
		while (true)
		{
			if (list[list.Count - 1].Item3 <= 1)
			{
				if (list[list.Count - 1].Item4 <= 1)
				{
					break;
				}
			}
			(float[], float[], int, int) tuple = list[list.Count - 1];
			float[] item = tuple.Item1;
			float[] item2 = tuple.Item2;
			int item3 = tuple.Item3;
			int item4 = tuple.Item4;
			int num5 = Math.Max(1, item3 / 2);
			int num6 = Math.Max(1, item4 / 2);
			float[] array3 = new float[num5 * num6 * 4];
			float[] array4 = new float[num5 * num6];
			for (int l = 0; l < num6; l++)
			{
				for (int m = 0; m < num5; m++)
				{
					float num7 = 0f;
					span.Clear();
					for (int n = 0; n < 2; n++)
					{
						for (int num8 = 0; num8 < 2; num8++)
						{
							int num9 = Math.Min(item3 - 1, m * 2 + num8);
							int num10 = Math.Min(item4 - 1, l * 2 + n) * item3 + num9;
							if (!(item2[num10] <= 0f))
							{
								num7 += item2[num10];
								for (int num11 = 0; num11 < 4; num11++)
								{
									span[num11] += item[num10 * 4 + num11];
								}
							}
						}
					}
					int num12 = l * num5 + m;
					if (num7 > 0f)
					{
						array4[num12] = num7;
						for (int num13 = 0; num13 < 4; num13++)
						{
							array3[num12 * 4 + num13] = span[num13];
						}
					}
				}
			}
			list.Add((array3, array4, num5, num6));
		}
		for (int num14 = list.Count - 2; num14 >= 0; num14--)
		{
			(float[], float[], int, int) tuple2 = list[num14];
			float[] item5 = tuple2.Item1;
			float[] item6 = tuple2.Item2;
			int item7 = tuple2.Item3;
			int item8 = tuple2.Item4;
			(float[], float[], int, int) tuple3 = list[num14 + 1];
			float[] item9 = tuple3.Item1;
			float[] item10 = tuple3.Item2;
			int item11 = tuple3.Item3;
			int item12 = tuple3.Item4;
			for (int num15 = 0; num15 < item8; num15++)
			{
				for (int num16 = 0; num16 < item7; num16++)
				{
					int num17 = num15 * item7 + num16;
					if (item6[num17] > 0f)
					{
						continue;
					}
					int num18 = Math.Min(item12 - 1, num15 / 2) * item11 + Math.Min(item11 - 1, num16 / 2);
					if (!(item10[num18] <= 0f))
					{
						for (int num19 = 0; num19 < 4; num19++)
						{
							item5[num17 * 4 + num19] = item9[num18 * 4 + num19] / item10[num18];
						}
						item6[num17] = 1f;
					}
				}
			}
		}
		(float[], float[], int, int) tuple4 = list[0];
		float[] item13 = tuple4.Item1;
		float[] item14 = tuple4.Item2;
		for (int num20 = 0; num20 < h; num20++)
		{
			for (int num21 = 0; num21 < w; num21++)
			{
				int num22 = num20 * w + num21;
				if (owned[num22])
				{
					continue;
				}
				int num23 = num20 / 4 * num + num21 / 4;
				if (!(item14[num23] <= 0f))
				{
					for (int num24 = 0; num24 < 4; num24++)
					{
						px[num22 * 4 + num24] = (byte)Math.Clamp((int)Math.Round(item13[num23 * 4 + num24] / item14[num23]), 0, 255);
					}
				}
			}
		}
	}

	private static void FixDetailScale(Unit unit)
	{
		double num = (double)unit.OutW / (double)unit.RefW;
		double num2 = (double)unit.OutH / (double)unit.RefH;
		if (num == 1.0 && num2 == 1.0)
		{
			return;
		}
		foreach (ShaderFX shader in unit.Shaders)
		{
			ShaderParametersBlock parametersList = shader.ParametersList;
			for (int i = 0; i < (parametersList?.Parameters?.Length).GetValueOrDefault(); i++)
			{
				if (!(parametersList.Hashes[i].ToString().ToLowerInvariant() != "detailsettings") && parametersList.Parameters[i].Data is SharpDX.Vector4 vector)
				{
					parametersList.Parameters[i].Data = new SharpDX.Vector4(vector.X, vector.Y, (float)((double)vector.Z * num), (float)((double)vector.W * num2));
				}
			}
		}
	}
}
