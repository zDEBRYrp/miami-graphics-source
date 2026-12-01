using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.GameCrash;

public sealed class GameCrashScanResult
{
	public DateTime ScannedAtUtc { get; set; }

	public int Days { get; set; }

	public bool WindowsLogRead { get; set; }

	public List<GameCrashRecord> Crashes { get; set; } = new List<GameCrashRecord>();

	public List<CrashSuspect> Suspects { get; set; } = new List<CrashSuspect>();

	public int ChangesKnown { get; set; }

	public List<string> Problems { get; set; } = new List<string>();
}
