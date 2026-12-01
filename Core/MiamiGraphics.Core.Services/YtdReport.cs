using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public sealed class YtdReport
{
	public string InternalPath { get; set; }

	public string FileName { get; set; }

	public List<string> InnerTextureNames { get; set; } = new List<string>();

	public string ParseError { get; set; }
}
