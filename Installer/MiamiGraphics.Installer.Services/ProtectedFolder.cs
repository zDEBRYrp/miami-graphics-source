using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace MiamiGraphics.Installer.Services;

internal static class ProtectedFolder
{
	private static readonly SecurityIdentifier SidSystem = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);

	private static readonly SecurityIdentifier SidAdmins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);

	private static readonly SecurityIdentifier SidUsers = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);

	private static readonly SecurityIdentifier SidOwnerRights = new SecurityIdentifier("S-1-3-4");

	private static readonly SecurityIdentifier SidCreatorOwner = new SecurityIdentifier(WellKnownSidType.CreatorOwnerSid, null);

	private const int GenericAll = 268435456;

	private const int GenericWrite = 1073741824;

	private const FileSystemRights WriteLike = FileSystemRights.Write | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.Delete | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;

	public static void Protect(string dir)
	{
		DirectoryInfo directoryInfo = Directory.CreateDirectory(dir);
		DirectorySecurity directorySecurity = new DirectorySecurity();
		directorySecurity.SetOwner(SidAdmins);
		directorySecurity.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
		directorySecurity.AddAccessRule(new FileSystemAccessRule(SidSystem, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
		directorySecurity.AddAccessRule(new FileSystemAccessRule(SidAdmins, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
		directorySecurity.AddAccessRule(new FileSystemAccessRule(SidUsers, FileSystemRights.ReadAndExecute | FileSystemRights.Synchronize, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
		directorySecurity.AddAccessRule(new FileSystemAccessRule(SidOwnerRights, FileSystemRights.ReadAndExecute | FileSystemRights.Synchronize, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
		directoryInfo.SetAccessControl(directorySecurity);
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
			DirectorySecurity accessControl = new DirectoryInfo(dir).GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
			if (!(accessControl.GetOwner(typeof(SecurityIdentifier)) is SecurityIdentifier sid) || !IsAdminLike(sid))
			{
				return false;
			}
			foreach (FileSystemAccessRule accessRule in accessControl.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)))
			{
				if (accessRule.AccessControlType != AccessControlType.Allow)
				{
					continue;
				}
				int fileSystemRights = (int)accessRule.FileSystemRights;
				if ((accessRule.FileSystemRights & (FileSystemRights.Write | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.Delete | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership)) != 0 || (fileSystemRights & 0x50000000) != 0)
				{
					if (!(accessRule.IdentityReference is SecurityIdentifier securityIdentifier))
					{
						return false;
					}
					if (!IsAdminLike(securityIdentifier) && (!securityIdentifier.Equals(SidCreatorOwner) || !accessRule.PropagationFlags.HasFlag(PropagationFlags.InheritOnly)))
					{
						return false;
					}
				}
			}
			return true;
		}
		catch
		{
			return false;
		}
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
