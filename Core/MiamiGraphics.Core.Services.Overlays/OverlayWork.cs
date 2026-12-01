using System;

namespace MiamiGraphics.Core.Services.Overlays;

public sealed class OverlayWork
{
	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	public string Kind { get; set; } = "";

	public string ItemId { get; set; } = "";

	public string Gender { get; set; } = "";

	public string Txd { get; set; } = "";

	public string Txt { get; set; } = "";

	public string File { get; set; } = "";

	public string? Source { get; set; }

	public string? SourceGender { get; set; }

	public bool Installed { get; set; }

	public DateTime CreatedAt { get; set; }

	public DateTime UpdatedAt { get; set; }

	public int Version { get; set; }
}
