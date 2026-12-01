using System;
using System.Collections.Generic;
using System.Linq;
using MiamiGraphics.Core.Services.Vegetation.Contract;
using MiamiGraphics.Core.Services.Vegetation.Data;
using MiamiGraphics.Core.Services.Vegetation.Dlc;
using MiamiGraphics.Core.Services.Vegetation.Index;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

public static class VegetationEstimate
{
	public const double DefaultPerWorkerMBps = 18.0;

	public static VegEstimateResult Estimate(VegProject project, VegetationInventory inventory, VegetationGameIndex index, BuildCache? cache, double throughputMBps = 0.0, InstalledManifest? installed = null, GreenPack? green = null, int workers = 0)
	{
		VegetationPlan vegetationPlan = VegetationPlanner.Plan(project, inventory, index);
		if (workers <= 0)
		{
			workers = BuildOptions.DefaultWorkers;
		}
		string text = VegetationBuilder.GreenSha(green);
		List<string> list = new List<string>();
		long num = 0L;
		long num2 = 0L;
		long num3 = 0L;
		int num4 = 0;
		Dictionary<string, int> partFiles = VegParts.All.ToDictionary((string p) => p, (string _) => 0);
		Dictionary<string, long> partBytes = VegParts.All.ToDictionary((string p) => p, (string _) => 0L);
		List<(string, long)> list2 = new List<(string, long)>();
		foreach (VegJob job in vegetationPlan.Jobs)
		{
			long num5;
			string text2;
			if (job.Kind == VegJobKind.Stub)
			{
				num5 = 524288L;
				text2 = "stub:" + text;
			}
			else
			{
				VegSource vegSource = index.Find(job.Name);
				num5 = vegSource.Size;
				try
				{
					text2 = vegSource.Identity;
				}
				catch (VegIndexStaleException)
				{
					text2 = null;
				}
			}
			num += num5;
			BuildCacheEntry buildCacheEntry = ((text2 != null && cache != null) ? cache.Lookup(BuildCache.Key(job, text2, inventory.Sha256, text)) : null);
			long num6;
			if (buildCacheEntry != null)
			{
				num4++;
				num6 = buildCacheEntry.Size;
			}
			else
			{
				num3 += num5;
				num6 = num5;
			}
			num2 += num6;
			if (num6 > 0)
			{
				list2.Add((job.Name, num6));
			}
			foreach (string part in job.Parts)
			{
				partFiles[part]++;
				partBytes[part] += num5;
			}
		}
		double num7 = ((throughputMBps > 0.0) ? throughputMBps : (18.0 * (double)workers));
		double num8 = (double)num3 / 1048576.0 / num7;
		num8 += (double)num2 / 1048576.0 / 200.0;
		List<string> list3 = VegetationDlcLayout.CheckLimits(list2);
		if (list3.Count > 0)
		{
			list.Add("veg:too_big:" + string.Join(",", list3));
		}
		if (vegetationPlan.Missing.Count > 0)
		{
			list.Add($"missing:{vegetationPlan.Missing.Count}");
		}
		if (green == null && vegetationPlan.Jobs.Any((VegJob j) => j.Green != null || j.Distant != null || j.Kind == VegJobKind.Stub))
		{
			list.Add("green:absent");
		}
		bool unchanged = false;
		if (installed != null && installed.Signature == vegetationPlan.Signature)
		{
			try
			{
				unchanged = !VegetationStale.Check(installed, index, inventory.Sha256).IsStale;
			}
			catch
			{
				unchanged = false;
			}
		}
		List<VegEstimatePart> parts = (from p in VegParts.All
			where partFiles[p] > 0
			select new VegEstimatePart(p, partFiles[p], partBytes[p])).ToList();
		return new VegEstimateResult(vegetationPlan.Jobs.Count, num, num2, num2 * 2, Math.Round(num8, 1), unchanged, parts, list)
		{
			Cached = num4,
			Missing = vegetationPlan.Missing.Count,
			PacksNeeded = (int)Math.Max(1L, (num2 + 4026531840u - 1) / 4026531840u),
			PacksAvailable = VegetationDlcLayout.Packs.Count,
			CapShare = Math.Round((double)num2 / (double)(4026531840u * VegetationDlcLayout.Packs.Count), 3)
		};
	}
}
