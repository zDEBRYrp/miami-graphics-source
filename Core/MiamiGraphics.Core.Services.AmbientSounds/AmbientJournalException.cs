using System;
using System.IO;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services.AmbientSounds;

public sealed class AmbientJournalException : IOException
{
	public bool Damaged { get; }

	public AmbientJournalException(Exception inner)
		: base(inner.Message, inner)
	{
		HResult = inner.HResult;
	}

	private AmbientJournalException(string message)
		: base(message)
	{
		Damaged = true;
	}

	internal static AmbientJournalException DamagedJournal()
	{
		return new AmbientJournalException(Loc.T("errors.ambientReplace.journalDamaged"));
	}
}
