namespace MiamiGraphics.Core.System;

public sealed class HealthCheckItem
{
	public string Name { get; set; } = "";

	public string Category { get; set; } = "";

	public HealthStatus Status { get; set; }

	public string Detail { get; set; } = "";
}
