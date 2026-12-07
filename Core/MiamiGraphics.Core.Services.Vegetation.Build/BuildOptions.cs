using System;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

public sealed record BuildOptions
{
	public required string WorkDir { get; set; }

	public string? CachePath { get; set; }

	public string? GtaRoot { get; set; }

	public int Workers { get; set; } = DefaultWorkers;

	public string? IndexCacheDir { get; set; }

	public long BigFileBytes { get; set; } = 67108864L;

	public static int DefaultWorkers
	{
		get
		{
			if (int.TryParse(Environment.GetEnvironmentVariable("MG_VEG_WORKERS"), out var result) && result >= 1 && result <= 16)
			{
				return result;
			}
			return Math.Max(1, Math.Min(6, Environment.ProcessorCount - 1));
		}
	}
}
