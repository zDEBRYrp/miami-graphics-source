using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.KillFx;

public static class KillFxLook
{
	public const string GradTop = "grad_top";

	public const string GradBottom = "grad_bottom";

	public const string Full = "full";

	public const string Shift = "shift";

	public const string Mono = "mono";

	public static readonly IReadOnlyCollection<string> All = new string[5] { "grad_top", "grad_bottom", "full", "shift", "mono" };
}
