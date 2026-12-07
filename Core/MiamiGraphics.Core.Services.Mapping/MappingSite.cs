using System;
using System.Numerics;

namespace MiamiGraphics.Core.Services.Mapping;

public sealed class MappingSite
{
	public string Id { get; set; } = "";

	public Vector3 Center { get; set; }

	public float Radius { get; set; }

	public float OverlayRadius { get; set; }

	public float EditRadius { get; set; }

	public Vector3 Eye { get; set; }

	public Vector3 Look { get; set; }

	public string[] Prefixes { get; set; } = Array.Empty<string>();
}
