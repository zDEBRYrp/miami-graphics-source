using System;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class WavPcmFormatException : FormatException
{
	public WavPcmFormatException(string message)
		: base(message)
	{
	}
}
