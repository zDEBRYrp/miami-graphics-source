using System;
using System.Collections.Generic;
using System.Linq;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using ImageMagick;
using SharpDX;

namespace MiamiGraphics.Core.Services.Clothing;

public static class ClothingCombo
{
	public sealed class Part
	{
		public byte[] Ydd { get; set; }

		public byte[] DiffuseYtd { get; set; }

		public string Label { get; set; }
	}

	public sealed class Result
	{
		public byte[] Ydd { get; set; }

		public byte[] DiffusePng { get; set; }

		public List<string> Warnings { get; } = new List<string>();

		public List<string> Notes { get; } = new List<string>();
	}

	private sealed class Cell
	{
		public int Part;

		public ShaderFX Shader;

		public byte[] Diffuse;

		public byte[] Normal;

		public byte[] Spec;

		public int Full;

		public int Tile;

		public int W;

		public int X0;

		public float Span = 1f;

		public float Scale = 1f;

		public ShaderFX Merged;
	}

	private sealed class UvPlan
	{
		public VertexComponentType Type;

		public Vector2[] Uv;

		public float[] U;

		public float Span;

		public float MinU;

		public float MaxU;

		public int Moved;
	}

	private const int TexCoord0 = 6;

	private const int Pad = 8;

	private const float UvEps = 0.002f;

	private const float MaxRepeatFull = 4f;

	private const float MaxRepeat = 16f;

	private const int MinTile = 16;

	private const int MaxAtlasW = 8192;

	public static Result Merge(IReadOnlyList<Part> parts, int maxHeight = 1024)
	{
		if (parts == null || parts.Count < 2)
		{
			throw new ArgumentException("нужно хотя бы две вещи", "parts");
		}
		Result result = new Result();
		List<YddFile> list = parts.Select((Part p) =>
		{
			YddFile yddFile = new YddFile();
			yddFile.Load(p.Ydd);
			return yddFile;
		}).ToList();
		List<Drawable> list2 = list.Select((YddFile y, int index2) => y.Drawables?.FirstOrDefault() ?? throw new InvalidOperationException("в модели «" + parts[index2].Label + "» нет drawable")).ToList();
		foreach (var (drawable, index) in list2.Select((Drawable d, int item9) => (d: d, i: item9)))
		{
			if ((drawable.DrawableModels?.High ?? Array.Empty<DrawableModel>()).Length == 0)
			{
				throw new InvalidOperationException("у «" + parts[index].Label + "» нет High-модели");
			}
			if ((drawable.Skeleton?.Bones?.Items?.Length).GetValueOrDefault() > 1)
			{
				throw new InvalidOperationException("У «" + parts[index].Label + "» свой скелет - её не сложить с другими вещами");
			}
		}
		List<(byte[], int, int)> list3 = parts.Select((Part p, int index2) => DecodeDiffuse(p.DiffuseYtd, parts[index2].Label)).ToList();
		int num = Math.Min(maxHeight, list3.Max(((byte[] Bgra, int W, int H) t) => t.H));
		List<Cell> cells = new List<Cell>();
		for (int num2 = 0; num2 < list2.Count; num2++)
		{
			List<ShaderFX> list4 = (from drawableGeometry in list2[num2].DrawableModels.High.SelectMany((DrawableModel m) => m.Geometries ?? Array.Empty<DrawableGeometry>())
				select drawableGeometry.Shader into s
				where s != null
				select s).Distinct().ToList();
			(byte[], int, int) tuple2 = list3[num2];
			int item = tuple2.Item2;
			int item2 = tuple2.Item3;
			int full = Math.Max(16, (int)Math.Round((double)item * (double)num / (double)item2));
			foreach (ShaderFX item9 in list4)
			{
				cells.Add(new Cell
				{
					Part = num2,
					Shader = item9,
					Full = full
				});
			}
		}
		Dictionary<VertexData, UvPlan> dictionary = new Dictionary<VertexData, UvPlan>();
		for (int i = 0; i < list2.Count; i++)
		{
			foreach (DrawableGeometry g in list2[i].DrawableModels.High.SelectMany((DrawableModel m) => m.Geometries ?? Array.Empty<DrawableGeometry>()))
			{
				if (g.VertexData == null || dictionary.ContainsKey(g.VertexData))
				{
					continue;
				}
				UvPlan uvPlan = (dictionary[g.VertexData] = PlanUv(g));
				UvPlan uvPlan3 = uvPlan;
				if (uvPlan3 != null)
				{
					Cell cell = cells.First((Cell c) => c.Part == i && c.Shader == g.Shader);
					cell.Span = Math.Max(cell.Span, uvPlan3.Span);
					if (!(uvPlan3.MaxU - (float)Math.Floor(uvPlan3.MinU) <= 1.002f))
					{
						result.Notes.Add((uvPlan3.Span <= 1.002f) ? $"{parts[i].Label}: развёртка u {uvPlan3.MinU:0.00}..{uvPlan3.MaxU:0.00} - острова сдвинуты на целое ({uvPlan3.Moved}), повтор текстуры сохранён" : $"{parts[i].Label}: развёртка u {uvPlan3.MinU:0.00}..{uvPlan3.MaxU:0.00} - остров переходит край текстуры, повтор запечён в клетку ({uvPlan3.Span:0.00})");
					}
				}
			}
		}
		foreach (Cell item10 in cells)
		{
			SizeCell(item10, parts[item10.Part].Label, result);
		}
		while (AtlasWidth() > 8192)
		{
			Cell cell2 = (from c in cells
				where c.Span > 1f && c.Tile > 16
				orderby c.W descending
				select c).FirstOrDefault() ?? throw new InvalidOperationException("слишком много частей для одной текстуры");
			cell2.Tile = Math.Max(16, cell2.Tile / 2);
			cell2.W = (int)Math.Ceiling(cell2.Span * (float)cell2.Tile);
		}
		foreach (Cell item11 in cells.Where((Cell c) => c.Tile < c.Full))
		{
			result.Warnings.Add($"{parts[item11.Part].Label}: повтор текстуры ({item11.Span:0.00}) - копии в клетке мельче в {(double)item11.Full / (double)item11.Tile:0.0} раза");
		}
		foreach (Cell item12 in cells)
		{
			(byte[], int, int) tuple3 = list3[item12.Part];
			byte[] item3 = tuple3.Item1;
			int item4 = tuple3.Item2;
			int item5 = tuple3.Item3;
			item12.Diffuse = Resize(item3, item4, item5, item12.Tile, num);
			item12.Normal = EmbeddedResized(item12.Shader, "bumpsampler", item12.Tile, num) ?? Fill(item12.Tile, num, 128, 128, byte.MaxValue, byte.MaxValue);
			item12.Spec = EmbeddedResized(item12.Shader, "specsampler", item12.Tile, num) ?? Fill(item12.Tile, num, 0, 0, 0, byte.MaxValue);
		}
		int num3 = 0;
		foreach (Cell item13 in cells)
		{
			item13.X0 = num3;
			num3 += item13.W + 16;
		}
		int num4 = (num3 + 3) / 4 * 4;
		byte[] array = new byte[num4 * num * 4];
		byte[] array2 = Fill(num4, num, 128, 128, byte.MaxValue, byte.MaxValue);
		byte[] array3 = Fill(num4, num, 0, 0, 0, byte.MaxValue);
		foreach (Cell item14 in cells)
		{
			Blit(item14.Diffuse, item14.Tile, num, array, num4, item14.X0, item14.W);
			Blit(item14.Normal, item14.Tile, num, array2, num4, item14.X0, item14.W);
			Blit(item14.Spec, item14.Tile, num, array3, num4, item14.X0, item14.W);
		}
		result.Notes.Add($"атлас {num4}x{num}, клеток {cells.Count}" + (cells.Any((Cell c) => c.Span > 1f) ? $", с повтором {Enumerable.Count(cells, (Cell c) => c.Span > 1f)}" : ""));
		Drawable drawable2 = list2[0];
		Texture texture = MakeTexture("miami_combo_normal", array2, num4, num, drawable2);
		Texture texture2 = MakeTexture("miami_combo_spec", array3, num4, num, drawable2);
		TextureDictionary textureDictionary = new TextureDictionary();
		textureDictionary.BuildFromTextureList(new List<Texture> { texture, texture2 });
		List<ShaderFX> list5 = new List<ShaderFX>();
		foreach (Cell item15 in cells)
		{
			item15.Merged = CloneShader(item15.Shader, texture, texture2);
			list5.Add(item15.Merged);
		}
		Dictionary<bool, (DrawableModel, List<DrawableGeometry>, List<ushort>)> dictionary2 = new Dictionary<bool, (DrawableModel, List<DrawableGeometry>, List<ushort>)>();
		HashSet<VertexData> hashSet = new HashSet<VertexData>();
		for (int i2 = 0; i2 < list2.Count; i2++)
		{
			DrawableModel[] high = list2[i2].DrawableModels.High;
			foreach (DrawableModel drawableModel in high)
			{
				bool key = drawableModel.HasSkin != 0;
				if (!dictionary2.TryGetValue(key, out var value))
				{
					value = (dictionary2[key] = (drawableModel, new List<DrawableGeometry>(), new List<ushort>()));
				}
				List<DrawableGeometry> item6 = value.Item2;
				List<ushort> item7 = value.Item3;
				DrawableGeometry[] array4 = drawableModel.Geometries ?? Array.Empty<DrawableGeometry>();
				foreach (DrawableGeometry g2 in array4)
				{
					Cell cell3 = cells.First((Cell c) => c.Part == i2 && c.Shader == g2.Shader);
					int num7 = cells.IndexOf(cell3);
					if (g2.VertexData != null && hashSet.Add(g2.VertexData))
					{
						string text = RemapUv(g2.VertexData, dictionary[g2.VertexData], cell3, num4);
						if (text != null)
						{
							result.Warnings.Add(parts[i2].Label + ": " + text);
						}
					}
					g2.Shader = cell3.Merged;
					g2.ShaderID = (ushort)num7;
					item6.Add(g2);
					item7.Add((ushort)num7);
				}
			}
		}
		List<DrawableModel> list6 = new List<DrawableModel>();
		bool[] array5 = new bool[2] { false, true };
		ushort geometriesCount;
		foreach (bool key2 in array5)
		{
			if (dictionary2.TryGetValue(key2, out var value2) && value2.Item2.Count != 0)
			{
				DrawableModel item8 = value2.Item1;
				item8.Geometries = value2.Item2.ToArray();
				ushort num8 = (item8.GeometriesCount3 = (ushort)value2.Item2.Count);
				geometriesCount = (item8.GeometriesCount2 = num8);
				item8.GeometriesCount1 = geometriesCount;
				item8.ShaderMapping = value2.Item3.ToArray();
				RebuildBounds(item8);
				list6.Add(item8);
			}
		}
		drawable2.DrawableModels.High = list6.ToArray();
		drawable2.DrawableModels.Med = null;
		drawable2.DrawableModels.Low = null;
		drawable2.DrawableModels.VLow = null;
		drawable2.LodDistHigh = Math.Max(drawable2.LodDistHigh, 9998f);
		float num11 = (drawable2.LodDistVlow = 0f);
		float lodDistMed = (drawable2.LodDistLow = num11);
		drawable2.LodDistMed = lodDistMed;
		drawable2.ShaderGroup.Shaders.data_items = list5.ToArray();
		ShaderGroup shaderGroup = drawable2.ShaderGroup;
		geometriesCount = (drawable2.ShaderGroup.ShadersCount2 = (ushort)list5.Count);
		shaderGroup.ShadersCount1 = geometriesCount;
		drawable2.ShaderGroup.TextureDictionary = textureDictionary;
		Vector3 vector = new Vector3(float.MaxValue);
		Vector3 vector2 = new Vector3(float.MinValue);
		foreach (Drawable item16 in list2)
		{
			vector = Vector3.Min(vector, item16.BoundingBoxMin);
			vector2 = Vector3.Max(vector2, item16.BoundingBoxMax);
		}
		drawable2.BoundingBoxMin = vector;
		drawable2.BoundingBoxMax = vector2;
		drawable2.BoundingCenter = (vector + vector2) * 0.5f;
		drawable2.BoundingSphereRadius = (vector2 - vector).Length() * 0.5f;
		drawable2.BuildAllModels();
		drawable2.BuildVertexDecls();
		drawable2.BuildRenderMasks();
		result.Ydd = list[0].Save();
		using (MagickImage magickImage = new MagickImage(array, new MagickReadSettings
		{
			Width = (uint)num4,
			Height = (uint)num,
			Format = MagickFormat.Bgra,
			Depth = 8u
		}))
		{
			result.DiffusePng = magickImage.ToByteArray(MagickFormat.Png32);
			return result;
		}
		int AtlasWidth()
		{
			return (cells.Sum((Cell c) => c.W + 16) + 3) / 4 * 4;
		}
	}

	internal static (byte[] Bgra, int W, int H) DecodeDiffuse(byte[] ytdBytes, string label)
	{
		YtdFile ytdFile = new YtdFile();
		ytdFile.Load(ytdBytes);
		Texture[] source = ytdFile.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
		Texture texture = source.FirstOrDefault((Texture t) => t != null && t.Name?.Contains("diff", StringComparison.OrdinalIgnoreCase) == true) ?? source.OrderByDescending((Texture t) => t.Width * t.Height).FirstOrDefault() ?? throw new InvalidOperationException("в цвете «" + label + "» нет текстур");
		return (Bgra: Pixels(texture), W: texture.Width, H: texture.Height);
	}

	private static byte[] EmbeddedResized(ShaderFX sh, string param, int w, int h)
	{
		ShaderParametersBlock parametersList = sh.ParametersList;
		for (int i = 0; i < (parametersList?.Count ?? 0); i++)
		{
			if (string.Equals(parametersList.Hashes[i].ToString(), param, StringComparison.OrdinalIgnoreCase))
			{
				if (!(parametersList.Parameters[i].Data is Texture { Width: not 0 } texture))
				{
					return null;
				}
				try
				{
					return Resize(Pixels(texture), texture.Width, texture.Height, w, h);
				}
				catch
				{
					return null;
				}
			}
		}
		return null;
	}

	internal static byte[] Pixels(Texture tex)
	{
		int width = tex.Width;
		int height = tex.Height;
		try
		{
			byte[] pixels = DDSIO.GetPixels(tex, 0);
			long num = (long)width * (long)height * 4;
			if (pixels != null && pixels.Length >= num)
			{
				return (pixels.Length == num) ? pixels : pixels[..(int)num];
			}
		}
		catch
		{
		}
		using MagickImage magickImage = new MagickImage(DDSIO.GetDDSFile(tex) ?? throw new InvalidOperationException($"не прочитать текстуру {tex.Name} ({tex.Format})"));
		magickImage.Format = MagickFormat.Bgra;
		if (magickImage.Width != width || magickImage.Height != height)
		{
			magickImage.Resize(new MagickGeometry((uint)width, (uint)height)
			{
				IgnoreAspectRatio = true
			});
		}
		magickImage.Depth = 8u;
		return magickImage.ToByteArray(MagickFormat.Bgra);
	}

	internal static byte[] Resize(byte[] bgra, int w, int h, int nw, int nh)
	{
		if (w == nw && h == nh)
		{
			return bgra;
		}
		using MagickImage magickImage = new MagickImage(bgra, new MagickReadSettings
		{
			Width = (uint)w,
			Height = (uint)h,
			Format = MagickFormat.Bgra,
			Depth = 8u
		});
		magickImage.Resize(new MagickGeometry((uint)nw, (uint)nh)
		{
			IgnoreAspectRatio = true
		});
		magickImage.Depth = 8u;
		return magickImage.ToByteArray(MagickFormat.Bgra);
	}

	private static byte[] Fill(int w, int h, byte r, byte g, byte b, byte a)
	{
		byte[] array = new byte[w * h * 4];
		for (int i = 0; i < array.Length; i += 4)
		{
			array[i] = b;
			array[i + 1] = g;
			array[i + 2] = r;
			array[i + 3] = a;
		}
		return array;
	}

	private static void Blit(byte[] src, int tile, int h, byte[] dst, int dw, int x0, int cellW)
	{
		for (int i = 0; i < h; i++)
		{
			for (int j = 0; j < cellW + 16; j++)
			{
				int num = ((j - 8) % tile + tile) % tile;
				Buffer.BlockCopy(src, (i * tile + num) * 4, dst, (i * dw + x0 + j) * 4, 4);
			}
		}
	}

	internal static Texture MakeTexture(string name, byte[] bgra, int w, int h, Drawable donor)
	{
		Texture texture = donor.ShaderGroup?.TextureDictionary?.Textures?.data_items?.FirstOrDefault();
		return new Texture
		{
			Name = name,
			NameHash = JenkHash.GenHash(name.ToLowerInvariant()),
			Width = (ushort)w,
			Height = (ushort)h,
			Depth = 1,
			Levels = 1,
			Format = TextureFormat.D3DFMT_A8R8G8B8,
			Stride = (ushort)(w * 4),
			Data = new TextureData
			{
				FullData = bgra
			},
			VFT = (uint)(((int?)texture?.VFT) ?? (-1811184064)),
			Unknown_4h = (texture?.Unknown_4h ?? 32760),
			Unknown_30h = (texture?.Unknown_30h ?? 1),
			Unknown_32h = (texture?.Unknown_32h ?? 128),
			Usage = (texture?.Usage ?? TextureUsage.UNKNOWN),
			UsageData = (texture?.UsageData ?? 538269056)
		};
	}

	private static ShaderFX CloneShader(ShaderFX donor, Texture normal, Texture spec)
	{
		ShaderParametersBlock parametersList = donor.ParametersList;
		ShaderFX shaderFX = new ShaderFX
		{
			Name = donor.Name,
			FileName = donor.FileName,
			RenderBucket = donor.RenderBucket,
			RenderBucketMask = donor.RenderBucketMask,
			Unknown_Ch = donor.Unknown_Ch,
			Unknown_12h = donor.Unknown_12h,
			Unknown_1Ch = donor.Unknown_1Ch,
			Unknown_24h = donor.Unknown_24h,
			Unknown_26h = donor.Unknown_26h,
			Unknown_28h = donor.Unknown_28h,
			ParameterSize = donor.ParameterSize,
			ParameterDataSize = donor.ParameterDataSize,
			ParameterCount = donor.ParameterCount,
			TextureParametersCount = donor.TextureParametersCount,
			ParametersList = new ShaderParametersBlock()
		};
		ShaderParameter[] array = new ShaderParameter[parametersList.Parameters.Length];
		for (int i = 0; i < array.Length; i++)
		{
			ShaderParameter shaderParameter = parametersList.Parameters[i];
			object data = shaderParameter.Data;
			string a = parametersList.Hashes[i].ToString();
			if (shaderParameter.Data is TextureBase)
			{
				if (string.Equals(a, "bumpsampler", StringComparison.OrdinalIgnoreCase))
				{
					data = normal;
				}
				else if (string.Equals(a, "specsampler", StringComparison.OrdinalIgnoreCase))
				{
					data = spec;
				}
				else if (shaderParameter.Data is Texture texture)
				{
					data = new TextureBase
					{
						Name = texture.Name,
						NameHash = texture.NameHash
					};
				}
			}
			array[i] = new ShaderParameter
			{
				DataType = shaderParameter.DataType,
				Unknown_1h = shaderParameter.Unknown_1h,
				Data = data
			};
		}
		shaderFX.ParametersList.Hashes = (MetaName[])parametersList.Hashes.Clone();
		shaderFX.ParametersList.Parameters = array;
		shaderFX.ParametersList.Count = parametersList.Count;
		return shaderFX;
	}

	private static UvPlan PlanUv(DrawableGeometry g)
	{
		VertexData vertexData = g.VertexData;
		if (((vertexData.Info.Flags >> 6) & 1) == 0)
		{
			return null;
		}
		VertexComponentType componentType = vertexData.Info.GetComponentType(6);
		int vertexCount = vertexData.VertexCount;
		Vector2[] array = new Vector2[vertexCount];
		for (int i = 0; i < vertexCount; i++)
		{
			array[i] = ((componentType == VertexComponentType.Half2) ? ToVec(vertexData.GetHalf2(i, 6)) : vertexData.GetVector2(i, 6));
		}
		(float[] U, float Span, int Moved) tuple = ShiftIslands(array.Select((Vector2 p) => p.X).ToArray(), g.IndexBuffer?.Indices);
		float[] item = tuple.U;
		float item2 = tuple.Span;
		int item3 = tuple.Moved;
		List<float> source = (from p in array
			where float.IsFinite(p.X)
			select p.X).DefaultIfEmpty(0f).ToList();
		return new UvPlan
		{
			Type = componentType,
			Uv = array,
			U = item,
			Span = item2,
			Moved = item3,
			MinU = source.Min(),
			MaxU = source.Max()
		};
	}

	internal static (float[] U, float Span, int Moved) ShiftIslands(float[] u, ushort[] indices)
	{
		int num = u.Length;
		int[] root = new int[num];
		for (int i = 0; i < num; i++)
		{
			root[i] = i;
		}
		if (indices == null)
		{
			for (int j = 1; j < num; j++)
			{
				Union(0, j);
			}
		}
		else
		{
			for (int k = 0; k + 2 < indices.Length; k += 3)
			{
				int num2 = indices[k];
				int num3 = indices[k + 1];
				int num4 = indices[k + 2];
				if (num2 < num && num3 < num && num4 < num)
				{
					Union(num2, num3);
					Union(num2, num4);
				}
			}
		}
		float[] array = new float[num];
		Array.Fill(array, float.PositiveInfinity);
		for (int l = 0; l < num; l++)
		{
			if (float.IsFinite(u[l]) && u[l] < array[Find(l)])
			{
				array[Find(l)] = u[l];
			}
		}
		float[] array2 = new float[num];
		HashSet<int> hashSet = new HashSet<int>();
		float num5 = 0f;
		for (int m = 0; m < num; m++)
		{
			int num6 = Find(m);
			float num7 = (float.IsFinite(array[num6]) ? MathF.Floor(array[num6] + 0.002f) : 0f);
			array2[m] = (float.IsFinite(u[m]) ? (u[m] - num7) : 0f);
			if (num7 != 0f)
			{
				hashSet.Add(num6);
			}
			num5 = Math.Max(num5, array2[m]);
		}
		return (U: array2, Span: num5, Moved: hashSet.Count);
		int Find(int a)
		{
			while (root[a] != a)
			{
				root[a] = root[root[a]];
				a = root[a];
			}
			return a;
		}
		void Union(int a, int b)
		{
			a = Find(a);
			b = Find(b);
			if (a != b)
			{
				root[b] = a;
			}
		}
	}

	private static void SizeCell(Cell c, string label, Result res)
	{
		c.Tile = (c.W = c.Full);
		if (c.Span <= 1.002f)
		{
			c.Span = 1f;
			return;
		}
		if (c.Span > 16f)
		{
			res.Warnings.Add($"{label}: развёртка шире текстуры ({c.Span:0.00}) - в клетку {16f:0} повторов, остальное сжато");
			c.Scale = 16f / c.Span;
			c.Span = 16f;
		}
		if (c.Span > 4f)
		{
			c.Tile = Math.Max(16, (int)((float)c.Full * 4f / c.Span));
		}
		c.W = (int)Math.Ceiling(c.Span * (float)c.Tile);
	}

	private static string RemapUv(VertexData vd, UvPlan plan, Cell cell, int atlasW)
	{
		if (plan == null)
		{
			return "нет UV";
		}
		for (int i = 0; i < plan.Uv.Length; i++)
		{
			float num = plan.U[i] * cell.Scale;
			Vector2 val = new Vector2(((float)(cell.X0 + 8) + num * (float)cell.Tile) / (float)atlasW, plan.Uv[i].Y);
			if (plan.Type == VertexComponentType.Half2)
			{
				vd.SetHalf2(i, 6, new Half2(val.X, val.Y));
			}
			else
			{
				vd.SetVector2(i, 6, val);
			}
		}
		return null;
	}

	private static Vector2 ToVec(Half2 h)
	{
		return new Vector2(h.X, h.Y);
	}

	private static void RebuildBounds(DrawableModel model)
	{
		List<AABB_s> list = new List<AABB_s>();
		DrawableGeometry[] geometries = model.Geometries;
		for (int i = 0; i < geometries.Length; i++)
		{
			VertexData vertexData = geometries[i].VertexData;
			Vector3 vector = new Vector3(float.MaxValue);
			Vector3 vector2 = new Vector3(float.MinValue);
			for (int j = 0; j < vertexData.VertexCount; j++)
			{
				Vector3 vector3 = vertexData.GetVector3(j, 0);
				vector = Vector3.Min(vector, vector3);
				vector2 = Vector3.Max(vector2, vector3);
			}
			list.Add(new AABB_s
			{
				Min = new Vector4(vector, vector.X),
				Max = new Vector4(vector2, vector2.X)
			});
		}
		if (list.Count == 1)
		{
			model.BoundsData = list.ToArray();
			return;
		}
		AABB_s item = new AABB_s
		{
			Min = new Vector4(float.MaxValue),
			Max = new Vector4(float.MinValue)
		};
		foreach (AABB_s item2 in list)
		{
			item.Min = Vector4.Min(item.Min, item2.Min);
			item.Max = Vector4.Max(item.Max, item2.Max);
		}
		List<AABB_s> list2 = new List<AABB_s> { item };
		list2.AddRange(list);
		model.BoundsData = list2.ToArray();
	}
}
