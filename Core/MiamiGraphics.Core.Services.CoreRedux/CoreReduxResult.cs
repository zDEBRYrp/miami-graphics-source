using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed class CoreReduxResult
{
	public CoreReduxKind Kind { get; init; }

	public string? ReasonKey { get; init; }

	public string Message { get; init; } = "";

	public bool Attempted { get; init; }

	public string CoreVersion { get; init; } = "";

	public string? Mode { get; init; }

	public long CoreMs { get; init; }

	public IReadOnlyList<KeyValuePair<string, long>> Phases { get; init; } = Array.Empty<KeyValuePair<string, long>>();

	public long SizeAfter { get; init; }

	public bool CompactRecommended { get; init; }

	public bool Compacted { get; init; }

	public long CompactMs { get; init; }

	public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();

	public string Sanitizer { get; init; } = "none";

	public long SanitizeMs { get; init; }

	public long SanitizeRemoved { get; init; }

	public long SanitizeShrunk { get; init; }

	public long SanitizePacks { get; init; }

	public string? SanitizeRefused { get; init; }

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
