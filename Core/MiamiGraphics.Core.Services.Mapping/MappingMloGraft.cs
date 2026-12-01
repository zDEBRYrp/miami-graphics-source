using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Arena;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingMloGraft
{
	public sealed class Host
	{
		public ArenaEntity Entity { get; init; } = new ArenaEntity();

		public Vector3 Min { get; init; }

		public Vector3 Max { get; init; }

		public bool Whole { get; init; }

		public bool SameRoom { get; init; }
	}

	public const float HostMargin = 0.3f;

	private const float KeyTol = 0.05f;

	public static HashSet<uint> OwnArchetypes(ArenaBase b, string mloName)
	{
		HashSet<uint> hashSet = new HashSet<uint>();
		if (b.Archetypes.TryGetValue(JenkHash.GenHash(mloName.ToLowerInvariant()), out Archetype value))
		{
			string text = value.Ytyp?.RpfFileEntry?.Name;
			if (text != null)
			{
				{
					foreach (var (item, archetype2) in b.Archetypes)
					{
						if (!(archetype2 is MloArchetype) && text.Equals(archetype2.Ytyp?.RpfFileEntry?.Name, StringComparison.OrdinalIgnoreCase))
						{
							hashSet.Add(item);
						}
					}
					return hashSet;
				}
			}
		}
		return hashSet;
	}

	public static List<string> FullyRemovedOwnModels(ArenaBase b, string mloName, IEnumerable<string>? removed, out List<string> shared)
	{
		shared = new List<string>();
		List<string> list = new List<string>();
		List<(uint, Vector3)> list2 = new List<(uint, Vector3)>();
		foreach (string item2 in (removed ?? Enumerable.Empty<string>()).Distinct(StringComparer.OrdinalIgnoreCase))
		{
			string[] array = item2.Split('|');
			if (array.Length != 3 || !array[0].Trim().Equals(mloName, StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string[] array2 = array[2].Split(',');
			if (array2.Length != 3 || !array2.All((string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var _)))
			{
				continue;
			}
			string text = array[1].Trim();
			uint num;
			if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
			{
				string text2 = text;
				if (uint.TryParse(text2.Substring(2, text2.Length - 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result))
				{
					num = result;
					goto IL_010a;
				}
			}
			num = JenkHash.GenHash(text.ToLowerInvariant());
			goto IL_010a;
			IL_010a:
			uint item = num;
			list2.Add((item, new Vector3(float.Parse(array2[0], CultureInfo.InvariantCulture), float.Parse(array2[1], CultureInfo.InvariantCulture), float.Parse(array2[2], CultureInfo.InvariantCulture))));
		}
		if (list2.Count == 0)
		{
			return list;
		}
		ArenaMlo arenaMlo = b.Mlos.FirstOrDefault((ArenaMlo m) => m.Placed && m.Name.Equals(mloName, StringComparison.OrdinalIgnoreCase));
		if (arenaMlo == null)
		{
			return list;
		}
		HashSet<uint> hashSet = OwnArchetypes(b, mloName);
		foreach (IGrouping<uint, (uint, Vector3)> g in list2.GroupBy(((uint arch, Vector3 pos) k) => k.arch))
		{
			string text3 = b.NameOf(g.Key);
			if (!hashSet.Contains(g.Key))
			{
				shared.Add(text3);
				continue;
			}
			List<ArenaEntity> list3 = arenaMlo.Entities.Where((ArenaEntity e) => e.ArchetypeHash == g.Key).ToList();
			if (list3.Count > 0 && b.HasModel(text3) && list3.All((ArenaEntity e) => g.Any(((uint arch, Vector3 pos) k) => Vector3.Distance(e.Position, k.pos) < 0.05f)))
			{
				list.Add(text3);
			}
		}
		return list;
	}

	public static Host? HostOf(ArenaBase b, ArenaMlo mlo, HashSet<uint> own, ISet<string> hidden, Vector3 lo, Vector3 hi, string? room)
	{
		Host host = null;
		float num = -1f;
		Vector3 value = (lo + hi) / 2f;
		Vector3 vector = new Vector3(0.3f);
		foreach (ArenaEntity entity in mlo.Entities)
		{
			if (entity.EntitySet != null || !own.Contains(entity.ArchetypeHash) || hidden.Contains(entity.Archetype) || !b.HasModel(entity.Archetype) || !b.Archetypes.TryGetValue(entity.ArchetypeHash, out Archetype value2))
			{
				continue;
			}
			CBaseArchetypeDef baseArchetypeDef = value2._BaseArchetypeDef;
			var (vector2, vector3) = WorldBox(entity, new Vector3(baseArchetypeDef.bbMin.X, baseArchetypeDef.bbMin.Y, baseArchetypeDef.bbMin.Z), new Vector3(baseArchetypeDef.bbMax.X, baseArchetypeDef.bbMax.Y, baseArchetypeDef.bbMax.Z));
			if (!(Vector3.Distance(value, Vector3.Clamp(value, vector2 - vector, vector3 + vector)) > 0.0001f))
			{
				bool flag = lo.X >= vector2.X - 0.3f && lo.Y >= vector2.Y - 0.3f && lo.Z >= vector2.Z - 0.3f && hi.X <= vector3.X + 0.3f && hi.Y <= vector3.Y + 0.3f && hi.Z <= vector3.Z + 0.3f;
				bool flag2 = room != null && entity.Room.Equals(room, StringComparison.OrdinalIgnoreCase);
				Vector3 vector4 = vector3 - vector2;
				float num2 = vector4.X * vector4.Y * vector4.Z;
				if (host == null || (flag && !host.Whole) || (((flag == host.Whole) & flag2) && !host.SameRoom) || (flag == host.Whole && flag2 == host.SameRoom && num2 > num))
				{
					host = new Host
					{
						Entity = entity,
						Min = vector2,
						Max = vector3,
						Whole = flag,
						SameRoom = flag2
					};
					num = num2;
				}
			}
		}
		return host;
	}

	private static (Vector3 lo, Vector3 hi) WorldBox(ArenaEntity e, Vector3 mn, Vector3 mx)
	{
		Vector3 vector = Scale(e);
		Vector3 vector2 = new Vector3(float.MaxValue);
		Vector3 vector3 = new Vector3(float.MinValue);
		for (int i = 0; i < 8; i++)
		{
			Vector3 vector4 = new Vector3(((i & 1) != 0) ? mx.X : mn.X, ((i & 2) != 0) ? mx.Y : mn.Y, ((i & 4) != 0) ? mx.Z : mn.Z);
			Vector3 value = e.Position + Vector3.Transform(vector4 * vector, e.Orientation);
			vector2 = Vector3.Min(vector2, value);
			vector3 = Vector3.Max(vector3, value);
		}
		return (lo: vector2, hi: vector3);
	}

	private static Vector3 Scale(ArenaEntity e)
	{
		return new Vector3((e.Scale.X == 0f) ? 1f : e.Scale.X, (e.Scale.Y == 0f) ? 1f : e.Scale.Y, (e.Scale.Z == 0f) ? 1f : e.Scale.Z);
	}

	public static List<ArenaAdd> Graft(ArenaBase b, string coreDir, string mloName, IReadOnlyList<ArenaAdd> adds, ISet<string> hidden, Func<string, byte[]?> image, string outDir, ArenaBuilder.Report rep)
	{
		List<ArenaAdd> list = new List<ArenaAdd>();
		ArenaMlo arenaMlo = b.Mlos.FirstOrDefault((ArenaMlo m) => m.Placed && m.Name.Equals(mloName, StringComparison.OrdinalIgnoreCase));
		if (arenaMlo == null || adds.Count == 0)
		{
			list.AddRange(adds);
			return list;
		}
		HashSet<uint> own = OwnArchetypes(b, mloName);
		HashSet<string> hidden2 = new HashSet<string>(hidden, StringComparer.OrdinalIgnoreCase);
		Dictionary<string, List<(ArenaBuilder.ModelMesh, IReadOnlyList<byte[]>, string)>> dictionary = new Dictionary<string, List<(ArenaBuilder.ModelMesh, IReadOnlyList<byte[]>, string)>>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, List<(ArenaBuilder.ModelMesh, byte[], string)>> dictionary2 = new Dictionary<string, List<(ArenaBuilder.ModelMesh, byte[], string)>>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, int> dictionary3 = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, List<ArenaAdd>> dictionary4 = new Dictionary<string, List<ArenaAdd>>(StringComparer.OrdinalIgnoreCase);
		foreach (ArenaAdd add in adds)
		{
			string text = (string.IsNullOrWhiteSpace(add.Label) ? add.Name : add.Label);
			try
			{
				if (string.IsNullOrWhiteSpace(add.Name) || add.Name.Any((char ch) => !char.IsAsciiLetterOrDigit(ch) && ch != '_'))
				{
					continue;
				}
				double[] at = add.At;
				if (at == null || at.Length != 3)
				{
					continue;
				}
				byte[] array = image(add.Mesh);
				if (array == null)
				{
					rep.Warnings.Add(text + ": нет сетки своей модели");
					continue;
				}
				(ArenaBuilder.ModelMesh Mesh, List<string> Textures) tuple = ArenaBuilder.AddedMesh(add, array, image, rep.Warnings);
				ArenaBuilder.ModelMesh item = tuple.Mesh;
				List<string> item2 = tuple.Textures;
				(Vector3 p, Quaternion q, Vector3 s) tuple2 = ArenaBuilder.ReadOffset(add.Offset);
				Vector3 item3 = tuple2.p;
				Quaternion item4 = tuple2.q;
				Vector3 item5 = tuple2.s;
				Vector3 vector = new Vector3((float)add.At[0], (float)add.At[1], (float)add.At[2]) + item3;
				bool flag = item5.X * item5.Y * item5.Z < 0f;
				List<(float[], uint[], byte[], bool)> list2 = new List<(float[], uint[], byte[], bool)>();
				Vector3 vector2 = new Vector3(float.MaxValue);
				Vector3 vector3 = new Vector3(float.MinValue);
				for (int num = 0; num < item.Groups.Count; num++)
				{
					(float[] Verts, uint[] Idx) tuple3 = item.Groups[num];
					float[] item6 = tuple3.Verts;
					uint[] item7 = tuple3.Idx;
					byte[] array2 = ((num < item2.Count && !string.IsNullOrEmpty(item2[num])) ? image(item2[num]) : null);
					bool flag2 = add.Decal && array2 != null && ArenaBuilder.ImageHasAlpha(array2);
					float num2 = ((add.Decal && !flag2) ? 0.006f : 0f);
					int num3 = item6.Length / 8;
					Vector3 vector4 = Vector3.Zero;
					if (num2 > 0f)
					{
						for (int num4 = 0; num4 < num3; num4++)
						{
							vector4 += Vector3.Transform(new Vector3(item6[num4 * 8 + 3] / item5.X, item6[num4 * 8 + 4] / item5.Y, item6[num4 * 8 + 5] / item5.Z), item4);
						}
						vector4 = ((vector4.LengthSquared() > 1E-12f) ? Vector3.Normalize(vector4) : Vector3.UnitZ);
					}
					float[] array3 = new float[num3 * 8];
					for (int num5 = 0; num5 < num3; num5++)
					{
						int num6 = num5 * 8;
						Vector3 value = vector + Vector3.Transform(new Vector3(item6[num6], item6[num6 + 1], item6[num6 + 2]) * item5, item4) + vector4 * num2;
						Vector3 value2 = Vector3.Transform(new Vector3(item6[num6 + 3] / item5.X, item6[num6 + 4] / item5.Y, item6[num6 + 5] / item5.Z), item4);
						value2 = ((value2.LengthSquared() > 1E-12f) ? Vector3.Normalize(value2) : Vector3.UnitZ);
						ref float reference = ref array3[num6];
						ref float reference2 = ref array3[num6 + 1];
						ref float reference3 = ref array3[num6 + 2];
						ref float reference4 = ref array3[num6 + 3];
						ref float reference5 = ref array3[num6 + 4];
						ref float reference6 = ref array3[num6 + 5];
						ref float reference7 = ref array3[num6 + 6];
						ref float reference8 = ref array3[num6 + 7];
						float x = value.X;
						float y = value.Y;
						float z = value.Z;
						float x2 = value2.X;
						float y2 = value2.Y;
						float z2 = value2.Z;
						float num7 = item6[num6 + 6];
						float num8 = item6[num6 + 7];
						reference = x;
						reference2 = y;
						reference3 = z;
						reference4 = x2;
						reference5 = y2;
						reference6 = z2;
						reference7 = num7;
						reference8 = num8;
						vector2 = Vector3.Min(vector2, value);
						vector3 = Vector3.Max(vector3, value);
					}
					uint[] array4 = (uint[])item7.Clone();
					if (flag)
					{
						for (int num9 = 0; num9 + 2 < array4.Length; num9 += 3)
						{
							ref uint reference9 = ref array4[num9 + 1];
							ref uint reference10 = ref array4[num9 + 2];
							uint num10 = array4[num9 + 2];
							uint num11 = array4[num9 + 1];
							reference9 = num10;
							reference10 = num11;
						}
					}
					list2.Add((array3, array4, array2, flag2));
				}
				if (list2.Count == 0)
				{
					continue;
				}
				Vector3 vector5 = (vector2 + vector3) / 2f;
				double[] probe = add.Probe;
				Vector3 world = ((probe != null && probe.Length == 3) ? new Vector3((float)probe[0], (float)probe[1], (float)probe[2]) : vector5);
				(ArenaMlo? mlo, int room) tuple4 = ArenaBuilder.PlaceOf(b, world);
				ArenaMlo item8 = tuple4.mlo;
				int item9 = tuple4.room;
				string room = ((item8 == arenaMlo && item9 >= 0 && item9 < arenaMlo.Rooms.Count) ? arenaMlo.Rooms[item9].Name : null);
				Host host = HostOf(b, arenaMlo, own, hidden2, vector2, vector3, room);
				if (host == null)
				{
					list.Add(add);
					continue;
				}
				ArenaEntity entity = host.Entity;
				Vector3 vector6 = Scale(entity);
				Quaternion rotation = Quaternion.Conjugate(entity.Orientation);
				for (int num12 = 0; num12 < list2.Count; num12++)
				{
					(float[], uint[], byte[], bool) tuple5 = list2[num12];
					float[] item10 = tuple5.Item1;
					uint[] item11 = tuple5.Item2;
					byte[] item12 = tuple5.Item3;
					bool item13 = tuple5.Item4;
					float[] array5 = (float[])item10.Clone();
					for (int num13 = 0; num13 + 7 < array5.Length; num13 += 8)
					{
						Vector3 vector7 = Vector3.Transform(new Vector3(array5[num13], array5[num13 + 1], array5[num13 + 2]) - entity.Position, rotation) / vector6;
						Vector3 value3 = Vector3.Transform(new Vector3(array5[num13 + 3], array5[num13 + 4], array5[num13 + 5]), rotation) * vector6;
						value3 = ((value3.LengthSquared() > 1E-12f) ? Vector3.Normalize(value3) : Vector3.UnitZ);
						ref float reference7 = ref array5[num13];
						ref float reference6 = ref array5[num13 + 1];
						ref float reference5 = ref array5[num13 + 2];
						ref float reference4 = ref array5[num13 + 3];
						ref float reference3 = ref array5[num13 + 4];
						ref float reference11 = ref array5[num13 + 5];
						float num8 = vector7.X;
						float num7 = vector7.Y;
						float z2 = vector7.Z;
						float y2 = value3.X;
						float x2 = value3.Y;
						float z = value3.Z;
						reference7 = num8;
						reference6 = num7;
						reference5 = z2;
						reference4 = y2;
						reference3 = x2;
						reference11 = z;
					}
					ArenaBuilder.ModelMesh modelMesh = new ArenaBuilder.ModelMesh();
					modelMesh.Groups.Add((array5, item11));
					string item14 = $"{add.Name}_{num12}";
					if (item13)
					{
						if (!dictionary2.TryGetValue(entity.Archetype, out var value4))
						{
							value4 = (dictionary2[entity.Archetype] = new List<(ArenaBuilder.ModelMesh, byte[], string)>());
						}
						value4.Add((modelMesh, item12, item14));
						continue;
					}
					if (!dictionary.TryGetValue(entity.Archetype, out var value5))
					{
						value5 = (dictionary[entity.Archetype] = new List<(ArenaBuilder.ModelMesh, IReadOnlyList<byte[]>, string)>());
					}
					value5.Add((modelMesh, new byte[1][] { item12 }, item14));
				}
				dictionary3[entity.Archetype] = dictionary3.GetValueOrDefault(entity.Archetype) + 1;
				if (!dictionary4.TryGetValue(entity.Archetype, out var value6))
				{
					value6 = (dictionary4[entity.Archetype] = new List<ArenaAdd>());
				}
				value6.Add(add);
			}
			catch (Exception ex)
			{
				rep.Warnings.Add(text + ": своя модель - " + ex.Message);
			}
		}
		foreach (string key in dictionary3.Keys)
		{
			string text2 = null;
			string[] array6 = new string[4]
			{
				Path.Combine(outDir, key + ".ydr"),
				Path.Combine(outDir, key + ".yft"),
				Path.Combine(coreDir, key + ".ydr"),
				Path.Combine(coreDir, key + ".yft")
			};
			foreach (string text3 in array6)
			{
				if (File.Exists(text3))
				{
					text2 = text3;
					break;
				}
			}
			if (text2 == null)
			{
				rep.Warnings.Add("своё в интерьере: нет модели " + key);
				list.AddRange(dictionary4[key]);
				continue;
			}
			try
			{
				bool flag3 = text2.EndsWith(".yft", StringComparison.OrdinalIgnoreCase);
				byte[] array7 = File.ReadAllBytes(text2);
				if (dictionary.TryGetValue(key, out var value7))
				{
					array7 = ArenaBuilder.GraftModels(array7, flag3, value7);
				}
				if (dictionary2.TryGetValue(key, out var value8))
				{
					array7 = ArenaBuilder.GraftStickers(array7, flag3, value8);
				}
				string text4 = key + (flag3 ? ".yft" : ".ydr");
				File.WriteAllBytes(Path.Combine(outDir, text4), array7);
				if (!rep.Files.Contains(text4, StringComparer.OrdinalIgnoreCase))
				{
					rep.Files.Add(text4);
				}
				rep.Added += dictionary3[key];
			}
			catch (Exception ex2)
			{
				rep.Warnings.Add("своё в интерьере на " + key + ": " + ex2.Message);
				list.AddRange(dictionary4[key]);
			}
		}
		return list;
	}
}
