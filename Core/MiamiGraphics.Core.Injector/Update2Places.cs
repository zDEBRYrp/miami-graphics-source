using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MiamiGraphics.Core.Injector;

public static class Update2Places
{
	private sealed class Restore : IDisposable
	{
		private Action? _a;

		public Restore(Action a)
		{
			_a = a;
		}

		public void Dispose()
		{
			_a?.Invoke();
			_a = null;
		}
	}

	public const string Device = "update:/";

	public const string Device2 = "update2:/";

	public const string FileName = "update2.rpf";

	public const string CdImages = "x64/models/cdimages";

	private static readonly object Gate = new object();

	private static HashSet<string> _folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "miami_mapping" };

	private static bool _disabledForTests;

	public static bool Enabled
	{
		get
		{
			if (!string.Equals(Environment.GetEnvironmentVariable("MG_UPDATE2_PLACES"), "0", StringComparison.Ordinal))
			{
				return !_disabledForTests;
			}
			return false;
		}
	}

	public static IReadOnlyCollection<string> Folders
	{
		get
		{
			lock (Gate)
			{
				return _folders.ToArray();
			}
		}
	}

	internal static IDisposable DisableForTests()
	{
		_disabledForTests = true;
		return new Restore(() =>
		{
			_disabledForTests = false;
		});
	}

	public static void AddFolders(IEnumerable<string> folders)
	{
		lock (Gate)
		{
			HashSet<string> hashSet = new HashSet<string>(_folders, StringComparer.OrdinalIgnoreCase);
			foreach (string folder in folders)
			{
				if (!string.IsNullOrWhiteSpace(folder) && folder.IndexOfAny(new char[2] { '/', '\\' }) < 0)
				{
					hashSet.Add(folder.Trim());
				}
			}
			_folders = hashSet;
		}
	}

	private static string Norm(string? path)
	{
		return (path ?? "").Replace('\\', '/').Trim('/').ToLowerInvariant();
	}

	public static bool IsRoutedDir(string? dirPath)
	{
		string text = Norm(dirPath);
		if (text.Length == 0)
		{
			return false;
		}
		if (text == "x64/models/cdimages" || text.StartsWith("x64/models/cdimages/", StringComparison.Ordinal))
		{
			return true;
		}
		string item = text.Split('/')[0];
		lock (Gate)
		{
			return _folders.Contains(item);
		}
	}

	public static bool OnUpdate2Path(string? dirPath)
	{
		string text = Norm(dirPath);
		if (text.Length == 0)
		{
			return true;
		}
		if (IsRoutedDir(text))
		{
			return true;
		}
		return "x64/models/cdimages/".StartsWith(text + "/", StringComparison.Ordinal);
	}

	public static bool IsRoutedFile(string? relPath)
	{
		string text = Norm(relPath);
		int num = text.LastIndexOf('/');
		if (num > 0)
		{
			return IsRoutedDir(text.Substring(0, num));
		}
		return false;
	}

	public static string? RelPath(string? value)
	{
		string text = (value ?? string.Empty).Trim().Replace('\\', '/');
		string text3;
		if (text.StartsWith("update2:/", StringComparison.OrdinalIgnoreCase))
		{
			string text2 = text;
			int length = "update2:/".Length;
			text3 = text2.Substring(length, text2.Length - length);
		}
		else
		{
			if (!text.StartsWith("update:/", StringComparison.OrdinalIgnoreCase))
			{
				return null;
			}
			string text2 = text;
			int length = "update:/".Length;
			text3 = text2.Substring(length, text2.Length - length);
		}
		return text3.TrimStart('/').Replace("%PLATFORM%", "x64", StringComparison.OrdinalIgnoreCase).ToLowerInvariant();
	}

	public static bool IsUpdate2Value(string? value)
	{
		return (value ?? "").Trim().StartsWith("update2:/", StringComparison.OrdinalIgnoreCase);
	}

	public static string Update2Path(string updateRpfPath)
	{
		return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(updateRpfPath)) ?? ".", "update2.rpf");
	}
}
