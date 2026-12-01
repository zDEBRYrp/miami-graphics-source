using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Sky;

public sealed class SkyEditorState
{
	[JsonPropertyName("settings")]
	public SkyEditorSettings Settings { get; set; } = new SkyEditorSettings();

	[JsonPropertyName("appliedAt")]
	public DateTimeOffset? AppliedAt { get; set; }

	[JsonPropertyName("files")]
	public Dictionary<string, SkyEditorFileState> Files { get; set; } = new Dictionary<string, SkyEditorFileState>(StringComparer.OrdinalIgnoreCase);

	[JsonPropertyName("objects")]
	public bool Objects { get; set; }
}
