using System;

namespace MiamiGraphics.Core.Native;

[Flags]
public enum MipFilter : uint
{
	Box = 0u,
	AlphaWeighted = 1u,
	Linear = 2u,
	KeepCoverage = 4u
}
