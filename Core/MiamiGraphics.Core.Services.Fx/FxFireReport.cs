using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxFireReport
{
	public bool Unchanged { get; set; }

	public bool FromCache { get; set; }

	public int Restored { get; set; }

	public List<string> Built { get; } = new List<string>();

	public List<string> Missing { get; } = new List<string>();

	public SortedDictionary<string, string> Greys { get; } = new SortedDictionary<string, string>(StringComparer.Ordinal);

	public SortedDictionary<string, string> DonorTextures { get; } = new SortedDictionary<string, string>(StringComparer.Ordinal);
}
