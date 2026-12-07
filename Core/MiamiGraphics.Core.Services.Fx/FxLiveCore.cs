using System;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxLiveCore
{
	public string Path { get; set; } = "";

	public string Kind { get; set; } = "";

	public byte[] Bytes { get; set; } = Array.Empty<byte>();

	public int Version { get; set; }

	public bool Restored { get; set; }
}
