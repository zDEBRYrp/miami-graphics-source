using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxPlanMuzzle
{
	public int Weapons { get; init; }

	public int Fields { get; init; }

	public int Clones { get; init; }

	public int Restored { get; init; }

	public int BudgetUsed { get; init; }

	public int BudgetLimit { get; init; }

	public List<string> Skipped { get; init; } = new List<string>();
}
