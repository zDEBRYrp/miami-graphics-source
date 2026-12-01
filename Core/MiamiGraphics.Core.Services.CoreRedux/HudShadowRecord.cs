using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed class HudShadowRecord
{
	public string At { get; init; } = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");

	public string Op { get; init; } = "";

	public string Name { get; init; } = "";

	public long Bytes { get; set; }

	public string Result { get; set; } = "";

	public long MgMs { get; set; } = -1L;

	public long CoreMs { get; set; } = -1L;

	public string? Key { get; set; }

	public string? Detail { get; set; }

	public string? MgError { get; set; }

	public List<string>? Diffs { get; set; }

	public List<string>? FfdecOnly { get; set; }

	public int NewTags { get; set; }

	public int Methods { get; set; }

	public string? Kept { get; set; }

	public string CoreVersion { get; set; } = "";

	public string ToLogLine()
	{
		StringBuilder stringBuilder = new StringBuilder("[MgCore] hud ").Append(Op).Append(' ').Append(Name)
			.Append(" shadow=")
			.Append(Result)
			.Append(" mg_ms=")
			.Append((MgMs < 0) ? "-" : MgMs.ToString())
			.Append(" core_ms=")
			.Append((CoreMs < 0) ? "-" : CoreMs.ToString());
		if (Methods > 0)
		{
			stringBuilder.Append(" methods=").Append(Methods);
		}
		List<string> ffdecOnly = FfdecOnly;
		if (ffdecOnly != null && ffdecOnly.Count > 0)
		{
			stringBuilder.Append(" ffdec_only=").Append(FfdecOnly.Count);
		}
		ffdecOnly = Diffs;
		if (ffdecOnly != null && ffdecOnly.Count > 0)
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
		if (!string.IsNullOrEmpty(MgError))
		{
			stringBuilder.Append(" mg_error=").Append(MgError);
		}
		if (Kept != null)
		{
			stringBuilder.Append(" kept=").Append(Path.GetFileName(Kept));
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
			if (Methods > 0)
			{
				utf8JsonWriter.WriteNumber("methods", Methods);
			}
			if (NewTags > 0)
			{
				utf8JsonWriter.WriteNumber("tags", NewTags);
			}
			Arr(utf8JsonWriter, "diff", Diffs);
			Arr(utf8JsonWriter, "ffdec_only", FfdecOnly);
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
			if (Kept != null)
			{
				utf8JsonWriter.WriteString("kept", Path.GetFileName(Kept));
			}
			if (CoreVersion.Length > 0)
			{
				utf8JsonWriter.WriteString("core_version", CoreVersion);
			}
			utf8JsonWriter.WriteEndObject();
		}
		return Encoding.UTF8.GetString(memoryStream.ToArray());
	}

	private static void Arr(Utf8JsonWriter w, string name, List<string>? v)
	{
		if (v == null || v.Count <= 0)
		{
			return;
		}
		w.WriteStartArray(name);
		foreach (string item in v)
		{
			w.WriteStringValue(item);
		}
		w.WriteEndArray();
	}
}
