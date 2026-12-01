using System;

namespace MiamiGraphics.Core.Services.Animations;

public sealed class AnimWork
{
	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	public string Target { get; set; } = "";

	public string Source { get; set; } = "";

	public bool Installed { get; set; }

	public DateTime CreatedAt { get; set; }

	public DateTime UpdatedAt { get; set; }

	public int Version { get; set; }
}
