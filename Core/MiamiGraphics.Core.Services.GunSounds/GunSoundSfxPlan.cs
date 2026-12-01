using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundSfxPlan
{
	public Dictionary<GunSoundWaveKey, WavPcm> Waves { get; } = new Dictionary<GunSoundWaveKey, WavPcm>();

	public HashSet<GunSoundWaveKey> Silenced { get; } = new HashSet<GunSoundWaveKey>();

	public List<string> Guns { get; } = new List<string>();

	public SortedSet<string> AlsoChanged { get; } = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

	public List<string> Warnings { get; } = new List<string>();

	public List<(string Weapon, string Mode)> Missed { get; } = new List<(string, string)>();
}
