using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace MiamiGraphics.Core.System;

public static class ElevatedScratch
{
	private static string? _fallbackDir;

	private static readonly object _fallbackLock = new object();

	public static string? TryGetDir()
	{
		string text3;
		try
		{
			string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "MiamiGraphics");
			string text2 = Path.Combine(text, "run");
			string error = null;
			string error2 = null;
			if (!ProtectedFolder.IsProtected(text))
			{
				ProtectedFolder.TryProtect(text, out error);
			}
			if (!ProtectedFolder.IsProtected(text2))
			{
				ProtectedFolder.TryProtect(text2, out error2);
			}
			if (ProtectedFolder.IsProtected(text) && ProtectedFolder.IsProtected(text2))
			{
				return text2;
			}
			text3 = error ?? error2 ?? "папка не заперта";
		}
		catch (Exception ex)
		{
			text3 = ex.GetType().Name + ": " + ex.Message;
		}
		string text4 = TryCreateWindowsTempDir(out string error3);
		if (text4 != null)
		{
			Console.WriteLine("[elevated-scratch] %ProgramData%\\MiamiGraphics\\run не заперта (" + text3 + ") - скрипты пишу в " + text4);
			return text4;
		}
		Console.WriteLine("[elevated-scratch] защищённой папки для скриптов нет: ProgramData - " + text3 + "; Windows\\Temp - " + error3);
		return null;
	}

	private static string? TryCreateWindowsTempDir(out string? error)
	{
		error = null;
		lock (_fallbackLock)
		{
			try
			{
				if (_fallbackDir != null && ProtectedFolder.IsProtected(_fallbackDir))
				{
					return _fallbackDir;
				}
				_fallbackDir = null;
				string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp");
				if (!ProtectedFolder.IsProtected(text) && !IsSystemTempLayout(text))
				{
					error = "Windows\\Temp не системная";
					return null;
				}
				string text2 = Path.Combine(text, "MiamiGraphics_run_" + Guid.NewGuid().ToString("N"));
				ProtectedFolder.CreateLocked(text2);
				_fallbackDir = text2;
				return text2;
			}
			catch (Exception ex)
			{
				error = ex.GetType().Name + ": " + ex.Message;
				return null;
			}
		}
	}

	private static bool IsSystemTempLayout(string winTemp)
	{
		try
		{
			DirectoryInfo directoryInfo = new DirectoryInfo(winTemp);
			if (!directoryInfo.Exists || (directoryInfo.Attributes & FileAttributes.ReparsePoint) != 0)
			{
				return false;
			}
			return directoryInfo.GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier)) is SecurityIdentifier securityIdentifier && (securityIdentifier.IsWellKnown(WellKnownSidType.LocalSystemSid) || securityIdentifier.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) || securityIdentifier.Value.StartsWith("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", StringComparison.Ordinal));
		}
		catch
		{
			return false;
		}
	}

	public static string BatLiteral(string? value)
	{
		return (value ?? string.Empty).Replace("%", "%%");
	}
}
