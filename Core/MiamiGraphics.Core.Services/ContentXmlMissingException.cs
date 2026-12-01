using System;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services;

public sealed class ContentXmlMissingException : InvalidOperationException
{
	public string Diagnostics { get; }

	public ContentXmlMissingException(string diagnostics)
		: base(Loc.T("error.updateRpf.contentXmlMissing"))
	{
		Diagnostics = diagnostics;
	}
}
