using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record CustomRoadsPlaceDto(string Id, string Base, string Url, float[] Center, float Radius, float[] Eye, float[] Look, IReadOnlyList<CustomRoadsPlaceSheetDto> Sheets, IReadOnlyList<string> Missing, bool FromCache, double Seconds);
