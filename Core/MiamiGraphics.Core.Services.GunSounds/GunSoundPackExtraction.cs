using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundPackExtraction
{
	public List<GunSoundExtractedWave> Waves { get; } = new List<GunSoundExtractedWave>();

	public List<string> Warnings { get; } = new List<string>();

	public Dictionary<string, string> Containers { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
