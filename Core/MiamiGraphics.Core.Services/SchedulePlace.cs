using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services;

public sealed class SchedulePlace
{
	[JsonPropertyName("id")]
	public string Id { get; set; } = "";

	[JsonPropertyName("name")]
	public string? Name { get; set; }

	[JsonPropertyName("x")]
	public float X { get; set; }

	[JsonPropertyName("y")]
	public float Y { get; set; }

	[JsonPropertyName("z")]
	public float Z { get; set; }

	[JsonPropertyName("rot")]
	public float[] Rot { get; set; } = new float[4] { 0f, 0f, 0f, 1f };

	[JsonPropertyName("scale")]
	public float Scale { get; set; } = 4.7459f;

	[JsonPropertyName("flags")]
	public uint Flags { get; set; } = 32u;
}
