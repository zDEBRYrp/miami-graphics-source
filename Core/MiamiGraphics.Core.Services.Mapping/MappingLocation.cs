using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Mapping;

public sealed class MappingLocation
{
	private readonly string? _r2Id;

	public const float ExtraParkDepth = 400f;

	public string Id { get; init; } = "";

	public string R2Id
	{
		get
		{
			return _r2Id ?? Id;
		}
		init
		{
			_r2Id = value;
		}
	}

	public string? SiteId { get; init; }

	public string ShipKey { get; init; } = "";

	public string View { get; init; } = "world";

	public string[] Core { get; init; } = Array.Empty<string>();

	public Regex Signature { get; init; } = new Regex("^$");

	public MappingSite[] Sites { get; init; } = Array.Empty<MappingSite>();

	public string? Mlo { get; init; }

	public (string Token, string View)[] ViewTokens { get; init; } = Array.Empty<(string, string)>();

	public string[] HiddenOutside { get; init; } = Array.Empty<string>();

	public bool Lods { get; init; }

	public bool TexturesOnly { get; init; }

	public bool PackOverVanilla { get; init; }

	public bool GraftInMlo { get; init; }

	public MappingLodBaker.LodRef[] LodStandIns { get; init; } = Array.Empty<MappingLodBaker.LodRef>();

	public string[] LodDaySigns { get; init; } = Array.Empty<string>();

	public bool LodStrict { get; init; }

	public string[] ExtraArchetypes { get; init; } = Array.Empty<string>();

	public bool IsSignature(string fileName)
	{
		return Signature.IsMatch(fileName);
	}

	public bool IsHiddenOutside(string archetype, string? ymap = null)
	{
		if (!HiddenOutside.Contains(archetype, StringComparer.OrdinalIgnoreCase))
		{
			if (View == "interior" && ymap != null)
			{
				return ymap.Contains("fake_interior", StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}
		return true;
	}
}
