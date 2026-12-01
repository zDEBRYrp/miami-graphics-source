using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class ArmorWork
{
	public int Version { get; set; } = 1;

	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	public DateTime CreatedAt { get; set; }

	public DateTime UpdatedAt { get; set; }

	public ArmorWorkOrigin Origin { get; set; } = new ArmorWorkOrigin();

	public string? SourceKey { get; set; }

	public int Gloss { get; set; } = 100;

	public Dictionary<string, ArmorWorkGender> Genders { get; set; } = new Dictionary<string, ArmorWorkGender>();

	public string? PublishedId { get; set; }

	public string? InstalledHash { get; set; }

	public ArmorWorkGender? Gender(char g)
	{
		if (!Genders.TryGetValue(g.ToString(), out ArmorWorkGender value))
		{
			return null;
		}
		return value;
	}
}
