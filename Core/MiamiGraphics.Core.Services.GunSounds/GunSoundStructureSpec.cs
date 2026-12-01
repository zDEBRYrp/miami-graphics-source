using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed record GunSoundStructureSpec(GunSoundBankSpec? Banks)
{
	internal static GunSoundStructureSpec? Of(GunSoundRenderer structure)
	{
		if (structure.WaveOverrides == null)
		{
			if (!structure.HasContainerOverrides)
			{
				return new GunSoundStructureSpec((GunSoundBankSpec?)null);
			}
			GunSoundBankSpec bankSpec = structure.BankSpec;
			if ((object)bankSpec == null)
			{
				return null;
			}
			return new GunSoundStructureSpec(bankSpec);
		}
		return null;
	}

	public Dictionary<string, object?> ToArg()
	{
		Dictionary<string, object> dictionary = new Dictionary<string, object>();
		Banks?.AddArgs(dictionary);
		return dictionary;
	}
}
