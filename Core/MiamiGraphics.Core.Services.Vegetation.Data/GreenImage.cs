using System;

namespace MiamiGraphics.Core.Services.Vegetation.Data;

public sealed class GreenImage
{
	public required int Index { get; set; }

	public required string Format { get; set; }

	public required int Width { get; set; }

	public required int Height { get; set; }

	public required int Levels { get; set; }

	public required bool Green { get; set; }

	public required string Sha256 { get; set; }

	public required byte[] Payload { get; set; }

	public int LevelOffset(int level)
	{
		int num = 0;
		for (int i = 0; i < level; i++)
		{
			num += LevelBytes(i);
		}
		return num;
	}

	public int LevelBytes(int level)
	{
		return GreenPack.BlockBytes(Format, Math.Max(1, Width >> level), Math.Max(1, Height >> level));
	}

	public byte[] Level(int level)
	{
		return Payload.AsSpan(LevelOffset(level), LevelBytes(level)).ToArray();
	}
}
