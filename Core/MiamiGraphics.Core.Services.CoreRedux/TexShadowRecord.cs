using System;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed class TexShadowRecord
{
	public string At { get; init; } = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");

	public string Op { get; init; } = "";

	public string Name { get; init; } = "";

	public string Result { get; set; } = "";

	public long MgMs { get; set; } = -1L;

	public long CoreMs { get; set; } = -1L;

	public string? Mg { get; set; }

	public string? Core { get; set; }

	public string? Note { get; set; }

	public string? Key { get; set; }

	public string? Detail { get; set; }

	public string? MgError { get; set; }

	public string CoreVersion { get; set; } = "";

	public string? LikeCsharp { get; set; }

	public string? Match => CoreShadowJournal.MatchOf(Result, Note);

	public string ToLogLine()
	{
		StringBuilder stringBuilder = new StringBuilder("[MgCore] tex ").Append(Op).Append(' ').Append(Name)
			.Append(" shadow=")
			.Append(Result)
			.Append(" mg_ms=")
			.Append((MgMs < 0) ? "-" : MgMs.ToString())
			.Append(" core_ms=")
			.Append((CoreMs < 0) ? "-" : CoreMs.ToString());
		if (Match != null)
		{
			stringBuilder.Append(" match=").Append(Match);
		}
		if (Note != null)
		{
			stringBuilder.Append(" note=").Append(Note);
		}
		if (LikeCsharp != null)
		{
			stringBuilder.Append(" like_csharp=").Append(LikeCsharp);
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
			utf8JsonWriter.WriteString("result", Result);
			if (MgMs >= 0)
			{
				utf8JsonWriter.WriteNumber("mg_ms", MgMs);
			}
			if (CoreMs >= 0)
			{
				utf8JsonWriter.WriteNumber("core_ms", CoreMs);
			}
			if (Mg != null)
			{
				utf8JsonWriter.WriteString("mg", Mg);
			}
			if (Core != null)
			{
				utf8JsonWriter.WriteString("core", Core);
			}
			if (Match != null)
			{
				utf8JsonWriter.WriteString("match", Match);
			}
			if (Note != null)
			{
				utf8JsonWriter.WriteString("note", Note);
			}
			if (LikeCsharp != null)
			{
				utf8JsonWriter.WriteString("like_csharp", LikeCsharp);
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
