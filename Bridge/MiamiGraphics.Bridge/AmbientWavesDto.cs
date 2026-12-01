using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record AmbientWavesDto(string Channel, IReadOnlyList<AmbientWaveDto> Waves, bool Pending, int Replaced, string? Error = null);
