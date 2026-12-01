using System.Globalization;

namespace MiamiGraphics.Core.Services.Armor;

public sealed record UvSplitReport(int Islands, int Conflicting, int Moved, int Unplaced, double SharedBefore, double SharedAfter)
{
	public override string ToString()
	{
		return string.Format(CultureInfo.InvariantCulture, "кусков {0}, общих {1}, перенесено {2}, не влезло {3}; общих текселей {4:0.0} % -> {5:0.0} %", Islands, Conflicting, Moved, Unplaced, SharedBefore, SharedAfter);
	}
}
