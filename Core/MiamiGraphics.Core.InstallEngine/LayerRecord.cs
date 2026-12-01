using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.InstallEngine;

public sealed class LayerRecord
{
	public string ModId { get; set; } = "";

	public string? Name { get; set; }

	public List<string> Slots { get; set; } = new List<string>();

	public DateTime InstalledAt { get; set; }

	public Dictionary<string, string>? Extra { get; set; }

	public LayerRecord Clone()
	{
		return new LayerRecord
		{
			ModId = ModId,
			Name = Name,
			Slots = new List<string>(Slots),
			InstalledAt = InstalledAt,
			Extra = ((Extra == null) ? null : new Dictionary<string, string>(Extra, StringComparer.Ordinal))
		};
	}
}
