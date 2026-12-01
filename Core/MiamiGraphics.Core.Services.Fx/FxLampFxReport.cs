namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxLampFxReport
{
	public bool Unchanged { get; set; }

	public bool FromCache { get; set; }

	public bool Built { get; set; }

	public string? Missing { get; set; }

	public int Stripped { get; set; }
}
