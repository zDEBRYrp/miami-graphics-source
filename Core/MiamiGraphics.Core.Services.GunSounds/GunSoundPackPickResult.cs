using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundPackPickResult
{
	public Dictionary<string, string?> Files { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public int WavesReverted { get; set; }

	public int BanksRestored { get; set; }

	public List<GunSoundPickShared> Shared { get; } = new List<GunSoundPickShared>();

	public List<string> Warnings { get; } = new List<string>();
}
