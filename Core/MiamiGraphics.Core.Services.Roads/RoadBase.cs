using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Roads;

[JsonConverter(typeof(JsonStringEnumConverter<RoadBase>))]
public enum RoadBase
{
	Game,
	Pack
}
