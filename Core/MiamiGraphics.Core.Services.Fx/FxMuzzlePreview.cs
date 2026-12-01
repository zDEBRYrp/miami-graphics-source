using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using MiamiGraphics.Core.Services.BloodPreview;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxMuzzlePreview
{
	public sealed class Weapon
	{
		public string FlashFx { get; init; } = "";

		public string FlashFxAlt { get; init; } = "";

		public double AltChance { get; init; }

		public string FlashFxFp { get; init; } = "";

		public string SmokeFx { get; init; } = "";

		public string SmokeFxFp { get; init; } = "";

		public string ShellFx { get; init; } = "";

		public string ShellFxFp { get; init; } = "";

		public double Scale { get; init; } = 1.0;

		public bool LightOn { get; init; }

		public double[] LightMin { get; init; } = new double[3];

		public double[] LightMax { get; init; } = new double[3];

		public double[] LightIntensity { get; init; } = new double[2];

		public double[] LightRange { get; init; } = new double[2];

		public double SmokeMin { get; init; }

		public double SmokeInc { get; init; }

		public double SmokeDec { get; init; }

		public bool Ours { get; init; }
	}

	public sealed class Result
	{
		public JsonElement Fx { get; init; }

		public Dictionary<string, string> Tex { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

		public List<string> Flashes { get; init; } = new List<string>();

		public List<string> Smokes { get; init; } = new List<string>();

		public List<string> Shells { get; init; } = new List<string>();

		public Dictionary<string, Weapon> Weapons { get; init; } = new Dictionary<string, Weapon>(StringComparer.Ordinal);
	}

	public static HashSet<string> CommonEffects(IEnumerable<byte[]> cores)
	{
		return FxMuzzlePlanning.CommonEffects(cores);
	}

	public static bool IsSmoke(string n)
	{
		if (!n.StartsWith("muz_smoking", StringComparison.OrdinalIgnoreCase))
		{
			return n.Contains("_smoke", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static (List<string> Flashes, List<string> Smokes, List<string> Shells) Shapes(IEnumerable<string> avail)
	{
		List<string> source = (from n in avail
			where !FxMuzzleDesire.IsMuzzleEntry(n)
			select n.ToLowerInvariant()).Distinct().OrderBy((string n) => n, StringComparer.Ordinal).ToList();
		List<string> item = source.Where((string n) => n.StartsWith("muz_", StringComparison.Ordinal) && !IsSmoke(n) && !n.EndsWith("_fp", StringComparison.Ordinal)).ToList();
		List<string> item2 = source.Where((string n) => n.StartsWith("muz_", StringComparison.Ordinal) && IsSmoke(n)).ToList();
		List<string> item3 = source.Where((string n) => n.StartsWith("eject_", StringComparison.Ordinal) && !n.EndsWith("_fp", StringComparison.Ordinal)).ToList();
		return (Flashes: item, Smokes: item2, Shells: item3);
	}

	public static Dictionary<string, Weapon> Weapons(FxMetaScan scan, IReadOnlyList<FxMuzzleJournalEntry>? journal = null)
	{
		Dictionary<string, Weapon> dictionary = new Dictionary<string, Weapon>(StringComparer.Ordinal);
		foreach (IGrouping<string, FxWeaponMeta> item in scan.Weapons.Values.GroupBy((FxWeaponMeta w) => w.Path, StringComparer.OrdinalIgnoreCase))
		{
			if (!scan.Files.TryGetValue(item.Key, out FxMetaFile f))
			{
				continue;
			}
			HashSet<string> hashSet = item.Select((FxWeaponMeta w) => w.Id).ToHashSet(StringComparer.Ordinal);
			Dictionary<string, Dictionary<string, string>> dictionary2 = FxMuzzleMetas.Tokens(f.Text);
			string text = f.Text;
			if (journal != null)
			{
				text = FxMuzzlePlanning.StripJournal(text, journal.Where((FxMuzzleJournalEntry j) => FxLiveBase.Norm(j.Path) == FxLiveBase.Norm(f.Path)));
			}
			text = FxMuzzlePlanning.Orphans(text, new Dictionary<string, Dictionary<string, string>>(), out var _);
			foreach (FxMuzzleMetas.Entry item2 in FxMuzzleMetas.Parse(text))
			{
				FxMuzzleMetas.Entry e = item2;
				if (hashSet.Contains(e.Weapon))
				{
					bool ours = dictionary2.TryGetValue(e.Weapon, out var value) && value.Any((KeyValuePair<string, string> kv) => kv.Value != e.Token(kv.Key));
					double altChance = AltChance(text, e.Weapon);
					dictionary[e.Weapon] = new Weapon
					{
						FlashFx = T("FlashFx"),
						FlashFxAlt = T("FlashFxAlt"),
						AltChance = altChance,
						FlashFxFp = T("FlashFxFP"),
						SmokeFx = T("MuzzleSmokeFx"),
						SmokeFxFp = T("MuzzleSmokeFxFP"),
						ShellFx = T("ShellFx"),
						ShellFxFp = T("ShellFxFP"),
						Scale = (e.Value("FlashFxScale") ?? 1.0),
						LightOn = (e.Bool("FlashFxLightEnabled") == true),
						LightMin = (e.Vec("FlashFxLightRGBAMin") ?? new double[3]),
						LightMax = (e.Vec("FlashFxLightRGBAMax") ?? new double[3]),
						LightIntensity = (e.Vec("FlashFxLightIntensityMinMax") ?? new double[3]).Take(2).ToArray(),
						LightRange = (e.Vec("FlashFxLightRangeMinMax") ?? new double[3]).Take(2).ToArray(),
						SmokeMin = ValueOf(text, e.Weapon, "MuzzleSmokeFxMinLevel"),
						SmokeInc = e.Value("MuzzleSmokeFxIncPerShot").GetValueOrDefault(),
						SmokeDec = ValueOf(text, e.Weapon, "MuzzleSmokeFxDecPerSec"),
						Ours = ours
					};
				}
				string T(string field)
				{
					return e.Text(field) ?? "";
				}
			}
		}
		return dictionary;
	}

	private static double AltChance(string text, string weapon)
	{
		return ValueOf(text, weapon, "FlashFxAltChance");
	}

	private static double ValueOf(string text, string weapon, string field)
	{
		Regex regex = new Regex("<" + field + "\\s+value\\s*=\\s*\"([^\"]*)\"");
		foreach (var (text2, num, num2) in Ranges(text))
		{
			if (!(text2 != weapon))
			{
				Match match = regex.Match(text, num, num2 - num);
				return match.Success ? FxWeaponMetas.ParseNum(match.Groups[1].Value).GetValueOrDefault() : 0.0;
			}
		}
		return 0.0;
	}

	private static IEnumerable<(string Weapon, int Start, int End)> Ranges(string text)
	{
		MatchCollection items = Regex.Matches(text, "<Item\\s+type\\s*=\\s*\"CWeaponInfo\"\\s*>");
		for (int i = 0; i < items.Count; i++)
		{
			int num = items[i].Index + items[i].Length;
			int num2 = ((i + 1 < items.Count) ? items[i + 1].Index : text.Length);
			Match match = Regex.Match(text.Substring(num, num2 - num), "<Name>\\s*([^<]+?)\\s*</Name>");
			if (match.Success)
			{
				yield return (Weapon: match.Groups[1].Value.Trim().ToUpperInvariant(), Start: num, End: num2);
			}
		}
	}

	public static Result Build(byte[] core, byte[]? clip, FxMetaScan scan, IEnumerable<string> avail, IReadOnlyList<FxMuzzleJournalEntry>? journal = null)
	{
		(List<string> Flashes, List<string> Smokes, List<string> Shells) tuple = Shapes(avail);
		List<string> item = tuple.Flashes;
		List<string> item2 = tuple.Smokes;
		List<string> item3 = tuple.Shells;
		List<string> names = (from n in FxYptXml.EffectNames(core)
			where n.StartsWith("muz_", StringComparison.OrdinalIgnoreCase) || FxMuzzleDesire.IsMuzzleEntry(n)
			select n).OrderBy((string n) => n, StringComparer.Ordinal).ToList();
		SortedDictionary<string, PillowDds.Image> sortedDictionary = new SortedDictionary<string, PillowDds.Image>(StringComparer.Ordinal);
		BloodPackBuilder.Pack pack = new BloodPackBuilder.Pack();
		PyDict v = BloodPackBuilder.ExportFx(core, clip, names, sortedDictionary, pack);
		List<KeyValuePair<string, PillowDds.Image>> texList = sortedDictionary.ToList();
		string[] pngs = new string[texList.Count];
		Parallel.For(0, texList.Count, (int i) =>
		{
			PillowDds.Image image = texList[i].Value;
			while (image.Width > 1024 || image.Height > 1024)
			{
				image = HalfImage(image);
			}
			pngs[i] = "data:image/png;base64," + Convert.ToBase64String(PillowDds.EncodePng(image));
		});
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		for (int num = 0; num < texList.Count; num++)
		{
			dictionary[texList[num].Key] = pngs[num];
		}
		using JsonDocument jsonDocument = JsonDocument.Parse(PyCompat.Json(v, compact: true, ensureAscii: false));
		return new Result
		{
			Fx = jsonDocument.RootElement.Clone(),
			Tex = dictionary,
			Flashes = item,
			Smokes = item2,
			Shells = item3,
			Weapons = Weapons(scan, journal)
		};
	}

	private static PillowDds.Image HalfImage(PillowDds.Image s)
	{
		int num = Math.Max(1, s.Width / 2);
		int num2 = Math.Max(1, s.Height / 2);
		byte[] array = new byte[num * num2 * 4];
		for (int i = 0; i < num2; i++)
		{
			for (int j = 0; j < num; j++)
			{
				for (int k = 0; k < 4; k++)
				{
					int num3 = Math.Min(s.Width - 1, j * 2);
					int num4 = Math.Min(s.Height - 1, i * 2);
					int num5 = Math.Min(s.Width - 1, num3 + 1);
					int num6 = Math.Min(s.Height - 1, num4 + 1);
					int num7 = s.Rgba[(num4 * s.Width + num3) * 4 + k] + s.Rgba[(num4 * s.Width + num5) * 4 + k] + s.Rgba[(num6 * s.Width + num3) * 4 + k] + s.Rgba[(num6 * s.Width + num5) * 4 + k];
					array[(i * num + j) * 4 + k] = (byte)((num7 + 2) / 4);
				}
			}
		}
		return new PillowDds.Image
		{
			Width = num,
			Height = num2,
			Rgba = array
		};
	}
}
