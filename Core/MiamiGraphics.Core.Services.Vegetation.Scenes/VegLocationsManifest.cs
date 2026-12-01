using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public sealed class VegLocationsManifest
{
	[JsonPropertyName("version")]
	public int Version { get; set; } = 1;

	[JsonPropertyName("game")]
	public string Game { get; set; } = "";

	[JsonPropertyName("created")]
	public string Created { get; set; } = "";

	[JsonPropertyName("locations")]
	public List<VegLocation> Locations { get; set; } = new List<VegLocation>();

	[JsonIgnore]
	public string Sha256 { get; set; } = "";

	public VegLocation? Find(string id)
	{
		return Locations.FirstOrDefault((VegLocation l) => string.Equals(l.Id, id, StringComparison.OrdinalIgnoreCase));
	}

	public IEnumerable<string> IndexNames()
	{
		return Locations.SelectMany((VegLocation l) => l.IndexNames()).Distinct(StringComparer.OrdinalIgnoreCase);
	}
}
