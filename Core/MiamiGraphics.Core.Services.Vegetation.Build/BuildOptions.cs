using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

public sealed record BuildOptions
{
	public required string WorkDir { get; init; }

	public string? CachePath { get; init; }

	public string? GtaRoot { get; init; }

	public int Workers { get; init; } = DefaultWorkers;

	public string? IndexCacheDir { get; init; }

	public long BigFileBytes { get; init; } = 67108864L;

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

	[CompilerGenerated]
	[SetsRequiredMembers]
	private BuildOptions(BuildOptions original)
	{
		WorkDir = original.WorkDir;
		CachePath = original.CachePath;
		GtaRoot = original.GtaRoot;
		Workers = original.Workers;
		IndexCacheDir = original.IndexCacheDir;
		BigFileBytes = original.BigFileBytes;
	}
}
