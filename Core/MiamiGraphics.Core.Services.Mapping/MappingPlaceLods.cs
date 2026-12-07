using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Xml;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Arena;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingPlaceLods
{
	private const float OrphanLodMinDist = 300f;

	public static int Build(ArenaBase b, VanillaGameIndex vi, MappingBaseBuilder.ArchetypeIndex ai, Action<string> log)
	{
		string path = Path.GetDirectoryName(b.RpfPath) ?? throw new InvalidOperationException("нет папки основы");
		string lodDir = Path.Combine(path, "lod");
		if (Directory.Exists(lodDir))
		{
			Directory.Delete(lodDir, recursive: true);
		}
		List<string> dlcYmaps = b.Files.Keys.Where((string n) => n.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase) && !b.IsOutsideSource(n)).ToList();
		Dictionary<uint, (string name, bool dlc)> byHash = new Dictionary<uint, (string, bool)>();
		foreach (string item2 in vi.Names.Where((string n) => n.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase)))
		{
			byHash[JenkHash.GenHash(Path.GetFileNameWithoutExtension(item2).ToLowerInvariant())] = (item2, false);
		}
		foreach (string item3 in dlcYmaps)
		{
			byHash[JenkHash.GenHash(Path.GetFileNameWithoutExtension(item3).ToLowerInvariant())] = (item3, true);
		}
		Dictionary<(string, bool), YmapFile?> cache = new Dictionary<(string, bool), YmapFile>();
		Dictionary<(uint, int, int, int), MappingLodBaker.LodRef> refs = new Dictionary<(uint, int, int, int), MappingLodBaker.LodRef>();
		Dictionary<string, string> ydrs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> gameOwn = b.GameOwn.Select((ArenaBase.GameOwnModel g) => g.Model).ToHashSet(StringComparer.OrdinalIgnoreCase);
		foreach (string item4 in dlcYmaps)
		{
			YmapFile ymapFile = Load((name: item4, dlc: true));
			if (ymapFile != null)
			{
				Chains(ymapFile, Own);
			}
		}
		foreach (string item5 in (from g in b.GameOwn
			where g.Ymap != null && !dlcYmaps.Contains(g.Ymap, StringComparer.OrdinalIgnoreCase)
			select g.Ymap).Distinct())
		{
			YmapFile ymapFile2 = Load((name: item5, dlc: false));
			if (ymapFile2 != null)
			{
				Chains(ymapFile2, (string m) => gameOwn.Contains(m) && Own(m));
			}
		}
		List<MappingLodBaker.PropInst> hd = GameYmapHd(b, vi, dlcYmaps, Name, (uint h) =>
		{
			CBaseArchetypeDef? cBaseArchetypeDef = Def(h);
			if (cBaseArchetypeDef.HasValue)
			{
				string text5 = Name(cBaseArchetypeDef.GetValueOrDefault().textureDictionary.Hash);
				if (!text5.StartsWith("0x", StringComparison.Ordinal))
				{
					return text5.ToLowerInvariant();
				}
			}
			return (string?)null;
		}, ((string, bool) k) => Load(k), Chains, log);
		OrphanLods(b, dlcYmaps, (string k) => Load((name: k, dlc: true)), Name, Def, FileOf, refs, log);
		if (refs.Count == 0)
		{
			log("lod: дальних моделей нет");
			return 0;
		}
		Directory.CreateDirectory(lodDir);
		Dictionary<string, string> dictionary = MappingBaseBuilder.TxdParents(vi, log);
		foreach (var (key, value) in b.TxdParents)
		{
			dictionary[key] = value;
		}
		MappingLodBaker.LodIndex ix = new MappingLodBaker.LodIndex
		{
			Lods = (from r in refs.Values
				orderby r.Level, r.Ydd
				select r).ToList(),
			Hd = hd
		};
		HashSet<string> taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		long bytes = 0L;
		HashSet<uint> hashSet = new HashSet<uint>(ix.Lods.Select((MappingLodBaker.LodRef r) => JenkHash.GenHash(r.Txd.ToLowerInvariant())));
		Dictionary<uint, CBaseArchetypeDef> dictionary2 = new Dictionary<uint, CBaseArchetypeDef>();
		uint key2;
		foreach (KeyValuePair<uint, (string, Archetype)> item6 in ai.ByHash)
		{
			item6.Deconstruct(out key2, out var value2);
			(string, Archetype) tuple = value2;
			uint key3 = key2;
			Archetype item = tuple.Item2;
			dictionary2[key3] = item._BaseArchetypeDef;
		}
		foreach (KeyValuePair<uint, Archetype> archetype2 in b.Archetypes)
		{
			archetype2.Deconstruct(out key2, out var value3);
			uint key4 = key2;
			Archetype archetype = value3;
			dictionary2[key4] = archetype._BaseArchetypeDef;
		}
		foreach (KeyValuePair<uint, CBaseArchetypeDef> item7 in dictionary2)
		{
			item7.Deconstruct(out key2, out var value4);
			uint arch = key2;
			CBaseArchetypeDef bd = value4;
			if (!hashSet.Contains(bd.textureDictionary.Hash) || (bd.drawableDictionary.Hash == 0 && bd.lodDist < 200f))
			{
				continue;
			}
			string key5 = Name(bd.textureDictionary.Hash);
			string text3 = FileOf(arch, bd);
			if (text3 != null && !text3.StartsWith("0x", StringComparison.Ordinal))
			{
				if (!ix.Users.TryGetValue(key5, out List<string> value5))
				{
					value5 = (ix.Users[key5] = new List<string>());
				}
				if (!value5.Contains(text3, StringComparer.OrdinalIgnoreCase))
				{
					value5.Add(text3);
				}
			}
		}
		foreach (List<string> value9 in ix.Users.Values)
		{
			foreach (string item8 in value9.ToList())
			{
				if (!PutModel(item8))
				{
					value9.Remove(item8);
				}
			}
		}
		foreach (MappingLodBaker.LodRef lod in ix.Lods)
		{
			PutModel(lod.Ydd);
			string text4 = lod.Txd;
			int num = 0;
			string value6;
			while (!string.IsNullOrEmpty(text4) && !text4.StartsWith("0x", StringComparison.Ordinal) && num < 8 && Put(text4 + ".ytd") && dictionary.TryGetValue(text4, out value6))
			{
				ix.Parents[text4] = value6;
				text4 = value6;
				num++;
			}
		}
		File.WriteAllText(Path.Combine(lodDir, "lods.json"), JsonSerializer.Serialize(ix));
		foreach (MappingLodBaker.LodRef lod2 in ix.Lods)
		{
			log($"lod: ур.{lod2.Level} {lod2.Ydd}/0x{lod2.Hash:X8} txd {lod2.Txd} <- {string.Join(", ", lod2.Of)}");
		}
		log($"lod: дальних моделей {ix.Lods.Count}{((ix.Ydr.Count > 0) ? $" (ydr {ix.Ydr.Count})" : "")} (LOD {Enumerable.Count(ix.Lods, (MappingLodBaker.LodRef r) => r.Level == 1)}, SLOD1 {Enumerable.Count(ix.Lods, (MappingLodBaker.LodRef r) => r.Level == 2)}, SLOD2 {Enumerable.Count(ix.Lods, (MappingLodBaker.LodRef r) => r.Level == 3)}), файлов {taken.Count} ({(double)bytes / 1048576.0:F1} МБ)");
		return ix.Lods.Count;
		void Chains(YmapFile ym, Func<string, bool> mine)
		{
			YmapEntityDef[] array = ym.AllEntities ?? Array.Empty<YmapEntityDef>();
			foreach (YmapEntityDef obj in array)
			{
				CEntityDef cEntityDef = obj._CEntityDef;
				if (obj.MloInstance == null && cEntityDef.parentIndex >= 0 && cEntityDef.lodLevel == rage__eLodType.LODTYPES_DEPTH_HD)
				{
					string text5 = Name(cEntityDef.archetypeName.Hash);
					if (mine(text5))
					{
						YmapFile ymapFile3 = ym;
						int parentIndex = cEntityDef.parentIndex;
						rage__eLodType lodLevel = cEntityDef.lodLevel;
						int num2 = 0;
						while (parentIndex >= 0 && num2 < 4)
						{
							rage__eLodType want = lodLevel + 1;
							YmapFile ymapFile4 = ymapFile3;
							if (!(ymapFile3.AllEntities ?? Array.Empty<YmapEntityDef>()).Any((YmapEntityDef x) => x._CEntityDef.lodLevel == want))
							{
								if (!byHash.TryGetValue(ymapFile3._CMapData.parent, out (string, bool) value7))
								{
									break;
								}
								YmapFile ymapFile5 = Load(value7);
								if (ymapFile5 == null)
								{
									break;
								}
								ymapFile4 = ymapFile5;
							}
							YmapEntityDef ymapEntityDef = ymapFile4.AllEntities?.ElementAtOrDefault(parentIndex);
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
							CBaseArchetypeDef? cBaseArchetypeDef = Def(cEntityDef2.archetypeName.Hash);
							if (cBaseArchetypeDef.HasValue)
							{
								CBaseArchetypeDef valueOrDefault = cBaseArchetypeDef.GetValueOrDefault();
								string text6 = FileOf(cEntityDef2.archetypeName.Hash, valueOrDefault);
								if (text6 != null)
								{
									(uint, int, int, int) key6 = (cEntityDef2.archetypeName.Hash, (int)MathF.Round(cEntityDef2.position.X * 10f), (int)MathF.Round(cEntityDef2.position.Y * 10f), (int)MathF.Round(cEntityDef2.position.Z * 10f));
									if (!refs.TryGetValue(key6, out MappingLodBaker.LodRef value8))
									{
										value8 = (refs[key6] = new MappingLodBaker.LodRef
										{
											Hash = cEntityDef2.archetypeName.Hash,
											Level = num3,
											Ydd = text6,
											Txd = Name(valueOrDefault.textureDictionary.Hash),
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
									if (!value8.Of.Contains(text5, StringComparer.OrdinalIgnoreCase))
									{
										value8.Of.Add(text5);
									}
								}
							}
							ymapFile3 = ymapFile4;
							parentIndex = cEntityDef2.parentIndex;
							lodLevel = cEntityDef2.lodLevel;
							num2++;
						}
					}
				}
			}
		}
		CBaseArchetypeDef? Def(uint h)
		{
			if (!b.Archetypes.TryGetValue(h, out Archetype value7))
			{
				if (!ai.ByHash.TryGetValue(h, out (string, Archetype) value8))
				{
					return null;
				}
				return value8.Item2._BaseArchetypeDef;
			}
			return value7._BaseArchetypeDef;
		}
		string? FileOf(uint num2, CBaseArchetypeDef cBaseArchetypeDef)
		{
			if (cBaseArchetypeDef.drawableDictionary.Hash != 0)
			{
				return Name(cBaseArchetypeDef.drawableDictionary.Hash);
			}
			string text5 = Name(cBaseArchetypeDef.assetName.Hash);
			if (text5.StartsWith("0x", StringComparison.Ordinal))
			{
				text5 = Name(num2);
			}
			if (text5.StartsWith("0x", StringComparison.Ordinal))
			{
				return null;
			}
			string text6 = Name(num2);
			ydrs[text5] = (text6.StartsWith("0x", StringComparison.Ordinal) ? $"hash_{num2:X8}" : text6.ToLowerInvariant());
			return text5;
		}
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
		YmapFile? Load((string name, bool dlc) k)
		{
			if (cache.TryGetValue(k, out YmapFile value7))
			{
				return value7;
			}
			try
			{
				if (k.dlc)
				{
					value7 = b.LoadYmap(k.name);
				}
				else
				{
					VanillaGameIndex.Hit hit = vi.Find(k.name);
					if (hit != null)
					{
						value7 = new YmapFile();
						value7.Load(VanillaGameIndex.Data(hit), hit.Entry);
					}
				}
			}
			catch
			{
				value7 = null;
			}
			return cache[k] = value7;
		}
		string Name(uint h)
		{
			if (!b.Names.TryGetValue(h, out string value7))
			{
				return vi.NameOfHash(h);
			}
			return value7;
		}
		bool Own(string model)
		{
			if (!b.HasModel(model))
			{
				if (b.ExteriorVanillaIsOwn(model) || gameOwn.Contains(model))
				{
					return b.ReadVanilla(model).HasValue;
				}
				return false;
			}
			return true;
		}
		bool Put(string file)
		{
			if (taken.Contains(file))
			{
				return true;
			}
			bool flag = b.Has(file) && !b.IsOutsideSource(file);
			byte[] array = (flag ? b.Read(file) : vi.Raw(file));
			if (array == null)
			{
				log("lod: нет " + file);
				return false;
			}
			if ((long)array.Length > 12582912L)
			{
				log($"lod: {file} {(double)array.Length / 1048576.0:F1} МБ - не берём");
				return false;
			}
			File.WriteAllBytes(Path.Combine(lodDir, file), array);
			taken.Add(file);
			bytes += array.Length;
			log($"lod: {file} {array.Length / 1024} КБ - {(flag ? "DLC места" : vi.Find(file)?.Path)}");
			return true;
		}
		bool PutModel(string name)
		{
			if (!ydrs.TryGetValue(name, out string value7))
			{
				return Put(name + ".ydd");
			}
			if (taken.Contains(name + ".ydd"))
			{
				return true;
			}
			bool flag = b.Has(name + ".ydr") && !b.IsOutsideSource(name + ".ydr");
			byte[] array = (flag ? b.Read(name + ".ydr") : vi.Raw(name + ".ydr"));
			if (array == null)
			{
				log("lod: нет " + name + ".ydr");
				return false;
			}
			byte[] array2;
			try
			{
				array2 = YdrAsYdd(array, value7);
			}
			catch (Exception ex)
			{
				log("lod: " + name + ".ydr - в ydd не перевелась: " + ex.Message);
				return false;
			}
			File.WriteAllBytes(Path.Combine(lodDir, name + ".ydd"), array2);
			taken.Add(name + ".ydd");
			bytes += array2.Length;
			if (!ix.Ydr.Contains(name, StringComparer.OrdinalIgnoreCase))
			{
				ix.Ydr.Add(name);
			}
			log($"lod: {name}.ydr {array.Length / 1024} КБ -> ydd из одной модели {value7} - {(flag ? "DLC места" : vi.Find(name + ".ydr")?.Path)}");
			return true;
		}
	}

	private static List<MappingLodBaker.PropInst> GameYmapHd(ArenaBase b, VanillaGameIndex vi, List<string> dlcYmaps, Func<uint, string> name, Func<uint, string?> txdOf, Func<(string, bool), YmapFile?> load, Action<YmapFile, Func<string, bool>> chains, Action<string> log)
	{
		List<MappingLodBaker.PropInst> list = new List<MappingLodBaker.PropInst>();
		Dictionary<string, HashSet<string>> models = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
		foreach (string item3 in ArenaBuilder.MapOverlayRpfs(b))
		{
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (var (text3, text4) in b.Files)
			{
				if ((text3.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || text3.EndsWith(".yft", StringComparison.OrdinalIgnoreCase)) && text4.Length > item3.Length + 1 && text4.StartsWith(item3 + "/", StringComparison.OrdinalIgnoreCase) && text4.IndexOf('/', item3.Length + 1) < 0)
				{
					hashSet.Add(Path.GetFileNameWithoutExtension(text3));
				}
			}
			if (hashSet.Count > 0)
			{
				models[Path.GetFileNameWithoutExtension(item3)] = hashSet;
			}
		}
		if (models.Count == 0)
		{
			return list;
		}
		HashSet<string> dlcFamilies = dlcYmaps.Select(Family).ToHashSet(StringComparer.OrdinalIgnoreCase);
		List<(string, string)> source = (from n in vi.Names
			where n.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase)
			select (n: n, fam: Family(n)) into c
			where !dlcFamilies.Contains(c.fam) && ArcOf(c.fam) != null
			where vi.FindAll(c.n).Any((VanillaGameIndex.Hit h) => !h.Path.StartsWith("server/", StringComparison.OrdinalIgnoreCase))
			select c).ToList();
		Dictionary<string, int> newest = source.GroupBy(((string n, string fam) c) => c.fam).ToDictionary((IGrouping<string, (string n, string fam)> g) => g.Key, (IGrouping<string, (string n, string fam)> g) => g.Max(((string n, string fam) c) => Variant(c.n)));
		HashSet<(string, int, int, int)> hashSet2 = new HashSet<(string, int, int, int)>();
		foreach (var item4 in source.Where(((string n, string fam) c) => Variant(c.n) == newest[c.fam]).OrderBy(((string n, string fam) c) => c.n, StringComparer.OrdinalIgnoreCase))
		{
			string item = item4.Item1;
			string item2 = item4.Item2;
			YmapFile ymapFile = load((item, false));
			if (ymapFile == null)
			{
				continue;
			}
			HashSet<string> hashSet3 = models[ArcOf(item2)];
			chains(ymapFile, hashSet3.Contains);
			int count = list.Count;
			YmapEntityDef[] array = ymapFile.AllEntities ?? Array.Empty<YmapEntityDef>();
			foreach (YmapEntityDef obj in array)
			{
				CEntityDef cEntityDef = obj._CEntityDef;
				bool flag = obj.MloInstance != null;
				if (!flag)
				{
					rage__eLodType lodLevel = cEntityDef.lodLevel;
					bool flag2 = ((lodLevel == rage__eLodType.LODTYPES_DEPTH_HD || lodLevel == rage__eLodType.LODTYPES_DEPTH_ORPHANHD) ? true : false);
					flag = !flag2;
				}
				if (!flag)
				{
					string text5 = name(cEntityDef.archetypeName.Hash);
					if (hashSet3.Contains(text5) && hashSet2.Add((text5.ToLowerInvariant(), (int)MathF.Round(cEntityDef.position.X * 10f), (int)MathF.Round(cEntityDef.position.Y * 10f), (int)MathF.Round(cEntityDef.position.Z * 10f))))
					{
						list.Add(new MappingLodBaker.PropInst
						{
							A = text5.ToLowerInvariant(),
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
							Tint = (int)cEntityDef.tintValue,
							Txd = txdOf(cEntityDef.archetypeName.Hash)
						});
					}
				}
			}
			if (list.Count > count)
			{
				log($"lod: ближние модели места из ymap игры {item}: {list.Count - count} ({string.Join(", ", (from i in list.Skip(count)
					select i.A).Distinct())})");
			}
		}
		return list;
		string? ArcOf(string fam)
		{
			return models.Keys.FirstOrDefault((string a) => fam.Equals(a, StringComparison.OrdinalIgnoreCase) || fam.StartsWith(a + "_", StringComparison.OrdinalIgnoreCase));
		}
		static string Family(string ymap)
		{
			string text6 = Path.GetFileNameWithoutExtension(ymap).ToLowerInvariant();
			string[] array2 = new string[4] { "bkr_", "hei_", "lr_", "mp_" };
			foreach (string text7 in array2)
			{
				if (text6.StartsWith(text7, StringComparison.Ordinal))
				{
					string text8 = text6;
					int length = text7.Length;
					return text8.Substring(length, text8.Length - length);
				}
			}
			return text6;
		}
		static int Variant(string ymap)
		{
			string text6 = Path.GetFileName(ymap).ToLowerInvariant();
			if (text6.StartsWith("bkr_"))
			{
				return 4;
			}
			if (text6.StartsWith("lr_"))
			{
				return 3;
			}
			if (text6.StartsWith("hei_"))
			{
				return 2;
			}
			if (text6.StartsWith("mp_"))
			{
				return 1;
			}
			return 0;
		}
	}

	private static void OrphanLods(ArenaBase b, List<string> dlcYmaps, Func<string, YmapFile?> load, Func<uint, string> name, Func<uint, CBaseArchetypeDef?> def, Func<uint, CBaseArchetypeDef, string?> fileOf, Dictionary<(uint, int, int, int), MappingLodBaker.LodRef> refs, Action<string> log)
	{
		List<(CEntityDef, string, CBaseArchetypeDef)> list = new List<(CEntityDef, string, CBaseArchetypeDef)>();
		foreach (string dlcYmap in dlcYmaps)
		{
			YmapFile ymapFile = load(dlcYmap);
			if (ymapFile == null)
			{
				continue;
			}
			YmapEntityDef[] array = ymapFile.AllEntities ?? Array.Empty<YmapEntityDef>();
			foreach (YmapEntityDef obj in array)
			{
				CEntityDef cEntityDef = obj._CEntityDef;
				bool flag = obj.MloInstance != null;
				if (!flag)
				{
					rage__eLodType lodLevel = cEntityDef.lodLevel;
					bool flag2 = ((lodLevel == rage__eLodType.LODTYPES_DEPTH_HD || lodLevel == rage__eLodType.LODTYPES_DEPTH_ORPHANHD) ? true : false);
					flag = !flag2;
				}
				if (flag)
				{
					continue;
				}
				string text = name(cEntityDef.archetypeName.Hash);
				if (b.HasModel(text))
				{
					CBaseArchetypeDef? cBaseArchetypeDef = def(cEntityDef.archetypeName.Hash);
					if (cBaseArchetypeDef.HasValue)
					{
						CBaseArchetypeDef valueOrDefault = cBaseArchetypeDef.GetValueOrDefault();
						list.Add((cEntityDef, text, valueOrDefault));
					}
				}
			}
		}
		foreach (var item4 in list)
		{
			CEntityDef item = item4.Item1;
			string item2 = item4.Item2;
			CBaseArchetypeDef item3 = item4.Item3;
			if (item.lodLevel != rage__eLodType.LODTYPES_DEPTH_ORPHANHD || item.lodDist < 300f || !item2.EndsWith("_lod", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string text2 = fileOf(item.archetypeName.Hash, item3);
			if (text2 == null)
			{
				continue;
			}
			(Vector3, Vector3) tuple = Box(item, item3, 2f);
			Vector3 lo = tuple.Item1;
			Vector3 hi = tuple.Item2;
			List<string> list2 = list.Where(((CEntityDef d, string model, CBaseArchetypeDef bd) x) => x.d.lodDist < 300f && !x.model.Contains("_lod", StringComparison.OrdinalIgnoreCase)).Where(((CEntityDef d, string model, CBaseArchetypeDef bd) x) =>
			{
				var (vector, vector2) = Box(x.d, x.bd, 0f);
				return vector.X <= hi.X && vector2.X >= lo.X && vector.Y <= hi.Y && vector2.Y >= lo.Y && vector.Z <= hi.Z && vector2.Z >= lo.Z;
			}).Select(((CEntityDef d, string model, CBaseArchetypeDef bd) x) => x.model)
				.Distinct(StringComparer.OrdinalIgnoreCase)
				.ToList();
			if (list2.Count != 0)
			{
				(uint, int, int, int) key = (item.archetypeName.Hash, (int)MathF.Round(item.position.X * 10f), (int)MathF.Round(item.position.Y * 10f), (int)MathF.Round(item.position.Z * 10f));
				if (!refs.ContainsKey(key))
				{
					refs[key] = new MappingLodBaker.LodRef
					{
						Hash = item.archetypeName.Hash,
						Level = 1,
						Ydd = text2,
						Txd = name(item3.textureDictionary.Hash),
						P = new float[3]
						{
							item.position.X,
							item.position.Y,
							item.position.Z
						},
						Q = new float[4]
						{
							item.rotation.X,
							item.rotation.Y,
							item.rotation.Z,
							item.rotation.W
						},
						S = new float[3] { item.scaleXY, item.scaleXY, item.scaleZ },
						Of = list2
					};
					log($"lod: сирота {item2} (ORPHANHD до {item.lodDist:F0} м) - LOD ур.1 для {string.Join(", ", list2)}");
				}
			}
		}
		(Vector3 min, Vector3 max) Box(CEntityDef d, CBaseArchetypeDef bd, float pad)
		{
			ArenaEntity arenaEntity = b.Outdoor(d);
			Vector3 vector = new Vector3(float.MaxValue);
			Vector3 vector2 = new Vector3(float.MinValue);
			for (int j = 0; j < 8; j++)
			{
				Vector3 value = new Vector3(((j & 1) == 0) ? bd.bbMin.X : bd.bbMax.X, ((j & 2) == 0) ? bd.bbMin.Y : bd.bbMax.Y, ((j & 4) == 0) ? bd.bbMin.Z : bd.bbMax.Z) * arenaEntity.Scale;
				Vector3 value2 = arenaEntity.Position + Vector3.Transform(value, arenaEntity.Orientation);
				vector = Vector3.Min(vector, value2);
				vector2 = Vector3.Max(vector2, value2);
			}
			return (min: vector - new Vector3(pad), max: vector2 + new Vector3(pad));
		}
	}

	public static byte[] YdrAsYdd(byte[] ydr, string item)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_ydr2ydd_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			YdrFile ydrFile = new YdrFile();
			ydrFile.Load(ydr);
			if (ydrFile.Drawable == null)
			{
				throw new InvalidDataException("нет модели");
			}
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(YdrXml.GetXml(ydrFile, text));
			XmlElement documentElement = xmlDocument.DocumentElement;
			if (documentElement.SelectSingleNode("Name") is XmlElement xmlElement)
			{
				xmlElement.InnerText = item;
			}
			else
			{
				XmlElement xmlElement2 = xmlDocument.CreateElement("Name");
				xmlElement2.InnerText = item;
				documentElement.PrependChild(xmlElement2);
			}
			XmlDocument xmlDocument2 = new XmlDocument();
			xmlDocument2.LoadXml("<DrawableDictionary><Item>" + documentElement.InnerXml + "</Item></DrawableDictionary>");
			byte[] data = XmlMeta.GetData(xmlDocument2, MetaFormat.Ydd, text);
			if (data == null || data.Length == 0)
			{
				throw new InvalidOperationException("ydd не собрался");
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

	public static byte[] YddAsYdr(byte[] ydd)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_ydd2ydr_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			YddFile yddFile = new YddFile();
			yddFile.Load(ydd);
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(YddXml.GetXml(yddFile, text));
			XmlNodeList xmlNodeList = xmlDocument.DocumentElement.SelectNodes("Item");
			if (xmlNodeList.Count != 1)
			{
				throw new InvalidDataException($"моделей в ydd {xmlNodeList.Count}, а не одна");
			}
			XmlDocument xmlDocument2 = new XmlDocument();
			xmlDocument2.LoadXml("<Drawable>" + xmlNodeList[0].InnerXml + "</Drawable>");
			byte[] data = XmlMeta.GetData(xmlDocument2, MetaFormat.Ydr, text);
			if (data == null || data.Length == 0)
			{
				throw new InvalidOperationException("ydr не собрался");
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
}
