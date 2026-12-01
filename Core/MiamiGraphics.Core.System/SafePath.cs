using System;
using System.IO;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.System;

public static class SafePath
{
	public static string NormalizeRelative(string? p)
	{
		return (p ?? "").Replace('\\', '/').Trim('/');
	}

	public static bool IsSafeRelative(string? relative)
	{
		return Validate(relative) == null;
	}

	private static string? Validate(string? relative)
	{
		if (string.IsNullOrWhiteSpace(relative))
		{
			return Loc.T("error.pathEmpty");
		}
		if (relative.IndexOf('\0') >= 0)
		{
			return Loc.T("error.pathNullByte");
		}
		if (relative.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
		{
			return Loc.T("error.pathInvalidChars");
		}
		if (relative.IndexOf(':') >= 0)
		{
			return Loc.T("error.pathHasColon");
		}
		string text = relative.Replace('\\', '/');
		if (text.StartsWith("/", StringComparison.Ordinal))
		{
			return Loc.T("error.pathStartsWithSeparator");
		}
		if (Path.IsPathRooted(relative) || Path.IsPathFullyQualified(relative))
		{
			return Loc.T("error.pathAbsolute");
		}
		string[] array = text.Split('/');
		foreach (string text2 in array)
		{
			if (text2 == "..")
			{
				return Loc.T("error.pathHasDotDot");
			}
			if (text2.Length <= 1 || !(text2 != "."))
			{
				continue;
			}
			if (text2[text2.Length - 1] != ' ')
			{
				if (text2[text2.Length - 1] != '.')
				{
					continue;
				}
			}
			return Loc.T("error.pathSegmentTrailingDotOrSpace", ("segment", text2));
		}
		return null;
	}

	public static bool TryResolveInside(string? baseDir, string? relative, out string fullPath, out string? error)
	{
		fullPath = "";
		if (string.IsNullOrWhiteSpace(baseDir))
		{
			error = Loc.T("error.pathNoBaseDir");
			return false;
		}
		error = Validate(relative);
		if (error != null)
		{
			return false;
		}
		try
		{
			string text = Path.GetFullPath(baseDir);
			if (!text.EndsWith(Path.DirectorySeparatorChar))
			{
				text += Path.DirectorySeparatorChar;
			}
			string fullPath2 = Path.GetFullPath(Path.Combine(text, relative.Replace('/', Path.DirectorySeparatorChar)));
			if (!fullPath2.StartsWith(text, StringComparison.OrdinalIgnoreCase))
			{
				error = Loc.T("error.pathEscapesBaseDir");
				return false;
			}
			fullPath = fullPath2;
			return true;
		}
		catch (Exception ex)
		{
			error = Loc.T("error.pathCannotResolve", ("detail", ex.GetType().Name + ": " + ex.Message));
			return false;
		}
	}

	public static string ResolveInside(string? baseDir, string? relative, string what)
	{
		if (TryResolveInside(baseDir, relative, out string fullPath, out string error))
		{
			return fullPath;
		}
		throw new InvalidOperationException(Loc.T("error.pathRejected", ("what", what), ("path", relative), ("why", error)));
	}

	public static string ResolveLeafInside(string? baseDir, string? leafName, string what)
	{
		if (string.IsNullOrWhiteSpace(leafName) || leafName.IndexOf('/') >= 0 || leafName.IndexOf('\\') >= 0)
		{
			throw new InvalidOperationException(Loc.T("error.pathExpectedLeafName", ("what", what), ("name", leafName)));
		}
		return ResolveInside(baseDir, leafName, what);
	}

	public static string? ResolveInsideOrNull(string? baseDir, string? relative, out string? error)
	{
		if (!TryResolveInside(baseDir, relative, out string fullPath, out error))
		{
			return null;
		}
		return fullPath;
	}

	public static bool IsFilesystemRoot(string? dir)
	{
		if (string.IsNullOrWhiteSpace(dir))
		{
			return true;
		}
		try
		{
			string text = Path.GetFullPath(dir).TrimEnd('\\', '/');
			string text2 = Path.GetPathRoot(text)?.TrimEnd('\\', '/');
			return string.IsNullOrEmpty(text2) || string.Equals(text, text2, StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return true;
		}
	}
}
