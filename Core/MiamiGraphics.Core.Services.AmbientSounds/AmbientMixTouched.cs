using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.AmbientSounds;

public sealed class AmbientMixTouched
{
	public string Channel { get; set; } = "";

	public bool BaseHas { get; set; }

	public short BaseVolume { get; set; }

	public byte BaseGroup0 { get; set; }

	public short SetVolume { get; set; }

	[JsonIgnore]
	public SoundVolume Base => new SoundVolume(BaseHas, BaseVolume, BaseGroup0);
}
