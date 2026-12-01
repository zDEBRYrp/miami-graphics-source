using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record CaptZonesLookDto(string? Colour, double? Opacity, double? Glow, Dictionary<string, CaptZoneOwnLookDto>? Zones);
