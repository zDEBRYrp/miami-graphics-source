using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxPlan
{
	public bool Ok { get; set; } = true;

	public string? Error { get; set; }

	public bool Nothing { get; set; }

	public List<string> Blocked { get; set; } = new List<string>();

	public List<FxPlanGun> Guns { get; set; } = new List<FxPlanGun>();

	public List<string> Restored { get; set; } = new List<string>();

	public List<string> Kept { get; set; } = new List<string>();

	public List<FxPlanFile> Files { get; set; } = new List<FxPlanFile>();

	public FxPlanKill? Kill { get; set; }

	public FxPlanBlood? Blood { get; set; }

	public FxPlanHits? Hits { get; set; }

	public FxPlanKillSign? KillSign { get; set; }

	public FxPlanFire? Fire { get; set; }

	public FxPlanMuzzle? Muzzle { get; set; }

	public FxPlanClones? Clones { get; set; }

	public List<FxPlanWarning> Warnings { get; set; } = new List<FxPlanWarning>();

	public string DocHash { get; set; } = "";
}
