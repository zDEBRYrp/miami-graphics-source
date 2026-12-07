using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class ArmorSourceGender
{
	public char Gender { get; set; }

	public string Folder { get; set; } = "";

	public int Drawable { get; set; }

	public string YddName { get; set; } = "";

	public byte[] Ydd { get; set; } = Array.Empty<byte>();

	public List<ArmorSourceLetter> Letters { get; set; } = new List<ArmorSourceLetter>();

	public bool HasCloth { get; set; }

	public bool UvOutOfRange { get; set; }

	public string Origin { get; set; } = "";
}
