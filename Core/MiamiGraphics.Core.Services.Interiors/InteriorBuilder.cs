using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services.Arena;

namespace MiamiGraphics.Core.Services.Interiors;

public static class InteriorBuilder
{
	public sealed class Result
	{
		public byte[] Rpf { get; set; } = Array.Empty<byte>();

		public ArenaBuilder.Report Report { get; set; } = new ArenaBuilder.Report();

		public int Props { get; set; }

		public int Removed { get; set; }

		public int Textures { get; set; }

		public int Lamps { get; set; }

		public List<string> Warnings { get; } = new List<string>();
	}

	public sealed record PackMember(InteriorDef Def, string CoreDir, InteriorInfo Info, InteriorDesign? Design);

	public static Result Build(InteriorDef def, string coreDir, InteriorInfo info, InteriorDesign design)
	{
		if (!string.Equals(design.Interior, def.Id, StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException("макет другого интерьера (" + design.Interior + ")");
		}
		return BuildPack(new PackMember[1]
		{
			new PackMember(def, coreDir, info, design)
		});
	}

	public static Result BuildPack(IReadOnlyList<PackMember> members)
	{
		if (members.Count == 0)
		{
			throw new ArgumentException("нет залов");
		}
		if (members.Select((PackMember packMember) => packMember.Def.PackId).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
		{
			throw new ArgumentException("залы разных архивов");
		}
		foreach (PackMember member in members)
		{
			if (member.Design != null && !string.Equals(member.Design.Interior, member.Def.Id, StringComparison.OrdinalIgnoreCase))
			{
				throw new InvalidOperationException("макет другого интерьера (" + member.Design.Interior + ")");
			}
		}
		List<PackMember> list = members.Where((PackMember packMember) => packMember.Design != null).ToList();
		if (list.Count > 0 && list.All((PackMember packMember) => packMember.Design.IsEmpty) && list.Count == members.Count)
		{
			throw new InvalidOperationException(Loc.T("error.interiors.empty"));
		}
		Result result = new Result();
		string text = Path.Combine(Path.GetTempPath(), "mg_interior_" + Guid.NewGuid().ToString("N").Substring(0, 10));
		string text2 = null;
		Directory.CreateDirectory(text);
		try
		{
			foreach (PackMember item in members.Where((PackMember packMember) => packMember.Design == null))
			{
				foreach (string item2 in VanillaFiles(item.CoreDir))
				{
					File.Copy(item2, Path.Combine(text, Path.GetFileName(item2)), overwrite: true);
				}
			}
			List<PackMember> list2 = list.Where((PackMember packMember) => !packMember.Design.IsEmpty).ToList();
			if (list2.Count > 0)
			{
				string dir;
				if (members.Select((PackMember packMember) => packMember.CoreDir).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1)
				{
					dir = members[0].CoreDir;
				}
				else
				{
					text2 = Path.Combine(Path.GetTempPath(), "mg_interior_core_" + Guid.NewGuid().ToString("N").Substring(0, 10));
					MergeCores(members.Select((PackMember packMember) => packMember.CoreDir).Distinct(StringComparer.OrdinalIgnoreCase).ToList(), text2, result.Warnings);
					dir = text2;
				}
				ArenaBase arenaBase = ArenaBase.OpenFolder(dir);
				foreach (PackMember m in list2)
				{
					if (!arenaBase.Mlos.Any((ArenaMlo x) => x.Placed && x.Name.Equals(m.Def.Mlo, StringComparison.OrdinalIgnoreCase)))
					{
						throw new InvalidDataException("нет интерьера " + m.Def.Mlo + " в основе");
					}
				}
				Dictionary<string, ArenaTexEdit> dictionary = new Dictionary<string, ArenaTexEdit>(StringComparer.OrdinalIgnoreCase);
				List<string> list3 = new List<string>();
				foreach (PackMember item3 in list2)
				{
					foreach (KeyValuePair<string, InteriorFinish> item4 in item3.Design.Finish)
					{
						if (dictionary.TryGetValue(item4.Key, out var value) && (value.Mode != item4.Value.Mode || value.Color != item4.Value.Color))
						{
							result.Warnings.Add(item4.Key + ": текстура общая у залов группы - взят цвет " + item3.Def.Id);
						}
						dictionary[item4.Key] = new ArenaTexEdit
						{
							Mode = item4.Value.Mode,
							Color = item4.Value.Color
						};
					}
					string prefix = item3.Def.Mlo.ToLowerInvariant() + "|";
					list3.AddRange(item3.Design.Removed.Where((string k) => k.StartsWith(prefix, StringComparison.Ordinal)));
				}
				if (dictionary.Count > 0 || list3.Count > 0)
				{
					ArenaBuilder.Report report = (result.Report = ArenaBuilder.BuildFiles(arenaBase, new ArenaRecipe
					{
						Textures = dictionary,
						Removed = list3.Distinct().ToList()
					}, (string _) => (byte[]?)null, text, null, false));
					result.Textures = report.TexturesChanged;
					result.Removed = report.Removed;
				}
				foreach (PackMember m2 in list2)
				{
					ArenaMlo arenaMlo = arenaBase.Mlos.First((ArenaMlo x) => x.Placed && x.Name.Equals(m2.Def.Mlo, StringComparison.OrdinalIgnoreCase));
					Dictionary<string, InteriorCatalogItem> dictionary2 = m2.Info.Catalog.ToDictionary((InteriorCatalogItem c) => c.A, StringComparer.OrdinalIgnoreCase);
					HashSet<string> hashSet = new HashSet<string>(arenaMlo.Entities.Select((ArenaEntity e) => e.Archetype), StringComparer.OrdinalIgnoreCase);
					List<ArenaBuilder.MloProp> list4 = new List<ArenaBuilder.MloProp>();
					foreach (InteriorPlacedProp prop in m2.Design.Props)
					{
						float lodDist;
						if (dictionary2.TryGetValue(prop.A, out var value2))
						{
							lodDist = Math.Clamp(value2.LodDist, 30f, 300f);
						}
						else
						{
							if (!hashSet.Contains(prop.A))
							{
								result.Warnings.Add(prop.Id + ": " + prop.A + " - не из каталога и не из этого зала");
								continue;
							}
							lodDist = HallLodDist(arenaBase, prop.A);
						}
						list4.Add(new ArenaBuilder.MloProp(m2.Def.Id + "_" + prop.Id, prop.A, new Vector3((float)prop.P[0], (float)prop.P[1], (float)prop.P[2]), (float)prop.Yaw, lodDist));
					}
					if (list4.Count > 0)
					{
						result.Props += ArenaBuilder.BuildMloProps(arenaBase, arenaMlo.Name, list4, text, result.Report);
					}
				}
				HashSet<string> tuned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
				foreach (PackMember item5 in list2)
				{
					result.Lamps += InteriorLights.Apply(arenaBase, item5.Def.Mlo, item5.Design.Light, text, result.Report, tuned, InteriorCatalog.OwnsFile);
				}
			}
			foreach (string item6 in Directory.EnumerateFiles(text).ToList())
			{
				string n = Path.GetFileName(item6);
				if (!InteriorCatalog.OwnsFile(n))
				{
					File.Delete(item6);
					result.Report.Files.RemoveAll((string x) => x.Equals(n, StringComparison.OrdinalIgnoreCase));
					result.Warnings.Add(n + ": общий файл игры, не только этого зала - не меняется");
				}
			}
			result.Warnings.AddRange(result.Report.Warnings);
			if (!Directory.EnumerateFiles(text).Any())
			{
				throw new InvalidOperationException(Loc.T("error.interiors.nothingBuilt"));
			}
			result.Rpf = BigMapAnalyzer.RepackFolderToOpenRpf(text);
			return result;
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
			if (text2 != null)
			{
				try
				{
					Directory.Delete(text2, recursive: true);
				}
				catch
				{
				}
			}
		}
	}

	internal static void MergeCores(IReadOnlyList<string> coreDirs, string outDir, List<string> warnings)
	{
		Directory.CreateDirectory(outDir);
		JsonObject jsonObject = new JsonObject
		{
			["v"] = 1,
			["bounds"] = new JsonArray(),
			["entities"] = new JsonArray(),
			["mlos"] = new JsonArray()
		};
		List<string> list = new List<string>();
		foreach (string coreDir in coreDirs)
		{
			foreach (string item in Directory.EnumerateFiles(coreDir))
			{
				string fileName = Path.GetFileName(item);
				if (fileName.Equals("entities.json", StringComparison.OrdinalIgnoreCase))
				{
					JsonNode jsonNode = JsonNode.Parse(File.ReadAllBytes(item));
					string[] array = new string[3] { "bounds", "entities", "mlos" };
					foreach (string propertyName in array)
					{
						if (!(jsonNode?[propertyName] is JsonArray jsonArray))
						{
							continue;
						}
						foreach (JsonNode item2 in jsonArray)
						{
							((JsonArray)jsonObject[propertyName]).Add(item2?.DeepClone());
						}
					}
					continue;
				}
				if (fileName.Equals("gtxd.meta", StringComparison.OrdinalIgnoreCase))
				{
					string[] array = File.ReadAllLines(item);
					foreach (string text in array)
					{
						if (text.TrimStart().StartsWith("<item>", StringComparison.OrdinalIgnoreCase) && !list.Contains(text.Trim()))
						{
							list.Add(text.Trim());
						}
					}
					continue;
				}
				string text2 = Path.Combine(outDir, fileName);
				if (File.Exists(text2))
				{
					if (new FileInfo(text2).Length != new FileInfo(item).Length || !File.ReadAllBytes(text2).AsSpan().SequenceEqual(File.ReadAllBytes(item)))
					{
						warnings.Add(fileName + ": в основах залов группы разные файлы - взят первый");
					}
				}
				else
				{
					File.Copy(item, text2);
				}
			}
		}
		File.WriteAllText(Path.Combine(outDir, "entities.json"), jsonObject.ToJsonString());
		StringBuilder stringBuilder = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<CMapParentTxds>\n <txdRelationships>\n");
		foreach (string item3 in list)
		{
			stringBuilder.Append("  ").Append(item3).Append('\n');
		}
		stringBuilder.Append(" </txdRelationships>\n</CMapParentTxds>\n");
		File.WriteAllText(Path.Combine(outDir, "gtxd.meta"), stringBuilder.ToString());
	}

	private static float HallLodDist(ArenaBase b, string arch)
	{
		if (!b.Archetypes.TryGetValue(JenkHash.GenHash(arch.ToLowerInvariant()), out Archetype value))
		{
			return 60f;
		}
		return Math.Clamp(value._BaseArchetypeDef.lodDist, 30f, 300f);
	}

	private static IEnumerable<string> VanillaFiles(string coreDir)
	{
		return Directory.EnumerateFiles(coreDir).Where((string f) =>
		{
			string fileName = Path.GetFileName(f);
			bool flag;
			switch (Path.GetExtension(fileName).ToLowerInvariant())
			{
			case ".ytyp":
			case ".ydr":
			case ".yft":
			case ".ytd":
			case ".ydd":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			return flag && InteriorCatalog.OwnsFile(fileName);
		});
	}

	public static byte[] VanillaArchive(string coreDir)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_interior_v_" + Guid.NewGuid().ToString("N").Substring(0, 10));
		Directory.CreateDirectory(text);
		try
		{
			foreach (string item in VanillaFiles(coreDir))
			{
				File.Copy(item, Path.Combine(text, Path.GetFileName(item)));
			}
			if (!Directory.EnumerateFiles(text).Any())
			{
				throw new InvalidDataException("в основе нет файлов интерьера");
			}
			return BigMapAnalyzer.RepackFolderToOpenRpf(text);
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
