using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxHitsTextureStore
{
	private static readonly Regex IdRx = new Regex("^hx_[0-9a-f]{16}$", RegexOptions.CultureInvariant);

	internal static string? DirOverride;

	public static string Dir => DirOverride ?? Path.Combine(FxState.Root, "hits");

	public static bool IsId(string? id)
	{
		if (id != null)
		{
			return IdRx.IsMatch(id);
		}
		return false;
	}

	public static string IdOf(byte[] dds)
	{
		return "hx_" + Convert.ToHexString(SHA1.HashData(dds)).ToLowerInvariant().Substring(0, 16);
	}

	private static string PathOf(string id)
	{
		return Path.Combine(Dir, id + ".dds");
	}

	public static bool Exists(string? id)
	{
		if (IsId(id))
		{
			return File.Exists(PathOf(id));
		}
		return false;
	}

	public static string Save(byte[] dds)
	{
		string text = IdOf(dds);
		string text2 = PathOf(text);
		if (!File.Exists(text2))
		{
			Directory.CreateDirectory(Dir);
			string text3 = text2 + ".tmp";
			File.WriteAllBytes(text3, dds);
			File.Move(text3, text2, overwrite: true);
		}
		return text;
	}

	public static byte[]? Load(string? id)
	{
		if (!IsId(id))
		{
			return null;
		}
		try
		{
			byte[] array = File.ReadAllBytes(PathOf(id));
			return (IdOf(array) == id) ? array : null;
		}
		catch
		{
			return null;
		}
	}
}
