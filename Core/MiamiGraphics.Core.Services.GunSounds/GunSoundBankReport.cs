using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundBankReport
{
	public string WeaponKey { get; set; } = "";

	public string Group { get; set; } = "streaming";

	public string FileName { get; set; } = "";

	public string Container { get; set; } = "";

	public uint ItemHash { get; set; }

	public string NewSettingsName { get; set; } = "";

	public uint NewSettingsHash { get; set; }

	public uint VanillaSettingsHash { get; set; }

	public GunSoundTail Tail { get; set; }

	public List<string> NulledFields { get; set; } = new List<string>();

	public string? OldBank { get; set; }

	public int Bytes { get; set; }

	public int SampleRateCap { get; set; }

	public List<string> CustomFields { get; set; } = new List<string>();

	public List<string> ClonedFields { get; set; } = new List<string>();

	public List<string> MixedFields { get; set; } = new List<string>();

	public List<string> MutedFields { get; set; } = new List<string>();

	public uint NormalStreamId { get; set; }

	public uint SuppressedStreamId { get; set; }

	public Dictionary<string, uint> MixStreamIds { get; set; } = new Dictionary<string, uint>();

	public List<uint> CopiedStreamIds { get; set; } = new List<uint>();

	public int ClonedObjects { get; set; }
}
