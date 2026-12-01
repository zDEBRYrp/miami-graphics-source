using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;

namespace MiamiGraphics.Core.RestorePoints;

public static class ContentChunker
{
	public const int MinChunk = 262144;

	public const int MaxChunk = 4194304;

	public const uint Mask = 1048575u;

	private const int Warmup = 64;

	internal static readonly uint[] Gear = BuildGear(5568493442214808369uL);

	private static uint[] BuildGear(ulong seed)
	{
		uint[] array = new uint[256];
		ulong num = seed;
		for (int i = 0; i < 256; i++)
		{
			num += 11400714819323198485uL;
			ulong num2 = num;
			num2 = (num2 ^ (num2 >> 30)) * 13787848793156543929uL;
			num2 = (num2 ^ (num2 >> 27)) * 10723151780598845931uL;
			num2 ^= num2 >> 31;
			array[i] = (uint)(num2 >> 16);
		}
		return array;
	}

	public static int FindCut(ReadOnlySpan<byte> data, bool eof)
	{
		int length = data.Length;
		if (length <= 262144)
		{
			if (!eof)
			{
				if (length < 4194304)
				{
					return length;
				}
				return 4194304;
			}
			return length;
		}
		int num = Math.Min(length, 4194304);
		uint num2 = 0u;
		uint[] gear = Gear;
		for (int i = 262080; i < num; i++)
		{
			num2 = (num2 << 1) + gear[data[i]];
			if (i + 1 >= 262144 && (num2 & 0xFFFFF) == 0)
			{
				return i + 1;
			}
		}
		return num;
	}

	public static (string Sha256, long Length) Chunk(Stream input, Action<ChunkRef, ReadOnlyMemory<byte>> onChunk, Action<long>? onBytes = null, CancellationToken ct = default(CancellationToken))
	{
		byte[] array = new byte[4194304];
		int num = 0;
		long num2 = 0L;
		bool flag = false;
		using IncrementalHash incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		while (true)
		{
			ct.ThrowIfCancellationRequested();
			while (!flag && num < array.Length)
			{
				int num3 = input.Read(array, num, array.Length - num);
				if (num3 == 0)
				{
					flag = true;
					continue;
				}
				num += num3;
				onBytes?.Invoke(num3);
			}
			if (num == 0)
			{
				break;
			}
			int num4 = FindCut(array.AsSpan(0, num), flag);
			Memory<byte> memory = array.AsMemory(0, num4);
			incrementalHash.AppendData(memory.Span);
			string sha = Convert.ToHexString(SHA256.HashData(memory.Span)).ToLowerInvariant();
			onChunk(new ChunkRef(num2, num4, sha), memory);
			num2 += num4;
			Buffer.BlockCopy(array, num4, array, 0, num - num4);
			num -= num4;
		}
		return (Sha256: Convert.ToHexString(incrementalHash.GetHashAndReset()).ToLowerInvariant(), Length: num2);
	}
}
