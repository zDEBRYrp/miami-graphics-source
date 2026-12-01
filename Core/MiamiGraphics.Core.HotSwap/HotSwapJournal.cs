using System;
using System.IO;
using System.Text.Json;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.HotSwap;

public static class HotSwapJournal
{
	internal const int WriteBudgetMs = 10000;

	public static HotSwapJournalState Read(string gtaRoot)
	{
		return ReadAt(HotSwapPaths.JournalPath(gtaRoot));
	}

	internal static HotSwapJournalState ReadAt(string p)
	{
		try
		{
			if (!File.Exists(p))
			{
				return new HotSwapJournalState();
			}
			return JsonSerializer.Deserialize<HotSwapJournalState>(File.ReadAllText(p)) ?? new HotSwapJournalState();
		}
		catch
		{
			return new HotSwapJournalState();
		}
	}

	public static void Write(string gtaRoot, HotSwapPhase phase, int? gamePid = null)
	{
		WriteAt(HotSwapPaths.JournalPath(gtaRoot), phase, gamePid);
	}

	internal static void WriteAt(string p, HotSwapPhase phase, int? gamePid = null, int budgetMs = 10000)
	{
		HotSwapPhase phase2 = ReadAt(p).Phase;
		FileSwap.WriteAllTextAtomic(p, JsonSerializer.Serialize(new HotSwapJournalState
		{
			Phase = phase,
			UpdatedAtUtc = DateTime.UtcNow.ToString("O"),
			GamePid = gamePid
		}), budgetMs);
		string text = $"фаза {phase2} -> {phase}";
		string text2;
		if (gamePid.HasValue)
		{
			int valueOrDefault = gamePid.GetValueOrDefault();
			text2 = $" (pid игры {valueOrDefault})";
		}
		else
		{
			text2 = "";
		}
		HotSwapLog.Write("journal", text + text2);
	}
}
