using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class ArmorSourceBundle
{
	public string SourceKey { get; init; } = "";

	public string Title { get; init; } = "";

	public ArmorSourceKind Kind { get; init; }

	public string Stamp { get; init; } = "";

	public Dictionary<char, ArmorSourceGender> Genders { get; } = new Dictionary<char, ArmorSourceGender>();

	public List<string> Notes { get; } = new List<string>();
}
