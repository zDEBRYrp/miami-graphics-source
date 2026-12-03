using System.Collections.Generic;

namespace MiamiGraphics.Core.Parser;

public sealed class CoverTexStats
{
	public int Count { get; set; }

	public int MaxSide { get; set; }

	public int Diffuse { get; set; }

	public bool Flat { get; set; }

	public bool Transparent => Clear.Count > 0;

	public List<string> Clear { get; set; } = new List<string>();

	public override string ToString()
	{
		if (Count != 0)
		{
			return $"{Count}шт до {MaxSide}{(Flat ? " сплошные" : "")}{(Transparent ? (" прозрачные [" + string.Join(",", Clear) + "]") : "")}";
		}
		return "нет";
	}
}
