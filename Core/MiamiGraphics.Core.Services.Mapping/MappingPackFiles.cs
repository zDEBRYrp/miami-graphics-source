using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Injector;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingPackFiles
{
	public static List<string> OwnYtyps(IEnumerable<string> rootNames)
	{
		return rootNames.Where((string n) => n.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase) && !IsVanillaYtyp(n)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy((string n) => n, StringComparer.OrdinalIgnoreCase)
			.ToList();
	}

	public static List<string> OwnYtyps(byte[] open)
	{
		using MemoryStream stream = new MemoryStream(open, writable: false);
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, "place.rpf", leaveOpen: true);
		List<IArchiveFile> source = rageArchiveWrapper.Root.GetFiles().ToList();
		HashSet<uint> vanillaModels = new HashSet<uint>(from n in source.Select((IArchiveFile f) => f.Name ?? "").Where((string n) =>
			{
				switch (Path.GetExtension(n).ToLowerInvariant())
				{
				case ".ydr":
				case ".yft":
				case ".ydd":
					return true;
				default:
					return false;
				}
			})
			select Path.GetFileNameWithoutExtension(n).ToLowerInvariant() into n
			where n.StartsWith("prop_") || n.StartsWith("p_") || n.StartsWith("v_")
			select JenkHash.GenHash(n));
		List<string> list = new List<string>();
		foreach (string name in OwnYtyps(source.Select((IArchiveFile f) => f.Name ?? "")))
		{
			try
			{
				YtypFile ytypFile = new YtypFile();
				ytypFile.Load(PatchCustomizationSupport.GetRealFileBytes(source.First((IArchiveFile f) => name.Equals(f.Name, StringComparison.OrdinalIgnoreCase))));
				Archetype[] array = ytypFile.AllArchetypes ?? Array.Empty<Archetype>();
				if (array.Length != 0 && !array.Any((Archetype a) => a is MloArchetype || vanillaModels.Contains(a._BaseArchetypeDef.assetName.Hash)))
				{
					list.Add(name);
				}
			}
			catch
			{
			}
		}
		return list;
	}

	internal static bool IsVanillaYtyp(string name)
	{
		string text = Path.GetFileNameWithoutExtension(name).ToLowerInvariant();
		if (text.StartsWith("hei_"))
		{
			string text2 = text;
			text = text2.Substring(4, text2.Length - 4);
		}
		if (!ModPackSanitizer.IsVanillaLikeName(text) && !text.StartsWith("int_") && !text.StartsWith("lev_des") && !text.Contains("_metadata_"))
		{
			return text.EndsWith("_strm");
		}
		return true;
	}

	public static byte[] StripForeign(MappingLocation loc, byte[] open, Action<string>? info = null, Action<string>? warn = null)
	{
		return StripForeign(loc, open, info, warn, (byte[] o) => (res: ModPackSanitizer.Sanitize(o, loc.Id + ".rpf", out List<string> removed, seal: false, loc.IsSignature), removed: removed), (byte[] o) => (res: WithoutOtherPlaces(loc, o, out List<string> removed), removed: removed));
	}

	internal static byte[] StripForeign(MappingLocation loc, byte[] open, Action<string>? info, Action<string>? warn, Func<byte[], (byte[] res, List<string> removed)> sanitize, Func<byte[], (byte[] res, List<string> removed)> withoutOther)
	{
		byte[] array;
		try
		{
			List<string> list;
			(array, list) = sanitize(open);
			if (list.Count > 0)
			{
				info?.Invoke($"снято {list.Count} ({string.Join(", ", list.Take(8))})");
			}
		}
		catch (Exception ex)
		{
			warn?.Invoke("заглушки не сняты - " + ex.Message);
			return open;
		}
		try
		{
			List<string> list2;
			(array, list2) = withoutOther(array);
			if (list2.Count > 0)
			{
				info?.Invoke("файлы другого места сняты (" + string.Join(", ", list2.Take(8)) + ")");
			}
		}
		catch (Exception ex2)
		{
			warn?.Invoke("файлы другого места не сняты - " + ex2.Message);
		}
		return array;
	}

	public static byte[] WithoutOtherPlaces(MappingLocation loc, byte[] open, out List<string> removed)
	{
		List<MappingLocation> others = MappingLocations.Others(loc).ToList();
		return RemoveFiles(open, Foreign, out removed);
		bool Foreign(string n)
		{
			if (!loc.IsSignature(n) && !MappingLodMerge.IsLodFileName(n) && !loc.Core.Contains(Path.GetFileNameWithoutExtension(n).Split('+')[0], StringComparer.OrdinalIgnoreCase))
			{
				return others.Any((MappingLocation l) => l.IsSignature(n));
			}
			return false;
		}
	}

	internal static byte[] RemoveFiles(byte[] open, Func<string, bool> victim, out List<string> removed)
	{
		removed = new List<string>();
		string text = Path.Combine(Path.GetTempPath(), "mg_mapping_own_" + Guid.NewGuid().ToString("N") + ".rpf");
		try
		{
			File.WriteAllBytes(text, open);
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(text))
			{
				List<(RageArchiveDirectory7 dir, IRageArchiveEntry7 f)> victims = new List<(RageArchiveDirectory7, IRageArchiveEntry7)>();
				Walk(rageArchiveWrapper.archive_.Root);
				if (victims.Count == 0)
				{
					return open;
				}
				foreach (var (rageArchiveDirectory, rageArchiveEntry) in victims)
				{
					rageArchiveDirectory.Files.Remove(rageArchiveEntry);
					removed.Add(rageArchiveEntry.Name);
				}
				rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
				rageArchiveWrapper.Flush();
				void Walk(RageArchiveDirectory7 dir)
				{
					foreach (IRageArchiveEntry7 file in dir.Files)
					{
						if (victim(file.Name ?? ""))
						{
							victims.Add((dir, file));
						}
					}
					foreach (RageArchiveDirectory7 directory in dir.Directories)
					{
						Walk(directory);
					}
				}
			}
			return File.ReadAllBytes(text);
		}
		finally
		{
			try
			{
				if (File.Exists(text))
				{
					File.Delete(text);
				}
			}
			catch
			{
			}
		}
	}

	public static List<string> VanillaPlaceFiles(MappingLocation loc, string coreDir)
	{
		List<string> list = (from n in (from n in Directory.EnumerateFiles(coreDir).Select(Path.GetFileName)
				where n != null
				select (n)).Where((string n) =>
			{
				switch (Path.GetExtension(n).ToLowerInvariant())
				{
				case ".ydr":
				case ".yft":
				case ".ydd":
				case ".ytd":
				case ".ytyp":
					return true;
				default:
					return false;
				}
			})
			where !n.Equals("core_shared.ytd", StringComparison.OrdinalIgnoreCase) && !n.StartsWith("miami_", StringComparison.OrdinalIgnoreCase)
			select n).ToList();
		HashSet<string> core = new HashSet<string>(loc.Core.Select((string c) => c.ToLowerInvariant()));
		HashSet<string> hashSet = new HashSet<string>(list.Where((string n) => loc.IsSignature(n) || (IsModel(n) && core.Contains(Bare(n)))), StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet2 = new HashSet<string>(hashSet.Where(IsModel).Select(Bare));
		foreach (string item in list)
		{
			if (IsHd(item) && hashSet2.Contains(Bare(item)))
			{
				hashSet.Add(item);
			}
		}
		HashSet<uint> hashSet3 = new HashSet<uint>(hashSet2.Select((string m) => JenkHash.GenHash(m)));
		HashSet<uint> hashSet4 = new HashSet<uint>();
		foreach (string item2 in list.Where((string n) => n.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase)))
		{
			try
			{
				YtypFile ytypFile = new YtypFile();
				ytypFile.Load(File.ReadAllBytes(Path.Combine(coreDir, item2)));
				Archetype[] array = ytypFile.AllArchetypes ?? Array.Empty<Archetype>();
				for (int num = 0; num < array.Length; num++)
				{
					CBaseArchetypeDef baseArchetypeDef = array[num]._BaseArchetypeDef;
					if ((hashSet3.Contains(baseArchetypeDef.assetName.Hash) || hashSet3.Contains(baseArchetypeDef.name.Hash)) && baseArchetypeDef.textureDictionary.Hash != 0)
					{
						hashSet4.Add(baseArchetypeDef.textureDictionary.Hash);
					}
				}
			}
			catch
			{
			}
		}
		foreach (string item3 in list)
		{
			if (item3.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase) && !IsHd(item3) && hashSet4.Contains(JenkHash.GenHash(Bare(item3))))
			{
				hashSet.Add(item3);
			}
		}
		HashSet<string> hashSet5 = PlaceOwnModels(loc, coreDir, list);
		foreach (string item4 in list)
		{
			if ((IsModel(item4) || IsHd(item4)) && hashSet5.Contains(Bare(item4)))
			{
				hashSet.Add(item4);
			}
		}
		foreach (string item5 in OwnTxds(coreDir, list, hashSet5, new HashSet<string>(hashSet.Where(IsModel).Select(Bare))))
		{
			hashSet.Add(item5);
		}
		if (loc.Id == MappingLocations.Lamps.Id && list.Contains("v_traffic_lights.ytyp", StringComparer.OrdinalIgnoreCase))
		{
			hashSet.Add("v_traffic_lights.ytyp");
		}
		List<string> list2 = list.Where(hashSet.Contains).OrderBy((string n) => n, StringComparer.OrdinalIgnoreCase).ToList();
		list2.AddRange(from n in MappingLodMerge.PlaceLodFiles(coreDir)
			select "lod/" + n);
		return list2;
		static string Bare(string n)
		{
			string text = Path.GetFileNameWithoutExtension(n).ToLowerInvariant();
			int num2 = text.IndexOf('+');
			if (num2 <= 0)
			{
				return text;
			}
			return text.Substring(0, num2);
		}
		static bool IsHd(string n)
		{
			if (!n.Contains("+hidr.", StringComparison.OrdinalIgnoreCase))
			{
				return n.Contains("+hifr.", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
		static bool IsModel(string n)
		{
			switch (Path.GetExtension(n).ToLowerInvariant())
			{
			case ".ydr":
			case ".yft":
			case ".ydd":
				return true;
			default:
				return false;
			}
		}
	}

	internal static HashSet<string> PlaceOwnModels(MappingLocation loc, string coreDir, IReadOnlyCollection<string> files)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, string> models = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (string file in files)
		{
			bool flag;
			switch (Path.GetExtension(file).ToLowerInvariant())
			{
			case ".ydr":
			case ".yft":
			case ".ydd":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag && !file.Contains('+'))
			{
				models[Path.GetFileNameWithoutExtension(file).ToLowerInvariant()] = file;
			}
		}
		if (models.Count == 0)
		{
			return hashSet;
		}
		List<MappingLocation> others = MappingLocations.Others(loc).ToList();
		string path = Path.Combine(coreDir, "entities.json");
		if (loc.Sites.Length != 0 && File.Exists(path))
		{
			try
			{
				using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(path));
				if (jsonDocument.RootElement.TryGetProperty("entities", out var value) && value.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement item in value.EnumerateArray())
					{
						if (!item.TryGetProperty("a", out var value2))
						{
							continue;
						}
						string text = value2.GetString();
						if (text == null || text.Length <= 0 || !item.TryGetProperty("p", out var value3) || value3.ValueKind != JsonValueKind.Array || value3.GetArrayLength() < 2)
						{
							continue;
						}
						string text2 = text.ToLowerInvariant();
						if (models.ContainsKey(text2) && !IsLibraryProp(text2, loc) && Own(text2))
						{
							float x = value3[0].GetSingle();
							float y = value3[1].GetSingle();
							if (loc.Sites.Any((MappingSite s) => Math.Sqrt((x - s.Center.X) * (x - s.Center.X) + (y - s.Center.Y) * (y - s.Center.Y)) <= (double)((s.EditRadius > 0f) ? s.EditRadius : s.Radius)))
							{
								hashSet.Add(text2);
							}
						}
					}
				}
			}
			catch
			{
			}
		}
		if (!string.IsNullOrEmpty(loc.Mlo) && loc.ViewTokens.Length != 0)
		{
			uint num = JenkHash.GenHash(loc.Mlo.ToLowerInvariant());
			HashSet<uint> hashSet2 = new HashSet<uint>();
			foreach (string item2 in files.Where((string n) => n.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase)))
			{
				try
				{
					YtypFile ytypFile = new YtypFile();
					ytypFile.Load(File.ReadAllBytes(Path.Combine(coreDir, item2)));
					Archetype[] array = ytypFile.AllArchetypes ?? Array.Empty<Archetype>();
					for (int num2 = 0; num2 < array.Length; num2++)
					{
						if (!(array[num2] is MloArchetype mloArchetype) || mloArchetype._BaseArchetypeDef.name.Hash != num)
						{
							continue;
						}
						MCEntityDef[] array2 = mloArchetype.entities ?? Array.Empty<MCEntityDef>();
						foreach (MCEntityDef mCEntityDef in array2)
						{
							hashSet2.Add(mCEntityDef._Data.archetypeName.Hash);
						}
						MCMloEntitySet[] array3 = mloArchetype.entitySets ?? Array.Empty<MCMloEntitySet>();
						for (int num3 = 0; num3 < array3.Length; num3++)
						{
							array2 = array3[num3].Entities ?? Array.Empty<MCEntityDef>();
							foreach (MCEntityDef mCEntityDef2 in array2)
							{
								hashSet2.Add(mCEntityDef2._Data.archetypeName.Hash);
							}
						}
					}
				}
				catch
				{
				}
			}
			foreach (string key in models.Keys)
			{
				if (hashSet2.Contains(JenkHash.GenHash(key)) && !IsLibraryProp(key, loc) && Own(key))
				{
					hashSet.Add(key);
				}
			}
		}
		return hashSet;
		bool Other(string m)
		{
			return others.Any((MappingLocation l) => l.Core.Contains(m, StringComparer.OrdinalIgnoreCase) || l.IsSignature(models[m]));
		}
		bool Own(string m)
		{
			if (!loc.Core.Contains(m, StringComparer.OrdinalIgnoreCase) && !m.StartsWith("miami_"))
			{
				return !Other(m);
			}
			return false;
		}
	}

	internal static bool IsLibraryProp(string model, MappingLocation? loc = null)
	{
		string m = model.ToLowerInvariant();
		if (loc != null && loc.ViewTokens.Any(((string Token, string View) t) => m.Contains(t.Token, StringComparison.OrdinalIgnoreCase)))
		{
			return false;
		}
		if (!m.StartsWith("prop_") && !m.StartsWith("p_") && !m.StartsWith("v_"))
		{
			return m.Contains("_prop_");
		}
		return true;
	}

	private static IEnumerable<string> OwnTxds(string coreDir, IReadOnlyCollection<string> files, HashSet<string> own, HashSet<string> kept)
	{
		if (own.Count == 0)
		{
			yield break;
		}
		HashSet<uint> hashSet = new HashSet<uint>(own.Select((string m) => JenkHash.GenHash(m)));
		HashSet<uint> hashSet2 = new HashSet<uint>(from m in kept.Concat(own)
			select JenkHash.GenHash(m));
		HashSet<uint> wanted = new HashSet<uint>();
		HashSet<uint> hashSet3 = new HashSet<uint>();
		foreach (string item in files.Where((string n) => n.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase)))
		{
			try
			{
				YtypFile ytypFile = new YtypFile();
				ytypFile.Load(File.ReadAllBytes(Path.Combine(coreDir, item)));
				Archetype[] array = ytypFile.AllArchetypes ?? Array.Empty<Archetype>();
				foreach (Archetype archetype in array)
				{
					CBaseArchetypeDef baseArchetypeDef = archetype._BaseArchetypeDef;
					if (baseArchetypeDef.textureDictionary.Hash != 0 && !(archetype is MloArchetype))
					{
						if (hashSet.Contains(baseArchetypeDef.assetName.Hash) || hashSet.Contains(baseArchetypeDef.name.Hash))
						{
							wanted.Add(baseArchetypeDef.textureDictionary.Hash);
						}
						if (!hashSet2.Contains(baseArchetypeDef.assetName.Hash) && !hashSet2.Contains(baseArchetypeDef.name.Hash))
						{
							hashSet3.Add(baseArchetypeDef.textureDictionary.Hash);
						}
					}
				}
			}
			catch
			{
			}
		}
		wanted.ExceptWith(hashSet3);
		foreach (string file in files)
		{
			if (!file.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string text = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
			int num2 = text.IndexOf('+');
			object obj2;
			if (num2 > 0)
			{
				string text2 = text;
				int num = num2;
				if (text2.Substring(num, text2.Length - num) == "+hi")
				{
					obj2 = text.Substring(0, num2);
					goto IL_02be;
				}
			}
			obj2 = ((num2 > 0) ? null : text);
			goto IL_02be;
			IL_02be:
			string text3 = (string)obj2;
			if (text3 != null && wanted.Contains(JenkHash.GenHash(text3)))
			{
				yield return file;
			}
		}
	}
}
