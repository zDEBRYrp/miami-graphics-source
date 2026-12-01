using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Billboards;

public sealed record BbBoard(string Id, string Label, string District, string Zone, double[] Position, double Facing, double[] Size, string Model, bool Glow, IReadOnlyList<BbGlowShader> GlowShaders, IReadOnlyList<BbEntry> Faces, IReadOnlyList<BbEntry> Far, BbScene? Scene)
{
	public IReadOnlyList<BbQuad> Quads { get; init; } = Array.Empty<BbQuad>();

	public bool Rewrap { get; init; }

	public bool RewrapFront { get; init; }

	public string Kind { get; init; } = "board";
}
