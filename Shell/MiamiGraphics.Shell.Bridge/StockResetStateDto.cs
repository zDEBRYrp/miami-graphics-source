using System.Collections.Generic;
using MiamiGraphics.Core.StockReset;

namespace MiamiGraphics.Shell.Bridge;

public sealed record StockResetStateDto(string? GameRoot, bool GameRunning, StockJobDto? Job, StockScanReport? Report, List<QuarantineSession> Quarantine, PlatformVerifyAction? Verify, List<string> Moved);
