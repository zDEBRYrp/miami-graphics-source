using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Billboards;

namespace MiamiGraphics.Core.Services.CoreRedux;

internal static class BbFarContent
{
	public static List<string> Diff(byte[] mg, byte[] core, string name)
	{
		List<string> list = new List<string>();
		try
		{
			List<Drawable> list2 = Drawables(mg, name);
			List<Drawable> list3 = Drawables(core, name);
			if (list2.Count != list3.Count)
			{
				list.Add($"моделей {list2.Count}/{list3.Count}");
				return list;
			}
			for (int i = 0; i < list2.Count; i++)
			{
				Drawable(list2[i], list3[i], $"[{i}]", list);
			}
			Textures(mg, core, name, list);
		}
		catch (Exception ex)
		{
			list.Add("разбор: " + ex.GetType().Name + ": " + ex.Message);
		}
		return list;
	}

	private static List<Drawable> Drawables(byte[] bytes, string name)
	{
		if (name.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase))
		{
			YddFile yddFile = new YddFile();
			yddFile.Load(bytes);
			return (yddFile.Drawables ?? Array.Empty<Drawable>()).ToList();
		}
		YdrFile ydrFile = new YdrFile();
		ydrFile.Load(bytes);
		if (ydrFile.Drawable != null)
		{
			return new List<Drawable> { ydrFile.Drawable };
		}
		return new List<Drawable>();
	}

	private static void Drawable(Drawable a, Drawable b, string at, List<string> diffs)
	{
		if (a.BoundingCenter != b.BoundingCenter || a.BoundingSphereRadius != b.BoundingSphereRadius || a.BoundingBoxMin != b.BoundingBoxMin || a.BoundingBoxMax != b.BoundingBoxMax)
		{
			diffs.Add(at + " рамка");
		}
		List<DrawableModel> list = (a.AllModels ?? Array.Empty<DrawableModel>()).Where((DrawableModel m) => m != null).ToList();
		List<DrawableModel> list2 = (b.AllModels ?? Array.Empty<DrawableModel>()).Where((DrawableModel m) => m != null).ToList();
		if (list.Count != list2.Count)
		{
			diffs.Add($"{at} уровней модели {list.Count}/{list2.Count}");
			return;
		}
		for (int num = 0; num < list.Count; num++)
		{
			List<DrawableGeometry> list3 = (list[num].Geometries ?? Array.Empty<DrawableGeometry>()).ToList();
			List<DrawableGeometry> list4 = (list2[num].Geometries ?? Array.Empty<DrawableGeometry>()).ToList();
			if (list3.Count != list4.Count)
			{
				diffs.Add($"{at}.{num} геометрий {list3.Count}/{list4.Count}");
				continue;
			}
			for (int num2 = 0; num2 < list3.Count; num2++)
			{
				DrawableGeometry drawableGeometry = list3[num2];
				DrawableGeometry drawableGeometry2 = list4[num2];
				string text = $"{at}.{num}.{num2}";
				if (drawableGeometry.ShaderID != drawableGeometry2.ShaderID)
				{
					diffs.Add(text + " шейдер");
				}
				if (!Same(drawableGeometry.VertexData?.VertexBytes, drawableGeometry2.VertexData?.VertexBytes))
				{
					diffs.Add(text + " вершины");
				}
				if (drawableGeometry.VertexData?.VertexStride != drawableGeometry2.VertexData?.VertexStride || drawableGeometry.VertexData?.VertexCount != drawableGeometry2.VertexData?.VertexCount)
				{
					diffs.Add(text + " раскладка");
				}
				ushort[] array = drawableGeometry.IndexBuffer?.Indices;
				ushort[] array2 = drawableGeometry2.IndexBuffer?.Indices;
				if ((array != null || array2 != null) && (array == null || array2 == null || !array.AsSpan().SequenceEqual(array2)))
				{
					diffs.Add(text + " индексы");
				}
			}
		}
		ShaderFX[] array3 = a.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		ShaderFX[] array4 = b.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		if (array3.Length != array4.Length)
		{
			diffs.Add($"{at} шейдеров {array3.Length}/{array4.Length}");
			return;
		}
		for (int num3 = 0; num3 < array3.Length; num3++)
		{
			if (array3[num3].Name.Hash != array4[num3].Name.Hash || array3[num3].FileName.Hash != array4[num3].FileName.Hash || array3[num3].RenderBucket != array4[num3].RenderBucket)
			{
				diffs.Add($"{at} шейдер {num3}");
			}
			else if (Params(array3[num3]) != Params(array4[num3]))
			{
				diffs.Add($"{at} шейдер {num3}: параметры");
			}
		}
	}

	private static string Params(ShaderFX s)
	{
		ShaderParametersBlock parametersList = s.ParametersList;
		if (parametersList?.Parameters == null || parametersList.Hashes == null)
		{
			return "";
		}
		List<string> list = new List<string>();
		for (int i = 0; i < parametersList.Parameters.Length; i++)
		{
			object obj = parametersList.Parameters[i]?.Data;
			string text;
			if (obj is TextureBase textureBase)
			{
				text = "tex:" + textureBase.Name?.ToLowerInvariant();
			}
			else
			{
				text = ((obj != null) ? obj.ToString() : "null");
			}
			string text2 = text;
			string text3;
			if (i >= parametersList.Hashes.Length)
			{
				text3 = "?";
			}
			else
			{
				uint num = (uint)parametersList.Hashes[i];
				text3 = num.ToString("X8");
			}
			list.Add(text3 + "=" + text2);
		}
		return string.Join(";", list);
	}

	private static void Textures(byte[] mg, byte[] core, string name, List<string> diffs)
	{
		ResourceEditor resourceEditor = ResourceEditor.Open(mg, name);
		ResourceEditor resourceEditor2 = ResourceEditor.Open(core, name);
		IReadOnlyList<ResTexture> textures = resourceEditor.Textures;
		IReadOnlyList<ResTexture> textures2 = resourceEditor2.Textures;
		if (textures.Count != textures2.Count)
		{
			diffs.Add($"текстур {textures.Count}/{textures2.Count}");
			return;
		}
		Dictionary<string, ResTexture> dictionary = textures2.GroupBy((ResTexture t) => t.Name, StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, ResTexture> g) => g.Key, (IGrouping<string, ResTexture> g) => g.First(), StringComparer.OrdinalIgnoreCase);
		for (int num = 0; num < textures.Count; num++)
		{
			ResTexture resTexture = textures[num];
			if (!dictionary.TryGetValue(resTexture.Name, out var value))
			{
				diffs.Add("текстура " + resTexture.Name + ": нет у ядра");
				continue;
			}
			if (resTexture.RawFormat != value.RawFormat || resTexture.Width != value.Width || resTexture.Height != value.Height || resTexture.Levels != value.Levels)
			{
				diffs.Add($"текстура {resTexture.Name}: шапка {value.Name} {resTexture.RawFormat:X8}/{value.RawFormat:X8} {resTexture.Width}x{resTexture.Height}/{value.Width}x{value.Height} L{resTexture.Levels}/{value.Levels}");
				continue;
			}
			byte[] array = resourceEditor.ReadPayload(resTexture);
			byte[] array2 = resourceEditor2.ReadPayload(value);
			for (int num2 = 0; num2 < resTexture.Levels && num2 < resTexture.LevelOffsets.Length && num2 < value.LevelOffsets.Length && Math.Min(Math.Max(1, resTexture.Width >> num2), Math.Max(1, resTexture.Height >> num2)) >= 4; num2++)
			{
				int num3 = resTexture.LevelOffsets[num2];
				int num4 = value.LevelOffsets[num2];
				int num5 = resTexture.LevelBytes[num2];
				int num6 = value.LevelBytes[num2];
				if (num5 != num6 || num3 < 0 || num4 < 0 || num3 + num5 > array.Length || num4 + num6 > array2.Length || !array.AsSpan(num3, num5).SequenceEqual(array2.AsSpan(num4, num6)))
				{
					diffs.Add($"текстура {resTexture.Name}: пиксели уровня {num2}");
					break;
				}
			}
		}
	}

	private static bool Same(byte[]? a, byte[]? b)
	{
		if (a != null)
		{
			if (b != null)
			{
				return SHA256.HashData(a).AsSpan().SequenceEqual(SHA256.HashData(b));
			}
			return false;
		}
		return b == null;
	}
}
