using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MiamiGraphics.Core.Services.Vegetation.Dlc;

public static class VegetationDlcLayout
{
	public const int StreamCount = 8;

	public const long MiB = 1048576L;

	public const long MaxFileBytes = 100663296L;

	public const long MaxStreamBytes = 1610612736L;

	public const long MaxPackBytes = 4026531840L;

	public static readonly VegetationDlcPack A = new VegetationDlcPack("miami_vegetation", "dlc_MIAMI_VEG", 110, 1, 4);

	public static readonly VegetationDlcPack B = new VegetationDlcPack("miami_vegetation_b", "dlc_MIAMI_VEG_B", 111, 5, 8);

	public static readonly IReadOnlyList<VegetationDlcPack> Packs = new VegetationDlcPack[2] { A, B };

	public static int StreamOf(string name)
	{
		uint num = 2166136261u;
		string text = (name ?? "").ToLowerInvariant();
		foreach (char c in text)
		{
			num ^= c;
			num *= 16777619;
		}
		return (int)(num % 8 + 1);
	}

	public static VegetationDlcPack PackOf(int stream)
	{
		if (stream < A.FirstStream || stream > A.LastStream)
		{
			if (stream < B.FirstStream || stream > B.LastStream)
			{
				throw new ArgumentOutOfRangeException("stream");
			}
			return B;
		}
		return A;
	}

	public static VegetationDlcPack PackOf(string name)
	{
		return PackOf(StreamOf(name));
	}

	public static string StreamFileName(int stream)
	{
		if ((stream >= 1 && stream <= 8) || 1 == 0)
		{
			if (stream != 1)
			{
				return $"miami_vegetation_{stream}.rpf";
			}
			return "miami_vegetation.rpf";
		}
		throw new ArgumentOutOfRangeException("stream");
	}

	public static string PackDir(string gtaRoot, VegetationDlcPack pack)
	{
		return Path.Combine(gtaRoot, "update", "x64", "dlcpacks", pack.Name);
	}

	public static string DlcRpfPath(string gtaRoot, VegetationDlcPack pack)
	{
		return Path.Combine(PackDir(gtaRoot, pack), "dlc.rpf");
	}

	public static VegetationDlcPack? ByName(string name)
	{
		return Packs.FirstOrDefault((VegetationDlcPack p) => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
	}

	public static bool IsOwnPackName(string folder)
	{
		return ByName(folder) != null;
	}

	public static List<string> CheckLimits(IEnumerable<(string Name, long Size)> files)
	{
		List<string> list = new List<string>();
		long[] streams = new long[9];
		foreach (var (text, num) in files)
		{
			if (num > 100663296)
			{
				list.Add($"file:{text}:{num}");
			}
			streams[StreamOf(text)] += num;
		}
		for (int i = 1; i <= 8; i++)
		{
			if (streams[i] > 1610612736)
			{
				list.Add($"stream:{i}:{streams[i]}");
			}
		}
		foreach (VegetationDlcPack pack in Packs)
		{
			long num2 = pack.Streams.Sum((int s) => streams[s]);
			if (num2 > 4026531840u)
			{
				list.Add($"pack:{pack.Name}:{num2}");
			}
		}
		return list;
	}
}
