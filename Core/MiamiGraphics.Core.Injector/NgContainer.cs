using System;
using System.IO;
using MiamiGraphics.Core.I18n;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core.Injector;

public static class NgContainer
{
	private const uint RPF7 = 1380992567u;

	private const uint OPEN = 1313165391u;

	private const int DIR_MARKER = 2147483392;

	public static bool IsObfuscated(string path)
	{
		try
		{
			using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
			byte[] array = new byte[16];
			if (fileStream.Read(array, 0, 16) < 16)
			{
				return false;
			}
			if (BitConverter.ToUInt32(array, 0) != 1380992567)
			{
				return false;
			}
			return (BitConverter.ToUInt32(array, 8) & 0x80000000u) != 0;
		}
		catch
		{
			return false;
		}
	}

	public static string? MakeReadableCopy(string inputPath)
	{
		if (!IsObfuscated(inputPath))
		{
			return null;
		}
		return DeobfuscateToTemp(inputPath);
	}

	public static void DropCopy(string? tempPath)
	{
		if (tempPath == null)
		{
			return;
		}
		try
		{
			if (File.Exists(tempPath))
			{
				File.Delete(tempPath);
			}
		}
		catch
		{
		}
	}

	public static string DeobfuscateToTemp(string inputPath, string? fileName = null)
	{
		using FileStream fileStream = new FileStream(inputPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
		byte[] array = new byte[16];
		if (fileStream.Read(array, 0, 16) < 16 || BitConverter.ToUInt32(array, 0) != 1380992567)
		{
			throw new InvalidOperationException(Loc.T("error.notRpf7"));
		}
		uint num = BitConverter.ToUInt32(array, 4);
		uint num2 = BitConverter.ToUInt32(array, 8) & 0x7FFFFFFF;
		long num3 = 16L * (long)num;
		if (num3 > fileStream.Length || num2 > fileStream.Length)
		{
			throw new InvalidOperationException(Loc.T("error.rpf7HeaderCorrupt"));
		}
		byte[] array2 = new byte[num3];
		ReadExact(fileStream, array2);
		byte[] array3 = new byte[num2];
		ReadExact(fileStream, array3);
		var (array4, array5) = DecryptToc(array2, array3);
		Array.Copy(BitConverter.GetBytes(num2), 0, array, 8, 4);
		Array.Copy(BitConverter.GetBytes(1313165391u), 0, array, 12, 4);
		string text = Path.Combine(Path.GetTempPath(), "MiamiGraphics.NgContainer", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		string text2 = Path.Combine(text, fileName ?? Path.GetFileName(inputPath));
		using (FileStream fileStream2 = new FileStream(text2, FileMode.Create, FileAccess.Write, FileShare.None, 1048576))
		{
			fileStream2.Write(array, 0, 16);
			fileStream2.Write(array4, 0, array4.Length);
			fileStream2.Write(array5, 0, array5.Length);
			fileStream.CopyTo(fileStream2, 1048576);
		}
		return text2;
	}

	private static (byte[] ent, byte[] names) DecryptToc(byte[] entRaw, byte[] namesRaw)
	{
		if (HasDirectory(entRaw))
		{
			return (ent: entRaw, names: namesRaw);
		}
		int num = GTA5Constants.PC_NG_KEYS?.Length ?? 0;
		for (int i = 0; i < num; i++)
		{
			byte[] array = GTA5Constants.PC_NG_KEYS[i];
			if (array != null && array.Length != 0)
			{
				byte[] array2;
				try
				{
					array2 = GTA5Crypto.Decrypt(entRaw, array);
				}
				catch
				{
					continue;
				}
				if (HasDirectory(array2))
				{
					return (ent: array2, names: GTA5Crypto.Decrypt(namesRaw, array));
				}
			}
		}
		throw new InvalidOperationException(Loc.T("error.ngTocNotDecrypted"));
	}

	private static bool HasDirectory(byte[] e)
	{
		int num = e.Length / 16;
		for (int i = 0; i < num; i++)
		{
			int num2 = i * 16 + 4;
			if (num2 + 4 > e.Length)
			{
				break;
			}
			if (BitConverter.ToInt32(e, num2) == 2147483392)
			{
				return true;
			}
		}
		return false;
	}

	private static void ReadExact(Stream s, byte[] buf)
	{
		int num;
		for (int i = 0; i < buf.Length; i += num)
		{
			num = s.Read(buf, i, buf.Length - i);
			if (num <= 0)
			{
				throw new InvalidOperationException(Loc.T("error.fileShorterThanToc"));
			}
		}
	}
}
