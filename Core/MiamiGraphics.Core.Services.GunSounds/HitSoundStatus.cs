using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed record HitSoundStatus(IReadOnlyList<string> Parts, bool BankOurs, HitSoundState? State, bool Readable)
{
	public bool Installed
	{
		get
		{
			HitSoundState state = State;
			if (state != null)
			{
				List<string> parts = state.Parts;
				if (parts != null)
				{
					return parts.Count > 0;
				}
			}
			return false;
		}
	}

	public bool Intact
	{
		get
		{
			if (Installed && BankOurs)
			{
				return State.Parts.OrderBy((string x) => x).SequenceEqual(Parts.OrderBy((string x) => x));
			}
			return false;
		}
	}
}
