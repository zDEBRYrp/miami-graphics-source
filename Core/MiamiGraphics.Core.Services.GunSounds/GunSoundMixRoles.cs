using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class GunSoundMixRoles
{
	public const string Body = "body";

	public const string Mech = "mech";

	public const string Bass = "bass";

	public const string Tail = "tail";

	public const string Extra = "extra";

	public static readonly IReadOnlyList<string> All = new string[5] { "body", "mech", "bass", "tail", "extra" };

	public static string Normalize(string? role)
	{
		return All.FirstOrDefault((string r) => string.Equals(r, role, StringComparison.OrdinalIgnoreCase)) ?? "extra";
	}
}
