using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services.GunSounds;

namespace MiamiGraphics.Core.Services.AmbientSounds;

public static class AmbientReplaceAnswers
{
	private static readonly Regex SentenceEnd = new Regex("[.!?…][\"'»”’)\\]]*$", RegexOptions.Compiled);

	private static readonly Regex SentenceBreak = new Regex("(?<=[.!?…][\"'»”’)\\]]*)\\s+", RegexOptions.Compiled);

	public static string Sentences(params string?[] parts)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		List<string> list = new List<string>();
		for (int i = 0; i < parts.Length; i++)
		{
			string text = (parts[i] ?? "").Trim();
			if (text.Length == 0)
			{
				continue;
			}
			if (!SentenceEnd.IsMatch(text))
			{
				text += ".";
			}
			string[] array = SentenceBreak.Split(text);
			for (int j = 0; j < array.Length; j++)
			{
				string text2 = array[j].Trim();
				if (text2.Length > 0 && hashSet.Add(text2))
				{
					list.Add(text2);
				}
			}
		}
		return string.Join(" ", list);
	}

	public static string? Unsaid(string? text, string? said)
	{
		HashSet<string> known = new HashSet<string>(Split(said), StringComparer.Ordinal);
		List<string> list = (from s in Split(text)
			where !known.Contains(s)
			select s).ToList();
		if (list.Count <= 0)
		{
			return null;
		}
		return string.Join(" ", list);
	}

	private static IEnumerable<string> Split(string? text)
	{
		string text2 = Sentences(text);
		if (text2.Length != 0)
		{
			return from s in SentenceBreak.Split(text2)
				select s.Trim() into s
				where s.Length > 0
				select s;
		}
		return Array.Empty<string>();
	}

	public static string JournalText(AmbientJournalException ex)
	{
		return Loc.T(ex.Damaged ? "errors.ambientReplace.journalDamaged" : "errors.ambientReplace.journalBusy");
	}

	internal static string JournalWarning(Exception? ex)
	{
		if (!(ex is AmbientJournalException ex2))
		{
			return Loc.T("error.generic", ("message", ex?.Message ?? ""));
		}
		return JournalText(ex2);
	}

	private static string? JournalWhy(AmbientReplaceResult r)
	{
		if (r.JournalFault != null)
		{
			return JournalWarning(r.JournalFault);
		}
		return null;
	}

	private static string Cause(Exception ex)
	{
		if (!(ex is AmbientJournalException ex2))
		{
			return Loc.T("error.generic", ("message", ex.Message));
		}
		return JournalText(ex2);
	}

	private static string? OtherUnknown(AmbientReplaceResult r, Func<string, bool> mine, bool skipNow = false)
	{
		HashSet<string> hashSet = new HashSet<string>(r.UnknownNow, StringComparer.OrdinalIgnoreCase);
		int num = 0;
		int num2 = 0;
		foreach (string unknownBank in r.UnknownBanks)
		{
			if (!mine(unknownBank))
			{
				if (hashSet.Contains(unknownBank))
				{
					num++;
				}
				else
				{
					num2++;
				}
			}
		}
		string text = Sentences((num > 0 && !skipNow) ? Loc.T("errors.ambientReplace.banksUnknown", ("count", num)) : null, (num2 > 0) ? Loc.T("errors.ambientReplace.otherBanksUnknown", ("count", num2)) : null);
		if (text.Length <= 0)
		{
			return null;
		}
		return text;
	}

	private static int FreshOther(AmbientReplaceResult r, ISet<string> mine)
	{
		return Enumerable.Count(r.UnknownNow, (string b) => !mine.Contains(b));
	}

	private static (string? Lead, string? Other) BanksParts(AmbientReplaceResult r, bool applyHelps)
	{
		HashSet<string> hashSet = new HashSet<string>(r.UnknownOwn, StringComparer.OrdinalIgnoreCase);
		string item = null;
		bool skipNow = false;
		if (r.UnknownOwn.Count > 0)
		{
			item = Loc.T("errors.ambientReplace.banksUnknown", ("count", r.UnknownOwn.Count + FreshOther(r, hashSet)));
			skipNow = true;
		}
		else if (r.Unrecorded > 0)
		{
			item = Sentences(Loc.T("errors.ambientReplace.journalNotSaved"), JournalWhy(r), Loc.T("errors.ambientReplace.banksNotRecorded", ("count", r.Unrecorded)), applyHelps ? Loc.T("errors.ambientReplace.pressApply") : null);
		}
		else if (r.Skipped > 0)
		{
			item = Sentences(JournalWhy(r), Loc.T("errors.ambientReplace.banksSkipped", ("count", r.Retry)), applyHelps ? Loc.T("errors.ambientReplace.pressApply") : null);
		}
		else if ((r.Retry > 0) & applyHelps)
		{
			item = Sentences(Loc.T("errors.ambientReplace.banksSkipped", ("count", r.Retry)), Loc.T("errors.ambientReplace.pressApply"));
		}
		return (Lead: item, Other: OtherUnknown(r, hashSet.Contains, skipNow));
	}

	public static string? Banks(AmbientReplaceResult r, bool applyHelps = true)
	{
		(string? Lead, string? Other) tuple = BanksParts(r, applyHelps);
		string item = tuple.Lead;
		string item2 = tuple.Other;
		string text = Sentences(item, item2);
		if (text.Length <= 0)
		{
			return null;
		}
		return text;
	}

	public static (string? Lead, string? Message, bool Ok) Apply(AmbientReplaceResult r)
	{
		string text = Banks(r);
		string text2 = Sentences(text, string.Join(" ", r.Warnings.Take(6)));
		return (Lead: text, Message: (text2.Length > 0) ? text2 : null, Ok: r.UnknownOwn.Count == 0 && r.Unrecorded == 0 && r.Skipped == 0);
	}

	public static (string? Message, bool Ok) Silence(AmbientReplaceResult r, IReadOnlySet<string> silenceBanks, bool on = true)
	{
		int num = Enumerable.Count(r.UnknownBanks, silenceBanks.Contains);
		string text = OtherUnknown(r, silenceBanks.Contains);
		if (num > 0)
		{
			return (Message: Sentences(Loc.T("warn.otherTweaks.silenceUnknown", ("count", num)), text), Ok: false);
		}
		if (r.Unrecorded > 0)
		{
			return (Message: Sentences(Loc.T("warn.otherTweaks.silenceNotRecorded", ("count", r.Unrecorded)), JournalWhy(r), text), Ok: false);
		}
		if (r.Skipped > 0)
		{
			return (Message: Sentences((r.Written + r.Restored == 0) ? Loc.T("warn.otherTweaks.silenceNotSynced") : null, JournalWhy(r), Loc.T("errors.ambientReplace.banksSkipped", ("count", r.Skipped)), text), Ok: false);
		}
		int num2 = Enumerable.Count(r.RetryBanks, silenceBanks.Contains);
		if (num2 > 0 || r.NoBackup.Any(silenceBanks.Contains))
		{
			HashSet<string> hashSet = AmbientReplaceService.BanksOf(r.Committed);
			string text2;
			if (on)
			{
				text2 = (silenceBanks.Any(hashSet.Contains) ? Loc.T("warn.otherTweaks.silencePartly") : Loc.T("warn.otherTweaks.silenceNotSynced"));
			}
			else
			{
				text2 = Loc.T("warn.otherTweaks.silenceStillMuted");
			}
			return (Message: Sentences(text2, (num2 > 0) ? Loc.T("warn.otherTweaks.silenceFilesBusy") : null, (num2 > 0) ? Loc.T("errors.ambientReplace.banksSkipped", ("count", num2)) : null, string.Join(" ", r.Warnings.Take(4)), text), Ok: false);
		}
		string text3 = ((r.Retry > 0) ? Loc.T("errors.ambientReplace.banksSkipped", ("count", r.Retry)) : null);
		if (text3 == null && r.Warnings.Count == 0)
		{
			return (Message: text, Ok: true);
		}
		return (Message: Sentences(Loc.T("warn.otherTweaks.silenceWaves", ("details", Sentences(text3, string.Join(" ", r.Warnings.Take(4))))), text), Ok: true);
	}

	public static (string Message, bool Ok) SilenceFailed(Exception ex)
	{
		Exception ex3;
		if (ex is AggregateException ex2)
		{
			ReadOnlyCollection<Exception> innerExceptions = ex2.InnerExceptions;
			if (innerExceptions != null && innerExceptions.Count > 0)
			{
				ex3 = ex2.InnerExceptions[0];
				goto IL_002c;
			}
		}
		ex3 = ex;
		goto IL_002c;
		IL_002c:
		Exception ex4 = ex3;
		return (Message: Sentences(Loc.T("warn.otherTweaks.silenceNotSynced"), Cause(ex4)), Ok: false);
	}

	public static AmbientOwnRestore RestoreOwn(string root, Dictionary<string, AmbientReplaceEntry> prev, IReadOnlyCollection<string> ownBefore, IReadOnlyCollection<string> workKeys, Func<AmbientReplaceResult> writeBanks, Func<GunSoundArchiveRef, byte[]?> read, Action<string>? log = null)
	{
		try
		{
			AmbientReplaceState ambientReplaceState = AmbientReplaceService.ReadState(root);
			ambientReplaceState.Waves = prev;
			AmbientReplaceService.WriteState(root, ambientReplaceState);
		}
		catch (Exception ex) when (!(ex is OutOfMemoryException))
		{
			log?.Invoke("свои волны получателя не вернулись, журнал не записан (" + ex.GetType().Name + "): " + ex.Message);
			return new AmbientOwnRestore(Sentences(Loc.T("errors.ambientWork.ownNotRestored"), Cause(ex)), ListBack: false, null);
		}
		try
		{
			AmbientReplaceResult ambientReplaceResult = writeBanks();
			bool flag = AmbientReplaceService.OwnRestored(AmbientReplaceService.ReadState(root), ambientReplaceResult, ownBefore, workKeys, read);
			log?.Invoke($"свои волны получателя назад ({prev.Count}, в игре до работы {ownBefore.Count}): {(flag ? "вернулись" : "не вернулись")}, банков записано {ambientReplaceResult.Written}, возвращено {ambientReplaceResult.Restored}, не записано {ambientReplaceResult.Failed} (пропущено {ambientReplaceResult.Skipped}), без итога в журнале {ambientReplaceResult.Unrecorded}, неизвестно {ambientReplaceResult.Unknown}, предупреждений {ambientReplaceResult.Warnings.Count}");
			if (flag)
			{
				return new AmbientOwnRestore(null, ListBack: true, ambientReplaceResult);
			}
			foreach (string unknownBank in ambientReplaceResult.UnknownBanks)
			{
				log?.Invoke(unknownBank + ": что в игре, неизвестно");
			}
			foreach (string item3 in ambientReplaceResult.Warnings.Take(10))
			{
				log?.Invoke(item3);
			}
			(string? Lead, string? Other) tuple = BanksParts(ambientReplaceResult, applyHelps: true);
			string item = tuple.Lead;
			string item2 = tuple.Other;
			string text = item ?? ((ambientReplaceResult.Warnings.Count > 0) ? string.Join(" ", ambientReplaceResult.Warnings.Take(4)) : null);
			return new AmbientOwnRestore(Sentences(Loc.T("errors.ambientWork.ownNotRestored"), text, item2), ListBack: true, ambientReplaceResult);
		}
		catch (Exception ex2) when (!(ex2 is OutOfMemoryException))
		{
			log?.Invoke("свои волны получателя не вернулись (" + ex2.GetType().Name + "): " + ex2.Message);
			return new AmbientOwnRestore(Sentences(Loc.T("errors.ambientWork.ownNotRestored"), (ex2 is AmbientJournalException ex3) ? JournalText(ex3) : Loc.T("errors.ambientReplace.pressApply")), ListBack: true, null);
		}
	}

	public static string WorkAnswer(AmbientReplaceResult? install, AmbientOwnRestore? restore, params string?[] middle)
	{
		string item = null;
		if ((object)install != null && (object)restore?.Pass == null)
		{
			item = Banks(install, restore?.ListBack ?? true);
		}
		else if ((object)install != null)
		{
			IReadOnlyList<string> readOnlyList;
			if (restore.Message != null)
			{
				readOnlyList = restore.Pass.UnknownOwn;
			}
			else
			{
				IReadOnlyList<string> readOnlyList2 = Array.Empty<string>();
				readOnlyList = readOnlyList2;
			}
			IReadOnlyList<string> said = readOnlyList;
			int num = Enumerable.Count(install.UnknownOwn, (string b) => !said.Contains(b, StringComparer.OrdinalIgnoreCase));
			if (num > 0)
			{
				item = Loc.T("errors.ambientReplace.banksUnknown", ("count", num));
			}
		}
		List<string> list = new List<string>();
		list.Add(item);
		list.AddRange(middle);
		list.Add(restore?.Message);
		return Sentences(list.ToArray());
	}
}
