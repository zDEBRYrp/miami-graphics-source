using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record VegetationInstalledDto(string Signature, string At, long Bytes, int Files, List<string> Packs);
