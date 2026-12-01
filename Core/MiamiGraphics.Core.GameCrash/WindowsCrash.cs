using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.GameCrash;

public sealed class WindowsCrash
{
	public DateTime AtUtc { get; set; }

	public string Kind { get; set; } = "crash";

	public string Name { get; set; } = "";

	public string Version { get; set; } = "";

	public string Module { get; set; } = "";

	public string ModuleVersion { get; set; } = "";

	public string Exception { get; set; } = "";

	public string Offset { get; set; } = "";

	public int? Pid { get; set; }

	public DateTime? StartedUtc { get; set; }

	public string AppPath { get; set; } = "";

	public string ModulePath { get; set; } = "";

	public string Bucket { get; set; } = "";

	public int EventId { get; set; }

	public HashSet<string> Sources { get; } = new HashSet<string>(StringComparer.Ordinal);
}
