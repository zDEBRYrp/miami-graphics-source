using System;
using System.Buffers;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Core.System.Disk;

public static class GovernedCopy
{
	private delegate uint CopyProgressRoutine(long totalFileSize, long totalBytesTransferred, long streamSize, long streamBytesTransferred, uint streamNumber, uint callbackReason, nint sourceFile, nint destinationFile, nint data);

	public const long UnbufferedFromBytes = 268435456L;

	private const uint CopyFileFailIfExists = 1u;

	private const uint CopyFileNoBuffering = 4096u;

	private const uint ProgressContinue = 0u;

	private const uint ProgressCancel = 1u;

	private const int ErrorFileNotFound = 2;

	private const int ErrorPathNotFound = 3;

	private const int ErrorAccessDenied = 5;

	private const int ErrorRequestAborted = 1235;

	public static void CopyFile(string source, string dest, bool overwrite, string? label = null, CancellationToken ct = default(CancellationToken), DiskGovernor? governor = null)
	{
		DiskGovernor diskGovernor = governor ?? DiskGovernor.Shared;
		if (!diskGovernor.ShouldGovern || !OperatingSystem.IsWindows())
		{
			File.Copy(source, dest, overwrite);
			return;
		}
		using DiskPacer pacer = diskGovernor.Begin(new string[2] { source, dest }, label ?? Path.GetFileName(dest));
		try
		{
			CopyFileEx(source, dest, overwrite, pacer, ct);
		}
		catch (Exception ex) when ((ex is DllNotFoundException || ex is EntryPointNotFoundException) ? true : false)
		{
			File.Copy(source, dest, overwrite);
		}
	}

	public static long CopyStream(Stream source, Stream dest, DiskPacer pacer, int bufferSize = 1048576, CancellationToken ct = default(CancellationToken))
	{
		ArgumentNullException.ThrowIfNull(source, "source");
		ArgumentNullException.ThrowIfNull(dest, "dest");
		ArgumentNullException.ThrowIfNull(pacer, "pacer");
		byte[] array = ArrayPool<byte>.Shared.Rent(bufferSize);
		try
		{
			long num = 0L;
			int num2;
			while ((num2 = source.Read(array, 0, bufferSize)) > 0)
			{
				ct.ThrowIfCancellationRequested();
				dest.Write(array, 0, num2);
				num += num2;
				pacer.Pace(num2, ct);
			}
			return num;
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(array);
		}
	}

	public static async Task<long> CopyStreamAsync(Stream source, Stream dest, DiskPacer pacer, int bufferSize = 1048576, CancellationToken ct = default(CancellationToken))
	{
		ArgumentNullException.ThrowIfNull(source, "source");
		ArgumentNullException.ThrowIfNull(dest, "dest");
		ArgumentNullException.ThrowIfNull(pacer, "pacer");
		byte[] buf = ArrayPool<byte>.Shared.Rent(bufferSize);
		try
		{
			long total = 0L;
			while (true)
			{
				int num;
				int n = (num = await source.ReadAsync(buf.AsMemory(0, bufferSize), ct).ConfigureAwait(continueOnCapturedContext: false));
				if (num <= 0)
				{
					break;
				}
				await dest.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(continueOnCapturedContext: false);
				total += n;
				await pacer.PaceAsync(n, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			return total;
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(buf);
		}
	}

	private static void CopyFileEx(string source, string dest, bool overwrite, DiskPacer pacer, CancellationToken ct)
	{
		uint num = ((!overwrite) ? 1u : 0u);
		try
		{
			if (new FileInfo(source).Length >= 268435456)
			{
				num |= 0x1000;
			}
		}
		catch
		{
		}
		long done = 0L;
		bool cancelled = false;
		CopyProgressRoutine copyProgressRoutine = (long total, long transferred, long _, long _, uint _, uint _, nint _, nint _, nint _) =>
		{
			long bytes = transferred - done;
			done = transferred;
			try
			{
				if (ct.IsCancellationRequested)
				{
					cancelled = true;
					return 1u;
				}
				pacer.Pace(bytes, ct);
				return 0u;
			}
			catch (OperationCanceledException)
			{
				cancelled = true;
				return 1u;
			}
			catch
			{
				return 0u;
			}
		};
		int cancel = 0;
		bool flag = CopyFileExW(Long(source), Long(dest), copyProgressRoutine, IntPtr.Zero, ref cancel, num);
		int num2 = ((!flag) ? Marshal.GetLastWin32Error() : 0);
		GC.KeepAlive(copyProgressRoutine);
		if (flag)
		{
			return;
		}
		if (cancelled || (num2 == 1235 && ct.IsCancellationRequested))
		{
			throw new OperationCanceledException(ct);
		}
		throw ToException(num2, source, dest);
	}

	internal static Exception ToException(int err, string source, string dest)
	{
		bool flag = (uint)(err - 2) <= 1u;
		string text = ((flag && !File.Exists(source)) ? source : dest);
		string message = new Win32Exception(err).Message + " : '" + text + "'";
		return err switch
		{
			2 => (Exception)new FileNotFoundException(message, text), 
			3 => new DirectoryNotFoundException(message), 
			5 => new UnauthorizedAccessException(message), 
			_ => new IOException(message, -2147024896 | (err & 0xFFFF)), 
		};
	}

	private static string Long(string path)
	{
		string fullPath = Path.GetFullPath(path);
		if (fullPath.Length < 248 || fullPath.StartsWith("\\\\?\\", StringComparison.Ordinal))
		{
			return fullPath;
		}
		if (!fullPath.StartsWith("\\\\", StringComparison.Ordinal))
		{
			return "\\\\?\\" + fullPath;
		}
		string text = fullPath;
		return "\\\\?\\UNC\\" + text.Substring(2, text.Length - 2);
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool CopyFileExW(string existingFileName, string newFileName, CopyProgressRoutine progressRoutine, nint data, ref int cancel, uint copyFlags);
}
