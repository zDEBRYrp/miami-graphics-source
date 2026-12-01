using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundWeaponMeta
{
	public string Name { get; init; } = "";

	public string Audio { get; init; } = "";

	public double? TimeBetweenShots { get; init; }

	public string WeaponFlags { get; init; } = "";

	public List<string> AttachComponents { get; init; } = new List<string>();

	public string Source { get; init; } = "";

	public bool IsAutomatic => WeaponFlags.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Any((string f) => f.Equals("Automatic", StringComparison.OrdinalIgnoreCase));
}
