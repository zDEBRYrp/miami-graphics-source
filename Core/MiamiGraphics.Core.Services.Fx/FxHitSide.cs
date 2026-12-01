using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxHitSide
{
	public const string Front = "front";

	public const string Back = "back";

	public static readonly IReadOnlyList<string> All = new string[2] { "front", "back" };
}
