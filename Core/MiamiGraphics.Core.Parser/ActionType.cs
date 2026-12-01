using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Parser;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ActionType
{
	Import,
	Replace,
	Delete
}
