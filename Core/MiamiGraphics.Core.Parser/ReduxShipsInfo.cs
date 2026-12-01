using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Parser;

public sealed class ReduxShipsInfo
{
	[JsonPropertyName("v")]
	public int V { get; set; } = 3;

	[JsonPropertyName("zalazy")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? Zalazy { get; set; }

	[JsonPropertyName("green_zones")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? GreenZones { get; set; }

	[JsonPropertyName("mcl_ground")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? MclGround { get; set; }

	[JsonPropertyName("prostrel")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? Prostrel { get; set; }

	[JsonPropertyName("capt_zones")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? CaptZones { get; set; }

	[JsonPropertyName("zapretki")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? Zapretki { get; set; }

	[JsonPropertyName("backpack_removal")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? BackpackRemoval { get; set; }

	[JsonPropertyName("optimization")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? Optimization { get; set; }

	[JsonPropertyName("vector_map")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? VectorMap { get; set; }

	[JsonPropertyName("arena_majestic")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? ArenaMajestic { get; set; }

	[JsonPropertyName("arena_gta5rp")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? ArenaGta5rp { get; set; }

	[JsonPropertyName("bus_stops")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? BusStops { get; set; }

	[JsonPropertyName("banners")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? Banners { get; set; }

	[JsonPropertyName("gg_hangar")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? GgHangar { get; set; }

	[JsonPropertyName("gg_lift")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? GgLift { get; set; }

	[JsonPropertyName("lamps")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? Lamps { get; set; }

	[JsonPropertyName("megamall")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? MegaMall { get; set; }

	[JsonPropertyName("gunshop")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? Gunshop { get; set; }

	[JsonPropertyName("booths")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? Booths { get; set; }

	[JsonPropertyName("auchan")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? Auchan { get; set; }

	[JsonPropertyName("bank")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? Bank { get; set; }

	[JsonPropertyName("atms")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? Atms { get; set; }

	[JsonPropertyName("weapons")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? Weapons { get; set; }

	[JsonPropertyName("sounds")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? Sounds { get; set; }

	[JsonPropertyName("flags")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? Flags { get; set; }
}
