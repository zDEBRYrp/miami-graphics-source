using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.System.Disk;
using Microsoft.Win32.SafeHandles;

namespace MiamiGraphics.Core.System;

public static class LiveFileGuard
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

	public const string TempSuffix = ".mgtmp-unlink";

	private const int ChunkSize = 4194304;

	public static int LinkCount(string path)
	{
		try
		{
			if (!File.Exists(path))
			{
				return 0;
			}
			using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			ByHandleFileInformation info;
			return (int)(GetFileInformationByHandle(fileStream.SafeFileHandle, out info) ? info.NumberOfLinks : 0);
		}
		catch
		{
			return 0;
		}
	}

	public static bool EnsureSingleLink(string path, CancellationToken ct = default(CancellationToken))
	{
		return EnsureSingleLinkAsync(path, ct).GetAwaiter().GetResult();
	}

	public static async Task<bool> EnsureSingleLinkAsync(string path, CancellationToken ct = default(CancellationToken))
	{
		if (LinkCount(path) <= 1)
		{
			return false;
		}
		string tmp = path + ".mgtmp-unlink";
		GameBackupHome.Write($"{Path.GetFileName(path)}: у живого файла {LinkCount(path)} имени - делаю отдельную копию перед записью");
		try
		{
			string srcSha;
			await using (FileStream src = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4194304, FileOptions.Asynchronous | FileOptions.SequentialScan))
			{
				using DiskPacer pacer = DiskGovernor.Shared.Begin(path, Path.GetFileName(path));
				using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
				await using (FileStream dst = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4194304, FileOptions.WriteThrough | FileOptions.Asynchronous))
				{
					byte[] buf = new byte[4194304];
					while (true)
					{
						int num;
						int read = (num = await src.ReadAsync(buf.AsMemory(0, 4194304), ct).ConfigureAwait(continueOnCapturedContext: false));
						if (num <= 0)
						{
							break;
						}
						await dst.WriteAsync(buf.AsMemory(0, read), ct).ConfigureAwait(continueOnCapturedContext: false);
						hash.AppendData(buf, 0, read);
						await pacer.PaceAsync(read, ct).ConfigureAwait(continueOnCapturedContext: false);
					}
					await dst.FlushAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
					dst.Flush(flushToDisk: true);
				}
				srcSha = Convert.ToHexString(hash.GetHashAndReset());
			}
			if (!string.Equals(srcSha, await Sha256Async(tmp, ct).ConfigureAwait(continueOnCapturedContext: false), StringComparison.OrdinalIgnoreCase))
			{
				throw new IOException(Path.GetFileName(path) + ": копия для разрыва ссылки не сошлась с оригиналом");
			}
			try
			{
				File.SetAttributes(tmp, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
			}
			catch
			{
			}
			await Task.Run(() =>
			{
				FileSwap.MoveOverwriteWhenReleased(tmp, path);
			}, CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
			return true;
		}
		catch
		{
			try
			{
				if (File.Exists(tmp))
				{
					File.Delete(tmp);
				}
			}
			catch
			{
			}
			throw;
		}
	}

	internal static async Task<string> Sha256Async(string path, CancellationToken ct)
	{
		string result;
		await using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4194304, FileOptions.Asynchronous | FileOptions.SequentialScan))
		{
			using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
			byte[] buf = new byte[4194304];
			int count;
			while ((count = await fs.ReadAsync(buf.AsMemory(0, 4194304), ct).ConfigureAwait(continueOnCapturedContext: false)) > 0)
			{
				hash.AppendData(buf, 0, count);
			}
			result = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
		}
		return result;
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool GetFileInformationByHandle(SafeFileHandle hFile, out ByHandleFileInformation info);
}
