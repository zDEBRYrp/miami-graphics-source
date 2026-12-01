using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record BigMapAnalysisDto(bool Installable, string PackFormat, List<string> TargetPaths, List<string> Warnings, List<string> PhotoPaths, long TotalBytes);
