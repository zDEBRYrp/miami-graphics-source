using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxTracersPart
{
	public List<FxLook> Looks { get; set; } = new List<FxLook>();

	public SortedDictionary<string, string> Weapons { get; set; } = new SortedDictionary<string, string>(StringComparer.Ordinal);

	public string? Rest { get; set; }
}
