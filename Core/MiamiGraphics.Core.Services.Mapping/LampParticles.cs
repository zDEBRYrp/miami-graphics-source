using System;
using System.Text.Json.Serialization;
using MiamiGraphics.Core.Services.Fx;

namespace MiamiGraphics.Core.Services.Mapping;

public sealed class LampParticles
{
	[JsonPropertyName("sprite")]
	public string Sprite { get; set; } = "snow";

	[JsonPropertyName("motion")]
	public string? Motion { get; set; }

	[JsonPropertyName("colour")]
	public string? Colour { get; set; }

	[JsonPropertyName("count")]
	public double Count { get; set; } = 1.0;

	[JsonPropertyName("size")]
	public double Size { get; set; } = 1.0;

	[JsonPropertyName("image")]
	public string? Image { get; set; }

	public FxLampFxPart? ToPart(Func<string, byte[]?> image, Func<byte[], string> putImage)
	{
		string image2 = null;
		if (string.Equals(Sprite, "image", StringComparison.OrdinalIgnoreCase))
		{
			byte[] array = (string.IsNullOrWhiteSpace(Image) ? null : image(Image));
			if (array == null)
			{
				return null;
			}
			image2 = putImage(array);
		}
		return FxLampFxPart.Normalize(new FxLampFxPart
		{
			Sprite = Sprite,
			Motion = Motion,
			Colour = Colour,
			Count = Count,
			Size = Size,
			Image = image2
		});
	}
}
