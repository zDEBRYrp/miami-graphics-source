using System;

namespace MiamiGraphics.Core.Injector;

public readonly record struct RpfSpace(long FileBytes, long LiveBytes, int Entries)
{
	public long DeadBytes => Math.Max(0L, FileBytes - LiveBytes);

	public override string ToString()
	{
		return $"{FileBytes / 1048576:N0} МБ, из них пустого {DeadBytes / 1048576:N0} МБ, записей {Entries}";
	}
}
