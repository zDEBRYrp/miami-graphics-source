using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace MiamiGraphics.Core.Services.Armor;

public static class VanillaVestLocator
{
	private const string MaleJan = "mp_m_freemode_01_mp_m_january2016";

	private const string FemaleJan = "mp_f_freemode_01_mp_f_january2016";

	private const string MaleHeist = "mp_m_freemode_01_male_heist";

	private const string FemaleHeist = "mp_f_freemode_01_female_heist";

	private const string MaleApt = "mp_m_freemode_01_male_apt01";

	private const string FemaleApt = "mp_f_freemode_01_female_apt01";

	private const string Male2023 = "mp_m_freemode_01_mp_m_2023_01";

	private const string Female2023 = "mp_f_freemode_01_mp_f_2023_01";

	public const string ServiceBaseId = "service-2008";

	public const string ServiceBaseFolder = "mp_m_freemode_01_mp_m_clothes_pack0";

	public const string ServiceBaseYdd = "task_008_u.ydd";

	public const string ServiceBaseTitle = "Служебный 2008";

	public static IReadOnlyList<VanillaVest> All { get; } = new VanillaVest[6]
	{
		Vest("street", "Уличный жилет", "mpjanuary2016", "mp_m_freemode_01_mp_m_january2016", 11, "mp_f_freemode_01_mp_f_january2016", 8, majesticSlot: true),
		Vest("light", "Лёгкий жилет", "mpjanuary2016", "mp_m_freemode_01_mp_m_january2016", 0, "mp_f_freemode_01_mp_f_january2016", 0, majesticSlot: true),
		Vest("tactical", "Тактический жилет", "mpheist", "mp_m_freemode_01_male_heist", 0, "mp_f_freemode_01_female_heist", 0, majesticSlot: true),
		Vest("plate", "Плитник", "mpapartment", "mp_m_freemode_01_male_apt01", 1, "mp_f_freemode_01_female_apt01", 1, majesticSlot: false, ArmorType.Heavy),
		Vest("plate-pouches", "Плитник с подсумками", "mpapartment", "mp_m_freemode_01_male_apt01", 2, "mp_f_freemode_01_female_apt01", 2, majesticSlot: false, ArmorType.SuperHeavy),
		Vest("rig", "Разгрузка", "mp2023_01", "mp_m_freemode_01_mp_m_2023_01", 0, "mp_f_freemode_01_mp_f_2023_01", 0)
	};

	public static IReadOnlyList<string> ServiceBaseFiles { get; } = new string[1] { "task_008_u.ydd" }.Concat("abcdefgh".Select((char c) => $"task_diff_008_{c}_uni.ytd")).ToArray();

	private static VanillaVest Vest(string id, string title, string pack, string maleFolder, int male, string femaleFolder, int female, bool majesticSlot = false, ArmorType defaultType = ArmorType.Light)
	{
		return new VanillaVest
		{
			Id = id,
			Title = title,
			MajesticSlot = majesticSlot,
			DefaultType = defaultType,
			Male = new VanillaVestSide
			{
				Pack = pack,
				Folder = maleFolder,
				Drawable = male
			},
			Female = new VanillaVestSide
			{
				Pack = pack,
				Folder = femaleFolder,
				Drawable = female
			}
		};
	}

	public static bool IsServiceBase(string? id)
	{
		return string.Equals(id, "service-2008", StringComparison.OrdinalIgnoreCase);
	}

	public static VanillaVest? Find(string id)
	{
		return All.FirstOrDefault((VanillaVest v) => string.Equals(v.Id, id, StringComparison.OrdinalIgnoreCase));
	}

	public static IReadOnlyList<string> Archives(VanillaVest v)
	{
		return (from s in new VanillaVestSide[2] { v.Male, v.Female }
			where s != null
			select s.Archive).Distinct().ToList();
	}

	public static VanillaVestFiles? Read(string gtaRoot, VanillaVest v, char gender, CancellationToken ct = default(CancellationToken))
	{
		VanillaVestSide vanillaVestSide = v.Side(gender);
		if (vanillaVestSide == null)
		{
			return null;
		}
		return Read(PedGameFiles.Open(gtaRoot, new string[1] { vanillaVestSide.Folder }, new string[1] { vanillaVestSide.Archive }, ct), vanillaVestSide, gender);
	}

	internal static VanillaVestFiles Read(PedGameFiles files, VanillaVestSide side, char gender)
	{
		Regex rx = new Regex($"^task_diff_{side.Drawable:000}_([a-z])_uni\\.ytd$", RegexOptions.IgnoreCase);
		List<(string, string, byte[], string)> list = (from x in (from n in files.Names(side.Folder)
				select (Name: n, M: rx.Match(n)) into x
				where x.M.Success
				select x).OrderBy(((string Name, Match M) x) => x.M.Groups[1].Value, StringComparer.Ordinal)
			select (x.M.Groups[1].Value.ToLowerInvariant(), Name: x.Name, files.Raw(side.Folder, x.Name), Source: files.Find(side.Folder, x.Name).Source)).ToList();
		if (list.Count == 0)
		{
			throw new InvalidOperationException($"В игре нет текстур жилета {side.Folder}/task_diff_{side.Drawable:000}_*_uni.ytd");
		}
		return new VanillaVestFiles
		{
			Gender = gender,
			Side = side,
			Ydd = files.Raw(side.Folder, side.YddName),
			YddSource = files.Find(side.Folder, side.YddName).Source,
			Letters = list
		};
	}
}
