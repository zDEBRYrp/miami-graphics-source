using System;
using System.Collections.Generic;
using System.Linq;
using MiamiGraphics.Core.Services;

namespace MiamiGraphics.Core.InstallEngine;

public static class PackageTrust
{
	public static readonly IReadOnlySet<string> ForbiddenExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		".exe", ".dll", ".asi", ".sys", ".drv", ".ocx", ".cpl", ".scr", ".com", ".pif",
		".msi", ".msp", ".mst", ".bat", ".cmd", ".ps1", ".psm1", ".psd1", ".vbs", ".vbe",
		".js", ".jse", ".wsf", ".wsh", ".hta", ".jar", ".lnk", ".url", ".reg", ".inf",
		".application", ".appref-ms", ".gadget", ".msc", ".sh", ".py", ".pyw", ".lua", ".ahk", ".au3",
		".chm", ".iso", ".img", ".vhd", ".vhdx"
	};

	private static readonly HashSet<string> ReservedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"con", "prn", "aux", "nul", "com1", "com2", "com3", "com4", "com5", "com6",
		"com7", "com8", "com9", "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7",
		"lpt8", "lpt9"
	};

	private static readonly char[] BadChars = new char[7] { ':', '*', '?', '"', '<', '>', '|' };

	public static readonly PackagePolicy Gunpack = new PackagePolicy
	{
		Kind = "gunpack",
		AllowedExtensions = Exts(".ydr", ".ytd", ".yft", ".ydd"),
		RootOnly = true,
		MaxFiles = 4000,
		MaxFileBytes = 134217728L,
		MaxTotalBytes = 2147483648L
	};

	public static readonly PackagePolicy Fx = new PackagePolicy
	{
		Kind = "fx",
		AllowedExtensions = Exts(".ypt", ".dat", ".meta", ".rpf"),
		PathAllowed = FxPathAllowed,
		MaxFiles = 400,
		MaxFileBytes = 1073741824L,
		MaxTotalBytes = 3221225472L
	};

	private static readonly string[] PtfxArchives = new string[3] { "x64/patch/data/effects/ptfx.rpf", "x64/patch/data/effects/ptfx_hi.rpf", "x64/patch/data/effects/ptfx_lo.rpf" };

	public static string Normalize(string path)
	{
		return (path ?? "").Replace('\\', '/').ToLowerInvariant();
	}

	public static string ExtensionOf(string normalizedPath)
	{
		string text = normalizedPath;
		int num = normalizedPath.LastIndexOf('/') + 1;
		string text2 = text.Substring(num, text.Length - num);
		int num2 = text2.LastIndexOf('.');
		if (num2 > 0)
		{
			text = text2;
			num = num2;
			return text.Substring(num, text.Length - num);
		}
		return "";
	}

	public static InstallRefusal? CheckName(string rawPath)
	{
		string text = (rawPath ?? "").Replace('\\', '/');
		if (text.Length == 0)
		{
			return new InstallRefusal("badName", rawPath);
		}
		if (text.StartsWith('/') || (text.Length >= 2 && text[1] == ':'))
		{
			return new InstallRefusal("pathEscape", rawPath);
		}
		string[] array = text.Split('/');
		foreach (string text2 in array)
		{
			if ((text2 == "." || text2 == "..") ? true : false)
			{
				return new InstallRefusal("pathEscape", rawPath);
			}
			if (text2.Length == 0)
			{
				return new InstallRefusal("badName", rawPath);
			}
			if (text2.Any((char ch) => ch < ' ') || text2.IndexOfAny(BadChars) >= 0)
			{
				return new InstallRefusal("badName", rawPath);
			}
			if (text2.EndsWith('.') || text2.EndsWith(' ') || text2.StartsWith(' '))
			{
				return new InstallRefusal("badName", rawPath);
			}
			string item = text2.Split('.')[0];
			if (ReservedNames.Contains(item))
			{
				return new InstallRefusal("badName", rawPath);
			}
		}
		if (ForbiddenExtensions.Contains(ExtensionOf(text.ToLowerInvariant())))
		{
			return new InstallRefusal("forbiddenExtension", rawPath);
		}
		return null;
	}

	public static InstallRefusal? Check(PackagePolicy policy, IEnumerable<PackageEntry> entries)
	{
		List<PackageEntry> list = entries?.ToList() ?? new List<PackageEntry>();
		if (list.Count == 0)
		{
			return new InstallRefusal("emptyPackage").WithKind(policy.Kind);
		}
		foreach (PackageEntry item2 in list)
		{
			InstallRefusal installRefusal = CheckName(item2.Path);
			if ((object)installRefusal != null)
			{
				return installRefusal.WithKind(policy.Kind);
			}
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		foreach (PackageEntry item3 in list)
		{
			string text = Normalize(item3.Path);
			string item = ExtensionOf(text);
			if (!policy.AllowedExtensions.Contains(item) || (policy.RootOnly && text.Contains('/')) || (policy.PathAllowed != null && !policy.PathAllowed(text)))
			{
				return new InstallRefusal("foreignFile", item3.Path).WithKind(policy.Kind);
			}
			if (!hashSet.Add(text))
			{
				return new InstallRefusal("duplicateEntry", item3.Path).WithKind(policy.Kind);
			}
		}
		if (list.Count > policy.MaxFiles)
		{
			return new InstallRefusal("tooManyFiles", null, $"{list.Count} > {policy.MaxFiles}").WithKind(policy.Kind);
		}
		long num = 0L;
		foreach (PackageEntry item4 in list)
		{
			if (item4.Size < 0 || item4.Size > policy.MaxFileBytes)
			{
				return new InstallRefusal("fileTooLarge", item4.Path, Mb(policy.MaxFileBytes)).WithKind(policy.Kind);
			}
			num += item4.Size;
		}
		if (num > policy.MaxTotalBytes)
		{
			return new InstallRefusal("totalTooLarge", null, Mb(policy.MaxTotalBytes)).WithKind(policy.Kind);
		}
		return null;
	}

	private static string Mb(long bytes)
	{
		return $"{bytes / 1048576} MB";
	}

	private static IReadOnlySet<string> Exts(params string[] e)
	{
		return new HashSet<string>(e, StringComparer.OrdinalIgnoreCase);
	}

	public static PackagePolicy FxWithOverlayCores(IEnumerable<string>? overlayCores)
	{
		HashSet<string> set = new HashSet<string>((overlayCores ?? Enumerable.Empty<string>()).Select(Normalize), StringComparer.Ordinal);
		if (set.Count == 0)
		{
			return Fx;
		}
		return new PackagePolicy
		{
			Kind = Fx.Kind,
			AllowedExtensions = Fx.AllowedExtensions,
			PathAllowed = (string norm) => FxPathAllowed(norm) || (ExtensionOf(norm) == ".rpf" && set.Contains(norm)),
			RootOnly = Fx.RootOnly,
			MaxFiles = Fx.MaxFiles,
			MaxFileBytes = Fx.MaxFileBytes,
			MaxTotalBytes = Fx.MaxTotalBytes
		};
	}

	internal static bool FxPathAllowed(string norm)
	{
		switch (ExtensionOf(norm))
		{
		case ".ypt":
			return true;
		case ".rpf":
			if (!Enumerable.Contains(PtfxArchives, norm))
			{
				return HitFxGraftService.IsCoreLikeArchive(norm);
			}
			return true;
		case ".dat":
			return norm.Substring(0, norm.LastIndexOf('/') + 1).EndsWith("common/data/effects/", StringComparison.Ordinal);
		case ".meta":
			return Enumerable.Reverse(norm.Split('/')).Skip(1).Any((string seg) => seg == "ai");
		default:
			return false;
		}
	}

	public static PackagePolicy? ForKind(string kind)
	{
		switch (kind)
		{
		case "gunpack":
			return Gunpack;
		case "fx":
		case "tracers":
		case "bloodfx":
			return Fx;
		default:
			return null;
		}
	}
}
