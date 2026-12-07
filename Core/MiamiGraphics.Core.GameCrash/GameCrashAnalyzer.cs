using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.GameCrash;

public static class GameCrashAnalyzer
{
	public sealed class Item
	{
		public DateTime AtUtc { get; set; }

		public WindowsCrash? Wer { get; set; }

		public ClientLogCrash? Majestic { get; set; }

		public ClientLogCrash? Rage { get; set; }
	}

	public static readonly TimeSpan Attach = TimeSpan.FromMinutes(2.0);

	public static readonly TimeSpan SuspectHorizon = TimeSpan.FromDays(7.0);

	public static readonly TimeSpan ShortlyBefore = TimeSpan.FromHours(24.0);

	private static readonly TimeSpan UptimeLimit = TimeSpan.FromDays(30.0);

	private const int SuspectsPerCrash = 5;

	private const int EvidenceLines = 12;

	private static readonly Regex MajesticHint = new Regex("majestic", RegexOptions.IgnoreCase);

	private static readonly Regex RageHint = new Regex("ragemp|rage-mp|rage_mp|gta5rp", RegexOptions.IgnoreCase);

	private static readonly Regex AltvHint = new Regex("altv|alt-v|alt_v", RegexOptions.IgnoreCase);

	private static readonly Regex GtaName = new Regex("^(?:gta5(?:_enhanced|_be)?|playgtav)\\.exe$", RegexOptions.IgnoreCase);

	private static readonly Regex FileName = new Regex("(?<![\\w.-])([\\w-]{2,80}\\.(?:ydr|yft|ytd|ydd|ymap|ytyp|ybn|ycd|ypt|ynv|awc|gfx|rpf|asi|dll|meta|xml))(?!\\w)", RegexOptions.IgnoreCase);

	public static List<Item> Assemble(IEnumerable<WindowsCrash> wer, IEnumerable<ClientLogCrash> majestic, IEnumerable<ClientLogCrash> rage)
	{
		List<ClientLogCrash> source = majestic.ToList();
		List<ClientLogCrash> source2 = rage.ToList();
		HashSet<ClientLogCrash> usedMaj = new HashSet<ClientLogCrash>();
		HashSet<ClientLogCrash> usedRage = new HashSet<ClientLogCrash>();
		List<Item> list = new List<Item>();
		foreach (WindowsCrash c in wer.OrderByDescending((WindowsCrash windowsCrash) => windowsCrash.AtUtc))
		{
			ClientLogCrash clientLogCrash = Nearest(source.Where((ClientLogCrash x) => !usedMaj.Contains(x) && x.Crashed), c.AtUtc, Attach) ?? Nearest(source.Where((ClientLogCrash x) => !usedMaj.Contains(x)), c.AtUtc, TimeSpan.FromSeconds(20.0));
			if (clientLogCrash != null)
			{
				usedMaj.Add(clientLogCrash);
			}
			ClientLogCrash clientLogCrash2 = (from x in source2
				where !usedRage.Contains(x) && x.Hits.Count > 0
				select (X: x, Gap: x.Hits.Min(((DateTime AtUtc, string Line) h) => (h.AtUtc - c.AtUtc).Duration())) into x
				where x.Gap <= Attach
				orderby x.Gap
				select x.X).FirstOrDefault();
			if (clientLogCrash2 != null)
			{
				usedRage.Add(clientLogCrash2);
			}
			list.Add(new Item
			{
				AtUtc = c.AtUtc,
				Wer = c,
				Majestic = clientLogCrash,
				Rage = clientLogCrash2
			});
		}
		foreach (ClientLogCrash item in source.Where((ClientLogCrash x) => x.Crashed && !usedMaj.Contains(x)))
		{
			list.Add(new Item
			{
				AtUtc = item.AtUtc,
				Majestic = item
			});
		}
		return list.OrderByDescending((Item i) => i.AtUtc).ToList();
		static ClientLogCrash? Nearest(IEnumerable<ClientLogCrash> source3, DateTime t, TimeSpan within)
		{
			return (from x in source3
				select (X: x, Gap: (x.AtUtc - t).Duration()) into x
				where x.Gap <= within
				orderby x.Gap
				select x.X).FirstOrDefault();
		}
	}

	private static string Leaf(string? value)
	{
		return (value ?? "").Split('\\', '/').Last();
	}

	public static string ClassifyWhere(Item item, bool rageMpPresent)
	{
		WindowsCrash wer = item.Wer;
		string input = string.Join("\n", new string[3]
		{
			wer?.AppPath,
			wer?.ModulePath,
			wer?.Module
		}.Where((string s) => !string.IsNullOrEmpty(s)));
		string text = wer?.ModulePath;
		string text2 = Leaf((text != null && text.Length > 0) ? wer.ModulePath : wer?.Module);
		if (item.Majestic != null || MajesticHint.IsMatch(input) || text2.StartsWith("majestic", StringComparison.OrdinalIgnoreCase))
		{
			return "majestic";
		}
		if (RageHint.IsMatch(input) || Regex.IsMatch(text2, "^(?:ragemp|rage-?mp|multiplayer)", RegexOptions.IgnoreCase) || (wer?.Name ?? "").StartsWith("ragemp_", StringComparison.OrdinalIgnoreCase) || item.Rage != null)
		{
			return "gta5rp";
		}
		if (Regex.IsMatch(text2, "^alt-?v", RegexOptions.IgnoreCase) || AltvHint.IsMatch(input))
		{
			return "altv";
		}
		if (wer != null && GtaName.IsMatch(wer.Name))
		{
			if (!rageMpPresent)
			{
				return "sp";
			}
			return "unknown";
		}
		return "unknown";
	}

	public static (string Code, Dictionary<string, string> Params) BuildReason(Item item)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		WindowsCrash wer = item.Wer;
		if (!string.IsNullOrEmpty(wer?.Module))
		{
			dictionary["module"] = wer.Module;
		}
		if (!string.IsNullOrEmpty(wer?.Exception))
		{
			dictionary["hex"] = wer.Exception;
		}
		string text = ((wer == null || wer.Kind == "hang") ? "unknown" : CrashExceptionCodes.Describe(wer.Exception));
		ClientLogCrash? majestic = item.Majestic;
		if (majestic != null && majestic.Assets.Count > 0)
		{
			(string, int) tuple = item.Majestic.Assets[0];
			dictionary["asset"] = tuple.Item1;
			dictionary["count"] = tuple.Item2.ToString(CultureInfo.InvariantCulture);
			dictionary["more"] = (item.Majestic.Assets.Count - 1).ToString(CultureInfo.InvariantCulture);
			return (Code: "invalid-asset", Params: dictionary);
		}
		ClientLogCrash? majestic2 = item.Majestic;
		if (majestic2 == null || !majestic2.OutOfMemory)
		{
			ClientLogCrash? rage = item.Rage;
			if ((rage == null || !rage.OutOfMemory) && !(text == "out-of-memory"))
			{
				if (wer?.Kind == "hang")
				{
					return (Code: "hang", Params: dictionary);
				}
				ClientLogCrash majestic3 = item.Majestic;
				if (majestic3 != null && majestic3.Crashed)
				{
					string fatalText = majestic3.FatalText;
					if (fatalText != null && fatalText.Length > 0)
					{
						dictionary["line"] = item.Majestic.FatalText;
						return (Code: "client-fatal", Params: dictionary);
					}
				}
				majestic3 = item.Rage;
				if (majestic3 != null && majestic3.Crashed)
				{
					string fatalText = majestic3.FatalText;
					if (fatalText != null && fatalText.Length > 0)
					{
						dictionary["line"] = item.Rage.FatalText;
						return (Code: "client-fatal", Params: dictionary);
					}
				}
				if (text != "unknown")
				{
					return (Code: text, Params: dictionary);
				}
				return (Code: string.IsNullOrEmpty(wer?.Exception) ? "unknown" : "unknown-exception", Params: dictionary);
			}
		}
		return (Code: "out-of-memory", Params: dictionary);
	}

	public static List<string> NamedFiles(Item item)
	{
		List<string> set = new List<string>();
		foreach (var item2 in item.Majestic?.Assets ?? new List<(string, int)>())
		{
			Add(item2.Name);
		}
		foreach (var item3 in item.Rage?.Hits ?? new List<(DateTime, string)>())
		{
			foreach (Match item4 in FileName.Matches(item3.Line))
			{
				Add(item4.Groups[1].Value);
			}
		}
		WindowsCrash wer = item.Wer;
		string text = wer?.ModulePath;
		string text2 = Leaf((text != null && text.Length > 0) ? wer.ModulePath : wer?.Module);
		if (text2.Length > 0)
		{
			text = wer.ModulePath;
			if (!WindowsCrashSource.IsSystemModule((text != null && text.Length > 0) ? wer.ModulePath : wer.Module) && !Regex.IsMatch(text2, "^(?:majestic|ragemp|multiplayer|gta5|playgtav|altv|alt-v)", RegexOptions.IgnoreCase) && !text2.Equals(wer.Name, StringComparison.OrdinalIgnoreCase) && !text2.Equals("unknown", StringComparison.OrdinalIgnoreCase))
			{
				Add(text2);
			}
		}
		return set.Take(12).ToList();
		void Add(string? name)
		{
			string text3 = Leaf(name).ToLowerInvariant();
			if (text3.Length > 0 && !set.Contains(text3))
			{
				set.Add(text3);
			}
		}
	}

	private static int Rank(string confidence)
	{
		if (!(confidence == "high"))
		{
			if (confidence == "medium")
			{
				return 2;
			}
			return 1;
		}
		return 3;
	}

	private static string Level(int rank)
	{
		if (rank < 3)
		{
			if (rank != 2)
			{
				return "low";
			}
			return "medium";
		}
		return "high";
	}

	public static List<CrashSuspect> SuspectsFor(DateTime crashUtc, IReadOnlyList<string> named, IReadOnlyList<GameChange> changes, IReadOnlyList<DateTime> allCrashes, DateTime windowStartUtc)
	{
		List<(CrashSuspect, DateTime)> list = new List<(CrashSuspect, DateTime)>();
		HashSet<string> hashSet = new HashSet<string>(named, StringComparer.OrdinalIgnoreCase);
		foreach (GameChange ch in changes)
		{
			bool flag = ch.Kind == "foreign-file" && hashSet.Contains(ch.Name.TrimEnd('\\'));
			TimeSpan timeSpan = crashUtc - ch.AtUtc;
			bool flag2 = timeSpan >= TimeSpan.FromSeconds(-1.0) && timeSpan <= SuspectHorizon;
			if (flag || flag2)
			{
				List<string> list2 = new List<string>();
				int num;
				if (flag)
				{
					list2.Add("named-in-crash");
					num = 3;
				}
				else if (timeSpan <= ShortlyBefore)
				{
					list2.Add("changed-shortly-before");
					num = 2;
				}
				else
				{
					list2.Add("changed-before");
					num = 1;
				}
				int num2 = Enumerable.Count(allCrashes, (DateTime t) => t < ch.AtUtc && t >= windowStartUtc);
				int crashesAfter = Enumerable.Count(allCrashes, (DateTime t) => t >= ch.AtUtc);
				if (flag2 && num2 == 0 && ch.AtUtc - windowStartUtc >= TimeSpan.FromDays(1.0))
				{
					list2.Add("crashes-began-after");
					num = Math.Min(3, num + 1);
				}
				if (ch.Removal)
				{
					list2.Add("removal");
					num = 1;
				}
				list.Add((new CrashSuspect
				{
					Kind = ch.Kind,
					Area = ch.Area,
					Name = ch.Name,
					ChangedAtUtc = ch.AtUtc,
					Confidence = Level(num),
					Reasons = list2,
					CrashesAfter = crashesAfter,
					CrashesBefore = num2
				}, ch.AtUtc));
			}
		}
		return list.OrderByDescending(((CrashSuspect S, DateTime At) x) => x.S.Reasons.Contains("named-in-crash")).ThenByDescending(((CrashSuspect S, DateTime At) x) => Rank(x.S.Confidence)).ThenByDescending(((CrashSuspect S, DateTime At) x) => x.At)
			.Take(5)
			.Select(((CrashSuspect S, DateTime At) x) => x.S)
			.ToList();
	}

	public static List<CrashSuspect> Aggregate(IEnumerable<GameCrashRecord> records)
	{
		Dictionary<string, CrashSuspect> dictionary = new Dictionary<string, CrashSuspect>(StringComparer.OrdinalIgnoreCase);
		foreach (CrashSuspect item in records.SelectMany((GameCrashRecord r) => r.Suspects))
		{
			string key = $"{item.Kind}|{item.Area}|{item.Name}|{item.ChangedAtUtc:O}";
			if (!dictionary.TryGetValue(key, out var value))
			{
				dictionary[key] = new CrashSuspect
				{
					Kind = item.Kind,
					Area = item.Area,
					Name = item.Name,
					ChangedAtUtc = item.ChangedAtUtc,
					Confidence = item.Confidence,
					Reasons = item.Reasons.ToList(),
					CrashesAfter = item.CrashesAfter,
					CrashesBefore = item.CrashesBefore
				};
				continue;
			}
			if (Rank(item.Confidence) > Rank(value.Confidence))
			{
				value.Confidence = item.Confidence;
			}
			foreach (string reason in item.Reasons)
			{
				if (!value.Reasons.Contains(reason))
				{
					value.Reasons.Add(reason);
				}
			}
		}
		return (from s in dictionary.Values
			orderby s.Reasons.Contains("named-in-crash") descending, Rank(s.Confidence) descending, s.CrashesAfter descending, s.ChangedAtUtc descending
			select s).Take(8).ToList();
	}

	private static int? Uptime(WindowsCrash? w)
	{
		DateTime? dateTime = w?.StartedUtc;
		if (dateTime.HasValue)
		{
			DateTime valueOrDefault = dateTime.GetValueOrDefault();
			if (!(valueOrDefault > w.AtUtc) && !(w.AtUtc - valueOrDefault > UptimeLimit))
			{
				return (int)Math.Round((w.AtUtc - valueOrDefault).TotalSeconds);
			}
		}
		return null;
	}

	public static GameCrashRecord ToRecord(Item item, bool rageMpPresent, IReadOnlyList<GameChange> changes, IReadOnlyList<DateTime> allCrashes, DateTime windowStartUtc)
	{
		WindowsCrash wer = item.Wer;
		string text = ClassifyWhere(item, rageMpPresent);
		(string Code, Dictionary<string, string> Params) tuple = BuildReason(item);
		string item2 = tuple.Code;
		Dictionary<string, string> item3 = tuple.Params;
		List<string> list = NamedFiles(item);
		GameCrashRecord gameCrashRecord = new GameCrashRecord
		{
			Id = $"gc-{item.AtUtc:yyyyMMddTHHmmssZ}-{text}",
			AtUtc = item.AtUtc,
			Where = text,
			Kind = ((wer?.Kind == "hang") ? "hang" : "crash"),
			Process = (wer?.Name ?? ""),
			ProcessVersion = (wer?.Version ?? ""),
			Module = (wer?.Module ?? ""),
			ModuleVersion = (wer?.ModuleVersion ?? ""),
			ModuleIsSystem = (wer != null && WindowsCrashSource.IsSystemModule(string.IsNullOrEmpty(wer.ModulePath) ? wer.Module : wer.ModulePath)),
			Exception = (wer?.Exception ?? ""),
			Offset = (wer?.Offset ?? ""),
			ReasonCode = item2,
			ReasonParams = item3,
			UptimeSec = Uptime(wer),
			NamedFiles = list,
			Suspects = SuspectsFor(item.AtUtc, list, changes, allCrashes, windowStartUtc)
		};
		if (wer != null)
		{
			foreach (string item4 in wer.Sources.OrderBy((string s) => s))
			{
				gameCrashRecord.Sources.Add(item4);
			}
			List<string> list2 = new List<string> { GameCrashScrub.Line((wer.Name + " " + wer.Version).Trim()) };
			if (!string.IsNullOrEmpty(wer.Bucket))
			{
				list2.Add(GameCrashScrub.Line("bucket: " + wer.Bucket));
			}
			if (!string.IsNullOrEmpty(wer.Module))
			{
				list2.Add(GameCrashScrub.Line(("module: " + wer.Module + " " + wer.ModuleVersion).Trim()));
			}
			if (!string.IsNullOrEmpty(wer.Exception))
			{
				list2.Add("exception: 0x" + wer.Exception + (string.IsNullOrEmpty(wer.Offset) ? "" : (", offset " + GameCrashScrub.Line(wer.Offset))));
			}
			if (!string.IsNullOrEmpty(wer.AppPath))
			{
				list2.Add(GameCrashScrub.Line("path: " + wer.AppPath));
			}
			if (!string.IsNullOrEmpty(wer.ModulePath))
			{
				list2.Add(GameCrashScrub.Line("module path: " + wer.ModulePath));
			}
			gameCrashRecord.Evidence.Add(new CrashEvidence
			{
				Source = (wer.Sources.Contains("eventlog") ? "windows" : "wer"),
				File = "",
				Lines = list2
			});
		}
		if (item.Majestic != null)
		{
			gameCrashRecord.Sources.Add("majestic");
			gameCrashRecord.Evidence.Add(new CrashEvidence
			{
				Source = "majestic",
				File = item.Majestic.File,
				Lines = item.Majestic.LastLines.TakeLast(12).ToList()
			});
		}
		if (item.Rage != null)
		{
			gameCrashRecord.Sources.Add("ragemp");
			List<string> source = ((item.Rage.Hits.Count > 0) ? item.Rage.Hits.Select(((DateTime AtUtc, string Line) h) => h.Line).ToList() : item.Rage.LastLines);
			gameCrashRecord.Evidence.Add(new CrashEvidence
			{
				Source = "ragemp",
				File = item.Rage.File,
				Lines = source.TakeLast(12).ToList()
			});
		}
		return gameCrashRecord;
	}
}
