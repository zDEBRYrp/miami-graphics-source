using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed class CoreReduxResult
{
	public CoreReduxKind Kind { get; set; }

	public string? ReasonKey { get; set; }

	public string Message { get; set; } = "";

	public bool Attempted { get; set; }

	public string CoreVersion { get; set; } = "";

	public string? Mode { get; set; }

	public long CoreMs { get; set; }

	public IReadOnlyList<KeyValuePair<string, long>> Phases { get; set; } = Array.Empty<KeyValuePair<string, long>>();

	public long SizeAfter { get; set; }

	public bool CompactRecommended { get; set; }

	public bool Compacted { get; set; }

	public long CompactMs { get; set; }

	public IReadOnlyList<string> Warnings { get; set; } = Array.Empty<string>();

	public string Sanitizer { get; set; } = "none";

	public long SanitizeMs { get; set; }

	public long SanitizeRemoved { get; set; }

	public long SanitizeShrunk { get; set; }

	public long SanitizePacks { get; set; }

	public string? SanitizeRefused { get; set; }

	public static CoreReduxResult Skip(string key, string message)
	{
		return new CoreReduxResult
		{
			Kind = CoreReduxKind.Fallback,
			ReasonKey = key,
			Message = message
		};
	}
}
