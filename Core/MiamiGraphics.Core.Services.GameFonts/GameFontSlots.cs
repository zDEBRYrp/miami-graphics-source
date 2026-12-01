using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.GameFonts;

public static class GameFontSlots
{
	public sealed record Slot(string Id, string Symbol);

	public static readonly IReadOnlyList<Slot> All = new Slot[8]
	{
		new Slot("text", "$Font2"),
		new Slot("cond", "$Font2_cond"),
		new Slot("cash", "$gtaCash"),
		new Slot("timer", "$Font2_cond_MPTimer"),
		new Slot("numbers", "$FixedWidthNumbers"),
		new Slot("script", "$Font5"),
		new Slot("tag", "$RockstarTAG"),
		new Slot("leaderboard", "$GTAVLeaderboard")
	};

	public static string? SymbolOf(string? id)
	{
		return All.FirstOrDefault((Slot s) => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase))?.Symbol;
	}

	public static string? IdOf(string? symbol)
	{
		return All.FirstOrDefault((Slot s) => string.Equals(s.Symbol, symbol, StringComparison.Ordinal))?.Id;
	}
}
