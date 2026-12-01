using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxMuzzlePart
{
	public List<FxMuzzleLook> Looks { get; set; } = new List<FxMuzzleLook>();

	public SortedDictionary<string, string> Weapons { get; set; } = new SortedDictionary<string, string>(StringComparer.Ordinal);

	public SortedDictionary<string, string> Groups { get; set; } = new SortedDictionary<string, string>(StringComparer.Ordinal);

	public string? Rest { get; set; }

	public FxMuzzleFlash? Suppressor { get; set; }

	public string? TargetOf(string weapon, string group)
	{
		if (!Weapons.TryGetValue(weapon, out string value))
		{
			if (!Groups.TryGetValue(group, out string value2))
			{
				return Rest;
			}
			return value2;
		}
		return value;
	}

	public FxMuzzleLook? Look(string id)
	{
		return Looks.FirstOrDefault((FxMuzzleLook l) => l.Id == id);
	}
}
