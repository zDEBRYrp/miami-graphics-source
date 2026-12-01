using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundItemTarget
{
	public string Name { get; set; } = "";

	public string Hash { get; set; } = "";

	public string RecordB64 { get; set; } = "";

	public GunSoundRelLocation Source { get; set; } = new GunSoundRelLocation();

	public GunSoundDefiner Definer { get; set; } = new GunSoundDefiner();

	public List<string>? Definers { get; set; }

	[JsonIgnore]
	public uint HashValue => GunSoundWeaponTarget.ParseHash(Hash);

	public byte[] Record()
	{
		return Convert.FromBase64String(RecordB64);
	}
}
