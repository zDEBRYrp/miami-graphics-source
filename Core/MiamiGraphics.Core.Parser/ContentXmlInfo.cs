using System.Collections.Generic;

namespace MiamiGraphics.Core.Parser;

public class ContentXmlInfo
{
	public List<string> AllFilesToEnable { get; set; } = new List<string>();

	public List<string> CustomRpfs { get; set; } = new List<string>();

	public List<string> DefaultRpfs { get; set; } = new List<string>();

	public string ParseError { get; set; }
}
