using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.AmbientSounds;

public sealed class AmbientSilenceBank
{
	public string Container { get; set; } = "";

	public string Archive { get; set; } = "";

	public string Inner { get; set; } = "";

	public List<string> Waves { get; set; } = new List<string>();
}
