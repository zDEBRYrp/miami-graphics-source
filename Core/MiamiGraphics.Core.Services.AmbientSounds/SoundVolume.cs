namespace MiamiGraphics.Core.Services.AmbientSounds;

public readonly record struct SoundVolume(bool Has, short Volume, byte Group0)
{
	public short Effective
	{
		get
		{
			if (!Has)
			{
				return 0;
			}
			return Volume;
		}
	}
}
