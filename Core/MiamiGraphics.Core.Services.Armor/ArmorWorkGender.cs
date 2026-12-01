using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class ArmorWorkGender
{
	public string Mode { get; set; } = "each";

	public int One { get; set; }

	public string Folder { get; set; } = "";

	public int Drawable { get; set; }

	public List<ArmorWorkLetter> Letters { get; set; } = new List<ArmorWorkLetter>();

	public int UvSplit { get; set; }

	public List<ArmorWorkCharm> Charms { get; set; } = new List<ArmorWorkCharm>();
}
