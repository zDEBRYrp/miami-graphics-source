using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace MiamiGraphics.Core.Services.Armor;

public sealed record UvReport(IReadOnlyList<UvLodReport> Lods)
{
	public bool AnyOutOfRange => Lods.Any((UvLodReport l) => l.OutOfRange > 0);

	public override string ToString()
	{
		StringBuilder stringBuilder = new StringBuilder();
		foreach (UvLodReport lod in Lods)
		{
			stringBuilder.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0}: геометрий {1}, вершин {2}, u {3:0.####}..{4:0.####}, v {5:0.####}..{6:0.####}, вне [0,1]: {7}", lod.Lod, lod.Geometries, lod.Vertices, lod.MinU, lod.MaxU, lod.MinV, lod.MaxV, lod.OutOfRange));
		}
		return stringBuilder.ToString();
	}
}
