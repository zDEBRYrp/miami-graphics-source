using System.Numerics;

namespace MiamiGraphics.Core.Services.Vegetation.Formats;

public sealed class GrassBatch
{
	public int Index { get; init; }

	public Vector3 Min { get; internal set; }

	public Vector3 Max { get; internal set; }

	public Vector3 ScaleRange { get; internal set; }

	public uint Archetype { get; internal set; }

	public uint LodDist { get; internal set; }

	public float LodFadeStartDist { get; internal set; }

	public float LodInstFadeRange { get; internal set; }

	public float OrientToTerrain { get; internal set; }

	public int Count { get; internal set; }

	public int Capacity { get; internal set; }

	internal long At { get; init; }

	internal ulong ListPointer { get; init; }

	public Vector3 WorldOf(in GrassInstance g)
	{
		return new Vector3(Min.X + (float)(int)g.X / 65535f * (Max.X - Min.X), Min.Y + (float)(int)g.Y / 65535f * (Max.Y - Min.Y), Min.Z + (float)(int)g.Z / 65535f * (Max.Z - Min.Z));
	}
}
