namespace MiamiGraphics.Core.Services.Armor;

public sealed class ArmorWorkCharm
{
	public string Id { get; set; } = "";

	public string Image { get; set; } = "";

	public float[] At { get; set; } = new float[3];

	public float[] N { get; set; } = new float[3] { 0f, 0f, 1f };

	public float Size { get; set; } = 0.06f;

	public float Rot { get; set; }

	public bool Ring { get; set; } = true;

	public int Bone { get; set; } = -1;
}
