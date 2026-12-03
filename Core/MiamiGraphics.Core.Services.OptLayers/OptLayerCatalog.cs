using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.OptLayers;

public static class OptLayerCatalog
{
	public const string Folder = "miami_opt_layers";

	public static readonly Regex TextureName = Rx("^[a-z0-9][a-z0-9._+~-]{0,119}\\.ytd$");

	public static readonly IReadOnlyList<OptLayerDef> All = new OptLayerDef[16]
	{
		new OptLayerDef("grass", "world", OptLayerKind.Container, OptLayerGain.More, null, null, null, OptLayerGrass.GrassYmap, 4194304L, null, null, Gameplay: true),
		new OptLayerDef("litter", "world", OptLayerKind.Entry, OptLayerGain.Some, "common/data/materials/procedural.meta", "common.rpf", "data/materials/procedural.meta", null, 8388608L),
		new OptLayerDef("shelves", "world", OptLayerKind.Container, OptLayerGain.Some, null, null, null, Rx("^v_int_\\d+\\.ytyp$"), 8388608L),
		new OptLayerDef("particles-ambient", "particles", OptLayerKind.Entry, OptLayerGain.Some, "common/data/effects/entityfx.dat", "common.rpf", "data/effects/entityfx.dat", null, 1048576L),
		new OptLayerDef("particles-impacts", "particles", OptLayerKind.Entry, OptLayerGain.Some, "common/data/effects/weaponfx.dat", "common.rpf", "data/effects/weaponfx.dat", null, 1048576L),
		new OptLayerDef("particles-collisions", "particles", OptLayerKind.Entry, OptLayerGain.Some, "common/data/effects/materialfx.dat", "common.rpf", "data/effects/materialfx.dat", null, 1048576L),
		new OptLayerDef("wheel-smoke", "particles", OptLayerKind.Entry, OptLayerGain.Some, "common/data/effects/wheelfx.dat", "common.rpf", "data/effects/wheelfx.dat", null, 1048576L),
		new OptLayerDef("particles-region", "particles", OptLayerKind.Entry, OptLayerGain.Some, "x64/data/effects/vfxregioninfo.ymt", "x64a.rpf", "data/effects/vfxregioninfo.ymt", null, 65536L),
		new OptLayerDef("particles-scripted", "particles", OptLayerKind.Container, OptLayerGain.Some, null, null, null, OptLayerEffects.ScriptedPtfx, 16777216L),
		new OptLayerDef("decals", "screen", OptLayerKind.Entry, OptLayerGain.Visual, "x64/textures/fxdecal.ytd", "x64a.rpf", "textures/fxdecal.ytd", null, 33554432L),
		new OptLayerDef("drug-effects", "screen", OptLayerKind.Entry, OptLayerGain.Visual, "common/data/timecycle/timecycle_mods_4.xml", "common.rpf", "data/timecycle/timecycle_mods_4.xml", null, 16777216L),
		new OptLayerDef("damage-screen", "screen", OptLayerKind.Entry, OptLayerGain.Visual, "common/data/timecycle/timecycle_mods_1.xml", "common.rpf", "data/timecycle/timecycle_mods_1.xml", null, 16777216L),
		new OptLayerDef("textures-128", "textures", OptLayerKind.Container, OptLayerGain.More, null, null, null, TextureName, 16777216L, 128, "textures"),
		new OptLayerDef("textures-64", "textures", OptLayerKind.Container, OptLayerGain.More, null, null, null, TextureName, 16777216L, 64, "textures"),
		new OptLayerDef("textures-32", "textures", OptLayerKind.Container, OptLayerGain.More, null, null, null, TextureName, 16777216L, 32, "textures"),
		new OptLayerDef("textures-16", "textures", OptLayerKind.Container, OptLayerGain.More, null, null, null, TextureName, 16777216L, 16, "textures")
	};

	private static Regex Rx(string p)
	{
		return new Regex(p, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
	}

	public static OptLayerDef? Find(string id)
	{
		return All.FirstOrDefault((OptLayerDef d) => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase));
	}

	public static OptLayerDef Get(string id)
	{
		return Find(id) ?? throw new OptLayerException(OptLayerError.UnknownLayer, id);
	}

	public static IEnumerable<OptLayerDef> ExclusiveWith(string id)
	{
		OptLayerDef d = Get(id);
		if (d.Exclusive != null)
		{
			return All.Where((OptLayerDef o) => o.Exclusive == d.Exclusive && !string.Equals(o.Id, d.Id, StringComparison.OrdinalIgnoreCase));
		}
		return Enumerable.Empty<OptLayerDef>();
	}

	public static bool IsMapTexturePath(string where)
	{
		string text = where.Replace('\\', '/').ToLowerInvariant();
		if (text.Contains("/levels/") && !text.Contains("vehicles.rpf") && !text.Contains("vehiclemods"))
		{
			return !text.Contains("/levels/gta5/vehicles/");
		}
		return false;
	}
}
