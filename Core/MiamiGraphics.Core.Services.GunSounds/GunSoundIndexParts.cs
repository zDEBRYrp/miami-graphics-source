using System;

namespace MiamiGraphics.Core.Services.GunSounds;

[Flags]
public enum GunSoundIndexParts
{
	None = 0,
	Game = 1,
	Sounds = 2,
	Containers = 4,
	Weapons = 8,
	All = Game | Sounds | Containers | Weapons
}
