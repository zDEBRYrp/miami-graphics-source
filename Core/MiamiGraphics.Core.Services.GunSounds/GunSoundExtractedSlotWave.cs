using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundExtractedSlotWave
{
	public string Wave { get; set; } = "";

	public string SlotId { get; set; } = "";

	public string Kind { get; set; } = "";

	public string Part { get; set; } = "";

	public List<string> Weapons { get; set; } = new List<string>();

	public byte[] Wav { get; set; } = Array.Empty<byte>();

	public string Sha256 { get; set; } = "";

	public int SampleRate { get; set; }

	public int DurationMs { get; set; }

	public double PeakDb { get; set; }

	public bool Silent { get; set; }
}
