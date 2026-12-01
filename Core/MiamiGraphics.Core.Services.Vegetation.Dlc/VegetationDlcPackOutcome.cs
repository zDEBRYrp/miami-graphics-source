using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Vegetation.Dlc;

public sealed record VegetationDlcPackOutcome(VegetationDlcPack Pack, string Path, bool Written, bool Removed, long Bytes, int Files, IReadOnlyList<int> Streams);
