namespace MiamiGraphics.Core.Services.Armor;

public sealed class VanillaVest
{
	public string Id { get; init; } = "";

	public string Title { get; init; } = "";

	public bool MajesticSlot { get; init; }

	public ArmorType DefaultType { get; init; }

	public VanillaVestSide? Male { get; init; }

	public VanillaVestSide? Female { get; init; }

	public VanillaVestSide? Side(char gender)
	{
		if (ArmorWorksPaths.CheckGender(gender) != 'm')
		{
			return Female;
		}
		return Male;
	}
}
