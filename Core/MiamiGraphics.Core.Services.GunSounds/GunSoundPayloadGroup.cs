using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundPayloadGroup
{
	public string Group { get; set; } = "streaming";

	public byte[] Dat151 { get; set; } = Array.Empty<byte>();

	public byte[] Dat54 { get; set; } = Array.Empty<byte>();

	public Dictionary<string, byte[]> Awcs { get; set; } = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

	public List<string> Guns { get; set; } = new List<string>();

	public GunSoundGroupLayout Layout => GunSoundPackLayout.For(Group);
}
