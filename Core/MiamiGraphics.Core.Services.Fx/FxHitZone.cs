using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxHitZone
{
	public const string Body = "body";

	public const string Head = "head";

	public static readonly IReadOnlyList<string> All = new string[2] { "body", "head" };
}
