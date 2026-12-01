using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundExtractedWave
{
	public string WeaponKey { get; set; } = "";

	public string Mode { get; set; } = "";

	public string Field { get; set; } = "";

	public byte[] Wav { get; set; } = Array.Empty<byte>();

	public string Sha256 { get; set; } = "";

	public int SampleRate { get; set; }

	public int DurationMs { get; set; }

	public double SourcePeakDb { get; set; }

	public double SourceRmsDb { get; set; }

	public int LeavesTotal { get; set; }

	public int LeavesChanged { get; set; }

	public int LeavesSilent { get; set; }

	public bool Silent { get; set; }

	public List<string> ChangedContainers { get; set; } = new List<string>();
}
