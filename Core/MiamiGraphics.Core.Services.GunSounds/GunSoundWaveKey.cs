using System;
using System.Globalization;

namespace MiamiGraphics.Core.Services.GunSounds;

public readonly record struct GunSoundWaveKey(string Container, uint StreamId)
{
	public override string ToString()
	{
		return $"{Container}#{StreamId:X8}";
	}

	public static bool TryParse(string s, out GunSoundWaveKey key)
	{
		key = default;
		int num = s.LastIndexOf('#');
		if (num <= 0 || !uint.TryParse(s.AsSpan(num + 1), NumberStyles.HexNumber, null, out var result))
		{
			return false;
		}
		key = new GunSoundWaveKey(s.Substring(0, num).ToLowerInvariant(), result & 0x1FFFFFFF);
		return true;
	}
}
