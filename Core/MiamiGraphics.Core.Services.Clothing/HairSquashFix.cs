using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.Clothing;

public static class HairSquashFix
{
	public enum Mode
	{
		Squash,
		NoSquash,
		Unknown
	}

	public const string InnerPath = "x64/patch/anim/expressions.rpf/ambient.yed";

	private static readonly byte[] SquashBlock = Convert.FromHexString("5C2A900C30010000280000000F0004008000000004000000010000000000000001000000020000000300000003000000CDCC4C3DCDCC4C3D00000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000003F0000003F00000000000000000000003F0000003F000000000000803F0000803F0000803F0000803F80000000040000000100000000000000010000000300000003000000030000000000803F0000000000000000000000000000803F0000000000000000000000000000803F0000000000000000000000000000803F0000000000000000000000000000803F0000000000000000000000000000803F000000000000000000000000");

	private static readonly byte[] NoSquashBlock = MakeNoSquash();

	private static string OriginalPath => Path.Combine(AppDataRoot.BackupDir("hair_squash"), "ambient.yed");

	private static string FlagPath => Path.Combine(ClothingWorks.Root, "hair_no_squash.flag");

	public static bool Wanted
	{
		get
		{
			return File.Exists(FlagPath);
		}
		set
		{
			if (value)
			{
				Directory.CreateDirectory(Path.GetDirectoryName(FlagPath));
				File.WriteAllText(FlagPath, DateTime.UtcNow.ToString("O"));
			}
			else if (File.Exists(FlagPath))
			{
				File.Delete(FlagPath);
			}
		}
	}

	private static byte[] MakeNoSquash()
	{
		byte[] array = (byte[])SquashBlock.Clone();
		Array.Clear(array, 48, 16);
		Array.Clear(array, 144, 32);
		Array.Clear(array, 224, 48);
		return array;
	}

	public static Mode Classify(byte[]? yed)
	{
		if (yed == null)
		{
			return Mode.Unknown;
		}
		byte[] data;
		try
		{
			data = Unpack(yed, out byte[] _);
		}
		catch
		{
			return Mode.Unknown;
		}
		if (Count(data, SquashBlock) == 1)
		{
			return Mode.Squash;
		}
		if (Count(data, NoSquashBlock) == 1)
		{
			return Mode.NoSquash;
		}
		return Mode.Unknown;
	}

	public static byte[] Rewrite(byte[] yed, bool noSquash)
	{
		byte[] array = Unpack(yed, out byte[] head);
		byte[] array2;
		byte[] block;
		if (!noSquash)
		{
			byte[] noSquashBlock = NoSquashBlock;
			byte[] squashBlock = SquashBlock;
			array2 = squashBlock;
			block = noSquashBlock;
		}
		else
		{
			byte[] squashBlock2 = SquashBlock;
			byte[] squashBlock = NoSquashBlock;
			array2 = squashBlock;
			block = squashBlock2;
		}
		if (Count(array, block) != 1)
		{
			throw new InvalidDataException("ambient.yed: hairscale block not found");
		}
		array2.CopyTo(array, IndexOf(array, block, 0));
		return head.Concat(ResourceBuilder.Compress(array)).ToArray();
	}

	public static Mode Detect(string updateRpf)
	{
		return Classify(PatchCustomizationSupport.ReadLiveFileBytes(updateRpf, "x64/patch/anim/expressions.rpf/ambient.yed"));
	}

	public static bool Write(string updateRpf, bool noSquash)
	{
		byte[] array = PatchCustomizationSupport.ReadLiveFileBytes(updateRpf, "x64/patch/anim/expressions.rpf/ambient.yed") ?? throw new FileNotFoundException("x64/patch/anim/expressions.rpf/ambient.yed");
		Stopwatch stopwatch = Stopwatch.StartNew();
		Mode mode = Classify(array);
		if (mode == (Mode)(noSquash ? 1 : 0) || mode == Mode.Unknown)
		{
			SoundWearShadow.Hair(array, mode.ToString(), null, null, null, null, stopwatch.ElapsedMilliseconds);
			if (mode == Mode.Unknown)
			{
				throw new InvalidDataException("ambient.yed: unknown version");
			}
			return true;
		}
		byte[] original = null;
		if (!noSquash && !SoundWearShadow.Off("wear.hair"))
		{
			try
			{
				if (File.Exists(OriginalPath))
				{
					original = File.ReadAllBytes(OriginalPath);
				}
			}
			catch
			{
			}
		}
		byte[] array2 = Rewrite(array, noSquash);
		if (noSquash)
		{
			SaveOriginal(array);
		}
		else
		{
			array2 = SameAsOriginal(array2) ?? array2;
		}
		SoundWearShadow.Hair(array, mode.ToString(), noSquash, original, array2, null, stopwatch.ElapsedMilliseconds);
		return PatchCustomizationSupport.ReplaceFileInLiveArchive(updateRpf, "x64/patch/anim/expressions.rpf/ambient.yed", array2);
	}

	private static void SaveOriginal(byte[] live)
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(OriginalPath));
			File.WriteAllBytes(OriginalPath, live);
		}
		catch
		{
		}
	}

	private static byte[]? SameAsOriginal(byte[] restored)
	{
		try
		{
			if (!File.Exists(OriginalPath))
			{
				return null;
			}
			byte[] array = File.ReadAllBytes(OriginalPath);
			byte[] head;
			byte[] head2;
			return (Unpack(array, out head).AsSpan().SequenceEqual(Unpack(restored, out head2)) && head.AsSpan().SequenceEqual(head2)) ? array : null;
		}
		catch
		{
			return null;
		}
	}

	internal static byte[] DataOf(byte[] yed)
	{
		byte[] head;
		return Unpack(yed, out head);
	}

	private static byte[] Unpack(byte[] yed, out byte[] head)
	{
		if (yed.Length < 16 || BitConverter.ToUInt32(yed, 0) != 927159122)
		{
			throw new InvalidDataException("ambient.yed: not RSC7");
		}
		head = yed[..16];
		return ResourceBuilder.Decompress(yed[16..]);
	}

	private static int Count(byte[] data, byte[] block)
	{
		int num = 0;
		for (int num2 = IndexOf(data, block, 0); num2 >= 0; num2 = IndexOf(data, block, num2 + 1))
		{
			num++;
		}
		return num;
	}

	private static int IndexOf(byte[] data, byte[] block, int from)
	{
		if (from <= data.Length)
		{
			int num = data.AsSpan(from).IndexOf(block);
			if (num < 0)
			{
				return -1;
			}
			return from + num;
		}
		return -1;
	}
}
