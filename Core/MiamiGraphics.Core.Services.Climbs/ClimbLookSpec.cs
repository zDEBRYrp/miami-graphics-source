using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Climbs;

public sealed class ClimbLookSpec
{
	public Dictionary<string, ClimbSlotLook> Slots { get; set; } = new Dictionary<string, ClimbSlotLook>(StringComparer.OrdinalIgnoreCase);

	public bool FixOverlaps { get; set; } = true;

	public int LodDistance { get; set; }

	public List<int> HiddenPlaces { get; set; } = new List<int>();
}
