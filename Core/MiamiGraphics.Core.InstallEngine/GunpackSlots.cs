using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.InstallEngine;

public static class GunpackSlots
{
	public const string Prefix = "weapon-";

	public static string Of(string internalName)
	{
		return "weapon-" + LayerPlanner.NormalizeSlot(internalName);
	}

	public static List<string> Of(IEnumerable<string> internalNames)
	{
		return internalNames.Where((string n) => !string.IsNullOrWhiteSpace(n)).Select(Of).Distinct(StringComparer.Ordinal)
			.ToList();
	}

	public static string? InternalNameOf(string slot)
	{
		if (!slot.StartsWith("weapon-", StringComparison.Ordinal) || slot.Length <= "weapon-".Length)
		{
			return null;
		}
		int length = "weapon-".Length;
		return slot.Substring(length, slot.Length - length);
	}
}
