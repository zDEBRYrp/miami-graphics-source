using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxParts
{
	public const string Tracers = "tracers";

	public const string Kill = "kill";

	public const string Blood = "blood";

	public const string ScreenHits = "screenHits";

	public const string KillSign = "killSign";

	public const string Fire = "fire";

	public const string Muzzle = "muzzle";

	public static readonly IReadOnlyList<string> All = new string[7] { "tracers", "kill", "blood", "screenHits", "killSign", "fire", "muzzle" };

	public const string Ammo = "ammo";

	public const string AmmoHud = "ammoHud";

	public const string LampFx = "lampFx";

	public static bool IsPart(string? s)
	{
		if (s != null)
		{
			return All.Contains(s, StringComparer.Ordinal);
		}
		return false;
	}
}
