using System.Text.Json.Nodes;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundInstallMeta
{
	public string? PackId { get; set; }

	public string? PackName { get; set; }

	public JsonNode? Selection { get; set; }
}
