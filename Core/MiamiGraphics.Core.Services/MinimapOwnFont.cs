using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services;

public static class MinimapOwnFont
{
	public const string Prefix = "own:";

	public const string Extension = ".mmf";

	private static readonly Regex HashRx = new Regex("^[0-9a-f]{16}$", RegexOptions.Compiled);

	public static string Dir => AppDataRoot.Dir("game_fonts", "own");

	public static bool IsOwn(string? id)
	{
		if (!string.IsNullOrEmpty(id))
		{
			return id.StartsWith("own:", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static string? HashOf(string? id)
	{
		if (!IsOwn(id))
		{
			return null;
		}
		int length = "own:".Length;
		string text = id.Substring(length, id.Length - length).ToLowerInvariant();
		if (!HashRx.IsMatch(text))
		{
			return null;
		}
		return text;
	}

	public static string BodyPath(string hash)
	{
		return Path.Combine(Dir, hash + ".mmf");
	}

	public static bool Exists(string hash)
	{
		return File.Exists(BodyPath(hash));
	}

	public static byte[]? Load(string? id)
	{
		string text = HashOf(id);
		if (text == null)
		{
			return null;
		}
		try
		{
			string path = BodyPath(text);
			return File.Exists(path) ? File.ReadAllBytes(path) : null;
		}
		catch
		{
			return null;
		}
	}

	public static void Save(string hash, byte[] body)
	{
		if (!HashRx.IsMatch(hash))
		{
			throw new ArgumentException("hash");
		}
		string text = BodyPath(hash);
		File.WriteAllBytes(text + ".tmp", body);
		File.Move(text + ".tmp", text, overwrite: true);
	}

	public static IReadOnlyList<string> Hashes()
	{
		try
		{
			return (from f in Directory.EnumerateFiles(Dir, "*.mmf")
				select Path.GetFileNameWithoutExtension(f).ToLowerInvariant() into h
				where HashRx.IsMatch(h)
				select h).OrderBy((string h) => h, StringComparer.Ordinal).ToList();
		}
		catch
		{
			return Array.Empty<string>();
		}
	}
}
