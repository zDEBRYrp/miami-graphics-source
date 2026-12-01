using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class UvSplitPlan
{
	internal PedUvSplit.Mesh High { get; }

	internal PedUvSplit.Raster Raster { get; }

	internal List<UvMove> Moves { get; }

	public UvSplitReport Report { get; }

	public bool Empty => Moves.Count == 0;

	internal UvSplitPlan(PedUvSplit.Mesh high, PedUvSplit.Raster raster, List<UvMove> moves, UvSplitReport report)
	{
		High = high;
		Raster = raster;
		Moves = moves;
		Report = report;
	}
}
