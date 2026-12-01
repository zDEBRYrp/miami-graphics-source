using System.Collections.Generic;

namespace MiamiGraphics.Core.StockReset;

public sealed record QuarantineMoveResult(string? SessionId, List<string> Moved, List<(string Path, string Error)> Failed);
