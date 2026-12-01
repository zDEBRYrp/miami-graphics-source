using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundTargetsValidation
{
	public bool GameFound { get; set; }

	public string? GameBuild { get; set; }

	public bool BuildMatches { get; set; }

	public Dictionary<string, GunSoundWeaponSupport> Weapons { get; set; } = new Dictionary<string, GunSoundWeaponSupport>(StringComparer.OrdinalIgnoreCase);
}
