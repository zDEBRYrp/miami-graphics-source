using System;
using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Native;

namespace MiamiGraphics.CoreWorker;

internal sealed class WorkerServer(MgCoreWire wire, bool fake)
{
	private sealed class WireProgress(MgCoreWire wire, ulong id, SemaphoreSlim? ack) : IProgress<MgCoreProgress>
	{
		public void Report(MgCoreProgress p)
		{
			try
			{
				wire.Send((Utf8JsonWriter w) =>
				{
					w.WriteString("t", "progress");
					w.WriteNumber("id", id);
					w.WriteString("phase", p.Phase);
					w.WriteNumber("fraction", float.IsFinite(p.Fraction) ? p.Fraction : 0f);
					w.WriteString("detail", p.Detail);
					if (ack != null)
					{
						w.WriteBoolean("sync", value: true);
					}
				});
				ack?.Wait(TimeSpan.FromMinutes(10.0));
			}
			catch
			{
			}
		}
	}

	private readonly ConcurrentDictionary<ulong, MgCoreJob> _jobs = new ConcurrentDictionary<ulong, MgCoreJob>();

	private readonly ConcurrentDictionary<ulong, SemaphoreSlim> _acks = new ConcurrentDictionary<ulong, SemaphoreSlim>();

	private MgCore? _core;

	public int Run()
	{
		while (true)
		{
			MgCoreFrame mgCoreFrame;
			try
			{
				mgCoreFrame = wire.Receive();
			}
			catch (Exception ex)
			{
				Console.Error.WriteLine("MiamiCore: канал окна: " + ex.GetType().Name + ": " + ex.Message);
				return 4;
			}
			if (mgCoreFrame == null)
			{
				break;
			}
			using (mgCoreFrame)
			{
				try
				{
					Dispatch(mgCoreFrame);
				}
				catch (Exception ex2)
				{
					Console.Error.WriteLine($"MiamiCore: кадр «{mgCoreFrame.Type}»: {ex2.GetType().Name}: {ex2.Message}");
				}
			}
		}
		return 0;
	}

	private void Dispatch(MgCoreFrame f)
	{
		switch (f.Type)
		{
		case "load":
			Load(f);
			break;
		case "start":
			StartJob(f);
			break;
		case "cancel":
		{
			if (_jobs.TryGetValue(f.U64("id"), out MgCoreJob value2))
			{
				value2.Cancel();
			}
			if (_acks.TryGetValue(f.U64("id"), out SemaphoreSlim value3))
			{
				value3.Release();
			}
			break;
		}
		case "progress_ack":
		{
			if (_acks.TryGetValue(f.U64("id"), out SemaphoreSlim value))
			{
				value.Release();
			}
			break;
		}
		case "feed":
		{
			ulong id2 = f.U64("id");
			ulong rq2 = f.U64("rq");
			ulong offset = f.U64("offset");
			byte[] data = f.Blob;
			Task.Run(() =>
			{
				Fed(rq2, id2, (MgCore core) => core.Feed(JobId(id2), offset, data));
			});
			break;
		}
		case "feed_end":
		{
			ulong id = f.U64("id");
			ulong rq = f.U64("rq");
			uint flags = (uint)f.U64("flags");
			Task.Run(() =>
			{
				Fed(rq, id, (MgCore core) => core.FeedEnd(JobId(id), flags));
			});
			break;
		}
		default:
			Console.Error.WriteLine("MiamiCore: неизвестный кадр «" + f.Type + "»");
			break;
		}
	}

	private void Load(MgCoreFrame f)
	{
		MgCoreLoadResult r;
		if (_core != null)
		{
			r = new MgCoreLoadResult
			{
				Core = _core,
				Reason = MgCoreUnavailable.None,
				Message = _core.Version
			};
		}
		else if (fake)
		{
			r = FakeCore.Load();
		}
		else
		{
			uint requestedAbi = ((f.H.TryGetProperty("abi", out var value) && value.TryGetUInt32(out var value2)) ? value2 : 2u);
			try
			{
				r = MgCore.TryLoad(f.Str("path") ?? "", f.Str("sha"), f.Str("version"), requestedAbi, f.Bool("env"));
			}
			catch (Exception ex)
			{
				r = new MgCoreLoadResult
				{
					Reason = MgCoreUnavailable.LoadFailed,
					Message = ex.GetType().Name + ": " + ex.Message
				};
			}
		}
		if (_core == null)
		{
			_core = r.Core;
		}
		wire.Send((Utf8JsonWriter w) =>
		{
			w.WriteString("t", "loaded");
			w.WriteString("reason", r.Reason.ToString());
			w.WriteString("message", r.Message);
			if (r.ActualSha256 != null)
			{
				w.WriteString("sha", r.ActualSha256);
			}
			if (r.Core != null)
			{
				w.WriteString("version", r.Core.Version);
				w.WriteString("path", r.Core.Path);
				w.WriteBoolean("feed", r.Core.SupportsFeed);
			}
			w.WriteNumber("pid", Environment.ProcessId);
		});
	}

	private void StartJob(MgCoreFrame f)
	{
		ulong id = f.U64("id");
		string op = f.Str("op") ?? "";
		string args = ((f.Blob.Length == 0) ? "{}" : Encoding.UTF8.GetString(f.Blob));
		if (_core == null)
		{
			SendDone(id, MgCoreResult.Failure(102, "core.not_loaded", "ядро в исполнителе не загружено"));
			return;
		}
		MgCoreJob mgCoreJob;
		try
		{
			object obj;
			if (!f.Bool("progress_sync"))
			{
				obj = null;
			}
			else
			{
				SemaphoreSlim semaphoreSlim = (_acks[id] = new SemaphoreSlim(0));
				obj = semaphoreSlim;
			}
			SemaphoreSlim ack = (SemaphoreSlim)obj;
			mgCoreJob = _core.Start(op, args, f.Bool("progress") ? new WireProgress(wire, id, ack) : null);
		}
		catch (Exception ex)
		{
			SendDone(id, MgCoreResult.Failure(100, "core.wrapper", ex.GetType().Name + ": " + ex.Message));
			return;
		}
		_jobs[id] = mgCoreJob;
		mgCoreJob.Completion.ContinueWith((Task<MgCoreResult> t) =>
		{
			_jobs.TryRemove(id, out MgCoreJob _);
			_acks.TryRemove(id, out SemaphoreSlim _);
			MgCoreResult r = (t.IsCompletedSuccessfully ? t.Result : MgCoreResult.Failure(100, "core.wrapper", t.Exception?.GetBaseException().Message ?? "задание не завершилось"));
			SendDone(id, r);
		}, TaskScheduler.Default);
	}

	private ulong JobId(ulong id)
	{
		if (!_jobs.TryGetValue(id, out MgCoreJob value))
		{
			return 0uL;
		}
		return value.Id;
	}

	private void Fed(ulong rq, ulong id, Func<MgCore, int> call)
	{
		string error = null;
		int rc;
		try
		{
			if (_core == null || !_jobs.ContainsKey(id))
			{
				rc = 103;
			}
			else
			{
				rc = call(_core);
				if (rc != 0)
				{
					error = _core.LastError();
				}
			}
		}
		catch (Exception ex)
		{
			rc = 100;
			error = ex.GetType().Name + ": " + ex.Message;
		}
		try
		{
			wire.Send((Utf8JsonWriter w) =>
			{
				w.WriteString("t", "fed");
				w.WriteNumber("rq", rq);
				w.WriteNumber("rc", rc);
				if (error != null)
				{
					w.WriteString("error", error);
				}
			});
		}
		catch
		{
		}
	}

	private void SendDone(ulong id, MgCoreResult r)
	{
		try
		{
			byte[] json = ((r.Json.Length > 0) ? Encoding.UTF8.GetBytes(r.Json) : Array.Empty<byte>());
			wire.Send((Utf8JsonWriter w) =>
			{
				w.WriteString("t", "done");
				w.WriteNumber("id", id);
				w.WriteNumber("code", r.Code);
				if (json.Length == 0)
				{
					MgCoreError error = r.Error;
					if ((object)error != null)
					{
						w.WriteString("key", error.Key);
						w.WriteString("message", error.Message);
						w.WriteString("ecode", error.Code);
					}
				}
			}, json);
		}
		catch
		{
		}
	}
}
