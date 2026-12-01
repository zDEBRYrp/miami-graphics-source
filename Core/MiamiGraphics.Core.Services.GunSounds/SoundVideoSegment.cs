using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class SoundVideoSegment
{
	public double StartSec { get; set; }

	public double EndSec { get; set; }

	public double TimecodeSec { get; set; }

	public int Shots { get; set; }

	public int MedianIntervalMs { get; set; }

	public string? WeaponKey { get; set; }

	public string? Mode { get; set; }

	public double Score { get; set; }

	public List<SoundVideoCandidate> Candidates { get; set; } = new List<SoundVideoCandidate>();

	internal float[] Signature { get; set; } = Array.Empty<float>();

	internal double PeakDb { get; set; }
}
