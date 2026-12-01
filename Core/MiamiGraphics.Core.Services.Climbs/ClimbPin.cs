namespace MiamiGraphics.Core.Services.Climbs;

public sealed class ClimbPin
{
	public int I { get; set; }

	public string M { get; set; } = "";

	public float[] P { get; set; } = new float[3];

	public float[] Q { get; set; } = new float[4] { 0f, 0f, 0f, 1f };

	public float[] S { get; set; } = new float[3] { 1f, 1f, 1f };
}
