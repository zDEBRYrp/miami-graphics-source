using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Core.GameCrash;

public sealed class GameCrashScanner
{
	public const int MaxDays = 30;

	public const int DefaultDays = 7;

	private const int RecordsLimit = 30;

	public Func<TimeSpan, CancellationToken, (List<WindowsCrash> Crashes, bool Ok)> ReadEventLog { get; init; } = WindowsCrashSource.ReadEventLog;

	public Func<DateTime, CancellationToken, (List<WindowsCrash> Crashes, bool Ok)> ReadWerReports { get; init; } = (DateTime since, CancellationToken ct) => WindowsCrashSource.ReadReports(since, null, ct);

	public Func<DateTime, List<ClientLogCrash>> ReadMajestic { get; init; } = (DateTime since) => ClientLogSource.ReadMajestic(since);

	public Func<IEnumerable<string>, List<string>> FindRageRoots { get; init; } = (IEnumerable<string> hints) => ClientLogSource.RageRoots(hints);

	public Func<IEnumerable<string>, DateTime, List<ClientLogCrash>> ReadRage { get; init; } = ClientLogSource.ReadRage;

	public Func<DateTime, List<GameChange>> ReadChanges { get; init; } = (DateTime since) => GameChangeJournal.Read(since);

	public Func<string?, List<GameChange>> ScanForeign { get; init; } = ForeignModScan.Scan;

	public Func<DateTime> UtcNow { get; init; } = () => DateTime.UtcNow;

	public Task<GameCrashScanResult> ScanAsync(int days, string? gameRoot, CancellationToken ct = default(CancellationToken))
	{
		return Task.Run(() => Scan(days, gameRoot, ct), ct);
	}

	public GameCrashScanResult Scan(int days, string? gameRoot, CancellationToken ct = default(CancellationToken))
	{
		days = Math.Clamp((days <= 0) ? 7 : days, 1, 30);
		DateTime now = UtcNow();
		DateTime since = now.AddDays(-days);
		DateTime floor = since - GameCrashAnalyzer.Attach;
		GameCrashScanResult result = new GameCrashScanResult
		{
			ScannedAtUtc = now,
			Days = days
		};
		var (fromLog, flag) = Guard<(List<WindowsCrash>, bool)>("windows-log", () => ReadEventLog(now - since, ct), (new List<WindowsCrash>(), false));
		if (!flag && !result.Problems.Contains("windows-log"))
		{
			result.Problems.Add("windows-log");
		}
		result.WindowsLogRead = flag;
		ct.ThrowIfCancellationRequested();
		(List<WindowsCrash>, bool) tuple2 = Guard<(List<WindowsCrash>, bool)>("wer-reports", () => ReadWerReports(since, ct), (new List<WindowsCrash>(), false));
		var (fromReports, _) = tuple2;
		if (!tuple2.Item2 && !result.Problems.Contains("wer-reports"))
		{
			result.Problems.Add("wer-reports");
		}
		List<WindowsCrash> list = (from c in WindowsCrashSource.Merge(fromLog, fromReports)
			where c.AtUtc >= since
			select c).ToList();
		ct.ThrowIfCancellationRequested();
		List<ClientLogCrash> majestic = Guard<List<ClientLogCrash>>("majestic-logs", () => ReadMajestic(floor), new List<ClientLogCrash>());
		List<string> hints = (from w in list
			select ClientLogSource.RageRootFromPath(w.AppPath) into h
			where h.Length > 0
			select h).Distinct().ToList();
		List<string> rageRoots = Guard<List<string>>("ragemp-logs", () => FindRageRoots(hints), new List<string>());
		List<ClientLogCrash> rage = ((rageRoots.Count > 0) ? Guard<List<ClientLogCrash>>("ragemp-logs", () => ReadRage(rageRoots, floor), new List<ClientLogCrash>()) : new List<ClientLogCrash>());
		ct.ThrowIfCancellationRequested();
		DateTime changesSince = since - GameCrashAnalyzer.SuspectHorizon;
		List<GameChange> first = Guard<List<GameChange>>("changes-journal", () => GameChangeJournal.Coalesce(ReadChanges(changesSince)), new List<GameChange>());
		List<GameChange> second = Guard<List<GameChange>>("game-folder", () => ScanForeign(gameRoot), new List<GameChange>());
		List<GameChange> changes = (from c in first.Concat(second)
			orderby c.AtUtc
			select c).ToList();
		result.ChangesKnown = changes.Count;
		List<GameCrashAnalyzer.Item> source = (from i in GameCrashAnalyzer.Assemble(list, majestic, rage)
			where i.AtUtc >= since
			select i).ToList();
		List<DateTime> allTimes = source.Select((GameCrashAnalyzer.Item i) => i.AtUtc).ToList();
		result.Crashes = (from i in source.Take(30)
			select GameCrashAnalyzer.ToRecord(i, rageRoots.Count > 0, changes, allTimes, since)).ToList();
		result.Suspects = GameCrashAnalyzer.Aggregate(result.Crashes);
		return result;
		T Guard<T>(string problem, Func<T> work, T fallback)
		{
			try
			{
				return work();
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch
			{
				if (!result.Problems.Contains(problem))
				{
					result.Problems.Add(problem);
				}
				return fallback;
			}
		}
	}
}
