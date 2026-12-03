using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Xml;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Arena;
using SharpDX;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingBoards
{
	public sealed record Board(string Loc, string Tex, string Arch, float Push);

	public static readonly IReadOnlyList<Board> All = new Board[1]
	{
		new Board("banners", "bt1_02_swallowad", "bt1_02_mallblock", 0.12f)
	};

	internal const float StickerGap = 0.006f;

	private static bool Edited(ArenaRecipe r, Board board)
	{
		if (!r.Hidden.Contains(board.Arch, StringComparer.OrdinalIgnoreCase))
		{
			return r.Textures.Keys.Any((string k) =>
			{
				var (text, text2) = ArenaBuilder.SplitKey(k);
				return text.Equals(board.Tex, StringComparison.OrdinalIgnoreCase) && (text2?.Equals(board.Arch, StringComparison.OrdinalIgnoreCase) ?? true);
			});
		}
		return false;
	}

	public static int Apply(MappingLocation loc, ArenaRecipe r, ArenaBase b, string outDir, ArenaBuilder.Report rep)
	{
		int num = 0;
		foreach (Board item in All.Where((Board x) => x.Loc == loc.R2Id))
		{
			if (!Edited(r, item))
			{
				continue;
			}
			string text = item.Arch + ".ydr";
			string path = Path.Combine(outDir, text);
			byte[] array = (File.Exists(path) ? File.ReadAllBytes(path) : b.Read(text));
			if (array == null)
			{
				rep.Warnings.Add("щит " + item.Tex + ": нет " + text);
				continue;
			}
			try
			{
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(array);
				if (ydrFile.Drawable == null)
				{
					continue;
				}
				int num2 = Push(ydrFile.Drawable, item.Tex, item.Push);
				if (num2 == 0)
				{
					rep.Warnings.Add("щит " + item.Tex + ": геометрия не нашлась");
					continue;
				}
				byte[] array2 = ydrFile.Save();
				if (PosterOpaque(ydrFile.Drawable, item.Tex, outDir, item.Arch))
				{
					try
					{
						array2 = OpaquePoster(array2, item.Tex);
					}
					catch (Exception ex)
					{
						rep.Warnings.Add("щит " + item.Tex + ": постер остался декалью - " + ex.Message);
					}
				}
				File.WriteAllBytes(path, array2);
				if (!rep.Files.Contains(text, StringComparer.OrdinalIgnoreCase))
				{
					rep.Files.Add(text);
				}
				num += num2;
			}
			catch (Exception ex2)
			{
				rep.Warnings.Add("щит " + item.Tex + ": " + ex2.Message);
			}
		}
		return num;
	}

	private static bool PosterOpaque(DrawableBase d, string tex, string outDir, string arch)
	{
		Texture texture = In(d.ShaderGroup?.TextureDictionary, tex);
		if (texture == null)
		{
			string path = Path.Combine(outDir, arch + "+hidr.ytd");
			if (File.Exists(path))
			{
				YtdFile ytdFile = new YtdFile();
				ytdFile.Load(File.ReadAllBytes(path));
				texture = In(ytdFile.TextureDict, tex);
			}
		}
		if (texture == null)
		{
			return false;
		}
		byte[] array = ArenaBuilder.Pixels(texture);
		for (int i = 3; i < array.Length; i += 4)
		{
			if (array[i] < 250)
			{
				return false;
			}
		}
		return array.Length != 0;
		static Texture? In(TextureDictionary? td, string tn)
		{
			return td?.Textures?.data_items?.FirstOrDefault((Texture t) => string.Equals(t?.Name, tn, StringComparison.OrdinalIgnoreCase));
		}
	}

	internal static byte[] OpaquePoster(byte[] ydr, string tex)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_board_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			YdrFile ydrFile = new YdrFile();
			ydrFile.Load(ydr);
			XmlDocument doc = new XmlDocument();
			doc.LoadXml(YdrXml.GetXml(ydrFile, text));
			int num = 0;
			foreach (XmlElement item in doc.DocumentElement.SelectNodes("ShaderGroup/Shaders/Item").OfType<XmlElement>())
			{
				XmlElement prms = item.SelectSingleNode("Parameters") as XmlElement;
				XmlElement xmlElement = prms?.SelectSingleNode("Item[@name='DiffuseSampler']") as XmlElement;
				if (prms != null && xmlElement != null && string.Equals(xmlElement.SelectSingleNode("Name")?.InnerText?.Trim(), tex, StringComparison.OrdinalIgnoreCase) && !((item.SelectSingleNode("RenderBucket") as XmlElement)?.GetAttribute("value") != "2"))
				{
					((XmlElement)item.SelectSingleNode("Name")).InnerText = "default";
					((XmlElement)item.SelectSingleNode("FileName")).InnerText = "default.sps";
					((XmlElement)item.SelectSingleNode("RenderBucket")).SetAttribute("value", "0");
					XmlElement newChild = (XmlElement)xmlElement.CloneNode(deep: true);
					prms.RemoveAll();
					prms.AppendChild(newChild);
					Vec("HardAlphaBlend", "1", "0", "0", "0");
					Vec("globalAnimUV0", "1", "0", "0", "0");
					Vec("globalAnimUV1", "0", "1", "0", "0");
					Vec("matMaterialColorScale", "1", "0", "0", "1");
					Vec("useTessellation", "0", "0", "0", "0");
					Vec("wetnessMultiplier", "1", "0", "0", "0");
					num++;
				}
				void Vec(string n, string x, string yv, string z, string w)
				{
					XmlElement xmlElement2 = doc.CreateElement("Item");
					xmlElement2.SetAttribute("name", n);
					xmlElement2.SetAttribute("type", "Vector");
					xmlElement2.SetAttribute("x", x);
					xmlElement2.SetAttribute("y", yv);
					xmlElement2.SetAttribute("z", z);
					xmlElement2.SetAttribute("w", w);
					prms.AppendChild(xmlElement2);
				}
			}
			if (num == 0)
			{
				return ydr;
			}
			ArenaBuilder.SyncBucketFlags(doc.DocumentElement);
			byte[] data = XmlMeta.GetData(doc, MetaFormat.Ydr, text);
			if (data == null || data.Length == 0)
			{
				throw new InvalidOperationException("модель щита не собралась");
			}
			return data;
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

	public static int LiftStickers(MappingLocation loc, ArenaRecipe r, ArenaBase b, string outDir, List<ArenaAdd> adds, IEnumerable<ArenaSticker>? stickers)
	{
		List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)> list = new List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)>();
		float num = 0f;
		foreach (Board board in All.Where((Board x) => x.Loc == loc.R2Id))
		{
			string path = Path.Combine(outDir, board.Arch + ".ydr");
			if (!Edited(r, board) || !File.Exists(path))
			{
				continue;
			}
			YdrFile ydrFile = new YdrFile();
			ydrFile.Load(File.ReadAllBytes(path));
			if (ydrFile.Drawable == null)
			{
				continue;
			}
			num = Math.Max(num, board.Push);
			HashSet<(int, int, int)> hashSet = new HashSet<(int, int, int)>();
			foreach (ArenaEntity item4 in b.Outside.Where((ArenaEntity e) => string.Equals(e.Archetype, board.Arch, StringComparison.OrdinalIgnoreCase)))
			{
				if (!hashSet.Add(((int)MathF.Round(item4.Position.X * 10f), (int)MathF.Round(item4.Position.Y * 10f), (int)MathF.Round(item4.Position.Z * 10f))))
				{
					continue;
				}
				Matrix4x4 matrix = Matrix4x4.CreateScale(item4.Scale) * Matrix4x4.CreateFromQuaternion(item4.Orientation) * Matrix4x4.CreateTranslation(item4.Position);
				foreach (var item5 in PosterTris(ydrFile.Drawable, board.Tex))
				{
					global::System.Numerics.Vector3 item = item5.a;
					global::System.Numerics.Vector3 item2 = item5.b;
					global::System.Numerics.Vector3 item3 = item5.c;
					global::System.Numerics.Vector3 vector = global::System.Numerics.Vector3.Transform(item, matrix);
					global::System.Numerics.Vector3 vector2 = global::System.Numerics.Vector3.Transform(item2, matrix);
					global::System.Numerics.Vector3 vector3 = global::System.Numerics.Vector3.Transform(item3, matrix);
					global::System.Numerics.Vector3 value = global::System.Numerics.Vector3.Cross(vector2 - vector, vector3 - vector);
					if (!(value.LengthSquared() < 1E-10f))
					{
						list.Add((vector, vector2, vector3, global::System.Numerics.Vector3.Normalize(value)));
					}
				}
			}
		}
		if (list.Count != 0)
		{
			return LiftStickers(list, num, adds, stickers);
		}
		return 0;
	}

	internal static int LiftStickers(List<(global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c, global::System.Numerics.Vector3 n)> tris, float maxPush, List<ArenaAdd> adds, IEnumerable<ArenaSticker>? stickers)
	{
		int num = 0;
		foreach (ArenaSticker s in stickers ?? Enumerable.Empty<ArenaSticker>())
		{
			double[] n = s.N;
			if (n == null || n.Length != 3)
			{
				continue;
			}
			n = s.At;
			if (n == null || n.Length != 3 || !string.IsNullOrEmpty(s.Host))
			{
				continue;
			}
			global::System.Numerics.Vector3 value = new global::System.Numerics.Vector3((float)s.N[0], (float)s.N[1], (float)s.N[2]);
			if (value.LengthSquared() < 1E-08f)
			{
				continue;
			}
			value = global::System.Numerics.Vector3.Normalize(value);
			global::System.Numerics.Vector3 vector = new global::System.Numerics.Vector3((float)s.At[0], (float)s.At[1], (float)s.At[2]);
			n = s.Up;
			global::System.Numerics.Vector3 vector2 = ((n != null && n.Length == 3) ? new global::System.Numerics.Vector3((float)s.Up[0], (float)s.Up[1], (float)s.Up[2]) : global::System.Numerics.Vector3.UnitZ);
			global::System.Numerics.Vector3 value2 = global::System.Numerics.Vector3.Cross(vector2, value);
			if (value2.LengthSquared() < 1E-08f)
			{
				value2 = global::System.Numerics.Vector3.Cross(global::System.Numerics.Vector3.UnitX, value);
			}
			value2 = global::System.Numerics.Vector3.Normalize(value2);
			vector2 = global::System.Numerics.Vector3.Normalize(global::System.Numerics.Vector3.Cross(value, value2));
			float? num2 = null;
			for (int i = -2; i <= 2; i++)
			{
				for (int j = -2; j <= 2; j++)
				{
					global::System.Numerics.Vector3 o = vector + value2 * (float)((double)i * 0.22 * s.W) + vector2 * (float)((double)j * 0.22 * s.H) + value * 0.5f;
					foreach (var tri in tris)
					{
						var (a, b, c, _) = tri;
						if (MathF.Abs(global::System.Numerics.Vector3.Dot(tri.n, value)) < 0.7f || !RayTri(o, -value, a, b, c, out var t))
						{
							continue;
						}
						float num3 = 0.5f - t;
						if (num3 < -0.02f || num3 > maxPush + 0.1f)
						{
							continue;
						}
						if (num2.HasValue)
						{
							float valueOrDefault = num2.GetValueOrDefault();
							if (!(num3 > valueOrDefault))
							{
								continue;
							}
						}
						num2 = num3;
					}
				}
			}
			if (!num2.HasValue)
			{
				continue;
			}
			float valueOrDefault2 = num2.GetValueOrDefault();
			if (valueOrDefault2 + 0.006f <= 0.001f)
			{
				continue;
			}
			float num4 = valueOrDefault2 + 0.006f;
			foreach (ArenaAdd item in adds.Where((ArenaAdd arenaAdd) => arenaAdd.Id == s.Id || arenaAdd.Id == s.Id + "_f"))
			{
				double[] at = item.At;
				if (at != null && at.Length == 3)
				{
					item.At = new double[3]
					{
						at[0] + (double)(value.X * num4),
						at[1] + (double)(value.Y * num4),
						at[2] + (double)(value.Z * num4)
					};
				}
			}
			num++;
		}
		return num;
	}

	private static IEnumerable<(global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c)> PosterTris(DrawableBase d, string tex)
	{
		uint diffuseH = JenkHash.GenHash("diffusesampler");
		ShaderFX[] shaders = d.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		DrawableModel[] source = d.DrawableModels?.High ?? Array.Empty<DrawableModel>();
		_003C_003Ec__DisplayClass9_0 CS_0024_003C_003E8__locals7 = default;
		foreach (DrawableGeometry item in source.SelectMany((DrawableModel m) => m.Geometries ?? Array.Empty<DrawableGeometry>()))
		{
			ShaderParametersBlock shaderParametersBlock = ((item.ShaderID >= shaders.Length) ? null : shaders[item.ShaderID]?.ParametersList);
			bool flag = false;
			for (int num = 0; num < (shaderParametersBlock?.Parameters?.Length).GetValueOrDefault() && num < (shaderParametersBlock.Hashes?.Length ?? 0); num++)
			{
				if (shaderParametersBlock.Hashes[num] == (MetaName)diffuseH && shaderParametersBlock.Parameters[num].Data is TextureBase textureBase && string.Equals(textureBase.Name, tex, StringComparison.OrdinalIgnoreCase))
				{
					flag = true;
				}
			}
			CS_0024_003C_003E8__locals7.vd = item.VertexData;
			if (!flag || CS_0024_003C_003E8__locals7.vd == null || item.IndexBuffer?.Indices == null || CS_0024_003C_003E8__locals7.vd.Info.GetComponentType(0) != VertexComponentType.Float3)
			{
				continue;
			}
			ushort[] idx = item.IndexBuffer.Indices;
			for (int t = 0; t + 2 < idx.Length; t += 3)
			{
				if (idx[t] < CS_0024_003C_003E8__locals7.vd.VertexCount && idx[t + 1] < CS_0024_003C_003E8__locals7.vd.VertexCount && idx[t + 2] < CS_0024_003C_003E8__locals7.vd.VertexCount)
				{
					yield return (a: P(idx[t]), b: P(idx[t + 1]), c: P(idx[t + 2]));
				}
			}
			CS_0024_003C_003E8__locals7 = default;
			global::System.Numerics.Vector3 P(int i)
			{
				SharpDX.Vector3 vector = CS_0024_003C_003E8__locals7.vd.GetVector3(i, 0);
				return new global::System.Numerics.Vector3(vector.X, vector.Y, vector.Z);
			}
		}
	}

	private static bool RayTri(global::System.Numerics.Vector3 o, global::System.Numerics.Vector3 d, global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c, out float t)
	{
		t = 0f;
		global::System.Numerics.Vector3 vector = b - a;
		global::System.Numerics.Vector3 vector2 = c - a;
		global::System.Numerics.Vector3 vector3 = global::System.Numerics.Vector3.Cross(d, vector2);
		float num = global::System.Numerics.Vector3.Dot(vector, vector3);
		if (MathF.Abs(num) < 1E-09f)
		{
			return false;
		}
		float num2 = 1f / num;
		global::System.Numerics.Vector3 vector4 = o - a;
		float num3 = global::System.Numerics.Vector3.Dot(vector4, vector3) * num2;
		if (num3 < 0f || num3 > 1f)
		{
			return false;
		}
		global::System.Numerics.Vector3 vector5 = global::System.Numerics.Vector3.Cross(vector4, vector);
		float num4 = global::System.Numerics.Vector3.Dot(d, vector5) * num2;
		if (num4 < 0f || num3 + num4 > 1f)
		{
			return false;
		}
		t = global::System.Numerics.Vector3.Dot(vector2, vector5) * num2;
		return t > 0f;
	}

	public static int Push(DrawableBase d, string tex, float dist)
	{
		uint num = JenkHash.GenHash("diffusesampler");
		ShaderFX[] array = d.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		IEnumerable<DrawableModel> enumerable = new DrawableModel[4][]
		{
			d.DrawableModels?.High,
			d.DrawableModels?.Med,
			d.DrawableModels?.Low,
			d.DrawableModels?.VLow
		}.Where((DrawableModel[] m) => m != null).SelectMany((DrawableModel[] m) => m);
		int num2 = 0;
		foreach (DrawableModel item in enumerable)
		{
			DrawableGeometry[] array2 = item.Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry drawableGeometry in array2)
			{
				ShaderParametersBlock shaderParametersBlock = ((drawableGeometry.ShaderID < array.Length) ? array[drawableGeometry.ShaderID] : null)?.ParametersList;
				bool flag = false;
				for (int num4 = 0; num4 < (shaderParametersBlock?.Parameters?.Length).GetValueOrDefault() && num4 < (shaderParametersBlock.Hashes?.Length ?? 0); num4++)
				{
					if (shaderParametersBlock.Hashes[num4] == (MetaName)num && shaderParametersBlock.Parameters[num4].Data is TextureBase textureBase && string.Equals(textureBase.Name, tex, StringComparison.OrdinalIgnoreCase))
					{
						flag = true;
					}
				}
				if (!flag)
				{
					continue;
				}
				VertexData vertexData = drawableGeometry.VertexData;
				if (vertexData == null || drawableGeometry.IndexBuffer?.Indices == null || vertexData.Info.GetComponentType(0) != VertexComponentType.Float3)
				{
					continue;
				}
				int vertexCount = vertexData.VertexCount;
				global::System.Numerics.Vector3[] array3 = new global::System.Numerics.Vector3[vertexCount];
				for (int num5 = 0; num5 < vertexCount; num5++)
				{
					SharpDX.Vector3 vector = vertexData.GetVector3(num5, 0);
					array3[num5] = new global::System.Numerics.Vector3(vector.X, vector.Y, vector.Z);
				}
				global::System.Numerics.Vector3[] array4 = new global::System.Numerics.Vector3[vertexCount];
				ushort[] indices = drawableGeometry.IndexBuffer.Indices;
				for (int num6 = 0; num6 + 2 < indices.Length; num6 += 3)
				{
					int num7 = indices[num6];
					int num8 = indices[num6 + 1];
					int num9 = indices[num6 + 2];
					if (num7 < vertexCount && num8 < vertexCount && num9 < vertexCount)
					{
						global::System.Numerics.Vector3 vector2 = global::System.Numerics.Vector3.Cross(array3[num8] - array3[num7], array3[num9] - array3[num7]);
						array4[num7] += vector2;
						array4[num8] += vector2;
						array4[num9] += vector2;
					}
				}
				for (int num10 = 0; num10 < vertexCount; num10++)
				{
					if (array4[num10].LengthSquared() < 1E-12f)
					{
						continue;
					}
					global::System.Numerics.Vector3 vector3 = global::System.Numerics.Vector3.Normalize(array4[num10]);
					if (((vertexData.Info.Flags >> 3) & 1) != 0 && vertexData.Info.GetComponentType(3) == VertexComponentType.Float3)
					{
						SharpDX.Vector3 vector4 = vertexData.GetVector3(num10, 3);
						if (global::System.Numerics.Vector3.Dot(vector3, new global::System.Numerics.Vector3(vector4.X, vector4.Y, vector4.Z)) < 0f)
						{
							vector3 = -vector3;
						}
					}
					global::System.Numerics.Vector3 vector5 = array3[num10] + vector3 * dist;
					vertexData.SetVector3(num10, 0, new SharpDX.Vector3(vector5.X, vector5.Y, vector5.Z));
					num2++;
				}
				bool flag2 = ((vertexData.Info.Flags >> 4) & 1) != 0;
				if (flag2)
				{
					VertexComponentType componentType = vertexData.Info.GetComponentType(4);
					bool flag3 = componentType - 8 <= VertexComponentType.Half2;
					flag2 = flag3;
				}
				if (!flag2)
				{
					continue;
				}
				for (int num11 = 0; num11 < vertexCount; num11++)
				{
					Color colour = vertexData.GetColour(num11, 4);
					if (colour.A != byte.MaxValue)
					{
						vertexData.SetColour(num11, 4, new Color(colour.R, colour.G, colour.B, byte.MaxValue));
					}
				}
			}
		}
		return num2;
	}
}
