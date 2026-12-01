using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record FlagEncodedDto(string Sheet, int W, int H, int Levels, string Dxt, IReadOnlyList<string>? Mips, int ChangedBlocks, int TotalBlocks, double? Psnr);
