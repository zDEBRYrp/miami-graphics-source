using System;

namespace MiamiGraphics.Shell.Admin;

public sealed class SkyStageEntry
{
	public int Slot { get; set; }

	public Guid VersionId { get; set; }

	public string Label { get; set; } = string.Empty;

	public string? Pack { get; set; }

	public bool HasThumb { get; set; }

	public string? Notes { get; set; }

	public string? Error { get; set; }
}
