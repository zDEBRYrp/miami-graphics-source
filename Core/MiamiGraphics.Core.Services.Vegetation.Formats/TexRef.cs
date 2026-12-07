using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.Vegetation.Formats;

public sealed class TexRef
{
	public string Name { get; set; } = "";

	public TexFormat Format { get; set; }

	public uint FormatCode { get; set; }

	public int Width { get; set; }

	public int Height { get; set; }

	public int Levels { get; set; }

	public int Stride { get; set; }

	public long StructAt { get; set; } = -1L;

	public long DataAt { get; set; } = -1L;

	public int Bytes { get; set; }

	public int Writable { get; internal set; }

	public IReadOnlyList<LevelSpan> Spans { get; set; } = Array.Empty<LevelSpan>();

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
