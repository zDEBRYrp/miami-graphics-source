using System.Collections.Generic;
using MiamiGraphics.Core.Services.Armor;

namespace MiamiGraphics.Core.Services.Overlays;

public static class OverlayBody
{
	public sealed record Part(string Kind, string Folder, string Ydd, string Ytd, PedNormalMode Normals = PedNormalMode.Auto);

	private static readonly Part[] Male = new Part[4]
	{
		new Part("head", "mp_m_freemode_01", "head_000_r.ydd", "head_diff_000_a_whi.ytd", PedNormalMode.Keep),
		new Part("uppr", "mp_m_freemode_01", "uppr_015_r.ydd", "uppr_diff_015_a_whi.ytd"),
		new Part("lowr", "mp_m_freemode_01_mp_m_valentines_02", "lowr_001_r.ydd", "lowr_diff_001_a_whi.ytd"),
		new Part("feet", "mp_m_freemode_01_male_apt01", "feet_001_r.ydd", "feet_diff_001_a_whi.ytd")
	};

	private static readonly Part[] Female = new Part[4]
	{
		new Part("head", "mp_f_freemode_01", "head_021_r.ydd", "head_diff_021_a_whi.ytd", PedNormalMode.Keep),
		new Part("uppr", "mp_f_freemode_01", "uppr_015_r.ydd", "uppr_diff_015_a_whi.ytd"),
		new Part("lowr", "mp_f_freemode_01", "lowr_015_r.ydd", "lowr_diff_015_a_whi.ytd"),
		new Part("feet", "mp_f_freemode_01_female_apt01", "feet_001_r.ydd", "feet_diff_001_a_whi.ytd")
	};

	public static IReadOnlyList<Part> Of(char gender)
	{
		if (ArmorWorksPaths.CheckGender(gender) != 'm')
		{
			return Female;
		}
		return Male;
	}
}
