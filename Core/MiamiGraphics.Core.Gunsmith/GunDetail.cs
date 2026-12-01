using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Gunsmith;

public sealed class GunDetail
{
	[JsonPropertyName("pack")]
	public string Pack { get; set; }

	[JsonPropertyName("gun")]
	public string Gun { get; set; }

	[JsonPropertyName("sourceYdr")]
	public string SourceYdr { get; set; }

	[JsonPropertyName("edited")]
	public bool Edited { get; set; }

	[JsonPropertyName("files")]
	public List<string> Files { get; set; } = new List<string>();

	[JsonPropertyName("bones")]
	public int Bones { get; set; }

	[JsonPropertyName("boneNames")]
	public List<string> BoneNames { get; set; } = new List<string>();

	[JsonPropertyName("geoms")]
	public int Geoms { get; set; }

	[JsonPropertyName("verts")]
	public int Verts { get; set; }

	[JsonPropertyName("textures")]
	public List<TexInfo> Textures { get; set; } = new List<TexInfo>();

	[JsonPropertyName("shaders")]
	public List<ShaderInfo> Shaders { get; set; } = new List<ShaderInfo>();

	[JsonPropertyName("glass")]
	public GlassState Glass { get; set; }

	[JsonPropertyName("glow")]
	public GlowState Glow { get; set; }

	[JsonPropertyName("uvSplit")]
	public UvSplitService.Result UvSplit { get; set; }

	[JsonPropertyName("uvSplitNow")]
	public bool UvSplitNow { get; set; }
}
