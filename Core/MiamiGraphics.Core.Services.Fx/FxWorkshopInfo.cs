using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxWorkshopInfo
{
	public bool GtaFound { get; set; }

	public string Edition { get; set; } = "unknown";

	public string? GameBuild { get; set; }

	public bool Lab { get; set; }

	public FxFlags Flags { get; set; } = new FxFlags();

	public List<FxCoreInfo> Cores { get; } = new List<FxCoreInfo>();

	public FxInstalledStatus? Installed { get; set; }

	public int OtherSlots { get; set; }

	public List<string> OtherGuns { get; } = new List<string>();

	public int Orphans { get; set; }

	public string KillStatus { get; set; } = "vanilla";

	public int KillCopies { get; set; }

	public bool KillOurs { get; set; }

	public bool KillEmpty { get; set; }
}
