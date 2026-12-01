using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

public sealed class VegStaleReport
{
	public List<string> Changed { get; } = new List<string>();

	public List<string> Missing { get; } = new List<string>();

	public List<string> New { get; } = new List<string>();

	public bool InventoryChanged { get; init; }

	public bool BuildChanged { get; init; }

	public bool IsStale
	{
		get
		{
			if (Changed.Count <= 0 && Missing.Count <= 0 && New.Count <= 0 && !InventoryChanged)
			{
				return BuildChanged;
			}
			return true;
		}
	}

	public override string ToString()
	{
		return $"изменено {Changed.Count}, пропало {Missing.Count}, новых {New.Count}, опись {(InventoryChanged ? "другая" : "та же")}, сборка {(BuildChanged ? "другая" : "та же")}";
	}
}
