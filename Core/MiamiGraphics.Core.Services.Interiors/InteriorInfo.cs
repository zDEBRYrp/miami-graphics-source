using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Interiors;

public sealed class InteriorInfo
{
	public int V { get; set; } = 1;

	public string Id { get; set; } = "";

	public string Mlo { get; set; } = "";

	public float[] P { get; set; } = new float[3];

	public float[] Q { get; set; } = new float[4] { 0f, 0f, 0f, 1f };

	public List<InteriorRoomInfo> Rooms { get; set; } = new List<InteriorRoomInfo>();

	public List<float[]> Instances { get; set; } = new List<float[]>();

	public List<InteriorCatalogItem> Catalog { get; set; } = new List<InteriorCatalogItem>();

	public List<InteriorLights.Lamp> Lamps { get; set; } = new List<InteriorLights.Lamp>();

	public float ParkZ { get; set; }

	public bool Vanilla { get; set; }
}
