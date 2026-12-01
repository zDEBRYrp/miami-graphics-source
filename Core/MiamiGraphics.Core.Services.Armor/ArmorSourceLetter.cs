using System;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class ArmorSourceLetter
{
	public int Index { get; init; }

	public string Letter { get; init; } = "";

	public string YtdName { get; init; } = "";

	public byte[] Ytd { get; init; } = Array.Empty<byte>();

	public string Origin { get; init; } = "";
}
