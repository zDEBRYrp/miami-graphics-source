using System;
using MiamiGraphics.Core.Injector;

namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed record UpdateRpfCompactResult(bool Done, string? Reason, RpfSpace? Before, RpfSpace? After, long Ms, string? Registry = null)
{
	public long Freed
	{
		get
		{
			RpfSpace? before = Before;
			if (before.HasValue)
			{
				RpfSpace valueOrDefault = before.GetValueOrDefault();
				before = After;
				if (before.HasValue)
				{
					RpfSpace valueOrDefault2 = before.GetValueOrDefault();
					return Math.Max(0L, valueOrDefault.FileBytes - valueOrDefault2.FileBytes);
				}
			}
			return 0L;
		}
	}
}
