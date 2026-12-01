using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class VanillaVestFiles
{
	public char Gender { get; init; }

	public VanillaVestSide Side { get; init; }

	public byte[] Ydd { get; init; } = Array.Empty<byte>();

	public string YddSource { get; init; } = "";

	public IReadOnlyList<(string Letter, string YtdName, byte[] Ytd, string Source)> Letters { get; init; } = Array.Empty<(string, string, byte[], string)>();
}
