using System;
using System.IO;
using MiamiGraphics.Core.I18n;
using RageLib.Cryptography;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core.Injector;

public static class RpfEncryptionCheck
{
	private const uint Rpf7Ident = 1380992567u;

	private const uint MarkerOpen = 1313165391u;

	private const uint MarkerAes = 268435449u;

	public static RpfCheck Inspect(string path)
	{
		return Inspect(path, null);
	}

	public static RpfCheck Inspect(string path, string? nameAsInGame)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(path);
			using FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			return Inspect(fs, string.IsNullOrEmpty(nameAsInGame) ? fileInfo.Name : nameAsInGame, fileInfo.Length);
		}
		catch (Exception ex)
		{
			return new RpfCheck(IsRpf7: false, RpfTocMode.Unknown, RpfTocMode.Unknown, 0u, GameCanRead: false, ex.GetType().Name + ": " + ex.Message);
		}
	}

	public static RpfCheck Inspect(byte[] data, string nameAsInGame)
	{
		try
		{
			using MemoryStream fs = new MemoryStream(data, writable: false);
			return Inspect(fs, nameAsInGame, data.LongLength);
		}
		catch (Exception ex)
		{
			return new RpfCheck(IsRpf7: false, RpfTocMode.Unknown, RpfTocMode.Unknown, 0u, GameCanRead: false, ex.GetType().Name + ": " + ex.Message);
		}
	}

	private static RpfCheck Inspect(Stream fs, string name, long length)
	{
		try
		{
			(string, long) tuple = (name, length);
			byte[] array = new byte[16];
			if (fs.Read(array, 0, 16) != 16)
			{
				return new RpfCheck(IsRpf7: false, RpfTocMode.Unknown, RpfTocMode.Unknown, 0u, GameCanRead: false, Loc.T("error.enc.shorterThanHeader"));
			}
			if (BitConverter.ToUInt32(array, 0) != 1380992567)
			{
				return new RpfCheck(IsRpf7: false, RpfTocMode.Unknown, RpfTocMode.Unknown, 0u, GameCanRead: false, Loc.T("error.enc.notRpf7"));
			}
			uint num = BitConverter.ToUInt32(array, 4);
			RpfTocMode rpfTocMode = BitConverter.ToUInt32(array, 12) switch
			{
				268435449u => RpfTocMode.Aes, 
				1313165391u => RpfTocMode.Plain, 
				_ => RpfTocMode.Ng, 
			};
			long num2 = 16L * (long)num;
			if (num2 <= 0 || num2 > tuple.Item2)
			{
				return new RpfCheck(IsRpf7: true, rpfTocMode, RpfTocMode.Unknown, num, GameCanRead: false, Loc.T("error.enc.entryCountMismatch", ("count", num)));
			}
			byte[] array2 = new byte[num2];
			fs.Position = 16L;
			fs.ReadExactly(array2, 0, (int)num2);
			RpfTocMode rpfTocMode2 = DetectMode(array2, tuple.Item1, tuple.Item2);
			bool flag = rpfTocMode2 != RpfTocMode.Unknown && rpfTocMode2 == rpfTocMode;
			string detail;
			if (flag)
			{
				detail = "";
			}
			else
			{
				detail = ((rpfTocMode2 == RpfTocMode.Unknown) ? Loc.T("error.enc.tocUnparsable", ("declared", rpfTocMode)) : Loc.T("error.enc.declaredVsActual", ("declared", rpfTocMode), ("actual", rpfTocMode2)));
			}
			return new RpfCheck(IsRpf7: true, rpfTocMode, rpfTocMode2, num, flag, detail);
		}
		catch (Exception ex)
		{
			return new RpfCheck(IsRpf7: false, RpfTocMode.Unknown, RpfTocMode.Unknown, 0u, GameCanRead: false, ex.GetType().Name + ": " + ex.Message);
		}
	}

	public static bool WillSurviveRename(string path, string futureName)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(path);
			using FileStream fileStream = File.OpenRead(path);
			byte[] array = new byte[16];
			if (fileStream.Read(array, 0, 16) != 16)
			{
				return false;
			}
			if (BitConverter.ToUInt32(array, 0) != 1380992567)
			{
				return false;
			}
			uint num = BitConverter.ToUInt32(array, 4);
			uint num2 = BitConverter.ToUInt32(array, 12);
			if (num2 == 1313165391 || num2 == 268435449)
			{
				return true;
			}
			long num3 = 16L * (long)num;
			if (num3 <= 0 || num3 > fileInfo.Length)
			{
				return false;
			}
			byte[] array2 = new byte[num3];
			fileStream.Position = 16L;
			fileStream.ReadExactly(array2, 0, (int)num3);
			return TryNg(array2, futureName, fileInfo.Length);
		}
		catch
		{
			return false;
		}
	}

	public static bool TryConvertToOpen(string path, out string error)
	{
		error = "";
		try
		{
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(path))
			{
				if (rageArchiveWrapper.archive_.Encryption == RageArchiveEncryption7.None)
				{
					return true;
				}
				rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
				rageArchiveWrapper.Flush();
			}
			RpfCheck rpfCheck = Inspect(path);
			if (!rpfCheck.GameCanRead)
			{
				error = rpfCheck.Detail;
				return false;
			}
			return true;
		}
		catch (Exception ex)
		{
			error = ex.GetType().Name + ": " + ex.Message;
			return false;
		}
	}

	private static RpfTocMode DetectMode(byte[] toc, string fileName, long fileLength)
	{
		if (LooksLikeToc(toc))
		{
			return RpfTocMode.Plain;
		}
		try
		{
			if (GTA5Constants.PC_AES_KEY != null && LooksLikeToc(AesEncryption.DecryptData((byte[])toc.Clone(), GTA5Constants.PC_AES_KEY)))
			{
				return RpfTocMode.Aes;
			}
		}
		catch
		{
		}
		if (!TryNg(toc, fileName, fileLength))
		{
			return RpfTocMode.Unknown;
		}
		return RpfTocMode.Ng;
	}

	private static bool TryNg(byte[] toc, string fileName, long fileLength)
	{
		try
		{
			if (GTA5Constants.PC_NG_KEYS == null || GTA5Constants.PC_LUT == null)
			{
				return false;
			}
			uint num = (uint)((int)GTA5Hash.CalculateHash(fileName) + (int)fileLength + 61) % 101u;
			return LooksLikeToc(GTA5Crypto.Decrypt((byte[])toc.Clone(), GTA5Constants.PC_NG_KEYS[num]));
		}
		catch
		{
			return false;
		}
	}

	internal static bool LooksLikeToc(byte[] toc)
	{
		for (int i = 0; i + 16 <= toc.Length; i += 16)
		{
			if (BitConverter.ToUInt32(toc, i + 4) == 2147483392)
			{
				return true;
			}
		}
		return false;
	}
}
