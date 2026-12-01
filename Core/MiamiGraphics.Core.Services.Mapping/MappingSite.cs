using System;
using System.Numerics;

namespace MiamiGraphics.Core.Services.Mapping;

public sealed class MappingSite
{
	public string Id { get; init; } = "";

	public Vector3 Center { get; init; }

	public float Radius { get; init; }

	public float OverlayRadius { get; init; }

	public float EditRadius { get; init; }

	public Vector3 Eye { get; init; }

	public Vector3 Look { get; init; }

	public string[] Prefixes { get; init; } = Array.Empty<string>();
}
