using System;
using System.IO;
using System.Threading;

namespace MiamiGraphics.Shell.Services;

internal static class CriticalOperationGuard
{
	private sealed class Releaser : IDisposable
	{
		private int _disposed;

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _disposed, 1) == 0)
			{
				Interlocked.Decrement(ref _activeCount);
			}
		}
	}

	public const long OsSafetyMarginBytes = 2147483648L;

	private static int _activeCount;

	public static bool IsActive => Volatile.Read(in _activeCount) > 0;

	public static IDisposable Enter()
	{
		Interlocked.Increment(ref _activeCount);
		return new Releaser();
	}

	public static void EnsureSpaceAvailable(string targetPath, long requiredBytes, string? operationLabel = null)
	{
		if (requiredBytes <= 0 || string.IsNullOrWhiteSpace(targetPath))
		{
			return;
		}
		string text;
		try
		{
			text = Path.GetPathRoot(Path.GetFullPath(targetPath)) ?? string.Empty;
		}
		catch
		{
			return;
		}
		if (string.IsNullOrEmpty(text))
		{
			return;
		}
		long availableFreeSpace;
		try
		{
			DriveInfo driveInfo = new DriveInfo(text);
			if (!driveInfo.IsReady)
			{
				return;
			}
			availableFreeSpace = driveInfo.AvailableFreeSpace;
		}
		catch
		{
			return;
		}
		long num = requiredBytes + 2147483648u;
		if (availableFreeSpace >= num)
		{
			return;
		}
		throw new InsufficientDiskSpaceException(text, requiredBytes, availableFreeSpace, 2147483648L, operationLabel);
	}

	public static bool TryEnsureSpaceAvailable(string targetPath, long requiredBytes, string operationLabel, out string? error)
	{
		try
		{
			EnsureSpaceAvailable(targetPath, requiredBytes, operationLabel);
			error = null;
			return true;
		}
		catch (InsufficientDiskSpaceException ex)
		{
			error = ex.Message;
			return false;
		}
	}
}
