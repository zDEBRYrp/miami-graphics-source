using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed class WeaponsShadowRecord
{
	public string At { get; init; } = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");

	public string Op { get; init; } = "";

	public string Name { get; init; } = "";

	public long Bytes { get; set; }

	public string Result { get; set; } = "";

	public long MgMs { get; set; } = -1L;

	public long CoreMs { get; set; } = -1L;

	public int Entries { get; set; }

	public int CoreEntries { get; set; }

	public int FormNotes { get; set; }

	public int Previews { get; set; }

	public int CompactGlb { get; set; }

	public string? Undo { get; set; }

	public string? Key { get; set; }

	public string? Detail { get; set; }

	public string? MgError { get; set; }

	public List<string>? Diffs { get; set; }

	public string CoreVersion { get; set; } = "";

	public string ToLogLine()
	{
		StringBuilder stringBuilder = new StringBuilder("[MgCore] weapons ").Append(Op).Append(' ').Append(Name)
			.Append(" shadow=")
			.Append(Result)
			.Append(" mg_ms=")
			.Append((MgMs < 0) ? "-" : MgMs.ToString())
			.Append(" core_ms=")
			.Append((CoreMs < 0) ? "-" : CoreMs.ToString());
		if (Entries > 0)
		{
			stringBuilder.Append(" entries=").Append(Entries);
		}
		if (FormNotes > 0)
		{
			stringBuilder.Append(" form_notes=").Append(FormNotes);
		}
		if (Undo != null)
		{
			stringBuilder.Append(" undo=").Append(Undo);
		}
		List<string> diffs = Diffs;
		if (diffs != null && diffs.Count > 0)
		{
			stringBuilder.Append(" diff=").Append(Diffs.Count);
		}
		if (Key != null)
		{
			stringBuilder.Append(" key=").Append(Key);
		}
		if (!string.IsNullOrEmpty(Detail))
		{
			stringBuilder.Append(" (").Append(Detail).Append(')');
		}
		if (!string.IsNullOrEmpty(MgError))
		{
			stringBuilder.Append(" mg_error=").Append(MgError);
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
			utf8JsonWriter.WriteString("op", Op);
			utf8JsonWriter.WriteString("name", Name);
			if (Bytes > 0)
			{
				utf8JsonWriter.WriteNumber("bytes", Bytes);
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
			if (Entries > 0)
			{
				utf8JsonWriter.WriteNumber("entries", Entries);
			}
			if (CoreEntries > 0)
			{
				utf8JsonWriter.WriteNumber("core_entries", CoreEntries);
			}
			if (FormNotes > 0)
			{
				utf8JsonWriter.WriteNumber("form_notes", FormNotes);
			}
			if (Previews > 0)
			{
				utf8JsonWriter.WriteNumber("previews", Previews);
			}
			if (CompactGlb > 0)
			{
				utf8JsonWriter.WriteNumber("compact_glb", CompactGlb);
			}
			if (Undo != null)
			{
				utf8JsonWriter.WriteString("undo", Undo);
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
			if (!string.IsNullOrEmpty(MgError))
			{
				utf8JsonWriter.WriteString("mg_error", MgError);
			}
			if (CoreVersion.Length > 0)
			{
				utf8JsonWriter.WriteString("core_version", CoreVersion);
			}
			utf8JsonWriter.WriteEndObject();
		}
		return Encoding.UTF8.GetString(memoryStream.ToArray());
	}
}
