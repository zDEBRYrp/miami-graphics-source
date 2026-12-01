using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record InteriorApplyResultDto(bool Success, string? ErrorMessage, int Props, int Removed, int Textures, int Lamps, List<string> Warnings);
