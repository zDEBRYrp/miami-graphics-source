using System.Collections.Generic;

namespace MiamiGraphics.Shell.Admin;

public sealed class ReduxComponentInfo
{
	public bool IsFound { get; set; }

	public string SourceRpf { get; set; } = string.Empty;

	public List<string> InternalPaths { get; set; } = new List<string>();

	public List<string> Flags { get; set; } = new List<string>();
}
