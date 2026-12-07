namespace MiamiGraphics.Core.Services.Armor;

public sealed class VanillaVest
{
	public string Id { get; set; } = "";

	public string Title { get; set; } = "";

	public bool MajesticSlot { get; set; }

	public ArmorType DefaultType { get; set; }

	public VanillaVestSide? Male { get; set; }

	public VanillaVestSide? Female { get; set; }

	public VanillaVestSide? Side(char gender)
	{
		if (ArmorWorksPaths.CheckGender(gender) != 'm')
		{
			return Female;
		}
		return Male;
	}
}
