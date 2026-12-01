using System.Globalization;
using MiamiGraphics.Core.Services.Vegetation.Contract;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

public sealed record LeafStyle(CompiledEffect? Compiled, double Foliage, double Species)
{
	public string Key => $"{((Compiled == null) ? "-" : VegLooks.LookKey(Compiled.Look))}|{Foliage.ToString(CultureInfo.InvariantCulture)}|{Species.ToString("R", CultureInfo.InvariantCulture)}";
}
