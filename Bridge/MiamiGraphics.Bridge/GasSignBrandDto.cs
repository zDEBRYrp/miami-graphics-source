using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GasSignBrandDto(string Id, string Name, IReadOnlyList<GasSignAreaDto> Areas, IReadOnlyList<GasSignStationDto> Stations);
