using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.HotSwap;

public sealed record ReduxMarkerSet(IReadOnlyList<string> Added, IReadOnlyList<string> Replaced)
{
	public int Count => Added.Count + Replaced.Count;

	public static ReduxMarkerSet OfAdded(IReadOnlyList<string> added)
	{
		return new ReduxMarkerSet(added, Array.Empty<string>());
	}
}
