using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.Vegetation.Formats;

public sealed class TexRef
{
	public string Name { get; init; } = "";

	public TexFormat Format { get; init; }

	public uint FormatCode { get; init; }

	public int Width { get; init; }

	public int Height { get; init; }

	public int Levels { get; init; }

	public int Stride { get; init; }

	public long StructAt { get; init; } = -1L;

	public long DataAt { get; init; } = -1L;

	public int Bytes { get; init; }

	public int Writable { get; internal set; }

	public IReadOnlyList<LevelSpan> Spans { get; init; } = Array.Empty<LevelSpan>();

	public ResourceTextures? Owner { get; internal set; }

	public static TexRef Create(string name, TexFormat format, int width, int height, int levels)
	{
		LevelSpan[] array = TextureCodec.Spans(format, width, height, levels);
		int num = array.Sum((LevelSpan s) => s.Bytes);
		return new TexRef
		{
			Name = name,
			Format = format,
			Width = width,
			Height = height,
			Levels = levels,
			Bytes = num,
			Writable = num,
			Spans = array
		};
	}

	public override string ToString()
	{
		return $"{Name} {Format} {Width}×{Height} ×{Levels} ({Bytes} Б, своих {Writable})";
	}
}
