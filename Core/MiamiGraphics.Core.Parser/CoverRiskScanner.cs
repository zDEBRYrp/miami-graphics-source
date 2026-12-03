using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using MiamiGraphics.Core.Services;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using SharpDX;

namespace MiamiGraphics.Core.Parser;

public static class CoverRiskScanner
{
	public sealed record CoverArchetype(string Name, string Kind, string Ytyp, int VanillaTopVerts, int VanillaCollisionPrims, float VanillaCollisionVolume, float Height)
	{
		public bool Tall => Height >= 1f;
	}

	public sealed class Collector
	{
		private readonly Dictionary<string, CoverRiskObject> _found = new Dictionary<string, CoverRiskObject>(StringComparer.OrdinalIgnoreCase);

		public List<string> Log { get; } = new List<string>();

		public List<string> Errors { get; } = new List<string>();

		public Func<string, CoverTexStats?>? VanillaTxd { get; set; }

		public Func<string, bool>? ExtraWanted { get; set; }

		public Action<string, string, byte[]>? Extra { get; set; }

		public IReadOnlyCollection<CoverRiskObject> All => _found.Values;

		internal bool Wants(string fileName)
		{
			if (!IsWanted(fileName))
			{
				return ExtraWanted?.Invoke(fileName) ?? false;
			}
			return true;
		}

		public void File(string where, string name, byte[] bytes, bool sanitized, Func<string, CoverModelStats?>? vanilla = null)
		{
			Func<string, CoverTexStats> vanillaTxd = VanillaTxd;
			CoverArchetype coverArchetype = CoverOfFile(name);
			if ((object)coverArchetype != null)
			{
				if (sanitized && bytes.Length < 1024)
				{
					Log.Add($"{where}/{name}: огрызок {bytes.Length} б - установка вырежет");
					return;
				}
				CoverModelStats coverModelStats = Measure(name, bytes);
				if (coverModelStats == null)
				{
					Errors.Add(where + "/" + name + ": модель не читается");
					return;
				}
				CoverModelStats coverModelStats2 = vanilla?.Invoke(name);
				List<string> list = Judge(coverArchetype, coverModelStats, coverModelStats2);
				Log.Add($"{where}/{name}: {coverModelStats}{((coverModelStats2 != null) ? $" | ваниль {coverModelStats2}" : "")} -> {((list.Count == 0) ? "как в игре" : string.Join(",", list))}");
				if (list.Count > 0)
				{
					Add(coverArchetype, list, where);
				}
				return;
			}
			List<CoverArchetype> list2 = CoversOfTxd(name);
			if (list2 != null && list2.Count > 0)
			{
				CoverTexStats coverTexStats = MeasureTxd(bytes);
				if (coverTexStats == null)
				{
					Errors.Add(where + "/" + name + ": словарь не читается");
					return;
				}
				List<string> list3 = JudgeTxd(coverTexStats, vanillaTxd?.Invoke(name));
				Log.Add($"{where}/{name}: текстуры {coverTexStats} -> {((list3.Count == 0) ? "как в игре" : string.Join(",", list3))}");
				if (list3.Count <= 0)
				{
					return;
				}
				{
					foreach (CoverArchetype item in list2)
					{
						Add(item, list3, where);
					}
					return;
				}
			}
			Func<string, bool>? extraWanted = ExtraWanted;
			if (extraWanted != null && extraWanted(name))
			{
				Extra?.Invoke(where, name, bytes);
			}
			else
			{
				if (!IsCoverYtyp(name))
				{
					return;
				}
				List<CoverArchetype> list4 = MissingFromYtyp(name, bytes);
				if (list4 == null)
				{
					Errors.Add(where + "/" + name + ": ytyp не читается");
					return;
				}
				Log.Add($"{where}/{name}: вычеркнуты укрытия [{string.Join(", ", list4.Select((CoverArchetype m) => m.Name))}] - в игре остаются, не считается");
			}
		}

		private void Add(CoverArchetype a, List<string> how, string where)
		{
			if (!_found.TryGetValue(a.Name, out CoverRiskObject value))
			{
				_found[a.Name] = new CoverRiskObject
				{
					Name = a.Name,
					Kind = a.Kind,
					How = how.ToList(),
					Where = where
				};
				return;
			}
			foreach (string item in how)
			{
				if (!value.How.Contains(item))
				{
					value.How.Add(item);
				}
			}
			if (value.How.Contains("removed"))
			{
				value.How.RemoveAll((string h) => h != "removed");
			}
			if (!Enumerable.Contains(value.Where.Split(", "), where))
			{
				CoverRiskObject coverRiskObject = value;
				coverRiskObject.Where = coverRiskObject.Where + ", " + where;
			}
		}

		public CoverRiskInfo Result()
		{
			List<CoverRiskObject> list = (from o in _found.Values
				where IsRisk(o.How) && Archetypes.TryGetValue(o.Name, out CoverArchetype value) && value.Tall
				orderby Array.IndexOf(Kinds, o.Kind)
				select o).ThenBy((CoverRiskObject o) => o.Name, StringComparer.OrdinalIgnoreCase).ToList();
			foreach (CoverRiskObject item in list)
			{
				item.How = item.How.OrderBy((string h) => Array.IndexOf(HowOrder, h)).ToList();
			}
			return new CoverRiskInfo
			{
				Objects = list
			};
		}
	}

	public const int SchemaVersion = 2;

	public const double SimplifiedShare = 0.35;

	public const float MinCoverHeight = 1f;

	public const double CollisionCutShare = 0.6;

	public static readonly IReadOnlyDictionary<string, CoverArchetype> Archetypes = new CoverArchetype[21]
	{
		new CoverArchetype("prop_skid_tent_01", "tent", "v_rubbish", 700, 29, 14.71f, 1.4f),
		new CoverArchetype("prop_skid_tent_01b", "tent", "v_rubbish", 1237, 29, 10.28f, 1.5f),
		new CoverArchetype("prop_skid_tent_03", "tent", "v_rubbish", 843, 29, 15.63f, 1.4f),
		new CoverArchetype("prop_skid_tent_cloth", "tent", "v_rubbish", 559, 1, 0.51f, 1.4f),
		new CoverArchetype("prop_homeles_shelter_01", "shelter", "v_rubbish", 4161, 214, 1.01f, 1.2f),
		new CoverArchetype("prop_homeles_shelter_02", "shelter", "v_rubbish", 3999, 185, 0.93f, 1.6f),
		new CoverArchetype("prop_skid_box_01", "box", "v_rubbish", 308, 1, 0.95f, 0.7f),
		new CoverArchetype("prop_skid_box_02", "box", "v_rubbish", 260, 9, 0.4f, 0.7f),
		new CoverArchetype("prop_skid_box_03", "box", "v_rubbish", 253, 9, 0.89f, 0.7f),
		new CoverArchetype("prop_skid_box_04", "box", "v_rubbish", 182, 5, 0.16f, 0.6f),
		new CoverArchetype("prop_skid_box_05", "box", "v_rubbish", 305, 1, 0.58f, 0.9f),
		new CoverArchetype("prop_skid_box_06", "box", "v_rubbish", 367, 6, 0.41f, 0.3f),
		new CoverArchetype("prop_skid_box_07", "box", "v_rubbish", 229, 2, 0.64f, 0.9f),
		new CoverArchetype("prop_cardbordbox_01a", "box", "v_storage", 240, 5, 0.05f, 0.3f),
		new CoverArchetype("prop_cardbordbox_02a", "box", "v_storage", 78, 1, 0.12f, 0.4f),
		new CoverArchetype("prop_cardbordbox_03a", "box", "v_storage", 24, 1, 0.32f, 0.5f),
		new CoverArchetype("prop_cardbordbox_04a", "box", "v_storage", 69, 1, 0.49f, 0.7f),
		new CoverArchetype("prop_cardbordbox_05a", "box", "v_storage", 100, 1, 0.28f, 0.5f),
		new CoverArchetype("prop_parking_hut_2", "booth", "v_utility", 4351, 64, 1.95f, 3.7f),
		new CoverArchetype("prop_parking_hut_2b", "booth", "v_utility", 4351, 64, 1.95f, 3.7f),
		new CoverArchetype("prop_tollbooth_1", "booth", "v_utility", 2177, 227, 4.23f, 3.4f)
	}.ToDictionary((CoverArchetype a) => a.Name, StringComparer.OrdinalIgnoreCase);

	public static readonly string[] Kinds = new string[4] { "tent", "shelter", "booth", "box" };

	private static readonly Dictionary<uint, CoverArchetype> ByHash = Archetypes.Values.ToDictionary((CoverArchetype a) => JenkHash.GenHash(a.Name.ToLowerInvariant()));

	private static readonly HashSet<string> SharedTxds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "prop_skid_box", "prop_parking_hut" };

	public const int FlatSide = 16;

	public static readonly string[] HowOrder = new string[6] { "removed", "no_collision", "collision_cut", "transparent", "simplified", "no_texture" };

	public const string FileName = "cover_risk.json";

	private const int MaxDepth = 4;

	public static CoverArchetype? CoverOfFile(string fileName)
	{
		string extension = Path.GetExtension(fileName);
		if (!extension.Equals(".ydr", StringComparison.OrdinalIgnoreCase) && !extension.Equals(".yft", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		if (!Archetypes.TryGetValue(Path.GetFileNameWithoutExtension(fileName), out CoverArchetype value))
		{
			return null;
		}
		return value;
	}

	public static List<CoverArchetype> CoversOfTxd(string fileName)
	{
		if (!fileName.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
		{
			return new List<CoverArchetype>();
		}
		string stem = Path.GetFileNameWithoutExtension(fileName);
		int num = stem.IndexOf('+');
		if (num > 0)
		{
			stem = stem.Substring(0, num);
		}
		if (Archetypes.TryGetValue(stem, out CoverArchetype value))
		{
			return new List<CoverArchetype> { value };
		}
		if (!SharedTxds.Contains(stem))
		{
			return new List<CoverArchetype>();
		}
		return Archetypes.Values.Where((CoverArchetype a) => a.Name.StartsWith(stem + "_", StringComparison.OrdinalIgnoreCase)).ToList();
	}

	public static bool IsCoverYtyp(string fileName)
	{
		if (fileName.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase))
		{
			return Archetypes.Values.Any((CoverArchetype a) => a.Ytyp.Equals(Path.GetFileNameWithoutExtension(fileName), StringComparison.OrdinalIgnoreCase));
		}
		return false;
	}

	public static bool IsWanted(string fileName)
	{
		if (!(CoverOfFile(fileName) != null) && !IsCoverYtyp(fileName))
		{
			return CoversOfTxd(fileName).Count > 0;
		}
		return true;
	}

	public static CoverModelStats? Measure(string fileName, byte[] rsc)
	{
		try
		{
			List<Bounds> list = new List<Bounds>();
			List<DrawableBase> list2 = new List<DrawableBase>();
			if (fileName.EndsWith(".yft", StringComparison.OrdinalIgnoreCase))
			{
				YftFile yftFile = new YftFile();
				yftFile.Load(rsc);
				FragType fragment = yftFile.Fragment;
				if (fragment == null)
				{
					return null;
				}
				if (fragment.Drawable != null)
				{
					list2.Add(fragment.Drawable);
					list.Add(fragment.Drawable.Bound);
				}
				if (fragment.DrawableCloth != null)
				{
					list2.Add(fragment.DrawableCloth);
					list.Add(fragment.DrawableCloth.Bound);
				}
				FragPhysicsLOD[] array = new FragPhysicsLOD[3]
				{
					fragment.PhysicsLODGroup?.PhysicsLOD1,
					fragment.PhysicsLODGroup?.PhysicsLOD2,
					fragment.PhysicsLODGroup?.PhysicsLOD3
				};
				foreach (FragPhysicsLOD fragPhysicsLOD in array)
				{
					if (fragPhysicsLOD == null)
					{
						continue;
					}
					list.Add(fragPhysicsLOD.Bound);
					list.Add(fragPhysicsLOD.Archetype1?.Bound);
					list.Add(fragPhysicsLOD.Archetype2?.Bound);
					FragPhysTypeChild[] array2 = fragPhysicsLOD.Children?.data_items ?? Array.Empty<FragPhysTypeChild>();
					foreach (FragPhysTypeChild fragPhysTypeChild in array2)
					{
						if (fragPhysTypeChild?.Drawable1 != null)
						{
							list2.Add(fragPhysTypeChild.Drawable1);
							list.Add(fragPhysTypeChild.Drawable1.Bound);
						}
					}
				}
			}
			else
			{
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(rsc);
				if (ydrFile.Drawable == null)
				{
					return null;
				}
				list2.Add(ydrFile.Drawable);
				list.Add(ydrFile.Drawable.Bound);
			}
			CoverModelStats coverModelStats = new CoverModelStats();
			bool flag = true;
			List<Texture> list3 = new List<Texture>();
			SortedSet<string> sortedSet = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (DrawableBase item in list2.Distinct())
			{
				if (flag)
				{
					Vector3 vector = item.BoundingBoxMax - item.BoundingBoxMin;
					if (vector.X > 0f && (double)vector.X < 10000.0)
					{
						coverModelStats.SizeX = vector.X;
						coverModelStats.SizeY = vector.Y;
						coverModelStats.SizeZ = vector.Z;
					}
				}
				ShaderFX[] array3 = item.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
				foreach (ShaderFX shaderFX in array3)
				{
					if (shaderFX == null || !IsAlphaShader(shaderFX))
					{
						continue;
					}
					ShaderParameter[] array4 = shaderFX.ParametersList?.Parameters ?? Array.Empty<ShaderParameter>();
					for (int j = 0; j < array4.Length; j++)
					{
						if (array4[j]?.Data is TextureBase textureBase && !string.IsNullOrEmpty(textureBase.Name))
						{
							hashSet.Add(textureBase.Name);
						}
					}
				}
				DrawableModelsBlock drawableModels = item.DrawableModels;
				int num = Verts(drawableModels?.High);
				int num2 = Verts(drawableModels?.Med);
				int num3 = Verts(drawableModels?.Low);
				int num4 = Verts(drawableModels?.VLow);
				int num5;
				if (num > 0)
				{
					num5 = num;
				}
				else if (num2 > 0)
				{
					num5 = num2;
				}
				else
				{
					num5 = ((num3 > 0) ? num3 : num4);
				}
				coverModelStats.TopVerts += num5;
				coverModelStats.TotalVerts += num + num2 + num3 + num4;
				if (flag)
				{
					coverModelStats.NoHigh = num == 0 && num5 > 0;
					coverModelStats.LodDistHigh = item.LodDistHigh;
					flag = false;
				}
				list3.AddRange((item.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>()).Where((Texture t) => t != null));
				array3 = item.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
				foreach (ShaderFX shaderFX2 in array3)
				{
					if (shaderFX2 != null)
					{
						sortedSet.Add(shaderFX2.Name.ToString());
					}
				}
			}
			coverModelStats.Textures = TexStats(list3);
			coverModelStats.SeeThrough = coverModelStats.Textures.Clear.Where(hashSet.Contains).ToList();
			coverModelStats.Shaders = sortedSet.ToList();
			HashSet<Bounds> seen = new HashSet<Bounds>(ReferenceEqualityComparer.Instance);
			List<(Vector3, Vector3)> boxes = new List<(Vector3, Vector3)>();
			foreach (Bounds item2 in list)
			{
				coverModelStats.CollisionPrims += Collision(item2, seen, 0, boxes);
			}
			coverModelStats.CollisionVolume = UnionVolume(boxes);
			return coverModelStats;
		}
		catch
		{
			return null;
		}
		static int Verts(DrawableModel[]? ms)
		{
			return ms?.Sum((DrawableModel x) => (x?.Geometries?.Sum((DrawableGeometry g) => g?.VerticesCount ?? 0)).GetValueOrDefault()) ?? 0;
		}
	}

	public static CoverTexStats? MeasureTxd(byte[] rsc)
	{
		try
		{
			YtdFile ytdFile = new YtdFile();
			ytdFile.Load(rsc);
			return TexStats((ytdFile.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>()).Where((Texture t) => t != null));
		}
		catch
		{
			return null;
		}
	}

	internal static bool IsDiffuseName(string? name)
	{
		string text = (name ?? "").ToLowerInvariant();
		if (!text.EndsWith("_n") && !text.EndsWith("_nm") && !text.EndsWith("_nrm") && !text.EndsWith("_normal") && !text.EndsWith("_s") && !text.EndsWith("_spec") && !text.EndsWith("_sp") && !text.EndsWith("_mask") && !text.Contains("_n_"))
		{
			return !text.Contains("normal");
		}
		return false;
	}

	internal static bool IsAlphaShader(ShaderFX sh)
	{
		byte renderBucket = sh.RenderBucket;
		if ((renderBucket != 1 && renderBucket != 3) || 1 == 0)
		{
			return false;
		}
		return !(sh.Name.ToString() ?? "").Contains("glass", StringComparison.OrdinalIgnoreCase);
	}

	internal static CoverTexStats TexStats(IEnumerable<Texture> textures)
	{
		CoverTexStats coverTexStats = new CoverTexStats();
		bool flag = true;
		foreach (Texture texture in textures)
		{
			coverTexStats.Count++;
			coverTexStats.MaxSide = Math.Max(coverTexStats.MaxSide, Math.Max(texture.Width, texture.Height));
			if (IsDiffuseName(texture.Name))
			{
				coverTexStats.Diffuse++;
				var (flag2, flag3) = Pixels(texture);
				if (!flag2)
				{
					flag = false;
				}
				if (flag3)
				{
					coverTexStats.Clear.Add(texture.Name ?? "");
				}
			}
		}
		coverTexStats.Flat = (coverTexStats.Diffuse > 0) & flag;
		return coverTexStats;
	}

	private static (bool flat, bool transparent) Pixels(Texture t)
	{
		bool flag = t.Width <= 16 && t.Height <= 16;
		try
		{
			int i;
			for (i = 0; i + 1 < Math.Max(1, (int)t.Levels) && Math.Max(t.Width >> i, t.Height >> i) > 64; i++)
			{
			}
			byte[] pixels = DDSIO.GetPixels(t, i);
			if (pixels == null || pixels.Length < 4)
			{
				return (flat: flag, transparent: false);
			}
			int num = pixels.Length / 4;
			int num2 = 0;
			int num3 = 255;
			int num4 = 255;
			int num5 = 255;
			int num6 = 0;
			int num7 = 0;
			int num8 = 0;
			for (int j = 0; j < num; j++)
			{
				int num9 = pixels[j * 4];
				int num10 = pixels[j * 4 + 1];
				int num11 = pixels[j * 4 + 2];
				if (pixels[j * 4 + 3] < 16)
				{
					num2++;
					continue;
				}
				if (num9 < num3)
				{
					num3 = num9;
				}
				if (num9 > num6)
				{
					num6 = num9;
				}
				if (num10 < num4)
				{
					num4 = num10;
				}
				if (num10 > num7)
				{
					num7 = num10;
				}
				if (num11 < num5)
				{
					num5 = num11;
				}
				if (num11 > num8)
				{
					num8 = num11;
				}
			}
			bool flag2 = num2 == num || (num6 - num3 <= 12 && num7 - num4 <= 12 && num8 - num5 <= 12);
			return (flat: flag | flag2, transparent: (double)num2 >= (double)num * 0.9);
		}
		catch
		{
			return (flat: flag, transparent: false);
		}
	}

	private static int Collision(Bounds? b, HashSet<Bounds> seen, int depth, List<(Vector3 mn, Vector3 mx)> boxes)
	{
		if (b == null || depth > 8 || !seen.Add(b))
		{
			return 0;
		}
		int num2;
		if (!(b is BoundComposite boundComposite))
		{
			if (b is BoundGeometry { Polygons: var polygons } boundGeometry)
			{
				int num = polygons?.Length ?? 0;
				if (num > 0)
				{
					boxes.Add((boundGeometry.BoxMin, boundGeometry.BoxMax));
				}
				return num;
			}
			Vector3 vector = b.BoxMax - b.BoxMin;
			if (!(vector.X > 0.001f) || !(vector.Y > 0.001f) || !(vector.Z > 0.001f))
			{
				num2 = ((b.SphereRadius > 0.001f) ? 1 : 0);
				if (num2 == 0)
				{
					goto IL_01c7;
				}
			}
			else
			{
				num2 = 1;
			}
			boxes.Add((b.BoxMin, b.BoxMax));
			goto IL_01c7;
		}
		int num3 = 0;
		Bounds[] array = boundComposite.Children?.data_items ?? Array.Empty<Bounds>();
		for (int i = 0; i < array.Length; i++)
		{
			List<(Vector3, Vector3)> list = new List<(Vector3, Vector3)>();
			int num4 = Collision(array[i], seen, depth + 1, list);
			if (num4 != 0)
			{
				num3 += num4;
				AABB_s[] childrenBoundingBoxes = boundComposite.ChildrenBoundingBoxes;
				if (childrenBoundingBoxes != null && i < childrenBoundingBoxes.Length)
				{
					boxes.Add((new Vector3(childrenBoundingBoxes[i].Min.X, childrenBoundingBoxes[i].Min.Y, childrenBoundingBoxes[i].Min.Z), new Vector3(childrenBoundingBoxes[i].Max.X, childrenBoundingBoxes[i].Max.Y, childrenBoundingBoxes[i].Max.Z)));
				}
				else
				{
					boxes.AddRange(list);
				}
			}
		}
		return num3;
		IL_01c7:
		return (num2 != 0) ? 1 : 0;
	}

	internal static float UnionVolume(IReadOnlyList<(Vector3 mn, Vector3 mx)> boxes)
	{
		List<(Vector3, Vector3)> list = boxes.Where(((Vector3 mn, Vector3 mx) b) => b.mx.X > b.mn.X && b.mx.Y > b.mn.Y && b.mx.Z > b.mn.Z && (double)(b.mx.X - b.mn.X) < 1000.0 && (double)(b.mx.Y - b.mn.Y) < 1000.0 && (double)(b.mx.Z - b.mn.Z) < 1000.0).ToList();
		if (list.Count == 0)
		{
			return 0f;
		}
		float num = list.Min(((Vector3 mn, Vector3 mx) b) => b.mn.X);
		float num2 = list.Min(((Vector3 mn, Vector3 mx) b) => b.mn.Y);
		float num3 = list.Min(((Vector3 mn, Vector3 mx) b) => b.mn.Z);
		float num4 = list.Max(((Vector3 mn, Vector3 mx) b) => b.mx.X);
		float num5 = list.Max(((Vector3 mn, Vector3 mx) b) => b.mx.Y);
		float num6 = list.Max(((Vector3 mn, Vector3 mx) b) => b.mx.Z);
		double num7 = (double)(num4 - num) * (double)(num5 - num2) * (double)(num6 - num3);
		float num8 = (float)Math.Max(0.05, Math.Cbrt(num7 / 4000000.0));
		int num9 = Math.Max(1, (int)Math.Ceiling((num4 - num) / num8));
		int num10 = Math.Max(1, (int)Math.Ceiling((num5 - num2) / num8));
		int num11 = Math.Max(1, (int)Math.Ceiling((num6 - num3) / num8));
		bool[] array = new bool[(long)num9 * (long)num10 * num11];
		long num12 = 0L;
		foreach (var item3 in list)
		{
			Vector3 item = item3.Item1;
			Vector3 item2 = item3.Item2;
			int num13 = (int)((item.X - num) / num8);
			int num14 = Math.Min(num9 - 1, (int)Math.Ceiling((item2.X - num) / num8) - 1);
			int num15 = (int)((item.Y - num2) / num8);
			int num16 = Math.Min(num10 - 1, (int)Math.Ceiling((item2.Y - num2) / num8) - 1);
			int num17 = (int)((item.Z - num3) / num8);
			int num18 = Math.Min(num11 - 1, (int)Math.Ceiling((item2.Z - num3) / num8) - 1);
			for (int num19 = num13; num19 <= num14; num19++)
			{
				for (int num20 = num15; num20 <= num16; num20++)
				{
					for (int num21 = num17; num21 <= num18; num21++)
					{
						long num22 = ((long)num19 * (long)num10 + num20) * num11 + num21;
						if (!array[num22])
						{
							array[num22] = true;
							num12++;
						}
					}
				}
			}
		}
		return (float)((double)num12 * (double)num8 * (double)num8 * (double)num8);
	}

	public static List<string> Judge(CoverArchetype a, CoverModelStats s, CoverModelStats? vanilla = null)
	{
		List<string> list = new List<string>();
		int num = vanilla?.TopVerts ?? a.VanillaTopVerts;
		int num2 = vanilla?.CollisionPrims ?? a.VanillaCollisionPrims;
		if (s.TopVerts == 0)
		{
			list.Add("removed");
			return list;
		}
		if (num2 > 0 && s.CollisionPrims == 0)
		{
			list.Add("no_collision");
		}
		else
		{
			float num3 = vanilla?.CollisionVolume ?? a.VanillaCollisionVolume;
			if (num3 >= 0.2f && (double)s.CollisionVolume < (double)num3 * 0.6)
			{
				list.Add("collision_cut");
			}
		}
		if (s.SeeThrough.Count > 0 && (vanilla == null || vanilla.SeeThrough.Count == 0))
		{
			list.Add("transparent");
		}
		if (num > 0 && (double)s.TopVerts <= (double)num * 0.35)
		{
			list.Add("simplified");
		}
		if (s.Textures.Flat && (vanilla == null || !vanilla.Textures.Flat))
		{
			list.Add("no_texture");
		}
		return list;
	}

	public static List<string> JudgeTxd(CoverTexStats t, CoverTexStats? vanilla = null)
	{
		List<string> list = new List<string>();
		if (t.Flat && (vanilla == null || !vanilla.Flat))
		{
			list.Add("no_texture");
		}
		return list;
	}

	public static bool IsRisk(IEnumerable<string> how)
	{
		return how.Any((string h) =>
		{
			switch (h)
			{
			case "removed":
			case "no_collision":
			case "collision_cut":
			case "transparent":
				return true;
			default:
				return false;
			}
		});
	}

	public static List<CoverArchetype>? MissingFromYtyp(string fileName, byte[] data)
	{
		string stem = Path.GetFileNameWithoutExtension(fileName);
		List<CoverArchetype> list = Archetypes.Values.Where((CoverArchetype a) => a.Ytyp.Equals(stem, StringComparison.OrdinalIgnoreCase)).ToList();
		if (list.Count == 0)
		{
			return new List<CoverArchetype>();
		}
		HashSet<uint> have = new HashSet<uint>();
		try
		{
			YtypFile ytypFile = new YtypFile();
			ytypFile.Load(data);
			Archetype[] array = ytypFile.AllArchetypes ?? Array.Empty<Archetype>();
			foreach (Archetype archetype in array)
			{
				if (archetype._BaseArchetypeDef.name.Hash != 0)
				{
					have.Add(archetype._BaseArchetypeDef.name.Hash);
				}
			}
			if (have.Count == 0)
			{
				return null;
			}
		}
		catch
		{
			return null;
		}
		return list.Where((CoverArchetype a) => !have.Contains(JenkHash.GenHash(a.Name.ToLowerInvariant()))).ToList();
	}

	public static CoverRiskInfo ScanPatch(IReadOnlyList<PatchAction> actions, Func<PatchAction, Stream?> openPatchFile, byte[]? contentXml, byte[]? imagesMeta, Collector? collector = null, Func<string, bool>? wantArchive = null, Func<string, CoverModelStats?>? vanilla = null)
	{
		Collector collector2 = collector ?? new Collector();
		HashSet<string> registered = OverlayModDetector.RegisteredRpfPaths(contentXml, imagesMeta);
		foreach (PatchAction action in actions)
		{
			if (action.Type == ActionType.Delete || string.IsNullOrWhiteSpace(action.TargetPath))
			{
				continue;
			}
			string text = action.TargetPath.Replace('\\', '/').TrimStart('/');
			string fileName = Path.GetFileName(text);
			int num = text.IndexOf(".rpf/", StringComparison.OrdinalIgnoreCase);
			bool flag = fileName.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) && (num < 0 || action.IsWholeReplaceNestedRpf);
			string path = ((num < 0) ? text : text.Substring(0, num + 4));
			if ((num < 0 && !flag) || !OverlayModDetector.GameLoads(path, registered))
			{
				continue;
			}
			if (!flag)
			{
				if (collector2.Wants(fileName))
				{
					byte[] array = ReadAll(action, openPatchFile, collector2.Errors, text);
					if (array != null)
					{
						collector2.File(text.Substring(0, text.Length - fileName.Length - 1), fileName, array, sanitized: false, vanilla);
					}
				}
			}
			else
			{
				if (wantArchive != null && !wantArchive(text))
				{
					continue;
				}
				bool sanitized = action.Type == ActionType.Import && !action.PreserveAsIs;
				Stream stream = null;
				try
				{
					stream = openPatchFile(action);
				}
				catch (Exception ex)
				{
					collector2.Errors.Add($"{text}: не открылся ({ex.GetType().Name}: {ex.Message})");
				}
				if (stream == null)
				{
					collector2.Errors.Add(text + ": нет в патче");
					continue;
				}
				using (stream)
				{
					ScanArchive(stream, fileName, text, sanitized, collector2, vanilla, 0);
				}
			}
		}
		return collector2.Result();
	}

	public static CoverRiskInfo? ScanWorkDir(string workDir, Collector? collector = null)
	{
		string path = Path.Combine(workDir, "manifest.json");
		if (!File.Exists(path))
		{
			return null;
		}
		DiffManifest manifest = JsonSerializer.Deserialize<DiffManifest>(File.ReadAllText(path), new JsonSerializerOptions
		{
			PropertyNameCaseInsensitive = true,
			Converters = { (JsonConverter)new JsonStringEnumConverter() }
		});
		if (manifest == null)
		{
			return null;
		}
		return ScanPatch(manifest.Actions, Open, Read("content.xml"), Read("common/data/levels/gta5/images.meta"), collector);
		Stream? Open(PatchAction a)
		{
			string text = (a.TargetPath ?? "").Replace('\\', '/').TrimStart('/');
			string path2 = Path.Combine(workDir, "patch_files", text.Replace('/', Path.DirectorySeparatorChar));
			if (!File.Exists(path2) && !string.IsNullOrEmpty(a.SourcePath))
			{
				path2 = Path.Combine(workDir, a.SourcePath.Replace('/', Path.DirectorySeparatorChar));
			}
			if (!File.Exists(path2))
			{
				return null;
			}
			return new FileStream(path2, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
		}
		byte[]? Read(string target)
		{
			PatchAction patchAction = manifest.Actions.FirstOrDefault((PatchAction x) => x.Type != ActionType.Delete && (x.TargetPath ?? "").Replace('\\', '/').TrimStart('/').Equals(target, StringComparison.OrdinalIgnoreCase));
			if (patchAction == null)
			{
				return null;
			}
			using Stream stream = Open(patchAction);
			if (stream != null)
			{
				using MemoryStream memoryStream = new MemoryStream();
				stream.CopyTo(memoryStream);
				return memoryStream.ToArray();
			}
			return null;
		}
	}

	internal static void ScanArchive(Stream s, string name, string where, bool sanitized, Collector c, Func<string, CoverModelStats?>? vanilla, int depth)
	{
		if (depth > 4)
		{
			return;
		}
		Stream stream = s;
		MemoryStream memoryStream = null;
		try
		{
			if (!s.CanSeek)
			{
				memoryStream = new MemoryStream();
				s.CopyTo(memoryStream);
				memoryStream.Position = 0L;
				stream = memoryStream;
			}
			byte[] array = new byte[16];
			stream.Position = 0L;
			if (stream.Read(array, 0, 16) < 16 || BitConverter.ToUInt32(array, 0) != 1380992567)
			{
				return;
			}
			byte[] array2 = (byte[])array.Clone();
			if (!ReduxShipsScanner.NormalizeHeader(array2))
			{
				c.Errors.Add(where + ": архив со сдвигом имён, укрытия не проверены");
				return;
			}
			if (!array2.AsSpan().SequenceEqual(array))
			{
				byte[] array3 = new byte[stream.Length];
				stream.Position = 0L;
				stream.ReadExactly(array3, 0, array3.Length);
				Buffer.BlockCopy(array2, 0, array3, 0, 16);
				memoryStream?.Dispose();
				memoryStream = new MemoryStream(array3, writable: false);
				stream = memoryStream;
			}
			stream.Position = 0L;
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, name, leaveOpen: true);
			Walk(rageArchiveWrapper.Root, where, sanitized, c, vanilla, depth);
		}
		catch (Exception ex)
		{
			c.Errors.Add($"{where}: не читается ({ex.GetType().Name}: {ex.Message})");
		}
		finally
		{
			memoryStream?.Dispose();
		}
	}

	private static void Walk(IArchiveDirectory dir, string where, bool sanitized, Collector c, Func<string, CoverModelStats?>? vanilla, int depth)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			string text = archiveFile.Name ?? "";
			if (text.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				try
				{
					using MemoryStream s = new MemoryStream(RpfRealBytes.Get(archiveFile), writable: false);
					ScanArchive(s, text, where + "/" + text, sanitized: false, c, vanilla, depth + 1);
				}
				catch (Exception ex)
				{
					c.Errors.Add($"{where}/{text}: вложенный не читается ({ex.GetType().Name})");
				}
			}
			else if (c.Wants(text))
			{
				try
				{
					c.File(where, text, RpfRealBytes.Get(archiveFile), sanitized, vanilla);
				}
				catch (Exception ex2)
				{
					c.Errors.Add($"{where}/{text}: не читается ({ex2.GetType().Name}: {ex2.Message})");
				}
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		for (int i = 0; i < directories.Length; i++)
		{
			Walk(directories[i], where, sanitized, c, vanilla, depth);
		}
	}

	private static byte[]? ReadAll(PatchAction a, Func<PatchAction, Stream?> open, List<string> errors, string path)
	{
		try
		{
			using Stream stream = open(a);
			if (stream == null)
			{
				errors.Add(path + ": нет в патче");
				return null;
			}
			using MemoryStream memoryStream = new MemoryStream();
			stream.CopyTo(memoryStream);
			return memoryStream.ToArray();
		}
		catch (Exception ex)
		{
			errors.Add($"{path}: не прочитан ({ex.GetType().Name}: {ex.Message})");
			return null;
		}
	}
}
