using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxJournal
{
	public static string OriginalsDir => Path.Combine(FxState.Root, "originals");

	public static string Sha(byte[] b)
	{
		return Convert.ToHexString(SHA256.HashData(b));
	}

	public static string Save(byte[] bytes)
	{
		Directory.CreateDirectory(OriginalsDir);
		string text = Sha(bytes) + ".bin";
		string text2 = Path.Combine(OriginalsDir, text);
		if (!File.Exists(text2))
		{
			File.WriteAllBytes(text2 + ".tmp", bytes);
			File.Move(text2 + ".tmp", text2, overwrite: true);
		}
		return text;
	}

	public static byte[]? Load(string name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return null;
		}
		try
		{
			string path = Path.Combine(OriginalsDir, Path.GetFileName(name));
			if (!File.Exists(path))
			{
				return null;
			}
			byte[] array = File.ReadAllBytes(path);
			return (Sha(array) + ".bin" == Path.GetFileName(name)) ? array : null;
		}
		catch
		{
			return null;
		}
	}

	public static void Prune(FxInstalled? installed)
	{
		try
		{
			if (!Directory.Exists(OriginalsDir))
			{
				return;
			}
			HashSet<string> hashSet = new HashSet<string>(installed?.Files.Values.Select((FxFileRecord f) => f.Before) ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
			foreach (string item in Directory.EnumerateFiles(OriginalsDir, "*.bin"))
			{
				if (!hashSet.Contains(Path.GetFileName(item)))
				{
					try
					{
						File.Delete(item);
					}
					catch
					{
					}
				}
			}
		}
		catch
		{
		}
	}

	public static void DeleteAll()
	{
		try
		{
			if (Directory.Exists(OriginalsDir))
			{
				Directory.Delete(OriginalsDir, recursive: true);
			}
		}
		catch
		{
		}
	}

	public static long PendingBytes(IEnumerable<byte[]> originals)
	{
		long num = 0L;
		foreach (byte[] original in originals)
		{
			if (!File.Exists(Path.Combine(OriginalsDir, Sha(original) + ".bin")))
			{
				num += original.LongLength;
			}
		}
		return num;
	}
}
