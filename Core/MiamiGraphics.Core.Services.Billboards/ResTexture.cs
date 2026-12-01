using System;

namespace MiamiGraphics.Core.Services.Billboards;

public sealed class ResTexture
{
	public string Name { get; init; } = "";

	public ResTexFormat Format { get; init; }

	public uint RawFormat { get; init; }

	public int Width { get; init; }

	public int Height { get; init; }

	public int Levels { get; init; }

	public int DataOffset { get; init; }

	public int Bytes { get; init; }

	public int Writable { get; internal set; }

	public int[] LevelOffsets { get; init; } = Array.Empty<int>();

	public int[] LevelBytes { get; init; } = Array.Empty<int>();

	public override string ToString()
	{
		return $"{Name} {Format} {Width}×{Height} L{Levels} @{DataOffset} {Bytes} б";
	}
}
