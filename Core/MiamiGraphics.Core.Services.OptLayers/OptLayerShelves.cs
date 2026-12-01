using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.OptLayers;

public static class OptLayerShelves
{
	public static IReadOnlyList<(string Name, byte[] Data, int Before, int After)> Clean(string gtaRoot, string? namesCachePath, string? vanillaCacheDir, IReadOnlyList<string>? ytyps = null)
	{
		IReadOnlyList<string> readOnlyList = ytyps ?? InteriorClutterDetector.DefaultYtyps;
		Dictionary<string, byte[]> dictionary = InteriorVanillaSource.Find(gtaRoot, readOnlyList, vanillaCacheDir);
		List<(string, byte[], int, int)> list = new List<(string, byte[], int, int)>();
		foreach (string item in readOnlyList)
		{
			if (!dictionary.TryGetValue(item, out var value))
			{
				continue;
			}
			IReadOnlyList<uint> readOnlyList2 = InteriorClutterStripper.HashesOf(value);
			if (readOnlyList2.Count != 0)
			{
				IReadOnlyDictionary<uint, string> names = InteriorNameResolver.Resolve(gtaRoot, readOnlyList2, namesCachePath);
				InteriorClutterStripper.Result result = InteriorClutterStripper.Strip(value, names);
				if (result.Data != null && result.After < result.Before)
				{
					list.Add((item, result.Data, result.Before, result.After));
				}
			}
		}
		return list;
	}
}
