using System;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Shell.Services;

public sealed class PackZipUnavailableException : Exception
{
	public string GunDisplayName { get; }

	public PackZipUnavailableException(string gunDisplayName, Exception inner)
		: base(Loc.T("error.packZipUnavailableFor", ("gun", gunDisplayName), ("reason", inner.Message)), inner)
	{
		GunDisplayName = gunDisplayName;
	}
}
