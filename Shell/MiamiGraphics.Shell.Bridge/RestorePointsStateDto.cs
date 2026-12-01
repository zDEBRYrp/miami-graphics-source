using System.Collections.Generic;
using MiamiGraphics.Core.RestorePoints;

namespace MiamiGraphics.Shell.Bridge;

public sealed record RestorePointsStateDto(RestorePointsSummary Summary, List<string> DefaultFiles, StockJobDto? Job);
