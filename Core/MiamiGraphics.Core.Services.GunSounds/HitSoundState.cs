using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class HitSoundState
{
	public List<string> Parts { get; set; } = new List<string>();

	public string BankSha { get; set; } = "";

	public DateTime InstalledAt { get; set; }

	public Dictionary<string, string> Names { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public string? Design { get; set; }
}
