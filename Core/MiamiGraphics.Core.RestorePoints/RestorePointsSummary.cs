using System.Collections.Generic;

namespace MiamiGraphics.Core.RestorePoints;

public sealed record RestorePointsSummary(List<RestorePointInfo> Points, long StoreBytes, long BudgetBytes, long FreeBytes, long MinFreeBytes);
