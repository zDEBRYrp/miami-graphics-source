using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Animations;

public sealed class AnimProp
{
	[JsonPropertyName("m")]
	public string Model { get; set; } = "";

	[JsonPropertyName("b")]
	public int Bone { get; set; }

	[JsonPropertyName("o")]
	public float[]? Offset { get; set; }

	[JsonPropertyName("a")]
	public string? AnimKey { get; set; }

	[JsonPropertyName("as")]
	public string? AnimSrc { get; set; }

	[JsonIgnore]
	public AnimItem? Anim
	{
		get
		{
			string[] array = AnimKey?.Split('^');
			if (array != null && array.Length == 2)
			{
				string dict = array[0];
				string clip = array[1];
				if (!string.IsNullOrEmpty(AnimSrc))
				{
					return new AnimItem
					{
						Key = AnimKey,
						Dict = dict,
						Clip = clip,
						Src = AnimSrc
					};
				}
			}
			return null;
		}
	}
}
