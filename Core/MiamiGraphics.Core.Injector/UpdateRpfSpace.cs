using System.IO;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Injector;

public static class UpdateRpfSpace
{
	public const long MiB = 1048576L;

	public const long MinDeadBytes = 67108864L;

	public const long DeadTriggerBytes = 268435456L;

	public const long NearLimitBytes = 3133145088L;

	public const long ManualMinDeadBytes = 1048576L;

	public static RpfSpace Measure(string rpfPath)
	{
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(rpfPath);
		return new RpfSpace(rageArchiveWrapper.archive_.BaseStream.Length, rageArchiveWrapper.LiveBytes(), rageArchiveWrapper.EntryCount());
	}

	public static RpfSpace? TryMeasure(string rpfPath)
	{
		try
		{
			return File.Exists(rpfPath) ? new RpfSpace?(Measure(rpfPath)) : ((RpfSpace?)null);
		}
		catch
		{
			return null;
		}
	}

	public static bool ShouldCompact(RpfSpace s)
	{
		if (s.DeadBytes >= 67108864)
		{
			if (s.DeadBytes < 268435456)
			{
				return s.FileBytes >= 3133145088u;
			}
			return true;
		}
		return false;
	}

	public static bool WorthManual(RpfSpace s)
	{
		return s.DeadBytes >= 1048576;
	}
}
