using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed class LegitShadowRecord
{
	public string At { get; init; } = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");

	public string Name { get; init; } = "";

	public string Id { get; init; } = "";

	public string Result { get; set; } = "";

	public long MgMs { get; set; } = -1L;

	public long CoreMs { get; set; } = -1L;

	public string? Key { get; set; }

	public string? Detail { get; set; }

	public List<string>? Diffs { get; set; }

	public LegitCoreShadow.Snapshot? Mg { get; set; }

	public LegitCoreShadow.Snapshot? Core { get; set; }

	public string CoreVersion { get; set; } = "";

	public string ToLogLine()
	{
		StringBuilder stringBuilder = new StringBuilder("[MgCore] legit ").Append(Name.Replace(' ', '_')).Append(" shadow=").Append(Result)
			.Append(" mg=")
			.Append(Mg?.Verdict ?? "-")
			.Append('/')
			.Append((MgMs < 0) ? "-" : MgMs.ToString())
			.Append("ms")
			.Append(" core=")
			.Append(Core?.Verdict ?? "-")
			.Append('/')
			.Append((CoreMs < 0) ? "-" : CoreMs.ToString())
			.Append("ms");
		if (Mg != null && Core != null)
		{
			stringBuilder.Append(" reasons=").Append(Mg.Reasons.Count).Append('/')
				.Append(Core.Reasons.Count);
		}
		List<string> diffs = Diffs;
		if (diffs != null && diffs.Count > 0)
		{
			stringBuilder.Append(" diff=").Append(string.Join(",", Diffs));
		}
		if (Key != null)
		{
			stringBuilder.Append(" key=").Append(Key);
		}
		if (!string.IsNullOrEmpty(Detail))
		{
			stringBuilder.Append(" (").Append(Detail).Append(')');
		}
		if (CoreVersion.Length > 0)
		{
			stringBuilder.Append(" core_build=").Append(CoreVersion.Replace(' ', '_'));
		}
		return stringBuilder.ToString();
	}

	public string ToJson()
	{
		using MemoryStream memoryStream = new MemoryStream();
		using (Utf8JsonWriter utf8JsonWriter = new Utf8JsonWriter(memoryStream, new JsonWriterOptions
		{
			Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
		}))
		{
			utf8JsonWriter.WriteStartObject();
			utf8JsonWriter.WriteNumber("schema", 1);
			utf8JsonWriter.WriteString("at", At);
			utf8JsonWriter.WriteString("name", Name);
			if (Id.Length > 0)
			{
				utf8JsonWriter.WriteString("id", Id);
			}
			utf8JsonWriter.WriteString("result", Result);
			if (MgMs >= 0)
			{
				utf8JsonWriter.WriteNumber("mg_ms", MgMs);
			}
			if (CoreMs >= 0)
			{
				utf8JsonWriter.WriteNumber("core_ms", CoreMs);
			}
			List<string> diffs = Diffs;
			if (diffs != null && diffs.Count > 0)
			{
				utf8JsonWriter.WriteStartArray("diff");
				foreach (string diff in Diffs)
				{
					utf8JsonWriter.WriteStringValue(diff);
				}
				utf8JsonWriter.WriteEndArray();
			}
			if (Key != null)
			{
				utf8JsonWriter.WriteString("key", Key);
			}
			if (!string.IsNullOrEmpty(Detail))
			{
				utf8JsonWriter.WriteString("detail", Detail);
			}
			Side(utf8JsonWriter, "mg", Mg);
			Side(utf8JsonWriter, "core", Core);
			if (CoreVersion.Length > 0)
			{
				utf8JsonWriter.WriteString("core_version", CoreVersion);
			}
			utf8JsonWriter.WriteEndObject();
		}
		return Encoding.UTF8.GetString(memoryStream.ToArray());
	}

	private static void Side(Utf8JsonWriter w, string name, LegitCoreShadow.Snapshot? s)
	{
		if (s == null)
		{
			return;
		}
		w.WriteStartObject(name);
		w.WriteString("verdict", s.Verdict);
		w.WriteStartArray("reasons");
		foreach (string reason in s.Reasons)
		{
			w.WriteStringValue(reason);
		}
		w.WriteEndArray();
		w.WriteNumber("danger", s.Danger);
		w.WriteNumber("warning", s.Warning);
		w.WriteNumber("changed", s.Changed);
		w.WriteNumber("added", s.Added);
		w.WriteNumber("deleted", s.Deleted);
		w.WriteNumber("checked", s.Checked);
		w.WriteNumber("unverified", s.Unverified);
		w.WriteNumber("findings", s.Findings.Count);
		w.WriteEndObject();
	}
}
