using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Core.Native;

public sealed class MgCoreWorkerClient : IMgCoreBackend, IDisposable
{
	private sealed class LoadRefused(MgCoreUnavailable reason, string message, string? sha) : Exception(message)
	{
		public MgCoreUnavailable Reason { get; } = reason;

		public string? Sha { get; } = sha;
	}

	private sealed class WorkerUnavailableException : Exception
	{
		public WorkerUnavailableException(string message)
			: base(message)
		{
		}
	}

	private sealed class Pending(ulong id, string op, string args, IProgress<MgCoreProgress>? progress)
	{
		public readonly ulong Id = id;

		public readonly string Op = op;

		public string Args = args;

		public readonly IProgress<MgCoreProgress>? Progress = progress;

		public readonly TaskCompletionSource<MgCoreResult> Tcs = new TaskCompletionSource<MgCoreResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		public readonly TaskCompletionSource<Worker?> Sent = new TaskCompletionSource<Worker>(TaskCreationOptions.RunContinuationsAsynchronously);

		public volatile Worker? W;

		public volatile bool CancelRequested;

		public volatile bool TimedOut;

		public Timer? Deadline;

		public Timer? Grace;

		public string? UserHandle;

		public bool Internal;

		public int Completed;
	}

	private sealed class Feeding(Worker w)
	{
		public readonly Worker W = w;

		public readonly TaskCompletionSource<(int Rc, string? Error)> Tcs = new TaskCompletionSource<(int, string)>(TaskCreationOptions.RunContinuationsAsynchronously);
	}

	private sealed class OpenHandle(string openArgs, string current, int generation)
	{
		public readonly string OpenArgs = openArgs;

		public string Current = current;

		public int Generation = generation;

		public readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);
	}

	private sealed record InternalResult(bool Ok, JsonElement Result, MgCoreError? Error, int Generation);

	private sealed class Worker
	{
		private readonly MgCoreWorkerClient _owner;

		private readonly AnonymousPipeServerStream _toWorker;

		private readonly AnonymousPipeServerStream _fromWorker;

		private readonly Queue<string> _tail = new Queue<string>();

		private readonly ManualResetEventSlim _readerDone = new ManualResetEventSlim();

		private int _forwarded;

		public readonly Process Process;

		public readonly int Pid;

		public readonly int Generation;

		public readonly SafeWire Wire;

		public readonly TaskCompletionSource<MgCoreFrame?> Loaded = new TaskCompletionSource<MgCoreFrame>(TaskCreationOptions.RunContinuationsAsynchronously);

		public MgCoreWorkerJob? Job;

		public volatile bool Dead;

		public bool Intentional;

		public string? KillReason;

		public int? ExitCode;

		public long PeakMemory;

		public bool OutOfMemory;

		public Worker(MgCoreWorkerClient owner, Process p, AnonymousPipeServerStream toWorker, AnonymousPipeServerStream fromWorker, int generation)
		{
			_owner = owner;
			Process = p;
			_toWorker = toWorker;
			_fromWorker = fromWorker;
			Generation = generation;
			Pid = p.Id;
			Wire = new SafeWire(new MgCoreWire(fromWorker, toWorker));
		}

		public void Begin()
		{
			Process.ErrorDataReceived += (object _, DataReceivedEventArgs e) =>
			{
				Tail(e.Data);
			};
			Process.OutputDataReceived += (object _, DataReceivedEventArgs e) =>
			{
				Tail(e.Data);
			};
			Process.EnableRaisingEvents = true;
			Process.Exited += (object? _, EventArgs _) =>
			{
				_readerDone.Wait(2000);
				_owner.OnWorkerDied(this, null);
			};
			try
			{
				Process.BeginErrorReadLine();
				Process.BeginOutputReadLine();
			}
			catch
			{
			}
			Thread thread = new Thread(ReadLoop);
			thread.IsBackground = true;
			thread.Name = $"MiamiCore {Pid} read";
			thread.Start();
			try
			{
				if (Process.HasExited)
				{
					_owner.OnWorkerDied(this, null);
				}
			}
			catch
			{
			}
		}

		private void ReadLoop()
		{
			string text = null;
			try
			{
				while (true)
				{
					MgCoreFrame mgCoreFrame = Wire.Inner.Receive();
					if (mgCoreFrame == null)
					{
						break;
					}
					try
					{
						_owner.Dispatch(this, mgCoreFrame);
					}
					catch (Exception ex)
					{
						mgCoreFrame.Dispose();
						_owner.Emit("[MiamiCore] кадр «" + mgCoreFrame.Type + "»: " + ex.Message);
					}
				}
				text = "канал исполнителя закрыт";
			}
			catch (Exception ex2)
			{
				text = "канал исполнителя: " + ex2.GetType().Name + ": " + ex2.Message;
			}
			_readerDone.Set();
			_owner.OnWorkerDied(this, text);
		}

		private void Tail(string? line)
		{
			if (string.IsNullOrWhiteSpace(line))
			{
				return;
			}
			lock (_tail)
			{
				_tail.Enqueue((line.Length > 300) ? line.Substring(0, 300) : line);
				while (_tail.Count > 12)
				{
					_tail.Dequeue();
				}
			}
			if (Interlocked.Increment(ref _forwarded) <= 200)
			{
				_owner.Emit($"[MiamiCore {Pid}] {line}");
			}
		}

		public string TailText()
		{
			lock (_tail)
			{
				return (_tail.Count == 0) ? "" : ("; вывод: " + string.Join(" | ", _tail.TakeLast(3)));
			}
		}

		public void Classify()
		{
			try
			{
				if (Process.HasExited)
				{
					ExitCode = Process.ExitCode;
				}
			}
			catch
			{
			}
			MgCoreWorkerJob job = Job;
			if (job != null)
			{
				PeakMemory = job.PeakProcessMemory;
				OutOfMemory = job.Limit > 0 && (job.MemoryLimitHit || PeakMemory >= job.Limit - 67108864);
			}
		}

		public string DeathText()
		{
			string killReason = KillReason;
			if (killReason != null)
			{
				return "исполнитель ядра остановлен: " + killReason;
			}
			int? exitCode = ExitCode;
			string text;
			if (exitCode.HasValue)
			{
				int valueOrDefault = exitCode.GetValueOrDefault();
				text = $"код выхода 0x{valueOrDefault:X8}";
			}
			else
			{
				text = "код выхода неизвестен";
			}
			string value = text;
			if (OutOfMemory)
			{
				MgCoreWorkerJob job = Job;
				if (job != null)
				{
					return $"ядру не хватило памяти (потолок {Mb(job.Limit)}, пик {Mb(PeakMemory)}), исполнитель ядра завершён, {value}";
				}
			}
			if (ExitCode != -1)
			{
				return $"исполнитель ядра (pid {Pid}) упал, {value}";
			}
			return $"исполнитель ядра (pid {Pid}) завершён снаружи, {value}";
		}

		public void CloseInput()
		{
			try
			{
				_toWorker.Dispose();
			}
			catch
			{
			}
		}

		public void Close()
		{
			try
			{
				_toWorker.Dispose();
			}
			catch
			{
			}
			try
			{
				_fromWorker.Dispose();
			}
			catch
			{
			}
			try
			{
				Job?.Dispose();
			}
			catch
			{
			}
			try
			{
				Process.Dispose();
			}
			catch
			{
			}
		}
	}

	private sealed class SafeWire(MgCoreWire inner)
	{
		public MgCoreWire Inner { get; } = inner;

		public bool TrySend(Action<Utf8JsonWriter> header, ReadOnlySpan<byte> blob = default(ReadOnlySpan<byte>))
		{
			try
			{
				Inner.Send(header, blob);
				return true;
			}
			catch
			{
				return false;
			}
		}
	}

	private static readonly object SpawnLock = new object();

	private readonly MgCoreWorkerOptions _o;

	private readonly long _memoryLimit;

	private readonly ConcurrentDictionary<ulong, Pending> _pending = new ConcurrentDictionary<ulong, Pending>();

	private readonly ConcurrentDictionary<ulong, Feeding> _feeds = new ConcurrentDictionary<ulong, Feeding>();

	private readonly ConcurrentDictionary<string, OpenHandle> _handles = new ConcurrentDictionary<string, OpenHandle>(StringComparer.Ordinal);

	private readonly SemaphoreSlim _spawnGate = new SemaphoreSlim(1, 1);

	private readonly object _gate = new object();

	private readonly List<DateTime> _crashes = new List<DateTime>();

	private readonly Timer _idleTimer;

	private Worker? _w;

	private int _generation;

	private long _nextId;

	private long _nextRq;

	private DateTime _unavailableUntil;

	private string _unavailableReason = "";

	private bool _disposed;

	private volatile string _lastError = "";

	private string? _actualSha;

	private long _nextHandle;

	public string Version { get; private set; } = "";

	public string Path { get; private set; }

	public bool OutOfProcess => true;

	public bool SupportsFeed { get; private set; }

	public long MemoryLimit => _memoryLimit;

	public int? WorkerProcessId
	{
		get
		{
			Worker w = _w;
			if (w == null || w.Dead)
			{
				return null;
			}
			return w.Pid;
		}
	}

	public int Generation => Volatile.Read(in _generation);

	public bool Unavailable
	{
		get
		{
			lock (_gate)
			{
				return _disposed || DateTime.UtcNow < _unavailableUntil;
			}
		}
	}

	public string UnavailableReason
	{
		get
		{
			lock (_gate)
			{
				return _disposed ? "исполнитель закрыт" : _unavailableReason;
			}
		}
	}

	private int LiveGeneration
	{
		get
		{
			Worker w = _w;
			if (w == null || w.Dead)
			{
				return -1;
			}
			return w.Generation;
		}
	}

	public static event Action<string>? Log;

	private MgCoreWorkerClient(MgCoreWorkerOptions o)
	{
		_o = o;
		_memoryLimit = o.ResolveMemoryLimit();
		_idleTimer = new Timer((object? _) =>
		{
			OnIdle();
		}, null, -1, -1);
		Path = (o.FakeCore ? "fake" : SafeFullPath(o.DllPath));
	}

	public static MgCoreLoadResult TryStart(MgCoreWorkerOptions options)
	{
		MgCoreWorkerClient mgCoreWorkerClient = new MgCoreWorkerClient(options);
		try
		{
			Task.Run((Func<Task<Worker>?>)mgCoreWorkerClient.EnsureWorkerAsync).GetAwaiter().GetResult();
			return new MgCoreLoadResult
			{
				Core = new MgCore(mgCoreWorkerClient),
				Reason = MgCoreUnavailable.None,
				Message = mgCoreWorkerClient.Version,
				ActualSha256 = mgCoreWorkerClient._actualSha
			};
		}
		catch (LoadRefused loadRefused)
		{
			mgCoreWorkerClient.Dispose();
			return new MgCoreLoadResult
			{
				Reason = loadRefused.Reason,
				Message = loadRefused.Message,
				ActualSha256 = loadRefused.Sha
			};
		}
		catch (Exception ex)
		{
			mgCoreWorkerClient.Dispose();
			return new MgCoreLoadResult
			{
				Reason = MgCoreUnavailable.WorkerUnavailable,
				Message = ex.Message
			};
		}
	}

	private async Task<Worker> EnsureWorkerAsync()
	{
		Worker w = _w;
		if (w != null && !w.Dead)
		{
			return w;
		}
		await _spawnGate.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			w = _w;
			if (w != null && !w.Dead)
			{
				return w;
			}
			lock (_gate)
			{
				if (_disposed)
				{
					throw new WorkerUnavailableException("исполнитель ядра закрыт");
				}
				if (DateTime.UtcNow < _unavailableUntil)
				{
					throw new WorkerUnavailableException(_unavailableReason);
				}
			}
			w = Spawn();
			lock (_gate)
			{
				if (_disposed)
				{
					Kill(w, "клиент закрыт", intentional: true);
					throw new WorkerUnavailableException("исполнитель ядра закрыт");
				}
				_w = w;
			}
			return w;
		}
		finally
		{
			_spawnGate.Release();
		}
	}

	private Worker Spawn()
	{
		string workerExe = _o.WorkerExe;
		if (string.IsNullOrWhiteSpace(workerExe) || !File.Exists(workerExe))
		{
			throw new WorkerUnavailableException("нет исполнителя " + workerExe);
		}
		AnonymousPipeServerStream anonymousPipeServerStream = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.Inheritable);
		AnonymousPipeServerStream anonymousPipeServerStream2 = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);
		ProcessStartInfo processStartInfo = new ProcessStartInfo(workerExe)
		{
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardError = true,
			RedirectStandardOutput = true,
			StandardErrorEncoding = Encoding.UTF8,
			StandardOutputEncoding = Encoding.UTF8,
			WorkingDirectory = (global::System.IO.Path.GetDirectoryName(global::System.IO.Path.GetFullPath(workerExe)) ?? "")
		};
		processStartInfo.ArgumentList.Add("--in");
		processStartInfo.ArgumentList.Add(anonymousPipeServerStream.GetClientHandleAsString());
		processStartInfo.ArgumentList.Add("--out");
		processStartInfo.ArgumentList.Add(anonymousPipeServerStream2.GetClientHandleAsString());
		processStartInfo.ArgumentList.Add("--parent");
		processStartInfo.ArgumentList.Add(Environment.ProcessId.ToString());
		if (_o.FakeCore)
		{
			processStartInfo.ArgumentList.Add("--fake-core");
		}
		Process process;
		try
		{
			lock (SpawnLock)
			{
				process = Process.Start(processStartInfo) ?? throw new WorkerUnavailableException("Process.Start вернул null");
				anonymousPipeServerStream.DisposeLocalCopyOfClientHandle();
				anonymousPipeServerStream2.DisposeLocalCopyOfClientHandle();
			}
		}
		catch (Exception ex) when (!(ex is WorkerUnavailableException))
		{
			anonymousPipeServerStream.Dispose();
			anonymousPipeServerStream2.Dispose();
			throw new WorkerUnavailableException("исполнитель не запустился: " + ex.GetType().Name + ": " + ex.Message);
		}
		Worker worker = new Worker(this, process, anonymousPipeServerStream, anonymousPipeServerStream2, Interlocked.Increment(ref _generation));
		try
		{
			worker.Job = MgCoreWorkerJob.Attach(process.Handle, _memoryLimit);
		}
		catch (Exception ex2)
		{
			Emit("[MiamiCore] задание Windows не создано (" + ex2.Message + "): без потолка памяти");
		}
		worker.Begin();
		worker.Wire.TrySend((Utf8JsonWriter h) =>
		{
			h.WriteString("t", "load");
			h.WriteString("path", _o.DllPath);
			if (_o.ExpectedSha256 != null)
			{
				h.WriteString("sha", _o.ExpectedSha256);
			}
			if (_o.ExpectedVersion != null)
			{
				h.WriteString("version", _o.ExpectedVersion);
			}
			h.WriteNumber("abi", 2u);
			h.WriteBoolean("env", _o.HonorEnvSwitch);
		});
		MgCoreFrame result;
		try
		{
			if (!worker.Loaded.Task.Wait(_o.StartTimeout))
			{
				Kill(worker, $"не ответил за {_o.StartTimeout.TotalSeconds:0} с после запуска", intentional: false);
				throw new WorkerUnavailableException($"исполнитель не ответил за {_o.StartTimeout.TotalSeconds:0} с");
			}
			result = worker.Loaded.Task.Result;
		}
		catch (AggregateException ex3)
		{
			throw new WorkerUnavailableException(ex3.GetBaseException().Message);
		}
		if (result == null)
		{
			throw new WorkerUnavailableException("исполнитель завершился при запуске: " + worker.DeathText());
		}
		using (result)
		{
			if (!Enum.TryParse<MgCoreUnavailable>(result.Str("reason") ?? "", out var result2))
			{
				result2 = MgCoreUnavailable.LoadFailed;
			}
			string text = result.Str("message") ?? "";
			if (result2 != MgCoreUnavailable.None)
			{
				Kill(worker, $"ядро не загрузилось: {result2}", intentional: true);
				if (Version.Length > 0)
				{
					throw new WorkerUnavailableException($"ядро не загрузилось заново: {result2}: {text}");
				}
				throw new LoadRefused(result2, text, result.Str("sha"));
			}
			string text2 = result.Str("version") ?? "";
			if (Version.Length > 0 && text2 != Version)
			{
				Kill(worker, "версия ядра сменилась", intentional: true);
				throw new WorkerUnavailableException($"версия ядра сменилась: была «{Version}», стала «{text2}»");
			}
			Version = text2;
			string text3 = result.Str("path");
			if (text3 != null && text3.Length > 0)
			{
				Path = text3;
			}
			SupportsFeed = result.Bool("feed");
			if (_actualSha == null)
			{
				_actualSha = result.Str("sha");
			}
		}
		Emit($"[MiamiCore] запущен pid {worker.Pid} (#{worker.Generation}), {Version}, потолок памяти {Mb(_memoryLimit)}");
		return worker;
	}

	public MgCoreJob Start(MgCore owner, string op, string argsJson, IProgress<MgCoreProgress>? progress)
	{
		Pending pj = new Pending((ulong)Interlocked.Increment(ref _nextId), op, argsJson, progress);
		lock (_gate)
		{
			_pending[pj.Id] = pj;
			_idleTimer.Change(-1, -1);
		}
		Task.Run(() => DriveAsync(pj));
		return new MgCoreJob(owner, pj.Id, pj.Tcs.Task);
	}

	private async Task DriveAsync(Pending pj)
	{
		try
		{
			string text = FindHandle(pj.Args);
			if (text != null && _handles.TryGetValue(text, out OpenHandle value))
			{
				pj.UserHandle = text;
				if (pj.Op == "index.close" && value.Generation != LiveGeneration)
				{
					_handles.TryRemove(text, out OpenHandle _);
					Complete(pj, MgCoreResult.Parse(0, "{\"ok\":true,\"result\":{\"closed\":true,\"stale\":true}}"));
					return;
				}
				string text2 = await CurrentHandleAsync(text, value).ConfigureAwait(continueOnCapturedContext: false);
				if (text2 == null)
				{
					Complete(pj, MgCoreResult.Failure(110, "core.worker_crashed", "описатель индекса пропал вместе с прежним исполнителем и не переоткрылся", "", "worker"));
					return;
				}
				pj.Args = WithHandle(pj.Args, text2);
			}
			Worker worker = await EnsureWorkerAsync().ConfigureAwait(continueOnCapturedContext: false);
			if (pj.CancelRequested && !pj.TimedOut)
			{
				Complete(pj, MgCoreResult.Failure(7, "core.cancelled", "«" + pj.Op + "» отменено до запуска"));
				return;
			}
			pj.W = worker;
			if (worker.Dead)
			{
				Complete(pj, DeathResult(pj, worker));
				return;
			}
			if (_o.JobTimeout != Timeout.InfiniteTimeSpan && _o.JobTimeout > TimeSpan.Zero)
			{
				pj.Deadline = new Timer((object? _) =>
				{
					OnDeadline(pj);
				}, null, _o.JobTimeout, Timeout.InfiniteTimeSpan);
			}
			byte[] bytes = Encoding.UTF8.GetBytes(pj.Args);
			bool progress = pj.Progress != null;
			bool blocking = pj.Progress is IMgCoreBlockingProgress;
			if (!worker.Wire.TrySend((Utf8JsonWriter h) =>
			{
				h.WriteString("t", "start");
				h.WriteNumber("id", pj.Id);
				h.WriteString("op", pj.Op);
				h.WriteBoolean("progress", progress);
				if (blocking)
				{
					h.WriteBoolean("progress_sync", value: true);
				}
			}, bytes))
			{
				OnWorkerDied(worker, "канал исполнителя закрыт");
				pj.Sent.TrySetResult(null);
				return;
			}
			pj.Sent.TrySetResult(worker);
			if (pj.CancelRequested)
			{
				SendCancel(pj, worker);
			}
		}
		catch (WorkerUnavailableException ex)
		{
			Complete(pj, MgCoreResult.Failure(111, "core.worker_unavailable", ex.Message, "", "worker"));
		}
		catch (Exception ex2)
		{
			Complete(pj, MgCoreResult.Failure(100, "core.wrapper", ex2.GetType().Name + ": " + ex2.Message));
		}
		finally
		{
			pj.Sent.TrySetResult(null);
		}
	}

	private async Task<string?> CurrentHandleAsync(string user, OpenHandle oh)
	{
		await oh.Gate.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			Worker worker = await EnsureWorkerAsync().ConfigureAwait(continueOnCapturedContext: false);
			if (oh.Generation == worker.Generation)
			{
				return oh.Current;
			}
			InternalResult internalResult = await StartInternal("index.open", oh.OpenArgs).ConfigureAwait(continueOnCapturedContext: false);
			if (internalResult.Ok && internalResult.Result.ValueKind == JsonValueKind.Object && internalResult.Result.TryGetProperty("handle", out var value))
			{
				string text = value.GetString();
				if (text != null && text.Length > 0)
				{
					oh.Current = text;
					oh.Generation = internalResult.Generation;
					Emit($"[MiamiCore] описатель индекса переоткрыт в исполнителе #{oh.Generation}");
					return text;
				}
			}
			Emit($"[MiamiCore] описатель индекса не переоткрылся: {internalResult.Error}");
			return null;
		}
		finally
		{
			oh.Gate.Release();
		}
	}

	private async Task<InternalResult> StartInternal(string op, string args)
	{
		Pending pj = new Pending((ulong)Interlocked.Increment(ref _nextId), op, args, null)
		{
			Internal = true
		};
		_pending[pj.Id] = pj;
		int generation = -1;
		try
		{
			Worker worker = await EnsureWorkerAsync().ConfigureAwait(continueOnCapturedContext: false);
			generation = worker.Generation;
			pj.W = worker;
			if (worker.Dead)
			{
				Complete(pj, DeathResult(pj, worker));
			}
			else if (!worker.Wire.TrySend((Utf8JsonWriter h) =>
			{
				h.WriteString("t", "start");
				h.WriteNumber("id", pj.Id);
				h.WriteString("op", op);
				h.WriteBoolean("progress", value: false);
			}, Encoding.UTF8.GetBytes(args)))
			{
				OnWorkerDied(worker, "канал исполнителя закрыт");
			}
		}
		catch (Exception ex)
		{
			Complete(pj, MgCoreResult.Failure(111, "core.worker_unavailable", ex.Message, "", "worker"));
		}
		pj.Sent.TrySetResult(pj.W);
		MgCoreResult mgCoreResult = await pj.Tcs.Task.ConfigureAwait(continueOnCapturedContext: false);
		return new InternalResult(mgCoreResult.Ok, mgCoreResult.Result, mgCoreResult.Error, generation);
	}

	private MgCoreResult RegisterOpen(Pending pj, MgCoreResult r, Worker w)
	{
		if (r.Result.ValueKind == JsonValueKind.Object && r.Result.TryGetProperty("handle", out var value))
		{
			string text = value.GetString();
			if (text != null && text.Length > 0)
			{
				if (!(JsonNode.Parse(r.Json) is JsonObject jsonObject) || !(jsonObject["result"] is JsonObject jsonObject2))
				{
					return r;
				}
				string text2 = $"mgw-{Interlocked.Increment(ref _nextHandle)}";
				jsonObject2["handle"] = text2;
				_handles[text2] = new OpenHandle(pj.Args, text, w.Generation);
				return MgCoreResult.Parse(r.Code, jsonObject.ToJsonString());
			}
		}
		return r;
	}

	private static string? FindHandle(string args)
	{
		if (!args.Contains("\"handle\"", StringComparison.Ordinal))
		{
			return null;
		}
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(args);
			JsonElement value;
			return (jsonDocument.RootElement.ValueKind == JsonValueKind.Object && jsonDocument.RootElement.TryGetProperty("handle", out value) && value.ValueKind == JsonValueKind.String) ? value.GetString() : null;
		}
		catch (JsonException)
		{
			return null;
		}
	}

	private static string WithHandle(string args, string handle)
	{
		if (!(JsonNode.Parse(args) is JsonObject jsonObject))
		{
			return args;
		}
		if (jsonObject["handle"]?.GetValue<string>() == handle)
		{
			return args;
		}
		jsonObject["handle"] = handle;
		return jsonObject.ToJsonString();
	}

	private void Complete(Pending pj, MgCoreResult r)
	{
		if (Interlocked.Exchange(ref pj.Completed, 1) != 0)
		{
			return;
		}
		_pending.TryRemove(pj.Id, out Pending _);
		pj.Deadline?.Dispose();
		pj.Grace?.Dispose();
		pj.Sent.TrySetResult(null);
		try
		{
			if (pj.Internal || !r.Ok || !(pj.Op == "index.open"))
			{
				goto IL_008d;
			}
			Worker w = pj.W;
			if (w == null)
			{
				goto IL_008d;
			}
			r = RegisterOpen(pj, r, w);
			goto end_IL_0052;
			IL_008d:
			if (!pj.Internal && pj.Op == "index.close")
			{
				string userHandle = pj.UserHandle;
				if (userHandle != null && r.Error?.Key != "core.worker_unavailable")
				{
					_handles.TryRemove(userHandle, out OpenHandle _);
				}
			}
			end_IL_0052:;
		}
		catch
		{
		}
		pj.Tcs.TrySetResult(r);
		ArmIdle();
	}

	public bool Cancel(ulong id)
	{
		if (!_pending.TryGetValue(id, out Pending value))
		{
			return false;
		}
		RequestCancel(value);
		return true;
	}

	private void RequestCancel(Pending pj)
	{
		pj.CancelRequested = true;
		Worker w = pj.W;
		if (w != null && pj.Sent.Task.IsCompleted)
		{
			SendCancel(pj, w);
		}
	}

	private void SendCancel(Pending pj, Worker w)
	{
		w.Wire.TrySend((Utf8JsonWriter h) =>
		{
			h.WriteString("t", "cancel");
			h.WriteNumber("id", pj.Id);
		});
		lock (pj)
		{
			if (pj.Grace != null || Volatile.Read(in pj.Completed) != 0)
			{
				return;
			}
			pj.Grace = new Timer((object? _) =>
			{
				if (Volatile.Read(in pj.Completed) == 0)
				{
					Kill(w, pj.TimedOut ? $"«{pj.Op}» не уложилось в {Span(_o.JobTimeout)} и не остановилось за {Span(_o.CancelGrace)} после отмены" : $"«{pj.Op}» не остановилось за {Span(_o.CancelGrace)} после отмены", intentional: false);
				}
			}, null, _o.CancelGrace, Timeout.InfiniteTimeSpan);
		}
	}

	private void OnDeadline(Pending pj)
	{
		try
		{
			if (Volatile.Read(in pj.Completed) == 0)
			{
				pj.TimedOut = true;
				Emit($"[MiamiCore] «{pj.Op}» идёт дольше {Span(_o.JobTimeout)}: отмена");
				RequestCancel(pj);
			}
		}
		catch
		{
		}
	}

	public string LastError()
	{
		return _lastError;
	}

	public int Feed(ulong job, ulong offset, ReadOnlySpan<byte> data)
	{
		return FeedCall(job, data.ToArray(), (Utf8JsonWriter h, ulong rq) =>
		{
			h.WriteString("t", "feed");
			h.WriteNumber("id", job);
			h.WriteNumber("rq", rq);
			h.WriteNumber("offset", offset);
		});
	}

	public int FeedEnd(ulong job, uint flags)
	{
		return FeedCall(job, Array.Empty<byte>(), (Utf8JsonWriter h, ulong rq) =>
		{
			h.WriteString("t", "feed_end");
			h.WriteNumber("id", job);
			h.WriteNumber("rq", rq);
			h.WriteNumber("flags", flags);
		});
	}

	private int FeedCall(ulong job, byte[] data, Action<Utf8JsonWriter, ulong> header)
	{
		if (!_pending.TryGetValue(job, out Pending value))
		{
			return 103;
		}
		Worker result = value.Sent.Task.GetAwaiter().GetResult();
		if (result == null || result.Dead)
		{
			if (Volatile.Read(in value.Completed) == 0)
			{
				return 110;
			}
			return 103;
		}
		ulong rq = (ulong)Interlocked.Increment(ref _nextRq);
		Feeding feeding = new Feeding(result);
		_feeds[rq] = feeding;
		if (result.Dead || !result.Wire.TrySend((Utf8JsonWriter h) =>
		{
			header(h, rq);
		}, data))
		{
			_feeds.TryRemove(rq, out Feeding _);
			_lastError = "исполнитель ядра умер";
			return 110;
		}
		var (num, text) = feeding.Tcs.Task.GetAwaiter().GetResult();
		if (num != 0)
		{
			_lastError = text ?? "";
		}
		return num;
	}

	private void Dispatch(Worker w, MgCoreFrame f)
	{
		switch (f.Type)
		{
		case "loaded":
			if (!w.Loaded.TrySetResult(f))
			{
				f.Dispose();
			}
			return;
		case "progress":
		{
			if (_pending.TryGetValue(f.U64("id"), out Pending value2))
			{
				IProgress<MgCoreProgress> progress = value2.Progress;
				if (progress != null)
				{
					float fraction = ((f.H.TryGetProperty("fraction", out var value3) && value3.TryGetSingle(out var value4)) ? value4 : 0f);
					try
					{
						progress.Report(new MgCoreProgress(value2.Id, f.Str("phase") ?? "", fraction, f.Str("detail") ?? ""));
					}
					catch
					{
					}
				}
			}
			if (f.Bool("sync"))
			{
				ulong ackId = f.U64("id");
				w.Wire.TrySend((Utf8JsonWriter h) =>
				{
					h.WriteString("t", "progress_ack");
					h.WriteNumber("id", ackId);
				});
			}
			break;
		}
		case "done":
		{
			if (_pending.TryGetValue(f.U64("id"), out Pending value5))
			{
				int code = f.I32("code");
				MgCoreResult mgCoreResult = ((f.Blob.Length != 0) ? MgCoreResult.Parse(code, Encoding.UTF8.GetString(f.Blob)) : MgCoreResult.Failure(code, f.Str("key") ?? "core.unknown", f.Str("message") ?? "", "", f.Str("ecode") ?? "internal"));
				if (value5.TimedOut && !mgCoreResult.Ok && mgCoreResult.Code == 7)
				{
					mgCoreResult = MgCoreResult.Failure(101, "core.worker_timeout", $"«{value5.Op}» не уложилось в {Span(_o.JobTimeout)}: отменено", "", "worker", new Dictionary<string, string> { ["op"] = value5.Op });
				}
				Complete(value5, mgCoreResult);
			}
			break;
		}
		case "fed":
		{
			if (_feeds.TryRemove(f.U64("rq"), out Feeding value))
			{
				value.Tcs.TrySetResult((f.I32("rc"), f.Str("error")));
			}
			break;
		}
		}
		f.Dispose();
	}

	private void Kill(Worker w, string reason, bool intentional)
	{
		lock (w)
		{
			if (w.KillReason == null)
			{
				w.KillReason = reason;
			}
			w.Intentional |= intentional;
		}
		try
		{
			w.Process.Kill();
		}
		catch
		{
		}
		OnWorkerDied(w, reason);
	}

	private void OnWorkerDied(Worker w, string? why)
	{
		lock (w)
		{
			if (w.Dead)
			{
				return;
			}
			w.Dead = true;
		}
		lock (_gate)
		{
			if (_w == w)
			{
				_w = null;
			}
		}
		try
		{
			if (!w.Process.WaitForExit(3000))
			{
				try
				{
					w.Process.Kill();
				}
				catch
				{
				}
				w.Process.WaitForExit(2000);
			}
		}
		catch
		{
		}
		w.Loaded.TrySetResult(null);
		w.Classify();
		if (!w.Intentional)
		{
			lock (_gate)
			{
				DateTime now = DateTime.UtcNow;
				_crashes.Add(now);
				_crashes.RemoveAll((DateTime t) => now - t > _o.CrashWindow);
				if (_crashes.Count >= _o.MaxCrashes)
				{
					_unavailableUntil = now + _o.CrashWindow;
					_unavailableReason = $"исполнитель ядра упал {_crashes.Count} раз за {Span(_o.CrashWindow)}, последний раз: {w.DeathText()}; до {_unavailableUntil.ToLocalTime():HH:mm} - путь C#";
					_crashes.Clear();
					Emit("[MiamiCore] " + _unavailableReason);
				}
			}
		}
		Emit(w.Intentional ? $"[MiamiCore] pid {w.Pid} (#{w.Generation}) закрыт: {w.KillReason ?? why ?? "штатно"}" : ($"[MiamiCore] pid {w.Pid} (#{w.Generation}) умер: {w.DeathText()}" + ((why == null) ? "" : (" (" + why + ")")) + w.TailText()));
		foreach (Pending value2 in _pending.Values)
		{
			if (value2.W == w)
			{
				Complete(value2, DeathResult(value2, w));
			}
		}
		foreach (KeyValuePair<ulong, Feeding> feed in _feeds)
		{
			feed.Deconstruct(out var key, out var value);
			ulong key2 = key;
			Feeding feeding = value;
			if (feeding.W == w && _feeds.TryRemove(key2, out value))
			{
				feeding.Tcs.TrySetResult((110, "исполнитель ядра умер: " + w.DeathText()));
			}
		}
		w.Close();
		ArmIdle();
	}

	private MgCoreResult DeathResult(Pending pj, Worker w)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>
		{
			["op"] = pj.Op,
			["pid"] = w.Pid.ToString()
		};
		int? exitCode = w.ExitCode;
		string value;
		if (exitCode.HasValue)
		{
			int valueOrDefault = exitCode.GetValueOrDefault();
			value = $"0x{valueOrDefault:X8}";
		}
		else
		{
			value = "";
		}
		dictionary["exit_code"] = value;
		dictionary["peak_mb"] = (w.PeakMemory >> 20).ToString();
		dictionary["limit_mb"] = (_memoryLimit >> 20).ToString();
		Dictionary<string, string> ps = dictionary;
		if (pj.TimedOut)
		{
			return MgCoreResult.Failure(110, "core.worker_timeout", $"«{pj.Op}» не уложилось в {Span(_o.JobTimeout)}: исполнитель ядра остановлен ({w.DeathText()})", "", "worker", ps);
		}
		if (pj.CancelRequested)
		{
			return MgCoreResult.Failure(7, "core.cancelled", $"«{pj.Op}» отменено: исполнитель ядра остановлен ({w.DeathText()})", "", "worker", ps);
		}
		return MgCoreResult.Failure(110, w.OutOfMemory ? "core.worker_oom" : "core.worker_crashed", w.DeathText() + " посреди «" + pj.Op + "»", "", "worker", ps);
	}

	private void ArmIdle()
	{
		if (_o.IdleTimeout <= TimeSpan.Zero)
		{
			return;
		}
		lock (_gate)
		{
			if (!_disposed && _w != null && _pending.IsEmpty && _handles.IsEmpty)
			{
				_idleTimer.Change(_o.IdleTimeout, Timeout.InfiniteTimeSpan);
			}
		}
	}

	private void OnIdle()
	{
		try
		{
			Worker w;
			lock (_gate)
			{
				if (!_pending.IsEmpty || !_handles.IsEmpty)
				{
					return;
				}
				w = _w;
				if (w == null)
				{
					return;
				}
				_w = null;
				lock (w)
				{
					w.Intentional = true;
					w.KillReason = "простой " + Span(_o.IdleTimeout);
				}
			}
			w.CloseInput();
			if (!w.Process.WaitForExit(5000))
			{
				Kill(w, "не вышел после закрытия канала", intentional: true);
			}
		}
		catch
		{
		}
	}

	public void Dispose()
	{
		Worker w;
		lock (_gate)
		{
			if (_disposed)
			{
				return;
			}
			_disposed = true;
			w = _w;
			_w = null;
			_idleTimer.Change(-1, -1);
		}
		if (w != null)
		{
			Kill(w, "клиент закрыт", intentional: true);
		}
		_idleTimer.Dispose();
	}

	internal void KillWorkerForTests()
	{
		Worker w = _w;
		if (w != null)
		{
			try
			{
				w.Process.Kill();
			}
			catch
			{
			}
		}
	}

	private void Emit(string line)
	{
		try
		{
			Console.WriteLine(line);
		}
		catch
		{
		}
		Action<string> log = Log;
		if (log == null)
		{
			return;
		}
		Delegate[] invocationList = log.GetInvocationList();
		foreach (Delegate obj2 in invocationList)
		{
			try
			{
				((Action<string>)obj2)(line);
			}
			catch
			{
			}
		}
	}

	private static string Mb(long bytes)
	{
		if (bytes > 0)
		{
			return $"{bytes >> 20} МиБ";
		}
		return "нет";
	}

	private static string Span(TimeSpan t)
	{
		if (!(t == Timeout.InfiniteTimeSpan))
		{
			if (t.TotalMinutes >= 1.0)
			{
				return $"{t.TotalMinutes:0.#} мин";
			}
			return $"{t.TotalSeconds:0.#} с";
		}
		return "∞";
	}

	private static string SafeFullPath(string path)
	{
		try
		{
			return global::System.IO.Path.GetFullPath(path);
		}
		catch
		{
			return path;
		}
	}
}
