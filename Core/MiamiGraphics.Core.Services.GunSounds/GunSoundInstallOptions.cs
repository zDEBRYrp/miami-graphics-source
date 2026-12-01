using System;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundInstallOptions
{
	public GunSoundHostPaths? Host { get; set; }

	public string? StatePath { get; set; }

	public GunSoundTargets? Targets { get; set; }

	public GunSoundGameIndex? Index { get; set; }

	public Func<string, string>? Sha { get; set; }

	public Action<string>? Log { get; set; }
}
