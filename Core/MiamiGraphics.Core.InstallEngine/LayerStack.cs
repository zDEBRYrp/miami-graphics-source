using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.InstallEngine;

public sealed class LayerStack
{
	public int SchemaVersion { get; set; } = 1;

	public List<LayerRecord> Layers { get; set; } = new List<LayerRecord>();

	public LayerRecord? Bottom
	{
		get
		{
			if (Layers.Count <= 0)
			{
				return null;
			}
			return Layers[0];
		}
	}

	public LayerStack Clone()
	{
		return new LayerStack
		{
			SchemaVersion = SchemaVersion,
			Layers = Layers.Select((LayerRecord l) => l.Clone()).ToList()
		};
	}

	public LayerRecord? Find(string modId)
	{
		return Layers.FirstOrDefault((LayerRecord l) => string.Equals(l.ModId, modId, StringComparison.OrdinalIgnoreCase));
	}

	public bool Contains(string modId)
	{
		return Find(modId) != null;
	}
}
