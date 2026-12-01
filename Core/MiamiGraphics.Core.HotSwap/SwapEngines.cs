namespace MiamiGraphics.Core.HotSwap;

internal static class SwapEngines
{
	private static readonly ISwapEngine ReplaceEngine = new ReplaceSwapEngine();

	private static readonly ISwapEngine CopyEngine = new CopySwapEngine();

	public static ISwapEngine For(HotSwapMethod method)
	{
		if (HotSwapPlan.For(method).Primitive != HotSwapPrimitive.SafeCopy)
		{
			return ReplaceEngine;
		}
		return CopyEngine;
	}

	public static ISwapEngine ForActive(string gtaRoot)
	{
		return For(HotSwapStore.ActiveMethod(gtaRoot));
	}
}
