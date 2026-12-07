using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class ArmorSourcePreview
{
	public string SourceKey { get; set; } = "";

	public string Title { get; set; } = "";

	public ArmorSourceKind Kind { get; set; }

	public string Dir { get; set; } = "";

	public IReadOnlyDictionary<char, ArmorGenderPreview> Genders { get; set; } = new Dictionary<char, ArmorGenderPreview>();

	public IReadOnlyList<string> Notes { get; set; } = Array.Empty<string>();

	public bool CacheHit { get; set; }
}
