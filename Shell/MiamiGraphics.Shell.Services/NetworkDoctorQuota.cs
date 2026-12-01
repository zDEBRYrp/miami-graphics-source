using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace MiamiGraphics.Shell.Services;

public static class NetworkDoctorQuota
{
	public sealed record Status(int Limit, int Used, int Remaining, string? NextAtUtc);

	public const int Limit = 3;

	private static readonly TimeSpan Window = TimeSpan.FromHours(24.0);

	public const string LimitErrorCode = "NETDOC_LIMIT";

	private static readonly object Gate = new object();

	private static readonly long AutoEveryMs = (long)TimeSpan.FromHours(6.0).TotalMilliseconds;

	private static long _lastAutoMs;

	public static string FilePath { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "config", "network_doctor_runs.json");

	public static bool TryTakeAuto()
	{
		long tickCount = Environment.TickCount64;
		long num = Interlocked.Read(in _lastAutoMs);
		if (num != 0L && tickCount - num < AutoEveryMs)
		{
			return false;
		}
		return Interlocked.CompareExchange(ref _lastAutoMs, tickCount, num) == num;
	}

	public static Status Get()
	{
		lock (Gate)
		{
			DateTimeOffset utcNow = DateTimeOffset.UtcNow;
			return Build(Load(utcNow), utcNow);
		}
	}

	public static bool TryTake(out Status status)
	{
		lock (Gate)
		{
			DateTimeOffset utcNow = DateTimeOffset.UtcNow;
			List<DateTimeOffset> list = Load(utcNow);
			if (list.Count >= 3)
			{
				status = Build(list, utcNow);
				return false;
			}
			list.Add(utcNow);
			Save(list);
			status = Build(list, utcNow);
			return true;
		}
	}

	private static Status Build(List<DateTimeOffset> runs, DateTimeOffset now)
	{
		int count = runs.Count;
		string nextAtUtc = ((count >= 3) ? (runs[count - 3] + Window).ToString("O") : null);
		return new Status(3, count, Math.Max(0, 3 - count), nextAtUtc);
	}

	private static List<DateTimeOffset> Load(DateTimeOffset now)
	{
		try
		{
			if (!File.Exists(FilePath))
			{
				return new List<DateTimeOffset>();
			}
			return (from t in JsonSerializer.Deserialize<List<DateTimeOffset>>(File.ReadAllText(FilePath)) ?? new List<DateTimeOffset>()
				where t > now - Window && t <= now + TimeSpan.FromMinutes(5.0)
				orderby t
				select t).ToList();
		}
		catch
		{
			return new List<DateTimeOffset>();
		}
	}

	private static void Save(List<DateTimeOffset> runs)
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
			File.WriteAllText(FilePath, JsonSerializer.Serialize(runs));
		}
		catch
		{
		}
	}
}
