using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Native;

namespace MiamiGraphics.CoreWorker;

internal sealed class FakeCore : IMgCoreBackend
{
	private sealed class Job
	{
		public readonly CancellationTokenSource Cancel = new CancellationTokenSource();

		public readonly TaskCompletionSource<MgCoreResult> Done = new TaskCompletionSource<MgCoreResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		public long Fed;
	}

	private readonly ConcurrentDictionary<ulong, Job> _jobs = new ConcurrentDictionary<ulong, Job>();

	private readonly ConcurrentDictionary<string, byte> _handles = new ConcurrentDictionary<string, byte>();

	private long _next;

	private long _nextHandle;

	public string Version => "mg_core fake";

	public string Path => "fake";

	public bool OutOfProcess => false;

	public bool SupportsFeed => true;

	public static MgCoreLoadResult Load()
	{
		return new MgCoreLoadResult
		{
			Core = new MgCore(new FakeCore()),
			Reason = MgCoreUnavailable.None,
			Message = "mg_core fake"
		};
	}

	public string LastError()
	{
		return "";
	}

	public bool Cancel(ulong id)
	{
		if (!_jobs.TryGetValue(id, out Job value))
		{
			return false;
		}
		value.Cancel.Cancel();
		return true;
	}

	public int Feed(ulong job, ulong offset, ReadOnlySpan<byte> data)
	{
		if (!_jobs.TryGetValue(job, out Job value))
		{
			return 103;
		}
		Interlocked.Add(ref value.Fed, data.Length);
		return 0;
	}

	public int FeedEnd(ulong job, uint flags)
	{
		if (!_jobs.TryGetValue(job, out Job value))
		{
			return 103;
		}
		value.Done.TrySetResult(Ok($"{{\"bytes\":{Interlocked.Read(in value.Fed)},\"flags\":{flags}}}"));
		return 0;
	}

	public MgCoreJob Start(MgCore owner, string op, string argsJson, IProgress<MgCoreProgress>? progress)
	{
		ulong id = (ulong)Interlocked.Increment(ref _next);
		Job job = new Job();
		_jobs[id] = job;
		if (op == "test.feed")
		{
			job.Done.Task.ContinueWith((Task<MgCoreResult> t) => _jobs.TryRemove(id, out Job _), TaskScheduler.Default);
			return new MgCoreJob(owner, id, job.Done.Task);
		}
		Task<MgCoreResult> completion = Task.Run(() =>
		{
			try
			{
				return Execute(id, op, argsJson, progress, job.Cancel.Token);
			}
			catch (Exception ex)
			{
				return MgCoreResult.Failure(100, "core.panic", ex.Message);
			}
			finally
			{
				_jobs.TryRemove(id, out Job _);
			}
		});
		return new MgCoreJob(owner, id, completion);
	}

	private unsafe MgCoreResult Execute(ulong id, string op, string argsJson, IProgress<MgCoreProgress>? progress, CancellationToken ct)
	{
		using JsonDocument jsonDocument = JsonDocument.Parse(argsJson);
		JsonElement a = jsonDocument.RootElement;
		switch (op)
		{
		case "test.echo":
			return Ok(argsJson);
		case "test.pid":
			return Ok($"{{\"pid\":{Environment.ProcessId}}}");
		case "test.sleep":
		{
			int num4 = Int("ms", 1000);
			int millisecondsTimeout = Math.Max(1, Int("step", 20));
			Stopwatch stopwatch2 = Stopwatch.StartNew();
			while (stopwatch2.ElapsedMilliseconds < num4)
			{
				if (ct.IsCancellationRequested)
				{
					return Cancelled();
				}
				progress?.Report(new MgCoreProgress(id, "test.sleep", (float)stopwatch2.ElapsedMilliseconds / (float)num4, ""));
				Thread.Sleep(millisecondsTimeout);
			}
			return Ok($"{{\"slept\":{num4}}}");
		}
		case "test.steps":
		{
			int num3 = Int("n", 5);
			List<long> list2 = new List<long>();
			Stopwatch stopwatch = Stopwatch.StartNew();
			for (int j = 0; j < num3; j++)
			{
				if (ct.IsCancellationRequested)
				{
					return Cancelled();
				}
				list2.Add(stopwatch.ElapsedMilliseconds);
				progress?.Report(new MgCoreProgress(id, "test.steps", (float)(j + 1) / (float)num3, j.ToString()));
			}
			return Ok($"{{\"n\":{num3},\"ms\":{stopwatch.ElapsedMilliseconds},\"marks\":[{string.Join(",", list2)}]}}");
		}
		case "test.hang":
			Thread.Sleep(-1);
			return Ok("{}");
		case "test.crash":
			Environment.FailFast("test.crash: падение ядра по просьбе теста");
			return Ok("{}");
		case "test.alloc":
		{
			int num = Int("mb", 1024);
			List<nint> list = new List<nint>();
			for (int i = 0; i < num / 16; i++)
			{
				nint num2;
				try
				{
					num2 = Marshal.AllocHGlobal(16777216);
				}
				catch (OutOfMemoryException)
				{
					Environment.FailFast("memory allocation of 16777216 bytes failed");
					return Ok("{}");
				}
				new Span<byte>((void*)num2, 16777216).Fill(1);
				list.Add(num2);
			}
			foreach (nint item in list)
			{
				Marshal.FreeHGlobal(item);
			}
			return Ok($"{{\"mb\":{num}}}");
		}
		case "index.open":
		{
			string text2 = $"fake-{Environment.ProcessId}-{Interlocked.Increment(ref _nextHandle)}";
			_handles[text2] = 0;
			return Ok($"{{\"handle\":\"{text2}\",\"game\":{JsonSerializer.Serialize(Str("game"))}}}");
		}
		case "index.find":
		case "index.stats":
		{
			string text3 = Str("handle");
			return (text3 != null && _handles.ContainsKey(text3)) ? Ok("{\"handle\":\"" + text3 + "\",\"found\":1}") : Err(3, "InvalidData", "index.bad_handle", "нет такого описателя");
		}
		case "index.close":
		{
			string text = Str("handle");
			byte value;
			return (text != null && _handles.TryRemove(text, out value)) ? Ok("{\"closed\":true}") : Err(3, "InvalidData", "index.bad_handle", "нет такого описателя");
		}
		default:
			return Err(4, "Unsupported", "core.unknown_op", "нет операции " + op);
		}
		int Int(string name, int def)
		{
			if (!a.TryGetProperty(name, out var value2) || !value2.TryGetInt32(out var value3))
			{
				return def;
			}
			return value3;
		}
		string? Str(string name)
		{
			if (!a.TryGetProperty(name, out var value2) || value2.ValueKind != JsonValueKind.String)
			{
				return null;
			}
			return value2.GetString();
		}
	}

	private static MgCoreResult Ok(string result)
	{
		return MgCoreResult.Parse(0, "{\"ok\":true,\"result\":" + result + "}");
	}

	private static MgCoreResult Cancelled()
	{
		return Err(7, "Cancelled", "core.cancelled", "отменено");
	}

	private static MgCoreResult Err(int code, string name, string key, string message)
	{
		return MgCoreResult.Parse(code, JsonSerializer.Serialize(new
		{
			ok = false,
			error = new
			{
				code = name,
				code_num = code,
				key = key,
				message = message
			}
		}));
	}
}
