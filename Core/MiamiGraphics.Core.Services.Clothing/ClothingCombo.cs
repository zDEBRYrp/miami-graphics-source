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
	}

	private sealed class Cell
	{
		public int Part;

		public ShaderFX Shader;

		public byte[] Diffuse;

		public byte[] Normal;

		public byte[] Spec;

		public int W;

		public int X0;

		public ShaderFX Merged;
	}

	private const int TexCoord0 = 6;

	private const int Pad = 8;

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
		foreach (var (drawable, index) in list2.Select((Drawable d, int item7) => (d: d, i: item7)))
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
		List<Cell> list4 = new List<Cell>();
		for (int num2 = 0; num2 < list2.Count; num2++)
		{
			List<ShaderFX> list5 = (from drawableGeometry in list2[num2].DrawableModels.High.SelectMany((DrawableModel m) => m.Geometries ?? Array.Empty<DrawableGeometry>())
				select drawableGeometry.Shader into s
				where s != null
				select s).Distinct().ToList();
			(byte[], int, int) tuple2 = list3[num2];
			byte[] item = tuple2.Item1;
			int item2 = tuple2.Item2;
			int item3 = tuple2.Item3;
			int num3 = Math.Max(16, (int)Math.Round((double)item2 * (double)num / (double)item3));
			foreach (ShaderFX item7 in list5)
			{
				Cell cell = new Cell
				{
					Part = num2,
					Shader = item7,
					W = num3
				};
				cell.Diffuse = Resize(item, item2, item3, num3, num);
				cell.Normal = EmbeddedResized(item7, "bumpsampler", num3, num) ?? Fill(num3, num, 128, 128, byte.MaxValue, byte.MaxValue);
				cell.Spec = EmbeddedResized(item7, "specsampler", num3, num) ?? Fill(num3, num, 0, 0, 0, byte.MaxValue);
				list4.Add(cell);
			}
		}
		int num4 = 0;
		foreach (Cell item8 in list4)
		{
			item8.X0 = num4;
			num4 += item8.W + 16;
		}
		int num5 = (num4 + 3) / 4 * 4;
		if (num5 > 8192)
		{
			throw new InvalidOperationException("слишком много частей для одной текстуры");
		}
		byte[] array = new byte[num5 * num * 4];
		byte[] array2 = Fill(num5, num, 128, 128, byte.MaxValue, byte.MaxValue);
		byte[] array3 = Fill(num5, num, 0, 0, 0, byte.MaxValue);
		foreach (Cell item9 in list4)
		{
			Blit(item9.Diffuse, item9.W, num, array, num5, item9.X0);
			Blit(item9.Normal, item9.W, num, array2, num5, item9.X0);
			Blit(item9.Spec, item9.W, num, array3, num5, item9.X0);
		}
		Drawable drawable2 = list2[0];
		Texture texture = MakeTexture("miami_combo_normal", array2, num5, num, drawable2);
		Texture texture2 = MakeTexture("miami_combo_spec", array3, num5, num, drawable2);
		TextureDictionary textureDictionary = new TextureDictionary();
		textureDictionary.BuildFromTextureList(new List<Texture> { texture, texture2 });
		List<ShaderFX> list6 = new List<ShaderFX>();
		foreach (Cell item10 in list4)
		{
			item10.Merged = CloneShader(item10.Shader, texture, texture2);
			list6.Add(item10.Merged);
		}
		Dictionary<bool, (DrawableModel, List<DrawableGeometry>, List<ushort>)> dictionary = new Dictionary<bool, (DrawableModel, List<DrawableGeometry>, List<ushort>)>();
		HashSet<VertexData> hashSet = new HashSet<VertexData>();
		for (int i = 0; i < list2.Count; i++)
		{
			DrawableModel[] high = list2[i].DrawableModels.High;
			foreach (DrawableModel drawableModel in high)
			{
				bool key = drawableModel.HasSkin != 0;
				if (!dictionary.TryGetValue(key, out var value))
				{
					value = (dictionary[key] = (drawableModel, new List<DrawableGeometry>(), new List<ushort>()));
				}
				List<DrawableGeometry> item4 = value.Item2;
				List<ushort> item5 = value.Item3;
				DrawableGeometry[] array4 = drawableModel.Geometries ?? Array.Empty<DrawableGeometry>();
				foreach (DrawableGeometry g in array4)
				{
					Cell cell2 = list4.First((Cell c) => c.Part == i && c.Shader == g.Shader);
					int num8 = list4.IndexOf(cell2);
					if (g.VertexData != null && hashSet.Add(g.VertexData))
					{
						string text = RemapUv(g.VertexData, cell2.X0 + 8, cell2.W, num5);
						if (text != null)
						{
							result.Warnings.Add(parts[i].Label + ": " + text);
						}
					}
					g.Shader = cell2.Merged;
					g.ShaderID = (ushort)num8;
					item4.Add(g);
					item5.Add((ushort)num8);
				}
			}
		}
		List<DrawableModel> list7 = new List<DrawableModel>();
		bool[] array5 = new bool[2] { false, true };
		ushort geometriesCount;
		foreach (bool key2 in array5)
		{
			if (dictionary.TryGetValue(key2, out var value2) && value2.Item2.Count != 0)
			{
				DrawableModel item6 = value2.Item1;
				item6.Geometries = value2.Item2.ToArray();
				ushort num9 = (item6.GeometriesCount3 = (ushort)value2.Item2.Count);
				geometriesCount = (item6.GeometriesCount2 = num9);
				item6.GeometriesCount1 = geometriesCount;
				item6.ShaderMapping = value2.Item3.ToArray();
				RebuildBounds(item6);
				list7.Add(item6);
			}
		}
		drawable2.DrawableModels.High = list7.ToArray();
		drawable2.DrawableModels.Med = null;
		drawable2.DrawableModels.Low = null;
		drawable2.DrawableModels.VLow = null;
		drawable2.LodDistHigh = Math.Max(drawable2.LodDistHigh, 9998f);
		float num12 = (drawable2.LodDistVlow = 0f);
		float lodDistMed = (drawable2.LodDistLow = num12);
		drawable2.LodDistMed = lodDistMed;
		drawable2.ShaderGroup.Shaders.data_items = list6.ToArray();
		ShaderGroup shaderGroup = drawable2.ShaderGroup;
		geometriesCount = (drawable2.ShaderGroup.ShadersCount2 = (ushort)list6.Count);
		shaderGroup.ShadersCount1 = geometriesCount;
		drawable2.ShaderGroup.TextureDictionary = textureDictionary;
		Vector3 vector = new Vector3(float.MaxValue);
		Vector3 vector2 = new Vector3(float.MinValue);
		foreach (Drawable item11 in list2)
		{
			vector = Vector3.Min(vector, item11.BoundingBoxMin);
			vector2 = Vector3.Max(vector2, item11.BoundingBoxMax);
		}
		drawable2.BoundingBoxMin = vector;
		drawable2.BoundingBoxMax = vector2;
		drawable2.BoundingCenter = (vector + vector2) * 0.5f;
		drawable2.BoundingSphereRadius = (vector2 - vector).Length() * 0.5f;
		drawable2.BuildAllModels();
		drawable2.BuildVertexDecls();
		drawable2.BuildRenderMasks();
		result.Ydd = list[0].Save();
		using MagickImage magickImage = new MagickImage(array, new MagickReadSettings
		{
			Width = (uint)num5,
			Height = (uint)num,
			Format = MagickFormat.Bgra,
			Depth = 8u
		});
		result.DiffusePng = magickImage.ToByteArray(MagickFormat.Png32);
		return result;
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

	private static void Blit(byte[] src, int w, int h, byte[] dst, int dw, int x0)
	{
		for (int i = 0; i < h; i++)
		{
			for (int j = 0; j < w + 16; j++)
			{
				int num = Math.Clamp(j - 8, 0, w - 1);
				Buffer.BlockCopy(src, (i * w + num) * 4, dst, (i * dw + x0 + j) * 4, 4);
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

	private static string RemapUv(VertexData vd, int cellX, int cellW, int atlasW)
	{
		VertexComponentType componentType = vd.Info.GetComponentType(6);
		if (((vd.Info.Flags >> 6) & 1) == 0)
		{
			return "нет UV";
		}
		int vertexCount = vd.VertexCount;
		Vector2[] array = new Vector2[vertexCount];
		for (int i = 0; i < vertexCount; i++)
		{
			array[i] = ((componentType == VertexComponentType.Half2) ? ToVec(vd.GetHalf2(i, 6)) : vd.GetVector2(i, 6));
		}
		float num = array.Min((Vector2 p) => p.X);
		float num2 = array.Max((Vector2 p) => p.X);
		float num3 = (float)Math.Floor(num);
		float num4 = num2 - num3;
		string result = null;
		float num5 = 1f;
		if (num4 > 1.001f)
		{
			num5 = 1f / num4;
			result = $"развёртка шире текстуры ({num4:0.00}), сжата";
		}
		for (int num6 = 0; num6 < vertexCount; num6++)
		{
			float num7 = (array[num6].X - num3) * num5;
			Vector2 val = new Vector2(((float)cellX + num7 * (float)cellW) / (float)atlasW, array[num6].Y);
			if (componentType == VertexComponentType.Half2)
			{
				vd.SetHalf2(num6, 6, new Half2(val.X, val.Y));
			}
			else
			{
				vd.SetVector2(num6, 6, val);
			}
		}
		return result;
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
