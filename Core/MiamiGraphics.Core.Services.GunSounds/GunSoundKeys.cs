using System;
using System.IO;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.I18n;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class GunSoundKeys
{
	private static readonly object Lock = new object();

	public static void Ensure(string? keysDir = null)
	{
		lock (Lock)
		{
			if (GTA5Constants.PC_NG_KEYS == null || GTA5Constants.PC_LUT == null || GTA5Constants.PC_AES_KEY == null)
			{
				GTA5Constants.LoadFromPath(keysDir ?? FindKeysDir() ?? throw new InvalidOperationException(Loc.T("error.gunSounds.keysFolderMissing")));
			}
			if (GTA5Keys.PC_AWC_KEY == null)
			{
				byte[] inArray = GTA5Constants.PC_AES_KEY ?? throw new InvalidOperationException(Loc.T("error.gunSounds.keysNoAes"));
				byte[][] pC_NG_KEYS = GTA5Keys.PC_NG_KEYS;
				uint[][][] pC_NG_DECRYPT_TABLES = GTA5Keys.PC_NG_DECRYPT_TABLES;
				byte[] pC_LUT = GTA5Keys.PC_LUT;
				byte[] pC_AES_KEY = GTA5Keys.PC_AES_KEY;
				GTA5Keys.LoadFromPath(null, gen9: false, Convert.ToBase64String(inArray));
				if (pC_NG_KEYS != null)
				{
					GTA5Keys.PC_NG_KEYS = pC_NG_KEYS;
				}
				if (pC_NG_DECRYPT_TABLES != null)
				{
					GTA5Keys.PC_NG_DECRYPT_TABLES = pC_NG_DECRYPT_TABLES;
				}
				if (pC_LUT != null)
				{
					GTA5Keys.PC_LUT = pC_LUT;
				}
				if (pC_AES_KEY != null)
				{
					GTA5Keys.PC_AES_KEY = pC_AES_KEY;
				}
				if (GTA5Keys.PC_AWC_KEY == null)
				{
					throw new InvalidOperationException(Loc.T("error.gunSounds.awcKeyMissing"));
				}
			}
		}
	}

	public static string? FindKeysDir()
	{
		string[] array = new string[2]
		{
			AppContext.BaseDirectory,
			Environment.CurrentDirectory
		};
		for (int i = 0; i < array.Length; i++)
		{
			string text = array[i];
			while (!string.IsNullOrEmpty(text))
			{
				string[] array2 = new string[2]
				{
					Path.Combine("additionals", "keys"),
					Path.Combine("additionals", "Keys")
				};
				foreach (string path in array2)
				{
					string text2 = Path.Combine(text, path);
					if (Ok(text2))
					{
						return text2;
					}
				}
				text = Path.GetDirectoryName(text);
			}
		}
		string text3 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "additionals", "keys");
		if (!Ok(text3))
		{
			return null;
		}
		return text3;
		static bool Ok(string d)
		{
			if (File.Exists(Path.Combine(d, "gtav_ng_key.dat")))
			{
				return File.Exists(Path.Combine(d, "gtav_aes_key.dat"));
			}
			return false;
		}
	}
}
