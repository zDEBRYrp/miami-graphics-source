using System;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundGunChoice
{
	public string? NormalWavPath { get; set; }

	public string? SuppressedWavPath { get; set; }

	public GunSoundTail Tail { get; set; }

	public static GunSoundTail ParseTail(string? tail)
	{
		if (!string.Equals(tail?.Trim(), "none", StringComparison.OrdinalIgnoreCase))
		{
			return GunSoundTail.Vanilla;
		}
		return GunSoundTail.None;
	}
}
