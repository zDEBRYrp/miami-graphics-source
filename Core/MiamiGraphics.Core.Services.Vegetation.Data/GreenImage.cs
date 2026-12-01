using System;

namespace MiamiGraphics.Core.Services.Vegetation.Data;

public sealed class GreenImage
{
	public required int Index { get; init; }

	public required string Format { get; init; }

	public required int Width { get; init; }

	public required int Height { get; init; }

	public required int Levels { get; init; }

	public required bool Green { get; init; }

	public required string Sha256 { get; init; }

	public required byte[] Payload { get; init; }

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
