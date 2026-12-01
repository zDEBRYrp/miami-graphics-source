using System.Linq;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.OptLayers;

public static class OptLayerGrass
{
	public sealed record Result(byte[]? Bytes, int Batches, int Instances, int OtherContent);

	public static readonly Regex GrassYmap = new Regex("^[a-z0-9_]+_grass_\\d+\\.ymap$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public static Result Empty(byte[] ymapRsc)
	{
		YmapFile ymapFile;
		try
		{
			ymapFile = new YmapFile();
			ymapFile.Load(ymapRsc);
		}
		catch
		{
			return new Result(null, 0, 0, 0);
		}
		YmapGrassInstanceBatch[] grassInstanceBatches = ymapFile.GrassInstanceBatches;
		if (grassInstanceBatches == null || grassInstanceBatches.Length == 0)
		{
			return new Result(null, 0, 0, 0);
		}
		int instances = grassInstanceBatches.Sum((YmapGrassInstanceBatch b) => b.Instances?.Length ?? 0);
		int num = (ymapFile.AllEntities?.Length ?? 0) + (ymapFile.CarGenerators?.Length ?? 0) + (ymapFile.PropInstanceBatches?.Length ?? 0) + ymapFile.CMapData.containerLods.Count1 + ymapFile.CMapData.instancedData.PropInstanceList.Count1 + (ymapFile.LODLights?.direction?.Length).GetValueOrDefault() + (ymapFile.DistantLODLights?.positions?.Length).GetValueOrDefault() + (ymapFile.BoxOccluders?.Length ?? 0) + (ymapFile.OccludeModels?.Length ?? 0) + (ymapFile.TimeCycleModifiers?.Length ?? 0);
		if (num > 0)
		{
			return new Result(null, grassInstanceBatches.Length, instances, num);
		}
		ymapFile.GrassInstanceBatches = null;
		try
		{
			return new Result(ymapFile.Save(), grassInstanceBatches.Length, instances, num);
		}
		catch
		{
			return new Result(null, 0, 0, 0);
		}
	}

	public static int CountBatches(byte[] ymapRsc)
	{
		try
		{
			YmapFile ymapFile = new YmapFile();
			ymapFile.Load(ymapRsc);
			return ymapFile.GrassInstanceBatches?.Length ?? 0;
		}
		catch
		{
			return -1;
		}
	}
}
