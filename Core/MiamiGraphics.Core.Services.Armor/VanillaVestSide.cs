namespace MiamiGraphics.Core.Services.Armor;

public sealed class VanillaVestSide
{
	public string Pack { get; set; } = "";

	public string Archive => "update/x64/dlcpacks/" + Pack + "/dlc.rpf";

	public string Folder { get; set; } = "";

	public int Drawable { get; set; }

	public string YddName => $"task_{Drawable:000}_u.ydd";
}
