using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Elevation;

public sealed record BrokerResponse(bool Ok, string Message, bool RequiresRestart = false, bool Rejected = false, string? Detail = null)
{
	public static BrokerResponse Reject(string why)
	{
		return new BrokerResponse(Ok: false, Loc.T("elevation.rejected"), RequiresRestart: false, Rejected: true, why);
	}
}
