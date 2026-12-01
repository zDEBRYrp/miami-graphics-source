using System;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxLiveCore
{
	public string Path { get; init; } = "";

	public string Kind { get; init; } = "";

	public byte[] Bytes { get; init; } = Array.Empty<byte>();

	public int Version { get; init; }

	public bool Restored { get; init; }
}
