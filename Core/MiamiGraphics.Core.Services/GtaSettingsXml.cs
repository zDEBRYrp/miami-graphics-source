using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace MiamiGraphics.Core.Services;

public static class GtaSettingsXml
{
	public const long MaxChars = 1048576L;

	public static XDocument Parse(string xml, LoadOptions options = LoadOptions.None)
	{
		using XmlReader reader = XmlReader.Create(new StringReader(xml ?? ""), Settings(options));
		return XDocument.Load(reader, options);
	}

	public static XDocument Load(string path, LoadOptions options = LoadOptions.None)
	{
		using FileStream input = File.OpenRead(path);
		using XmlReader reader = XmlReader.Create(input, Settings(options));
		return XDocument.Load(reader, options);
	}

	private static XmlReaderSettings Settings(LoadOptions options)
	{
		return new XmlReaderSettings
		{
			DtdProcessing = DtdProcessing.Prohibit,
			XmlResolver = null,
			MaxCharactersInDocument = 1048576L,
			IgnoreWhitespace = ((options & LoadOptions.PreserveWhitespace) == 0)
		};
	}
}
