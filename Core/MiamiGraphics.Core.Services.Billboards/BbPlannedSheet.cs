using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Billboards;

public sealed record BbPlannedSheet(BbSheet Sheet, bool Hd, IReadOnlyList<BbPlanItem> Items);
