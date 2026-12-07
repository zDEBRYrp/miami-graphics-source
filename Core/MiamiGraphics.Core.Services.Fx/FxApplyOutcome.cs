namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxApplyOutcome
{
	public bool Success { get; set; }

	public string? ErrorMessage { get; set; }

	public string Message { get; set; } = "";

	public string? Body { get; set; }

	public FxVerifyResult? Verify { get; set; }

	public int Cores { get; set; }

	public int Metas { get; set; }

	public int Weapons { get; set; }

	public bool Nothing { get; set; }
}
