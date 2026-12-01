using System;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundDefiner
{
	public string Kind { get; set; } = "base";

	public string Pack { get; set; } = "";

	public int DlcOrder { get; set; }

	public int? SetupOrder { get; set; }

	public string? ChangeSet { get; set; }

	public string? Group { get; set; }

	[JsonIgnore]
	public bool IsCompatStartup
	{
		get
		{
			if (Kind == "compat")
			{
				return string.Equals(Group, "GROUP_STARTUP", StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}
	}
}
