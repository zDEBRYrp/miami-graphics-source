using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed record FxMuzzleOrder(string Name, string Donor, string Kind, string? Colour, double Count, double Speed, double Size)
{
	public string Key => FxJson.Write(new SortedDictionary<string, object>(StringComparer.Ordinal)
	{
		["kind"] = Kind,
		["colour"] = Colour,
		["count"] = Count,
		["speed"] = Speed,
		["size"] = Size
	});

	public const string Flash = "flash";

	public const string Smoke = "smoke";
}
