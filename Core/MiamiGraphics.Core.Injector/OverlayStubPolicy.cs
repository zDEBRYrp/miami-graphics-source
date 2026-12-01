using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Injector;

public static class OverlayStubPolicy
{
	public sealed record Decision(bool AddStubs, IReadOnlyList<string> RemoveBaked);

	public const string AttachmentPrefix = "w_at_";

	public static bool HasOwnAttachments(IEnumerable<(string Name, long Size)> files)
	{
		return files.Any(((string Name, long Size) f) => IsAttachment(f.Name) && f.Size > 4096);
	}

	public static bool IsAttachment(string? name)
	{
		if (!string.IsNullOrEmpty(name))
		{
			return name.StartsWith("w_at_", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static Decision Decide(bool invisible, IEnumerable<(string Name, long Size)> rootFiles, Func<string, bool> isOurStub)
	{
		if (invisible)
		{
			return new Decision(AddStubs: true, Array.Empty<string>());
		}
		List<(string, long)> source = rootFiles.Where(((string Name, long Size) f) => IsAttachment(f.Name)).ToList();
		if (source.Any(((string Name, long Size) f) => f.Size > 4096))
		{
			return new Decision(AddStubs: true, Array.Empty<string>());
		}
		List<string> removeBaked = source.Where(((string Name, long Size) f) => isOurStub(f.Name)).Select(((string Name, long Size) f) => f.Name).Distinct(StringComparer.OrdinalIgnoreCase)
			.ToList();
		return new Decision(AddStubs: false, removeBaked);
	}
}
