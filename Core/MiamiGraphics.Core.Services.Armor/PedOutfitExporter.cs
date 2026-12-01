using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using CodeWalker.GameFiles;
using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

public static class PedOutfitExporter
{
	public const int Version = 3;

	private static readonly PedOutfitItem[] Male = new PedOutfitItem[6]
	{
		new PedOutfitItem("jbib", "mp_m_freemode_01_mp_m_clothes_pack2", "jbib_032_u.ydd", "jbib_diff_032_a_uni.ytd", "М№2542 «Черный легкий свитер с принтом»", 2542, "a"),
		new PedOutfitItem("uppr", "mp_m_freemode_01", "uppr_004_r.ydd", "uppr_diff_004_a_whi.ytd", "торс №4 под свитер"),
		new PedOutfitItem("lowr", "mp_m_freemode_01_mp_m_clothes_pack1", "lowr_041_u.ydd", "lowr_diff_041_b_uni.ytd", "М№2296 «Темно-серые джинсы клеш»", 2296, "b"),
		new PedOutfitItem("feet", "mp_m_freemode_01_male_apt01", "feet_001_r.ydd", "feet_diff_001_a_whi.ytd", "обувь №34 «Без обуви»", 34, "a"),
		new PedOutfitItem("hand", "mp_m_freemode_01_mp_m_clothes_pack0", "hand_120_u.ydd", "hand_diff_120_b_uni.ytd", "М№2120 «Черная сумка MQUEEN через плечо»", 2120, "b"),
		new PedOutfitItem("p_eyes", "mp_m_freemode_01_p", "p_eyes_013.ydd", "p_eyes_diff_013_j.ytd", "очки №13 «Черные хипстеры»", 13, "j")
	};

	private static readonly PedOutfitItem[] Female = new PedOutfitItem[8]
	{
		new PedOutfitItem("jbib", "mp_f_freemode_01_mp_f_clothes_pack0", "jbib_044_u.ydd", "jbib_diff_044_e_uni.ytd", "Ж№2044 «Серое короткое худи SWAG»", 2044, "e"),
		new PedOutfitItem("uppr", "mp_f_freemode_01_mp_f_clothes_pack2", "uppr_172_r.ydd", "uppr_diff_172_b_whi.ytd", "Ж№2677 «Черные закрытые перчатки с белыми вставками» (торс №2682 под худи)", 2677, "b"),
		new PedOutfitItem("lowr", "mp_f_freemode_01_mp_f_clothes_pack1", "lowr_209_u.ydd", "lowr_diff_209_g_uni.ytd", "Ж№2464 «Белые клеш брюки со шнуровкой и принтом змеи»", 2464, "g"),
		new PedOutfitItem("feet", "mp_f_freemode_01_mp_f_clothes_pack0", "feet_002_u.ydd", "feet_diff_002_a_uni.ytd", "Ж№2002 «Черные кеды Waves Old School»", 2002, "a"),
		new PedOutfitItem("teef", "mp_f_freemode_01_mp_f_clothes_pack0", "teef_139_u.ydd", "teef_diff_139_a_uni.ytd", "Ж№2139 «Голубая двойная кобура с переливающимися элементами»", 2139, "a"),
		new PedOutfitItem("hand", "mp_f_freemode_01_mp_f_clothes_pack0", "hand_102_u.ydd", "hand_diff_102_b_uni.ytd", "Ж№2102 «Черная сумка Pravda»", 2102, "b"),
		new PedOutfitItem("p_head", "mp_f_freemode_01_p_mp_f_clothes_pack0", "p_head_173.ydd", "p_head_diff_173_d.ytd", "Ж№2173 «Белая шапка с потертым принтом»", 2173, "d"),
		new PedOutfitItem("hair", "mp_f_freemode_01_mp_f_clothes_pack0", "hair_053_u.ydd", "hair_diff_053_a_uni.ytd", "Ж№2053 «Длинные белые волосы с хвостом»", 2053, "a")
	};

	private static readonly PedOutfitItem[] MaleUnderwear = new PedOutfitItem[3]
	{
		new PedOutfitItem("uppr", "mp_m_freemode_01", "uppr_015_r.ydd", "uppr_diff_015_a_whi.ytd", "торс №15 без верха"),
		new PedOutfitItem("lowr", "mp_m_freemode_01_mp_m_valentines_02", "lowr_001_r.ydd", "lowr_diff_001_a_whi.ytd", "низ №61 «Белые боксеры»", 61, "a"),
		Male.First((PedOutfitItem x) => x.Kind == "feet")
	};

	private static readonly PedOutfitItem[] FemaleUnderwear = new PedOutfitItem[5]
	{
		new PedOutfitItem("uppr", "mp_f_freemode_01", "uppr_015_r.ydd", "uppr_diff_015_a_whi.ytd", "торс №15"),
		new PedOutfitItem("jbib", "mp_f_freemode_01", "jbib_015_u.ydd", "jbib_diff_015_a_uni.ytd", "верх №15 «Черное бикини»", 15, "a", FitUnderVests: false),
		new PedOutfitItem("lowr", "mp_f_freemode_01", "lowr_015_r.ydd", "lowr_diff_015_a_whi.ytd", "низ №15 «Черное бикини»", 15, "a"),
		new PedOutfitItem("feet", "mp_f_freemode_01_female_apt01", "feet_001_r.ydd", "feet_diff_001_a_whi.ytd", "обувь №35 «Без обуви»", 35, "a"),
		Female.First((PedOutfitItem x) => x.Kind == "hair")
	};

	private static readonly object Gate = new object();

	public static IReadOnlyList<PedOutfitItem> Default(char gender)
	{
		if (ArmorWorksPaths.CheckGender(gender) != 'm')
		{
			return Female;
		}
		return Male;
	}

	public static IReadOnlyList<PedOutfitItem> Underwear(char gender)
	{
		if (ArmorWorksPaths.CheckGender(gender) != 'm')
		{
			return FemaleUnderwear;
		}
		return MaleUnderwear;
	}

	public static IReadOnlyList<string> UnderwearWithout(char gender)
	{
		if (ArmorWorksPaths.CheckGender(gender) != 'm')
		{
			return Array.Empty<string>();
		}
		return new string[1] { "jbib" };
	}

	public static IReadOnlyList<PedBodyPart> Dress(IReadOnlyList<PedBodyPart> body, IEnumerable<PedBodyPart> outfit, IEnumerable<string>? without = null)
	{
		HashSet<string> off = new HashSet<string>(without ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
		List<PedBodyPart> list = body.Where((PedBodyPart pedBodyPart) => !off.Contains(pedBodyPart.Kind)).ToList();
		foreach (PedBodyPart p in outfit)
		{
			int num = list.FindIndex((PedBodyPart x) => string.Equals(x.Kind, p.Kind, StringComparison.OrdinalIgnoreCase));
			if (num >= 0)
			{
				list[num] = p;
			}
			else
			{
				list.Add(p);
			}
		}
		return list;
	}

	public static PedBodyPart Export(string gtaRoot, char gender, string kind, string yddPath, string ytdPath, string? worksRoot = null, bool uv2 = false, PedNormalMode normals = PedNormalMode.Auto, bool fitUnderVests = true)
	{
		gender = ArmorWorksPaths.CheckGender(gender);
		string root = worksRoot ?? ArmorWorksPaths.DefaultRoot;
		string text = ArmorWorksPaths.OutfitDir(root, gender);
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(yddPath);
		string text2 = Stamp(gender, kind, yddPath, ytdPath, (uv2 ? "|uv2-skin" : "") + ((normals != PedNormalMode.Auto) ? $"|{normals}" : "") + (fitUnderVests ? "" : "|as-is"));
		string text3 = ArmorWorksPaths.SafeKey(fileNameWithoutExtension) + "_" + text2 + ".glb";
		string text4 = Path.Combine(text, text3);
		lock (Gate)
		{
			if (!File.Exists(text4))
			{
				YddFile yddFile = new YddFile();
				yddFile.Load(File.ReadAllBytes(yddPath));
				YtdFile ytdFile = new YtdFile();
				ytdFile.Load(File.ReadAllBytes(ytdPath));
				Drawable drawable = PedPreviewGlbWriter.PickDrawable(yddFile);
				PedSkeleton pedSkeleton = PedSkeleton.Cached(gtaRoot, gender);
				PedGlbOptions pedGlbOptions = new PedGlbOptions
				{
					MeshName = fileNameWithoutExtension,
					Skeleton = pedSkeleton,
					VariationDiffuse = true,
					DropFur = true,
					Uv2 = uv2,
					Normals = normals
				};
				int moved;
				if (kind.StartsWith("p_", StringComparison.OrdinalIgnoreCase))
				{
					PedGlbOptions pedGlbOptions2 = pedGlbOptions;
					if (kind == "p_lwrist")
					{
						moved = pedSkeleton.Require("RB_L_ForeArmRoll");
					}
					else
					{
						moved = ((!(kind == "p_rwrist")) ? 98 : pedSkeleton.Require("RB_R_ForeArmRoll"));
					}
					pedGlbOptions2.RigidBone = moved;
				}
				if ((kind == "jbib") & fitUnderVests)
				{
					PedVestFit pedVestFit = PedBodyExporter.VestFitFor(gtaRoot, gender);
					if (pedVestFit != null && pedVestFit.Count > 0)
					{
						Dictionary<Vector3, Vector3> plan = pedVestFit.Plan(drawable, out moved);
						pedGlbOptions.Warp = (Vector3 p) => (!plan.TryGetValue(p, out var value)) ? p : value;
					}
				}
				pedGlbOptions.Textures.AddRange(PedPreviewGlbWriter.TexturesOf(ytdFile));
				PedGlbResult pedGlbResult = PedPreviewGlbWriter.Write(drawable, pedGlbOptions);
				if (pedGlbResult.MissingDiffuse > 0)
				{
					throw new InvalidDataException(fileNameWithoutExtension + ": текстура не прочиталась (" + string.Join("; ", pedGlbResult.Notes) + ")");
				}
				Directory.CreateDirectory(text);
				PedBodyExporter.WriteAtomic(text4, pedGlbResult.Glb);
			}
		}
		return new PedBodyPart
		{
			Name = fileNameWithoutExtension,
			File = text3,
			Kind = kind,
			RelPath = ArmorWorksPaths.Rel(root, text4)
		};
	}

	private static string Stamp(char gender, string kind, string ydd, string ytd, string extra = "")
	{
		string s = $"{3}|{2}|{gender}|{kind}|{Describe(ydd)}|{Describe(ytd)}{extra}";
		return Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(s))).Substring(0, 12).ToLowerInvariant();
	}

	private static string Describe(string path)
	{
		string fileName = Path.GetFileName(Path.GetDirectoryName(path) ?? "");
		return $"{fileName}/{Path.GetFileName(path)}:{new FileInfo(path).Length}";
	}
}
