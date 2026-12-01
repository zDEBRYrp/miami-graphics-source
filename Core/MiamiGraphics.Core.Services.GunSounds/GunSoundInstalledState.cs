using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundInstalledState
{
	public int V { get; set; } = 1;

	public JsonNode? Selection { get; set; }

	public string? PackId { get; set; }

	public string? PackName { get; set; }

	public string HostSha { get; set; } = "";

	public string BaseKind { get; set; } = "vanilla";

	public string? GameBuild { get; set; }

	public string AppliedAt { get; set; } = "";

	public List<string> Guns { get; set; } = new List<string>();

	public List<string> Warnings { get; set; } = new List<string>();

	public Dictionary<string, int>? BankBytes { get; set; }

	public Dictionary<string, string>? GunGroups { get; set; }

	public List<string>? NoTailGuns { get; set; }
}
