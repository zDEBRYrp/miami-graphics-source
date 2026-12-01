using System;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.CrashReports;

public sealed class CrashReport
{
	public const int MaxMessage = 1024;

	public const int MaxStack = 12288;

	public const int MaxContext = 4096;

	public const int MaxLogTail = 6144;

	public const int MaxJsonBytes = 49152;

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		DefaultIgnoreCondition = JsonIgnoreCondition.Never,
		Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
	};

	[JsonPropertyName("id")]
	public string Id { get; set; } = Guid.NewGuid().ToString("N");

	[JsonPropertyName("kind")]
	public string Kind { get; set; } = "exception";

	[JsonPropertyName("source")]
	public string Source { get; set; } = "";

	[JsonPropertyName("fatal")]
	public bool Fatal { get; set; }

	[JsonPropertyName("createdUtc")]
	public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

	[JsonPropertyName("version")]
	public string Version { get; set; } = "";

	[JsonPropertyName("branch")]
	public string Branch { get; set; } = "";

	[JsonPropertyName("os")]
	public string Os { get; set; } = "";

	[JsonPropertyName("gpu")]
	public string Gpu { get; set; } = "";

	[JsonPropertyName("lang")]
	public string Lang { get; set; } = "";

	[JsonPropertyName("elevated")]
	public bool Elevated { get; set; }

	[JsonPropertyName("uptimeSec")]
	public int UptimeSec { get; set; }

	[JsonPropertyName("session")]
	public string Session { get; set; } = "";

	[JsonPropertyName("install")]
	public string Install { get; set; } = "";

	[JsonPropertyName("fingerprint")]
	public string Fingerprint { get; set; } = "";

	[JsonPropertyName("type")]
	public string ExceptionType { get; set; } = "";

	[JsonPropertyName("message")]
	public string Message { get; set; } = "";

	[JsonPropertyName("stack")]
	public string Stack { get; set; } = "";

	[JsonPropertyName("context")]
	public string Context { get; set; } = "";

	[JsonPropertyName("logTail")]
	public string LogTail { get; set; } = "";

	[JsonPropertyName("hangMs")]
	public int HangMs { get; set; }

	[JsonPropertyName("attempts")]
	public int Attempts { get; set; }

	public CrashReport Sanitize()
	{
		CrashReport crashReport = (CrashReport)MemberwiseClone();
		if (string.IsNullOrEmpty(crashReport.Fingerprint))
		{
			crashReport.Fingerprint = CrashFingerprint.Compute(Kind, ExceptionType, Stack);
		}
		crashReport.ExceptionType = CrashScrubber.ScrubAndClip(ExceptionType, 200);
		crashReport.Message = CrashScrubber.ScrubAndClip(Message, 1024);
		crashReport.Stack = CrashScrubber.ScrubAndClip(Stack, 12288);
		crashReport.Context = CrashScrubber.ScrubAndClip(Context, 4096);
		crashReport.LogTail = CrashScrubber.ScrubAndClip(LogTail, 6144);
		crashReport.Gpu = CrashScrubber.ScrubAndClip(Gpu, 120);
		crashReport.Os = CrashScrubber.ScrubAndClip(Os, 120);
		crashReport.Version = Clip(Version, 40);
		crashReport.Branch = Clip(Branch, 20);
		crashReport.Lang = Clip(Lang, 10);
		crashReport.Source = Clip(Source, 30);
		crashReport.Session = Clip(Session, 32);
		crashReport.Install = Clip(Install, 32);
		if (crashReport.ToJson().Length > 49152)
		{
			crashReport.LogTail = "";
		}
		if (crashReport.ToJson().Length > 49152)
		{
			crashReport.Stack = crashReport.Stack.Substring(0, Math.Min(crashReport.Stack.Length, 4096));
		}
		return crashReport;
	}

	private static string Clip(string? s, int n)
	{
		if ((s ?? "").Length > n)
		{
			return s.Substring(0, n);
		}
		return s ?? "";
	}

	public string ToJson()
	{
		return JsonSerializer.Serialize(this, Json);
	}

	public static CrashReport? FromJson(string json)
	{
		try
		{
			return JsonSerializer.Deserialize<CrashReport>(json, Json);
		}
		catch
		{
			return null;
		}
	}

	public static string HashInstall(string? deviceId)
	{
		if (string.IsNullOrWhiteSpace(deviceId))
		{
			return "";
		}
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("mg-crash|" + deviceId))).Substring(0, 16).ToLowerInvariant();
	}
}
