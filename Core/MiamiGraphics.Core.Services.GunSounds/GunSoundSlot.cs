using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundSlot
{
	public string Id { get; init; } = "";

	public string Container { get; init; } = "";

	public uint GroupHash { get; init; }

	public List<uint> Variations { get; } = new List<uint>();

	public List<GunSoundSlotUse> UsedBy { get; } = new List<GunSoundSlotUse>();

	public IEnumerable<string> Weapons => UsedBy.Select((GunSoundSlotUse u) => u.Weapon).Distinct(StringComparer.OrdinalIgnoreCase);

	public string Kind => (from u in UsedBy
		select GunSoundSlotKinds.OfField(u.Field) into k
		orderby k switch
		{
			"fire" => 0, 
			"suppressed" => 1, 
			"tail" => 2, 
			_ => 3, 
		}
		select k).FirstOrDefault() ?? "other";

	public string Part => (from u in UsedBy
		select u.Part into p
		orderby p switch
		{
			"start" => 0, 
			"single" => 1, 
			"retrigger" => 2, 
			_ => 3, 
		}
		select p).FirstOrDefault() ?? "single";

	public bool UsedByPlayer => UsedBy.Any((GunSoundSlotUse u) => u.Category == "player");
}
