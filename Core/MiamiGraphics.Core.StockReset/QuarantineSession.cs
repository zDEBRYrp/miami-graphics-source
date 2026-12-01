using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.StockReset;

public sealed record QuarantineSession(string Id, string GameRoot, DateTime CreatedAtUtc, List<QuarantineItem> Items, int Files, long Bytes);
