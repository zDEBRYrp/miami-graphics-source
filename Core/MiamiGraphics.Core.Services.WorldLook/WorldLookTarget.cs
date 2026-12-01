using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.WorldLook;

public sealed record WorldLookTarget(string Kind, string Id, string Group, string Icon, IReadOnlyList<string> Models, IReadOnlyList<string> Dictionaries, string Editable, string? OutFolder = null, bool Dlc = false, IReadOnlyList<string>? Shared = null)
{
	public const int MinEdge = 16;

	private readonly Regex _editable = new Regex(Editable, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public bool IsEditable(string sheet)
	{
		return _editable.IsMatch(sheet ?? "");
	}
}
