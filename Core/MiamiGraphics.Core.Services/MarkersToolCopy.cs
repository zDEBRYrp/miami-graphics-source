using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public sealed class MarkersToolCopy
{
	public string Path { get; set; } = "";

	public string OrigSha { get; set; } = "";

	public string OursSha { get; set; } = "";

	public List<string> Touched { get; set; } = new List<string>();

	public Dictionary<string, string> OursFp { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
