using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services;

public sealed class ScheduleWork
{
	[JsonPropertyName("project")]
	public JsonElement? Project { get; set; }

	[JsonPropertyName("presets")]
	public List<string>? Presets { get; set; }

	[JsonPropertyName("custom")]
	public List<SchedulePlace>? Custom { get; set; }

	[JsonPropertyName("ownSheet")]
	public bool OwnSheet { get; set; }

	[JsonPropertyName("enabled")]
	public bool Enabled { get; set; }

	public List<SchedulePlace> Places()
	{
		HashSet<string> ids = new HashSet<string>(Presets ?? new List<string>(), StringComparer.Ordinal);
		List<SchedulePlace> list = (from p in ScheduleBoards.Presets
			where ids.Contains(p.Id)
			select p.Place).ToList();
		list.AddRange(Custom ?? new List<SchedulePlace>());
		return ScheduleBoards.Normalize(list);
	}
}
