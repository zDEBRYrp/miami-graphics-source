using System.Collections.Generic;
using System.Text.Json;

namespace MiamiGraphics.Core.Services.Climbs;

public sealed class ClimbPlace
{
	public string Id { get; set; } = "";

	public string Label { get; set; } = "";

	public string LabelEn { get; set; } = "";

	public float[] Center { get; set; } = new float[3];

	public float Radius { get; set; }

	public float[] Eye { get; set; } = new float[3];

	public float[] Look { get; set; } = new float[3];

	public List<string> Files { get; set; } = new List<string>();

	public JsonElement Entities { get; set; }

	public string Gtxd { get; set; } = "";

	public List<int> Markers { get; set; } = new List<int>();

	public List<ClimbPin> Pins { get; set; } = new List<ClimbPin>();
}
