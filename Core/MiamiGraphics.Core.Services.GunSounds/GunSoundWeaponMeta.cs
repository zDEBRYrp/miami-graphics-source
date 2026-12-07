using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundWeaponMeta
{
	public string Name { get; set; } = "";

	public string Audio { get; set; } = "";

	public double? TimeBetweenShots { get; set; }

	public string WeaponFlags { get; set; } = "";

	public List<string> AttachComponents { get; set; } = new List<string>();

	public string Source { get; set; } = "";

	public bool IsAutomatic => WeaponFlags.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Any((string f) => f.Equals("Automatic", StringComparison.OrdinalIgnoreCase));
}
