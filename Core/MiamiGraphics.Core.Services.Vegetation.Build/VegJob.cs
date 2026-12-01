using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using MiamiGraphics.Core.Services.Vegetation.Data;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

public sealed class VegJob
{
	public required VegJobKind Kind { get; init; }

	public required string Name { get; init; }

	public string? District { get; init; }

	public VegPlace? Place { get; init; }

	public VegLeafEdit? Leaves { get; set; }

	public IReadOnlyList<string>? Cards { get; set; }

	public IReadOnlyList<string>? Hedges { get; set; }

	public IReadOnlyList<string>? HedgePalettes { get; set; }

	public bool TreePalettes { get; set; }

	public IReadOnlyList<VegGreenTexture>? Green { get; set; }

	public string? Distant { get; set; }

	public IReadOnlyList<string>? Lawns { get; set; }

	public IReadOnlyList<string>? Palettes { get; set; }

	public IReadOnlyList<string>? Plants { get; set; }

	public string? GrassArea { get; set; }

	public string? PlantArea { get; set; }

	public VegGrassEdit? Grass { get; set; }

	public List<string> Parts { get; } = new List<string>();

	public string Look { get; set; } = "";

	public string Spec
	{
		get
		{
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append("kind=").Append(Kind).Append(";name=")
				.Append(Name)
				.Append(";district=")
				.Append(District ?? "-");
			VegPlace? place = Place;
			if (place.HasValue)
			{
				VegPlace valueOrDefault = place.GetValueOrDefault();
				stringBuilder.Append(";place=").Append(FormattableString.Invariant($"{valueOrDefault.Cx},{valueOrDefault.Cy},{valueOrDefault.MinX},{valueOrDefault.MinY},{valueOrDefault.MaxX},{valueOrDefault.MaxY}"));
			}
			if (Leaves != null)
			{
				stringBuilder.Append(";leaves=").Append(Leaves.Group).Append('/')
					.Append(Leaves.Species ?? "-")
					.Append('/')
					.Append(Join(Leaves.Textures));
			}
			if (Cards != null)
			{
				stringBuilder.Append(";cards=").Append(Join(Cards));
			}
			if (Hedges != null)
			{
				stringBuilder.Append(";hedges=").Append(Join(Hedges));
			}
			if (HedgePalettes != null)
			{
				stringBuilder.Append(";hedgePalettes=").Append(Join(HedgePalettes));
			}
			if (TreePalettes)
			{
				stringBuilder.Append(";treePalettes");
			}
			if (Green != null)
			{
				stringBuilder.Append(";green=").Append(string.Join(",", Green.Select((VegGreenTexture g) => $"{g.Texture}:{g.Image}:{(g.Tint ? 1 : 0)}")));
			}
			if (Distant != null)
			{
				stringBuilder.Append(";distant=").Append(Distant);
			}
			if (Lawns != null)
			{
				stringBuilder.Append(";lawns=").Append(Join(Lawns));
			}
			if (Palettes != null)
			{
				stringBuilder.Append(";palettes=").Append(Join(Palettes));
			}
			if (Plants != null)
			{
				stringBuilder.Append(";plants=").Append(Join(Plants)).Append('@')
					.Append(PlantArea ?? "-");
			}
			if (GrassArea != null)
			{
				stringBuilder.Append(";grassArea=").Append(GrassArea);
			}
			VegGrassEdit grass = Grass;
			if ((object)grass != null)
			{
				stringBuilder.Append(FormattableString.Invariant($";grass={grass.Flowers},{grass.Colour},{grass.Density},{grass.Height},{grass.Reach}"));
			}
			return stringBuilder.ToString();
		}
	}

	public bool HasWork
	{
		get
		{
			if (Kind == VegJobKind.Game && !(Leaves != null) && Cards == null && Hedges == null && HedgePalettes == null && !TreePalettes && Green == null && Distant == null && Lawns == null && Palettes == null)
			{
				return Plants != null;
			}
			return true;
		}
	}

	private static string Join(IReadOnlyList<string> list)
	{
		return string.Join(",", list);
	}

	public override string ToString()
	{
		return $"{Kind} {Name} [{string.Join(",", Parts)}]";
	}
}
