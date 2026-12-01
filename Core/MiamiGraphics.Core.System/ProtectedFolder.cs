using System;
using System.Collections.Generic;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace MiamiGraphics.Core.System;

public static class ProtectedFolder
{
	private static readonly SecurityIdentifier SidSystem = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);

	private static readonly SecurityIdentifier SidAdmins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);

	private static readonly SecurityIdentifier SidUsers = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);

	private static readonly SecurityIdentifier SidOwnerRights = new SecurityIdentifier("S-1-3-4");

	private static readonly SecurityIdentifier SidCreatorOwner = new SecurityIdentifier(WellKnownSidType.CreatorOwnerSid, null);

	private const int GenericAll = 268435456;

	private const int GenericWrite = 1073741824;

	public const int DefaultDeepCheckLimit = 200000;

	private const FileSystemRights WriteLike = FileSystemRights.Write | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.Delete | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;

	public static void Protect(string dir)
	{
		DirectoryInfo directoryInfo = new DirectoryInfo(dir);
		if (directoryInfo.Exists && IsLink(directoryInfo))
		{
			throw new IOException("папка - ссылка (junction/symlink), запирать её нельзя: " + directoryInfo.FullName);
		}
		DirectoryInfo directoryInfo2 = Directory.CreateDirectory(dir);
		directoryInfo2.SetAccessControl(LockedSecurity());
		SweepDescendants(directoryInfo2.FullName, fix: true, int.MaxValue);
		List<string> list = SweepDescendants(directoryInfo2.FullName, fix: false, int.MaxValue);
		if (list.Count > 0)
		{
			throw new IOException("корень заперт, но внутри осталось незащищённое: " + Summarize(list));
		}
	}

	private static DirectorySecurity LockedSecurity()
	{
		DirectorySecurity directorySecurity = new DirectorySecurity();
		directorySecurity.SetOwner(SidAdmins);
		directorySecurity.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
		directorySecurity.AddAccessRule(new FileSystemAccessRule(SidSystem, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
		directorySecurity.AddAccessRule(new FileSystemAccessRule(SidAdmins, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
		directorySecurity.AddAccessRule(new FileSystemAccessRule(SidUsers, FileSystemRights.ReadAndExecute | FileSystemRights.Synchronize, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
		directorySecurity.AddAccessRule(new FileSystemAccessRule(SidOwnerRights, FileSystemRights.ReadAndExecute | FileSystemRights.Synchronize, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
		return directorySecurity;
	}

	public static void CreateLocked(string dir)
	{
		DirectoryInfo directoryInfo = new DirectoryInfo(dir);
		if (directoryInfo.Exists)
		{
			throw new IOException("папка уже существует, новой запертой её не создать: " + directoryInfo.FullName);
		}
		directoryInfo.Create(LockedSecurity());
		directoryInfo.Refresh();
		if (!directoryInfo.Exists || IsLink(directoryInfo) || !IsProtected(directoryInfo.FullName) || directoryInfo.GetFileSystemInfos().Length != 0)
		{
			throw new IOException("папка создана не нами или не заперта: " + directoryInfo.FullName);
		}
	}

	public static bool TryProtect(string dir, out string? error)
	{
		try
		{
			Protect(dir);
			error = null;
			return true;
		}
		catch (Exception ex)
		{
			error = ex.GetType().Name + ": " + ex.Message;
			return false;
		}
	}

	public static bool IsProtected(string dir)
	{
		try
		{
			if (!Directory.Exists(dir))
			{
				return false;
			}
			return IsLocked(new DirectoryInfo(dir).GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner));
		}
		catch
		{
			return false;
		}
	}

	public static bool IsProtectedDeep(string dir, out string? problem, int maxEntries = 200000)
	{
		problem = null;
		try
		{
			DirectoryInfo directoryInfo = new DirectoryInfo(dir);
			if (!directoryInfo.Exists)
			{
				problem = "папки нет";
				return false;
			}
			if (IsLink(directoryInfo))
			{
				problem = "папка - ссылка (junction/symlink)";
				return false;
			}
			if (!IsProtected(directoryInfo.FullName))
			{
				problem = "сама папка не заперта";
				return false;
			}
			List<string> list = SweepDescendants(directoryInfo.FullName, fix: false, maxEntries);
			if (list.Count == 0)
			{
				return true;
			}
			problem = Summarize(list);
			return false;
		}
		catch (Exception ex)
		{
			problem = "проверка упала: " + ex.GetType().Name + ": " + ex.Message;
			return false;
		}
	}

	private static bool IsLocked(FileSystemSecurity sec, bool ownerRightsSuffice = false)
	{
		bool flag = sec.GetOwner(typeof(SecurityIdentifier)) is SecurityIdentifier sid && IsAdminLike(sid);
		if (!flag && !ownerRightsSuffice)
		{
			return false;
		}
		bool flag2 = false;
		foreach (FileSystemAccessRule accessRule in sec.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)))
		{
			if (accessRule.IdentityReference is SecurityIdentifier securityIdentifier && securityIdentifier.Equals(SidOwnerRights) && !accessRule.PropagationFlags.HasFlag(PropagationFlags.InheritOnly))
			{
				flag2 = true;
			}
			if (accessRule.AccessControlType != AccessControlType.Allow)
			{
				continue;
			}
			int fileSystemRights = (int)accessRule.FileSystemRights;
			if ((accessRule.FileSystemRights & (FileSystemRights.Write | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.Delete | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership)) != 0 || (fileSystemRights & 0x50000000) != 0)
			{
				if (!(accessRule.IdentityReference is SecurityIdentifier securityIdentifier2))
				{
					return false;
				}
				if (!IsAdminLike(securityIdentifier2) && (!securityIdentifier2.Equals(SidCreatorOwner) || !accessRule.PropagationFlags.HasFlag(PropagationFlags.InheritOnly)))
				{
					return false;
				}
			}
		}
		return flag | flag2;
	}

	private static List<string> SweepDescendants(string root, bool fix, int maxEntries)
	{
		List<string> list = new List<string>();
		Stack<DirectoryInfo> stack = new Stack<DirectoryInfo>();
		stack.Push(new DirectoryInfo(root));
		long num = 0L;
		while (stack.Count > 0)
		{
			DirectoryInfo directoryInfo = stack.Pop();
			FileSystemInfo[] fileSystemInfos;
			try
			{
				fileSystemInfos = directoryInfo.GetFileSystemInfos();
			}
			catch (Exception ex)
			{
				list.Add(directoryInfo.FullName + ": содержимое не прочитать (" + ex.GetType().Name + ")");
				continue;
			}
			FileSystemInfo[] array = fileSystemInfos;
			foreach (FileSystemInfo fileSystemInfo in array)
			{
				if (++num > maxEntries)
				{
					list.Add($"больше {maxEntries} объектов - проверку не довёл");
					return list;
				}
				bool flag = (fileSystemInfo.Attributes & FileAttributes.Directory) != 0;
				if (IsLink(fileSystemInfo))
				{
					if (!fix || !TryDeleteLink(fileSystemInfo, flag))
					{
						list.Add(fileSystemInfo.FullName + ": ссылка (junction/symlink)");
					}
					continue;
				}
				try
				{
					if (!IsLocked(flag ? ((FileSystemSecurity)((DirectoryInfo)fileSystemInfo).GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner)) : ((FileSystemSecurity)((FileInfo)fileSystemInfo).GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner)), ownerRightsSuffice: true))
					{
						if (fix)
						{
							ResetToInherited(fileSystemInfo, flag);
						}
						else
						{
							list.Add(fileSystemInfo.FullName + ": владелец не администратор или запись разрешена не только администраторам");
						}
					}
				}
				catch (Exception ex2)
				{
					list.Add($"{fileSystemInfo.FullName}: {ex2.GetType().Name}: {ex2.Message}");
				}
				if (flag)
				{
					stack.Push((DirectoryInfo)fileSystemInfo);
				}
			}
		}
		return list;
	}

	private static void ResetToInherited(FileSystemInfo e, bool isDir)
	{
		if (isDir)
		{
			DirectorySecurity directorySecurity = new DirectorySecurity();
			directorySecurity.SetOwner(SidAdmins);
			directorySecurity.SetAccessRuleProtection(isProtected: false, preserveInheritance: false);
			((DirectoryInfo)e).SetAccessControl(directorySecurity);
		}
		else
		{
			FileSecurity fileSecurity = new FileSecurity();
			fileSecurity.SetOwner(SidAdmins);
			fileSecurity.SetAccessRuleProtection(isProtected: false, preserveInheritance: false);
			((FileInfo)e).SetAccessControl(fileSecurity);
		}
	}

	private static bool TryDeleteLink(FileSystemInfo e, bool isDir)
	{
		try
		{
			if (isDir)
			{
				Directory.Delete(e.FullName, recursive: false);
			}
			else
			{
				File.Delete(e.FullName);
			}
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static bool IsLink(FileSystemInfo e)
	{
		try
		{
			if ((e.Attributes & FileAttributes.ReparsePoint) == 0)
			{
				return false;
			}
			return e.LinkTarget != null;
		}
		catch
		{
			return true;
		}
	}

	private static string Summarize(List<string> problems)
	{
		string text = string.Join("; ", problems.GetRange(0, Math.Min(3, problems.Count)));
		if (problems.Count <= 3)
		{
			return text;
		}
		return $"{text} (и ещё {problems.Count - 3})";
	}

	private static bool IsAdminLike(SecurityIdentifier sid)
	{
		if (!sid.Equals(SidSystem) && !sid.Equals(SidAdmins))
		{
			return sid.Value.StartsWith("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", StringComparison.Ordinal);
		}
		return true;
	}
}
