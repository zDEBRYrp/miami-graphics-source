using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MiamiGraphics.Core.Services.Vegetation.Dlc;

public sealed class VegetationDlcWriteResult
{
	private readonly List<(string Target, bool Placed, bool HadOld)> _swaps;

	private readonly string _workDir;

	private bool _done;

	public IReadOnlyList<VegetationDlcPackOutcome> Packs { get; }

	public bool HasA => Packs.Any((VegetationDlcPackOutcome p) => p.Pack == VegetationDlcLayout.A && p.Written);

	public bool HasB => Packs.Any((VegetationDlcPackOutcome p) => p.Pack == VegetationDlcLayout.B && p.Written);

	public long Bytes => Packs.Where((VegetationDlcPackOutcome p) => p.Written).Sum((VegetationDlcPackOutcome p) => p.Bytes);

	internal VegetationDlcWriteResult(IReadOnlyList<VegetationDlcPackOutcome> packs, List<(string, bool, bool)> swaps, string workDir)
	{
		Packs = packs;
		_swaps = swaps;
		_workDir = workDir;
	}

	public void Commit()
	{
		if (_done)
		{
			return;
		}
		_done = true;
		foreach (var swap in _swaps)
		{
			var (text, flag, _) = swap;
			if (swap.HadOld)
			{
				TryDelete(text + ".mgold");
			}
			if (!flag)
			{
				TryDeleteEmptyDir(Path.GetDirectoryName(text));
			}
		}
		VegetationDlcWriter.TryDeleteDir(_workDir);
	}

	public void Rollback()
	{
		if (!_done)
		{
			_done = true;
			VegetationDlcWriter.Undo(_swaps);
			VegetationDlcWriter.TryDeleteDir(_workDir);
		}
	}

	private static void TryDelete(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
		catch
		{
		}
	}

	private static void TryDeleteEmptyDir(string dir)
	{
		try
		{
			if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
			{
				Directory.Delete(dir);
			}
		}
		catch
		{
		}
	}
}
