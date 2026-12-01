using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Billboards;

public sealed record BbDistrict(string Name, IReadOnlyList<string> Zones, IReadOnlyList<string> Ids);
