using System;
using System.Collections.Generic;
using CodeWalker.GameFiles;
using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class PedGlbOptions
{
	public List<Texture> Textures { get; } = new List<Texture>();

	public PedNormalMode Normals { get; set; }

	public List<PedOverlay> HeadOverlays { get; } = new List<PedOverlay>();

	public List<PedDropSphere> DropNear { get; } = new List<PedDropSphere>();

	public float DropLongerThan { get; set; }

	public float[]? Tint { get; set; }

	public string MeshName { get; set; } = "ped";

	public Func<Vector3, Vector3>? Warp { get; set; }

	public PedSkeleton? Skeleton { get; set; }

	public bool Skin { get; set; } = true;

	public int? RigidBone { get; set; }

	public bool VariationDiffuse { get; set; }

	public bool DropFur { get; set; }

	public bool Uv2 { get; set; }
}
