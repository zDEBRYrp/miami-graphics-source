using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using ImageMagick;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.Arena;

internal static class DdsCache
{
	private const string Tag = "d1";

	internal const long MinPixels = 1048576L;

	private const long LimitBytes = 402653184L;

	private static readonly object _trimGate = new object();

	private static string Dir => AppDataRoot.Dir("arena", "dds");

	public static string Key(ReadOnlySpan<byte> pixels, int w, int h, string how)
	{
		using IncrementalHash incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		incrementalHash.AppendData(pixels);
		incrementalHash.AppendData(Encoding.UTF8.GetBytes($"|{w}x{h}|{how}|{MagickNET.Version}|{"d1"}"));
		return Convert.ToHexString(incrementalHash.GetHashAndReset()).ToLowerInvariant();
	}

	public static byte[]? Get(string key)
	{
		try
		{
			string path = Path.Combine(Dir, key + ".dds");
			if (!File.Exists(path))
			{
				return null;
			}
			byte[] array = File.ReadAllBytes(path);
			if (!Whole(array))
			{
				File.Delete(path);
				return null;
			}
			File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
			return array;
		}
		catch
		{
			return null;
		}
	}

	internal static bool Whole(byte[] dds)
	{
		if (dds.Length < 128 || dds[0] != 68 || dds[1] != 68 || dds[2] != 83 || dds[3] != 32)
		{
			return false;
		}
		int num = BitConverter.ToUInt32(dds, 84) switch
		{
			894720068u => 16, 
			827611204u => 8, 
			_ => 0, 
		};
		if (num == 0)
		{
			return false;
		}
		long num2 = BitConverter.ToUInt32(dds, 12);
		long num3 = BitConverter.ToUInt32(dds, 16);
		long num4 = Math.Max(1u, BitConverter.ToUInt32(dds, 28));
		if (num3 == 0L || num2 == 0L || num4 > 16)
		{
			return false;
		}
		long num5 = 128L;
		for (int i = 0; i < num4; i++)
		{
			num5 += (Math.Max(1L, num3 >> i) + 3) / 4 * ((Math.Max(1L, num2 >> i) + 3) / 4) * num;
		}
		return dds.Length == num5;
	}

	public static void Put(string key, byte[] dds)
	{
		if (!Whole(dds))
		{
			return;
		}
		try
		{
			string dir = Dir;
			string text = Path.Combine(dir, key + ".dds");
			string text2 = text + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".part";
			File.WriteAllBytes(text2, dds);
			File.Move(text2, text, overwrite: true);
			lock (_trimGate)
			{
				long num = 0L;
				foreach (FileInfo item in from x in new DirectoryInfo(dir).GetFiles("*.dds")
					orderby x.LastWriteTimeUtc descending
					select x)
				{
					num += item.Length;
					if (num > 402653184)
					{
						try
						{
							item.Delete();
						}
						catch
						{
						}
					}
				}
			}
		}
		catch
		{
		}
	}
}
