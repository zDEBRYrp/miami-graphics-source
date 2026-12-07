using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class PedBodyResult
{
	public char Gender { get; set; }

	public string Dir { get; set; } = "";

	public IReadOnlyList<PedBodyPart> Parts { get; set; } = Array.Empty<PedBodyPart>();

	public bool CacheHit { get; set; }
}
