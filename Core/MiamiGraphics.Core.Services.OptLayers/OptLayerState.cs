using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.OptLayers;

public sealed class OptLayerState
{
	public List<OptLayerRecord> Layers { get; set; } = new List<OptLayerRecord>();
}
