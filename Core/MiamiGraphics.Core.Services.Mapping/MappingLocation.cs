using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Mapping;

public sealed class MappingLocation
{
	private readonly string? _r2Id;

	public const float ExtraParkDepth = 400f;

	public string Id { get; set; } = "";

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

	public string? SiteId { get; set; }

	public string ShipKey { get; set; } = "";

	public string View { get; set; } = "world";

	public string[] Core { get; set; } = Array.Empty<string>();

	public Regex Signature { get; set; } = new Regex("^$");

	public MappingSite[] Sites { get; set; } = Array.Empty<MappingSite>();

	public string? Mlo { get; set; }

	public (string Token, string View)[] ViewTokens { get; set; } = Array.Empty<(string, string)>();

	public string[] HiddenOutside { get; set; } = Array.Empty<string>();

	public bool Lods { get; set; }

	public bool TexturesOnly { get; set; }

	public bool PackOverVanilla { get; set; }

	public bool GraftInMlo { get; set; }

	public MappingLodBaker.LodRef[] LodStandIns { get; set; } = Array.Empty<MappingLodBaker.LodRef>();

	public string[] LodDaySigns { get; set; } = Array.Empty<string>();

	public bool LodStrict { get; set; }

	public string[] ExtraArchetypes { get; set; } = Array.Empty<string>();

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
