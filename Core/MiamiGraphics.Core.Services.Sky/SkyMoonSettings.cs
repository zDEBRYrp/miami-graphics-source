using System;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Sky;

public sealed class SkyMoonSettings
{
	[JsonPropertyName("size")]
	public double Size { get; set; } = 1.0;

	[JsonPropertyName("tint")]
	public string? Tint { get; set; }

	[JsonPropertyName("brightness")]
	public double Brightness { get; set; } = 1.0;

	[JsonPropertyName("phase")]
	public double? Phase { get; set; }

	[JsonIgnore]
	public bool IsNeutral
	{
		get
		{
			if (Math.Abs(Size - 1.0) < 1E-06 && Tint == null && Math.Abs(Brightness - 1.0) < 1E-06)
			{
				return !Phase.HasValue;
			}
			return false;
		}
	}
}
