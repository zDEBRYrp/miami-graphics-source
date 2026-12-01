using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.AmbientSounds;

public sealed record AmbientMixStatus(bool Readable, IReadOnlyList<AmbientChannelStatus> Channels, string? Error);
