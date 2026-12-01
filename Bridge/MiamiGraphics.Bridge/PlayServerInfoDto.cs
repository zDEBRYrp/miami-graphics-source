using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record PlayServerInfoDto(string? Server, string? Suggested, bool MajesticFound, bool RageMpFound, bool Misplaced, string? PlacedFor = null, List<string>? ReinstallFor = null, List<PlayServerPlacedDto>? Places = null, bool Billboards = false, string? BillboardsName = null, bool Flags = false);
