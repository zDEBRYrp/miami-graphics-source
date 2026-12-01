using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Core.Native;

internal sealed class MgCoreNative : IMgCoreBackend
{
	private struct Api
	{
		public uint AbiVersion;

		public uint Size;

		public unsafe delegate* unmanaged<byte*, nuint, nuint> Version;

		public unsafe delegate* unmanaged<byte*, nuint, nuint> LastError;

		public unsafe delegate* unmanaged<byte*, byte*, delegate* unmanaged<ulong, byte*, float, byte*, void*, void>, void*, ulong*, int> JobStart;

		public unsafe delegate* unmanaged<ulong, int> JobCancel;

		public unsafe delegate* unmanaged<ulong, uint, void**, int> JobWait;

		public unsafe delegate* unmanaged<void*, byte*> BufferData;

		public unsafe delegate* unmanaged<void*, nuint> BufferLen;

		public unsafe delegate* unmanaged<void*, void> BufferFree;
	}

	private sealed class JobState(IProgress<MgCoreProgress>? progress)
	{
		public readonly IProgress<MgCoreProgress>? Progress = progress;
	}

	private struct FeedApi
	{
		public unsafe delegate* unmanaged<ulong, ulong, byte*, nuint, int> JobFeed;

		public unsafe delegate* unmanaged<ulong, uint, int> JobFeedEnd;
	}

	private unsafe readonly Api* _api;

	public string Version { get; }

	public string Path { get; }

	public bool OutOfProcess => false;

	private unsafe FeedApi* FeedTable
	{
		get
		{
			if (_api->Size < (uint)(sizeof(Api) + sizeof(FeedApi)))
			{
				return null;
			}
			return (FeedApi*)(_api + 1);
		}
	}

	public unsafe bool SupportsFeed => FeedTable != null;

	private unsafe MgCoreNative(Api* api, string version, string path)
	{
		_api = api;
		Version = version;
		Path = path;
	}

	public unsafe static MgCoreLoadResult TryLoad(string path, string? expectedSha256, string? expectedVersion = null, uint requestedAbi = 2u, bool honorEnvSwitch = true)
	{
		if (honorEnvSwitch && Environment.GetEnvironmentVariable("MG_CORE") == "0")
		{
			return Fail(MgCoreUnavailable.Disabled, "выключено (MG_CORE=0)");
		}
		string fullPath;
		try
		{
			fullPath = global::System.IO.Path.GetFullPath(path);
		}
		catch (Exception ex)
		{
			return Fail(MgCoreUnavailable.FileMissing, "путь «" + path + "»: " + ex.Message);
		}
		if (!File.Exists(fullPath))
		{
			return Fail(MgCoreUnavailable.FileMissing, "нет " + fullPath);
		}
		FileStream fileStream;
		try
		{
			fileStream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
		}
		catch (Exception ex2)
		{
			return Fail(MgCoreUnavailable.Unreadable, fullPath + ": " + ex2.Message);
		}
		using (fileStream)
		{
			string text = Convert.ToHexString(SHA256.HashData(fileStream)).ToLowerInvariant();
			if (expectedSha256 != null && !string.Equals(text, expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase))
			{
				return Fail(MgCoreUnavailable.HashMismatch, $"sha256 {fullPath}: ожидали {expectedSha256.Trim().ToLowerInvariant()}, получили {text}; DLL не загружена", text);
			}
			nint handle;
			try
			{
				handle = NativeLibrary.Load(fullPath);
			}
			catch (Exception ex3)
			{
				return Fail(MgCoreUnavailable.LoadFailed, fullPath + ": " + ex3.Message, text);
			}
			if (!NativeLibrary.TryGetExport(handle, "mg_core_api", out var address))
			{
				return Fail(MgCoreUnavailable.NoEntryPoint, "в " + fullPath + " нет mg_core_api", text);
			}
			Api* ptr = ((delegate* unmanaged<uint, Api*>)address)(requestedAbi);
			if (ptr == null)
			{
				return Fail(MgCoreUnavailable.AbiMismatch, $"ядро не знает ABI {requestedAbi} (обёртка ждёт {2u})", text);
			}
			if (ptr->Size < (uint)sizeof(Api))
			{
				return Fail(MgCoreUnavailable.TableTooSmall, $"таблица {ptr->Size} байт меньше ожидаемых {sizeof(Api)}", text);
			}
			string text2 = ReadString(ptr->Version);
			MgCore core = new MgCore(new MgCoreNative(ptr, text2, fullPath));
			if (expectedVersion != null && text2 != expectedVersion)
			{
				return Fail(MgCoreUnavailable.VersionMismatch, $"версия ядра «{text2}», MG ждёт «{expectedVersion}»", text);
			}
			return new MgCoreLoadResult
			{
				Core = core,
				Reason = MgCoreUnavailable.None,
				Message = text2,
				ActualSha256 = text
			};
		}
		static MgCoreLoadResult Fail(MgCoreUnavailable why, string message, string? sha = null)
		{
			return new MgCoreLoadResult
			{
				Reason = why,
				Message = message,
				ActualSha256 = sha
			};
		}
	}

	[UnmanagedCallersOnly]
	private unsafe static void OnProgress(ulong job, byte* phase, float fraction, byte* detail, void* user)
	{
		try
		{
			if (GCHandle.FromIntPtr((nint)user).Target is JobState jobState)
			{
				jobState.Progress?.Report(new MgCoreProgress(job, Utf8(phase), fraction, Utf8(detail)));
			}
		}
		catch
		{
		}
	}

	private unsafe static string Utf8(byte* s)
	{
		string text;
		if (s != null)
		{
			text = Marshal.PtrToStringUTF8((nint)s);
			if (text == null)
			{
				return "";
			}
		}
		else
		{
			text = "";
		}
		return text;
	}

	private unsafe static string ReadString(delegate* unmanaged<byte*, nuint, nuint> getter)
	{
		Span<byte> span = stackalloc byte[256];
		fixed (byte* ptr = span)
		{
			nuint num = getter(ptr, (nuint)span.Length);
			if (num <= (nuint)span.Length)
			{
				return Encoding.UTF8.GetString(span.Slice(0, (int)num));
			}
			byte[] array = new byte[(uint)num];
			fixed (byte* ptr2 = array)
			{
				getter(ptr2, (nuint)array.Length);
				return Encoding.UTF8.GetString(array);
			}
		}
	}

	public unsafe string LastError()
	{
		return ReadString(_api->LastError);
	}

	private static byte[] Z(string s)
	{
		byte[] array = new byte[Encoding.UTF8.GetByteCount(s) + 1];
		Encoding.UTF8.GetBytes(s, 0, s.Length, array, 0);
		return array;
	}

	public unsafe bool Cancel(ulong id)
	{
		return _api->JobCancel(id) == 0;
	}

	public unsafe int Feed(ulong job, ulong offset, ReadOnlySpan<byte> data)
	{
		FeedApi* feedTable = FeedTable;
		if (feedTable == null)
		{
			return 102;
		}
		fixed (byte* ptr = data)
		{
			return feedTable->JobFeed(job, offset, ptr, (nuint)data.Length);
		}
	}

	public unsafe int FeedEnd(ulong job, uint flags)
	{
		FeedApi* feedTable = FeedTable;
		if (feedTable != null)
		{
			return feedTable->JobFeedEnd(job, flags);
		}
		return 102;
	}

	private unsafe int JobStart(byte[] opZ, byte[] argsZ, bool withProgress, GCHandle handle, out ulong id)
	{
		ulong num = 0uL;
		delegate* unmanaged<ulong, byte*, float, byte*, void*, void> obj = (withProgress ? ((delegate* unmanaged<ulong, byte*, float, byte*, void*, void>)(&OnProgress)) : null);
		int result;
		fixed (byte* ptr = opZ)
		{
			fixed (byte* ptr2 = argsZ)
			{
				result = _api->JobStart(ptr, ptr2, obj, (void*)GCHandle.ToIntPtr(handle), &num);
			}
		}
		id = num;
		return result;
	}

	public MgCoreJob Start(MgCore owner, string op, string argsJson, IProgress<MgCoreProgress>? progress)
	{
		GCHandle handle = GCHandle.Alloc(new JobState(progress));
		int num = JobStart(Z(op), Z(argsJson), progress != null, handle, out var id);
		if (num != 0)
		{
			string value = LastError();
			handle.Free();
			MgCoreResult result = MgCoreResult.Failure(num, "core.job_start", $"job_start({op}) вернул {num}: {value}");
			return new MgCoreJob(owner, 0uL, Task.FromResult(result));
		}
		TaskCompletionSource<MgCoreResult> tcs = new TaskCompletionSource<MgCoreResult>(TaskCreationOptions.RunContinuationsAsynchronously);
		Thread thread = new Thread(() =>
		{
			try
			{
				tcs.SetResult(Wait(id));
			}
			catch (Exception ex)
			{
				tcs.SetResult(MgCoreResult.Failure(100, "core.wrapper", ex.Message));
			}
			finally
			{
				handle.Free();
			}
		});
		thread.IsBackground = true;
		thread.Name = $"mg_core job {id}";
		thread.Start();
		return new MgCoreJob(owner, id, tcs.Task);
	}

	private unsafe MgCoreResult Wait(ulong id)
	{
		void* ptr = null;
		int num = _api->JobWait(id, uint.MaxValue, &ptr);
		if (ptr == null)
		{
			return MgCoreResult.Failure(num, "core.no_result", $"job_wait({id}) вернул {num} без результата");
		}
		try
		{
			int byteCount = checked((int)_api->BufferLen(ptr));
			string json = Encoding.UTF8.GetString(_api->BufferData(ptr), byteCount);
			return MgCoreResult.Parse(num, json);
		}
		finally
		{
			_api->BufferFree(ptr);
		}
	}
}

