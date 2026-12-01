using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services;

public sealed class ImprovementManifest
{
	public string Schema { get; set; } = "";

	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	public string? Note { get; set; }

	public string? ExclusiveGroup { get; set; }

	public List<ImprovementSlot> Slots { get; set; } = new List<ImprovementSlot>();

	public List<ImprovementUpdateFile> UpdateFiles { get; set; } = new List<ImprovementUpdateFile>();

	public List<ImprovementRegistration> Registration { get; set; } = new List<ImprovementRegistration>();

	public List<string> EntityFx { get; set; } = new List<string>();

	[JsonIgnore]
	public string Dir { get; set; } = "";
}
