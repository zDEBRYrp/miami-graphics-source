using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class PedBodyResult
{
	public char Gender { get; init; }

	public string Dir { get; init; } = "";

	public IReadOnlyList<PedBodyPart> Parts { get; init; } = Array.Empty<PedBodyPart>();

	public bool CacheHit { get; init; }
}
