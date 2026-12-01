using System.Numerics;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaEntity
{
	public uint ArchetypeHash { get; set; }

	public string Archetype { get; set; } = "";

	public string Room { get; set; } = "";

	public string Mlo { get; set; } = "";

	public string? EntitySet { get; set; }

	public Vector3 Position { get; set; }

	public Quaternion Orientation { get; set; }

	public Vector3 Scale { get; set; }

	public uint Tint { get; set; }

	public uint Flags { get; set; }
}
