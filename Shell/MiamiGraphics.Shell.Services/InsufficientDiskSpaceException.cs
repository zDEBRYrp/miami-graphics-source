using System.Globalization;
using System.IO;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Shell.Services;

public sealed class InsufficientDiskSpaceException : IOException
{
	public string DriveRoot { get; }

	public long RequiredBytes { get; }

	public long AvailableBytes { get; }

	public long OsMarginBytes { get; }

	public InsufficientDiskSpaceException(string driveRoot, long requiredBytes, long availableBytes, long osMarginBytes, string? operationLabel)
		: base(BuildMessage(driveRoot, requiredBytes, availableBytes, osMarginBytes, operationLabel))
	{
		DriveRoot = driveRoot;
		RequiredBytes = requiredBytes;
		AvailableBytes = availableBytes;
		OsMarginBytes = osMarginBytes;
	}

	private static string BuildMessage(string driveRoot, long requiredBytes, long availableBytes, long osMarginBytes, string? operationLabel)
	{
		return Loc.T("error.notEnoughDiskSpace", ("drive", driveRoot.TrimEnd('\\')), ("operation", string.IsNullOrWhiteSpace(operationLabel) ? Loc.T("misc.operation") : operationLabel), ("need", FormatBytes(requiredBytes)), ("free", FormatBytes(availableBytes)), ("reserve", FormatBytes(osMarginBytes)));
	}

	private static string FormatBytes(long bytes)
	{
		CultureInfo invariantCulture = CultureInfo.InvariantCulture;
		if ((double)bytes >= 1073741824.0)
		{
			return Loc.T("misc.sizeGb", ("value", ((double)bytes / 1073741824.0).ToString("0.0", invariantCulture)));
		}
		if ((double)bytes >= 1048576.0)
		{
			return Loc.T("misc.sizeMb", ("value", ((double)bytes / 1048576.0).ToString("0.0", invariantCulture)));
		}
		return Loc.T("misc.sizeKb", ("value", ((double)bytes / 1024.0).ToString("0.0", invariantCulture)));
	}
}
