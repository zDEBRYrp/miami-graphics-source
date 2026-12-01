using System.Collections.Generic;

namespace MiamiGraphics.Core.Parser;

public class ResolvedComponentMap
{
	public Dictionary<string, ComponentInfo> Components { get; set; } = new Dictionary<string, ComponentInfo>();
}
