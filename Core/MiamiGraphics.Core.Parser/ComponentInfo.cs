using System.Collections.Generic;

namespace MiamiGraphics.Core.Parser;

public class ComponentInfo
{
	public bool IsFound { get; set; }

	public string SourceRpf { get; set; }

	public List<string> InternalPaths { get; set; } = new List<string>();

	public List<string> Flags { get; set; } = new List<string>();
}
