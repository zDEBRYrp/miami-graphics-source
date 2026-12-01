using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Billboards;

public sealed class BillboardReport
{
	public int Boards { get; set; }

	public int Sheets { get; set; }

	public int Files { get; set; }

	public int Glow { get; set; }

	public int Copies { get; set; }

	public int Frames { get; set; }

	public List<string> Missing { get; set; } = new List<string>();

	public List<string> Oversize { get; set; } = new List<string>();

	public List<string> Skipped { get; set; } = new List<string>();

	public List<string> Warnings { get; set; } = new List<string>();

	public Dictionary<string, string> Bases { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
