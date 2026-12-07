using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class VanillaVestFiles
{
	public char Gender { get; set; }

	public VanillaVestSide Side { get; set; }

	public byte[] Ydd { get; set; } = Array.Empty<byte>();

	public string YddSource { get; set; } = "";

	public IReadOnlyList<(string Letter, string YtdName, byte[] Ytd, string Source)> Letters { get; set; } = Array.Empty<(string, string, byte[], string)>();
}
