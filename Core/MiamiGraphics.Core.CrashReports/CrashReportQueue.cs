using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Core.CrashReports;

public sealed class CrashReportQueue
{
	private sealed class Quota
	{
		public string Day { get; set; } = "";

		public int Count { get; set; }

		public List<string> Seen { get; set; } = new List<string>();
	}

	private readonly string _dir;

	private readonly CrashReportLimits _limits;

	private readonly Func<DateTime> _utcNow;

	private readonly object _gate = new object();

	private int _sessionCount;

	private readonly HashSet<string> _seenThisSession = new HashSet<string>();

	private Func<bool> _enabled = () => true;

	public string Directory => _dir;

	private string QuotaPath => Path.Combine(_dir, "quota.json");

	public int Count => Pending().Count;

	public CrashReportQueue(string dir, CrashReportLimits? limits = null, Func<DateTime>? utcNow = null)
	{
		_dir = dir;
		_limits = limits ?? new CrashReportLimits();
		_utcNow = utcNow ?? ((Func<DateTime>)(() => DateTime.UtcNow));
	}

	public void SetEnabledCheck(Func<bool> enabled)
	{
		_enabled = enabled;
	}

	private Quota LoadQuota()
	{
		string text = _utcNow().ToString("yyyy-MM-dd");
		try
		{
			if (File.Exists(QuotaPath))
			{
				Quota quota = JsonSerializer.Deserialize<Quota>(File.ReadAllText(QuotaPath));
				if (quota != null && quota.Day == text)
				{
					return quota;
				}
			}
		}
		catch
		{
		}
		return new Quota
		{
			Day = text
		};
	}

	private void SaveQuota(Quota q)
	{
		try
		{
			WriteAtomic(QuotaPath, JsonSerializer.Serialize(q));
		}
		catch
		{
		}
	}

	private static void WriteAtomic(string path, string text)
	{
		string text2 = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
		File.WriteAllText(text2, text);
		File.Move(text2, path, overwrite: true);
	}

	public CrashEnqueueResult TryEnqueue(CrashReport report)
	{
		try
		{
			if (!_enabled())
			{
				return CrashEnqueueResult.Disabled;
			}
			lock (_gate)
			{
				global::System.IO.Directory.CreateDirectory(_dir);
				if (!report.Fatal && _sessionCount >= _limits.PerSession)
				{
					return CrashEnqueueResult.SessionLimit;
				}
				string fingerprint = report.Fingerprint;
				if (fingerprint.Length > 0 && _seenThisSession.Contains(fingerprint))
				{
					return CrashEnqueueResult.Duplicate;
				}
				Quota quota = LoadQuota();
				if (quota.Count >= _limits.PerDay)
				{
					return CrashEnqueueResult.DayLimit;
				}
				if (fingerprint.Length > 0 && quota.Seen.Contains(fingerprint))
				{
					return CrashEnqueueResult.Duplicate;
				}
				string text = report.ToJson();
				string path = $"{_utcNow():yyyyMMddHHmmssfff}-{report.Id}.json";
				WriteAtomic(Path.Combine(_dir, path), text);
				_sessionCount++;
				if (fingerprint.Length > 0)
				{
					_seenThisSession.Add(fingerprint);
					quota.Seen.Add(fingerprint);
					if (quota.Seen.Count > 60)
					{
						quota.Seen.RemoveAt(0);
					}
				}
				quota.Count++;
				SaveQuota(quota);
				Prune();
				return CrashEnqueueResult.Queued;
			}
		}
		catch
		{
			return CrashEnqueueResult.Failed;
		}
	}

	public IReadOnlyList<string> Pending()
	{
		try
		{
			if (!global::System.IO.Directory.Exists(_dir))
			{
				return Array.Empty<string>();
			}
			return (from f in global::System.IO.Directory.GetFiles(_dir, "*.json")
				where !f.EndsWith("quota.json", StringComparison.OrdinalIgnoreCase)
				select f).OrderBy((string f) => Path.GetFileName(f), StringComparer.Ordinal).ToList();
		}
		catch
		{
			return Array.Empty<string>();
		}
	}

	public void Clear()
	{
		lock (_gate)
		{
			foreach (string item in Pending())
			{
				TryDelete(item);
			}
		}
	}

	public void Prune()
	{
		lock (_gate)
		{
			DateTime dateTime = _utcNow();
			List<string> list = Pending().ToList();
			foreach (string item in list.ToList())
			{
				try
				{
					if (dateTime - File.GetLastWriteTimeUtc(item) > _limits.MaxAge)
					{
						TryDelete(item);
						list.Remove(item);
					}
				}
				catch
				{
				}
			}
			long num = 0L;
			foreach (string item2 in list)
			{
				try
				{
					num += new FileInfo(item2).Length;
				}
				catch
				{
				}
			}
			while (list.Count > 0 && (list.Count > _limits.MaxQueued || num > _limits.MaxQueuedBytes))
			{
				string text = list[0];
				try
				{
					num -= new FileInfo(text).Length;
				}
				catch
				{
				}
				TryDelete(text);
				list.RemoveAt(0);
			}
		}
	}

	public async Task<int> DrainAsync(Func<string, CancellationToken, Task<CrashSendOutcome>> send, CancellationToken ct = default(CancellationToken))
	{
		int sent = 0;
		Prune();
		foreach (string f in Pending())
		{
			ct.ThrowIfCancellationRequested();
			if (!_enabled())
			{
				Clear();
				break;
			}
			string text;
			try
			{
				text = await File.ReadAllTextAsync(f, ct);
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch
			{
				continue;
			}
			CrashReport rep = CrashReport.FromJson(text);
			if (rep == null)
			{
				TryDelete(f);
				continue;
			}
			CrashSendOutcome crashSendOutcome;
			try
			{
				crashSendOutcome = await send(text, ct);
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch
			{
				crashSendOutcome = CrashSendOutcome.Retry;
			}
			switch (crashSendOutcome)
			{
			case CrashSendOutcome.Sent:
				TryDelete(f);
				sent++;
				continue;
			case CrashSendOutcome.Rejected:
				TryDelete(f);
				continue;
			default:
				rep.Attempts++;
				if (rep.Attempts >= _limits.MaxAttempts)
				{
					TryDelete(f);
					break;
				}
				try
				{
					WriteAtomic(f, rep.ToJson());
				}
				catch
				{
				}
				break;
			}
			break;
		}
		return sent;
	}

	private static void TryDelete(string f)
	{
		try
		{
			File.Delete(f);
		}
		catch
		{
		}
	}
}
