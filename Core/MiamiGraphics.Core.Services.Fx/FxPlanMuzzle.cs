using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxPlanMuzzle
{
	public int Weapons { get; set; }

	public int Fields { get; set; }

	public int Clones { get; set; }

	public int Restored { get; set; }

	public int BudgetUsed { get; set; }

	public int BudgetLimit { get; set; }

	public List<string> Skipped { get; set; } = new List<string>();
}
