using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxHitGroup
{
	public const string Gun = "gun";

	public const string Shotgun = "shotgun";

	public const string Sniper = "sniper";

	public const string Heavy = "heavy";

	public static readonly IReadOnlyList<string> All = new string[4] { "gun", "shotgun", "sniper", "heavy" };

	public static string? Of(int column)
	{
		switch (column)
		{
		case 5:
		case 6:
		case 7:
		case 9:
		case 11:
			return "gun";
		case 10:
			return "shotgun";
		case 12:
			return "sniper";
		case 20:
		case 21:
			return "heavy";
		default:
			return null;
		}
	}
}
