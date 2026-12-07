using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class ArmorGenderPreview
{
	public char Gender { get; set; }

	public string GlbRel { get; set; } = "";

	public string Folder { get; set; } = "";

	public int Drawable { get; set; }

	public string YddName { get; set; } = "";

	public bool HasCloth { get; set; }

	public bool UvOutOfRange { get; set; }

	public IReadOnlyList<ArmorLetterPreview> Letters { get; set; } = Array.Empty<ArmorLetterPreview>();
}
