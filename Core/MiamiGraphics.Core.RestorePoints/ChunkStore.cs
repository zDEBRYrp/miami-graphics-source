using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.RestorePoints;

public sealed class ChunkStore
{
	private static readonly Regex Hex64 = new Regex("^[0-9a-f]{64}$", RegexOptions.Compiled);

	public string Root { get; }

	public ChunkStore(string root)
	{
		Root = root;
	}

	public string PathOf(string sha)
	{
		if (!Hex64.IsMatch(sha))
		{
			throw new ArgumentException("плохое имя куска");
		}
		return Path.Combine(Root, sha.Substring(0, 2), sha);
	}

	public bool Has(string sha, int length)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(PathOf(sha));
			return fileInfo.Exists && fileInfo.Length == length;
		}
		catch
		{
			return false;
		}
	}

	public long Put(string sha, ReadOnlySpan<byte> data)
	{
		string text = PathOf(sha);
		if (Has(sha, data.Length))
		{
			try
			{
				File.SetLastWriteTimeUtc(text, DateTime.UtcNow);
			}
			catch
			{
			}
			return 0L;
		}
		Directory.CreateDirectory(Path.GetDirectoryName(text));
		string text2 = text + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
		try
		{
			using (FileStream fileStream = new FileStream(text2, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1))
			{
				fileStream.Write(data);
				fileStream.Flush(flushToDisk: true);
			}
			try
			{
				File.Move(text2, text, overwrite: false);
			}
			catch (IOException) when (Has(sha, data.Length))
			{
				File.Delete(text2);
				return 0L;
			}
			catch (IOException) when (File.Exists(text))
			{
				File.Move(text2, text, overwrite: true);
			}
			return data.Length;
		}
		catch
		{
			try
			{
				if (File.Exists(text2))
				{
					File.Delete(text2);
				}
			}
			catch
			{
			}
			throw;
		}
	}

	public void CopyTo(string sha, int length, Stream destination, IncrementalHash? whole = null)
	{
		string path = PathOf(sha);
		byte[] array;
		try
		{
			array = File.ReadAllBytes(path);
		}
		catch (FileNotFoundException)
		{
			throw new ChunkMissingException(sha);
		}
		catch (DirectoryNotFoundException)
		{
			throw new ChunkMissingException(sha);
		}
		if (array.Length != length || !string.Equals(Convert.ToHexString(SHA256.HashData(array)), sha, StringComparison.OrdinalIgnoreCase))
		{
			throw new ChunkCorruptException(sha);
		}
		destination.Write(array, 0, array.Length);
		whole?.AppendData(array);
	}

	public Dictionary<string, long> Enumerate()
	{
		Dictionary<string, long> dictionary = new Dictionary<string, long>(StringComparer.Ordinal);
		if (!Directory.Exists(Root))
		{
			return dictionary;
		}
		foreach (string item in Directory.EnumerateDirectories(Root))
		{
			try
			{
				foreach (FileInfo item2 in new DirectoryInfo(item).EnumerateFiles())
				{
					if (Hex64.IsMatch(item2.Name))
					{
						dictionary[item2.Name] = item2.Length;
					}
				}
			}
			catch (DirectoryNotFoundException)
			{
			}
			catch (FileNotFoundException)
			{
			}
		}
		return dictionary;
	}

	public long SizeBytes()
	{
		return Enumerate().Values.Sum();
	}

	public (int Removed, long Bytes) Sweep(IReadOnlySet<string> keep, TimeSpan grace)
	{
		if (!Directory.Exists(Root))
		{
			return (Removed: 0, Bytes: 0L);
		}
		int num = 0;
		long num2 = 0L;
		DateTime dateTime = DateTime.UtcNow - grace;
		foreach (string item in Directory.EnumerateDirectories(Root))
		{
			foreach (FileInfo item2 in new DirectoryInfo(item).EnumerateFiles())
			{
				bool flag = Hex64.IsMatch(item2.Name);
				bool flag2 = item2.Name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase);
				if ((flag || flag2) && (!flag || !keep.Contains(item2.Name)) && !(item2.LastWriteTimeUtc > dateTime))
				{
					try
					{
						long length = item2.Length;
						item2.Delete();
						num++;
						num2 += length;
					}
					catch
					{
					}
				}
			}
			try
			{
				if (!Directory.EnumerateFileSystemEntries(item).Any())
				{
					Directory.Delete(item);
				}
			}
			catch
			{
			}
		}
		return (Removed: num, Bytes: num2);
	}
}
