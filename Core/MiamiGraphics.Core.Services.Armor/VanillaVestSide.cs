namespace MiamiGraphics.Core.Services.Armor;

public sealed class VanillaVestSide
{
	public string Pack { get; init; } = "";

	public string Archive => "update/x64/dlcpacks/" + Pack + "/dlc.rpf";

	public string Folder { get; init; } = "";

	public int Drawable { get; init; }

	public string YddName => $"task_{Drawable:000}_u.ydd";
}
