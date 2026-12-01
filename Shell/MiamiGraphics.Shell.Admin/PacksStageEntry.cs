using System;
using System.Collections.Generic;

namespace MiamiGraphics.Shell.Admin;

public sealed class PacksStageEntry
{
	public int Slot { get; set; }

	public Guid VersionId { get; set; }

	public string Label { get; set; } = string.Empty;

	public string[]? Packs { get; set; }

	public List<string> ThumbTodo { get; set; } = new List<string>();

	public string? Notes { get; set; }

	public string? Error { get; set; }
}
