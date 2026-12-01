using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace MiamiGraphics.Core.System;

public static class RollbackPoint
{
	private struct ByHandleFileInformation
	{
		public uint FileAttributes;

		public uint CreationTimeLow;

		public uint CreationTimeHigh;

		public uint LastAccessTimeLow;

		public uint LastAccessTimeHigh;

		public uint LastWriteTimeLow;

		public uint LastWriteTimeHigh;

		public uint VolumeSerialNumber;

		public uint FileSizeHigh;

		public uint FileSizeLow;

		public uint NumberOfLinks;

		public uint FileIndexHigh;

		public uint FileIndexLow;
	}

	public static async Task<bool> CreateAsync(string file, string rollbackPath, Action<int>? progressPercent, CancellationToken ct)
	{
		try
		{
			if (File.Exists(rollbackPath))
			{
				File.Delete(rollbackPath);
			}
		}
		catch
		{
		}
		if (TryHardLink(file, rollbackPath))
		{
			progressPercent?.Invoke(100);
			return true;
		}
		await BackupService.CopyLargeFileAsync(file, rollbackPath, progressPercent, ct);
		return false;
	}

	public static void Restore(string file, string rollbackPath)
	{
		if (File.Exists(rollbackPath))
		{
			if (File.Exists(file) && SameFile(file, rollbackPath))
			{
				File.Delete(rollbackPath);
			}
			else
			{
				File.Move(rollbackPath, file, overwrite: true);
			}
		}
	}

	public static async Task EnsureDetachedAsync(string file, string rollbackPath, CancellationToken ct)
	{
		if (File.Exists(rollbackPath) && File.Exists(file) && SameFile(file, rollbackPath))
		{
			File.Delete(rollbackPath);
			await BackupService.CopyLargeFileAsync(file, rollbackPath, null, ct);
		}
	}

	internal static bool TryHardLink(string existing, string link)
	{
		try
		{
			return CreateHardLink(link, existing, IntPtr.Zero);
		}
		catch
		{
			return false;
		}
	}

	public static bool SameFile(string a, string b)
	{
		(uint, ulong)? tuple = FileIdentity(a);
		if (tuple.HasValue)
		{
			(uint, ulong)? tuple2 = tuple;
			(uint, ulong)? tuple3 = FileIdentity(b);
			bool hasValue = tuple2.HasValue;
			if (hasValue != tuple3.HasValue)
			{
				return false;
			}
			if (!hasValue)
			{
				return true;
			}
			(uint, ulong) valueOrDefault = tuple2.GetValueOrDefault();
			(uint, ulong) valueOrDefault2 = tuple3.GetValueOrDefault();
			if (valueOrDefault.Item1 == valueOrDefault2.Item1)
			{
				return valueOrDefault.Item2 == valueOrDefault2.Item2;
			}
			return false;
		}
		return false;
	}

	internal static (uint Volume, ulong Index)? FileIdentity(string path)
	{
		try
		{
			using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			if (!GetFileInformationByHandle(fileStream.SafeFileHandle, out var info))
			{
				return null;
			}
			return (info.VolumeSerialNumber, ((ulong)info.FileIndexHigh << 32) | info.FileIndexLow);
		}
		catch
		{
			return null;
		}
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool CreateHardLink(string lpFileName, string lpExistingFileName, nint lpSecurityAttributes);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool GetFileInformationByHandle(SafeFileHandle hFile, out ByHandleFileInformation info);
}
