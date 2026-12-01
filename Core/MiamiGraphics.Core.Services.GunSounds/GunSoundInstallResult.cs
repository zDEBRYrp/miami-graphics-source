using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundInstallResult
{
	public GunSoundInstalledState? State { get; set; }

	public GunSoundHostResult Host { get; set; }

	public List<string> Guns { get; set; } = new List<string>();

	public List<string> Warnings { get; set; } = new List<string>();
}
