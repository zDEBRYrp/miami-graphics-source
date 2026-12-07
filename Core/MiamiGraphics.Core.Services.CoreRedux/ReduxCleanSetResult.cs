namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed class ReduxCleanSetResult
{
	public bool Used { get; set; }

	public string? Reason { get; set; }

	public string? Detail { get; set; }

	public string? Rules { get; set; }

	public string? PatchSource { get; set; }

	public string? SetDir { get; set; }

	public ReduxCleanPassport? Passport { get; set; }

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
