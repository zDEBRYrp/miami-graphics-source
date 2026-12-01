using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Shell.Services;

public static class AdditionalsResolver
{
	private static string? _additionalsCache;

	private static string? _templatesCache;

	private static readonly HashSet<string> _setAsideFailed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private static readonly HashSet<string> _lockedUntrustedLogged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private static readonly object _setAsideLock = new object();

	internal static string LocalAdditionalsDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "additionals");

	private static bool DevLayout => false;

	public static string? FindAdditionalsRoot()
	{
		string text = _additionalsCache ?? (_additionalsCache = ProbeAdditionals());
		if (text != null && IsLocalCopy(text) && !ProtectedExecDir.IsTrusted(text, "additionals"))
		{
			_additionalsCache = null;
			SetAsideUntrustedLocalCopy(text);
			return null;
		}
		return text;
	}

	private static void SetAsideUntrustedLocalCopy(string dir)
	{
		lock (_setAsideLock)
		{
			if (_setAsideFailed.Contains(dir))
			{
				return;
			}
			try
			{
				DirectoryInfo directoryInfo = new DirectoryInfo(dir);
				if (!directoryInfo.Exists)
				{
					return;
				}
				if ((directoryInfo.Attributes & FileAttributes.ReparsePoint) == 0 && ProtectedFolder.IsProtected(dir))
				{
					if (_lockedUntrustedLogged.Add(dir))
					{
						SessionLog.Warn("protect", "additionals: копия в профиле заперта, но не прошла проверку метки лаунчера - не использую и не отодвигаю, её переставит AdditionalsBootstrapper: " + dir);
					}
					return;
				}
			}
			catch (Exception ex)
			{
				SessionLog.Warn("protect", $"additionals: состояние копии в профиле не прочитано ({ex.GetType().Name}: {ex.Message}) - не трогаю: {dir}");
				return;
			}
			SessionLog.Warn("protect", "additionals: копия в профиле не заперта лаунчером - на месте не запираю, отодвигаю (будет поставлена заново): " + dir);
			if (!ProtectedExecDir.Wipe(dir, "additionals"))
			{
				_setAsideFailed.Add(dir);
				SessionLog.Warn("protect", "additionals: отодвинуть недоверенную копию не вышло - инструменты из неё не запускаю: " + dir);
			}
		}
	}

	internal static void Invalidate()
	{
		_additionalsCache = null;
	}

	private static bool IsLocalCopy(string root)
	{
		return SamePath(root, LocalAdditionalsDir);
	}

	private static bool SamePath(string a, string b)
	{
		try
		{
			return string.Equals(Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}

	public static string? FindTemplatesRoot()
	{
		return _templatesCache ?? (_templatesCache = ProbeTemplates());
	}

	public static string? AdditionalsPath(params string[] segments)
	{
		string text = FindAdditionalsRoot();
		if (text == null)
		{
			return null;
		}
		string text2 = Path.Combine(new string[1] { text }.Concat(segments).ToArray());
		if (!File.Exists(text2) && !Directory.Exists(text2))
		{
			return null;
		}
		return text2;
	}

	public static string? TemplatesPath(params string[] segments)
	{
		string text = FindTemplatesRoot();
		if (text == null)
		{
			return null;
		}
		string text2 = Path.Combine(new string[1] { text }.Concat(segments).ToArray());
		if (!File.Exists(text2) && !Directory.Exists(text2))
		{
			return null;
		}
		return text2;
	}

	private static string? ProbeAdditionals()
	{
		foreach (string item in CandidateRoots("additionals"))
		{
			if (Directory.Exists(item) && File.Exists(Path.Combine(item, "Keys\\gtav_ng_key.dat")))
			{
				if (!IsLocalCopy(item) || ProtectedExecDir.IsTrusted(item, "additionals"))
				{
					return item;
				}
				SetAsideUntrustedLocalCopy(item);
			}
		}
		return null;
	}

	private static string? ProbeTemplates()
	{
		string[] array = new string[2] { "miami_empty.rpf", "hntgraph_empty.rpf" };
		foreach (string item in CandidateRoots("templates"))
		{
			if (!Directory.Exists(item) || (SamePath(item, Path.Combine(Path.GetDirectoryName(LocalAdditionalsDir), "templates")) && !ProtectedExecDir.IsTrusted(item, "templates")))
			{
				continue;
			}
			string[] array2 = array;
			foreach (string path in array2)
			{
				if (File.Exists(Path.Combine(item, path)))
				{
					return item;
				}
			}
		}
		if (!DevLayout)
		{
			return null;
		}
		DirectoryInfo directoryInfo = new DirectoryInfo(AppContext.BaseDirectory);
		int num = 0;
		while (num < 6 && directoryInfo != null && !SafePath.IsFilesystemRoot(directoryInfo.FullName))
		{
			string text = Path.Combine(directoryInfo.FullName, "MiamiGraphics.Core", "templates");
			if (Directory.Exists(text))
			{
				string[] array2 = array;
				foreach (string path2 in array2)
				{
					if (File.Exists(Path.Combine(text, path2)))
					{
						return text;
					}
				}
			}
			num++;
			directoryInfo = directoryInfo.Parent;
		}
		return null;
	}

	private static IEnumerable<string> CandidateRoots(string bundleName)
	{
		yield return Path.Combine(AppContext.BaseDirectory, bundleName);
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		yield return Path.Combine(folderPath, "MiamiGraphics", bundleName);
		bool devLayout = DevLayout;
		DirectoryInfo dir = new DirectoryInfo(AppContext.BaseDirectory);
		for (int i = 0; i < ((!devLayout) ? 1 : 6); i++)
		{
			if (dir?.Parent == null)
			{
				break;
			}
			dir = dir.Parent;
			if (SafePath.IsFilesystemRoot(dir.FullName) || (!devLayout && !ProtectedFolder.IsProtected(dir.FullName)))
			{
				break;
			}
			yield return Path.Combine(dir.FullName, bundleName);
		}
	}
}
