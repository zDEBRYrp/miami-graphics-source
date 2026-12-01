using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.GameCrash;

public sealed class GameCrashRecord
{
	public string Id { get; set; } = "";

	public DateTime AtUtc { get; set; }

	public string Where { get; set; } = "unknown";

	public string Kind { get; set; } = "crash";

	public string Process { get; set; } = "";

	public string ProcessVersion { get; set; } = "";

	public string Module { get; set; } = "";

	public string ModuleVersion { get; set; } = "";

	public bool ModuleIsSystem { get; set; }

	public string Exception { get; set; } = "";

	public string Offset { get; set; } = "";

	public string ReasonCode { get; set; } = "unknown";

	public Dictionary<string, string> ReasonParams { get; set; } = new Dictionary<string, string>();

	public int? UptimeSec { get; set; }

	public List<string> Sources { get; set; } = new List<string>();

	public List<string> NamedFiles { get; set; } = new List<string>();

	public List<CrashEvidence> Evidence { get; set; } = new List<CrashEvidence>();

	public List<CrashSuspect> Suspects { get; set; } = new List<CrashSuspect>();
}
