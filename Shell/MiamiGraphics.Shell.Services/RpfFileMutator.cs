using System;
using System.Collections.Generic;
using MiamiGraphics.Core.Gunsmith;
using MiamiGraphics.Core.Injector;

namespace MiamiGraphics.Shell.Services;

internal static class RpfFileMutator
{
	internal const int BROKEN_STUB_MAX_SIZE = 4096;

	static RpfFileMutator()
	{
		if (WeaponRpfMutator.LogInfo == null)
		{
			WeaponRpfMutator.LogInfo = SessionLog.Info;
		}
	}

	public static byte[] Apply(byte[] sourceRpfBytes, IEnumerable<string> filenamesToRemove, IReadOnlyDictionary<string, byte[]> filesToAdd, IReadOnlyDictionary<string, byte[]>? filesToAddIfMissing = null, bool addMissing = true)
	{
		return WeaponRpfMutator.Apply(sourceRpfBytes, filenamesToRemove, filesToAdd, filesToAddIfMissing, addMissing);
	}

	public static byte[] NormalizeAndFix(byte[] weaponRpfBytes, IReadOnlyDictionary<string, byte[]>? filesToAddIfMissing = null, bool addMissing = true)
	{
		return WeaponRpfMutator.NormalizeAndFix(weaponRpfBytes, filesToAddIfMissing, addMissing);
	}

	public static byte[] RemoveFiles(byte[] sourceRpfBytes, IEnumerable<string> filenamesToRemove)
	{
		return WeaponRpfMutator.RemoveFiles(sourceRpfBytes, filenamesToRemove);
	}

	public static byte[] AddFiles(byte[] sourceRpfBytes, IReadOnlyDictionary<string, byte[]> filesToAdd)
	{
		return WeaponRpfMutator.AddFiles(sourceRpfBytes, filesToAdd);
	}

	public static string Sha256(byte[] data)
	{
		return WeaponRpfMutator.Sha256(data);
	}

	public static List<(string Name, long Size)> RootFiles(byte[] rpfBytes)
	{
		return WeaponRpfMutator.RootFiles(rpfBytes);
	}

	public static Dictionary<string, byte[]> ReadRootFiles(byte[] rpfBytes, Func<string, long, bool> want)
	{
		return WeaponRpfMutator.ReadRootFiles(rpfBytes, want);
	}

	public static GunpackAttachmentsLook.Result ClassifyAttachments(byte[] rpfBytes)
	{
		return WeaponRpfMutator.ClassifyAttachments(rpfBytes);
	}

	internal static bool IsBrokenOverlayStub(ReadOnlySpan<byte> container)
	{
		return WeaponRpfMutator.IsBrokenOverlayStub(container);
	}
}
