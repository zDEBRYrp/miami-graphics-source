using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;

namespace MiamiGraphics.Shell.Services;

internal static class CrashBreadcrumbs
{
	private sealed class Scope : IDisposable
	{
		private readonly long _id;

		public Scope(long id)
		{
			_id = id;
		}

		public void Dispose()
		{
			if (!InFlight.TryRemove(_id, out (string, long) value))
			{
				return;
			}
			long value2 = (Stopwatch.GetTimestamp() - value.Item2) * 1000 / Stopwatch.Frequency;
			lock (RecentGate)
			{
				Recent[_recentPos++ % Recent.Length] = $"{value.Item1} {value2} ms";
			}
		}
	}

	private static readonly ConcurrentDictionary<long, (string Cmd, long Start)> InFlight = new ConcurrentDictionary<long, (string, long)>();

	private static readonly string[] Recent = new string[12];

	private static int _recentPos;

	private static long _seq;

	private static readonly object RecentGate = new object();

	public static volatile string Screen = "";

	public static IDisposable Enter(string command)
	{
		long num = Interlocked.Increment(ref _seq);
		InFlight[num] = (command, Stopwatch.GetTimestamp());
		return new Scope(num);
	}

	public static IReadOnlyList<string> InFlightNames()
	{
		return InFlight.Values.Select(((string Cmd, long Start) v) => v.Cmd).Distinct().OrderBy((string n) => n, StringComparer.Ordinal)
			.ToList();
	}

	public static string Snapshot()
	{
		StringBuilder stringBuilder = new StringBuilder();
		string screen = Screen;
		stringBuilder.Append("screen: ").AppendLine(string.IsNullOrEmpty(screen) ? "?" : screen);
		long now = Stopwatch.GetTimestamp();
		List<string> list = (from v in InFlight.Values.OrderBy(((string Cmd, long Start) v) => v.Start).Take(12)
			select $"{v.Cmd} ({(now - v.Start) * 1000 / Stopwatch.Frequency} ms)").ToList();
		stringBuilder.Append("in flight: ").AppendLine((list.Count == 0) ? "-" : string.Join(", ", list));
		string[] array;
		lock (RecentGate)
		{
			int num = Math.Min(_recentPos, Recent.Length);
			array = (from i in Enumerable.Range(_recentPos - num, num)
				select Recent[i % Recent.Length]).ToArray();
		}
		stringBuilder.Append("recent: ").AppendLine((array.Length == 0) ? "-" : string.Join("; ", array));
		return stringBuilder.ToString();
	}
}
