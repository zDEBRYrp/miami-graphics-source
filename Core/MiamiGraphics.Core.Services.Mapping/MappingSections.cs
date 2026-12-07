using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Services.Arena;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingSections
{
	private readonly record struct Classified(string? Site, bool Own, Dictionary<string, int>? Entities);

	public const float MaxSiteDistance = 400f;

	public const string DerivedFile = "section.json";

	private const int DeriveVersion = 1;

	private static readonly Regex PointInKey = new Regex("\\|(-?\\d+(?:\\.\\d+)?),(-?\\d+(?:\\.\\d+)?),", RegexOptions.CultureInvariant);

	internal static MappingLocation Section(MappingLocation place, string id, string site)
	{
		MappingSite mappingSite = place.Sites.First((MappingSite x) => x.Id == site);
		string text = place.Signature.ToString();
		string text2 = string.Join("|", mappingSite.Prefixes.Select(Regex.Escape));
		string text3;
		if (!text.StartsWith('^'))
		{
			text3 = text;
		}
		else
		{
			string text4 = text;
			text3 = text4.Substring(1, text4.Length - 1);
		}
		Regex signature = new Regex("^(?=(hei_|apa_)?(" + text2 + "))" + text3, place.Signature.Options);
		return new MappingLocation
		{
			Id = id,
			R2Id = place.Id,
			SiteId = site,
			ShipKey = place.ShipKey,
			View = place.View,
			Lods = place.Lods,
			TexturesOnly = place.TexturesOnly,
			PackOverVanilla = place.PackOverVanilla,
			Mlo = place.Mlo,
			GraftInMlo = place.GraftInMlo,
			LodStrict = place.LodStrict,
			LodDaySigns = place.LodDaySigns,
			HiddenOutside = place.HiddenOutside,
			Core = place.Core.Where(Mine).ToArray(),
			Signature = signature,
			ViewTokens = place.ViewTokens.Where(((string Token, string View) t) => t.View == site).ToArray(),
			LodStandIns = place.LodStandIns.Where((MappingLodBaker.LodRef r) =>
			{
				string text5 = SiteOfName(place, r.Ydd);
				return text5 == null || text5 == site;
			}).ToArray(),
			Sites = new MappingSite[1] { mappingSite }
		};
		bool Mine(string name)
		{
			return SiteOfName(place, name) == site;
		}
	}

	public static string? SiteOfName(MappingLocation place, string fileName)
	{
		string stem = Path.GetFileName(fileName).ToLowerInvariant();
		if (stem.StartsWith("hei_", StringComparison.Ordinal) || stem.StartsWith("apa_", StringComparison.Ordinal))
		{
			string text = stem;
			stem = text.Substring(4, text.Length - 4);
		}
		string text2 = null;
		MappingSite[] sites = place.Sites;
		foreach (MappingSite mappingSite in sites)
		{
			if (mappingSite.Prefixes.Any((string p) => stem.StartsWith(p, StringComparison.Ordinal)))
			{
				if (text2 != null && text2 != mappingSite.Id)
				{
					return null;
				}
				text2 = mappingSite.Id;
			}
		}
		return text2;
	}

	public static string? SiteOfPoint(MappingLocation place, float x, float y, float max = 400f)
	{
		string result = null;
		float num = max;
		MappingSite[] sites = place.Sites;
		foreach (MappingSite mappingSite in sites)
		{
			float num2 = x - mappingSite.Center.X;
			float num3 = y - mappingSite.Center.Y;
			float num4 = MathF.Sqrt(num2 * num2 + num3 * num3);
			if (num4 < num)
			{
				num = num4;
				result = mappingSite.Id;
			}
		}
		return result;
	}

	public static string ParentStamp(string parentCoreDir)
	{
		return $"v{1}|{Stamp(Path.Combine(parentCoreDir, "entities.json"))}|{Stamp(Path.Combine(parentCoreDir, "lod", "lods.json"))}";
		static string Stamp(string f)
		{
			if (File.Exists(f))
			{
				return $"{new FileInfo(f).Length}:{File.GetLastWriteTimeUtc(f).Ticks}";
			}
			return "-";
		}
	}

	public static bool CoreReady(string dir, string parentCoreDir)
	{
		try
		{
			string path = Path.Combine(dir, "section.json");
			return File.Exists(path) && File.Exists(Path.Combine(dir, "entities.json")) && JsonNode.Parse(File.ReadAllText(path))?["parent"]?.GetValue<string>() == ParentStamp(parentCoreDir);
		}
		catch
		{
			return false;
		}
	}

	public static void DeriveCore(MappingLocation section, string parentCoreDir, string dir)
	{
		MappingLocation place = MappingLocations.PlaceOf(section);
		string site = section.SiteId ?? throw new ArgumentException(section.Id + " - не раздел места", "section");
		string text = dir + ".part";
		if (Directory.Exists(text))
		{
			Directory.Delete(text, recursive: true);
		}
		Directory.CreateDirectory(text);
		foreach (string item in Directory.EnumerateFiles(parentCoreDir))
		{
			string fileName = Path.GetFileName(item);
			if (fileName.Equals("entities.json", StringComparison.OrdinalIgnoreCase))
			{
				File.WriteAllText(Path.Combine(text, fileName), SiteEntities(place, site, section.Id, File.ReadAllText(item)));
			}
			else if (!Foreign(fileName) && !fileName.Equals("section.json", StringComparison.OrdinalIgnoreCase))
			{
				File.Copy(item, Path.Combine(text, fileName));
			}
		}
		string path = Path.Combine(parentCoreDir, "lod");
		if (Directory.Exists(path))
		{
			string text2 = Path.Combine(text, "lod");
			Directory.CreateDirectory(text2);
			foreach (string item2 in Directory.EnumerateFiles(path))
			{
				string fileName2 = Path.GetFileName(item2);
				if (!fileName2.Equals("lods.json", StringComparison.OrdinalIgnoreCase) && !Foreign(fileName2))
				{
					File.Copy(item2, Path.Combine(text2, fileName2));
				}
			}
			MappingLodBaker.LodIndex lodIndex = MappingLodBaker.ReadIndex(parentCoreDir);
			if (lodIndex != null)
			{
				File.WriteAllText(Path.Combine(text2, "lods.json"), JsonSerializer.Serialize(SiteLods(place, site, lodIndex)));
			}
		}
		File.WriteAllText(Path.Combine(text, "section.json"), new JsonObject
		{
			["section"] = section.Id,
			["place"] = place.Id,
			["parent"] = ParentStamp(parentCoreDir)
		}.ToJsonString());
		AtomicFile.FlushDirectoryToDisk(text);
		if (Directory.Exists(dir))
		{
			Directory.Delete(dir, recursive: true);
		}
		Directory.Move(text, dir);
		bool Foreign(string name)
		{
			string text3 = SiteOfName(place, name);
			if (text3 != null)
			{
				return text3 != site;
			}
			return false;
		}
	}

	internal static string SiteEntities(MappingLocation place, string site, string sectionId, string json)
	{
		JsonObject jsonObject = JsonNode.Parse(json).AsObject();
		(string, string)[] array = new (string, string)[3]
		{
			("bounds", "c"),
			("entities", "p"),
			("mlos", "p")
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (propertyName, propertyName2) = array[i];
			if (!(jsonObject[propertyName] is JsonArray jsonArray))
			{
				continue;
			}
			JsonArray jsonArray2 = new JsonArray();
			foreach (JsonNode item in jsonArray.ToList())
			{
				if (item is JsonObject jsonObject2)
				{
					JsonNode jsonNode = jsonObject2[propertyName2];
					if (jsonNode != null && !On(jsonNode))
					{
						continue;
					}
				}
				jsonArray.Remove(item);
				jsonArray2.Add(item);
			}
			jsonObject[propertyName] = jsonArray2;
		}
		jsonObject["location"] = sectionId;
		return jsonObject.ToJsonString();
		bool On(JsonNode? p)
		{
			if (p is JsonArray { Count: >=2 } jsonArray3)
			{
				return SiteOfPoint(place, jsonArray3[0].GetValue<float>(), jsonArray3[1].GetValue<float>(), float.MaxValue) == site;
			}
			return false;
		}
	}

	internal static MappingLodBaker.LodIndex SiteLods(MappingLocation place, string site, MappingLodBaker.LodIndex ix)
	{
		return new MappingLodBaker.LodIndex
		{
			V = ix.V,
			Lods = ix.Lods.Where((MappingLodBaker.LodRef r) =>
			{
				string text = RefSite(r);
				return text == null || text == site;
			}).ToList(),
			Parents = new Dictionary<string, string>(ix.Parents, StringComparer.OrdinalIgnoreCase),
			Users = ix.Users.Where((KeyValuePair<string, List<string>> kv) => NotForeign(kv.Key)).ToDictionary((KeyValuePair<string, List<string>> kv) => kv.Key, (KeyValuePair<string, List<string>> kv) => kv.Value.Where(NotForeign).ToList(), StringComparer.OrdinalIgnoreCase),
			Inst = ix.Inst.Where((MappingLodBaker.PropInst i) =>
			{
				float[] p = i.P;
				return p == null || p.Length < 2 || SiteOfPoint(place, i.P[0], i.P[1], float.MaxValue) == site;
			}).ToList(),
			DaySigns = ix.DaySigns.ToList(),
			Strict = ix.Strict
		};
		bool NotForeign(string n)
		{
			string text = SiteOfName(place, n);
			if (text != null)
			{
				return text == site;
			}
			return true;
		}
		string? RefSite(MappingLodBaker.LodRef r)
		{
			string? text = r.Of.Select((string m) => SiteOfName(place, m)).FirstOrDefault((string s) => s != null);
			if (text == null)
			{
				text = SiteOfName(place, r.Ydd);
				if (text == null)
				{
					text = SiteOfName(place, r.Txd);
					if (text == null)
					{
						float[] p = r.P;
						if (p == null || p.Length < 2)
						{
							return null;
						}
						text = SiteOfPoint(place, r.P[0], r.P[1], float.MaxValue);
					}
				}
			}
			return text;
		}
	}

	public static byte[]? ForSection(MappingLocation section, byte[] open, out List<string> removed)
	{
		removed = new List<string>();
		MappingLocation place = MappingLocations.PlaceOf(section);
		string site = section.SiteId ?? throw new ArgumentException(section.Id + " - не раздел места", "section");
		Dictionary<string, Classified> dictionary = Classify(place, open);
		if (dictionary.Count == 0)
		{
			return open;
		}
		if (dictionary.Values.All((Classified c) => c.Site == null && !c.Own))
		{
			return open;
		}
		string owner = OwnOwner(place, dictionary);
		if (!dictionary.Values.Any(Mine))
		{
			return null;
		}
		HashSet<string> victims = new HashSet<string>(from kv in dictionary.Where((KeyValuePair<string, Classified> kv) =>
			{
				if (!kv.Value.Own)
				{
					string site2 = kv.Value.Site;
					if (site2 != null)
					{
						return site2 != site;
					}
					return false;
				}
				return owner != site;
			})
			select kv.Key, StringComparer.OrdinalIgnoreCase);
		if (victims.Count == 0)
		{
			return open;
		}
		return MappingPackFiles.RemoveFiles(open, (string n) => victims.Contains(n), out removed);
		bool Mine(Classified c)
		{
			if (!c.Own)
			{
				return c.Site == site;
			}
			return owner == site;
		}
	}

	public static List<string> SitesOf(MappingLocation place, byte[] open)
	{
		Dictionary<string, Classified> files = Classify(place, open);
		string owner = OwnOwner(place, files);
		return (from s in place.Sites
			select s.Id into id
			where files.Values.Any((Classified c) => (!c.Own) ? (c.Site == id) : (owner == id))
			select id).ToList();
	}

	public static List<string> SitesOfNames(MappingLocation place, IEnumerable<string> names)
	{
		HashSet<string> hashSet = new HashSet<string>(names.Select((string n) => SiteOfName(place, n)));
		return place.Sites.Select((MappingSite s) => s.Id).Where(hashSet.Contains).ToList();
	}

	private static Dictionary<string, Classified> Classify(MappingLocation place, byte[] open)
	{
		Dictionary<string, Classified> dictionary = new Dictionary<string, Classified>(StringComparer.OrdinalIgnoreCase);
		List<string> list = new List<string>();
		foreach (string item in MappingLodMerge.Names(open))
		{
			string text = SiteOfName(place, item);
			if (text != null)
			{
				dictionary[item] = new Classified(text, Own: false, null);
				continue;
			}
			string text2 = Path.GetExtension(item).ToLowerInvariant();
			if (text2 == ".ymap")
			{
				list.Add(item);
				continue;
			}
			string stem = Path.GetFileNameWithoutExtension(item).Split('+')[0].ToLowerInvariant();
			bool flag;
			switch (text2)
			{
			case ".ydr":
			case ".yft":
			case ".ydd":
			case ".ytd":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			bool own = ((!flag) ? (text2 == ".ytyp" && !MappingPackFiles.IsVanillaYtyp(item)) : (!MappingLodMerge.IsLodFileName(item) && !ModPackSanitizer.IsVanillaLikeName(stem)));
			dictionary[item] = new Classified(null, own, null);
		}
		if (list.Count > 0)
		{
			HashSet<string> hashSet = new HashSet<string>(list, StringComparer.OrdinalIgnoreCase);
			foreach (var (key, data) in ArenaReduxPack.CollectOverlay(new (string, byte[])[1] { ("place.rpf", open) }, hashSet.Contains))
			{
				Dictionary<string, int> dictionary2 = new Dictionary<string, int>(StringComparer.Ordinal);
				try
				{
					YmapFile ymapFile = new YmapFile();
					ymapFile.Load(data);
					YmapEntityDef[] array2 = ymapFile.AllEntities ?? Array.Empty<YmapEntityDef>();
					foreach (YmapEntityDef ymapEntityDef in array2)
					{
						string text4 = SiteOfPoint(place, ymapEntityDef._CEntityDef.position.X, ymapEntityDef._CEntityDef.position.Y);
						if (text4 != null)
						{
							dictionary2[text4] = dictionary2.GetValueOrDefault(text4) + 1;
						}
					}
				}
				catch
				{
				}
				dictionary[key] = ((dictionary2.Count == 1) ? new Classified(dictionary2.Keys.First(), Own: false, dictionary2) : new Classified(null, Own: true, dictionary2));
			}
			foreach (string item2 in list)
			{
				if (!dictionary.ContainsKey(item2))
				{
					dictionary[item2] = new Classified(null, Own: true, null);
				}
			}
		}
		return dictionary;
	}

	private static string? OwnOwner(MappingLocation place, Dictionary<string, Classified> files)
	{
		if (!files.Values.Any((Classified c) => c.Own))
		{
			return null;
		}
		Dictionary<string, int> ents = new Dictionary<string, int>(StringComparer.Ordinal);
		foreach (Classified item in files.Values.Where((Classified c) => c.Entities != null))
		{
			foreach (var (key, num2) in item.Entities)
			{
				ents[key] = ents.GetValueOrDefault(key) + num2;
			}
		}
		return (from x in place.Sites.Select((MappingSite s, int i) => (Id: s.Id, i: i))
			orderby ents.GetValueOrDefault(x.Id) descending, Files(x.Id) descending, x.i
			select x.Id).FirstOrDefault();
		int Files(string s)
		{
			return Enumerable.Count(files.Values, (Classified c) => !c.Own && c.Site == s);
		}
	}

	public static List<string> RecipeSites(MappingLocation place, string recipeJson)
	{
		JsonNode jsonNode;
		try
		{
			jsonNode = JsonNode.Parse(recipeJson);
		}
		catch
		{
			return new List<string>();
		}
		if (!(jsonNode is JsonObject jsonObject))
		{
			return new List<string>();
		}
		if (jsonObject["site"] is JsonValue jsonValue && jsonValue.TryGetValue<string>(out string own) && place.Sites.Any((MappingSite s) => s.Id == own))
		{
			return new List<string> { own };
		}
		HashSet<string> found = new HashSet<string>(StringComparer.Ordinal);
		Walk(jsonObject, 0);
		return place.Sites.Select((MappingSite s) => s.Id).Where(found.Contains).ToList();
		void Text(string s)
		{
			string[] array = s.Split('@', '#', '|');
			foreach (string text in array)
			{
				string text2 = SiteOfKey(place, text.Trim());
				if (text2 != null)
				{
					found.Add(text2);
				}
			}
			Match match = PointInKey.Match(s);
			if (match.Success && float.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) && float.TryParse(match.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result2))
			{
				string text3 = SiteOfPoint(place, result, result2);
				if (text3 != null)
				{
					found.Add(text3);
				}
			}
		}
		void Walk(JsonNode? v, int depth)
		{
			if (depth <= 6 && v != null)
			{
				string value;
				if (!(v is JsonValue jsonValue2))
				{
					if (v is JsonArray jsonArray)
					{
						{
							foreach (JsonNode item in jsonArray)
							{
								Walk(item, depth + 1);
							}
							return;
						}
					}
					if (v is JsonObject jsonObject2)
					{
						if (jsonObject2["at"] is JsonArray { Count: >=2 } jsonArray2)
						{
							float? num = Num(jsonArray2[0]);
							if (num.HasValue)
							{
								float valueOrDefault = num.GetValueOrDefault();
								num = Num(jsonArray2[1]);
								if (num.HasValue)
								{
									string text = SiteOfPoint(y: num.GetValueOrDefault(), place: place, x: valueOrDefault);
									if (text != null)
									{
										found.Add(text);
									}
								}
							}
						}
						foreach (var (text3, v2) in jsonObject2)
						{
							bool flag = depth == 0;
							if (flag)
							{
								bool flag2 = text3.StartsWith("assets", StringComparison.Ordinal);
								if (!flag2)
								{
									bool flag3 = ((text3 == "other" || text3 == "site") ? true : false);
									flag2 = flag3;
								}
								flag = flag2;
							}
							if (!flag)
							{
								Text(text3);
								Walk(v2, depth + 1);
							}
						}
					}
				}
				else if (jsonValue2.TryGetValue<string>(out value))
				{
					Text(value);
				}
			}
		}
	}

	internal static string? SiteOfKey(MappingLocation place, string name)
	{
		string text = SiteOfName(place, name);
		if (text != null)
		{
			return text;
		}
		string text2 = null;
		(string, string)[] viewTokens = place.ViewTokens;
		for (int i = 0; i < viewTokens.Length; i++)
		{
			var (value, view) = viewTokens[i];
			if (place.Sites.Any((MappingSite x) => x.Id == view) && name.Contains(value, StringComparison.OrdinalIgnoreCase))
			{
				if (text2 != null && text2 != view)
				{
					return null;
				}
				text2 = view;
			}
		}
		return text2;
	}

	private static float? Num(JsonNode? n)
	{
		if (!(n is JsonValue jsonValue) || !jsonValue.TryGetValue<double>(out var value))
		{
			return null;
		}
		return (float)value;
	}

	public static ArenaRecipe ForSite(MappingLocation section, ArenaRecipe recipe)
	{
		MappingLocation place = MappingLocations.PlaceOf(section);
		string site = section.SiteId ?? throw new ArgumentException(section.Id + " - не раздел места", "section");
		ArenaRecipe arenaRecipe = ArenaRecipe.Parse(recipe.ToJson());
		foreach (string item in arenaRecipe.Textures.Keys.ToList())
		{
			var (name, text) = ArenaBuilder.SplitKey(item);
			if ((text != null) ? Foreign(text) : Foreign(name))
			{
				arenaRecipe.Textures.Remove(item);
			}
		}
		foreach (string item2 in arenaRecipe.Palettes.Keys.ToList())
		{
			if (Foreign(item2))
			{
				arenaRecipe.Palettes.Remove(item2);
			}
		}
		arenaRecipe.Hidden = arenaRecipe.Hidden.Where((string h) => !Foreign(h)).ToList();
		if (arenaRecipe.HiddenParts != null)
		{
			foreach (string item3 in arenaRecipe.HiddenParts.Keys.ToList())
			{
				if (Foreign(Model(item3)))
				{
					arenaRecipe.HiddenParts.Remove(item3);
				}
			}
		}
		if (arenaRecipe.UvFix != null)
		{
			foreach (string item4 in arenaRecipe.UvFix.Keys.ToList())
			{
				if (Foreign(Model(item4)))
				{
					arenaRecipe.UvFix.Remove(item4);
				}
			}
		}
		arenaRecipe.UvPlanar = arenaRecipe.UvPlanar?.Where((string k) => !Foreign(Model(k))).ToList();
		arenaRecipe.Add = arenaRecipe.Add?.Where((ArenaAdd a) => !Away(a.At)).ToList();
		arenaRecipe.Stickers = arenaRecipe.Stickers?.Where((ArenaSticker s) => !Away(s.At)).ToList();
		arenaRecipe.Removed = arenaRecipe.Removed?.Where((string k) =>
		{
			string[] array = k.Split('|');
			if (array.Length >= 2 && Foreign(array[1]))
			{
				return false;
			}
			Match match = PointInKey.Match(k);
			return !match.Success || !Away(new double[2]
			{
				double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
				double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture)
			});
		}).ToList();
		return arenaRecipe;
		bool Away(double[]? at)
		{
			if (at != null && at.Length >= 2)
			{
				string text2 = SiteOfPoint(place, (float)at[0], (float)at[1]);
				if (text2 != null)
				{
					return text2 != site;
				}
			}
			return false;
		}
		bool Foreign(string? text2)
		{
			if (text2 != null)
			{
				string text3 = SiteOfKey(place, text2);
				if (text3 != null)
				{
					return text3 != site;
				}
			}
			return false;
		}
		static string Model(string key)
		{
			return key.Split('#')[0];
		}
	}
}
