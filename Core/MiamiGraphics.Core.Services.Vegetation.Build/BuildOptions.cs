using System;
namespace MiamiGraphics.Core.Services.Vegetation.Build;
public sealed record BuildOptions
{
 public required string WorkDir {get;init;}
 public string? CachePath {get;init;}
 public string? GtaRoot {get;init;}
 public int Workers {get;init;} = DefaultWorkers;
 public string? IndexCacheDir {get;init;}
 public long BigFileBytes {get;init;} = 67108864L;
 public static int DefaultWorkers => int.TryParse(Environment.GetEnvironmentVariable("MG_VEG_WORKERS"), out var n) && n >= 1 && n <= 16 ? n : Math.Max(1, Math.Min(6, Environment.ProcessorCount - 1));
}
