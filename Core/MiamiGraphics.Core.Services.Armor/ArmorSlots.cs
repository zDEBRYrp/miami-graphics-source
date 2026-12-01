using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.Armor;

public static class ArmorSlots
{
	public const string Majestic = "majestic";

	public const string Gta5Rp = "gta5rp";

	public const int January2016Letters = 10;

	public const int HeistLetters = 5;

	public const int BlindLetters = 10;

	private const string Jan2016Archive = "update/x64/dlcpacks/mpjanuary2016/dlc.rpf";

	private const string HeistArchive = "update/x64/dlcpacks/mpheist/dlc.rpf";

	public const int Apt01Letters = 3;

	public const int ServiceLetters = 8;

	private const string AptArchive = "update/x64/dlcpacks/mpapartment/dlc.rpf";

	private const string AptFolder = "mp_m_freemode_01_male_apt01";

	public static IReadOnlyList<ArmorSlot> All { get; } = new ArmorSlot[10]
	{
		Jan('m', 11, "М11"),
		Jan('m', 0, "М00"),
		Heist('m', 0, "МХ0"),
		Jan('f', 8, "Ж08"),
		Jan('f', 0, "Ж00"),
		Heist('f', 0, "ЖХ0"),
		Heist('f', 1, "ЖХ1"),
		Blind('m', "mp_m_gta5rp_skins2", "gta5rp_skins2", "Р-М0"),
		Blind('f', "female_freemode_mplts", "mppatchesng", "Р-Ж0"),
		Blind('f', "mp_f_gta5rp_skins2", "gta5rp_skins2", "Р-Ж1")
	};

	public static IReadOnlyList<ArmorSlot> TypeSlots { get; } = new ArmorSlot[3]
	{
		Apt(1, "М15", ArmorType.Heavy),
		Apt(2, "М16", ArmorType.SuperHeavy),
		new ArmorSlot("majestic", 'm', "mp_m_freemode_01_mp_m_clothes_pack0", 8, 8, "clothes_pack0", "М2008", Verified: true, null, null, ArmorType.Service)
	};

	private static ArmorSlot Jan(char g, int drawable, string code)
	{
		return new ArmorSlot("majestic", g, $"{PedSkeleton.PedName(g)}_mp_{g}_january2016", drawable, 10, "mpjanuary2016", code, Verified: true, "update/x64/dlcpacks/mpjanuary2016/dlc.rpf", $"x64/models/cdimages/mpjanuary2016_{((g == 'm') ? "male" : "female")}.rpf/{PedSkeleton.PedName(g)}_mp_{g}_january2016");
	}

	private static ArmorSlot Heist(char g, int drawable, string code)
	{
		return new ArmorSlot("majestic", g, PedSkeleton.PedName(g) + "_" + ((g == 'm') ? "male" : "female") + "_heist", drawable, 5, "mpheist", code, Verified: true, "update/x64/dlcpacks/mpheist/dlc.rpf", $"x64/models/cdimages/mpheist_streamedpeds.rpf/{PedSkeleton.PedName(g)}_{((g == 'm') ? "male" : "female")}_heist");
	}

	private static ArmorSlot Blind(char g, string collection, string sourceDlc, string code)
	{
		return new ArmorSlot("gta5rp", g, PedSkeleton.PedName(g) + "_" + collection, 0, 10, sourceDlc, code, Verified: false, null, null);
	}

	private static ArmorSlot Apt(int drawable, string code, ArmorType type)
	{
		return new ArmorSlot("majestic", 'm', "mp_m_freemode_01_male_apt01", drawable, 3, "mpapartment", code, Verified: true, "update/x64/dlcpacks/mpapartment/dlc.rpf", "x64/models/cdimages/mpapt01.rpf/mp_m_freemode_01_male_apt01", type);
	}

	public static IReadOnlyList<ArmorSlot> For(string server, char gender)
	{
		if (server != "majestic" && server != "gta5rp")
		{
			throw new ArgumentOutOfRangeException("server", server, "сервер: majestic или gta5rp");
		}
		PedSkeleton.PedName(gender);
		return All.Where((ArmorSlot s) => s.Server == server && s.Gender == gender).ToArray();
	}

	public static IReadOnlyList<ArmorSlot> ForType(ArmorType type, char gender = 'm')
	{
		PedSkeleton.PedName(gender);
		if (type == ArmorType.Light)
		{
			return For("majestic", gender);
		}
		if (gender != 'm')
		{
			return Array.Empty<ArmorSlot>();
		}
		return TypeSlots.Where((ArmorSlot s) => s.Type == type).ToArray();
	}

	public static ArmorSlot ByCode(string code)
	{
		return All.Concat(TypeSlots).FirstOrDefault((ArmorSlot s) => s.Code == code) ?? throw new KeyNotFoundException("Нет слота " + code + ".");
	}
}
