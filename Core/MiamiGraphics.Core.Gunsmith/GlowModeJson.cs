using System.Text.Json;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Gunsmith;

public sealed class GlowModeJson : JsonStringEnumConverter<GlowMode>
{
	public GlowModeJson()
		: base(JsonNamingPolicy.CamelCase, true)
	{
	}
}
