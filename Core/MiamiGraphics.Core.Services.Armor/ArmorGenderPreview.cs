using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class ArmorGenderPreview
{
	public char Gender { get; init; }

	public string GlbRel { get; init; } = "";

	public string Folder { get; init; } = "";

	public int Drawable { get; init; }

	public string YddName { get; init; } = "";

	public bool HasCloth { get; init; }

	public bool UvOutOfRange { get; init; }

	public IReadOnlyList<ArmorLetterPreview> Letters { get; init; } = Array.Empty<ArmorLetterPreview>();
}
