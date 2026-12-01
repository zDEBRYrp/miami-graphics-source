using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxHitTune
{
	public const string HeadSame = "same";

	public const string HeadNone = "none";

	public const string HeadOwn = "own";

	public const int MaxLayersPerZone = 6;

	public const int MaxExtrasPerZone = 5;

	public FxHitLayer Body { get; set; } = new FxHitLayer();

	public bool BodyForm { get; set; } = true;

	public string HeadMode { get; set; } = "same";

	public FxHitLayer? Head { get; set; }

	public List<FxHitExtra> Extras { get; set; } = new List<FxHitExtra>();

	public FxHitArmour? ArmourLight { get; set; }

	public FxHitArmour? ArmourHeavy { get; set; }

	public bool IsNeutral
	{
		get
		{
			if (Body.IsNeutral && BodyForm && HeadMode == "same" && Extras.Count == 0 && (ArmourLight?.Mode ?? "same") == "same")
			{
				return (ArmourHeavy?.Mode ?? "same") == "same";
			}
			return false;
		}
	}

	public bool CoreCompatible
	{
		get
		{
			if (Extras.Count == 0 && BodyForm && ArmourLight == null && ArmourHeavy == null && Body.CoreCompatible)
			{
				return Head?.CoreCompatible ?? true;
			}
			return false;
		}
	}
}
