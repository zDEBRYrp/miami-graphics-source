using System;
using System.Collections.Generic;
using System.Threading;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

public sealed class VegJobOutcome
{
	public byte[]? Bytes { get; set; }

	public List<string> Kinds { get; } = new List<string>();

	public Dictionary<string, long> Counts { get; } = new Dictionary<string, long>(StringComparer.Ordinal);

	public int SharedTail { get; set; }

	public int NotGreen { get; set; }

	public List<string> Skipped { get; } = new List<string>();

	internal CancellationToken Cancel { get; init; }

	public void Add(string key, long value = 1L)
	{
		Counts[key] = Counts.GetValueOrDefault(key) + value;
	}

	internal void Kind(string kind)
	{
		if (!Kinds.Contains(kind))
		{
			Kinds.Add(kind);
		}
	}
}
