using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class ArmorSourceBundle
{
	public string SourceKey { get; set; } = "";

	public string Title { get; set; } = "";

	public ArmorSourceKind Kind { get; set; }

	public string Stamp { get; set; } = "";

	public Dictionary<char, ArmorSourceGender> Genders { get; } = new Dictionary<char, ArmorSourceGender>();

	public List<string> Notes { get; } = new List<string>();
}
