using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record AmbientMixStatusDto(bool GtaFound, bool Readable, IReadOnlyList<AmbientChannelDto> Channels, IReadOnlyDictionary<string, int> Saved, string? PlayServer, string? AppliedAt, string? Error = null);
