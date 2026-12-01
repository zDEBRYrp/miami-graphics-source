using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.PcDiag;

public static class PcDiagRamTimings
{
	public readonly record struct PartTimings(int Mt, int Cl, int Rcd);

	private const int MtSlack = 132;

	private static readonly RegexOptions Ri = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

	private static readonly Regex GSkill = new Regex("^F([345])-(\\d{4})[A-Z](\\d{1,2}?)(\\d{2})?(?=[A-Z]|$)", Ri);

	private static readonly Regex KingstonFury = new Regex("^(?:KF|HX)([345])(\\d{2})C(\\d{2})", Ri);

	private static readonly Regex KingstonValue = new Regex("^KVR(\\d{2})[A-Z](\\d{2})", Ri);

	private static readonly Regex Crucial = new Regex("^(?:BL[MT]?|CP|CT)\\d*K?\\d+G(\\d{2})C(\\d{2})U", Ri);

	private static readonly Regex CrucialSport = new Regex("^BLS\\d*K?\\d+G4D(\\d{2})", Ri);

	private static readonly Regex AdataDdr4 = new Regex("^A[XD]4U(\\d{4})\\d{1,2}G(\\d{2})", Ri);

	private static readonly Regex AdataDdr5 = new Regex("^A[XD]5U(\\d{4})C(\\d{2})", Ri);

	private static readonly Regex Patriot = new Regex("^PV[A-Z0-9]*?\\d+G(\\d{3})C(\\d{1,2})K", Ri);

	private static readonly Regex Generic = new Regex("(?<!\\d)(\\d{4})[-_ ]?(?:CL|HC|C|Z)(\\d{1,2})", Ri);

	public static int Generation(int smbiosType, int mt)
	{
		return smbiosType switch
		{
			24 => 3, 
			26 => 4, 
			34 => 5, 
			_ => (mt >= 4800) ? 5 : ((mt > 0 && mt < 1600) ? 3 : 4), 
		};
	}

	public static RamTimings Estimate(RamStickInfo s)
	{
		int num = ((s.ConfiguredMt > 0) ? s.ConfiguredMt : s.RatedMt);
		int gen = Generation(s.SmbiosMemoryType, num);
		if (num <= 0)
		{
			return new RamTimings(0, 0, RcdExact: false, RamTimingSource.Unknown, 0, 0);
		}
		PartTimings? partTimings = ParsePartNumber(s.PartNumber, gen);
		if (partTimings.HasValue)
		{
			PartTimings valueOrDefault = partTimings.GetValueOrDefault();
			if (num >= valueOrDefault.Mt - 132)
			{
				int trcd = ((valueOrDefault.Rcd > 0) ? valueOrDefault.Rcd : EstimateRcd(gen, valueOrDefault.Cl, jedec: false));
				return new RamTimings(valueOrDefault.Cl, trcd, valueOrDefault.Rcd > 0, RamTimingSource.PartNumber, valueOrDefault.Mt, valueOrDefault.Cl);
			}
			int num2 = JedecCl(gen, num);
			return new RamTimings(num2, num2, RcdExact: false, RamTimingSource.Jedec, valueOrDefault.Mt, valueOrDefault.Cl);
		}
		if ((s.RatedMt <= 0 || s.ConfiguredMt <= s.RatedMt + 132) && IsJedecSpeed(gen, num))
		{
			int num3 = JedecCl(gen, num);
			return new RamTimings(num3, num3, RcdExact: false, RamTimingSource.Jedec, 0, 0);
		}
		int cl = TypicalCl(gen, num);
		return new RamTimings(cl, EstimateRcd(gen, cl, jedec: false), RcdExact: false, RamTimingSource.Typical, 0, 0);
	}

	public static int EstimateRcd(int gen, int cl, bool jedec)
	{
		if (jedec || cl <= 0)
		{
			return cl;
		}
		if (gen != 5)
		{
			return cl + 2;
		}
		return (int)Math.Round((double)cl * 1.15);
	}

	public static PartTimings? ParsePartNumber(string? partNumber, int gen)
	{
		string text = (partNumber ?? "").Trim().Replace(" ", "");
		if (text.Length < 6)
		{
			return null;
		}
		Match match;
		if ((match = GSkill.Match(text)).Success)
		{
			int mt = int.Parse(match.Groups[2].Value);
			string text2 = match.Groups[3].Value + match.Groups[4].Value;
			int rcd = 0;
			int cl;
			if (text2.Length == 4)
			{
				cl = int.Parse(text2.Substring(0, 2));
				string text3 = text2;
				rcd = int.Parse(text3.Substring(2, text3.Length - 2));
			}
			else
			{
				cl = int.Parse(text2);
			}
			return Plausible(gen, mt, cl, rcd);
		}
		if ((match = KingstonFury.Match(text)).Success)
		{
			return Plausible(gen, CodeToMt(int.Parse(match.Groups[2].Value)), int.Parse(match.Groups[3].Value), 0);
		}
		if ((match = KingstonValue.Match(text)).Success)
		{
			return Plausible(gen, CodeToMt(int.Parse(match.Groups[1].Value)), int.Parse(match.Groups[2].Value), 0);
		}
		if ((match = Crucial.Match(text)).Success)
		{
			return Plausible(gen, CodeToMt(int.Parse(match.Groups[1].Value)), int.Parse(match.Groups[2].Value), 0);
		}
		if ((match = CrucialSport.Match(text)).Success)
		{
			int num = CodeToMt(int.Parse(match.Groups[1].Value));
			return Plausible(gen, num, (num == 3000) ? 15 : 16, 0);
		}
		if ((match = AdataDdr4.Match(text)).Success)
		{
			return Plausible(gen, int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value), 0);
		}
		if ((match = AdataDdr5.Match(text)).Success)
		{
			return Plausible(gen, int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value), 0);
		}
		if ((match = Patriot.Match(text)).Success)
		{
			int mt2 = int.Parse(match.Groups[1].Value) * 10;
			string value = match.Groups[2].Value;
			int cl2;
			if (value.Length == 2)
			{
				cl2 = int.Parse(value);
			}
			else
			{
				cl2 = ((value == "0") ? 20 : (10 + int.Parse(value)));
			}
			return Plausible(gen, mt2, cl2, 0);
		}
		if ((match = Generic.Match(text)).Success)
		{
			return Plausible(gen, int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value), 0);
		}
		return null;
	}

	public static int CodeToMt(int code)
	{
		return code switch
		{
			10 => 1066, 
			13 => 1333, 
			18 => 1866, 
			21 => 2133, 
			26 => 2666, 
			29 => 2933, 
			33 => 3333, 
			34 => 3466, 
			37 => 3733, 
			41 => 4133, 
			42 => 4266, 
			53 => 5333, 
			_ => code * 100, 
		};
	}

	private static PartTimings? Plausible(int gen, int mt, int cl, int rcd)
	{
		var (num, num2, num3, num4) = gen switch
		{
			3 => (800, 3000, 5, 15), 
			5 => (3600, 10000, 26, 60), 
			_ => (1600, 5600, 10, 26), 
		};
		if (mt < num || mt > num2 || cl < num3 || cl > num4)
		{
			return null;
		}
		if (rcd != 0 && (rcd < cl - 4 || rcd > cl + 16))
		{
			rcd = 0;
		}
		return new PartTimings(mt, cl, rcd);
	}

	public static bool IsJedecSpeed(int gen, int mt)
	{
		return (gen switch
		{
			3 => (IEnumerable<int>)new int[6] { 800, 1066, 1333, 1600, 1866, 2133 }, 
			5 => new int[6] { 4000, 4400, 4800, 5200, 5600, 6400 }, 
			_ => new int[7] { 1600, 1866, 2133, 2400, 2666, 2933, 3200 }, 
		}).Any((int g) => Math.Abs(g - mt) <= 34);
	}

	public static int JedecCl(int gen, int mt)
	{
		return Step(gen switch
		{
			3 => new (int, int)[6]
			{
				(800, 6),
				(1066, 7),
				(1333, 9),
				(1600, 11),
				(1866, 13),
				(2133, 14)
			}, 
			5 => new (int, int)[7]
			{
				(4000, 32),
				(4400, 36),
				(4800, 40),
				(5200, 42),
				(5600, 46),
				(6000, 48),
				(6400, 52)
			}, 
			_ => new (int, int)[7]
			{
				(1600, 11),
				(1866, 13),
				(2133, 15),
				(2400, 17),
				(2666, 19),
				(2933, 21),
				(3200, 22)
			}, 
		}, mt);
	}

	public static int TypicalCl(int gen, int mt)
	{
		return Step(gen switch
		{
			3 => new (int, int)[4]
			{
				(1600, 9),
				(1866, 10),
				(2133, 11),
				(2400, 11)
			}, 
			5 => new (int, int)[8]
			{
				(5200, 40),
				(5600, 36),
				(6000, 36),
				(6400, 36),
				(6800, 34),
				(7200, 34),
				(7600, 36),
				(8000, 38)
			}, 
			_ => new (int, int)[7]
			{
				(2666, 16),
				(3000, 16),
				(3200, 16),
				(3600, 18),
				(4000, 19),
				(4400, 19),
				(4800, 20)
			}, 
		}, mt);
	}

	private static int Step((int Mt, int Cl)[] grid, int mt)
	{
		int result = grid[0].Cl;
		for (int i = 0; i < grid.Length; i++)
		{
			var (num, num2) = grid[i];
			if (mt + 34 >= num)
			{
				result = num2;
			}
		}
		return result;
	}
}
