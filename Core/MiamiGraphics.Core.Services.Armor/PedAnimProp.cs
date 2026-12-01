using System.Collections.Generic;
using CodeWalker.GameFiles;
using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class PedAnimProp
{
	public string Name { get; init; } = "";

	public DrawableBase Drawable { get; init; }

	public List<Texture> Textures { get; } = new List<Texture>();

	public int Bone { get; init; }

	public Vector3 Position { get; init; }

	public Quaternion Rotation { get; init; } = Quaternion.Identity;

	public PedAnimClip? Anim { get; init; }
}
