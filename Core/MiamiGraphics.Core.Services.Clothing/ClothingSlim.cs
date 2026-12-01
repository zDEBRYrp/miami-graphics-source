using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Arena;

namespace MiamiGraphics.Core.Services.Clothing;

public static class ClothingSlim
{
	public sealed record Stats(int Files, long MemoryBefore, long MemoryAfter);

	public const int MaxSide = 2048;

	private static readonly ConcurrentDictionary<string, byte[]> Done = new ConcurrentDictionary<string, byte[]>(StringComparer.Ordinal);

	private static long _doneBytes;

	private const long CacheLimit = 268435456L;

	public static Stats SlimAll(Dictionary<string, Dictionary<string, byte[]>> folders)
	{
		Dictionary<byte[], (string Name, byte[] Out)> unique = new Dictionary<byte[], (string, byte[])>(ReferenceEqualityComparer.Instance);
		string key;
		Dictionary<string, byte[]> value;
		foreach (KeyValuePair<string, Dictionary<string, byte[]>> folder in folders)
		{
			folder.Deconstruct(out key, out value);
			foreach (KeyValuePair<string, byte[]> item2 in value)
			{
				item2.Deconstruct(out key, out var value2);
				string item = key;
				byte[] array = value2;
				unique.TryAdd(array, (item, array));
			}
		}
		List<byte[]> jobs = unique.Keys.Where((byte[] b) => IsSlimmable(unique[b].Name)).ToList();
		byte[][] outs = new byte[jobs.Count][];
		Parallel.For(0, jobs.Count, new ParallelOptions
		{
			MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2)
		}, (int i) =>
		{
			outs[i] = Slim(unique[jobs[i]].Name, jobs[i]);
		});
		long num = 0L;
		long num2 = 0L;
		int num3 = 0;
		for (int num4 = 0; num4 < jobs.Count; num4++)
		{
			if (outs[num4] != jobs[num4])
			{
				num3++;
				num += Math.Max(0L, OversizedResourceShrinker.PayloadSizeFromHeader(jobs[num4]));
				num2 += Math.Max(0L, OversizedResourceShrinker.PayloadSizeFromHeader(outs[num4]));
				unique[jobs[num4]] = (unique[jobs[num4]].Name, outs[num4]);
			}
		}
		foreach (KeyValuePair<string, Dictionary<string, byte[]>> folder2 in folders)
		{
			folder2.Deconstruct(out key, out value);
			Dictionary<string, byte[]> dictionary = value;
			foreach (string item3 in dictionary.Keys.ToList())
			{
				dictionary[item3] = unique[dictionary[item3]].Out;
			}
		}
		return new Stats(num3, num, num2);
	}

	private static bool IsSlimmable(string name)
	{
		if (!name.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
		{
			return name.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static byte[] Slim(string fileName, byte[] bytes)
	{
		if (bytes == null || bytes.Length < 16 || !IsSlimmable(fileName))
		{
			return bytes;
		}
		string key = Convert.ToHexString(SHA256.HashData(bytes));
		if (Done.TryGetValue(key, out byte[] value))
		{
			if (value.Length != 0)
			{
				return value;
			}
			return bytes;
		}
		byte[] array = bytes;
		int num = 0;
		try
		{
			bool flag = fileName.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase);
			YtdFile ytdFile = null;
			YddFile yddFile = null;
			List<TextureDictionary> list = new List<TextureDictionary>();
			if (flag)
			{
				yddFile = new YddFile();
				yddFile.Load(bytes);
				Drawable[] array2 = yddFile.DrawableDict?.Drawables?.data_items ?? Array.Empty<Drawable>();
				for (int i = 0; i < array2.Length; i++)
				{
					list.Add(array2[i]?.ShaderGroup?.TextureDictionary);
				}
			}
			else
			{
				ytdFile = new YtdFile();
				ytdFile.Load(bytes);
				list.Add(ytdFile.TextureDict);
			}
			foreach (Texture item in list.SelectMany((TextureDictionary d) => d?.Textures?.data_items ?? Array.Empty<Texture>()).Distinct())
			{
				byte[] array3 = item?.Data?.FullData;
				if (array3 != null && array3.Length > 0 && Recode(item, !flag || (item.Name?.Contains("diff", StringComparison.OrdinalIgnoreCase) ?? false)))
				{
					num++;
				}
			}
			if (num > 0)
			{
				array = (flag ? yddFile.Save() : ytdFile.Save());
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine($"[Одежда] {fileName}: текстуры не ужаты - {ex.GetType().Name}: {ex.Message}");
			array = bytes;
		}
		if (Interlocked.Add(ref _doneBytes, (array != bytes) ? array.Length : 0) > 268435456)
		{
			Done.Clear();
			Interlocked.Exchange(ref _doneBytes, 0L);
		}
		Done[key] = ((array == bytes) ? Array.Empty<byte>() : array);
		return array;
	}

	private static bool Recode(Texture t, bool diffuse)
	{
		TextureFormat format = t.Format;
		bool flag = ((format == TextureFormat.D3DFMT_A8R8G8B8 || format == TextureFormat.D3DFMT_A8B8G8R8) ? true : false);
		bool flag2 = flag;
		int width = t.Width;
		int height = t.Height;
		if (!flag2 && Math.Max(width, height) <= 2048)
		{
			return false;
		}
		if (flag2 && width * height < 4096)
		{
			return false;
		}
		int num = width;
		int num2 = height;
		while (Math.Max(num, num2) > 2048)
		{
			num = Math.Max(4, num / 2);
			num2 = Math.Max(4, num2 / 2);
		}
		if (num % 4 != 0 || num2 % 4 != 0)
		{
			return false;
		}
		byte[] array = ClothingCombo.Pixels(t);
		if (num != width || num2 != height)
		{
			array = ClothingCombo.Resize(array, width, height, num, num2);
		}
		bool flag3 = true;
		for (int i = 3; (i < array.Length) & flag3; i += 4)
		{
			flag3 = array[i] == byte.MaxValue;
		}
		bool value = (flag2 ? flag3 : ((t.Format == TextureFormat.D3DFMT_DXT1) | flag3));
		ArenaBuilder.Encode(t, array, num, num2, forceDxt: true, value, best: false, diffuse);
		return true;
	}
}
