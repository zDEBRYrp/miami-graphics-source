using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public class ModCustomizations
{
	public MinimapCustomization? Minimap { get; set; }

	public TracerCustomization? Tracers { get; set; }

	public ArenaCustomization? Arena { get; set; }

	public List<CrossInjectDonorRef> CrossInjectDonors { get; set; } = new List<CrossInjectDonorRef>();
}
