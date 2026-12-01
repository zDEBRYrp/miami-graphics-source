using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.AmbientSounds;

public sealed class AmbientPendingBank
{
	public string ArchiveDisk { get; set; } = "";

	public string ArchiveRel { get; set; } = "";

	public string Inner { get; set; } = "";

	public string Prev { get; set; } = "";

	public string Sha { get; set; } = "";

	public string Before { get; set; } = "";

	public List<string> Waves { get; set; } = new List<string>();

	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
	public bool Restore { get; set; }

	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
	public bool Unknown { get; set; }

	public Dictionary<string, string>? Files { get; set; }

	public string? Seen { get; set; }
}
