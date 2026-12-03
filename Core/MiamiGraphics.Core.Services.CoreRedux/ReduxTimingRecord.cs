using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed class ReduxTimingRecord
{
	public DateTime AtUtc { get; init; } = DateTime.UtcNow;

	public string Path { get; init; } = "legacy";

	public string Result { get; init; } = "ok";

	public string? Reason { get; init; }

	public string ReduxId { get; init; } = "";

	public long ReduxBytes { get; init; }

	public string? PatchSource { get; init; }

	public string? PatchSet { get; init; }

	public string? CleanReason { get; init; }

	public string? CleanDetail { get; init; }

	public string? CleanRules { get; init; }

	public string? TracerPath { get; init; }

	public string? TracerReason { get; init; }

	public string? TracerDetail { get; init; }

	public long TotalMs { get; init; }

	public long WaitMs { get; init; }

	public IReadOnlyList<KeyValuePair<string, long>> Stages { get; init; } = Array.Empty<KeyValuePair<string, long>>();

	public IReadOnlyList<KeyValuePair<string, long>> Substages { get; init; } = Array.Empty<KeyValuePair<string, long>>();

	public string? CoreMode { get; init; }

	public long CoreMs { get; init; }

	public IReadOnlyList<KeyValuePair<string, long>> CorePhases { get; init; } = Array.Empty<KeyValuePair<string, long>>();

	public long RpfBytesAfter { get; init; }

	public string MgVersion { get; init; } = "";

	public string Branch { get; init; } = "public";

	public string CoreVersion { get; init; } = "";

	public string Sanitizer { get; init; } = "none";

	public long SanitizeMs { get; init; }

	public long SanitizeRemoved { get; init; }

	public long SanitizeShrunk { get; init; }

	public long SanitizePacks { get; init; }

	public string? SanitizeRefused { get; init; }

	public IReadOnlyList<ReduxTimingPart> Parts { get; init; } = Array.Empty<ReduxTimingPart>();

	public string ToJson()
	{
		using MemoryStream memoryStream = new MemoryStream();
		using (Utf8JsonWriter utf8JsonWriter = new Utf8JsonWriter(memoryStream))
		{
			utf8JsonWriter.WriteStartObject();
			utf8JsonWriter.WriteNumber("schema", 2);
			utf8JsonWriter.WriteString("at", AtUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));
			utf8JsonWriter.WriteString("path", Path);
			utf8JsonWriter.WriteString("result", Result);
			if (Reason != null)
			{
				utf8JsonWriter.WriteString("reason", Reason);
			}
			utf8JsonWriter.WriteString("redux_id", ReduxId);
			utf8JsonWriter.WriteNumber("redux_bytes", ReduxBytes);
			if (PatchSource != null)
			{
				utf8JsonWriter.WriteString("patch_source", PatchSource);
			}
			if (PatchSet != null)
			{
				utf8JsonWriter.WriteString("patch_set", PatchSet);
			}
			if (CleanReason != null)
			{
				utf8JsonWriter.WriteString("clean_reason", CleanReason);
			}
			if (CleanDetail != null)
			{
				utf8JsonWriter.WriteString("clean_detail", CleanDetail);
			}
			if (CleanRules != null)
			{
				utf8JsonWriter.WriteString("clean_rules", CleanRules);
			}
			if (TracerPath != null)
			{
				utf8JsonWriter.WriteString("tracer", TracerPath);
			}
			if (TracerReason != null)
			{
				utf8JsonWriter.WriteString("tracer_reason", TracerReason);
			}
			if (TracerDetail != null)
			{
				utf8JsonWriter.WriteString("tracer_detail", TracerDetail);
			}
			utf8JsonWriter.WriteNumber("total_ms", TotalMs);
			utf8JsonWriter.WriteNumber("wait_ms", WaitMs);
			WritePairs(utf8JsonWriter, "stages", Stages);
			if (Substages.Count > 0)
			{
				WritePairs(utf8JsonWriter, "substages", Substages);
			}
			if (CoreMode != null)
			{
				utf8JsonWriter.WriteString("core_mode", CoreMode);
			}
			utf8JsonWriter.WriteNumber("core_ms", CoreMs);
			WritePairs(utf8JsonWriter, "core_phases", CorePhases);
			utf8JsonWriter.WriteNumber("rpf_bytes_after", RpfBytesAfter);
			utf8JsonWriter.WriteString("mg_version", MgVersion);
			utf8JsonWriter.WriteString("branch", Branch);
			utf8JsonWriter.WriteString("core_version", CoreVersion);
			utf8JsonWriter.WriteString("sanitizer", Sanitizer);
			utf8JsonWriter.WriteNumber("sanitize_ms", SanitizeMs);
			utf8JsonWriter.WriteNumber("sanitize_removed", SanitizeRemoved);
			utf8JsonWriter.WriteNumber("sanitize_shrunk", SanitizeShrunk);
			utf8JsonWriter.WriteNumber("sanitize_packs", SanitizePacks);
			if (SanitizeRefused != null)
			{
				utf8JsonWriter.WriteString("sanitize_refused", SanitizeRefused);
			}
			if (Parts.Count > 0)
			{
				utf8JsonWriter.WriteStartArray("parts");
				foreach (ReduxTimingPart part in Parts)
				{
					utf8JsonWriter.WriteStartObject();
					utf8JsonWriter.WriteString("key", part.Key);
					utf8JsonWriter.WriteNumber("ms", part.Ms);
					utf8JsonWriter.WriteString("via", part.Via);
					utf8JsonWriter.WriteBoolean("ok", part.Ok);
					utf8JsonWriter.WriteEndObject();
				}
				utf8JsonWriter.WriteEndArray();
			}
			utf8JsonWriter.WriteEndObject();
		}
		return Encoding.UTF8.GetString(memoryStream.ToArray());
	}

	private static void WritePairs(Utf8JsonWriter w, string name, IReadOnlyList<KeyValuePair<string, long>> pairs)
	{
		w.WriteStartArray(name);
		foreach (var (value, value2) in pairs)
		{
			w.WriteStartObject();
			w.WriteString("key", value);
			w.WriteNumber("ms", value2);
			w.WriteEndObject();
		}
		w.WriteEndArray();
	}

	public string ToLogLine()
	{
		StringBuilder stringBuilder = new StringBuilder("[MgCore] redux");
		stringBuilder.Append(" path=").Append(Path).Append(" result=")
			.Append(Result);
		if (Reason != null)
		{
			stringBuilder.Append(" reason=").Append(Reason);
		}
		stringBuilder.Append(" total_ms=").Append(TotalMs);
		stringBuilder.Append(" sanitize=").Append(Sanitizer).Append(" sanitize_ms=")
			.Append(SanitizeMs);
		if (Sanitizer != "none")
		{
			stringBuilder.Append(" sanitize_removed=").Append(SanitizeRemoved).Append(" sanitize_shrunk=")
				.Append(SanitizeShrunk)
				.Append(" sanitize_packs=")
				.Append(SanitizePacks);
		}
		if (SanitizeRefused != null)
		{
			stringBuilder.Append(" sanitize_refused=").Append(SanitizeRefused.Replace(' ', '_'));
		}
		stringBuilder.Append(" wait_ms=").Append(WaitMs);
		stringBuilder.Append(" redux=").Append(ReduxId).Append(" redux_bytes=")
			.Append(ReduxBytes);
		if (PatchSource != null)
		{
			stringBuilder.Append(" patch=").Append(PatchSource);
		}
		if (PatchSet != null)
		{
			stringBuilder.Append(" set=").Append(PatchSet);
		}
		if (CleanRules != null)
		{
			stringBuilder.Append(" set_rules=").Append(CleanRules);
		}
		if (CleanReason != null)
		{
			stringBuilder.Append(" set_reason=").Append(CleanReason).Append((CleanDetail == null) ? "" : ("(" + CleanDetail.Replace(' ', '_') + ")"));
		}
		if (TracerPath != null)
		{
			stringBuilder.Append(" tracer=").Append(TracerPath);
		}
		if (TracerReason != null)
		{
			stringBuilder.Append(" tracer_reason=").Append(TracerReason).Append((TracerDetail == null) ? "" : ("(" + TracerDetail.Replace(' ', '_') + ")"));
		}
		if (Stages.Count > 0)
		{
			stringBuilder.Append(" stages=").Append(Join(Stages));
		}
		if (Substages.Count > 0)
		{
			stringBuilder.Append(" sub=").Append(Join(Substages));
		}
		if (CoreMode != null)
		{
			stringBuilder.Append(" core_mode=").Append(CoreMode);
		}
		if (CoreMs > 0)
		{
			stringBuilder.Append(" core_ms=").Append(CoreMs);
		}
		if (CorePhases.Count > 0)
		{
			stringBuilder.Append(" core_phases=").Append(Join(CorePhases));
		}
		if (RpfBytesAfter > 0)
		{
			stringBuilder.Append(" rpf_bytes=").Append(RpfBytesAfter);
		}
		if (Parts.Count > 0)
		{
			stringBuilder.Append(" parts=").Append(string.Join(",", Parts.Select((ReduxTimingPart p) => p.Key.Replace(' ', '_').Replace(',', ';') + ":" + p.Ms.ToString(CultureInfo.InvariantCulture) + "(" + p.Via + (p.Ok ? "" : ",fail") + ")")));
		}
		stringBuilder.Append(" mg=").Append((MgVersion.Length == 0) ? "?" : MgVersion).Append('/')
			.Append(Branch);
		stringBuilder.Append(" core=").Append((CoreVersion.Length == 0) ? "-" : CoreVersion.Replace(' ', '_'));
		return stringBuilder.ToString();
	}

	private static string Join(IReadOnlyList<KeyValuePair<string, long>> pairs)
	{
		return string.Join(",", pairs.Select((KeyValuePair<string, long> p) => p.Key.Replace(' ', '_').Replace(',', ';') + ":" + p.Value.ToString(CultureInfo.InvariantCulture)));
	}
}
