using System;
using System.Text.Json;

namespace MiamiGraphics.Core.Native;

internal sealed class MgCoreFrame(JsonDocument header, byte[] blob) : IDisposable
{
	public JsonElement H => header.RootElement;

	public byte[] Blob { get; } = blob;

	public string Type => Str("t") ?? "";

	public string? Str(string name)
	{
		if (!H.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		return value.GetString();
	}

	public ulong U64(string name)
	{
		if (!H.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetUInt64(out var value2))
		{
			return 0uL;
		}
		return value2;
	}

	public int I32(string name)
	{
		if (!H.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var value2))
		{
			return 0;
		}
		return value2;
	}

	public bool Bool(string name)
	{
		if (H.TryGetProperty(name, out var value))
		{
			return value.ValueKind == JsonValueKind.True;
		}
		return false;
	}

	public void Dispose()
	{
		header.Dispose();
	}
}
