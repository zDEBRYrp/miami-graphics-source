using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Roads;

[JsonConverter(typeof(JsonStringEnumConverter<RoadFillMode>))]
public enum RoadFillMode
{
	Color,
	Solid,
	Pattern,
	Image,
	Gradient
}
