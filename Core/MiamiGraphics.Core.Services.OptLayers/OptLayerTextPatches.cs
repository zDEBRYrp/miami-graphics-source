using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.OptLayers;

public static class OptLayerTextPatches
{
	public sealed record Result(byte[] Bytes, int Changed, int Kept);

	public const string NoFx = "-";

	private static readonly Regex Token = new Regex("\\S+", RegexOptions.CultureInvariant);

	public static readonly Regex AmbientTags = new Regex("^AMB_(BUTTERFLYS|COCKROACHES|FLY_SWARM|FLY_ZAPPED|INSECT_[A-Z0-9_]+|MOTHS?[A-Z0-9_]*|TROPICAL_FISH_[A-Z0-9_]+|WIND_[A-Z0-9_]+|FALLING_[A-Z0-9_]+|DUST_MOTES|DUST_DEVIL_[A-Z0-9_]+|RIVER_FLOATING_DEBRIS|SMOKE_[A-Z0-9_]+|STEAM_[A-Z0-9_]+|VENT_HAZE_[A-Z0-9_]+|MACHINE_EXHAUST_[A-Z0-9_]+|GENERATOR_SMOKE|CIG_SMOKE_LINGER|COLD_AIR_[A-Z0-9_]+|DRY_ICE_[A-Z0-9_]+|RIVER_MIST_GEN|SNOW_MIST_[A-Z0-9_]+|CLUCK_BATH_STEAM|WATER_DRIPS?_[A-Z0-9_]+|SEWER_DRIPS?_[A-Z0-9_]+|TAP_DRIP|WATER_ROOF_[A-Z0-9_]+|DRAIN_WATER|SPRINKLER_(CITY_[A-Z0-9_]+|CROP|GOLF)|BUBBLE_STREAM|TNL_BUBBLES_[A-Z0-9_]+|JACUZZI)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public const int EntityFxNameCol = 2;

	public const int WeaponFxSysCol = 20;

	public const int MaterialFxCol = 6;

	private static readonly Regex Blood = new Regex("blood", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public static readonly int[] WheelThresholdCols = new int[8] { 11, 12, 16, 17, 22, 23, 24, 25 };

	public static readonly int[] WheelFxCols = new int[10] { 13, 14, 15, 18, 19, 20, 21, 26, 27, 28 };

	private static readonly Regex WheelRow = new Regex("^[A-Z][A-Z0-9_]*$", RegexOptions.CultureInvariant);

	public static readonly Regex LitterModels = new Regex("^(ng_proc_(?!leaves)\\w+|prop_rub_\\w+|prop_cs_rub\\w*|prop_paper\\w*|prop_cig_\\w+|prop_litter\\w*|\\w*_trash\\w*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex ProcItem = new Regex("[ \\t]*<Item>\\s*<Tag>[^<]*</Tag>.*?</Item>[ \\t]*(\\r\\n|\\n)?", RegexOptions.Singleline | RegexOptions.CultureInvariant);

	private static readonly Regex ModelName = new Regex("<ModelName>\\s*([^<\\s]+)\\s*</ModelName>", RegexOptions.CultureInvariant);

	internal static string ReplaceTokens(string line, IReadOnlyDictionary<int, string> values)
	{
		if (values.Count == 0)
		{
			return line;
		}
		StringBuilder stringBuilder = new StringBuilder(line.Length + 16);
		int num = 0;
		int num2 = 0;
		foreach (Match item in Token.Matches(line))
		{
			stringBuilder.Append(line, num, item.Index - num);
			stringBuilder.Append(values.TryGetValue(num2, out string value) ? value : item.Value);
			num = item.Index + item.Length;
			num2++;
		}
		stringBuilder.Append(line, num, line.Length - num);
		return stringBuilder.ToString();
	}

	internal static string[] TokensOf(string line)
	{
		return (from m in Token.Matches(line)
			select m.Value).ToArray();
	}

	private static Result PatchSections(byte[] bytes, Func<string, bool> isSection, Func<string[], IReadOnlyDictionary<int, string>?> edit, string what, Func<string[], bool>? isKept = null)
	{
		string[] array = Regex.Split(Encoding.Latin1.GetString(bytes), "(\\r\\n|\\n)");
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		string text = null;
		for (int i = 0; i < array.Length; i += 2)
		{
			string line = array[i];
			string[] tok = TokensOf(line);
			if (tok.Length == 0 || tok[0].StartsWith('#'))
			{
				continue;
			}
			if (text == null)
			{
				if (tok[0].EndsWith("_START", StringComparison.Ordinal))
				{
					string text2 = tok[0];
					if (isSection(text2.Substring(0, text2.Length - 6)))
					{
						text2 = tok[0];
						text = text2.Substring(0, text2.Length - 6);
					}
				}
				continue;
			}
			if (tok[0] == text + "_END")
			{
				text = null;
				continue;
			}
			if (isKept != null && isKept(tok))
			{
				num2++;
				num3++;
				continue;
			}
			IReadOnlyDictionary<int, string> readOnlyDictionary = edit(tok);
			if (readOnlyDictionary != null)
			{
				num3++;
				if (!readOnlyDictionary.All((KeyValuePair<int, string> p) => p.Key < tok.Length && tok[p.Key] == p.Value))
				{
					array[i] = ReplaceTokens(line, readOnlyDictionary);
					num++;
				}
			}
		}
		if (num3 == 0)
		{
			throw new OptLayerException(OptLayerError.NothingMatched, what);
		}
		return new Result(Encoding.Latin1.GetBytes(string.Concat(array)), num, num2);
	}

	public static Result AmbientEntityFx(byte[] entityFx)
	{
		return PatchSections(entityFx, (string s) => s == "ENTITYFX_AMBIENT_PTFX", (string[] tok) => (tok.Length <= 2 || !AmbientTags.IsMatch(tok[0])) ? null : new Dictionary<int, string> { [2] = "-" }, "entityfx.dat");
	}

	public static Result BulletImpacts(byte[] weaponFx)
	{
		return PatchSections(weaponFx, (string s) => s == "WEAPONFX_INFO", (string[] tok) => (tok.Length < 24 || !int.TryParse(tok[0], out var result) || ((result < 1 || result > 499) && result != 999)) ? null : new Dictionary<int, string> { [20] = "-" }, "weaponfx.dat");
	}

	public static Result CollisionParticles(byte[] materialFx)
	{
		return PatchSections(materialFx, (string s) => (s == "MTLFX_BANG_INFO" || s == "MTLFX_SCRAPE_INFO") ? true : false, (string[] tok) => (tok.Length < 17) ? null : new Dictionary<int, string> { [6] = "-" }, "materialfx.dat", (string[] tok) => tok.Length >= 17 && Blood.IsMatch(tok[6]));
	}

	public static Result WheelSmoke(byte[] wheelFx)
	{
		Dictionary<int, string> values = new Dictionary<int, string>();
		int[] wheelThresholdCols = WheelThresholdCols;
		foreach (int key in wheelThresholdCols)
		{
			values[key] = "-1.0";
		}
		wheelThresholdCols = WheelFxCols;
		foreach (int key2 in wheelThresholdCols)
		{
			values[key2] = "-";
		}
		return PatchSections(wheelFx, (string s) => s.StartsWith("VEHFX_INFO", StringComparison.Ordinal), (string[] tok) => (tok.Length < 29 || !WheelRow.IsMatch(tok[0])) ? null : values, "wheelfx.dat");
	}

	public static Result ProceduralLitter(byte[] proceduralMeta)
	{
		string text = Encoding.Latin1.GetString(proceduralMeta);
		int num = text.IndexOf("<procObjInfos>", StringComparison.Ordinal);
		int num2 = text.IndexOf("</procObjInfos>", StringComparison.Ordinal);
		if (num < 0 || num2 < num)
		{
			throw new OptLayerException(OptLayerError.NothingMatched, "procedural.meta");
		}
		string input = text.Substring(num, num2 - num);
		int removed = 0;
		int kept = 0;
		string text2 = ProcItem.Replace(input, (Match m) =>
		{
			Match match = ModelName.Match(m.Value);
			if (!match.Success)
			{
				return m.Value;
			}
			if (LitterModels.IsMatch(match.Groups[1].Value))
			{
				removed++;
				return "";
			}
			kept++;
			return m.Value;
		});
		if (removed == 0 && kept == 0)
		{
			throw new OptLayerException(OptLayerError.NothingMatched, "procedural.meta");
		}
		if (removed == 0)
		{
			return new Result(proceduralMeta, 0, kept);
		}
		Encoding latin = Encoding.Latin1;
		string text3 = text.Substring(0, num);
		string text4 = text;
		int num3 = num2;
		return new Result(latin.GetBytes(text3 + text2 + text4.Substring(num3, text4.Length - num3)), removed, kept);
	}
}
