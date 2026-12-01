using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.GameCrash;

public sealed class ClientLogCrash
{
	public string Source { get; set; } = "";

	public string File { get; set; } = "";

	public DateTime ModifiedUtc { get; set; }

	public bool Crashed { get; set; }

	public DateTime AtUtc { get; set; }

	public string FatalText { get; set; } = "";

	public List<(string Name, int Count)> Assets { get; set; } = new List<(string, int)>();

	public bool OutOfMemory { get; set; }

	public List<(DateTime AtUtc, string Line)> Hits { get; set; } = new List<(DateTime, string)>();

	public List<string> LastLines { get; set; } = new List<string>();
}
