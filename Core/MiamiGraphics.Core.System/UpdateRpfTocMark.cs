using System;
using System.IO;
using System.Security.Cryptography;

namespace MiamiGraphics.Core.System;

public static class UpdateRpfTocMark
{
	public sealed record Mark(string Path, long Length, string Toc, DateTime WriteUtc, string By, DateTime AtUtc);

	internal static string? StoreOverride;

	private const long MaxToc = 67108864L;

	public static string StorePath => StoreOverride ?? Path.Combine(AppDataRoot.DefaultBase, "update_rpf_toc.json");

	public static Mark? Take(string rpf, string by)
	{
		try
		{
			string fullPath = Path.GetFullPath(rpf);
			using FileStream fileStream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			byte[] array = new byte[16];
			if (fileStream.Read(array, 0, 16) < 16 || BitConverter.ToUInt32(array, 0) != 1380992567)
			{
				return null;
			}
			long num = 16 + 16L * (long)BitConverter.ToUInt32(array, 4) + (BitConverter.ToUInt32(array, 8) & 0x7FFFFFFF);
			if (num > fileStream.Length || num > 67108864)
			{
				return null;
			}
			byte[] array2 = new byte[num];
			fileStream.Position = 0L;
			fileStream.ReadExactly(array2);
			string toc = Convert.ToHexString(SHA256.HashData(array2)).Substring(0, 16).ToLowerInvariant();
			return new Mark(fullPath, fileStream.Length, toc, File.GetLastWriteTimeUtc(fullPath), by, DateTime.UtcNow);
		}
		catch
		{
			return null;
		}
	}

	public static void Remember(string rpf, string by)
	{
		try
		{
			Mark mark = Take(rpf, by);
			if ((object)mark != null)
			{
				AtomicFile.WriteJson(StorePath, mark);
			}
		}
		catch
		{
		}
	}

	public static string? Changed(string rpf)
	{
		try
		{
			Mark mark = AtomicFile.ReadJson<Mark>(StorePath);
			if ((object)mark == null)
			{
				return null;
			}
			Mark mark2 = Take(rpf, "");
			if ((object)mark2 == null || !string.Equals(mark2.Path, mark.Path, StringComparison.OrdinalIgnoreCase))
			{
				return null;
			}
			if (mark2.Length == mark.Length && mark2.Toc == mark.Toc)
			{
				return null;
			}
			string fileName = Path.GetFileName(mark2.Path);
			return $"оглавление {fileName} не то, каким его оставила наша запись «{mark.By}» ({Local(mark.AtUtc)}): было {mark.Length:N0} б, оглавление {mark.Toc}; сейчас {mark2.Length:N0} б, оглавление {mark2.Toc}, файл записан {Local(mark2.WriteUtc)} (наша запись - {Local(mark.WriteUtc)})";
		}
		catch
		{
			return null;
		}
	}

	private static string Local(DateTime utc)
	{
		return utc.ToLocalTime().ToString("dd.MM HH:mm:ss");
	}
}
