using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.GameCrash;

public sealed class CrashSuspect
{
	public string Kind { get; set; } = "";

	public string Area { get; set; } = "";

	public string Name { get; set; } = "";

	public DateTime? ChangedAtUtc { get; set; }

	public string Confidence { get; set; } = "low";

	public List<string> Reasons { get; set; } = new List<string>();

	public int CrashesAfter { get; set; }

	public int CrashesBefore { get; set; }
}
