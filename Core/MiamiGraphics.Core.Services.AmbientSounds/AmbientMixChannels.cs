using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.AmbientSounds;

public static class AmbientMixChannels
{
	public const int MinDb = -30;

	public const int MaxDb = 6;

	public const int OffDb = -100;

	public const short Silence = -10000;

	public const short Loudest = 4400;

	public static readonly IReadOnlyList<string> Groups = new string[5] { "traffic", "city", "nature", "weather", "people" };

	public static readonly IReadOnlyList<AmbientChannel> All = new AmbientChannel[21]
	{
		C("engines", "traffic", 4156772946u, 266876274u, 4102939571u, 431436680u, 325435029u, 3053929855u, 1473309549u, 2812351357u, 2730342635u, 607318229u, 1782438305u),
		C("tyres", "traffic", 3141782289u, 1315521004u, 1011082280u, 787291402u, 915193969u, 3187816841u),
		C("horns", "traffic", 3310407619u, 1875957285u),
		C("sirens", "traffic", 3312980540u),
		C("aircraft", "traffic", 360518393u, 3565904205u, 2496384807u, 2880809343u, 450576074u, 2745068879u, 2970811186u, 3161634283u, 1051882386u, 1203937907u, 1667320121u),
		C("trains", "traffic", 2900951834u, 1867949532u, 3957967078u, 1353825976u, 400861892u, 732117993u, 1823905713u, 343703808u),
		C("streets", "city", 605434024u, 1491434978u),
		C("industry", "city", 3601034378u),
		C("music", "city", 4061751802u),
		C("alarms", "city", 2563970085u),
		C("fire", "city", 3540648811u, 3795113672u),
		C("noise", "nature", 2253040313u),
		C("birds", "nature", 2111673525u),
		C("insects", "nature", 1516192474u, 64198481u),
		C("animals", "nature", 1819550818u),
		C("water", "nature", 3756642183u, 951624891u),
		C("wind", "weather", 3506430202u, 480273725u),
		C("rain", "weather", 973848687u, 646232623u, 633103322u),
		C("thunder", "weather", 1377523001u),
		C("crowd", "people", 4118533336u),
		C("footsteps", "people", 840267124u, 963865169u, 1063621860u, 3899520063u, 475033713u, 4072882798u)
	};

	public static readonly IReadOnlyDictionary<uint, string> CategoryNames = new Dictionary<uint, string>
	{
		[4156772946u] = "vehicles_engines",
		[4102939571u] = "vehicles_engines_transmission",
		[607318229u] = "vehicles_engines_loud",
		[3141782289u] = "vehicles_wheels",
		[1315521004u] = "vehicles_brakes",
		[1011082280u] = "vehicles_wheels_skids",
		[3187816841u] = "vehicles_wheels_loud",
		[3310407619u] = "vehicles_horns",
		[1875957285u] = "vehicles_horns_loud",
		[3312980540u] = "vehicles_sirens",
		[360518393u] = "vehicles_planes",
		[3565904205u] = "vehicles_helis",
		[2496384807u] = "vehicles_planes_jet",
		[2745068879u] = "vehicles_planes_distant",
		[1051882386u] = "vehicles_helis_rotor",
		[1203937907u] = "vehicles_helis_distant",
		[2900951834u] = "vehicles_train",
		[1867949532u] = "vehicles_boats",
		[400861892u] = "vehicles_train_brakes",
		[1823905713u] = "vehicles_boats_engines",
		[343703808u] = "vehicles_boats_water",
		[605434024u] = "ambience_general",
		[1491434978u] = "ambience_general_traffic",
		[3601034378u] = "ambience_industrial",
		[4061751802u] = "ambience_music",
		[2563970085u] = "scripted_alarms",
		[3540648811u] = "fire",
		[3795113672u] = "fire_louder",
		[2253040313u] = "ambience_city_noise",
		[2111673525u] = "ambience_birds",
		[1516192474u] = "ambience_insects",
		[1819550818u] = "animals_vocals",
		[3756642183u] = "water_ocean",
		[951624891u] = "water_river",
		[3506430202u] = "weather_wind",
		[480273725u] = "weather_wind_foliage",
		[973848687u] = "weather_rain",
		[633103322u] = "weather_rain_props",
		[1377523001u] = "weather_thunder",
		[4118533336u] = "ambience_speech",
		[840267124u] = "peds_footsteps"
	};

	private static AmbientChannel C(string id, string group, params uint[] cats)
	{
		return new AmbientChannel(id, group, cats);
	}

	public static AmbientChannel? Find(string? id)
	{
		return All.FirstOrDefault((AmbientChannel c) => string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase));
	}

	public static string CategoryLabel(uint hash)
	{
		if (!CategoryNames.TryGetValue(hash, out string value))
		{
			return $"0x{hash:X8}";
		}
		return value;
	}

	public static int NormalizeLevel(int db)
	{
		if (db >= -30)
		{
			return Math.Min(6, db);
		}
		return -100;
	}

	public static Dictionary<string, int> NormalizeLevels(IReadOnlyDictionary<string, int>? levels)
	{
		Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.Ordinal);
		if (levels == null)
		{
			return dictionary;
		}
		foreach (AmbientChannel c in All)
		{
			KeyValuePair<string, int> keyValuePair = levels.FirstOrDefault((KeyValuePair<string, int> kv) => string.Equals(kv.Key, c.Id, StringComparison.OrdinalIgnoreCase));
			if (keyValuePair.Key != null)
			{
				int num = NormalizeLevel(keyValuePair.Value);
				if (num != 0)
				{
					dictionary[c.Id] = num;
				}
			}
		}
		return dictionary;
	}

	public static short Shifted(short baseVolume, int levelDb)
	{
		if (levelDb > -100)
		{
			return (short)Math.Clamp(baseVolume + levelDb * 100, -10000, 4400);
		}
		return -10000;
	}
}
