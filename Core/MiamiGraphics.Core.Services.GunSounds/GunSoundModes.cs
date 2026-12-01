namespace MiamiGraphics.Core.Services.GunSounds;

public static class GunSoundModes
{
	public const string Normal = "normal";

	public const string Suppressed = "suppressed";

	public static bool IsValid(string? mode)
	{
		if (!(mode == "normal"))
		{
			return mode == "suppressed";
		}
		return true;
	}
}
