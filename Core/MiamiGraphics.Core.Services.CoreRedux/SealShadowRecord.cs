using System;
using System.IO;
using System.Text;
using System.Text.Json;

namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed class SealShadowRecord
{
	public string At { get; init; } = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");

	public string Name { get; init; } = "";

	public long Bytes { get; init; }

	public string Result { get; set; } = "";

	public string? AfVia { get; init; }

	public bool? AfOk { get; init; }

	public long AfMs { get; init; } = -1L;

	public long CoreMs { get; set; } = -1L;

	public long CopyMs { get; init; }

	public bool? CoreChanged { get; set; }

	public string? Key { get; set; }

	public string? Detail { get; set; }

	public string? Kept { get; set; }

	public string CoreVersion { get; set; } = "";

	public string ToLogLine()
	{
		StringBuilder stringBuilder = new StringBuilder("[MgCore] seal ").Append(Name.Replace(' ', '_')).Append(" compat ").Append((CoreMs < 0) ? "-" : CoreMs.ToString())
			.Append(" changed=");
		string value;
		if (CoreChanged.HasValue)
		{
			value = (CoreChanged.Value ? "да" : "нет");
		}
		else
		{
			value = "-";
		}
		StringBuilder stringBuilder2 = stringBuilder.Append(value).Append(" shadow=").Append(Result)
			.Append(" bytes=")
			.Append(Bytes);
		if (AfVia != null)
		{
			stringBuilder2.Append(" af=").Append(AfVia).Append((AfOk == false) ? "(failed)" : "");
		}
		if (AfMs >= 0)
		{
			stringBuilder2.Append(" af_ms=").Append(AfMs);
		}
		if (CopyMs > 0)
		{
			stringBuilder2.Append(" copy_ms=").Append(CopyMs);
		}
		if (Key != null)
		{
			stringBuilder2.Append(" key=").Append(Key);
		}
		if (!string.IsNullOrEmpty(Detail))
		{
			stringBuilder2.Append(" (").Append(Detail).Append(')');
		}
		if (Kept != null)
		{
			stringBuilder2.Append(" kept=").Append(Path.GetFileName(Kept));
		}
		if (CoreVersion.Length > 0)
		{
			stringBuilder2.Append(" core=").Append(CoreVersion.Replace(' ', '_'));
		}
		return stringBuilder2.ToString();
	}

	public string ToJson()
	{
		using MemoryStream memoryStream = new MemoryStream();
		using (Utf8JsonWriter utf8JsonWriter = new Utf8JsonWriter(memoryStream))
		{
			utf8JsonWriter.WriteStartObject();
			utf8JsonWriter.WriteNumber("schema", 1);
			utf8JsonWriter.WriteString("at", At);
			utf8JsonWriter.WriteString("name", Name);
			utf8JsonWriter.WriteNumber("bytes", Bytes);
			utf8JsonWriter.WriteString("result", Result);
			if (AfVia != null)
			{
				utf8JsonWriter.WriteString("af", AfVia);
			}
			if (AfOk.HasValue)
			{
				utf8JsonWriter.WriteBoolean("af_ok", AfOk.Value);
			}
			if (AfMs >= 0)
			{
				utf8JsonWriter.WriteNumber("af_ms", AfMs);
			}
			if (CoreMs >= 0)
			{
				utf8JsonWriter.WriteNumber("core_ms", CoreMs);
			}
			if (CopyMs > 0)
			{
				utf8JsonWriter.WriteNumber("copy_ms", CopyMs);
			}
			if (CoreChanged.HasValue)
			{
				utf8JsonWriter.WriteBoolean("core_changed", CoreChanged.Value);
			}
			if (Key != null)
			{
				utf8JsonWriter.WriteString("key", Key);
			}
			if (!string.IsNullOrEmpty(Detail))
			{
				utf8JsonWriter.WriteString("detail", Detail);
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
}
