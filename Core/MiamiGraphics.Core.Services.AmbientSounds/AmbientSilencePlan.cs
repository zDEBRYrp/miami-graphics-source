using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MiamiGraphics.Core.Services.GunSounds;

namespace MiamiGraphics.Core.Services.AmbientSounds;

public sealed class AmbientSilencePlan
{
	public string GameBuild { get; set; } = "";

	public List<AmbientSilenceBank> Banks { get; set; } = new List<AmbientSilenceBank>();

	public IEnumerable<string> Keys()
	{
		return Banks.SelectMany((AmbientSilenceBank b) => b.Waves.Select((string w) => b.Container + "#" + w));
	}

	public GunSoundArchiveRef? Where(string gtaRoot, string container)
	{
		AmbientSilenceBank ambientSilenceBank = Banks.FirstOrDefault((AmbientSilenceBank x) => string.Equals(x.Container, container, StringComparison.OrdinalIgnoreCase));
		if (ambientSilenceBank != null)
		{
			return new GunSoundArchiveRef(Path.Combine(gtaRoot, ambientSilenceBank.Archive.Replace('/', Path.DirectorySeparatorChar)), ambientSilenceBank.Archive, ambientSilenceBank.Inner);
		}
		return null;
	}
}
