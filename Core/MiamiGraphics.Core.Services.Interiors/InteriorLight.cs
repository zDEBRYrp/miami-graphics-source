using System;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Interiors;

public sealed class InteriorLight
{
	[JsonPropertyName("color")]
	public string? Color { get; set; }

	[JsonPropertyName("intensity")]
	public double Intensity { get; set; } = 1.0;

	[JsonPropertyName("range")]
	public double Range { get; set; } = 1.0;

	[JsonPropertyName("off")]
	public bool Off { get; set; }

	[JsonIgnore]
	public bool Touches
	{
		get
		{
			if (!Off && Color == null && !(Math.Abs(Intensity - 1.0) > 0.001))
			{
				return Math.Abs(Range - 1.0) > 0.001;
			}
			return true;
		}
	}
}
