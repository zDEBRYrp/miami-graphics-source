using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace MiamiGraphics.Core.Services.OptLayers;

public sealed class OptLayerBuild : IDisposable
{
	private string? _sha;

	public required OptLayerDef Def { get; init; }

	public string? ContainerPath { get; init; }

	internal string? TempDir { get; init; }

	public IReadOnlyList<KeyValuePair<string, long>> Files { get; init; } = Array.Empty<KeyValuePair<string, long>>();

	public byte[]? Entry { get; init; }

	public byte[]? Live { get; init; }

	public bool EntryFromBase { get; init; }

	public required OptLayerStats Stats { get; init; }

	public long PayloadLength
	{
		get
		{
			if (ContainerPath == null)
			{
				return Entry?.LongLength ?? 0;
			}
			return new FileInfo(ContainerPath).Length;
		}
	}

	public string Sha256 => _sha ?? (_sha = ((ContainerPath != null) ? HashFile(ContainerPath) : Convert.ToHexString(SHA256.HashData(Entry ?? Array.Empty<byte>())).ToLowerInvariant()));

	private static string HashFile(string path)
	{
		using FileStream source = File.OpenRead(path);
		return Convert.ToHexString(SHA256.HashData(source)).ToLowerInvariant();
	}

	public void Dispose()
	{
		if (TempDir != null)
		{
			try
			{
				Directory.Delete(TempDir, recursive: true);
			}
			catch
			{
			}
		}
	}
}
