using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record FxPlanMuzzleDto(int Weapons, int Fields, int Clones, int Restored, int BudgetUsed, int BudgetLimit, IReadOnlyList<string> Skipped);
