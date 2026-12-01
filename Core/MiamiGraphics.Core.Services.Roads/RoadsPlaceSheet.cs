namespace MiamiGraphics.Core.Services.Roads;

public sealed record RoadsPlaceSheet(string Key, string Name, string Dict, RoadPart Part, bool Far)
{
	public string? File { get; set; }

	public int Width { get; set; }

	public int Height { get; set; }
}
