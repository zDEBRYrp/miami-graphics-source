using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxSurfacePlan
{
	public string Text { get; init; } = "";

	public Dictionary<string, List<int>> Edited { get; init; } = new Dictionary<string, List<int>>(StringComparer.Ordinal);

	public Dictionary<string, List<int>> Shared { get; init; } = new Dictionary<string, List<int>>(StringComparer.Ordinal);

	public static FxSurfacePlan Make(string text, IReadOnlyDictionary<string, FxSurfaceLook> looks)
	{
		FxWeaponFxTable fxWeaponFxTable = FxWeaponFxTable.Parse(text);
		if (fxWeaponFxTable.InfoIds.Count == 0 || fxWeaponFxTable.Materials.Count == 0)
		{
			throw new FxException("blood", ("message", "weaponfx.dat без таблиц"));
		}
		Dictionary<int, HashSet<string>> dictionary = fxWeaponFxTable.InfoOwners();
		Dictionary<string, List<int>> dictionary2 = new Dictionary<string, List<int>>(StringComparer.Ordinal);
		Dictionary<string, List<int>> dictionary3 = new Dictionary<string, List<int>>(StringComparer.Ordinal);
		foreach (var (key, fxSurfaceLook2) in looks.OrderBy((KeyValuePair<string, FxSurfaceLook> kv) => kv.Key, StringComparer.Ordinal))
		{
			if (!FxSurfaceFamilies.All.TryGetValue(key, out string[] value))
			{
				continue;
			}
			string text3 = ((fxSurfaceLook2.Effect != null) ? FxHitCatalog.Canon(fxSurfaceLook2.Effect) : null);
			if (fxSurfaceLook2.Effect != null && text3 == null)
			{
				throw new FxException("hitLayerUnknown", ("effect", fxSurfaceLook2.Effect));
			}
			HashSet<string> hashSet = new HashSet<string>(value, StringComparer.OrdinalIgnoreCase);
			foreach (int item in from x in fxWeaponFxTable.BulletInfos(value)
				orderby x
				select x)
			{
				if (dictionary.TryGetValue(item, out var value2) && !value2.All(hashSet.Contains))
				{
					List<int> list3;
					if (!dictionary3.TryGetValue(key, out var value3))
					{
						List<int> list = (dictionary3[key] = new List<int>());
						list3 = list;
					}
					else
					{
						list3 = value3;
					}
					list3.Add(item);
					continue;
				}
				if (text3 != null)
				{
					fxWeaponFxTable.SetFx(item, text3);
				}
				if (Math.Abs(fxSurfaceLook2.Scale - 1.0) > 1E-09)
				{
					fxWeaponFxTable.ScaleFx(item, fxSurfaceLook2.Scale);
				}
				List<int> list5;
				if (!dictionary2.TryGetValue(key, out var value4))
				{
					List<int> list = (dictionary2[key] = new List<int>());
					list5 = list;
				}
				else
				{
					list5 = value4;
				}
				list5.Add(item);
			}
		}
		return new FxSurfacePlan
		{
			Text = fxWeaponFxTable.ToString(),
			Edited = dictionary2,
			Shared = dictionary3
		};
	}
}
