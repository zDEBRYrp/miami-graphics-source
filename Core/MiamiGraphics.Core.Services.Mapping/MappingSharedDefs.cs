using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Services.Arena;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingSharedDefs
{
	public sealed class Context
	{
		private readonly Dictionary<uint, string> _names = new Dictionary<uint, string>();

		private readonly HashSet<uint> _models = new HashSet<uint>();

		private HashSet<string>? _stubs;

		public MappingLocation Loc { get; }

		public ArenaBase Plain { get; }

		public IReadOnlyDictionary<string, byte[]> Overlay { get; }

		public HashSet<uint> InPlace { get; }

		public HashSet<uint> PlaceMlos { get; } = new HashSet<uint>();

		public Func<string, byte[]?>? Vanilla { get; init; }

		public List<string>? Notes { get; init; }

		public Context(MappingLocation loc, ArenaBase plain, IReadOnlyDictionary<string, byte[]> overlay, HashSet<uint> inPlace)
		{
			Loc = loc;
			Plain = plain;
			Overlay = overlay;
			InPlace = inPlace;
			foreach (KeyValuePair<uint, string> name in plain.Names)
			{
				if (!name.Value.StartsWith("0x", StringComparison.Ordinal))
				{
					_names.TryAdd(name.Key, name.Value);
				}
			}
			foreach (string item in plain.Files.Keys.Concat(overlay.Keys))
			{
				AddFileName(item);
			}
			foreach (string key in overlay.Keys)
			{
				bool flag;
				switch (Path.GetExtension(key).ToLowerInvariant())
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
				if (!flag)
				{
					continue;
				}
				foreach (uint item2 in NameHashes(key))
				{
					_models.Add(item2);
				}
			}
			if (loc.Mlo != null)
			{
				PlaceMlos.Add(JenkHash.GenHash(loc.Mlo.ToLowerInvariant()));
			}
		}

		private void AddFileName(string file)
		{
			string text = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
			_names.TryAdd(JenkHash.GenHash(text), text);
			int num = text.IndexOf('+');
			if (num > 0)
			{
				_names.TryAdd(JenkHash.GenHash(text.Substring(0, num)), text.Substring(0, num));
			}
		}

		public string? Name(uint hash)
		{
			if (hash == 0 || !_names.TryGetValue(hash, out string value))
			{
				return null;
			}
			return value;
		}

		public bool ShipsModel(uint hash)
		{
			if (hash == 0 || !_models.Contains(hash))
			{
				return false;
			}
			if (_stubs == null)
			{
				_stubs = new HashSet<string>(ModPackSanitizer.StubFiles(Overlay), StringComparer.OrdinalIgnoreCase);
			}
			return Overlay.Keys.Any((string n) =>
			{
				bool flag;
				switch (Path.GetExtension(n).ToLowerInvariant())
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
				return flag && !_stubs.Contains(n) && NameHashes(n).Contains(hash);
			});
		}

		public void Note(string s)
		{
			Notes?.Add(s);
		}
	}

	private static readonly HashSet<string> SkipMembers = new HashSet<string>(StringComparer.Ordinal)
	{
		"OwnerMlo", "Owner", "Parent", "ScenarioRegion", "Index", "ForceVisible", "BBMin_CW", "BBMax_CW", "Archetype", "Ymap",
		"Ytyp"
	};

	public static bool IsPlace(Context c, Archetype a)
	{
		CBaseArchetypeDef baseArchetypeDef = a._BaseArchetypeDef;
		if (a is MloArchetype)
		{
			if (!c.PlaceMlos.Contains(baseArchetypeDef.name.Hash))
			{
				return c.PlaceMlos.Contains(a.Hash);
			}
			return true;
		}
		string[] names = (from n in new string[2]
			{
				c.Name(baseArchetypeDef.name.Hash),
				c.Name(baseArchetypeDef.assetName.Hash)
			}
			where n != null
			select (n)).Distinct().ToArray();
		if (names.Length == 0)
		{
			return false;
		}
		MappingLocation loc = c.Loc;
		if (names.Any((string n) => loc.Core.Contains(n, StringComparer.OrdinalIgnoreCase) || IsSignatureModel(loc, n)))
		{
			return true;
		}
		if (MappingLocations.Others(loc).Any((MappingLocation l) => names.Any((string n) => l.Core.Contains(n, StringComparer.OrdinalIgnoreCase) || IsSignatureModel(l, n))))
		{
			return false;
		}
		if (names.Any((string n) => IsLibraryProp(n, loc)))
		{
			return false;
		}
		if (!c.InPlace.Contains(baseArchetypeDef.name.Hash))
		{
			return c.InPlace.Contains(a.Hash);
		}
		return true;
	}

	private static bool IsSignatureModel(MappingLocation loc, string bare)
	{
		if (!loc.IsSignature(bare + ".ydr") && !loc.IsSignature(bare + ".yft"))
		{
			return loc.IsSignature(bare + ".ydd");
		}
		return true;
	}

	internal static bool IsLibraryProp(string model, MappingLocation loc)
	{
		string m = model.ToLowerInvariant();
		if (loc.ViewTokens.Any(((string Token, string View) t) => m.Contains(t.Token, StringComparison.OrdinalIgnoreCase)))
		{
			return false;
		}
		if (!m.StartsWith("prop_") && !m.StartsWith("p_") && !m.StartsWith("v_"))
		{
			return m.Contains("_prop_");
		}
		return true;
	}

	internal static bool IsGameName(string file)
	{
		string text = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
		if (Game(text))
		{
			return true;
		}
		int num = text.IndexOf('_');
		if (num > 0 && num <= 4)
		{
			string text2 = text;
			int num2 = num + 1;
			return Game(text2.Substring(num2, text2.Length - num2));
		}
		return false;
		static bool Game(string s)
		{
			if (!ModPackSanitizer.IsVanillaLikeName(s) && !s.StartsWith("int_") && !s.StartsWith("lev_des") && !s.Contains("_metadata_") && !s.Contains("_strm") && !s.Contains("_critical_") && !s.Contains("_long_"))
			{
				return Regex.IsMatch(s, "^[a-z]{2,3}\\d_(\\d|rd)");
			}
			return true;
		}
	}

	public static byte[]? MergeYtyp(Context c, string name, YtypFile redux, byte[] vanilla, IReadOnlySet<uint>? movedOut = null)
	{
		YtypFile ytypFile = new YtypFile();
		ytypFile.Load(vanilla);
		List<Archetype> list = (ytypFile.AllArchetypes ?? Array.Empty<Archetype>()).ToList();
		Dictionary<uint, int> dictionary = new Dictionary<uint, int>();
		for (int i = 0; i < list.Count; i++)
		{
			dictionary.TryAdd(list[i]._BaseArchetypeDef.name.Hash, i);
		}
		List<string> list2 = new List<string>();
		List<string> list3 = new List<string>();
		int num = 0;
		int num2 = list.Count;
		Archetype[] array = redux.AllArchetypes ?? Array.Empty<Archetype>();
		foreach (Archetype archetype in array)
		{
			uint hash = archetype._BaseArchetypeDef.name.Hash;
			if (dictionary.TryGetValue(hash, out var value))
			{
				num2--;
				if (!Same(archetype, list[value]))
				{
					if (!IsPlace(c, archetype))
					{
						num++;
						continue;
					}
					list[value] = archetype;
					list2.Add(c.Name(hash) ?? $"0x{hash:X8}");
				}
			}
			else if (WantNew(c, archetype))
			{
				dictionary[hash] = list.Count;
				list.Add(archetype);
				list3.Add(c.Name(hash) ?? $"0x{hash:X8}");
			}
			else
			{
				num++;
			}
		}
		HashSet<uint> present = new HashSet<uint>((redux.AllArchetypes ?? Array.Empty<Archetype>()).Select((Archetype a) => a._BaseArchetypeDef.name.Hash));
		int num3 = ((movedOut != null) ? list.RemoveAll((Archetype a) => movedOut.Contains(a._BaseArchetypeDef.name.Hash) && !present.Contains(a._BaseArchetypeDef.name.Hash)) : 0);
		int num4 = ((!(c.Loc.View == "studio")) ? list.RemoveAll((Archetype a) =>
		{
			uint hash2 = a._BaseArchetypeDef.name.Hash;
			return !present.Contains(hash2) && !(a is MloArchetype) && IsPlace(c, a) && !c.ShipsModel(a._BaseArchetypeDef.assetName.Hash) && !c.ShipsModel(hash2);
		}) : 0);
		if (list2.Count + list3.Count + num3 + num4 == 0)
		{
			c.Note($"общий ytyp не нужен месту: {name} (чужих правок {num}, убрано редуксом {Math.Max(num2, 0)})");
			return null;
		}
		ytypFile.AllArchetypes = list.ToArray();
		byte[] result = ytypFile.Save();
		c.Note($"общий ytyp как в игре + место: {name} (своих {list2.Count}{((list3.Count > 0) ? $", новых {list3.Count}" : "")}{((num3 > 0) ? $", в своём ytyp {num3}" : "")}{((num4 > 0) ? $", убрано автором {num4}" : "")}, чужих правок снято {num})");
		return result;
	}

	public static bool WantNew(Context c, Archetype a)
	{
		CBaseArchetypeDef baseArchetypeDef = a._BaseArchetypeDef;
		if (c.Plain.Archetypes.ContainsKey(baseArchetypeDef.name.Hash) || c.Plain.Archetypes.ContainsKey(a.Hash))
		{
			return false;
		}
		if (!c.InPlace.Contains(baseArchetypeDef.name.Hash) && !c.InPlace.Contains(a.Hash))
		{
			return false;
		}
		if (a is MloArchetype)
		{
			return true;
		}
		string text = c.Name(baseArchetypeDef.name.Hash) ?? c.Name(baseArchetypeDef.assetName.Hash);
		if (text == null || !IsLibraryProp(text, c.Loc))
		{
			return true;
		}
		if (!c.ShipsModel(baseArchetypeDef.assetName.Hash) && !c.ShipsModel(baseArchetypeDef.name.Hash))
		{
			return c.ShipsModel(baseArchetypeDef.drawableDictionary.Hash);
		}
		return true;
	}

	public static byte[] OwnYtyp(Context c, string name, YtypFile redux, byte[] bytes)
	{
		Archetype[] array = redux.AllArchetypes ?? Array.Empty<Archetype>();
		Archetype[] array2 = array.Where((Archetype a) => (!c.Plain.Archetypes.ContainsKey(a._BaseArchetypeDef.name.Hash) && !c.Plain.Archetypes.ContainsKey(a.Hash)) || IsPlace(c, a)).ToArray();
		if (array2.Length == array.Length)
		{
			return bytes;
		}
		c.Note($"свой ytyp без архетипов игры: {name} (снято {array.Length - array2.Length})");
		redux.AllArchetypes = array2;
		return redux.Save();
	}

	public static bool Same(Archetype a, Archetype b)
	{
		if (a.GetType() != b.GetType())
		{
			return false;
		}
		try
		{
			if (!Eq(a._BaseArchetypeDef, b._BaseArchetypeDef, 0) || !Eq(a.Extensions, b.Extensions, 0))
			{
				return false;
			}
			if (a is TimeArchetype timeArchetype && b is TimeArchetype timeArchetype2)
			{
				return Eq(timeArchetype._TimeArchetypeDef._TimeArchetypeDef, timeArchetype2._TimeArchetypeDef._TimeArchetypeDef, 0);
			}
			if (a is MloArchetype mloArchetype && b is MloArchetype mloArchetype2)
			{
				return Eq(mloArchetype._MloArchetypeDef._MloArchetypeDef, mloArchetype2._MloArchetypeDef._MloArchetypeDef, 0) && Eq(mloArchetype.entities, mloArchetype2.entities, 0) && Eq(mloArchetype.rooms, mloArchetype2.rooms, 0) && Eq(mloArchetype.portals, mloArchetype2.portals, 0) && Eq(mloArchetype.entitySets, mloArchetype2.entitySets, 0) && Eq(mloArchetype.timeCycleModifiers, mloArchetype2.timeCycleModifiers, 0);
			}
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static bool Eq(object? a, object? b, int depth)
	{
		if (a is Array && b == null)
		{
			return ((Array)a).Length == 0;
		}
		if (b is Array && a == null)
		{
			return ((Array)b).Length == 0;
		}
		if (a == null || b == null)
		{
			if (a == null)
			{
				return b == null;
			}
			return false;
		}
		Type type = a.GetType();
		if (type != b.GetType())
		{
			return false;
		}
		if (a is float a2)
		{
			return FloatEq(a2, (float)b);
		}
		if (a is double num)
		{
			return FloatEq((float)num, (float)(double)b);
		}
		if (type.IsPrimitive || type.IsEnum || a is string)
		{
			return a.Equals(b);
		}
		if (a is Array array)
		{
			Array array2 = (Array)b;
			if (array.Length != array2.Length)
			{
				return false;
			}
			for (int i = 0; i < array.Length; i++)
			{
				if (!Eq(array.GetValue(i), array2.GetValue(i), depth + 1))
				{
					return false;
				}
			}
			return true;
		}
		if (depth > 6)
		{
			return true;
		}
		if (type.IsValueType)
		{
			if (type.Name.StartsWith("Array_", StringComparison.Ordinal) || type.Name.EndsWith("Pointer", StringComparison.Ordinal))
			{
				return true;
			}
			FieldInfo[] fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public);
			foreach (FieldInfo fieldInfo in fields)
			{
				if (!fieldInfo.Name.StartsWith("Unused", StringComparison.Ordinal) && !Eq(fieldInfo.GetValue(a), fieldInfo.GetValue(b), depth + 1))
				{
					return false;
				}
			}
			PropertyInfo[] properties = type.GetProperties(BindingFlags.Instance | BindingFlags.Public);
			foreach (PropertyInfo propertyInfo in properties)
			{
				if (propertyInfo.CanRead && propertyInfo.CanWrite && propertyInfo.GetIndexParameters().Length == 0 && !propertyInfo.Name.StartsWith("Unused", StringComparison.Ordinal) && !Eq(propertyInfo.GetValue(a), propertyInfo.GetValue(b), depth + 1))
				{
					return false;
				}
			}
			return true;
		}
		if (a is MetaWrapper)
		{
			FieldInfo[] fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public);
			foreach (FieldInfo fieldInfo2 in fields)
			{
				if (!SkipMembers.Contains(fieldInfo2.Name) && !Eq(fieldInfo2.GetValue(a), fieldInfo2.GetValue(b), depth + 1))
				{
					return false;
				}
			}
			PropertyInfo[] properties = type.GetProperties(BindingFlags.Instance | BindingFlags.Public);
			foreach (PropertyInfo propertyInfo2 in properties)
			{
				if (propertyInfo2.CanRead && propertyInfo2.CanWrite && propertyInfo2.GetIndexParameters().Length == 0 && !SkipMembers.Contains(propertyInfo2.Name))
				{
					Type propertyType = propertyInfo2.PropertyType;
					if ((propertyType.IsValueType || propertyType == typeof(string) || propertyType.IsArray) && !Eq(propertyInfo2.GetValue(a), propertyInfo2.GetValue(b), depth + 1))
					{
						return false;
					}
				}
			}
			return true;
		}
		return true;
	}

	private static bool FloatEq(float a, float b)
	{
		if (!float.IsNaN(a) && !float.IsNaN(b) && !float.IsInfinity(a) && !float.IsInfinity(b))
		{
			return Math.Abs(a - b) <= 0.0001f + 1E-05f * Math.Max(Math.Abs(a), Math.Abs(b));
		}
		return true;
	}

	public static byte[]? SiteYmap(Context c, string name, byte[] bytes, YmapFile ym, Func<Vector3, bool> inSite, bool gameYmap)
	{
		YmapEntityDef[] array = ym.AllEntities ?? Array.Empty<YmapEntityDef>();
		List<YmapEntityDef> list = array.Where((YmapEntityDef e) => !inSite(P(e))).ToList();
		if (list.Count == 0)
		{
			return bytes;
		}
		if (gameYmap)
		{
			return GameYmap(c, name, bytes, ym, inSite);
		}
		if (list.Count == array.Length)
		{
			return null;
		}
		if (array.Any((YmapEntityDef e) => e._CEntityDef.numChildren != 0) || (ym.GrassInstanceBatches?.Length ?? 0) > 0 || (ym.PropInstanceBatches?.Length ?? 0) > 0 || ym.LODLights != null || ym.DistantLODLights != null || (ym.BoxOccluders?.Length ?? 0) > 0 || (ym.OccludeModels?.Length ?? 0) > 0 || ym._CMapData.containerLods.Count1 != 0 || ym._CMapData.instancedData.PropInstanceList.Count1 != 0)
		{
			c.Note($"свой ymap целиком (LOD-связи или данные кроме предметов): {name}, вне участка {list.Count}");
			return bytes;
		}
		foreach (YmapEntityDef item in list)
		{
			ym.RemoveEntity(item);
		}
		foreach (YmapCarGen item2 in (ym.CarGenerators ?? Array.Empty<YmapCarGen>()).Where((YmapCarGen g) => !inSite(new Vector3(g._CCarGen.position.X, g._CCarGen.position.Y, g._CCarGen.position.Z))).ToList())
		{
			ym.RemoveCarGen(item2);
		}
		c.Note($"свой ymap только в участке: {name} (снято {list.Count} из {array.Length})");
		return ym.Save();
		static Vector3 P(YmapEntityDef e)
		{
			return new Vector3(e._CEntityDef.position.X, e._CEntityDef.position.Y, e._CEntityDef.position.Z);
		}
	}

	private static byte[] GameYmap(Context c, string name, byte[] bytes, YmapFile ym, Func<Vector3, bool> inSite)
	{
		byte[] array = c.Vanilla?.Invoke(name);
		if (array == null)
		{
			return bytes;
		}
		YmapFile ymapFile = new YmapFile();
		try
		{
			ymapFile.Load(array);
		}
		catch
		{
			return bytes;
		}
		YmapEntityDef[] r = ym.AllEntities ?? Array.Empty<YmapEntityDef>();
		YmapEntityDef[] v = ymapFile.AllEntities ?? Array.Empty<YmapEntityDef>();
		if (r.Length != v.Length)
		{
			c.Note($"ymap игры целиком, вне участка не сверить: {name} (у редукса {r.Length} сущностей, в игре {v.Length})");
			return bytes;
		}
		List<int> list = (from i in Enumerable.Range(0, r.Length)
			where !inSite(P(r[i]._CEntityDef)) && !SameEntity(r[i]._CEntityDef, v[i]._CEntityDef)
			select i).ToList();
		if (list.Count == 0)
		{
			return bytes;
		}
		if (list.Any((int i) => r[i].MloInstance != null || v[i].MloInstance != null || inSite(P(v[i]._CEntityDef)) || Vector3.Distance(P(r[i]._CEntityDef), P(v[i]._CEntityDef)) > 1f))
		{
			c.Note($"ymap игры целиком, порядок сущностей другой: {name} (вне участка отличий {list.Count})");
			return bytes;
		}
		foreach (int item in list)
		{
			CEntityDef cEntityDef = v[item]._CEntityDef;
			cEntityDef.parentIndex = r[item]._CEntityDef.parentIndex;
			cEntityDef.numChildren = r[item]._CEntityDef.numChildren;
			r[item]._CEntityDef = cEntityDef;
			r[item].Extensions = v[item].Extensions;
		}
		c.Note($"ymap игры: вне участка как в игре {name} (вернул {list.Count})");
		return ym.Save();
		static Vector3 P(CEntityDef d)
		{
			return new Vector3(d.position.X, d.position.Y, d.position.Z);
		}
	}

	private static bool SameEntity(CEntityDef a, CEntityDef b)
	{
		if (a.archetypeName.Hash == b.archetypeName.Hash && a.position == b.position && a.rotation == b.rotation && a.scaleXY == b.scaleXY && a.scaleZ == b.scaleZ && a.flags == b.flags && a.lodDist == b.lodDist && a.lodLevel == b.lodLevel)
		{
			return a.tintValue == b.tintValue;
		}
		return false;
	}

	public static byte[] ForArchive(MappingLocation loc, byte[] open, ArenaBase plain, List<string>? notes = null, Func<string, byte[]?>? vanilla = null)
	{
		Dictionary<string, byte[]> dictionary = ArenaReduxPack.CollectOverlay(new (string, byte[])[1] { (loc.Id + ".rpf", open) });
		if (!dictionary.Keys.Any(Defs))
		{
			return open;
		}
		Dictionary<string, byte[]> dictionary2 = MappingReduxPack.LocationOnly(loc, dictionary, plain, notes, vanilla);
		Dictionary<string, byte[]?> change = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (var (text2, array2) in dictionary)
		{
			if (Defs(text2))
			{
				if (!dictionary2.TryGetValue(text2, out var value))
				{
					change[text2] = null;
				}
				else if (value != array2 && !value.AsSpan().SequenceEqual(array2))
				{
					change[text2] = value;
				}
			}
		}
		if (change.Count == 0)
		{
			return open;
		}
		string text3 = Path.Combine(Path.GetTempPath(), "mg_mapping_defs_" + Guid.NewGuid().ToString("N") + ".rpf");
		try
		{
			File.WriteAllBytes(text3, open);
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(text3))
			{
				Walk(rageArchiveWrapper.Root);
				rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
				rageArchiveWrapper.Flush();
			}
			return File.ReadAllBytes(text3);
		}
		finally
		{
			try
			{
				if (File.Exists(text3))
				{
					File.Delete(text3);
				}
			}
			catch
			{
			}
		}
		static bool Defs(string n)
		{
			if (n.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase))
			{
				return !n.StartsWith("miami_", StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}
		void Walk(IArchiveDirectory dir)
		{
			foreach (IArchiveFile item in dir.GetFiles().ToList())
			{
				if (item.Name != null && change.TryGetValue(item.Name, out byte[] value2))
				{
					string name = item.Name;
					dir.DeleteFile(item);
					if (value2 != null)
					{
						IArchiveResourceFile archiveResourceFile = dir.CreateResourceFile();
						archiveResourceFile.Name = name.ToLowerInvariant();
						archiveResourceFile.Import(new MemoryStream(value2));
					}
				}
			}
			IArchiveDirectory[] directories = dir.GetDirectories();
			for (int i = 0; i < directories.Length; i++)
			{
				Walk(directories[i]);
			}
		}
	}

	internal static IEnumerable<uint> NameHashes(string fileName)
	{
		string bare = Path.GetFileNameWithoutExtension(fileName).ToLowerInvariant();
		yield return JenkHash.GenHash(bare);
		int num = bare.IndexOf('+');
		if (num > 0)
		{
			yield return JenkHash.GenHash(bare.Substring(0, num));
		}
	}
}
