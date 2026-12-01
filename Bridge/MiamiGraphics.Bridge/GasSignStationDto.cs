using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GasSignStationDto(string Id, float X, float Y, float Z, IReadOnlyList<string> Sheets);
