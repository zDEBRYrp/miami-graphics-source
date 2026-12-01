using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Climbs;

public sealed class ClimbPlaceResult
{
	public string Id { get; set; } = "";

	public string Dir { get; set; } = "";

	public string Rel { get; set; } = "";

	public bool FromCache { get; set; }

	public double Seconds { get; set; }

	public List<string> Missing { get; set; } = new List<string>();
}
