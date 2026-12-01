namespace MiamiGraphics.Bridge;

public sealed record CustomRoadsPlaceSheetDto(string Key, string Name, string Part, bool Far, int Width, int Height, string File, string? Family = null, bool Atlas = false);
