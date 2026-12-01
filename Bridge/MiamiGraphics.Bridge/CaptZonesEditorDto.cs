using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record CaptZonesEditorDto(CaptZonesStatusDto Status, CaptZonesLookDto? Look, bool LookInGame, IReadOnlyList<CaptZoneDto> Zones, string? Error);
