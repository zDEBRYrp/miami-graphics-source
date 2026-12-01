using System;

namespace MiamiGraphics.Core.Services.Armor;

public static class ArmorTypes
{
	public static string Key(ArmorType t)
	{
		return t switch
		{
			ArmorType.Light => "light", 
			ArmorType.Heavy => "heavy", 
			ArmorType.SuperHeavy => "superheavy", 
			ArmorType.Service => "service", 
			_ => throw new ArgumentOutOfRangeException("t", t, null), 
		};
	}

	public static bool TryParse(string? key, out ArmorType type)
	{
		type = key?.Trim().ToLowerInvariant() switch
		{
			"light" => ArmorType.Light, 
			"heavy" => ArmorType.Heavy, 
			"superheavy" => ArmorType.SuperHeavy, 
			"service" => ArmorType.Service, 
			_ => (ArmorType)(-1), 
		};
		return Enum.IsDefined(type);
	}

	public static ArmorType Parse(string? key)
	{
		if (!TryParse(key, out var type))
		{
			throw new ArgumentException("Тип брони «" + key + "»: light, heavy, superheavy или service");
		}
		return type;
	}

	public static bool InArmorRpf(ArmorType t)
	{
		if ((uint)(t - 1) <= 1u)
		{
			return true;
		}
		return false;
	}

	public static bool MaleOnly(ArmorType t)
	{
		return t != ArmorType.Light;
	}
}
