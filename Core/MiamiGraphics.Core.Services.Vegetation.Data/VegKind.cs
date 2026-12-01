using System;

namespace MiamiGraphics.Core.Services.Vegetation.Data;

[Flags]
public enum VegKind
{
	None = 0,
	Leaves = 1,
	MapLeaves = 2,
	Cards = 4,
	Hedge = 8,
	HedgePalette = 0x10,
	Green = 0x20,
	Distant = 0x40,
	Lawn = 0x80,
	GroundPalette = 0x100,
	Plants = 0x200,
	Stub = 0x400
}
