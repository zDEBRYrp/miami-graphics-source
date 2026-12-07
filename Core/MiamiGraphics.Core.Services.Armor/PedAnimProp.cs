using System.Collections.Generic;
using CodeWalker.GameFiles;
using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class PedAnimProp
{
	public string Name { get; set; } = "";

	public DrawableBase Drawable { get; set; }

	public List<Texture> Textures { get; } = new List<Texture>();

	public int Bone { get; set; }

	public Vector3 Position { get; set; }

	public Quaternion Rotation { get; set; } = Quaternion.Identity;

	public PedAnimClip? Anim { get; set; }
}
