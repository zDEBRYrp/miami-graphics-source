using System.Collections.Generic;

namespace MiamiGraphics.Core.System;

public sealed class HealthCheckReport
{
	public bool OverallOk { get; set; }

	public string UpdateRpfPath { get; set; } = "";

	public long ElapsedMilliseconds { get; set; }

	public List<HealthCheckItem> Items { get; set; } = new List<HealthCheckItem>();
}
