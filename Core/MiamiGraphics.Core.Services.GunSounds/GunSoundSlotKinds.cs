namespace MiamiGraphics.Core.Services.GunSounds;

public static class GunSoundSlotKinds
{
	public const string Fire = "fire";

	public const string Suppressed = "suppressed";

	public const string Tail = "tail";

	public const string Other = "other";

	public static string OfField(string field)
	{
		if (field != null)
		{
			int length = field.Length;
			if (length <= 11)
			{
				if (length != 9)
				{
					if (length == 11 && field == "ReportSound")
					{
						goto IL_00e3;
					}
				}
				else
				{
					char c = field[0];
					if (c != 'A')
					{
						if (c != 'E')
						{
							if (c == 'F' && field == "FireSound")
							{
								goto IL_00d3;
							}
						}
						else if (field == "EchoSound")
						{
							goto IL_00e3;
						}
					}
					else if (field == "AutoSound")
					{
						goto IL_00d3;
					}
				}
			}
			else if (length != 17)
			{
				if (length == 19)
				{
					char c = field[10];
					if (c != 'E')
					{
						if (c == 'F' && field == "SuppressedFireSound")
						{
							return "suppressed";
						}
					}
					else if (field == "SuppressedEchoSound")
					{
						goto IL_00e3;
					}
				}
			}
			else if (field == "InteriorShotSound")
			{
				goto IL_00e3;
			}
		}
		return "other";
		IL_00e3:
		return "tail";
		IL_00d3:
		return "fire";
	}
}
