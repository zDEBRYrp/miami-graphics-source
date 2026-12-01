namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxApplyOutcome
{
	public bool Success { get; init; }

	public string? ErrorMessage { get; init; }

	public string Message { get; init; } = "";

	public string? Body { get; init; }

	public FxVerifyResult? Verify { get; init; }

	public int Cores { get; init; }

	public int Metas { get; init; }

	public int Weapons { get; init; }

	public bool Nothing { get; init; }
}
