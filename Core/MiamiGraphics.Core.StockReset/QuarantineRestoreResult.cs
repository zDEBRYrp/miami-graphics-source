using System.Collections.Generic;

namespace MiamiGraphics.Core.StockReset;

public sealed record QuarantineRestoreResult(List<string> Returned, List<string> Conflicts, List<(string Path, string Error)> Failed, int Remaining);
