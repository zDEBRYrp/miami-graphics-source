using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxMuzzleGroups
{
	public static readonly IReadOnlyList<string> All = new string[6] { "pistol", "smg", "rifle", "mg", "sniper", "shotgun" };

	public static bool IsGroup(string? s)
	{
		if (s != null)
		{
			return All.Contains(s, StringComparer.Ordinal);
		}
		return false;
	}
}
