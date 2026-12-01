using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class ArmorSourceGender
{
	public char Gender { get; init; }

	public string Folder { get; init; } = "";

	public int Drawable { get; init; }

	public string YddName { get; init; } = "";

	public byte[] Ydd { get; init; } = Array.Empty<byte>();

	public List<ArmorSourceLetter> Letters { get; init; } = new List<ArmorSourceLetter>();

	public bool HasCloth { get; set; }

	public bool UvOutOfRange { get; set; }

	public string Origin { get; init; } = "";
}
