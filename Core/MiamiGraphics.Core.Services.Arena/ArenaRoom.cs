using System.Numerics;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaRoom
{
	public string Name { get; set; } = "";

	public Vector3 Min { get; set; }

	public Vector3 Max { get; set; }

	public uint Flags { get; set; }

	public int ExteriorDepth { get; set; }
}
