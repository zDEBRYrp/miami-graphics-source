using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundShotAnalysis
{
	public string Weapon { get; set; } = "";

	public string Mode { get; set; } = "normal";

	public string Field { get; set; } = "";

	public uint FieldHash { get; set; }

	public bool IsAuto { get; set; }

	public List<GunSoundLayer> Layers { get; } = new List<GunSoundLayer>();

	public IEnumerable<GunSoundLayer> Main => Layers.Where((GunSoundLayer l) => l.Main);

	public IEnumerable<string> Parts => Layers.Select((GunSoundLayer l) => l.Part).Distinct();

	public IEnumerable<GunSoundLayer> Ranked(string part)
	{
		return from l in Layers
			where l.Part == part && l.Rank >= 0
			orderby l.Rank
			select l;
	}
}
