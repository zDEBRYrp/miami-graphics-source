using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

public static class VegParts
{
	public const string Foliage = "foliage";

	public const string Cards = "cards";

	public const string Bushes = "bushes";

	public const string Hedges = "hedges";

	public const string Grass = "grass";

	public const string Ground = "ground";

	public const string Distant = "distant";

	public const string GrassMaps = "grassMaps";

	public const string Flowers = "flowers";

	public static readonly IReadOnlyList<string> All = new string[9] { "foliage", "cards", "bushes", "hedges", "grass", "ground", "distant", "grassMaps", "flowers" };
}
