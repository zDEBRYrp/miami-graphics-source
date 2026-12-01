using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundVerifyReport
{
	public List<string> Lines { get; } = new List<string>();

	public List<string> Failures { get; } = new List<string>();

	public int Passed { get; private set; }

	public bool Ok => Failures.Count == 0;

	public void Check(string what, bool ok, string detail = "")
	{
		string item = $"[{(ok ? "PASS" : "FAIL")}] {what}{((detail.Length > 0) ? (" -- " + detail) : "")}";
		Lines.Add(item);
		if (ok)
		{
			Passed++;
		}
		else
		{
			Failures.Add(item);
		}
	}

	public void Info(string s)
	{
		Lines.Add("       " + s);
	}

	public override string ToString()
	{
		return string.Join("\n", Lines) + $"\n{Passed} PASS, {Failures.Count} FAIL";
	}
}
