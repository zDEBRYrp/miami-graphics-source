using System.Collections.Generic;
using MiamiGraphics.Core.Services.KillFx;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxKillComposer
{
	public static Dictionary<string, string> Build(KillFxSpec spec)
	{
		return KillFxComposer.Build(spec);
	}

	public static Dictionary<string, string> ForPart(FxKillPart part)
	{
		switch (part.Mode)
		{
		case "vanilla":
			return KillFxModifiers.VanillaBlocks();
		case "none":
			return KillFxModifiers.EmptyBlocks();
		case "donor":
			return KillFxModifiers.OnlyKill(part.Blocks ?? new SortedDictionary<string, string>());
		default:
		{
			KillFxLines fx = part.Fx;
			return (fx != null) ? KillFxLinesComposer.Blocks(fx) : Build(part.Spec);
		}
		}
	}
}
