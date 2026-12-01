using System;
using System.Collections.Generic;
using System.Globalization;
using MiamiGraphics.Core.Services.Vegetation.Contract;
using MiamiGraphics.Core.Services.Vegetation.Data;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

public sealed class VegLooks
{
	public static readonly IReadOnlyDictionary<string, GrassFrame> DistrictFrames = new Dictionary<string, GrassFrame>(StringComparer.Ordinal)
	{
		["city"] = GrassFrames.FromBox(-2050.0, -3350.0, 1350.0, 450.0, -164.0, -1005.0),
		["vinewood"] = GrassFrames.FromBox(-1650.0, 250.0, 1650.0, 2150.0, 105.0, 1082.0),
		["chumash"] = GrassFrames.FromBox(-3250.0, -450.0, -1150.0, 2650.0, -2347.0, 1186.0),
		["tataviam"] = GrassFrames.FromBox(850.0, -2750.0, 3350.0, 2750.0, 2036.0, -246.0),
		["harmony"] = GrassFrames.FromBox(-1350.0, 1650.0, 2350.0, 3150.0, 527.0, 2295.0),
		["zancudo"] = GrassFrames.FromBox(-3150.0, 2650.0, 150.0, 4650.0, -1303.0, 3637.0),
		["desert"] = GrassFrames.FromBox(150.0, 1350.0, 3850.0, 4350.0, 1885.0, 3289.0),
		["grapeseed"] = GrassFrames.FromBox(1550.0, 3450.0, 4150.0, 6750.0, 2869.0, 5044.0),
		["paleto"] = GrassFrames.FromBox(-2250.0, 4150.0, 2550.0, 7150.0, 333.0, 5218.0)
	};

	public const string AllArea = "all";

	private readonly Dictionary<string, CompiledEffect> _bySpecies;

	private readonly Dictionary<string, Func<double, double, byte[]>> _fields = new Dictionary<string, Func<double, double, byte[]>>(StringComparer.Ordinal);

	private readonly object _lock = new object();

	public VegProject Project { get; }

	public bool TreesActive { get; }

	public CompiledEffect? TreeCompiled { get; }

	public double TreeFoliage { get; }

	public VegBushStyle? Bush { get; }

	public CompiledEffect? BushCompiled { get; }

	public double BushFoliage { get; }

	public bool BushFollow => Bush?.Follow ?? false;

	public IReadOnlyDictionary<string, CompiledEffect> BySpecies => _bySpecies;

	public VegLooks(VegProject project)
	{
		Project = VegetationProject.Normalize(project);
		TreesActive = VegetationProject.FoliageActive(Project);
		TreeCompiled = (Project.Foliage.Tint ? VegetationColour.CompileEffect(Project.Foliage.Look) : null);
		TreeFoliage = Project.Foliage.Density;
		_bySpecies = new Dictionary<string, CompiledEffect>(StringComparer.Ordinal);
		foreach (var (key, colour) in Project.Foliage.Species)
		{
			_bySpecies[key] = VegetationColour.CompileEffect(new VegLook("solid", colour, "#ffffff", "along", 2.0, 0));
		}
		Bush = VegetationProject.BushStyle(Project);
		if (Bush != null)
		{
			BushCompiled = (Bush.Follow ? TreeCompiled : VegetationColour.CompileEffect(Bush.Look));
			BushFoliage = (Bush.Follow ? TreeFoliage : 100.0);
		}
	}

	public LeafStyle? TreeStyle(double share, string? speciesId)
	{
		CompiledEffect compiledEffect = ((speciesId != null && _bySpecies.TryGetValue(speciesId, out CompiledEffect value)) ? value : TreeCompiled);
		if (compiledEffect == null && !(TreeFoliage < 100.0))
		{
			return null;
		}
		return new LeafStyle(compiledEffect, TreeFoliage, share);
	}

	public LeafStyle? BushStyleFor(double share, bool opaque = false)
	{
		if (Bush == null || (BushCompiled == null && BushFoliage >= 100.0))
		{
			return null;
		}
		if (opaque && BushCompiled == null)
		{
			return null;
		}
		return new LeafStyle(BushCompiled, opaque ? 100.0 : BushFoliage, share);
	}

	public double BushShareOf(string name)
	{
		if (!BushFollow)
		{
			return VegetationColour.BushShare(name);
		}
		return VegetationColour.SpeciesShare("bush");
	}

	public LeafStyle? LeafStyleFor(string group, string name, string? species)
	{
		if (!(group == "bush"))
		{
			return TreeStyle(VegetationColour.SpeciesShare(species ?? ""), species);
		}
		return BushStyleFor(BushShareOf(name));
	}

	public LeafStyle? CardStyle(string texture)
	{
		if (VegetationWorld.IsBushCard(texture))
		{
			return BushStyleFor(BushShareOf(texture));
		}
		string text = VegetationWorld.SpeciesOf(texture);
		return TreeStyle(VegetationColour.SpeciesShare(text), text);
	}

	public LeafStyle? HedgeStyle(string texture)
	{
		return BushStyleFor(BushShareOf(texture), opaque: true);
	}

	public string AreaKey(string? district)
	{
		return VegetationProject.GrassKey(Project, district);
	}

	public VegGrassLook GrassOfKey(string key)
	{
		if (!(key == "all"))
		{
			if (!Project.Grass.Areas.TryGetValue(key, out VegGrassLook value))
			{
				return Project.Grass.All;
			}
			return value;
		}
		return Project.Grass.All;
	}

	public VegGrassLook GrassOf(string? district)
	{
		return GrassOfKey(AreaKey(district));
	}

	public static GrassFrame FrameOfKey(string key)
	{
		if (!(key != "all") || !DistrictFrames.TryGetValue(key, out GrassFrame value))
		{
			return GrassFrames.All;
		}
		return value;
	}

	public GrassFrame FrameOf(string? district)
	{
		return FrameOfKey(AreaKey(district));
	}

	public Func<double, double, byte[]>? FieldOf(string key)
	{
		VegGrassLook vegGrassLook = GrassOfKey(key);
		if (vegGrassLook.Mode != "own")
		{
			return null;
		}
		lock (_lock)
		{
			if (!_fields.TryGetValue(key, out Func<double, double, byte[]> value))
			{
				value = (_fields[key] = GrassColour.Field(vegGrassLook.Look, FrameOfKey(key)));
			}
			return value;
		}
	}

	public string? FileColour(string key, VegPlace? place)
	{
		VegGrassLook vegGrassLook = GrassOfKey(key);
		if (vegGrassLook.Mode != "own")
		{
			return null;
		}
		GrassFrame grassFrame = FrameOfKey(key);
		double centreX = ((double?)place?.Cx) ?? grassFrame.CentreX;
		double centreY = ((double?)place?.Cy) ?? grassFrame.CentreY;
		return GrassColour.FileColour(vegGrassLook.Look, grassFrame, centreX, centreY);
	}

	public static string LookKey(VegLook look)
	{
		return string.Join(",", look.Mode, look.Colour, look.Colour2, look.Direction, look.Width.ToString("R", CultureInfo.InvariantCulture), look.Shift.ToString(CultureInfo.InvariantCulture));
	}

	public static string FrameKey(GrassFrame f)
	{
		return FormattableString.Invariant($"{f.West},{f.South},{f.East},{f.North},{f.CentreX},{f.CentreY},{f.Radius:R}");
	}
}
