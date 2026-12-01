using System;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.PcDiag;

public static class PcDiagCpuRating
{
	public static CpuGtaRating Rate(CpuInfo? cpu)
	{
		if ((object)cpu == null || string.IsNullOrWhiteSpace(cpu.Name))
		{
			return Unknown();
		}
		string name = cpu.Name;
		Match match = Regex.Match(name, "Ryzen\\s+(?<seg>[3579])\\s+(?:PRO\\s+)?(?<model>\\d{4})(?<sfx>X3D|HX3D|XT|X|G|GE|HX|HS|H|U|C)?", RegexOptions.IgnoreCase);
		if (match.Success)
		{
			int num = int.Parse(match.Groups["model"].Value) / 1000;
			string text = match.Groups["sfx"].Value.ToUpperInvariant();
			bool flag = ((text == "X3D" || text == "HX3D") ? true : false);
			bool flag2 = flag;
			switch (text)
			{
			case "H":
			case "HS":
			case "HX":
			case "HX3D":
			case "U":
			case "C":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			bool flag3 = flag;
			if (flag2)
			{
				return new CpuGtaRating((num >= 7) ? CpuTier.S : CpuTier.A, $"Zen X3D ({num}000{LaptopSuffix(flag3)})", IsHybrid: false, IsX3D: true, flag3, Parsed: true);
			}
			CpuTier cpuTier;
			if (num < 9)
			{
				int num2;
				switch (num)
				{
				case 8:
					num2 = 3;
					goto IL_0196;
				case 7:
					num2 = 2;
					goto IL_0196;
				case 5:
				case 6:
					cpuTier = CpuTier.B;
					break;
				case 3:
				case 4:
					cpuTier = CpuTier.C;
					break;
				default:
					{
						cpuTier = CpuTier.D;
						break;
					}
					IL_0196:
					cpuTier = (CpuTier)num2;
					break;
				}
			}
			else
			{
				cpuTier = CpuTier.A;
			}
			CpuTier cpuTier2 = cpuTier;
			if (flag3)
			{
				cpuTier2 = Down(cpuTier2, (!(text == "U")) ? 1 : 2);
			}
			return new CpuGtaRating(cpuTier2, $"Ryzen {num}000{LaptopSuffix(flag3)}", IsHybrid: false, IsX3D: false, flag3, Parsed: true);
		}
		Match match2 = Regex.Match(name, "Core\\s*\\(?TM\\)?\\s*Ultra\\s+(?:X?)(?<seg>[579])\\s+(?<model>\\d{3})(?<sfx>[A-Z]{0,2})", RegexOptions.IgnoreCase);
		if (match2.Success)
		{
			int num3 = int.Parse(match2.Groups["model"].Value);
			string text2 = match2.Groups["sfx"].Value.ToUpperInvariant();
			bool flag4 = text2.Contains('H') || text2.Contains('U') || text2.Contains('V');
			CpuTier cpuTier3 = ((!flag4 && num3 >= 200) ? CpuTier.A : CpuTier.B);
			if (text2.Contains('U'))
			{
				cpuTier3 = Down(cpuTier3, 1);
			}
			return new CpuGtaRating(cpuTier3, $"Core Ultra {num3}{LaptopSuffix(flag4)}", IsHybrid: true, IsX3D: false, flag4, Parsed: true);
		}
		Match match3 = Regex.Match(name, "Core\\s*\\(?TM\\)?\\s+i(?<seg>[3579])-(?<model>\\d{3,5})(?<sfx>G\\d|[A-Z]{0,2})", RegexOptions.IgnoreCase);
		if (match3.Success)
		{
			int num4 = int.Parse(match3.Groups["seg"].Value);
			string value = match3.Groups["model"].Value;
			int num5 = value.Length switch
			{
				5 => int.Parse(value.Substring(0, 2)), 
				4 => (value[0] != '1') ? (value[0] - 48) : int.Parse(value.Substring(0, 2)), 
				_ => 1, 
			};
			string text3 = match3.Groups["sfx"].Value.ToUpperInvariant();
			bool flag5 = text3.Contains('H') || text3.Contains('U') || text3.Contains('P') || text3.StartsWith("G", StringComparison.Ordinal) || text3 == "M" || text3 == "Y";
			bool isHybrid = num5 >= 12;
			CpuTier cpuTier;
			if (num5 < 13)
			{
				switch (num5)
				{
				case 12:
					cpuTier = ((num4 >= 7) ? CpuTier.A : CpuTier.B);
					break;
				case 10:
				case 11:
					cpuTier = ((num4 >= 7) ? CpuTier.B : CpuTier.C);
					break;
				case 8:
				case 9:
					cpuTier = ((num4 >= 7) ? CpuTier.C : CpuTier.D);
					break;
				default:
					cpuTier = CpuTier.D;
					break;
				}
			}
			else
			{
				cpuTier = ((num4 >= 7) ? CpuTier.A : CpuTier.B);
			}
			CpuTier cpuTier4 = cpuTier;
			if (flag5)
			{
				cpuTier4 = Down(cpuTier4, (!text3.Contains('U')) ? 1 : 2);
			}
			return new CpuGtaRating(cpuTier4, Loc.T("pcdiag.cpu.intelGen", ("gen", num5)) + LaptopSuffix(flag5), isHybrid, IsX3D: false, flag5, Parsed: true);
		}
		if (Regex.IsMatch(name, "\\bFX\\s*\\(tm\\)?-?\\d{4}|\\bPhenom\\b|\\bAthlon\\b|\\bPentium\\b|\\bCeleron\\b|\\bCore\\s*\\(?TM\\)?\\s*2\\b|\\bA(?:4|6|8|10|12)-\\d{4}\\b", RegexOptions.IgnoreCase))
		{
			return new CpuGtaRating(CpuTier.D, Loc.T("pcdiag.cpu.legacyFamily"), IsHybrid: false, IsX3D: false, IsLaptop: false, Parsed: true);
		}
		return Unknown();
		static CpuGtaRating Unknown()
		{
			return new CpuGtaRating(CpuTier.Unknown, "", IsHybrid: false, IsX3D: false, IsLaptop: false, Parsed: false);
		}
	}

	private static string LaptopSuffix(bool laptop)
	{
		if (!laptop)
		{
			return "";
		}
		return ", " + Loc.T("pcdiag.cpu.laptop");
	}

	private static CpuTier Down(CpuTier t, int steps)
	{
		for (int i = 0; i < steps; i++)
		{
			t = t switch
			{
				CpuTier.S => CpuTier.A, 
				CpuTier.A => CpuTier.B, 
				CpuTier.B => CpuTier.C, 
				_ => CpuTier.D, 
			};
		}
		return t;
	}
}
