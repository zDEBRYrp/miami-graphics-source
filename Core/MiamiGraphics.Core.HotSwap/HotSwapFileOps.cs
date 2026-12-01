using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using MiamiGraphics.Core.System.Disk;

namespace MiamiGraphics.Core.HotSwap;

public static class HotSwapFileOps
{
	public const string TempSuffix = ".mgswap.tmp";

	public static string TempFor(string dest)
	{
		return dest + ".mgswap.tmp";
	}

	public static void DeleteQuiet(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
		catch
		{
		}
	}

	public static void ReplaceWithRetry(string source, string dest, string backup, int attempts = 12)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(backup));
		int num = 0;
		while (true)
		{
			try
			{
				File.Replace(source, dest, backup, ignoreMetadataErrors: true);
				break;
			}
			catch (IOException) when (num < attempts - 1)
			{
				Thread.Sleep(250);
			}
			num++;
		}
	}

	public static void MoveOverwriteWithRetry(string source, string dest, int attempts = 12)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(dest));
		int num = 0;
		while (true)
		{
			try
			{
				File.Move(source, dest, overwrite: true);
				break;
			}
			catch (IOException) when (num < attempts - 1)
			{
				Thread.Sleep(250);
			}
			catch (UnauthorizedAccessException) when (num < attempts - 1)
			{
				Thread.Sleep(250);
			}
			num++;
		}
	}

	private static void CopyWithRetry(string source, string dest, int attempts, bool governed)
	{
		int num = 0;
		while (true)
		{
			try
			{
				if (governed)
				{
					GovernedCopy.CopyFile(source, dest, overwrite: true);
				}
				else
				{
					File.Copy(source, dest, overwrite: true);
				}
				break;
			}
			catch (IOException) when (num < attempts - 1)
			{
				Thread.Sleep(250);
			}
			catch (UnauthorizedAccessException) when (num < attempts - 1)
			{
				Thread.Sleep(250);
			}
			num++;
		}
	}

	public static void CopyThroughTemp(string source, string dest, int attempts = 12, bool governed = false)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(dest));
		string text = TempFor(dest);
		DeleteQuiet(text);
		try
		{
			CopyWithRetry(source, text, attempts, governed);
		}
		catch
		{
			DeleteQuiet(text);
			throw;
		}
		MoveOverwriteWithRetry(text, dest, attempts);
	}

	public static string Stamp(string path)
	{
		FileInfo fileInfo = new FileInfo(path);
		if (!fileInfo.Exists)
		{
			return "";
		}
		return $"{fileInfo.Length}-{fileInfo.LastWriteTimeUtc.Ticks}";
	}

	public static bool StampEq(string a, string b)
	{
		string text = Stamp(a);
		if (text.Length > 0)
		{
			return string.Equals(text, Stamp(b), StringComparison.Ordinal);
		}
		return false;
	}

	public static string ContentSig(string path)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(path);
			if (!fileInfo.Exists || fileInfo.Length == 0L)
			{
				return "";
			}
			using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 0, FileOptions.SequentialScan);
			using SHA256 sHA = SHA256.Create();
			byte[] array = new byte[1048576];
			long[] array2 = new long[3]
			{
				0L,
				Math.Max(0L, fileInfo.Length / 2 - 524288),
				Math.Max(0L, fileInfo.Length - 1048576)
			};
			for (int i = 0; i < array2.Length; i++)
			{
				long num = (fileStream.Position = array2[i]);
				int num3 = (int)Math.Min(1048576L, fileInfo.Length - num);
				int j;
				int num4;
				for (j = 0; j < num3; j += num4)
				{
					num4 = fileStream.Read(array, j, num3 - j);
					if (num4 <= 0)
					{
						break;
					}
				}
				if (j > 0)
				{
					sHA.TransformBlock(array, 0, j, null, 0);
				}
			}
			sHA.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
			return fileInfo.Length + "-" + Convert.ToHexString(sHA.Hash, 0, 8);
		}
		catch
		{
			return "";
		}
	}

	public static void SanitizeTemp(string dest, int minAgeMinutes = 2)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(TempFor(dest));
			if (fileInfo.Exists && !((DateTime.UtcNow - fileInfo.LastWriteTimeUtc).TotalMinutes < (double)minAgeMinutes))
			{
				fileInfo.Delete();
			}
		}
		catch
		{
		}
	}
}
