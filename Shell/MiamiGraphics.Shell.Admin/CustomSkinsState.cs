using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Shell.Admin;

public sealed class CustomSkinsState
{
	public int SchemaVersion { get; set; } = 1;

	public List<CustomSkinEntry> Customs { get; set; } = new List<CustomSkinEntry>();

	public List<AnimDetailEntry> AnimDetails { get; set; } = new List<AnimDetailEntry>();

	public List<AnimDetailEntry> TakeAnimDetails(string internalName)
	{
		List<AnimDetailEntry> list = AnimDetails.Where((AnimDetailEntry a) => string.Equals(a.InternalName, internalName, StringComparison.OrdinalIgnoreCase)).ToList();
		if (list.Count > 0)
		{
			AnimDetails.RemoveAll((AnimDetailEntry a) => string.Equals(a.InternalName, internalName, StringComparison.OrdinalIgnoreCase));
		}
		return list;
	}
}
