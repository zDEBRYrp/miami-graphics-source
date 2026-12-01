using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxHitArmour
{
	public const string Same = "same";

	public const string Form = "form";

	public const string None = "none";

	public const string Own = "own";

	public static readonly IReadOnlyList<string> Modes = new string[4] { "same", "form", "none", "own" };

	public string Mode { get; set; } = "same";

	public string? Effect { get; set; }

	public FxHitLayer? Layer { get; set; }
}
