namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed class ReduxCleanSetResult
{
	public bool Used { get; init; }

	public string? Reason { get; init; }

	public string? Detail { get; init; }

	public string? Rules { get; init; }

	public string? PatchSource { get; init; }

	public string? SetDir { get; init; }

	public ReduxCleanPassport? Passport { get; init; }

	internal static ReduxCleanSetResult Original(string reason, string? detail = null, string? rules = null)
	{
		return new ReduxCleanSetResult
		{
			Used = false,
			Reason = reason,
			Detail = detail,
			Rules = rules
		};
	}
}
