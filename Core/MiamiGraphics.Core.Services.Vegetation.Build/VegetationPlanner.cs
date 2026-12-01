using System;
using System.Collections.Generic;
using System.Linq;
using MiamiGraphics.Core.Services.Vegetation.Contract;
using MiamiGraphics.Core.Services.Vegetation.Data;
using MiamiGraphics.Core.Services.Vegetation.Index;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

public static class VegetationPlanner
{
	public static VegetationPlan Plan(VegProject project, VegetationInventory inventory, VegetationGameIndex? index, VegPlanOptions? options = null)
	{
		if ((object)options == null)
		{
			options = new VegPlanOptions();
		}
		VegLooks looks = new VegLooks(project);
		VegProject project2 = looks.Project;
		string signature = VegetationProject.Signature(project2);
		List<VegJob> list = new List<VegJob>();
		if (VegetationProject.IsVanilla(project2))
		{
			return new VegetationPlan
			{
				Project = project2,
				Signature = signature,
				Looks = looks,
				Jobs = list,
				Missing = Array.Empty<VegJob>()
			};
		}
		bool bushOn = looks.Bush != null;
		foreach (VegFile file in inventory.Files)
		{
			if (file.Has(VegKind.Stub) && file.Kinds == VegKind.Stub)
			{
				continue;
			}
			VegJob vegJob = new VegJob
			{
				Kind = VegJobKind.Game,
				Name = file.Name.ToLowerInvariant(),
				District = file.District,
				Place = file.Place
			};
			new List<string>();
			string text = looks.AreaKey(file.District);
			VegGrassLook vegGrassLook = looks.GrassOfKey(text);
			if (file.Has(VegKind.Leaves))
			{
				string key = looks.AreaKey(file.District);
				if (VegetationWorld.IsGroundCover(file.Name))
				{
					if (looks.GrassOfKey(key).Mode == "own")
					{
						AddPlants(vegJob, file.Leaves, key);
					}
				}
				else
				{
					string text2 = (VegetationWorld.IsBushFile(file.Name) ? "bush" : "tree");
					LeafStyle leafStyle = (((text2 == "bush") ? bushOn : looks.TreesActive) ? looks.LeafStyleFor(text2, file.Name, file.Species) : null);
					if (leafStyle != null)
					{
						vegJob.Leaves = new VegLeafEdit(file.Leaves, text2, file.Species);
						vegJob.Parts.Add((text2 == "bush") ? "bushes" : "foliage");
						if (leafStyle.Compiled != null)
						{
							vegJob.TreePalettes = true;
						}
					}
				}
			}
			if (file.Has(VegKind.MapLeaves) && looks.TreesActive && vegJob.Leaves == null && looks.LeafStyleFor("tree", file.Name, file.Species) != null)
			{
				vegJob.Leaves = new VegLeafEdit(file.Leaves, "tree", file.Species);
				vegJob.Parts.Add("foliage");
			}
			if (file.Has(VegKind.Cards))
			{
				string key2 = looks.AreaKey(file.District);
				bool flag = looks.GrassOfKey(key2).Mode == "own";
				List<string> ground = file.Cards.Where(VegetationWorld.IsGroundCover).ToList();
				List<string> list2 = file.Cards.Where((string t) => !ground.Contains(t) && (VegetationWorld.IsBushCard(t) ? bushOn : looks.TreesActive) && looks.CardStyle(t) != null).ToList();
				if (list2.Count > 0)
				{
					vegJob.Cards = list2;
					vegJob.Parts.Add("cards");
				}
				if (flag && ground.Count > 0)
				{
					AddPlants(vegJob, ground, key2);
				}
			}
			if (((file.Has(VegKind.Hedge) || file.Has(VegKind.HedgePalette)) & bushOn) && looks.Bush.Hedges && looks.BushCompiled != null)
			{
				if (file.Hedge.Count > 0)
				{
					vegJob.Hedges = file.Hedge;
				}
				if (file.HedgePalettes.Count > 0)
				{
					vegJob.HedgePalettes = file.HedgePalettes;
				}
				if (vegJob.Hedges != null || vegJob.HedgePalettes != null)
				{
					vegJob.Parts.Add("hedges");
				}
			}
			if (vegGrassLook.Mode != "game" && (!(vegGrassLook.Mode == "green") || HasGreen(inventory, file.District)))
			{
				bool flag2 = vegGrassLook.Mode == "own";
				if (file.Has(VegKind.Green) && file.Green.Count > 0)
				{
					vegJob.Green = file.Green;
					vegJob.GrassArea = text;
					AddPart(vegJob, "grass");
				}
				if (file.Has(VegKind.Distant) && (flag2 || file.District != "city"))
				{
					vegJob.Distant = (flag2 ? "own" : "green");
					vegJob.GrassArea = text;
					AddPart(vegJob, "distant");
				}
				if (flag2 && file.Has(VegKind.Lawn) && file.Lawns.Count > 0)
				{
					vegJob.Lawns = file.Lawns;
					vegJob.GrassArea = text;
					AddPart(vegJob, "grass");
				}
				if (flag2 && file.Has(VegKind.GroundPalette) && file.Palettes.Count > 0)
				{
					vegJob.Palettes = file.Palettes;
					vegJob.GrassArea = text;
					AddPart(vegJob, "ground");
				}
			}
			if (file.Has(VegKind.Plants) && VegetationProject.PlantsGrass(project2) != null)
			{
				AddPlants(vegJob, file.Plants, "all");
			}
			if (vegJob.HasWork)
			{
				vegJob.Look = LookOf(vegJob, looks);
				list.Add(vegJob);
			}
		}
		if (options.Stubs)
		{
			foreach (VegStub stub in inventory.Stubs)
			{
				VegGrassLook vegGrassLook2 = looks.GrassOf(stub.District);
				if (!(vegGrassLook2.Mode == "game") && (!(vegGrassLook2.Mode == "green") || HasGreen(inventory, stub.District)))
				{
					VegJob vegJob2 = new VegJob
					{
						Kind = VegJobKind.Stub,
						Name = stub.Name.ToLowerInvariant(),
						District = stub.District
					};
					vegJob2.Parts.Add("grass");
					vegJob2.Look = "stub";
					list.Add(vegJob2);
				}
			}
		}
		foreach (VegGrassMap grassMap in inventory.GrassMaps)
		{
			string text3 = looks.AreaKey(grassMap.District);
			VegGrassLook vegGrassLook3 = looks.GrassOfKey(text3);
			bool flag3 = project2.Flowers.Mode != "game" && grassMap.District != null && project2.Flowers.Areas.Contains(grassMap.District);
			bool flag4 = vegGrassLook3.Mode == "own";
			if (flag3 || flag4 || vegGrassLook3.Density != 100 || vegGrassLook3.Height != 100 || vegGrassLook3.Reach != 100)
			{
				VegJob vegJob3 = new VegJob
				{
					Kind = VegJobKind.Grass,
					Name = grassMap.Name.ToLowerInvariant(),
					District = grassMap.District,
					GrassArea = text3,
					Grass = new VegGrassEdit(flag3, flag4, vegGrassLook3.Density, vegGrassLook3.Height, vegGrassLook3.Reach)
				};
				vegJob3.Parts.Add("grassMaps");
				if (flag3)
				{
					vegJob3.Parts.Add("flowers");
				}
				vegJob3.Look = LookOf(vegJob3, looks);
				list.Add(vegJob3);
			}
		}
		List<VegJob> list3 = new List<VegJob>();
		if (index != null)
		{
			List<VegJob> list4 = new List<VegJob>(list.Count);
			foreach (VegJob item in list)
			{
				if (item.Kind == VegJobKind.Stub || index.Find(item.Name) != null)
				{
					list4.Add(item);
				}
				else
				{
					list3.Add(item);
				}
			}
			list = list4;
		}
		return new VegetationPlan
		{
			Project = project2,
			Signature = signature,
			Looks = looks,
			Jobs = list,
			Missing = list3
		};
	}

	private static bool HasGreen(VegetationInventory inventory, string? district)
	{
		return inventory.CountOf("green", district ?? "none") > 0;
	}

	private static void AddPlants(VegJob job, IReadOnlyList<string> textures, string key)
	{
		job.Plants = ((job.Plants == null) ? textures.ToList() : job.Plants.Concat(textures).Distinct(StringComparer.OrdinalIgnoreCase).ToList());
		job.PlantArea = key;
		AddPart(job, "ground");
	}

	private static void AddPart(VegJob job, string part)
	{
		if (!job.Parts.Contains(part))
		{
			job.Parts.Add(part);
		}
	}

	internal static string LookOf(VegJob job, VegLooks looks)
	{
		List<string> list = new List<string>();
		if (job.Leaves != null)
		{
			list.Add("leaves=" + (looks.LeafStyleFor(job.Leaves.Group, job.Name, job.Leaves.Species)?.Key ?? "-"));
		}
		if (job.Cards != null)
		{
			list.Add("cards=" + string.Join(";", job.Cards.Select((string t) => looks.CardStyle(t)?.Key ?? "-").Distinct().OrderBy((string s) => s, StringComparer.Ordinal)));
		}
		if (job.Hedges != null)
		{
			list.Add("hedges=" + string.Join(";", job.Hedges.Select((string t) => looks.HedgeStyle(t)?.Key ?? "-").Distinct().OrderBy((string s) => s, StringComparer.Ordinal)));
		}
		if (job.HedgePalettes != null)
		{
			list.Add("hedgePalettes=" + ((looks.HedgeStyle(job.Name) != null) ? "on" : "off"));
		}
		if (job.GrassArea != null && job.Kind == VegJobKind.Game)
		{
			string text = looks.FileColour(job.GrassArea, job.Place);
			if (job.Green != null || job.Lawns != null || job.Palettes != null)
			{
				list.Add("colour=" + (text ?? "mod"));
			}
			if (job.Distant != null)
			{
				VegGrassLook vegGrassLook = looks.GrassOfKey(job.GrassArea);
				list.Add("distant=" + job.Distant + ((job.Distant == "own") ? ("|" + VegLooks.LookKey(vegGrassLook.Look) + "|" + VegLooks.FrameKey(VegLooks.FrameOfKey(job.GrassArea))) : ""));
			}
		}
		if (job.Plants != null)
		{
			list.Add("plants=" + (looks.FileColour(job.PlantArea ?? "all", job.Place) ?? "-"));
		}
		VegGrassEdit grass = job.Grass;
		if ((object)grass != null)
		{
			if (grass.Flowers)
			{
				VegFlowers flowers = looks.Project.Flowers;
				list.Add($"flowers={flowers.Mode}|{string.Join(",", flowers.Kinds)}|{flowers.Share}");
			}
			if (grass.Colour)
			{
				VegGrassLook vegGrassLook2 = looks.GrassOfKey(job.GrassArea);
				list.Add("blades=" + VegLooks.LookKey(vegGrassLook2.Look) + "|" + VegLooks.FrameKey(VegLooks.FrameOfKey(job.GrassArea)));
			}
		}
		return string.Join("\n", list);
	}
}
