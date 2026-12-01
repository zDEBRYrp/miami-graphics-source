using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.TracerPreview;

public interface ITracerPatchSource
{
	IReadOnlyList<string> Names { get; }

	byte[]? Read(string name);

	string? PhysicalPath(string name);
}
