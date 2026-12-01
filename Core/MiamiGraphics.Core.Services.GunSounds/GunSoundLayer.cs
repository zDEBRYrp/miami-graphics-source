using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundLayer
{
	public string Id { get; init; } = "";

	public uint Node { get; init; }

	public string Part { get; init; } = "single";

	public List<List<GunSoundWaveKey>> Variations { get; } = new List<List<GunSoundWaveKey>>();

	public IEnumerable<GunSoundWaveKey> Waves => Variations.SelectMany((List<GunSoundWaveKey> v) => v).Distinct();

	public int Channels
	{
		get
		{
			if (Variations.Count != 0)
			{
				return Variations.Max((List<GunSoundWaveKey> v) => v.Count);
			}
			return 0;
		}
	}

	public int PathPitchCents { get; init; }

	public double PathVolumeDb { get; init; }

	public int DurationMs { get; set; }

	public double Share { get; set; }

	public int SampleRate { get; set; }

	public int Guns { get; set; }

	public int Rank { get; set; } = -1;

	public bool Main { get; set; }
}
