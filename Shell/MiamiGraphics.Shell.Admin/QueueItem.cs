using System;
using System.Collections.Generic;

namespace MiamiGraphics.Shell.Admin;

public sealed class QueueItem
{
	public string TempId { get; set; } = string.Empty;

	public ReduxItem Metadata { get; set; } = new ReduxItem();

	public string SourceUpdateRpfPath { get; set; } = string.Empty;

	public string TempWorkDir { get; set; } = string.Empty;

	public bool UploadToR2 { get; set; }

	public string Status { get; set; } = "pending";

	public int? Percent { get; set; }

	public string? CurrentPhase { get; set; }

	public string? ErrorMessage { get; set; }

	public DateTime AddedAt { get; set; }

	public List<VersionSpec>? Versions { get; set; }

	public string? AppendToReduxId { get; set; }

	public List<SkyStageEntry>? Sky { get; set; }

	public PreviewStageResult? Minimap { get; set; }

	public PreviewStageResult? Crosshair { get; set; }

	public List<PacksStageEntry>? Tracers { get; set; }

	public List<PacksStageEntry>? Blood { get; set; }

	public List<PacksStageEntry>? Hits { get; set; }

	public List<PacksStageEntry>? Arena { get; set; }

	public List<PacksStageEntry>? Mapping { get; set; }
}
