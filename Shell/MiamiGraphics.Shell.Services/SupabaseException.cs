using System;

namespace MiamiGraphics.Shell.Services;

public sealed class SupabaseException : Exception
{
	public SupabaseErrorKind Kind { get; }

	public int? StatusCode { get; }

	public bool SessionRejected { get; init; }

	public SupabaseException(SupabaseErrorKind kind, string message, int? statusCode = null, Exception? inner = null)
		: base(message, inner)
	{
		Kind = kind;
		StatusCode = statusCode;
	}
}
