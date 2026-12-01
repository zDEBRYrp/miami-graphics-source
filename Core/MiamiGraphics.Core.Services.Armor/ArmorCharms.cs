using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Gunsmith;
using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

public static class ArmorCharms
{
	public const int Version = 1;

	public const int MaxPerGender = 12;

	public const float MinSize = 0.02f;

	public const float MaxSize = 0.2f;

	public const float DefaultSize = 0.06f;

	public const int MaxImageSide = 1024;

	public const int MinImageSide = 8;

	public const long MaxImageBytes = 4194304L;

	public const float Gap = 0.004f;

	public static readonly Regex ImageRx = new Regex("^[0-9a-f]{16}\\.png$", RegexOptions.Compiled);

	public static readonly Regex IdRx = new Regex("^[0-9A-Za-z_-]{1,40}$", RegexOptions.Compiled);

	private static readonly byte[] Metal = new byte[4] { 176, 176, 176, 255 };

	public static string Dir(string root, string workId)
	{
		return Path.Combine(ArmorWorks.WorkDir(root, workId), "charms");
	}

	public static string ImagePath(string root, string workId, string image)
	{
		if (!ImageRx.IsMatch(image ?? ""))
		{
			throw new ArgumentException("картинка брелка «" + image + "»");
		}
		return Path.Combine(Dir(root, workId), image);
	}

	public static string SaveImage(ArmorWork w, byte[] png, string? worksRoot = null)
	{
		string? root = worksRoot ?? ArmorWorksPaths.DefaultRoot;
		if (png == null || png.Length == 0 || (long)png.Length > 4194304L)
		{
			throw new InvalidDataException("Картинка брелка пустая или больше 4 МБ");
		}
		(int, int) tuple = ArmorWorks.PngSize(png) ?? throw new InvalidDataException("Картинка брелка - не PNG");
		if (tuple.Item1 < 8 || tuple.Item2 < 8 || tuple.Item1 > 1024 || tuple.Item2 > 1024)
		{
			throw new InvalidDataException($"Картинка брелка {tuple.Item1}×{tuple.Item2}: нужна сторона от {8} до {1024}");
		}
		TextureCodec.PngToBgra(png);
		string text = Convert.ToHexString(SHA256.HashData(png)).Substring(0, 16).ToLowerInvariant() + ".png";
		string path = ImagePath(root, w.Id, text);
		if (!File.Exists(path))
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			PedBodyExporter.WriteAtomic(path, png);
		}
		return text;
	}

	public static List<ArmorWorkCharm> Clean(IEnumerable<ArmorWorkCharm?>? list)
	{
		List<ArmorWorkCharm> list2 = new List<ArmorWorkCharm>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		foreach (ArmorWorkCharm item in list ?? Enumerable.Empty<ArmorWorkCharm>())
		{
			if (item == null || !IdRx.IsMatch(item.Id ?? "") || !ImageRx.IsMatch(item.Image ?? "") || !hashSet.Add(item.Id))
			{
				continue;
			}
			float[] at = item.At;
			if (at != null && at.Length == 3 && !at.Any((float v) => !float.IsFinite(v) || Math.Abs(v) > 5f))
			{
				float[] n = item.N;
				float[] source = ((n != null && n.Length == 3 && n.All(float.IsFinite) && n.Sum((float v) => v * v) > 1E-08f) ? n : new float[3] { 0f, 0f, 1f });
				ArmorWorkCharm armorWorkCharm = new ArmorWorkCharm
				{
					Id = item.Id,
					Image = item.Image,
					At = at.ToArray(),
					N = source.ToArray(),
					Size = (float.IsFinite(item.Size) ? Math.Clamp(item.Size, 0.02f, 0.2f) : 0.06f),
					Rot = (float.IsFinite(item.Rot) ? Math.Clamp(item.Rot, -180f, 180f) : 0f),
					Ring = item.Ring
				};
				int bone = item.Bone;
				armorWorkCharm.Bone = ((bone >= 0 && bone < 128) ? item.Bone : (-1));
				list2.Add(armorWorkCharm);
				if (list2.Count >= 12)
				{
					break;
				}
			}
		}
		return list2;
	}

	public static float Depth(float size)
	{
		return Math.Clamp(size * 0.06f, 0.0025f, 0.006f);
	}

	public static float RingRadius(float size)
	{
		return Math.Clamp(size * 0.1f, 0.004f, 0.008f);
	}

	public static float RingTube(float size)
	{
		return RingRadius(size) * 0.25f;
	}

	public static (Vector3 Point, Vector3 Anchor, Vector3 Right, Vector3 Up, Vector3 Forward) Frame(ArmorWorkCharm c)
	{
		Vector3 vector = new Vector3(c.At[0], 0f - c.At[2], c.At[1]);
		Vector3 value = new Vector3(c.N[0], 0f - c.N[2], c.N[1]);
		value = ((value.LengthSquared() > 1E-12f) ? Vector3.Normalize(value) : new Vector3(0f, -1f, 0f));
		Vector3 vector2 = new Vector3(value.X, value.Y, 0f);
		if (vector2.LengthSquared() < 0.04f)
		{
			vector2 = new Vector3(0f, -1f, 0f);
		}
		vector2.Normalize();
		Vector3 vector3 = new Vector3(0f, 0f, 1f);
		Vector3 vector4 = Vector3.Normalize(Vector3.Cross(vector3, vector2));
		float x = c.Rot * (float)Math.PI / 180f;
		Vector3 item = vector4 * MathF.Cos(x) + vector3 * MathF.Sin(x);
		Vector3 item2 = -vector4 * MathF.Sin(x) + vector3 * MathF.Cos(x);
		Vector3 item3 = vector + vector2 * (Depth(c.Size) / 2f + 0.004f);
		return (Point: vector, Anchor: item3, Right: item, Up: item2, Forward: vector2);
	}

	public static float Drop(ArmorWorkCharm c)
	{
		if (!c.Ring)
		{
			return 0f;
		}
		return 2f * RingRadius(c.Size) - 1.5f * RingTube(c.Size);
	}

	public static RigidMesh CharmMesh(ArmorWorkCharm c, byte[] bgra, int w, int h, (float U0, float V0, float U1, float V1) cell)
	{
		(Vector3 Point, Vector3 Anchor, Vector3 Right, Vector3 Up, Vector3 Forward) tuple = Frame(c);
		Vector3 item = tuple.Anchor;
		Vector3 item2 = tuple.Right;
		Vector3 item3 = tuple.Up;
		Vector3 item4 = tuple.Forward;
		float num = Depth(c.Size);
		Vector3 vector = item - item3 * Drop(c);
		ExtrudeService.Mesh mesh = ExtrudeService.Build(bgra, w, h, c.Size, num) ?? Card(c.Size, c.Size * (float)h / Math.Max(1f, w), num);
		RigidMesh rigidMesh = new RigidMesh();
		for (int i = 0; i < mesh.Positions.Count; i++)
		{
			Vector3 vector2 = mesh.Positions[i];
			Vector3 vector3 = mesh.Normals[i];
			rigidMesh.Positions.Add(vector + item2 * vector2.X + item3 * vector2.Y + item4 * vector2.Z);
			Vector3 value = item2 * vector3.X + item3 * vector3.Y + item4 * vector3.Z;
			rigidMesh.Normals.Add((value.LengthSquared() > 1E-12f) ? Vector3.Normalize(value) : item4);
			Vector2 vector4 = mesh.UVs[i];
			rigidMesh.Uvs.Add(new Vector2(cell.U0 + Math.Clamp(vector4.X, 0f, 1f) * (cell.U1 - cell.U0), cell.V0 + Math.Clamp(vector4.Y, 0f, 1f) * (cell.V1 - cell.V0)));
		}
		foreach (ushort index in mesh.Indices)
		{
			rigidMesh.Indices.Add(index);
		}
		rigidMesh.Validate();
		return rigidMesh;
	}

	private static ExtrudeService.Mesh Card(float w, float h, float depth)
	{
		ExtrudeService.Mesh m = new ExtrudeService.Mesh();
		float num = depth / 2f;
		Quad(num, new Vector3(0f, 0f, 1f), flip: false);
		Quad(0f - num, new Vector3(0f, 0f, -1f), flip: true);
		return m;
		void Quad(float z, Vector3 n, bool flip)
		{
			int count = m.Positions.Count;
			m.Positions.AddRange(new Vector3[4]
			{
				new Vector3((0f - w) / 2f, 0f, z),
				new Vector3(w / 2f, 0f, z),
				new Vector3(w / 2f, 0f - h, z),
				new Vector3((0f - w) / 2f, 0f - h, z)
			});
			m.Normals.AddRange(new Vector3[4] { n, n, n, n });
			m.UVs.AddRange(new Vector2[4]
			{
				new Vector2(0f, 0f),
				new Vector2(1f, 0f),
				new Vector2(1f, 1f),
				new Vector2(0f, 1f)
			});
			int[] array = ((!flip) ? new int[6] { 2, 1, 0, 3, 2, 0 } : new int[6] { 0, 1, 2, 0, 2, 3 });
			foreach (int num2 in array)
			{
				m.Indices.Add((ushort)(count + num2));
			}
		}
	}

	public static RigidMesh RingMesh(ArmorWorkCharm c, Vector2 uv)
	{
		(Vector3 Point, Vector3 Anchor, Vector3 Right, Vector3 Up, Vector3 Forward) tuple = Frame(c);
		Vector3 item = tuple.Anchor;
		Vector3 item2 = tuple.Right;
		Vector3 item3 = tuple.Up;
		Vector3 item4 = tuple.Forward;
		float num = RingRadius(c.Size);
		float num2 = RingTube(c.Size);
		Vector3 vector = item - item3 * num;
		RigidMesh rigidMesh = new RigidMesh();
		for (int i = 0; i <= 16; i++)
		{
			float x = (float)(i * 2) * (float)Math.PI / 16f;
			Vector3 vector2 = item3 * MathF.Cos(x) + item4 * MathF.Sin(x);
			for (int j = 0; j <= 6; j++)
			{
				float x2 = (float)(j * 2) * (float)Math.PI / 6f;
				Vector3 vector3 = vector2 * MathF.Cos(x2) + item2 * MathF.Sin(x2);
				rigidMesh.Positions.Add(vector + vector2 * num + vector3 * num2);
				rigidMesh.Normals.Add(Vector3.Normalize(vector3));
				rigidMesh.Uvs.Add(uv);
			}
		}
		for (int k = 0; k < 16; k++)
		{
			for (int l = 0; l < 6; l++)
			{
				int num3 = k * 7 + l;
				int num4 = num3 + 1;
				int num5 = num3 + 6 + 1;
				int num6 = num5 + 1;
				rigidMesh.Indices.AddRange(new int[6] { num3, num5, num4, num4, num5, num6 });
			}
		}
		rigidMesh.Validate();
		return rigidMesh;
	}

	public static RigidMesh Merge(RigidMesh a, RigidMesh b)
	{
		RigidMesh rigidMesh = a.Clone();
		int vertexCount = rigidMesh.VertexCount;
		rigidMesh.Positions.AddRange(b.Positions);
		rigidMesh.Normals.AddRange(b.Normals);
		rigidMesh.Uvs.AddRange(b.Uvs);
		foreach (int index in b.Indices)
		{
			rigidMesh.Indices.Add(vertexCount + index);
		}
		return rigidMesh;
	}

	public static (byte[] Sheet, (float U0, float V0, float U1, float V1)[] Cells, Vector2 MetalUv) Sheet(IReadOnlyList<(byte[] Bgra, int W, int H)> images, bool ring, int side)
	{
		int num = images.Count + (ring ? 1 : 0);
		if (num == 0)
		{
			throw new ArgumentException("Нет брелков для листа");
		}
		int num2 = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(num)));
		int num3 = side / num2;
		if (num3 < 8)
		{
			throw new InvalidOperationException($"Брелков {images.Count}: ячейка {num3} px, слишком мелко");
		}
		int num4 = Math.Max(1, num3 / 16);
		int num5 = num3 - 2 * num4;
		byte[] array = new byte[side * side * 4];
		(float, float, float, float)[] array2 = new (float, float, float, float)[images.Count];
		for (int i = 0; i < images.Count; i++)
		{
			int num6 = i % num2 * num3;
			int num7 = i / num2 * num3;
			(byte[] Bgra, int W, int H) tuple = images[i];
			byte[] item = tuple.Bgra;
			int item2 = tuple.W;
			int item3 = tuple.H;
			byte[] src = Flatten((item2 == num5 && item3 == num5) ? item : PedTextureEncoder.ResampleArea(item, item2, item3, num5, num5));
			for (int j = 0; j < num3; j++)
			{
				for (int k = 0; k < num3; k++)
				{
					int num8 = Math.Clamp(k - num4, 0, num5 - 1);
					int num9 = Math.Clamp(j - num4, 0, num5 - 1);
					Buffer.BlockCopy(src, (num9 * num5 + num8) * 4, array, ((num7 + j) * side + num6 + k) * 4, 4);
				}
			}
			float num10 = 0.5f / (float)side;
			array2[i] = ((float)(num6 + num4) / (float)side + num10, (float)(num7 + num4) / (float)side + num10, (float)(num6 + num4 + num5) / (float)side - num10, (float)(num7 + num4 + num5) / (float)side - num10);
		}
		Vector2 item4 = new Vector2(0.5f, 0.5f);
		if (ring)
		{
			int count = images.Count;
			int num11 = count % num2 * num3;
			int num12 = count / num2 * num3;
			for (int l = 0; l < num3; l++)
			{
				for (int m = 0; m < num3; m++)
				{
					Buffer.BlockCopy(Metal, 0, array, ((num12 + l) * side + num11 + m) * 4, 4);
				}
			}
			item4 = new Vector2(((float)num11 + (float)num3 / 2f) / (float)side, ((float)num12 + (float)num3 / 2f) / (float)side);
		}
		return (Sheet: array, Cells: array2, MetalUv: item4);
	}

	internal static byte[] Flatten(byte[] bgra)
	{
		double num = 0.0;
		double num2 = 0.0;
		double num3 = 0.0;
		double num4 = 0.0;
		for (int i = 0; i < bgra.Length; i += 4)
		{
			double num5 = (double)(int)bgra[i + 3] / 255.0;
			num += (double)(int)bgra[i] * num5;
			num2 += (double)(int)bgra[i + 1] * num5;
			num3 += (double)(int)bgra[i + 2] * num5;
			num4 += num5;
		}
		byte b = 128;
		byte b2 = 128;
		byte b3 = 128;
		if (num4 > 0.0)
		{
			b = (byte)Math.Round(num / num4);
			b2 = (byte)Math.Round(num2 / num4);
			b3 = (byte)Math.Round(num3 / num4);
		}
		byte[] array = new byte[bgra.Length];
		for (int j = 0; j < bgra.Length; j += 4)
		{
			int num6 = bgra[j + 3];
			array[j] = (byte)((bgra[j] * num6 + b * (255 - num6) + 127) / 255);
			array[j + 1] = (byte)((bgra[j + 1] * num6 + b2 * (255 - num6) + 127) / 255);
			array[j + 2] = (byte)((bgra[j + 2] * num6 + b3 * (255 - num6) + 127) / 255);
			array[j + 3] = byte.MaxValue;
		}
		return array;
	}

	public static ArmorCharmBuild? Apply(Drawable d, IReadOnlyList<ArmorWorkCharm> charms, Func<string, byte[]> readPng, int texW, int texH)
	{
		if (charms.Count == 0)
		{
			return null;
		}
		PedGeometryWriter.EnsureNoCloth(d);
		List<(byte[], int, int)> list = charms.Select((ArmorWorkCharm c) =>
		{
			var (item7, item8, item9) = TextureCodec.PngToBgra(readPng(c.Image));
			return (bgra: item7, w: item8, h: item9);
		}).ToList();
		bool flag = charms.Any((ArmorWorkCharm c) => c.Ring);
		int num = (int)Math.Ceiling(Math.Sqrt(charms.Count + (flag ? 1 : 0)));
		int minSide = Math.Min(Math.Max(128, 96 * num), Math.Min(texW, texH) / 2);
		AtlasPlan atlasPlan;
		try
		{
			atlasPlan = PedAtlas.Plan(d, texW, texH, minSide);
		}
		catch (InvalidOperationException innerException)
		{
			throw new InvalidOperationException("Брелки не встают на эту броню: её текстура повторяется по развёртке. Убери брелки или возьми другую основу", innerException);
		}
		(byte[] Sheet, (float U0, float V0, float U1, float V1)[] Cells, Vector2 MetalUv) tuple = Sheet(list, flag, atlasPlan.Size);
		byte[] item = tuple.Sheet;
		(float, float, float, float)[] item2 = tuple.Cells;
		Vector2 item3 = tuple.MetalUv;
		Dictionary<int, RigidMesh> dictionary = new Dictionary<int, RigidMesh>();
		for (int num2 = 0; num2 < charms.Count; num2++)
		{
			ArmorWorkCharm armorWorkCharm = charms[num2];
			(byte[], int, int) tuple2 = list[num2];
			byte[] item4 = tuple2.Item1;
			int item5 = tuple2.Item2;
			int item6 = tuple2.Item3;
			RigidMesh rigidMesh = CharmMesh(armorWorkCharm, item4, item5, item6, item2[num2]);
			if (armorWorkCharm.Ring)
			{
				rigidMesh = Merge(rigidMesh, RingMesh(armorWorkCharm, item3));
			}
			int key = ((armorWorkCharm.Bone >= 0) ? armorWorkCharm.Bone : PedGeometryWriter.SuggestBone(d, Frame(armorWorkCharm).Point));
			dictionary[key] = (dictionary.TryGetValue(key, out var value) ? Merge(value, rigidMesh) : rigidMesh);
		}
		bool prepareAtlas = true;
		foreach (var (bone, mesh) in dictionary.OrderBy((KeyValuePair<int, RigidMesh> kv) => kv.Key))
		{
			PedGeometryWriter.AddRigid(d, mesh, bone, CharmTextureMode.Atlas, null, atlasPlan, null, prepareAtlas);
			prepareAtlas = false;
		}
		return new ArmorCharmBuild(atlasPlan, item, atlasPlan.Size, charms.Count);
	}

	public static (byte[] Bgra, int W, int H) ComposeLetter(ArmorCharmBuild b, byte[] bgra, int w, int h)
	{
		AtlasPlan plan = b.Plan;
		if (w != plan.SourceWidth || h != plan.SourceHeight)
		{
			bgra = PedTextureEncoder.ResampleArea(bgra, w, h, plan.SourceWidth, plan.SourceHeight);
			w = plan.SourceWidth;
			h = plan.SourceHeight;
		}
		return PedAtlas.ComposeLetter(bgra, w, h, plan, b.Sheet, b.SheetSide, b.SheetSide);
	}
}
