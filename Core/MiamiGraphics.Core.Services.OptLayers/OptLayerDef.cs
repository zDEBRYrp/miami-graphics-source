using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.OptLayers;

public sealed record OptLayerDef(string Id, string Group, OptLayerKind Kind, OptLayerGain Gain, string? EntryPath = null, string? BaseArchive = null, string? BasePath = null, Regex? AllowedNames = null, long MaxFileBytes = 8388608L, int? TextureCap = null, string? Exclusive = null, bool Gameplay = false)
{
	public string ContainerFile => "mgl_" + Id.Replace('-', '_') + ".rpf";
}
