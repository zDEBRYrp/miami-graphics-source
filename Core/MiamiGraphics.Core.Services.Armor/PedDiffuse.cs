using System;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class PedDiffuse
{
	public byte[] Rgba { get; set; } = Array.Empty<byte>();

	public int Width { get; set; }

	public int Height { get; set; }
}
