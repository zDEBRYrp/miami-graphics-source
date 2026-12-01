using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record VectorMapDto(bool IsFound, List<VectorMapHostDto> Hosts, int YddCount, string Fingerprint, List<string> Companions, int CustomYddCount = 0);
