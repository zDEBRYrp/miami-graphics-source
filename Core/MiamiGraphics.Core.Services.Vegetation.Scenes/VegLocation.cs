using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public sealed class VegLocation
{
	[JsonPropertyName("id")]
	public string Id { get; set; } = "";

	[JsonPropertyName("name")]
	public string Name { get; set; } = "";

	[JsonPropertyName("district")]
	public string? District { get; set; }

	[JsonPropertyName("centre")]
	public float[] Centre { get; set; } = new float[3];

	[JsonPropertyName("radius")]
	public float Radius { get; set; } = 160f;

	[JsonPropertyName("horizon")]
	public float Horizon { get; set; } = 1200f;

	[JsonPropertyName("lodBand")]
	public float LodBand { get; set; } = 600f;

	[JsonPropertyName("cameras")]
	public List<VegCamera> Cameras { get; set; } = new List<VegCamera>();

	[JsonPropertyName("archetypes")]
	public List<string> Archetypes { get; set; } = new List<string>();

	[JsonPropertyName("files")]
	public List<VegLocationFile> Files { get; set; } = new List<VegLocationFile>();

	[JsonPropertyName("parents")]
	public Dictionary<string, string> Parents { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	[JsonPropertyName("nursery")]
	public VegNursery? Nursery { get; set; }

	[JsonPropertyName("stats")]
	public VegLocationStats? Stats { get; set; }

	[JsonIgnore]
	public bool Synthetic => Nursery != null;

	[JsonIgnore]
	public Vector3 CentreV => new Vector3(Centre[0], Centre[1], (Centre.Length > 2) ? Centre[2] : 0f);

	public IEnumerable<VegLocationFile> OfRole(string role)
	{
		return Files.Where((VegLocationFile f) => f.Role == role);
	}

	public IEnumerable<string> IndexNames()
	{
		return Files.Select((VegLocationFile f) => (!string.IsNullOrEmpty(f.At)) ? f.At : f.Name);
	}
}
