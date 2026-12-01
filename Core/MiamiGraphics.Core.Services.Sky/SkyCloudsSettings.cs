using System;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Sky;

public sealed class SkyCloudsSettings
{
	[JsonPropertyName("hat")]
	public string? Hat { get; set; }

	[JsonPropertyName("hatNone")]
	public bool HatNone { get; set; }

	[JsonPropertyName("hatTint")]
	public string? HatTint { get; set; }

	[JsonPropertyName("density")]
	public double Density { get; set; } = 1.0;

	[JsonPropertyName("domeTint")]
	public string? DomeTint { get; set; }

	[JsonIgnore]
	public bool IsNeutral
	{
		get
		{
			if (Hat == null && !HatNone && HatTint == null && Math.Abs(Density - 1.0) < 1E-06)
			{
				return DomeTint == null;
			}
			return false;
		}
	}

	[JsonIgnore]
	public bool TouchesHats
	{
		get
		{
			if (Hat == null && !HatNone)
			{
				return HatTint != null;
			}
			return true;
		}
	}
}
