using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class ArmorSourcePreview
{
	public string SourceKey { get; init; } = "";

	public string Title { get; init; } = "";

	public ArmorSourceKind Kind { get; init; }

	public string Dir { get; init; } = "";

	public IReadOnlyDictionary<char, ArmorGenderPreview> Genders { get; init; } = new Dictionary<char, ArmorGenderPreview>();

	public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();

	public bool CacheHit { get; init; }
}
