using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services.Arena;
using SharpDX;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingLampBuilder
{
	public sealed class Result
	{
		public byte[] Rpf { get; set; } = Array.Empty<byte>();

		public List<string> Files { get; } = new List<string>();

		public List<string> Warnings { get; } = new List<string>();

		public int Lights { get; set; }

		public int Models { get; set; }
	}

	public sealed class Marker
	{
		[JsonPropertyName("distantOff")]
		public bool DistantOff { get; set; }
	}

	public const uint FlagDrawVolume = 4096u;

	public const string LampsYtyp = "v_traffic_lights.ytyp";

	public const string MarkerFile = "miami_lamps.json";

	public static LampRecipe Parse(string json)
	{
		return LampRecipeGuard.Normalize(JsonSerializer.Deserialize<LampRecipe>(json, new JsonSerializerOptions
		{
			PropertyNameCaseInsensitive = true
		}) ?? new LampRecipe());
	}

	public static Marker? ReadMarker(IReadOnlyDictionary<string, byte[]> files)
	{
		foreach (var (path, array2) in files)
		{
			if (Path.GetFileName(path).Equals("miami_lamps.json", StringComparison.OrdinalIgnoreCase))
			{
				try
				{
					return JsonSerializer.Deserialize<Marker>(array2);
				}
				catch
				{
					return null;
				}
			}
		}
		return null;
	}

	public static Result Build(string coreDir, LampRecipe r, Func<string, byte[]?> image, string? gameDir = null, string? baseDir = null)
	{
		Result result = new Result();
		string text = Path.Combine(Path.GetTempPath(), "mg_lamps_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			List<string> dirs = (from d in new string[3] { baseDir, gameDir, coreDir }
				where !string.IsNullOrEmpty(d)
				select (d)).ToList();
			List<string> list = LampFamilies.FilesOf(r.Groups).ToList();
			List<string> models = r.Models;
			if (models != null && models.Count > 0)
			{
				HashSet<string> pick = new HashSet<string>(r.Models, StringComparer.OrdinalIgnoreCase);
				list = list.Where((string f) => pick.Contains(Path.GetFileNameWithoutExtension(f))).ToList();
			}
			Dictionary<string, List<(LightAttributes, global::System.Numerics.Vector3, global::System.Numerics.Vector3)>> dictionary = new Dictionary<string, List<(LightAttributes, global::System.Numerics.Vector3, global::System.Numerics.Vector3)>>(StringComparer.OrdinalIgnoreCase);
			bool flag = LampTune.TouchesLights(r);
			List<string> list2 = new List<string>();
			foreach (string item6 in list)
			{
				string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(item6);
				string text2 = Find(item6);
				if (text2 == null)
				{
					list2.Add(fileNameWithoutExtension);
					continue;
				}
				bool flag2 = item6.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase);
				YftFile yftFile = null;
				YdrFile ydrFile = null;
				LightAttributes[] array;
				Bone[] array2;
				if (flag2)
				{
					ydrFile = new YdrFile();
					ydrFile.Load(File.ReadAllBytes(text2));
					array = ydrFile.Drawable?.LightAttributes?.data_items;
					array2 = ydrFile.Drawable?.Skeleton?.Bones?.Items;
				}
				else
				{
					yftFile = new YftFile();
					yftFile.Load(File.ReadAllBytes(text2));
					array = yftFile.Fragment?.LightAttributes?.data_items;
					array2 = yftFile.Fragment?.Drawable?.Skeleton?.Bones?.Items;
				}
				if (array == null || array.Length == 0)
				{
					continue;
				}
				List<(LightAttributes, global::System.Numerics.Vector3, global::System.Numerics.Vector3)> list3 = new List<(LightAttributes, global::System.Numerics.Vector3, global::System.Numerics.Vector3)>();
				LightAttributes[] array3 = array;
				foreach (LightAttributes l in array3)
				{
					if (flag)
					{
						LampTune.Apply(l, fileNameWithoutExtension, r);
					}
					Bone bone = array2?.FirstOrDefault((Bone b) => b.Tag == l.BoneId);
					global::System.Numerics.Vector3 vector = new global::System.Numerics.Vector3(l.Position.X, l.Position.Y, l.Position.Z);
					global::System.Numerics.Vector3 vector2 = new global::System.Numerics.Vector3(l.Direction.X, l.Direction.Y, l.Direction.Z);
					if (bone != null)
					{
						Matrix absTransform = bone.AbsTransform;
						Matrix4x4 matrix = new Matrix4x4(absTransform.M11, absTransform.M12, absTransform.M13, absTransform.M14, absTransform.M21, absTransform.M22, absTransform.M23, absTransform.M24, absTransform.M31, absTransform.M32, absTransform.M33, absTransform.M34, absTransform.M41, absTransform.M42, absTransform.M43, absTransform.M44);
						vector = global::System.Numerics.Vector3.Transform(vector, matrix);
						vector2 = global::System.Numerics.Vector3.TransformNormal(vector2, matrix);
					}
					list3.Add((l, vector, vector2));
					result.Lights++;
				}
				dictionary[fileNameWithoutExtension] = list3;
				bool flag3 = false;
				(byte, byte, byte)? tuple = (r.Off ? new (byte, byte, byte)?((24, 24, 24)) : LampTune.ColorFor(r, LampFamilies.GroupOf(fileNameWithoutExtension), fileNameWithoutExtension));
				if (tuple.HasValue)
				{
					(byte, byte, byte) valueOrDefault = tuple.GetValueOrDefault();
					flag3 = LampGlass.Tint(flag2 ? ((DrawableBase)ydrFile.Drawable) : ((DrawableBase)(yftFile.Fragment?.Drawable)), valueOrDefault) > 0;
				}
				bool flag4 = r.Model != null && r.Model.Target.Equals(fileNameWithoutExtension, StringComparison.OrdinalIgnoreCase);
				if (((flag | flag3) || FromBase(text2)) && !flag4)
				{
					File.WriteAllBytes(Path.Combine(text, item6), flag2 ? ydrFile.Save() : yftFile.Save());
					result.Files.Add(item6);
				}
			}
			if (list2.Count > 0)
			{
				result.Warnings.Add("моделей нет в основе: " + string.Join(", ", list2.Take(10)));
			}
			result.Models = dictionary.Count;
			string text3 = null;
			global::System.Numerics.Vector3 min = default;
			global::System.Numerics.Vector3 max = default;
			LampModel model = r.Model;
			if (model != null && !string.IsNullOrEmpty(model.Mesh) && dictionary.TryGetValue(model.Target, out var value))
			{
				try
				{
					ArenaBuilder.ModelMesh mesh = ArenaBuilder.ReadModelMesh(image(model.Mesh) ?? throw new InvalidDataException("нет сетки своей модели"));
					(global::System.Numerics.Vector3 p, global::System.Numerics.Quaternion q, global::System.Numerics.Vector3 s) tuple2 = ArenaBuilder.ReadOffset(model.Offset);
					(byte[] ydr, global::System.Numerics.Vector3 min, global::System.Numerics.Vector3 max) tuple3 = ArenaBuilder.ModelYdr(p: tuple2.p, q: tuple2.q, s: tuple2.s, mesh: mesh, name: model.Target, textures: model.Textures, image: image, decal: false, maxTex: 2048u, twoSided: true);
					byte[] item = tuple3.ydr;
					global::System.Numerics.Vector3 item2 = tuple3.min;
					global::System.Numerics.Vector3 item3 = tuple3.max;
					YdrFile ydrFile2 = new YdrFile();
					ydrFile2.Load(item);
					if (ydrFile2.Drawable != null)
					{
						LightAttributes[] data_items = value.Select(((LightAttributes l, global::System.Numerics.Vector3 pos, global::System.Numerics.Vector3 dir) x) =>
						{
							LightAttributes item5 = x.l;
							item5.BoneId = 0;
							item5.Position = new SharpDX.Vector3(x.pos.X, x.pos.Y, x.pos.Z);
							global::System.Numerics.Vector3 vector3 = ((x.dir.LengthSquared() > 1E-08f) ? global::System.Numerics.Vector3.Normalize(x.dir) : (-global::System.Numerics.Vector3.UnitZ));
							item5.Direction = new SharpDX.Vector3(vector3.X, vector3.Y, vector3.Z);
							return item5;
						}).ToArray();
						ydrFile2.Drawable.LightAttributes = new ResourceSimpleList64<LightAttributes>
						{
							data_items = data_items
						};
						File.WriteAllBytes(Path.Combine(text, model.Target + ".ydr"), ydrFile2.Save());
						result.Files.Add(model.Target + ".ydr");
						text3 = model.Target;
						max = item3;
						min = item2;
					}
				}
				catch (Exception ex)
				{
					result.Warnings.Add("своя модель " + model.Target + ": " + ex.Message);
				}
			}
			string path = Find("v_traffic_lights.ytyp") ?? Path.Combine(coreDir, "v_traffic_lights.ytyp");
			string text4 = ((r.Particles != null) ? "mg_lamp_fx" : r.Fx?.Trim());
			if ((!string.IsNullOrWhiteSpace(text4) || text3 != null || FromBase(path)) && File.Exists(path))
			{
				YtypFile ytypFile = new YtypFile();
				ytypFile.Load(File.ReadAllBytes(path));
				int num2 = 0;
				Dictionary<uint, string> dictionary2 = dictionary.Keys.ToDictionary((string k) => JenkHash.GenHash(k.ToLowerInvariant()), (string k) => k.ToLowerInvariant());
				Archetype[] array4 = ytypFile.AllArchetypes ?? Array.Empty<Archetype>();
				foreach (Archetype archetype in array4)
				{
					if (!dictionary2.TryGetValue(archetype.Hash, out var value2) || !dictionary.TryGetValue(value2, out var value3) || value3.Count == 0)
					{
						continue;
					}
					if (!string.IsNullOrWhiteSpace(text4))
					{
						List<MetaWrapper> list4 = (archetype.Extensions ?? Array.Empty<MetaWrapper>()).ToList();
						foreach (var item7 in value3)
						{
							global::System.Numerics.Vector3 item4 = item7.Item2;
							MCExtensionDefParticleEffect mCExtensionDefParticleEffect = new MCExtensionDefParticleEffect
							{
								fxName = text4
							};
							CExtensionDefParticleEffect data = mCExtensionDefParticleEffect._Data;
							data.name = JenkHash.GenHash("miami_lamp_fx");
							data.offsetPosition = new SharpDX.Vector3(item4.X, item4.Y, item4.Z - 0.35f);
							data.offsetRotation = new SharpDX.Vector4(0f, 0f, 0f, 1f);
							data.fxType = 0;
							data.boneTag = -1;
							data.scale = ((r.Particles != null) ? 1f : ((float)Math.Clamp(r.FxScale, 0.2, 4.0)));
							data.probability = 100;
							data.flags = 4;
							data.color = 0u;
							mCExtensionDefParticleEffect._Data = data;
							list4.Add(mCExtensionDefParticleEffect);
							num2++;
						}
						archetype.Extensions = list4.ToArray();
						CBaseArchetypeDef baseArchetypeDef = archetype._BaseArchetypeDef;
						Array_StructurePointer extensions = baseArchetypeDef.extensions;
						extensions.Count1 = (ushort)list4.Count;
						extensions.Count2 = (ushort)list4.Count;
						baseArchetypeDef.extensions = extensions;
						archetype._BaseArchetypeDef = baseArchetypeDef;
					}
					if (text3 != null && value2 == text3.ToLowerInvariant())
					{
						CBaseArchetypeDef bd = archetype._BaseArchetypeDef;
						bd.assetType = rage__fwArchetypeDef__eAssetType.ASSET_TYPE_DRAWABLE;
						bd.physicsDictionary = 0u;
						UnionBounds(ref bd, min, max);
						archetype._BaseArchetypeDef = bd;
					}
				}
				File.WriteAllBytes(Path.Combine(text, "v_traffic_lights.ytyp"), ytypFile.Save());
				result.Files.Add("v_traffic_lights.ytyp");
				if (num2 == 0 && !string.IsNullOrWhiteSpace(text4))
				{
					result.Warnings.Add("эффект не встал ни на один фонарь");
				}
			}
			MappingStickers.Graft(r.Stickers, coreDir, text, image, result.Files, result.Warnings);
			if (r.DistantOff && Directory.EnumerateFiles(text).Any())
			{
				File.WriteAllText(Path.Combine(text, "miami_lamps.json"), JsonSerializer.Serialize(new Marker
				{
					DistantOff = true
				}));
				result.Files.Add("miami_lamps.json");
			}
			if (!Directory.EnumerateFiles(text).Any())
			{
				throw new InvalidOperationException(Loc.T("error.arena.recipeNoChanges"));
			}
			result.Rpf = BigMapAnalyzer.RepackFolderToOpenRpf(text);
			return result;
			string? Find(string file)
			{
				return dirs.Select((string d) => Path.Combine(d, file)).FirstOrDefault(File.Exists);
			}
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
		bool FromBase(string text5)
		{
			if (baseDir != null)
			{
				return text5.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}
	}

	internal static void UnionBounds(ref CBaseArchetypeDef bd, global::System.Numerics.Vector3 min, global::System.Numerics.Vector3 max)
	{
		if (min.X <= max.X && min.Y <= max.Y && min.Z <= max.Z)
		{
			global::System.Numerics.Vector3 vector = global::System.Numerics.Vector3.Min(new global::System.Numerics.Vector3(bd.bbMin.X, bd.bbMin.Y, bd.bbMin.Z), min);
			global::System.Numerics.Vector3 vector2 = global::System.Numerics.Vector3.Max(new global::System.Numerics.Vector3(bd.bbMax.X, bd.bbMax.Y, bd.bbMax.Z), max);
			global::System.Numerics.Vector3 value = (vector + vector2) / 2f;
			global::System.Numerics.Vector3 value2 = new global::System.Numerics.Vector3(bd.bsCentre.X, bd.bsCentre.Y, bd.bsCentre.Z);
			float bsRadius = Math.Max((vector2 - vector).Length() / 2f, global::System.Numerics.Vector3.Distance(value, value2) + bd.bsRadius);
			bd.bbMin = new SharpDX.Vector3(vector.X, vector.Y, vector.Z);
			bd.bbMax = new SharpDX.Vector3(vector2.X, vector2.Y, vector2.Z);
			bd.bsCentre = new SharpDX.Vector3(value.X, value.Y, value.Z);
			bd.bsRadius = bsRadius;
		}
	}
}
