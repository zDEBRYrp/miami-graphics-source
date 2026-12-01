using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record VegetationEstimateDto(int Files, long Bytes, long DiskBytes, double Seconds, bool Unchanged, List<VegetationEstimatePartDto> Parts, List<string> Warnings);
