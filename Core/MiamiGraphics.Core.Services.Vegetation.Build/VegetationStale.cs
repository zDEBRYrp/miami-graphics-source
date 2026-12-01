using System;
using System.Collections.Generic;
using System.Linq;
using MiamiGraphics.Core.Services.Vegetation.Index;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

public static class VegetationStale
{
	public static VegStaleReport Check(InstalledManifest manifest, VegetationGameIndex index, string inventoryVersion)
	{
		VegStaleReport vegStaleReport = new VegStaleReport
		{
			InventoryChanged = !string.Equals(manifest.InventoryVersion, inventoryVersion, StringComparison.Ordinal),
			BuildChanged = (manifest.BuildVersion != 1)
		};
		Dictionary<string, string> dictionary = new Dictionary<string, string>(manifest.Sources, StringComparer.OrdinalIgnoreCase);
		foreach (InstalledFile file in manifest.Files)
		{
			if (!dictionary.ContainsKey(file.Name) && !string.IsNullOrEmpty(file.Identity))
			{
				dictionary[file.Name] = file.Identity;
			}
		}
		foreach (var (text3, text4) in dictionary.OrderBy((KeyValuePair<string, string> k) => k.Key, StringComparer.Ordinal))
		{
			if (text4.StartsWith("stub:", StringComparison.Ordinal))
			{
				continue;
			}
			VegSource vegSource = index.Find(text3);
			if (vegSource == null)
			{
				vegStaleReport.Missing.Add(text3);
				continue;
			}
			string a;
			try
			{
				a = vegSource.Identity;
			}
			catch (VegIndexStaleException)
			{
				a = "";
			}
			if (!string.Equals(a, text4, StringComparison.Ordinal))
			{
				vegStaleReport.Changed.Add(text3);
			}
		}
		foreach (string item in manifest.Missing)
		{
			if (index.Find(item) != null)
			{
				vegStaleReport.New.Add(item);
			}
		}
		return vegStaleReport;
	}
}
