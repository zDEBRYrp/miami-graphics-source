using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundBuildRequest
{
	public string GtaRoot { get; set; } = "";

	public Dictionary<string, GunSoundGunChoice> Guns { get; set; } = new Dictionary<string, GunSoundGunChoice>(StringComparer.OrdinalIgnoreCase);

	public GunSoundTargets? Targets { get; set; }

	public GunSoundGameIndex? Index { get; set; }

	public Action<string>? Log { get; set; }
}
