using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class HitSoundBankReport
{
	public Dictionary<string, int> Samples { get; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

	public List<uint> Dropped { get; } = new List<uint>();

	public (int Header, int Metadata, int Data) Before { get; set; }

	public (int Header, int Metadata, int Data) After { get; set; }

	public int BytesBefore { get; set; }

	public int BytesAfter { get; set; }
}
