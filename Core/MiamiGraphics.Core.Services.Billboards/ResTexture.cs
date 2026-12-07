using System;

namespace MiamiGraphics.Core.Services.Billboards;

public sealed class ResTexture
{
	public string Name { get; set; } = "";

	public ResTexFormat Format { get; set; }

	public uint RawFormat { get; set; }

	public int Width { get; set; }

	public int Height { get; set; }

	public int Levels { get; set; }

	public int DataOffset { get; set; }

	public int Bytes { get; set; }

	public int Writable { get; internal set; }

	public int[] LevelOffsets { get; set; } = Array.Empty<int>();

	public int[] LevelBytes { get; set; } = Array.Empty<int>();

	public override string ToString()
	{
		return $"{Name} {Format} {Width}×{Height} L{Levels} @{DataOffset} {Bytes} б";
	}
}
