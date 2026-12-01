using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record BillboardDistrictDto(string Name, List<string> Zones, List<string> Ids);
