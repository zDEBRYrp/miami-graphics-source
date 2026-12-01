using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

internal static class VegHash
{
	public static string Sha256(string text)
	{
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
	}

	public static string Sha256(byte[] bytes)
	{
		return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
	}

	public static string Sha256File(string path)
	{
		using FileStream source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
		return Convert.ToHexString(SHA256.HashData(source)).ToLowerInvariant();
	}
}
