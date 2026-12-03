using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Native;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class CoreSealShadow
{
	public sealed class Ticket
	{
		internal string Dir = "";

		internal string Input = "";

		internal string Name = "";

		internal string KeysDir = "";

		internal string? Original;

		internal long Bytes;

		internal long CopyMs;
	}

	public const long MaxBytes = 67108864L;

	private static readonly object Gate = new object();

	private static string? _tripped;

	private static Task _tail = Task.CompletedTask;

	private static int _pending;

	private static bool _swept;

	private static string? _rootOverride;

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	internal const int KeepDiffsMax = 5;

	internal const long KeepDiffBytesMax = 8388608L;

	private static int _kept;

	private const uint EncOpen = 1313165391u;

	internal static TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30.0);

	internal static int MaxPending { get; set; } = 4;

	internal static string Root => _rootOverride ?? Path.Combine(Path.GetTempPath(), "mg_seal_shadow");

	public static string? TrippedBy
	{
		get
		{
			lock (Gate)
			{
				return _tripped;
			}
		}
	}

	public static string DiffsDir => Path.Combine(Path.GetDirectoryName(CoreSealShadowLog.FilePath), "core-seal-diffs");

	public static string? OffReason()
	{
		object obj = CoreSealShadowSwitch.DisabledReason();
		if (obj == null)
		{
			if (TrippedBy != null)
			{
				return "seal.tripped";
			}
			obj = null;
		}
		return (string?)obj;
	}

	public static Ticket? Before(string rpfPath, string keysDir)
	{
		try
		{
			if (OffReason() != null)
			{
				return null;
			}
			FileInfo fileInfo = new FileInfo(rpfPath);
			if (!fileInfo.Exists || IsGameRoot(fileInfo))
			{
				return null;
			}
			if (fileInfo.Length > 67108864)
			{
				Write(new SealShadowRecord
				{
					Name = fileInfo.Name,
					Bytes = fileInfo.Length,
					Result = "skipped_size"
				});
				return null;
			}
			if (Interlocked.Increment(ref _pending) > MaxPending)
			{
				Interlocked.Decrement(ref _pending);
				Write(new SealShadowRecord
				{
					Name = fileInfo.Name,
					Bytes = fileInfo.Length,
					Result = "skipped_busy"
				});
				return null;
			}
			Ticket ticket = new Ticket
			{
				Name = fileInfo.Name,
				KeysDir = keysDir,
				Bytes = fileInfo.Length
			};
			try
			{
				Stopwatch stopwatch = Stopwatch.StartNew();
				SweepOnce();
				ticket.Dir = Path.Combine(Root, Guid.NewGuid().ToString("N").Substring(0, 12));
				Directory.CreateDirectory(ticket.Dir);
				ticket.Input = Path.Combine(ticket.Dir, "in.rpf");
				File.Copy(rpfPath, ticket.Input);
				if (fileInfo.Length <= 8388608 && Volatile.Read(in _kept) < 5)
				{
					ticket.Original = Path.Combine(ticket.Dir, "orig.rpf");
					File.Copy(ticket.Input, ticket.Original);
				}
				ticket.CopyMs = stopwatch.ElapsedMilliseconds;
				return ticket;
			}
			catch (Exception ex)
			{
				Finish(ticket);
				Write(new SealShadowRecord
				{
					Name = fileInfo.Name,
					Bytes = fileInfo.Length,
					Result = "skipped_copy",
					Detail = ex.GetType().Name
				});
				return null;
			}
		}
		catch
		{
			return null;
		}
	}

	public static void After(Ticket? t, string rpfPath, bool afOk, string afVia, long afMs)
	{
		if (t == null)
		{
			return;
		}
		try
		{
			Stopwatch stopwatch = Stopwatch.StartNew();
			string afCopy = null;
			if (afOk)
			{
				afCopy = Path.Combine(t.Dir, "af.rpf");
				File.Copy(rpfPath, afCopy);
			}
			t.CopyMs += stopwatch.ElapsedMilliseconds;
			lock (Gate)
			{
				_tail = _tail.ContinueWith((Task _) => RunAsync(t, afOk, afVia, afMs, afCopy), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();
			}
		}
		catch (Exception ex)
		{
			Finish(t);
			Write(new SealShadowRecord
			{
				Name = t.Name,
				Bytes = t.Bytes,
				Result = "skipped_copy",
				AfVia = afVia,
				AfMs = afMs,
				Detail = ex.GetType().Name
			});
		}
	}

	public static void Abandon(Ticket? t)
	{
		if (t != null)
		{
			Finish(t);
		}
	}

	public static Task DrainAsync()
	{
		lock (Gate)
		{
			return _tail;
		}
	}

	private static async Task RunAsync(Ticket t, bool afOk, string afVia, long afMs, string? afCopy)
	{
		SealShadowRecord rec = new SealShadowRecord
		{
			Name = t.Name,
			Bytes = t.Bytes,
			AfVia = afVia,
			AfMs = afMs,
			AfOk = afOk,
			CopyMs = t.CopyMs
		};
		try
		{
			string text = OffReason();
			if (text != null)
			{
				rec.Result = "skipped_off";
				rec.Key = text;
				return;
			}
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				rec.Result = "core_unavailable";
				rec.Key = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
				rec.Detail = mgCoreLoadResult.Message;
				Trip(rec.Key, mgCoreLoadResult.Message);
				return;
			}
			rec.CoreVersion = CoreReduxDll.BuildOf(core);
			bool afUntouched = afOk && Compare(afCopy, t.Input) == null;
			bool inputOpen = HeaderEnc(t.Input) == 1313165391;
			Stopwatch sw = Stopwatch.StartNew();
			MgCoreResult mgCoreResult;
			using (CancellationTokenSource cts = new CancellationTokenSource(Timeout))
			{
				try
				{
					mgCoreResult = await core.RpfSeal(t.Input, t.KeysDir, t.Name, "compat", cts.Token).ConfigureAwait(continueOnCapturedContext: false);
				}
				catch (OperationCanceledException)
				{
					rec.CoreMs = sw.ElapsedMilliseconds;
					rec.Result = "timeout";
					rec.Key = "seal.timeout";
					Trip(rec.Key, $"{(int)Timeout.TotalSeconds} с");
					return;
				}
			}
			rec.CoreMs = sw.ElapsedMilliseconds;
			if (!mgCoreResult.Ok)
			{
				rec.Key = mgCoreResult.Error?.Key ?? $"core.code_{mgCoreResult.Code}";
				rec.Detail = mgCoreResult.Error?.Message;
				if (afOk)
				{
					MgCoreError error = mgCoreResult.Error;
					if ((object)error != null)
					{
						string text2 = CoreReduxInstaller.DataRefusalKey(error);
						if (text2 != null)
						{
							rec.Result = "core_refused";
							rec.Key = text2;
							return;
						}
					}
				}
				if (afOk)
				{
					rec.Result = "core_failed";
					Trip(rec.Key, rec.Detail);
				}
				else
				{
					rec.Result = "both_refused";
				}
				return;
			}
			rec.CoreChanged = Int(mgCoreResult.Result, "sealed") + Int(mgCoreResult.Result, "resealed") > 0;
			if (!afOk)
			{
				rec.Result = "af_failed";
				return;
			}
			string text3 = Compare(afCopy, t.Input);
			if (((text3 != null) & afUntouched) && !inputOpen && rec.CoreChanged == true)
			{
				rec.Result = "locked";
				rec.Key = "seal.af_untouched";
				rec.Detail = "ArchiveFix архив не тронул (вход не OPEN, запертый), ядро запечатало оглавление - известное отличие";
				return;
			}
			rec.Result = ((text3 == null) ? "equal" : "diff");
			rec.Detail = text3;
			if (text3 != null)
			{
				rec.Kept = KeepDiff(t, afCopy);
			}
		}
		catch (Exception ex2)
		{
			rec.Result = "error";
			rec.Key = "seal.mg_exception";
			rec.Detail = ex2.GetType().Name + ": " + ex2.Message;
			Trip(rec.Key, rec.Detail);
		}
		finally
		{
			Finish(t);
			Write(rec);
		}
	}

	private static string? KeepDiff(Ticket t, string afCopy)
	{
		try
		{
			if (t.Bytes > 8388608 || Interlocked.Increment(ref _kept) > 5)
			{
				return null;
			}
			string text = Path.Combine(DiffsDir, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "_" + SafeName(t.Name));
			Directory.CreateDirectory(text);
			File.Copy(afCopy, Path.Combine(text, "archivefix.rpf"));
			File.Copy(t.Input, Path.Combine(text, "core.rpf"));
			if (t.Original != null)
			{
				File.Copy(t.Original, Path.Combine(text, "input.rpf"));
			}
			return text;
		}
		catch
		{
			return null;
		}
	}

	private static string SafeName(string name)
	{
		char[] bad = Path.GetInvalidFileNameChars();
		return new string(name.Select((char ch) => (!Enumerable.Contains(bad, ch)) ? ch : '_').ToArray());
	}

	internal static string? Compare(string a, string b)
	{
		FileInfo fileInfo = new FileInfo(a);
		FileInfo fileInfo2 = new FileInfo(b);
		using FileStream fileStream = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
		using FileStream fileStream2 = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
		byte[] array = new byte[65536];
		byte[] array2 = new byte[65536];
		long num = 0L;
		while (true)
		{
			int num2 = fileStream.ReadAtLeast(array, array.Length, throwOnEndOfStream: false);
			int num3 = fileStream2.ReadAtLeast(array2, array2.Length, throwOnEndOfStream: false);
			int num4 = Math.Min(num2, num3);
			int num5 = array.AsSpan(0, num4).CommonPrefixLength(array2.AsSpan(0, num4));
			if (num5 < num4 || num2 != num3)
			{
				long num6 = num + num5;
				string value = ((num6 < 16) ? "шапка" : "дальше");
				return $"ArchiveFix {fileInfo.Length} байт, ядро {fileInfo2.Length} байт; первое расхождение 0x{num6:X} ({value})";
			}
			if (num4 == 0)
			{
				break;
			}
			num += num4;
		}
		return null;
	}

	private static uint HeaderEnc(string path)
	{
		using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
		byte[] array = new byte[16];
		return (fileStream.ReadAtLeast(array, 16, throwOnEndOfStream: false) == 16) ? BitConverter.ToUInt32(array, 12) : 0u;
	}

	private static int Int(JsonElement e, string key)
	{
		if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(key, out var value) || !value.TryGetInt32(out var value2))
		{
			return 0;
		}
		return value2;
	}

	private static bool IsGameRoot(FileInfo fi)
	{
		if (fi.Name.Equals("update.rpf", StringComparison.OrdinalIgnoreCase))
		{
			return string.Equals(fi.Directory?.Name, "update", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static void Trip(string key, string? detail)
	{
		bool flag;
		lock (Gate)
		{
			flag = _tripped == null;
			if (flag)
			{
				_tripped = key;
			}
		}
		if (flag)
		{
			try
			{
				Console.WriteLine("[MgCore] seal: теневая печать ядром выключена до конца запуска: " + key + (string.IsNullOrEmpty(detail) ? "" : (" (" + detail + ")")));
			}
			catch
			{
			}
		}
	}

	private static void Finish(Ticket t)
	{
		try
		{
			if (t.Dir.Length > 0)
			{
				Directory.Delete(t.Dir, recursive: true);
			}
		}
		catch
		{
		}
		Interlocked.Decrement(ref _pending);
	}

	private static void SweepOnce()
	{
		lock (Gate)
		{
			if (_swept)
			{
				return;
			}
			_swept = true;
		}
		try
		{
			if (!Directory.Exists(Root))
			{
				return;
			}
			string[] directories = Directory.GetDirectories(Root);
			foreach (string path in directories)
			{
				try
				{
					if (DateTime.UtcNow - Directory.GetLastWriteTimeUtc(path) > TimeSpan.FromHours(1.0))
					{
						Directory.Delete(path, recursive: true);
					}
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
	}

	private static void Write(SealShadowRecord rec)
	{
		CoreSealShadowLog.Write(rec);
	}

	internal static void ResetForTests(string? root = null, Func<MgCoreLoadResult>? load = null, int maxPending = 4)
	{
		lock (Gate)
		{
			_tripped = null;
			_swept = false;
		}
		MaxPending = maxPending;
		Interlocked.Exchange(ref _kept, 0);
		_rootOverride = root;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		Timeout = TimeSpan.FromSeconds(30.0);
	}
}
