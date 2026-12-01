using System;
using System.Text.Json;

namespace MiamiGraphics.Core.Services;

public sealed record OptimizationFileEdit(string Archive, string TargetPath, string Key, string Value)
{
	public bool IsWholeFile
	{
		get
		{
			if (!string.Equals(Key, "@replace", StringComparison.Ordinal) && !string.Equals(Key, "@restore", StringComparison.Ordinal) && !string.Equals(Key, "@interior", StringComparison.Ordinal) && !string.Equals(Key, "@regex", StringComparison.Ordinal))
			{
				return string.Equals(Key, "@ptfxcull", StringComparison.Ordinal);
			}
			return true;
		}
	}

	public bool IsRegex => string.Equals(Key, "@regex", StringComparison.Ordinal);

	public bool IsPtfxCull => string.Equals(Key, "@ptfxcull", StringComparison.Ordinal);

	public bool IsInterior => string.Equals(Key, "@interior", StringComparison.Ordinal);

	public const string ReplaceWholeFile = "@replace";

	public const string RestoreWholeFile = "@restore";

	public const string BuildInterior = "@interior";

	public const string RegexReplace = "@regex";

	public const string PtfxCull = "@ptfxcull";

	public static (string Pattern, string Replacement)? ParseRegexSpec(string? value)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return null;
		}
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(value);
			if (jsonDocument.RootElement.TryGetProperty("pattern", out var value2))
			{
				string text = value2.GetString();
				if (text != null && text.Length > 0)
				{
					string item = (jsonDocument.RootElement.TryGetProperty("replacement", out var value3) ? (value3.GetString() ?? "") : "");
					return (text, item);
				}
			}
			return null;
		}
		catch
		{
			return null;
		}
	}
}
