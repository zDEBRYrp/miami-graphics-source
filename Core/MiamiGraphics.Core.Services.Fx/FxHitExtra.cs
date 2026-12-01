using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxHitExtra
{
	public string Zone { get; set; } = "body";

	public string Side { get; set; } = "front";

	public string Effect { get; set; } = "";

	public FxHitLayer Layer { get; set; } = new FxHitLayer();

	public List<string>? Groups { get; set; }

	public string? State { get; set; }

	public bool Matches(string table, int column)
	{
		if (State != null && FxHitState.Of(table) != State)
		{
			return false;
		}
		if (Groups != null)
		{
			string text = FxHitGroup.Of(column);
			if (text != null)
			{
				return Groups.Contains(text);
			}
			return false;
		}
		return true;
	}
}
