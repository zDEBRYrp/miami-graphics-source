using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxMuzzleReport
{
	public bool Unchanged { get; set; }

	public bool FromCache { get; set; }

	public int Stripped { get; set; }

	public List<string> Built { get; } = new List<string>();

	public List<string> Missing { get; } = new List<string>();

	public SortedDictionary<string, string> Greys { get; } = new SortedDictionary<string, string>(StringComparer.Ordinal);

	public int Records { get; set; }
}
