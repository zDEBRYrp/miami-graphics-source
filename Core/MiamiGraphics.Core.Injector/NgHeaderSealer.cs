using System;
using System.IO;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.System;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core.Injector;

public static class NgHeaderSealer
{
	private const uint Rpf7Magic = 1380992567u;

	private const uint EncOpen = 1313165391u;

	private const uint EncNg = 267386879u;

	private static readonly object KeysLock = new object();

	private static bool _keysLoaded;

	public static bool KeysAvailable(string keysDir)
	{
		try
		{
			string text = Path.Combine(keysDir, "gtav_ng_encrypt_luts.dat");
			return File.Exists(Path.Combine(keysDir, "gtav_ng_encrypt_tables.dat")) && File.Exists(text) && new FileInfo(text).Length >= 10000000;
		}
		catch
		{
			return false;
		}
	}

	public static bool Seal(string rpfPath, string keysDir)
	{
		EnsureKeys(keysDir);
		using FileStream fileStream = new FileStream(rpfPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
		BinaryReader binaryReader = new BinaryReader(fileStream);
		if (fileStream.Length < 16)
		{
			return false;
		}
		uint num = binaryReader.ReadUInt32();
		uint num2 = binaryReader.ReadUInt32();
		uint num3 = binaryReader.ReadUInt32();
		uint num4 = binaryReader.ReadUInt32();
		if (num != 1380992567 || num4 != 1313165391)
		{
			return false;
		}
		long num5 = 16L * (long)num2 + num3;
		if (num2 == 0 || 16 + num5 > fileStream.Length)
		{
			return false;
		}
		RpfUndoLog.EnsureRawWriteCovered(rpfPath, 12L, 16 + num5);
		byte[] data = binaryReader.ReadBytes((int)(16L * (long)num2));
		byte[] data2 = binaryReader.ReadBytes((int)num3);
		byte[] key = PickKey(Path.GetFileName(rpfPath), (uint)fileStream.Length);
		data = GTACrypto.EncryptNG(data, key);
		data2 = GTACrypto.EncryptNG(data2, key);
		fileStream.Position = 12L;
		BinaryWriter binaryWriter = new BinaryWriter(fileStream);
		binaryWriter.Write(267386879u);
		binaryWriter.Write(data);
		binaryWriter.Write(data2);
		binaryWriter.Flush();
		fileStream.Flush(flushToDisk: true);
		return true;
	}

	public static byte[]? ResealForName(byte[] data, string fileName, string keysDir)
	{
		if (RpfEncryptionCheck.Inspect(data, fileName).GameCanRead)
		{
			return data;
		}
		if (data.Length < 16)
		{
			return null;
		}
		uint num = BitConverter.ToUInt32(data, 0);
		uint num2 = BitConverter.ToUInt32(data, 4);
		uint num3 = BitConverter.ToUInt32(data, 8);
		uint num4 = BitConverter.ToUInt32(data, 12);
		if (num != 1380992567 || num4 != 267386879 || num2 == 0)
		{
			return null;
		}
		long num5 = 16L * (long)num2;
		if (16 + num5 + num3 > data.Length)
		{
			return null;
		}
		EnsureKeys(keysDir);
		byte[] array = new byte[num5];
		byte[] array2 = new byte[num3];
		Buffer.BlockCopy(data, 16, array, 0, array.Length);
		Buffer.BlockCopy(data, 16 + array.Length, array2, 0, array2.Length);
		byte[] key = PickKey(fileName, (uint)data.Length);
		byte[][] pC_NG_KEYS = GTA5Constants.PC_NG_KEYS;
		foreach (byte[] key2 in pC_NG_KEYS)
		{
			byte[] array3 = GTA5Crypto.Decrypt((byte[])array.Clone(), key2);
			if (RpfEncryptionCheck.LooksLikeToc(array3))
			{
				byte[] array4 = (byte[])data.Clone();
				byte[] array5 = GTACrypto.EncryptNG(array3, key);
				byte[] array6 = GTACrypto.EncryptNG(GTA5Crypto.Decrypt((byte[])array2.Clone(), key2), key);
				Buffer.BlockCopy(array5, 0, array4, 16, array5.Length);
				Buffer.BlockCopy(array6, 0, array4, 16 + array5.Length, array6.Length);
				if (RpfEncryptionCheck.Inspect(array4, fileName).GameCanRead)
				{
					return array4;
				}
			}
		}
		return null;
	}

	private static byte[] PickKey(string fileName, uint length)
	{
		byte[][] array = GTA5Constants.PC_NG_KEYS ?? throw new InvalidOperationException("NG keys are not loaded (GTA5Constants.LoadFromPath)");
		uint num = RageLib.GTA5.Cryptography.GTA5Hash.CalculateHash(fileName);
		return array[(num + length + 61) % 101];
	}

	private static void EnsureKeys(string keysDir)
	{
		if (_keysLoaded)
		{
			return;
		}
		lock (KeysLock)
		{
			if (!_keysLoaded)
			{
				if (GTA5Constants.PC_NG_KEYS == null || GTA5Constants.PC_LUT == null)
				{
					GTA5Constants.LoadFromPath(keysDir);
				}
				if (GTA5Keys.PC_NG_ENCRYPT_TABLES == null)
				{
					GTA5Keys.PC_NG_ENCRYPT_TABLES = CryptoIO.ReadNgTables(File.ReadAllBytes(Path.Combine(keysDir, "gtav_ng_encrypt_tables.dat")));
				}
				if (GTA5Keys.PC_NG_ENCRYPT_LUTs == null)
				{
					GTA5Keys.PC_NG_ENCRYPT_LUTs = CryptoIO.ReadNgLuts(File.ReadAllBytes(Path.Combine(keysDir, "gtav_ng_encrypt_luts.dat")));
				}
				_keysLoaded = true;
			}
		}
	}
}
