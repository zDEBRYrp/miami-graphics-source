using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Shell.Services.Recommendations;

internal sealed class RecEventQueue
{
	private sealed class Line
	{
		public required string Tk { get; init; }

		public required bool Slate { get; init; }

		public required string Inner { get; init; }

		public required DateTime WrittenUtc { get; init; }

		public required DateTime AgeUtc { get; init; }

		public string ToJsonl()
		{
			return "{\"tk\":\"" + Tk + "\",\"at\":\"" + IsoUtc(WrittenUtc) + "\",\"" + (Slate ? "sl" : "ev") + "\":" + Inner + "}";
		}
	}

	private enum SendOutcome
	{
		Sent,
		Dropped,
		Retry
	}

	private static readonly object InitLock = new object();

	private const int MaxLines = 5000;

	private const int TrimTo = 4800;

	private const int BatchEvents = 200;

	private const int BatchSlates = 20;

	private const int FlushThreshold = 50;

	private const int MaxBatchesPerFlush = 5;

	private const int MaxBodyChars = 57344;

	private const int MaxEventChars = 8192;

	private const int MaxSlateChars = 32768;

	private static readonly TimeSpan MaxAge = TimeSpan.FromDays(7.0);

	private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30.0);

	private static readonly TimeSpan BackoffMin = TimeSpan.FromSeconds(5.0);

	private static readonly TimeSpan BackoffMax = TimeSpan.FromMinutes(5.0);

	private readonly SupabaseClient _supabase;

	private readonly object _sync = new object();

	private readonly List<Line> _mem = new List<Line>();

	private readonly List<Line> _pending = new List<Line>();

	private bool _rewrite;

	private int _newSinceFlush;

	private readonly SemaphoreSlim _ioGate = new SemaphoreSlim(1, 1);

	private readonly SemaphoreSlim _sendGate = new SemaphoreSlim(1, 1);

	private readonly TaskCompletionSource _loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

	private Timer? _timer;

	private volatile bool _stopped;

	private volatile bool _loadDone;

	private bool _discardDisk;

	private int _failures;

	private DateTime _retryAtUtc = DateTime.MinValue;

	private string? _tkToken;

	private string? _tkValue;

	public static RecEventQueue? Current { get; private set; }

	private static string QueuePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "rec_queue.jsonl");

	public static RecEventQueue Init(SupabaseClient supabase)
	{
		lock (InitLock)
		{
			if (Current != null)
			{
				return Current;
			}
			RecEventQueue? recEventQueue = (Current = new RecEventQueue(supabase));
			recEventQueue.Start();
			return recEventQueue;
		}
	}

	private RecEventQueue(SupabaseClient supabase)
	{
		_supabase = supabase;
	}

	private void Start()
	{
		Task.Run(async () =>
		{
			try
			{
				await LoadAsync();
			}
			catch (Exception)
			{
			}
			finally
			{
				_loaded.TrySetResult();
			}
			await FlushAsync();
		});
		_timer = new Timer((object? _) =>
		{
			_ = FlushAsync();
		}, null, Interval, Interval);
	}

	public void EnqueueEvent(JsonElement ev)
	{
		Enqueue(ev, slate: false);
	}

	public void EnqueueSlate(JsonElement sl)
	{
		Enqueue(sl, slate: true);
	}

	private void Enqueue(JsonElement el, bool slate)
	{
		if (_stopped || el.ValueKind != JsonValueKind.Object)
		{
			return;
		}
		string text = CurrentTk();
		if (text == null)
		{
			return;
		}
		string text2;
		try
		{
			text2 = JsonSerializer.Serialize(el);
		}
		catch
		{
			return;
		}
		if (text2.Length > (slate ? 32768 : 8192))
		{
			return;
		}
		DateTime utcNow = DateTime.UtcNow;
		DateTime ageUtc = utcNow;
		if (!slate && el.TryGetProperty("t", out var value) && value.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var result))
		{
			ageUtc = result.UtcDateTime;
		}
		Line item = new Line
		{
			Tk = text,
			Slate = slate,
			Inner = text2,
			WrittenUtc = utcNow,
			AgeUtc = ageUtc
		};
		bool flag;
		lock (_sync)
		{
			_mem.Add(item);
			_pending.Add(item);
			if (_mem.Count > 5000)
			{
				_mem.RemoveRange(0, _mem.Count - 4800);
				_rewrite = true;
			}
			if (!slate)
			{
				_newSinceFlush++;
			}
			flag = _newSinceFlush >= 50;
		}
		Task.Run((Func<Task?>)PersistAsync);
		if (flag)
		{
			FlushAsync();
		}
	}

	private async Task LoadAsync()
	{
		await _ioGate.WaitAsync();
		try
		{
			string queuePath = QueuePath;
			List<Line> loaded = new List<Line>();
			bool dropped = false;
			if (File.Exists(queuePath))
			{
				DateTime cutoff = DateTime.UtcNow - MaxAge;
				string[] array = await File.ReadAllLinesAsync(queuePath, Encoding.UTF8);
				foreach (string text in array)
				{
					Line line = ParseLine(text);
					if (line == null || line.AgeUtc < cutoff)
					{
						if (text.Length > 0)
						{
							dropped = true;
						}
					}
					else
					{
						loaded.Add(line);
					}
				}
			}
			lock (_sync)
			{
				if (_discardDisk)
				{
					loaded.Clear();
					dropped = true;
					_discardDisk = false;
				}
				_mem.InsertRange(0, loaded);
				if (_mem.Count > 5000)
				{
					_mem.RemoveRange(0, _mem.Count - 4800);
					dropped = true;
				}
				if (dropped)
				{
					_rewrite = true;
				}
			}
		}
		finally
		{
			_loadDone = true;
			_ioGate.Release();
		}
		await PersistAsync();
	}

	private static Line? ParseLine(string raw)
	{
		if (string.IsNullOrWhiteSpace(raw))
		{
			return null;
		}
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(raw);
			JsonElement rootElement = jsonDocument.RootElement;
			if (!rootElement.TryGetProperty("tk", out var value) || value.ValueKind != JsonValueKind.String)
			{
				return null;
			}
			bool flag = rootElement.TryGetProperty("sl", out var value2);
			if (!flag && !rootElement.TryGetProperty("ev", out value2))
			{
				return null;
			}
			if (value2.ValueKind != JsonValueKind.Object)
			{
				return null;
			}
			DateTime dateTime = DateTime.UtcNow;
			if (rootElement.TryGetProperty("at", out var value3) && value3.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(value3.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var result))
			{
				dateTime = result.UtcDateTime;
			}
			DateTime ageUtc = dateTime;
			if (!flag && value2.TryGetProperty("t", out var value4) && value4.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(value4.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var result2))
			{
				ageUtc = result2.UtcDateTime;
			}
			return new Line
			{
				Tk = value.GetString(),
				Slate = flag,
				Inner = JsonSerializer.Serialize(value2),
				WrittenUtc = dateTime,
				AgeUtc = ageUtc
			};
		}
		catch
		{
			return null;
		}
	}

	private async Task PersistAsync()
	{
		if (!_loadDone)
		{
			return;
		}
		await _ioGate.WaitAsync();
		try
		{
			bool rewrite;
			List<Line> list;
			lock (_sync)
			{
				rewrite = _rewrite;
				if (rewrite)
				{
					list = _mem.ToList();
					_pending.Clear();
					_rewrite = false;
				}
				else
				{
					if (_pending.Count == 0)
					{
						return;
					}
					list = _pending.ToList();
					_pending.Clear();
				}
			}
			string path = QueuePath;
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			StringBuilder stringBuilder = new StringBuilder(list.Count * 256);
			foreach (Line item in list)
			{
				stringBuilder.Append(item.ToJsonl()).Append('\n');
			}
			UTF8Encoding uTF8Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
			try
			{
				if (rewrite)
				{
					if (list.Count == 0)
					{
						if (File.Exists(path))
						{
							File.Delete(path);
						}
						return;
					}
					string tmp = path + ".tmp";
					await File.WriteAllTextAsync(tmp, stringBuilder.ToString(), uTF8Encoding);
					File.Move(tmp, path, overwrite: true);
				}
				else
				{
					await using FileStream fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
					byte[] bytes = uTF8Encoding.GetBytes(stringBuilder.ToString());
					await fs.WriteAsync(bytes);
				}
			}
			catch (Exception)
			{
				lock (_sync)
				{
					_rewrite = true;
				}
			}
		}
		finally
		{
			_ioGate.Release();
		}
	}

	public async Task FlushAsync()
	{
		if (_stopped || !(await _sendGate.WaitAsync(0)))
		{
			return;
		}
		try
		{
			await FlushCoreAsync(ignoreBackoff: false, CancellationToken.None);
		}
		catch (Exception)
		{
		}
		finally
		{
			_sendGate.Release();
		}
	}

	public void FlushOnExit(TimeSpan timeout)
	{
		_stopped = true;
		try
		{
			_timer?.Dispose();
		}
		catch
		{
		}
		try
		{
			CancellationTokenSource cts = new CancellationTokenSource(timeout);
			try
			{
				Task.Run(async () =>
				{
					await _loaded.Task.WaitAsync(cts.Token);
					await PersistAsync();
					if (!(await _sendGate.WaitAsync(0, cts.Token)))
					{
						return;
					}
					try
					{
						await FlushCoreAsync(ignoreBackoff: false, cts.Token);
					}
					finally
					{
						_sendGate.Release();
					}
				}).Wait(timeout);
			}
			finally
			{
				if (cts != null)
				{
					((IDisposable)cts).Dispose();
				}
			}
		}
		catch (Exception)
		{
		}
	}

	public async Task FlushAndClearAsync(TimeSpan timeout)
	{
		using CancellationTokenSource cts = new CancellationTokenSource(timeout);
		try
		{
			await _sendGate.WaitAsync(cts.Token);
			try
			{
				await FlushCoreAsync(ignoreBackoff: true, cts.Token);
			}
			catch (Exception)
			{
			}
			finally
			{
				_sendGate.Release();
			}
		}
		catch (Exception)
		{
		}
		lock (_sync)
		{
			if (!_loadDone)
			{
				_discardDisk = true;
			}
			_mem.Clear();
			_pending.Clear();
			_rewrite = true;
			_newSinceFlush = 0;
			_failures = 0;
			_retryAtUtc = DateTime.MinValue;
		}
		await PersistAsync();
	}

	private async Task FlushCoreAsync(bool ignoreBackoff, CancellationToken ct)
	{
		await _loaded.Task.WaitAsync(ct);
		for (int round = 0; round < 5; round++)
		{
			ct.ThrowIfCancellationRequested();
			string userSessionToken = SupabaseClient.UserSessionToken;
			if (string.IsNullOrEmpty(userSessionToken))
			{
				break;
			}
			string tk = TkOf(userSessionToken);
			if (!ignoreBackoff && DateTime.UtcNow < _retryAtUtc)
			{
				break;
			}
			List<Line> batch = TakeBatch(tk);
			if (round == 0)
			{
				lock (_sync)
				{
					_newSinceFlush = 0;
				}
			}
			if (batch.Count == 0)
			{
				break;
			}
			if ((uint)(await SendAsync(userSessionToken, batch, ct)) <= 1u)
			{
				Remove(batch);
				_failures = 0;
				_retryAtUtc = DateTime.MinValue;
				await PersistAsync();
				continue;
			}
			_failures++;
			TimeSpan timeSpan = TimeSpan.FromTicks(Math.Min(BackoffMax.Ticks, BackoffMin.Ticks * (1L << Math.Min(_failures - 1, 16))));
			_retryAtUtc = DateTime.UtcNow + timeSpan;
			break;
		}
	}

	private List<Line> TakeBatch(string tk)
	{
		List<Line> list = new List<Line>();
		lock (_sync)
		{
			DateTime cutoff = DateTime.UtcNow - MaxAge;
			if (_mem.RemoveAll((Line l) => l.AgeUtc < cutoff) > 0)
			{
				_rewrite = true;
			}
			int num = 0;
			int num2 = 0;
			int num3 = 0;
			foreach (Line item in _mem)
			{
				if (string.Equals(item.Tk, tk, StringComparison.Ordinal) && !(item.Slate ? (num2 >= 20) : (num >= 200)))
				{
					if (num3 + item.Inner.Length + 1 > 57344)
					{
						break;
					}
					list.Add(item);
					num3 += item.Inner.Length + 1;
					if (item.Slate)
					{
						num2++;
					}
					else
					{
						num++;
					}
					if (num >= 200 && num2 >= 20)
					{
						break;
					}
				}
			}
		}
		return list;
	}

	private void Remove(List<Line> batch)
	{
		HashSet<Line> hashSet = new HashSet<Line>(batch, ReferenceEqualityComparer.Instance);
		lock (_sync)
		{
			_mem.RemoveAll(hashSet.Contains);
			_pending.RemoveAll(hashSet.Contains);
			_rewrite = true;
		}
	}

	private async Task<SendOutcome> SendAsync(string token, List<Line> batch, CancellationToken ct)
	{
		JsonElement p_events;
		JsonElement p_slates;
		try
		{
			p_events = ParseArray(batch.Where((Line l) => !l.Slate));
			p_slates = ParseArray(batch.Where((Line l) => l.Slate));
		}
		catch (Exception)
		{
			return SendOutcome.Dropped;
		}
		try
		{
			if (await _supabase.RpcJsonAsync("rec_ingest_secure", new
			{
				p_token = token,
				p_events = p_events,
				p_slates = p_slates
			}, ct) is JsonObject jsonObject)
			{
				bool value = default;
				if ((jsonObject["ok"] is JsonValue jsonValue && jsonValue.TryGetValue<bool>(out value)) & value)
				{
					return SendOutcome.Sent;
				}
				if (((jsonObject["error"] is JsonValue jsonValue2 && jsonValue2.TryGetValue<string>(out string value2)) ? value2 : null) == "batch")
				{
					return SendOutcome.Dropped;
				}
				return SendOutcome.Retry;
			}
			return SendOutcome.Retry;
		}
		catch (SupabaseException ex2) when (((Func<bool>)delegate
		{
			// Could not convert BlockContainer to single expression
			bool result = default;
			switch (ex2.StatusCode)
			{
			case 400:
			case 413:
				result = true;
				break;
			default:
				result = false;
				break;
			}
			return result;
		}).Invoke())
		{
			return SendOutcome.Dropped;
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception)
		{
			return SendOutcome.Retry;
		}
	}

	private static JsonElement ParseArray(IEnumerable<Line> lines)
	{
		StringBuilder stringBuilder = new StringBuilder("[");
		bool flag = true;
		foreach (Line line in lines)
		{
			if (!flag)
			{
				stringBuilder.Append(',');
			}
			stringBuilder.Append(line.Inner);
			flag = false;
		}
		stringBuilder.Append(']');
		using JsonDocument jsonDocument = JsonDocument.Parse(stringBuilder.ToString());
		return jsonDocument.RootElement.Clone();
	}

	private string? CurrentTk()
	{
		string userSessionToken = SupabaseClient.UserSessionToken;
		if (!string.IsNullOrEmpty(userSessionToken))
		{
			return TkOf(userSessionToken);
		}
		return null;
	}

	private string TkOf(string token)
	{
		lock (_sync)
		{
			if (_tkValue != null && string.Equals(_tkToken, token, StringComparison.Ordinal))
			{
				return _tkValue;
			}
		}
		string text = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).Substring(0, 16).ToLowerInvariant();
		lock (_sync)
		{
			_tkToken = token;
			_tkValue = text;
			return text;
		}
	}

	internal static string IsoUtc(DateTime utc)
	{
		return utc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
	}
}
