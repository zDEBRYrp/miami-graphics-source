using System;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services;

public sealed class MinimapJavaUnavailableException : Exception
{
	public MinimapJavaUnavailableException()
		: base(Loc.T("error.minimap.toolsPrepareFailed"))
	{
	}
}
