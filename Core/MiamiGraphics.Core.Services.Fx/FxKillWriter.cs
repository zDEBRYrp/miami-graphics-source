using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.Services.KillFx;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxKillWriter
{
	public const string Dir = "common/data/timecycle/";

	public const string Mods4 = "common/data/timecycle/timecycle_mods_4.xml";

	private static readonly Regex ModifierBlock = new Regex("<modifier\\s+name=\"(?<name>[^\"]+)\"[^>]*?(?:/>|>[\\s\\S]*?</modifier>)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex VarLineRx = new Regex("<(?<var>[A-Za-z0-9_]+)>[^<]*</\\k<var>>", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex NumModsRx = new Regex("numMods=\"(?<n>[0-9]+)\"", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public static bool IsModsPath(string path)
	{
		string text = path.Replace('\\', '/');
		if (text.StartsWith("common/data/timecycle/", StringComparison.OrdinalIgnoreCase))
		{
			string text2 = text;
			int length = "common/data/timecycle/".Length;
			return TimecycleModsMerger.IsModsFile(text2.Substring(length, text2.Length - length));
		}
		return false;
	}

	private static List<(string Name, int Index, Match M)> Occurrences(string text)
	{
		List<(string, int, Match)> list = new List<(string, int, Match)>();
		Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		foreach (Match item in ModifierBlock.Matches(text))
		{
			string value = item.Groups["name"].Value;
			if (KillFxModifiers.IsKillModifier(value))
			{
				dictionary.TryGetValue(value, out var value2);
				dictionary[value] = value2 + 1;
				list.Add((value.ToLowerInvariant(), value2, item));
			}
		}
		return list;
	}

	public static List<string> Names(string text)
	{
		return (from m in ModifierBlock.Matches(text)
			select m.Groups["name"].Value).ToList();
	}

	public static List<string> Bodies(string text)
	{
		return (from o in Occurrences(text)
			select o.M.Value).ToList();
	}

	public static string Strip(string file, string text, IEnumerable<FxKillJournalEntry> journal, List<string> kept)
	{
		List<FxKillJournalEntry> list = journal.Where((FxKillJournalEntry j) => string.Equals(j.File, file, StringComparison.OrdinalIgnoreCase)).ToList();
		if (list.Count == 0)
		{
			return text;
		}
		List<(int, int, string)> list2 = new List<(int, int, string)>();
		foreach (var item2 in Occurrences(text))
		{
			string name = item2.Name;
			int index = item2.Index;
			Match item = item2.M;
			FxKillJournalEntry fxKillJournalEntry = list.FirstOrDefault((FxKillJournalEntry x) => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase) && x.Index == index);
			if (fxKillJournalEntry != null)
			{
				if (item.Value == fxKillJournalEntry.Wrote)
				{
					list2.Add((item.Index, item.Length, fxKillJournalEntry.Before));
					continue;
				}
				kept.Add(file + ":" + name + "#" + index);
			}
		}
		return Splice(text, list2);
	}

	private static string Splice(string text, List<(int At, int Len, string With)> reps)
	{
		if (reps.Count == 0)
		{
			return text;
		}
		StringBuilder stringBuilder = new StringBuilder(text);
		foreach (var (num, length, value) in reps.OrderByDescending(((int At, int Len, string With) r) => r.At))
		{
			stringBuilder.Remove(num, length);
			stringBuilder.Insert(num, value);
		}
		return stringBuilder.ToString();
	}

	public static FxKillResult Apply(IReadOnlyDictionary<string, string> baseTexts, FxKillPart? part, Func<string?> vanillaMods4)
	{
		FxKillResult fxKillResult = new FxKillResult();
		if (part == null)
		{
			return fxKillResult;
		}
		Dictionary<string, string> dictionary = FxKillComposer.ForPart(part);
		bool flag = false;
		int replaced;
		foreach (var (text3, text4) in baseTexts.OrderBy((KeyValuePair<string, string> kv) => kv.Key, StringComparer.OrdinalIgnoreCase))
		{
			List<(string, int, Match)> list = Occurrences(text4);
			if (list.Count == 0)
			{
				continue;
			}
			flag = true;
			string error = null;
			if (!FxHudPrimary.TryKillApply(text4, dictionary, out string merged, out replaced))
			{
				merged = KillFxApplier.Apply(text4, dictionary, out replaced, out error);
			}
			if (error != null)
			{
				throw new FxException("killTable", ("file", text3), ("message", error));
			}
			if (merged == null)
			{
				continue;
			}
			if (!Names(merged).SequenceEqual(Names(text4), StringComparer.Ordinal))
			{
				throw new FxException("killTable", ("file", text3), ("message", "имена модификаторов"));
			}
			List<(string, int, Match)> list2 = Occurrences(merged);
			if (list2.Count != list.Count)
			{
				throw new FxException("killTable", ("file", text3), ("message", "число копий"));
			}
			CheckWritten(text3, text4, merged, part.Mode != "donor");
			for (int num = 0; num < list.Count; num++)
			{
				if (!(list2[num].Item3.Value == list[num].Item3.Value))
				{
					fxKillResult.Journal.Add(new FxKillJournalEntry
					{
						File = text3,
						Name = list[num].Item1,
						Index = list[num].Item2,
						Before = list[num].Item3.Value,
						Wrote = list2[num].Item3.Value
					});
				}
			}
			if (list.Any(((string Name, int Index, Match M) o) => o.Name.Equals("hud_def_desat_cold_kill", StringComparison.OrdinalIgnoreCase)))
			{
				fxKillResult.Copies += Enumerable.Count(list, ((string Name, int Index, Match M) o) => o.Name.Equals("hud_def_desat_cold_kill", StringComparison.OrdinalIgnoreCase));
			}
			if (merged != text4)
			{
				fxKillResult.Texts[text3] = merged;
			}
		}
		if (!flag)
		{
			if (baseTexts.ContainsKey("common/data/timecycle/timecycle_mods_4.xml"))
			{
				fxKillResult.Removed = true;
				fxKillResult.Notes.Add("в таблицах сборки нет модификаторов вспышки: имён не добавляем");
				return fxKillResult;
			}
			string text5 = vanillaMods4();
			if (text5 == null)
			{
				fxKillResult.Notes.Add("нет ванильного timecycle_mods_4.xml");
				return fxKillResult;
			}
			string error2 = null;
			if (!FxHudPrimary.TryKillApply(text5, dictionary, out string merged2, out replaced))
			{
				merged2 = KillFxApplier.Apply(text5, dictionary, out replaced, out error2);
			}
			if (error2 != null)
			{
				throw new FxException("killTable", ("file", "common/data/timecycle/timecycle_mods_4.xml"), ("message", error2));
			}
			string text6 = merged2 ?? text5;
			CheckWritten("common/data/timecycle/timecycle_mods_4.xml", text5, text6, part.Mode != "donor");
			List<(string, int, Match)> list3 = Occurrences(text5);
			List<(string, int, Match)> list4 = Occurrences(text6);
			for (int num2 = 0; num2 < Math.Min(list4.Count, list3.Count); num2++)
			{
				if (list4[num2].Item3.Value != list3[num2].Item3.Value)
				{
					fxKillResult.Journal.Add(new FxKillJournalEntry
					{
						File = "common/data/timecycle/timecycle_mods_4.xml",
						Name = list3[num2].Item1,
						Index = list3[num2].Item2,
						Before = list3[num2].Item3.Value,
						Wrote = list4[num2].Item3.Value
					});
				}
			}
			fxKillResult.Copies = Enumerable.Count(list3, ((string Name, int Index, Match M) o) => o.Name.Equals("hud_def_desat_cold_kill", StringComparison.OrdinalIgnoreCase));
			fxKillResult.Texts["common/data/timecycle/timecycle_mods_4.xml"] = text6;
		}
		return fxKillResult;
	}

	internal static void CheckWritten(string file, string before, string after, bool ownBodies)
	{
		if (!Others(before).SequenceEqual(Others(after), StringComparer.Ordinal))
		{
			throw new FxException("killTable", ("file", file), ("message", "соседние модификаторы"));
		}
		if (!ownBodies)
		{
			return;
		}
		List<(string, int, Match)> list = Occurrences(before);
		List<(string, int, Match)> list2 = Occurrences(after);
		for (int i = 0; i < list2.Count; i++)
		{
			Match item = list2[i].Item3;
			if (i >= list.Count || !(list[i].Item3.Value == item.Value))
			{
				Match match = NumModsRx.Match(item.Value);
				if (match.Success && int.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture) != VarLineRx.Matches(item.Value).Count)
				{
					throw new FxException("killTable", ("file", file), ("message", "numMods"));
				}
			}
		}
		static List<string> Others(string t)
		{
			return (from m in ModifierBlock.Matches(t)
				where !KillFxModifiers.IsKillModifier(m.Groups["name"].Value)
				select m.Value).ToList();
		}
	}

	public static (KillFxInfo Info, bool Ours) Status(IReadOnlyDictionary<string, string> texts, IEnumerable<FxKillJournalEntry> journal)
	{
		List<(string, string)> list = texts.Select((KeyValuePair<string, string> kv) => (kv.Key.Split('/').Last(), Value: kv.Value)).ToList();
		KillFxInfo item = FxHudPrimary.TryKillScan(list, texts.ContainsKey("common/data/timecycle/timecycle_mods_4.xml")) ?? KillFxScanner.Scan(list, texts.ContainsKey("common/data/timecycle/timecycle_mods_4.xml"));
		bool item2 = false;
		foreach (FxKillJournalEntry j in journal)
		{
			if (texts.TryGetValue(j.File, out string value) && Occurrences(value).Any(((string Name, int Index, Match M) o) => o.Name == j.Name && o.Index == j.Index && o.M.Value == j.Wrote))
			{
				item2 = true;
				break;
			}
		}
		return (Info: item, Ours: item2);
	}
}
