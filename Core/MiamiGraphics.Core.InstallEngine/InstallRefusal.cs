using System.Collections.Generic;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.InstallEngine;

public sealed record InstallRefusal(string Code, string? Entry = null, string? Detail = null)
{
	public string? Kind { get; init; }

	public string Message
	{
		get
		{
			string item = (string.IsNullOrEmpty(Kind) ? Loc.T("installEngine.kind.generic") : Loc.T("installEngine.kind." + Kind));
			string item2 = Loc.T("installEngine.refusal." + Code, ("entry", Entry ?? "-"), ("detail", Detail ?? "-"), ("kind", item));
			return Loc.T("installEngine.refusal.wrap", ("reason", item2));
		}
	}

	public string LogLine => $"отказ {Code}{((Kind == null) ? "" : (" [" + Kind + "]"))}: {Entry ?? "-"}{((Detail == null) ? "" : (" (" + Detail + ")"))}";

	public const string KeyPrefix = "installEngine.refusal.";

	public const string ForbiddenExtension = "forbiddenExtension";

	public const string ForeignFile = "foreignFile";

	public const string PathEscape = "pathEscape";

	public const string BadName = "badName";

	public const string TooManyFiles = "tooManyFiles";

	public const string FileTooLarge = "fileTooLarge";

	public const string TotalTooLarge = "totalTooLarge";

	public const string EmptyPackage = "emptyPackage";

	public const string ArchiveCorrupt = "archiveCorrupt";

	public const string ArchiveEncrypted = "archiveEncrypted";

	public const string ArchiveBomb = "archiveBomb";

	public const string EntryExists = "entryExists";

	public const string EntryMissing = "entryMissing";

	public const string ParentMissing = "parentMissing";

	public const string TargetBusy = "targetBusy";

	public const string DuplicateEntry = "duplicateEntry";

	public static readonly IReadOnlyList<string> AllCodes = new string[16]
	{
		"forbiddenExtension", "foreignFile", "pathEscape", "badName", "tooManyFiles", "fileTooLarge", "totalTooLarge", "emptyPackage", "archiveCorrupt", "archiveEncrypted",
		"archiveBomb", "entryExists", "entryMissing", "parentMissing", "targetBusy", "duplicateEntry"
	};

	public InstallRefusal WithKind(string kind)
	{
		return this with
		{
			Kind = kind
		};
	}
}
