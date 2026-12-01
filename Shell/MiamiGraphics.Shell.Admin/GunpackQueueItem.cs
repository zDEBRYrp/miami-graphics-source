using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Shell.Admin;

public sealed class GunpackQueueItem
{
	public string TempId { get; set; } = string.Empty;

	public GunpackItem Metadata { get; set; } = new GunpackItem();

	public string SourceDlcRpfPath { get; set; } = string.Empty;

	public string TempWorkDir { get; set; } = string.Empty;

	public bool UploadToR2 { get; set; } = true;

	public string Status { get; set; } = "pending";

	public int? Percent { get; set; }

	public string? CurrentPhase { get; set; }

	public string? ErrorMessage { get; set; }

	public DateTime AddedAt { get; set; }

	public List<string>? Warnings { get; set; }

	public VariantUploadContext? Variant { get; set; }

	[JsonIgnore]
	public string ServiceRoleKey { get; set; } = string.Empty;
}
