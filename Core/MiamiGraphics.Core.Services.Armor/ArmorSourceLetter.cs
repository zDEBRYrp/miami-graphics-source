using System;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class ArmorSourceLetter
{
	public int Index { get; set; }

	public string Letter { get; set; } = "";

	public string YtdName { get; set; } = "";

	public byte[] Ytd { get; set; } = Array.Empty<byte>();

	public string Origin { get; set; } = "";
}
