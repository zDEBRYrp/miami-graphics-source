using System.Collections.Generic;
using System.Numerics;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaMlo
{
	public string Name { get; set; } = "";

	public Vector3 Position { get; set; }

	public Quaternion Orientation { get; set; }

	public bool Placed { get; set; }

	public List<ArenaRoom> Rooms { get; } = new List<ArenaRoom>();

	public List<ArenaEntity> Entities { get; } = new List<ArenaEntity>();

	public List<ArenaPortal> Portals { get; } = new List<ArenaPortal>();
}
