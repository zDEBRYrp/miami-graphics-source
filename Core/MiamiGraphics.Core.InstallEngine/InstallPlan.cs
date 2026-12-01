using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.InstallEngine;

public sealed record InstallPlan(string ModId, IReadOnlyList<string> Slots, IReadOnlyList<LayerConflict> Conflicts, bool Reinstall)
{
	public IReadOnlyList<string> ReplacedWhole => (from c in Conflicts
		where c.ReplacedWhole
		select c.ModId).ToList();

	public IReadOnlyList<string> StaysUnder => (from c in Conflicts
		where !c.ReplacedWhole
		select c.ModId).ToList();

	public bool Layered => Conflicts.Any((LayerConflict c) => !c.ReplacedWhole);
}
