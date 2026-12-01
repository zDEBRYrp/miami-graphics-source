using System;
using System.Collections.Generic;
using System.Numerics;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaPortal
{
	public int RoomFrom { get; set; }

	public int RoomTo { get; set; }

	public uint Flags { get; set; }

	public uint MirrorPriority { get; set; }

	public uint Opacity { get; set; }

	public uint AudioOcclusion { get; set; }

	public Vector3[] Corners { get; set; } = Array.Empty<Vector3>();

	public List<ArenaEntity> Attached { get; set; } = new List<ArenaEntity>();
}
