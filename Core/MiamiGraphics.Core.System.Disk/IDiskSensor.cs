using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.System.Disk;

public interface IDiskSensor : IDisposable
{
	string Kind { get; }

	bool TryOpen();

	IReadOnlyDictionary<string, DiskSample>? Read();
}
