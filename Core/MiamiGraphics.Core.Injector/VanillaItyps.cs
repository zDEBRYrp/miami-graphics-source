using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Injector;

public static class VanillaItyps
{
	private static readonly Lazy<HashSet<uint>> Set = new Lazy<HashSet<uint>>(Load);

	public static bool Contains(uint hash)
	{
		return Set.Value.Contains(hash);
	}

	private static HashSet<uint> Load()
	{
		HashSet<uint> hashSet = new HashSet<uint>();
		string environmentVariable = Environment.GetEnvironmentVariable("MG_VANILLA_ITYPS");
		IEnumerable<string> enumerable;
		if (!string.IsNullOrWhiteSpace(environmentVariable) && File.Exists(environmentVariable))
		{
			enumerable = File.ReadAllLines(environmentVariable);
		}
		else
		{
			using Stream stream = typeof(VanillaItyps).Assembly.GetManifestResourceStream("MiamiGraphics.Core.Resources.vanilla_ityps.txt");
			if (stream == null)
			{
				return hashSet;
			}
			using StreamReader streamReader = new StreamReader(stream);
			enumerable = streamReader.ReadToEnd().Split('\n');
		}
		foreach (string item in enumerable)
		{
			string text = item.Trim();
			if (text.Length != 0 && !text.StartsWith("#"))
			{
				if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && uint.TryParse(text.AsSpan(2), NumberStyles.HexNumber, null, out var result))
				{
					hashSet.Add(result);
				}
				else
				{
					hashSet.Add(JenkHash.GenHash(text.ToLowerInvariant()));
				}
			}
		}
		return hashSet;
	}
}
