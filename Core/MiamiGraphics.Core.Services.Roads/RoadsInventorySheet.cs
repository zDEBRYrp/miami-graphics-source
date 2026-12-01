namespace MiamiGraphics.Core.Services.Roads;

public sealed record RoadsInventorySheet(string Name, RoadPart Part, string Family, bool Far, string Format, int Width, int Height, int Levels, bool Atlas = false);
