using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Json;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Arena;
using SharpDX;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingBaseBuilder
{
	public sealed class Result
	{
		public int Entities { get; set; }

		public int Archetypes { get; set; }

		public int Files { get; set; }

		public long FilesBytes { get; set; }

		public List<string> Missing { get; } = new List<string>();
	}

	public sealed class ArchetypeIndex
	{
		public readonly Dictionary<uint, (string ytyp, Archetype arch)> ByHash = new Dictionary<uint, (string, Archetype)>();

		public static ArchetypeIndex Build(VanillaGameIndex vi, Action<string> log)
		{
			ArchetypeIndex archetypeIndex = new ArchetypeIndex();
			int num = 0;
			foreach (VanillaGameIndex.Hit item in vi.Where((string x) => x.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase)))
			{
				try
				{
					YtypFile ytypFile = new YtypFile();
					ytypFile.Load(VanillaGameIndex.Data(item), item.Entry);
					Archetype[] array = ytypFile.AllArchetypes ?? Array.Empty<Archetype>();
					foreach (Archetype archetype in array)
					{
						archetypeIndex.ByHash[archetype.Hash] = (item.Entry.Name, archetype);
					}
					num++;
				}
				catch
				{
				}
			}
			log($"ytyp игры: {num}, архетипов {archetypeIndex.ByHash.Count}");
			return archetypeIndex;
		}
	}

	private sealed class Ent
	{
		public string A = "";

		public global::System.Numerics.Vector3 P;

		public global::System.Numerics.Quaternion Q = global::System.Numerics.Quaternion.Identity;

		public global::System.Numerics.Vector3 S = global::System.Numerics.Vector3.One;

		public string? Ymap;

		public uint Tint;

		public uint Flags;
	}

	public const string CoreSharedYtd = "core_shared.ytd";

	internal const long CoreParentMaxBytes = 12582912L;

	private static byte[]? SharedTexturesOf(Dictionary<string, byte[]> files, HashSet<string> coreFiles, List<string> dropped, Action<string> log)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string coreFile in coreFiles)
		{
			if (!files.TryGetValue(coreFile, out byte[] value))
			{
				continue;
			}
			try
			{
				DrawableBase drawableBase = null;
				Texture[] array;
				if (coreFile.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase))
				{
					YdrFile ydrFile = new YdrFile();
					ydrFile.Load(value);
					drawableBase = ydrFile.Drawable;
				}
				else if (coreFile.EndsWith(".yft", StringComparison.OrdinalIgnoreCase))
				{
					YftFile yftFile = new YftFile();
					yftFile.Load(value);
					drawableBase = yftFile.Fragment?.Drawable;
				}
				else if (coreFile.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
				{
					YtdFile ytdFile = new YtdFile();
					ytdFile.Load(value);
					array = ytdFile.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
					foreach (Texture texture in array)
					{
						if (texture != null && texture.Name != null)
						{
							hashSet2.Add(texture.Name);
						}
					}
				}
				if (drawableBase == null)
				{
					continue;
				}
				array = drawableBase.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>();
				foreach (Texture texture2 in array)
				{
					if (texture2 != null && texture2.Name != null)
					{
						hashSet2.Add(texture2.Name);
					}
				}
				ShaderFX[] array2 = drawableBase.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
				for (int i = 0; i < array2.Length; i++)
				{
					ShaderParameter[] array3 = array2[i]?.ParametersList?.Parameters ?? Array.Empty<ShaderParameter>();
					for (int j = 0; j < array3.Length; j++)
					{
						if (array3[j]?.Data is TextureBase textureBase && !string.IsNullOrEmpty(textureBase.Name))
						{
							hashSet.Add(textureBase.Name);
						}
					}
				}
			}
			catch
			{
			}
		}
		hashSet.ExceptWith(hashSet2);
		if (hashSet.Count == 0)
		{
			return null;
		}
		Dictionary<string, Texture> dictionary = new Dictionary<string, Texture>(StringComparer.OrdinalIgnoreCase);
		foreach (string item in dropped)
		{
			string[] array4 = new string[2]
			{
				item + "+hi.ytd",
				item + ".ytd"
			};
			foreach (string key in array4)
			{
				if (!files.TryGetValue(key, out byte[] value2))
				{
					continue;
				}
				YtdFile ytdFile2 = new YtdFile();
				ytdFile2.Load(value2);
				Texture[] array = ytdFile2.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
				foreach (Texture texture3 in array)
				{
					if (texture3 != null && texture3.Name != null && hashSet.Contains(texture3.Name) && !dictionary.ContainsKey(texture3.Name))
					{
						dictionary[texture3.Name] = texture3;
					}
				}
			}
		}
		if (dictionary.Count == 0)
		{
			return null;
		}
		YtdFile ytdFile3 = new YtdFile();
		ytdFile3.TextureDict = new TextureDictionary();
		ytdFile3.TextureDict.BuildFromTextureList(dictionary.Values.ToList());
		byte[] array5 = ytdFile3.Save();
		log($"core: {"core_shared.ytd"} - {dictionary.Count} текстур из общих словарей ({(double)array5.Length / 1048576.0:F1} МБ)");
		return array5;
	}

	public static Result Build(MappingLocation loc, VanillaGameIndex vi, ArchetypeIndex ai, string outDir, Action<string> log)
	{
		Result res = new Result();
		foreach (string item5 in loc.Core.Append(loc.Mlo ?? ""))
		{
			if (item5.Length > 0)
			{
				JenkIndex.Ensure(item5.ToLowerInvariant());
			}
		}
		string text = Path.Combine(outDir, "files");
		if (Directory.Exists(text))
		{
			Directory.Delete(text, recursive: true);
		}
		Directory.CreateDirectory(text);
		List<Ent> list = new List<Ent>();
		List<(string, global::System.Numerics.Vector3, global::System.Numerics.Quaternion)> list2 = new List<(string, global::System.Numerics.Vector3, global::System.Numerics.Quaternion)>();
		HashSet<uint> hashSet = new HashSet<uint>();
		HashSet<uint> hashSet2 = new HashSet<uint>();
		if (loc.View == "studio")
		{
			List<(string, float, float)> list3 = new List<(string, float, float)>();
			string[] core = loc.Core;
			foreach (string text2 in core)
			{
				uint num = JenkHash.GenHash(text2);
				if (ai.ByHash.TryGetValue(num, out (string, Archetype) value))
				{
					CBaseArchetypeDef baseArchetypeDef = value.Item2._BaseArchetypeDef;
					list3.Add((text2, Math.Max(1f, baseArchetypeDef.bbMax.X - baseArchetypeDef.bbMin.X), (baseArchetypeDef.bbMax.X + baseArchetypeDef.bbMin.X) / 2f));
					hashSet.Add(num);
				}
			}
			if (list3.Count <= 6)
			{
				float num2 = (0f - (list3.Sum(((string a, float w, float cx) tuple3) => tuple3.w) + 1.5f * (float)(list3.Count - 1))) / 2f;
				foreach (var (a, num3, num4) in list3)
				{
					list.Add(new Ent
					{
						A = a,
						P = new global::System.Numerics.Vector3(num2 + num3 / 2f - num4, 0f, 0f)
					});
					num2 += num3 + 1.5f;
				}
			}
			else
			{
				int num5 = (int)Math.Ceiling(Math.Sqrt(list3.Count));
				float num6 = Math.Min(8f, list3.Max(((string a, float w, float cx) tuple3) => tuple3.w) + 2f);
				for (int num7 = 0; num7 < list3.Count; num7++)
				{
					(string, float, float) tuple2 = list3[num7];
					string item = tuple2.Item1;
					float item2 = tuple2.Item3;
					int num8 = num7 % num5;
					int num9 = num7 / num5;
					list.Add(new Ent
					{
						A = item,
						P = new global::System.Numerics.Vector3(((float)num8 - (float)(num5 - 1) / 2f) * num6 - item2, (float)num9 * num6, 0f)
					});
				}
			}
		}
		else
		{
			List<VanillaGameIndex.Hit> list4 = vi.Where((string n) => n.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase)).ToList();
			HashSet<string> hashSet3 = new HashSet<string>(list4.Select((VanillaGameIndex.Hit h) => h.Entry.Name), StringComparer.OrdinalIgnoreCase);
			int num10 = 0;
			foreach (VanillaGameIndex.Hit item6 in list4)
			{
				string name = item6.Entry.Name;
				if (hashSet3.Contains("hei_" + name))
				{
					continue;
				}
				if (!name.StartsWith("lr_", StringComparison.OrdinalIgnoreCase))
				{
					string text3;
					if (!name.StartsWith("hei_", StringComparison.OrdinalIgnoreCase))
					{
						text3 = name;
					}
					else
					{
						string text4 = name;
						text3 = text4.Substring(4, text4.Length - 4);
					}
					if (hashSet3.Contains("lr_" + text3))
					{
						continue;
					}
				}
				YmapFile ymapFile;
				try
				{
					ymapFile = new YmapFile();
					ymapFile.Load(VanillaGameIndex.Data(item6), item6.Entry);
				}
				catch
				{
					continue;
				}
				num10++;
				CMapData cMapData = ymapFile._CMapData;
				global::System.Numerics.Vector3 emin = new global::System.Numerics.Vector3(cMapData.entitiesExtentsMin.X, cMapData.entitiesExtentsMin.Y, cMapData.entitiesExtentsMin.Z);
				global::System.Numerics.Vector3 emax = new global::System.Numerics.Vector3(cMapData.entitiesExtentsMax.X, cMapData.entitiesExtentsMax.Y, cMapData.entitiesExtentsMax.Z);
				if (!loc.Sites.Any((MappingSite s) => BoxSphere(emin, emax, s.Center, s.Radius + 60f)))
				{
					continue;
				}
				YmapEntityDef[] array = ymapFile.AllEntities ?? Array.Empty<YmapEntityDef>();
				foreach (YmapEntityDef obj2 in array)
				{
					CEntityDef cEntityDef = obj2._CEntityDef;
					global::System.Numerics.Vector3 p = new global::System.Numerics.Vector3(cEntityDef.position.X, cEntityDef.position.Y, cEntityDef.position.Z);
					uint hash = cEntityDef.archetypeName.Hash;
					if (obj2.MloInstance != null)
					{
						string a2 = vi.NameOfHash(hash);
						if (loc.Mlo != null && string.Equals(a2, loc.Mlo, StringComparison.OrdinalIgnoreCase))
						{
							list2.Add((loc.Mlo, p, new global::System.Numerics.Quaternion(cEntityDef.rotation.X, cEntityDef.rotation.Y, cEntityDef.rotation.Z, cEntityDef.rotation.W)));
						}
						continue;
					}
					rage__eLodType lodLevel = cEntityDef.lodLevel;
					bool flag = ((lodLevel == rage__eLodType.LODTYPES_DEPTH_HD || lodLevel == rage__eLodType.LODTYPES_DEPTH_ORPHANHD) ? true : false);
					if (!flag || !ai.ByHash.TryGetValue(hash, out (string, Archetype) value2) || loc.IsHiddenOutside(vi.NameOfHash(hash), name))
					{
						continue;
					}
					CBaseArchetypeDef baseArchetypeDef2 = value2.Item2._BaseArchetypeDef;
					float rad = baseArchetypeDef2.bsRadius * Math.Max(cEntityDef.scaleXY, cEntityDef.scaleZ);
					if (!loc.Sites.Any((MappingSite s) => global::System.Numerics.Vector3.Distance(p, s.Center) - rad <= s.Radius))
					{
						continue;
					}
					bool flag2 = loc.Core.Contains(vi.NameOfHash(hash), StringComparer.OrdinalIgnoreCase);
					if (!flag2 && cEntityDef.priorityLevel != rage__ePriorityLevel.PRI_REQUIRED)
					{
						continue;
					}
					bool flag3 = loc.Sites.Any((MappingSite s) => s.EditRadius > 0f && Math.Sqrt((p.X - s.Center.X) * (p.X - s.Center.X) + (p.Y - s.Center.Y) * (p.Y - s.Center.Y)) <= (double)s.EditRadius);
					if (flag2 || flag3 || !(rad < 1.5f))
					{
						if (flag3)
						{
							hashSet2.Add(hash);
						}
						list.Add(new Ent
						{
							A = vi.NameOfHash(hash),
							P = p,
							Q = new global::System.Numerics.Quaternion(cEntityDef.rotation.X, cEntityDef.rotation.Y, cEntityDef.rotation.Z, cEntityDef.rotation.W),
							S = new global::System.Numerics.Vector3(cEntityDef.scaleXY, cEntityDef.scaleXY, cEntityDef.scaleZ),
							Ymap = name,
							Tint = cEntityDef.tintValue,
							Flags = cEntityDef.flags
						});
						hashSet.Add(hash);
					}
				}
			}
			log($"ymap просмотрено {num10}, сущностей места {list.Count}, интерьеров {list2.Count}");
			if (loc.ExtraArchetypes.Length != 0 && loc.Sites.Length != 0)
			{
				global::System.Numerics.Vector3 vector = loc.Sites[0].Center - new global::System.Numerics.Vector3(0f, 0f, 400f);
				int value3 = 0;
				foreach (string item7 in loc.ExtraArchetypes.Distinct(StringComparer.OrdinalIgnoreCase))
				{
					uint num11 = JenkHash.GenHash(item7.ToLowerInvariant());
					if (!ai.ByHash.TryGetValue(num11, out (string, Archetype) value4) || value4.Item2 is MloArchetype)
					{
						res.Missing.Add("каталог: " + item7);
						continue;
					}
					JenkIndex.Ensure(item7.ToLowerInvariant());
					list.Add(new Ent
					{
						A = vi.NameOfHash(num11),
						P = vector + new global::System.Numerics.Vector3((float)value3++ * 4f, 0f, 0f),
						Ymap = "mg_catalog"
					});
					hashSet.Add(num11);
				}
				log($"каталог: предметов {value3} из {loc.ExtraArchetypes.Length}");
			}
		}
		foreach (var item8 in list2)
		{
			string item3 = item8.Item1;
			if (!ai.ByHash.TryGetValue(JenkHash.GenHash(item3), out (string, Archetype) value5) || !(value5.Item2 is MloArchetype mloArchetype))
			{
				continue;
			}
			hashSet.Add(mloArchetype.Hash);
			MCEntityDef[] array2 = mloArchetype.entities ?? Array.Empty<MCEntityDef>();
			foreach (MCEntityDef mCEntityDef in array2)
			{
				hashSet.Add(mCEntityDef._Data.archetypeName.Hash);
			}
			MCMloEntitySet[] array3 = mloArchetype.entitySets ?? Array.Empty<MCMloEntitySet>();
			for (int i = 0; i < array3.Length; i++)
			{
				array2 = array3[i].Entities ?? Array.Empty<MCEntityDef>();
				foreach (MCEntityDef mCEntityDef2 in array2)
				{
					hashSet.Add(mCEntityDef2._Data.archetypeName.Hash);
				}
			}
		}
		Dictionary<string, string> parents = TxdParents(vi, log);
		Dictionary<string, byte[]> files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, string> needParents = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> coreFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "entities.json", "gtxd.meta" };
		bool coreArch = false;
		HashSet<string> coreParents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> coreDirect = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		HashSet<uint> hashSet4 = new HashSet<uint>();
		foreach (var item9 in list2)
		{
			string item4 = item9.Item1;
			if (!ai.ByHash.TryGetValue(JenkHash.GenHash(item4), out (string, Archetype) value6) || !(value6.Item2 is MloArchetype mloArchetype2))
			{
				continue;
			}
			hashSet4.Add(mloArchetype2.Hash);
			MCEntityDef[] array2 = mloArchetype2.entities ?? Array.Empty<MCEntityDef>();
			foreach (MCEntityDef mCEntityDef3 in array2)
			{
				hashSet4.Add(mCEntityDef3._Data.archetypeName.Hash);
			}
			MCMloEntitySet[] array3 = mloArchetype2.entitySets ?? Array.Empty<MCMloEntitySet>();
			for (int i = 0; i < array3.Length; i++)
			{
				array2 = array3[i].Entities ?? Array.Empty<MCEntityDef>();
				foreach (MCEntityDef mCEntityDef4 in array2)
				{
					hashSet4.Add(mCEntityDef4._Data.archetypeName.Hash);
				}
			}
		}
		foreach (uint item10 in hashSet)
		{
			uint ah = item10;
			string text4 = loc.View;
			bool flag = text4 == "studio" || ((!(text4 == "interior")) ? (loc.Core.Contains(vi.NameOfHash(item10), StringComparer.OrdinalIgnoreCase) || hashSet2.Contains(item10) || hashSet4.Contains(item10)) : hashSet4.Contains(item10));
			TakeArch(ah, flag);
		}
		if (loc.View == "world")
		{
			string[] core = loc.Core;
			foreach (string text5 in core)
			{
				uint num13 = JenkHash.GenHash(text5.ToLowerInvariant());
				if (!hashSet.Contains(num13) && ai.ByHash.ContainsKey(num13))
				{
					TakeArch(num13, asCore: true);
					log("core: двойник вне сцены " + text5);
				}
			}
		}
		foreach (string item11 in list2.Select(((string a, global::System.Numerics.Vector3 p, global::System.Numerics.Quaternion q) m) => m.a).Distinct(StringComparer.OrdinalIgnoreCase))
		{
			coreArch = true;
			if (vi.Find(item11 + ".ybn") == null)
			{
				res.Missing.Add(item11 + ".ybn");
				continue;
			}
			Take(item11 + ".ybn");
			log("core: коллизия интерьера " + item11 + ".ybn");
		}
		if (loc.Id == "megamall")
		{
			foreach (KeyValuePair<string, byte[]> item12 in MappingMall.BaseFiles())
			{
				files[item12.Key] = item12.Value;
				coreFiles.Add(item12.Key);
			}
			list.Add(new Ent
			{
				A = "miami_megamall_wall",
				P = MappingMall.Origin
			});
			log($"core: обшивка {"miami_megamall_wall"} ({MappingMall.Zones.Count} зон)");
		}
		foreach (KeyValuePair<string, byte[]> item13 in files)
		{
			File.WriteAllBytes(Path.Combine(text, item13.Key), item13.Value);
			res.FilesBytes += item13.Value.Length;
		}
		List<string> list5 = new List<string>();
		foreach (string item14 in coreParents)
		{
			if (coreDirect.Contains(item14))
			{
				continue;
			}
			long num14 = 0L;
			string[] core = new string[2]
			{
				item14 + ".ytd",
				item14 + "+hi.ytd"
			};
			foreach (string key in core)
			{
				if (files.TryGetValue(key, out byte[] value7))
				{
					num14 += value7.Length;
				}
			}
			if (num14 > 12582912)
			{
				coreFiles.Remove(item14 + ".ytd");
				coreFiles.Remove(item14 + "+hi.ytd");
				list5.Add(item14);
				log($"core: без общего словаря {item14} ({(double)num14 / 1048576.0:F1} МБ)");
			}
		}
		if (list5.Count > 0)
		{
			byte[] array4 = SharedTexturesOf(files, coreFiles, list5, log);
			if (array4 != null)
			{
				File.WriteAllBytes(Path.Combine(text, "core_shared.ytd"), array4);
				coreFiles.Add("core_shared.ytd");
			}
		}
		StringBuilder stringBuilder = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<CMapParentTxds>\n <txdRelationships>\n");
		foreach (KeyValuePair<string, string> item15 in needParents)
		{
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(48, 2, stringBuilder2);
			handler.AppendLiteral("  <Item><parent>");
			handler.AppendFormatted(item15.Value);
			handler.AppendLiteral("</parent><child>");
			handler.AppendFormatted(item15.Key);
			handler.AppendLiteral("</child></Item>\n");
			stringBuilder2.Append(ref handler);
		}
		stringBuilder.Append(" </txdRelationships>\n</CMapParentTxds>\n");
		File.WriteAllText(Path.Combine(text, "gtxd.meta"), stringBuilder.ToString().Replace("<Item>", "<item>").Replace("</Item>", "</item>"));
		var value8 = new
		{
			v = 1,
			location = loc.Id,
			bounds = loc.Sites.Select((MappingSite s) => new
			{
				c = F(s.Center),
				r = ((s.OverlayRadius > 0f) ? s.OverlayRadius : s.Radius)
			}),
			entities = list.Select((Ent e) => new
			{
				a = e.A,
				p = F(e.P),
				q = F4(e.Q),
				s = F(e.S),
				ymap = e.Ymap,
				tint = e.Tint,
				flags = e.Flags
			}),
			mlos = list2.Select(((string a, global::System.Numerics.Vector3 p, global::System.Numerics.Quaternion q) m) => new
			{
				a = m.a,
				p = F(m.p),
				q = F4(m.q)
			})
		};
		File.WriteAllText(Path.Combine(text, "entities.json"), JsonSerializer.Serialize(value8));
		File.WriteAllText(Path.Combine(outDir, "core_files.json"), JsonSerializer.Serialize(coreFiles.OrderBy((string x) => x).ToList()));
		res.Entities = list.Count;
		res.Archetypes = hashSet.Count;
		res.Files = files.Count;
		log($"основа {loc.Id}: сущностей {list.Count}, архетипов {hashSet.Count}, файлов {files.Count} ({(double)res.FilesBytes / 1048576.0:F1} МБ), нет {res.Missing.Count}");
		AddLods(loc, vi, ai, outDir, log);
		return res;
		static float[] F(global::System.Numerics.Vector3 v)
		{
			return new float[3] { v.X, v.Y, v.Z };
		}
		static float[] F4(global::System.Numerics.Quaternion q)
		{
			return new float[4] { q.X, q.Y, q.Z, q.W };
		}
		void Take(string fileName)
		{
			if (!files.ContainsKey(fileName))
			{
				byte[] array5 = vi.Raw(fileName);
				if (array5 == null)
				{
					return;
				}
				files[fileName] = array5;
			}
			if (coreArch)
			{
				coreFiles.Add(fileName);
			}
		}
		void TakeArch(uint num15, bool asCore)
		{
			if (!ai.ByHash.TryGetValue(num15, out (string, Archetype) value9))
			{
				res.Missing.Add($"архетип 0x{num15:X8}");
			}
			else
			{
				coreArch = asCore;
				Take(value9.Item1);
				CBaseArchetypeDef baseArchetypeDef3 = value9.Item2._BaseArchetypeDef;
				if (!(value9.Item2 is MloArchetype))
				{
					string text6 = vi.NameOfHash(baseArchetypeDef3.assetName.Hash);
					if (string.IsNullOrEmpty(text6) || text6.StartsWith("0x"))
					{
						text6 = vi.NameOfHash(num15);
					}
					bool flag4 = false;
					string[] array5 = new string[2] { ".ydr", ".yft" };
					foreach (string text7 in array5)
					{
						if (vi.Find(text6 + text7) != null)
						{
							Take(text6 + text7);
							flag4 = true;
							break;
						}
					}
					if (!flag4)
					{
						res.Missing.Add(text6 + ((baseArchetypeDef3.drawableDictionary.Hash != 0) ? " (ydd)" : ""));
					}
					array5 = new string[2]
					{
						text6 + "+hidr.ytd",
						text6 + "+hifr.ytd"
					};
					for (int j = 0; j < array5.Length; j++)
					{
						Take(array5[j]);
					}
					string text8 = vi.NameOfHash(baseArchetypeDef3.textureDictionary.Hash);
					int num16 = 0;
					while (!string.IsNullOrEmpty(text8) && !text8.StartsWith("0x") && num16 < 8)
					{
						if (coreArch)
						{
							((num16 > 0) ? coreParents : coreDirect).Add(text8);
						}
						Take(text8 + ".ytd");
						Take(text8 + "+hi.ytd");
						if (!parents.TryGetValue(text8, out string value10))
						{
							break;
						}
						needParents[text8] = value10;
						text8 = value10;
						num16++;
					}
				}
			}
		}
	}

	public static int AddLods(MappingLocation loc, VanillaGameIndex vi, ArchetypeIndex ai, string outDir, Action<string> log)
	{
		string lodDir = Path.Combine(outDir, "lod");
		if (Directory.Exists(lodDir))
		{
			Directory.Delete(lodDir, recursive: true);
		}
		string listPath = Path.Combine(outDir, "core_files.json");
		List<string> coreList = (File.Exists(listPath) ? (JsonSerializer.Deserialize<List<string>>(File.ReadAllText(listPath)) ?? new List<string>()) : new List<string>());
		coreList.RemoveAll((string n) => n.StartsWith("lod/", StringComparison.OrdinalIgnoreCase));
		if (loc.View == "studio")
		{
			int result = AddPropLods(loc, vi, ai, lodDir, coreList, log);
			SaveList();
			return result;
		}
		if (loc.View != "world")
		{
			SaveList();
			return 0;
		}
		HashSet<string> hashSet = new HashSet<string>(loc.Core, StringComparer.OrdinalIgnoreCase);
		foreach (string item in coreList.Where((string n) => n.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".yft", StringComparison.OrdinalIgnoreCase)))
		{
			hashSet.Add(Path.GetFileNameWithoutExtension(item));
		}
		Dictionary<uint, string> dictionary = new Dictionary<uint, string>();
		foreach (string item2 in hashSet)
		{
			dictionary[JenkHash.GenHash(item2.ToLowerInvariant())] = item2.ToLowerInvariant();
		}
		List<VanillaGameIndex.Hit> list = vi.Where((string n) => n.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase)).ToList();
		Dictionary<uint, VanillaGameIndex.Hit> dictionary2 = new Dictionary<uint, VanillaGameIndex.Hit>();
		foreach (VanillaGameIndex.Hit item3 in list)
		{
			dictionary2[JenkHash.GenHash(Path.GetFileNameWithoutExtension(item3.Entry.Name).ToLowerInvariant())] = item3;
		}
		Dictionary<string, YmapFile?> cache = new Dictionary<string, YmapFile>(StringComparer.OrdinalIgnoreCase);
		Dictionary<(uint, int, int, int), MappingLodBaker.LodRef> dictionary3 = new Dictionary<(uint, int, int, int), MappingLodBaker.LodRef>();
		foreach (VanillaGameIndex.Hit item4 in list)
		{
			YmapFile ymapFile = Load(item4);
			if (ymapFile == null)
			{
				continue;
			}
			CMapData cMapData = ymapFile._CMapData;
			global::System.Numerics.Vector3 emin = new global::System.Numerics.Vector3(cMapData.entitiesExtentsMin.X, cMapData.entitiesExtentsMin.Y, cMapData.entitiesExtentsMin.Z);
			global::System.Numerics.Vector3 emax = new global::System.Numerics.Vector3(cMapData.entitiesExtentsMax.X, cMapData.entitiesExtentsMax.Y, cMapData.entitiesExtentsMax.Z);
			if (!loc.Sites.Any((MappingSite s) => BoxSphere(emin, emax, s.Center, s.Radius + 60f)))
			{
				continue;
			}
			YmapEntityDef[] array = ymapFile.AllEntities ?? Array.Empty<YmapEntityDef>();
			foreach (YmapEntityDef obj in array)
			{
				CEntityDef cEntityDef = obj._CEntityDef;
				if (obj.MloInstance != null || cEntityDef.parentIndex < 0 || cEntityDef.lodLevel != rage__eLodType.LODTYPES_DEPTH_HD || !dictionary.TryGetValue(cEntityDef.archetypeName.Hash, out var value))
				{
					continue;
				}
				global::System.Numerics.Vector3 p = new global::System.Numerics.Vector3(cEntityDef.position.X, cEntityDef.position.Y, cEntityDef.position.Z);
				if (!loc.Sites.Any((MappingSite s) => global::System.Numerics.Vector3.Distance(p, s.Center) <= s.Radius + 60f))
				{
					continue;
				}
				YmapFile ymapFile2 = ymapFile;
				int parentIndex = cEntityDef.parentIndex;
				rage__eLodType lodLevel = cEntityDef.lodLevel;
				int num2 = 0;
				while (parentIndex >= 0 && num2 < 4)
				{
					rage__eLodType want = lodLevel + 1;
					YmapFile ymapFile3 = ymapFile2;
					if (!(ymapFile2.AllEntities ?? Array.Empty<YmapEntityDef>()).Any((YmapEntityDef x) => x._CEntityDef.lodLevel == want))
					{
						if (!dictionary2.TryGetValue(ymapFile2._CMapData.parent, out var value2))
						{
							break;
						}
						YmapFile ymapFile4 = Load(value2);
						if (ymapFile4 == null)
						{
							break;
						}
						ymapFile3 = ymapFile4;
					}
					YmapEntityDef ymapEntityDef = ymapFile3.AllEntities?.ElementAtOrDefault(parentIndex);
					if (ymapEntityDef == null)
					{
						break;
					}
					CEntityDef cEntityDef2 = ymapEntityDef._CEntityDef;
					int num3 = LevelOf(cEntityDef2.lodLevel);
					if (num3 == 0)
					{
						break;
					}
					if (ai.ByHash.TryGetValue(cEntityDef2.archetypeName.Hash, out (string, Archetype) value3) && value3.Item2._BaseArchetypeDef.drawableDictionary.Hash != 0)
					{
						CBaseArchetypeDef baseArchetypeDef = value3.Item2._BaseArchetypeDef;
						(uint, int, int, int) key = (cEntityDef2.archetypeName.Hash, (int)MathF.Round(cEntityDef2.position.X * 10f), (int)MathF.Round(cEntityDef2.position.Y * 10f), (int)MathF.Round(cEntityDef2.position.Z * 10f));
						if (!dictionary3.TryGetValue(key, out var value4))
						{
							value4 = (dictionary3[key] = new MappingLodBaker.LodRef
							{
								Hash = cEntityDef2.archetypeName.Hash,
								Level = num3,
								Ydd = vi.NameOfHash(baseArchetypeDef.drawableDictionary.Hash),
								Txd = vi.NameOfHash(baseArchetypeDef.textureDictionary.Hash),
								P = new float[3]
								{
									cEntityDef2.position.X,
									cEntityDef2.position.Y,
									cEntityDef2.position.Z
								},
								Q = new float[4]
								{
									cEntityDef2.rotation.X,
									cEntityDef2.rotation.Y,
									cEntityDef2.rotation.Z,
									cEntityDef2.rotation.W
								},
								S = new float[3] { cEntityDef2.scaleXY, cEntityDef2.scaleXY, cEntityDef2.scaleZ }
							});
						}
						if (!value4.Of.Contains(value))
						{
							value4.Of.Add(value);
						}
					}
					ymapFile2 = ymapFile3;
					parentIndex = cEntityDef2.parentIndex;
					lodLevel = cEntityDef2.lodLevel;
					num2++;
				}
			}
		}
		if (dictionary3.Count == 0)
		{
			SaveList();
			log("lod " + loc.Id + ": дальних моделей нет");
			return 0;
		}
		Directory.CreateDirectory(lodDir);
		Dictionary<string, string> dictionary4 = TxdParents(vi, log);
		MappingLodBaker.LodIndex lodIndex = new MappingLodBaker.LodIndex
		{
			Lods = (from r in dictionary3.Values
				orderby r.Level, r.Ydd
				select r).ToList(),
			DaySigns = loc.LodDaySigns.ToList(),
			Strict = loc.LodStrict
		};
		HashSet<string> taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		long bytes = 0L;
		HashSet<uint> hashSet2 = new HashSet<uint>(lodIndex.Lods.Select((MappingLodBaker.LodRef r) => JenkHash.GenHash(r.Txd.ToLowerInvariant())));
		foreach (KeyValuePair<uint, (string, Archetype)> item5 in ai.ByHash)
		{
			item5.Deconstruct(out var _, out var value5);
			CBaseArchetypeDef baseArchetypeDef2 = value5.Item2._BaseArchetypeDef;
			if (baseArchetypeDef2.drawableDictionary.Hash == 0 || !hashSet2.Contains(baseArchetypeDef2.textureDictionary.Hash))
			{
				continue;
			}
			string key3 = vi.NameOfHash(baseArchetypeDef2.textureDictionary.Hash);
			string text = vi.NameOfHash(baseArchetypeDef2.drawableDictionary.Hash);
			if (!text.StartsWith("0x"))
			{
				if (!lodIndex.Users.TryGetValue(key3, out List<string> value6))
				{
					value6 = (lodIndex.Users[key3] = new List<string>());
				}
				if (!value6.Contains(text, StringComparer.OrdinalIgnoreCase))
				{
					value6.Add(text);
				}
			}
		}
		foreach (List<string> value9 in lodIndex.Users.Values)
		{
			foreach (string item6 in value9.ToList())
			{
				if (!Put(item6 + ".ydd"))
				{
					value9.Remove(item6);
				}
			}
		}
		foreach (MappingLodBaker.LodRef lod in lodIndex.Lods)
		{
			Put(lod.Ydd + ".ydd");
			string text2 = lod.Txd;
			int num4 = 0;
			string value7;
			while (!string.IsNullOrEmpty(text2) && !text2.StartsWith("0x") && num4 < 8 && (vi.Find(text2 + ".ytd") == null || Put(text2 + ".ytd")) && dictionary4.TryGetValue(text2, out value7))
			{
				lodIndex.Parents[text2] = value7;
				text2 = value7;
				num4++;
			}
		}
		File.WriteAllText(Path.Combine(lodDir, "lods.json"), JsonSerializer.Serialize(lodIndex));
		coreList.Add("lod/lods.json");
		SaveList();
		log($"lod {loc.Id}: дальних моделей {lodIndex.Lods.Count} (LOD {Enumerable.Count(lodIndex.Lods, (MappingLodBaker.LodRef r) => r.Level == 1)}, SLOD1 {Enumerable.Count(lodIndex.Lods, (MappingLodBaker.LodRef r) => r.Level == 2)}, SLOD2 {Enumerable.Count(lodIndex.Lods, (MappingLodBaker.LodRef r) => r.Level == 3)}), файлов {taken.Count} ({(double)bytes / 1048576.0:F1} МБ)");
		return lodIndex.Lods.Count;
		static int LevelOf(rage__eLodType t)
		{
			return t switch
			{
				rage__eLodType.LODTYPES_DEPTH_LOD => 1, 
				rage__eLodType.LODTYPES_DEPTH_SLOD1 => 2, 
				rage__eLodType.LODTYPES_DEPTH_SLOD2 => 3, 
				_ => 0, 
			};
		}
		YmapFile? Load(VanillaGameIndex.Hit h)
		{
			if (cache.TryGetValue(h.Entry.Name, out YmapFile value8))
			{
				return value8;
			}
			try
			{
				value8 = new YmapFile();
				value8.Load(VanillaGameIndex.Data(h), h.Entry);
			}
			catch
			{
				value8 = null;
			}
			return cache[h.Entry.Name] = value8;
		}
		bool Put(string file)
		{
			if (taken.Contains(file))
			{
				return true;
			}
			byte[] array2 = vi.Raw(file);
			if (array2 == null)
			{
				log("lod " + loc.Id + ": нет " + file);
				return false;
			}
			if ((long)array2.Length > 12582912L)
			{
				log($"lod {loc.Id}: {file} {(double)array2.Length / 1048576.0:F1} МБ - не берём");
				return false;
			}
			File.WriteAllBytes(Path.Combine(lodDir, file), array2);
			coreList.Add("lod/" + file);
			taken.Add(file);
			bytes += array2.Length;
			return true;
		}
		void SaveList()
		{
			if (File.Exists(listPath))
			{
				File.WriteAllText(listPath, JsonSerializer.Serialize(coreList.OrderBy((string x) => x).ToList()));
			}
		}
	}

	private static int AddPropLods(MappingLocation loc, VanillaGameIndex vi, ArchetypeIndex ai, string lodDir, List<string> coreList, Action<string> log)
	{
		Dictionary<uint, string> dictionary = new Dictionary<uint, string>();
		string[] core = loc.Core;
		foreach (string text in core)
		{
			dictionary[JenkHash.GenHash(text.ToLowerInvariant())] = text.ToLowerInvariant();
		}
		List<VanillaGameIndex.Hit> list = vi.Where((string n) => n.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase)).ToList();
		Dictionary<uint, VanillaGameIndex.Hit> dictionary2 = new Dictionary<uint, VanillaGameIndex.Hit>();
		foreach (VanillaGameIndex.Hit item7 in list)
		{
			dictionary2[JenkHash.GenHash(Path.GetFileNameWithoutExtension(item7.Entry.Name).ToLowerInvariant())] = item7;
		}
		Dictionary<string, YmapFile?> cache = new Dictionary<string, YmapFile>(StringComparer.OrdinalIgnoreCase);
		Dictionary<(uint, int, int, int), MappingLodBaker.LodRef> dictionary3 = new Dictionary<(uint, int, int, int), MappingLodBaker.LodRef>();
		Dictionary<(string, int, int, int), MappingLodBaker.PropInst> dictionary4 = new Dictionary<(string, int, int, int), MappingLodBaker.PropInst>();
		int num = 0;
		foreach (VanillaGameIndex.Hit item8 in list)
		{
			YmapFile ymapFile = Load(item8);
			if (ymapFile == null)
			{
				continue;
			}
			YmapEntityDef[] array = ymapFile.AllEntities ?? Array.Empty<YmapEntityDef>();
			foreach (YmapEntityDef obj in array)
			{
				CEntityDef cEntityDef = obj._CEntityDef;
				if (obj.MloInstance != null || !dictionary.TryGetValue(cEntityDef.archetypeName.Hash, out var value))
				{
					continue;
				}
				if (cEntityDef.parentIndex < 0 || cEntityDef.lodLevel != rage__eLodType.LODTYPES_DEPTH_HD)
				{
					num++;
					continue;
				}
				YmapFile ymapFile2 = ymapFile;
				if (!(ymapFile.AllEntities ?? Array.Empty<YmapEntityDef>()).Any((YmapEntityDef x) => x._CEntityDef.lodLevel == rage__eLodType.LODTYPES_DEPTH_LOD))
				{
					if (!dictionary2.TryGetValue(ymapFile._CMapData.parent, out var value2))
					{
						continue;
					}
					YmapFile ymapFile3 = Load(value2);
					if (ymapFile3 == null)
					{
						continue;
					}
					ymapFile2 = ymapFile3;
				}
				YmapEntityDef ymapEntityDef = ymapFile2.AllEntities?.ElementAtOrDefault(cEntityDef.parentIndex);
				if (ymapEntityDef == null || ymapEntityDef._CEntityDef.lodLevel != rage__eLodType.LODTYPES_DEPTH_LOD)
				{
					continue;
				}
				CEntityDef cEntityDef2 = ymapEntityDef._CEntityDef;
				if (ai.ByHash.TryGetValue(cEntityDef2.archetypeName.Hash, out (string, Archetype) value3) && value3.Item2._BaseArchetypeDef.drawableDictionary.Hash != 0)
				{
					CBaseArchetypeDef baseArchetypeDef = value3.Item2._BaseArchetypeDef;
					var (item, item2, item3) = Key(cEntityDef2.position);
					if (!dictionary3.TryGetValue((cEntityDef2.archetypeName.Hash, item, item2, item3), out var value4))
					{
						value4 = (dictionary3[(cEntityDef2.archetypeName.Hash, item, item2, item3)] = new MappingLodBaker.LodRef
						{
							Hash = cEntityDef2.archetypeName.Hash,
							Level = 1,
							Ydd = vi.NameOfHash(baseArchetypeDef.drawableDictionary.Hash),
							Txd = vi.NameOfHash(baseArchetypeDef.textureDictionary.Hash),
							P = new float[3]
							{
								cEntityDef2.position.X,
								cEntityDef2.position.Y,
								cEntityDef2.position.Z
							},
							Q = new float[4]
							{
								cEntityDef2.rotation.X,
								cEntityDef2.rotation.Y,
								cEntityDef2.rotation.Z,
								cEntityDef2.rotation.W
							},
							S = new float[3] { cEntityDef2.scaleXY, cEntityDef2.scaleXY, cEntityDef2.scaleZ }
						});
					}
					if (!value4.Of.Contains(value))
					{
						value4.Of.Add(value);
					}
					var (item4, item5, item6) = Key(cEntityDef.position);
					dictionary4.TryAdd((value, item4, item5, item6), new MappingLodBaker.PropInst
					{
						A = value,
						P = new float[3]
						{
							cEntityDef.position.X,
							cEntityDef.position.Y,
							cEntityDef.position.Z
						},
						Q = new float[4]
						{
							cEntityDef.rotation.X,
							cEntityDef.rotation.Y,
							cEntityDef.rotation.Z,
							cEntityDef.rotation.W
						},
						Tint = (int)cEntityDef.tintValue
					});
				}
			}
		}
		if (dictionary3.Count == 0)
		{
			log($"lod {loc.Id}: дальних моделей нет (экземпляров без родителя {num})");
			return 0;
		}
		Directory.CreateDirectory(lodDir);
		Dictionary<string, string> dictionary5 = TxdParents(vi, log);
		MappingLodBaker.LodIndex lodIndex = new MappingLodBaker.LodIndex
		{
			Lods = (from r in dictionary3.Values
				orderby r.Ydd, r.Hash
				select r).ToList(),
			Inst = (from propInst in dictionary4.Values
				orderby propInst.A, propInst.P[0], propInst.P[1]
				select propInst).ToList()
		};
		HashSet<string> taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		long bytes = 0L;
		Dictionary<string, YtdFile?> ytds = new Dictionary<string, YtdFile>(StringComparer.OrdinalIgnoreCase);
		foreach (IGrouping<string, MappingLodBaker.LodRef> item9 in lodIndex.Lods.GroupBy((MappingLodBaker.LodRef r) => r.Ydd, StringComparer.OrdinalIgnoreCase))
		{
			VanillaGameIndex.Hit hit = vi.Find(item9.Key + ".ydd");
			if (hit == null || !Put(item9.Key + ".ydd"))
			{
				continue;
			}
			YddFile yddFile;
			try
			{
				yddFile = new YddFile();
				yddFile.Load(VanillaGameIndex.Data(hit), hit.Entry);
			}
			catch (Exception ex)
			{
				log($"lod {loc.Id}: {item9.Key}.ydd - {ex.Message}");
				continue;
			}
			foreach (MappingLodBaker.LodRef item10 in item9)
			{
				if (yddFile.Dict == null || !yddFile.Dict.TryGetValue(item10.Hash, out var value5))
				{
					log($"lod {loc.Id}: в {item9.Key}.ydd нет 0x{item10.Hash:X8}");
					continue;
				}
				ShaderFX[] array2 = value5.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
				HashSet<string> need = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
				DrawableModel[] array3 = ArenaSceneExporter.HighestModels(value5);
				for (int i = 0; i < array3.Length; i++)
				{
					DrawableGeometry[] array4 = array3[i].Geometries ?? Array.Empty<DrawableGeometry>();
					foreach (DrawableGeometry drawableGeometry in array4)
					{
						if (drawableGeometry.ShaderID < array2.Length)
						{
							string text2 = ArenaSceneExporter.ShaderParams(array2[drawableGeometry.ShaderID]).Tex("DiffuseSampler");
							if (text2 != null && text2.Length > 0)
							{
								need.Add(text2);
							}
						}
					}
				}
				string text3 = item10.Txd;
				int num3 = 0;
				while (need.Count > 0 && !string.IsNullOrEmpty(text3) && !text3.StartsWith("0x") && num3 < 8)
				{
					List<string> list2 = Ytd(text3)?.TextureDict?.Textures?.data_items?.Where((Texture t) => t != null && t.Name != null && need.Contains(t.Name)).Select((Texture t) => t.Name).ToList();
					if (list2 != null && list2.Count > 0 && Put(text3 + ".ytd"))
					{
						need.ExceptWith(list2);
					}
					if (!dictionary5.TryGetValue(text3, out var value6))
					{
						break;
					}
					lodIndex.Parents[text3] = value6;
					text3 = value6;
					num3++;
				}
				if (need.Count > 0)
				{
					log($"lod {loc.Id}: {item10.Ydd} 0x{item10.Hash:X8} - нет текстур {string.Join(", ", need)}");
				}
			}
		}
		File.WriteAllText(Path.Combine(lodDir, "lods.json"), JsonSerializer.Serialize(lodIndex));
		coreList.Add("lod/lods.json");
		log($"lod {loc.Id}: экземпляров с дальней моделью {lodIndex.Inst.Count} (без неё {num}), дальних моделей {lodIndex.Lods.Count}, файлов {taken.Count} ({(double)bytes / 1048576.0:F1} МБ)");
		return lodIndex.Lods.Count;
		static (int, int, int) Key(SharpDX.Vector3 p)
		{
			return ((int)MathF.Round(p.X * 10f), (int)MathF.Round(p.Y * 10f), (int)MathF.Round(p.Z * 10f));
		}
		YmapFile? Load(VanillaGameIndex.Hit h)
		{
			if (cache.TryGetValue(h.Entry.Name, out YmapFile value7))
			{
				return value7;
			}
			try
			{
				value7 = new YmapFile();
				value7.Load(VanillaGameIndex.Data(h), h.Entry);
			}
			catch
			{
				value7 = null;
			}
			return cache[h.Entry.Name] = value7;
		}
		bool Put(string file, byte[]? raw = null)
		{
			if (taken.Contains(file))
			{
				return true;
			}
			if (raw == null)
			{
				raw = vi.Raw(file);
			}
			if (raw == null)
			{
				log("lod " + loc.Id + ": нет " + file);
				return false;
			}
			File.WriteAllBytes(Path.Combine(lodDir, file), raw);
			coreList.Add("lod/" + file);
			taken.Add(file);
			bytes += raw.Length;
			return true;
		}
		YtdFile? Ytd(string name)
		{
			if (ytds.TryGetValue(name, out YtdFile value7))
			{
				return value7;
			}
			VanillaGameIndex.Hit hit2 = vi.Find(name + ".ytd");
			if (hit2 != null)
			{
				try
				{
					value7 = new YtdFile();
					value7.Load(VanillaGameIndex.Data(hit2), hit2.Entry);
				}
				catch
				{
					value7 = null;
				}
			}
			return ytds[name] = value7;
		}
	}

	public static void ExportScene(string outDir, Action<string> log)
	{
		ArenaBase b = ArenaBase.OpenFolder(Path.Combine(outDir, "files"));
		string[] array = new string[2] { "geo", "tex" };
		foreach (string path in array)
		{
			string path2 = Path.Combine(outDir, path);
			if (Directory.Exists(path2))
			{
				Directory.Delete(path2, recursive: true);
			}
		}
		MappingLocation loc = LocationOf(outDir);
		ArenaSceneExporter.Export(b, outDir, SceneOptions(loc, log));
	}

	public static MappingLocation? LocationOf(string baseDir)
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(baseDir, "files", "entities.json")));
			return MappingLocations.ById(jsonDocument.RootElement.GetProperty("location").GetString() ?? "");
		}
		catch
		{
			return null;
		}
	}

	public static ArenaSceneExporter.Options SceneOptions(MappingLocation? loc, Action<string>? log = null)
	{
		return new ArenaSceneExporter.Options
		{
			HdTextures = true,
			MaxTextureSize = 1024,
			MaxOverlayTextureSize = 2048,
			MaxTextureFor = ((loc == null || loc.View == "studio") ? null : ((loc.View == "interior") ? ((Func<string, int>)((string name) => (!loc.IsSignature(name)) ? 512 : 1024)) : ((Func<string, int>)((string name) => (!loc.Core.Contains(name, StringComparer.OrdinalIgnoreCase) && (loc.Mlo == null || !loc.IsSignature(name + ".ydr"))) ? 512 : 1024)))),
			SkipOutside = ((loc == null) ? null : new Func<string, string, bool>(loc.IsHiddenOutside)),
			Log = log
		};
	}

	public static void ZipFiles(string outDir, string zipPath)
	{
		if (File.Exists(zipPath))
		{
			File.Delete(zipPath);
		}
		ZipFile.CreateFromDirectory(Path.Combine(outDir, "files"), zipPath, CompressionLevel.Optimal, includeBaseDirectory: false);
		ZipCore(outDir, Path.Combine(Path.GetDirectoryName(zipPath), "core.zip"));
	}

	public static void ZipCore(string outDir, string corePath)
	{
		string path = Path.Combine(outDir, "core_files.json");
		if (!File.Exists(path))
		{
			return;
		}
		if (File.Exists(corePath))
		{
			File.Delete(corePath);
		}
		List<string> list = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(path)) ?? new List<string>();
		using ZipArchive destination = ZipFile.Open(corePath, ZipArchiveMode.Create);
		foreach (string item in list)
		{
			string text = (item.StartsWith("lod/", StringComparison.OrdinalIgnoreCase) ? Path.Combine(outDir, item) : Path.Combine(outDir, "files", item));
			if (File.Exists(text))
			{
				destination.CreateEntryFromFile(text, item, CompressionLevel.Optimal);
			}
		}
	}

	internal static Dictionary<string, string> TxdParents(VanillaGameIndex vi, Action<string> log)
	{
		log($"связей txd: {vi.TxdParents.Count}");
		return new Dictionary<string, string>(vi.TxdParents, StringComparer.OrdinalIgnoreCase);
	}

	private static bool BoxSphere(global::System.Numerics.Vector3 min, global::System.Numerics.Vector3 max, global::System.Numerics.Vector3 c, float r)
	{
		return global::System.Numerics.Vector3.DistanceSquared(global::System.Numerics.Vector3.Clamp(c, min, max), c) <= r * r;
	}
}
