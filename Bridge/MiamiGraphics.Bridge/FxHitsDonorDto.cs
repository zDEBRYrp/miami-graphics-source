using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record FxHitsDonorDto(IReadOnlyDictionary<string, double> Keys, string? Texture, bool OwnKeys, bool OwnTexture, string? Error);
