using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.Climbs;

public static class ClimbSlots
{
	public sealed record Slot(string Id, string Model, bool Standing, int Places, bool Gta5Rp);

	public static readonly IReadOnlyList<Slot> All = new Slot[11]
	{
		new Slot("arrow", "arrow", Standing: true, 426, Gta5Rp: true),
		new Slot("stay", "stay", Standing: true, 288, Gta5Rp: true),
		new Slot("jump", "jump", Standing: true, 262, Gta5Rp: true),
		new Slot("firstpov", "firstpov", Standing: false, 228, Gta5Rp: true),
		new Slot("thirdpov", "thirdpov", Standing: false, 100, Gta5Rp: true),
		new Slot("rightclick", "rightclick", Standing: false, 25, Gta5Rp: false),
		new Slot("car", "car", Standing: false, 7, Gta5Rp: false),
		new Slot("peoplehere", "peoplehere", Standing: false, 5, Gta5Rp: false),
		new Slot("q", "q", Standing: false, 5, Gta5Rp: true),
		new Slot("teamneed", "teamneed", Standing: false, 4, Gta5Rp: false),
		new Slot("hit", "hit", Standing: false, 2, Gta5Rp: true)
	};

	public static readonly HashSet<string> ModelNames = new HashSet<string>(All.Select((Slot s) => s.Model), StringComparer.OrdinalIgnoreCase);

	public static Slot? Find(string? id)
	{
		return All.FirstOrDefault((Slot s) => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
	}
}
