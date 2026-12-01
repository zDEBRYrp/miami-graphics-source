namespace MiamiGraphics.Core.Services.Roads;

public sealed class RoadPartLook
{
	public bool Enabled { get; set; }

	public RoadFillMode Mode { get; set; }

	public string Color { get; set; } = "#4a4a4a";

	public string Color2 { get; set; } = "#2a2a2a";

	public double GradientAngle { get; set; }

	public string? ImageId { get; set; }

	public double PatternRepeat { get; set; } = 2.0;

	public double Brightness { get; set; }

	public double Contrast { get; set; }

	public double Wear { get; set; } = 40.0;

	public double Shading { get; set; } = 70.0;

	public double Clean { get; set; }

	public bool Far { get; set; } = true;
}
