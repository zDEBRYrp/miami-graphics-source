using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxHitPlace
{
	public const string Donor = "donor";

	public const string Front = "front";

	public const string Back = "back";

	public const string Both = "both";

	public static readonly IReadOnlyList<string> All = new string[4] { "donor", "front", "back", "both" };
}
