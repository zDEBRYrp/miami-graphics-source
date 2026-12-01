using System;

namespace MiamiGraphics.Core.Services;

public class InstalledModRecord
{
	public string Id { get; set; } = Guid.NewGuid().ToString("N").Substring(0, 8);

	public string ReduxName { get; set; } = "";

	public DateTime InstalledAt { get; set; }

	public string BasePatchPath { get; set; } = "";

	public long TotalPatchSizeBytes { get; set; }

	public int ActionsCount { get; set; }

	public ModCustomizations Customizations { get; set; } = new ModCustomizations();
}
