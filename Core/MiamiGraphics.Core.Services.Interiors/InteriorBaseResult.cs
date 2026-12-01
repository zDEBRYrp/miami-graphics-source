using System.Collections.Generic;
using System.IO;

namespace MiamiGraphics.Core.Services.Interiors;

public sealed class InteriorBaseResult
{
	public string Id { get; set; } = "";

	public string Dir { get; set; } = "";

	public string Rel { get; set; } = "";

	public bool FromCache { get; set; }

	public bool Vanilla { get; set; }

	public double Seconds { get; set; }

	public List<string> Missing { get; set; } = new List<string>();

	public string SceneDir => Path.Combine(Dir, "scene");

	public string CoreDir => Path.Combine(Dir, "core");

	public string InfoPath => Path.Combine(Dir, "info.json");
}
