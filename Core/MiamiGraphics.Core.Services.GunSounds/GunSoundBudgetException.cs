using System;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundBudgetException : InvalidOperationException
{
	public string WeaponKey { get; }

	public int Bytes { get; }

	public int Limit => 383588;

	public GunSoundBudgetException(string weaponKey, int bytes)
		: base($"Звуки ствола {weaponKey} не влезают в банк: {bytes:N0} Б при пределе {383588:N0} Б " + "даже после пережатия до 16 кГц. Выберите звук короче.")
	{
		WeaponKey = weaponKey;
		Bytes = bytes;
	}
}
