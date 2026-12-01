using System;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class PedDiffuse
{
	public byte[] Rgba { get; init; } = Array.Empty<byte>();

	public int Width { get; init; }

	public int Height { get; init; }
}
