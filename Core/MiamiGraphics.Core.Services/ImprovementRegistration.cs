using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public sealed class ImprovementRegistration
{
	public string Pack { get; set; } = "";

	public string Device { get; set; } = "";

	public string ChangeSet { get; set; } = "";

	public int SubPackCount { get; set; } = 1;

	public List<string> Rpf { get; set; } = new List<string>();

	public List<string> Ityp { get; set; } = new List<string>();

	public string ContentBaseFile { get; set; } = "";

	public string Setup2BaseFile { get; set; } = "";
}
