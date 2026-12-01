using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class AwcReplaceReport
{
	public List<AwcReplacedWave> Replaced { get; } = new List<AwcReplacedWave>();

	public List<uint> Missing { get; } = new List<uint>();

	public int BytesBefore { get; set; }

	public int BytesAfter { get; set; }
}
